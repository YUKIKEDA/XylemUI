using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The app's top-level windows (row MW1, design §6.0.1): opening, closing, and ending the app, under the rules the desktop and the
// headless app share (AppCore), through XylemApp as an app's code calls it.
public sealed class AppWindowsTests
{
    /// <summary>
    /// Two windows read one signal, and one change of it reaches both trees: each effect runs once, and both windows draw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose first window shows a signal's text; the app's code opens a second window that shows the same signal.
    ///
    /// Steps:
    /// - Settle; set the signal; settle.
    ///
    /// Expected:
    /// - <c>XylemApp.Windows</c> and the headless app's list hold the two windows in the order they opened.
    /// - Each window's effect ran once more, each presented once more, and each shows the new text.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OneSignal_MovesTwoWindows_OnceEach()
    {
        Signal<string> text = Signal.Create("before");
        int[] runs = [0, 0];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Reader(0));
        WindowHandle second = XylemApp.OpenWindow(() => Reader(1), new WindowOptions("second", 300, 200));
        _ = app.PumpAndSettle();
        int[] runsBefore = [.. runs];
        int[] presents = [.. app.Windows.Select(window => window.PresentCount)];

        text.Set("after");
        _ = app.PumpAndSettle();

        Assert.Equal(2, XylemApp.Windows.Count);
        Assert.Same(second, XylemApp.Windows[1]);
        Assert.Equal(XylemApp.Windows, app.Windows.Select(window => window.Handle));
        Assert.Equal([runsBefore[0] + 1, runsBefore[1] + 1], runs);
        Assert.Equal([presents[0] + 1, presents[1] + 1], app.Windows.Select(window => window.PresentCount));
        Assert.All(app.Windows, window => Assert.False(window.Find("after").IsNone));

        Element Reader(int window)
        {
            Effect.Create(() =>
            {
                _ = text.Get();
                runs[window]++;
            });
            return Elements.Text(text.Get);
        }
    }

    /// <summary>
    /// A window asks before it closes: a handler that cancels keeps it open, and one that does not lets it close, with the root
    /// disposed before <see cref="WindowHandle.Closed"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with a second window, whose root registers a cleanup. A handler of Closing logs the reason, reads the current scope,
    ///   and cancels while a flag is set.
    ///
    /// Steps:
    /// - With the flag set, close the window as the user, and then with the handle. Clear the flag; close with the handle twice.
    ///
    /// Expected:
    /// - The log: "User", "Code", "Code", "cleanup", "closed": the second close of the closed window asks nothing.
    /// - The window is open after the two cancelled closes. No scope is current in the handler.
    /// - After it closed, only the first window is left, the app runs, and the window's members throw.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Close_AsksFirst_AndDisposesTheRootBeforeClosed()
    {
        var log = new List<string>();
        bool cancel = true;
        bool scoped = false;
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow window = app.OpenWindow(() =>
        {
            Scope.OnCleanup(() => log.Add("cleanup"));
            return Box();
        });
        window.Handle!.Closing += (_, question) =>
        {
            log.Add(question.Reason.ToString());
            scoped |= Scope.IsAlive(Scope.Current);
            question.Cancel = cancel;
        };
        window.Handle!.Closed += (_, _) => log.Add("closed");

        window.Close();
        window.Handle!.Close();
        bool open = window.Handle!.IsOpen;
        cancel = false;
        window.Handle!.Close();
        window.Handle!.Close();
        _ = app.PumpAndSettle();

        Assert.True(open);
        Assert.False(scoped);
        Assert.Equal(["User", "Code", "Code", "cleanup", "closed"], log);
        Assert.False(window.Handle!.IsOpen);
        Assert.Equal([app.Windows[0].Handle!], XylemApp.Windows);
        Assert.Null(app.ExitCode);
        Assert.Throws<InvalidOperationException>(() => window.Find("x"));
    }

    /// <summary>
    /// A handler of Closing that throws keeps the window open: the caller of <see cref="WindowHandle.Close"/> gets the exception, and
    /// the user's close reports it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose window has a handler of Closing that throws, until it is removed.
    ///
    /// Steps:
    /// - Close with the handle; close as the user; take the reports. Remove the handler and close.
    ///
    /// Expected:
    /// - The first throws the handler's exception; the second reports it once. The window is open after both, and then closes.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Closing_ThatThrows_KeepsTheWindowOpen()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow window = app.Windows[0];
        EventHandler<WindowClosingEventArgs> fail = (_, _) => throw new FormatException("asked");
        window.Handle!.Closing += fail;

        _ = Assert.Throws<FormatException>(window.Handle!.Close);
        window.Close();
        IReadOnlyList<ErrorReport> reports = app.TakeExceptions();
        bool open = window.Handle!.IsOpen;
        window.Handle!.Closing -= fail;
        window.Close();

        _ = Assert.IsType<FormatException>(Assert.Single(reports).Exception);
        Assert.True(open);
        Assert.False(window.Handle!.IsOpen);
    }

    /// <summary>
    /// The app ends with 0 when the last window closed, unless a handler of Closed opened the next one, or the app ends only when it
    /// asks for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of each quit mode with one window. The first time the window closes, a handler of Closed opens another.
    ///
    /// Steps:
    /// - Close the first window and read the exit code; close the second and read it; ask the app to quit with 3.
    ///
    /// Expected:
    /// - No exit code after the first. After the second, 0 with <see cref="QuitMode.LastWindowClosed"/>, and none with
    ///   <see cref="QuitMode.Explicit"/>, whose code is 3 at the end.
    /// </remarks>
    /// <param name="mode">When the app ends by itself.</param>
    /// <param name="afterLast">The exit code after the last window closed; -1 for none.</param>
    /// <param name="atTheEnd">The exit code after the app asked to quit.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(QuitMode.LastWindowClosed, 0, 0)]
    [InlineData(QuitMode.Explicit, -1, 3)]
    public async Task LastWindow_EndsTheApp_AsTheModeSays(QuitMode mode, int afterLast, int atTheEnd)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box, new HeadlessOptions { QuitMode = mode });
        app.Windows[0].Handle!.Closed += (_, _) => _ = XylemApp.OpenWindow(Box);

        app.Windows[0].Close();
        int? afterFirst = app.ExitCode;
        app.Windows[0].Close();
        int? afterSecond = app.ExitCode;
        bool quit = XylemApp.Quit(3);

        Assert.Null(afterFirst);
        Assert.Equal(afterLast, afterSecond ?? -1);
        Assert.True(quit);
        Assert.Equal(atTheEnd, app.ExitCode);
        Assert.Empty(app.Windows);
        Assert.Throws<InvalidOperationException>(() => app.OpenWindow(Box));
    }

    /// <summary>
    /// A window that closes another one while it closes does not end the app before its own handlers of Closed, one of which opens
    /// the next window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of two windows: the root of the second closes the first when it is disposed, and the second's handler of Closed opens a
    ///   third.
    ///
    /// Steps:
    /// - Close the second.
    ///
    /// Expected:
    /// - The app has not ended, and the third is its only window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosingAnotherWindowInACleanup_DoesNotEndTheApp()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        WindowHandle first = app.Windows[0].Handle!;
        WindowHandle second = XylemApp.OpenWindow(() =>
        {
            Scope.OnCleanup(first.Close);
            return Box();
        });
        WindowHandle? third = null;
        second.Closed += (_, _) => third = XylemApp.OpenWindow(Box);

        second.Close();

        Assert.False(first.IsOpen);
        Assert.Null(app.ExitCode);
        Assert.Equal([third!], XylemApp.Windows);
    }

    /// <summary>
    /// The OS's window of a window that is closing goes after its root, also when a cleanup of the root closes another window: the next
    /// window becomes active, and runs its focus handlers, only then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of three windows: the first has a focused box that counts the focus it gets; the root of the third, which is active,
    ///   closes the second when it is disposed.
    ///
    /// Steps:
    /// - Close the third; in the cleanup, after the second closed, read the count and whether the first window is active.
    ///
    /// Expected:
    /// - In the cleanup no focus came and the first window is not active; after it one came, and the first window is active.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosingAnotherWindowInACleanup_KeepsTheOSWindowUntilTheRootIsGone()
    {
        int focused = 0;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = Box().Focusable().On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => focused++)
        );
        Assert.True(app.Windows[0].Focus(box));
        WindowHandle second = XylemApp.OpenWindow(Box);
        (bool Open, int Focused, bool Active)? inside = null;
        WindowHandle third = XylemApp.OpenWindow(() =>
        {
            Scope.OnCleanup(() =>
            {
                second.Close();
                inside = (second.IsOpen, focused, app.Windows[0].IsActive);
            });
            return Box();
        });
        focused = 0;

        third.Close();
        _ = app.PumpAndSettle();

        Assert.Equal((false, 0, false), inside);
        Assert.Equal(1, focused);
        Assert.True(app.Windows[0].IsActive);
    }

    /// <summary>
    /// An app that ends with windows open keeps the OS's window of each until its root is gone, also when a cleanup of the root closes
    /// the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The rules of an app (<see cref="AppCore"/>) over the windows of a headless one. Its one window, which is active, closes itself
    ///   when its root is disposed.
    ///
    /// Steps:
    /// - Dispose the app with the window open; in the cleanup, after the close, read whether the headless app's own window is active.
    ///
    /// Expected:
    /// - Not in the cleanup; after it the window is.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Dispose_WithAWindowThatClosesItself_KeepsTheOSWindowUntilTheRootIsGone()
    {
        await using HeadlessApp host = await HeadlessApp.StartAsync(Box);
        bool? inside = null;
        using (var app = new AppCore("AppWindowsTests", host, QuitMode.Explicit))
        {
            WindowHandle window = null!;
            window = app.OpenWindow(
                () =>
                {
                    Scope.OnCleanup(() =>
                    {
                        window.Close();
                        inside = host.Windows[0].IsActive;
                    });
                    return Box();
                },
                null
            );
        }

        Assert.False(inside);
        Assert.True(host.Windows[0].IsActive);
    }

    /// <summary>
    /// A request to close a window that comes while it opens is not lost: the window is asked once it has opened, and the caller can
    /// keep it open (design §6.0.1, "OS の閉じる要求"; Issue #1180).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app with one window. The root function of a second one asks its own controls to close it, and runs the queue of the UI
    ///   thread, as a message box's loop does.
    ///
    /// Steps:
    /// - Open the second window, add a handler of Closing that cancels or not, and settle.
    ///
    /// Expected:
    /// - The window was open when the call returned; the handler ran once, with the user as the reason; the window is open after it only
    ///   when the handler cancelled.
    /// </remarks>
    /// <param name="cancels">Whether the handler cancels.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CloseRequest_WhileTheWindowOpens_IsAskedAfterIt(bool cancels)
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        var reasons = new List<WindowCloseReason>();
        WindowHandle second = XylemApp.OpenWindow(() =>
        {
            WindowControls.Current.Use()!.Close();
            _ = app.DrainQueue();
            return Box();
        });
        bool opened = second.IsOpen;
        second.Closing += (_, question) =>
        {
            reasons.Add(question.Reason);
            question.Cancel = cancels;
        };

        _ = app.PumpAndSettle();

        Assert.True(opened);
        Assert.Equal([WindowCloseReason.User], reasons);
        Assert.Equal(cancels, second.IsOpen);
    }

    /// <summary>
    /// The start function ends the app only when it opened windows and closed them all; closing one in the middle of it ends nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The rules of an app (<see cref="AppCore"/>) over the windows of a headless one, ending with the last window.
    ///
    /// Steps:
    /// - Start with a function that opens a window, closes it, and opens another one if asked to; or with one that opens none.
    ///
    /// Expected:
    /// - With a window open, or none opened, the app goes on. With all of them closed it ended with 0.
    /// </remarks>
    /// <param name="opened">How many windows the function opens; it closes the first.</param>
    /// <param name="exitCode">The exit code after it; -1 for none.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, -1)]
    [InlineData(1, 0)]
    [InlineData(2, -1)]
    public async Task StartFunction_EndsTheApp_WhenItClosedAllItOpened(int opened, int exitCode)
    {
        await using HeadlessApp host = await HeadlessApp.StartAsync(Box);
        using var app = new AppCore("AppWindowsTests", host, QuitMode.LastWindowClosed);

        app.Start(() =>
        {
            for (int i = 0; i < opened; i++)
            {
                WindowHandle window = XylemApp.OpenWindow(Box);
                if (i == 0)
                {
                    window.Close();
                }
            }
        });

        Assert.Equal(exitCode, app.ExitCode ?? -1);
    }

    /// <summary>
    /// A window closed inside a batch closes at once for the app, and the OS's window goes after the batch, so that the focus of the
    /// window that becomes active does not move in the middle of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, the first with a focused box that logs its focus; the second opened last, so it is active.
    ///
    /// Steps:
    /// - Close the second in a batch; read the log and whether it is open at the batch's end. Settle.
    ///
    /// Expected:
    /// - In the batch the second is closed and the first heard nothing. After it, the first has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Close_InABatch_ActivatesTheNextWindowAfterIt()
    {
        int focused = 0;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = Box().Focusable().On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => focused++)
        );
        Assert.True(app.Windows[0].Focus(box));
        WindowHandle second = XylemApp.OpenWindow(Box);
        focused = 0;
        (bool Open, int Focused) inside = default;

        ReactiveRuntime.Batch(() =>
        {
            second.Close();
            inside = (second.IsOpen, focused);
        });
        _ = app.PumpAndSettle();

        Assert.Equal((false, 0), inside);
        Assert.Equal(1, focused);
        Assert.True(app.Windows[0].IsActive);
    }

    /// <summary>
    /// What the root function of a window reads is not read by the effect that opened the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with an effect that opens another window each time it runs, whose root function reads a signal.
    ///
    /// Steps:
    /// - Settle; change the signal; settle.
    ///
    /// Expected:
    /// - The effect opened one window, and no second one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowOpenedInAnEffect_DoesNotRunItAgain()
    {
        Signal<int> read = Signal.Create(0);
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        ScopeHandle scope = Scope.Create(() =>
            Effect.Create(() =>
                _ = XylemApp.OpenWindow(() =>
                {
                    _ = read.Get();
                    return Box();
                })
            )
        );
        _ = app.PumpAndSettle();
        int opened = app.Windows.Count;

        read.Set(1);
        _ = app.PumpAndSettle();
        int after = app.Windows.Count;
        Scope.Dispose(scope);

        Assert.Equal((2, 2), (opened, after));
    }

    /// <summary>
    /// Quit asks every window, also after one cancelled, and closes all of them or none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of three windows that log what they are asked and that they closed. The first cancels while a flag is set. The second
    ///   tries to quit inside its question.
    ///
    /// Steps:
    /// - Quit with 5; clear the flag; quit with 5.
    ///
    /// Expected:
    /// - The first returns false: all three were asked with <see cref="WindowCloseReason.AppQuit"/> in the order they opened, and all
    ///   are open. The second returns true: asked again, then closed in the reverse order, with the exit code 5.
    /// - Each quit inside a question returned false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Quit_ClosesEveryWindow_OrNone()
    {
        var log = new List<string>();
        var nested = new List<bool>();
        bool cancel = true;
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        _ = app.OpenWindow(Box);
        _ = app.OpenWindow(Box);
        WindowHandle[] windows = [.. XylemApp.Windows];
        for (int i = 0; i < windows.Length; i++)
        {
            int index = i;
            windows[i].Closing += (_, question) =>
            {
                log.Add($"{index} {question.Reason}");
                question.Cancel = index == 0 && cancel;
                if (index == 1)
                {
                    nested.Add(XylemApp.Quit(9));
                }
            };
            windows[i].Closed += (_, _) => log.Add($"{index} closed");
        }

        bool first = XylemApp.Quit(5);
        string[] asked = [.. log];
        bool allOpen = windows.All(window => window.IsOpen);
        int? codeAfterFirst = app.ExitCode;
        log.Clear();
        cancel = false;
        bool second = XylemApp.Quit(5);

        string[] questions = ["0 AppQuit", "1 AppQuit", "2 AppQuit"];
        Assert.False(first);
        Assert.Equal(questions, asked);
        Assert.True(allOpen);
        Assert.Null(codeAfterFirst);
        Assert.True(second);
        Assert.Equal([.. questions, "2 closed", "1 closed", "0 closed"], log);
        Assert.Equal(5, app.ExitCode);
        Assert.Equal([false, false], nested);
    }

    /// <summary>
    /// A window opened in a handler stays when the part that has the handler is made again, and leaves no scope when it closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a part that is made again when a signal changes; the part has a box whose click opens a window.
    ///
    /// Steps:
    /// - Click the box; change the signal; settle. Read the windows. Close the opened window; check the scopes.
    ///
    /// Expected:
    /// - The opened window is open after the part was made again. No scope is left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowOpenedInAHandler_OutlivesThePartOfTheHandler()
    {
        Signal<bool> part = Signal.Create(true);
        WindowHandle opened = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Show(part, () => Box().Width(50).Height(50).TestId("open").OnClick(() => opened = XylemApp.OpenWindow(Box)), Box)
        );
        _ = app.PumpAndSettle();

        app.Pointer.Click(app.Find("open"));
        part.Set(false);
        _ = app.PumpAndSettle();
        bool open = opened.IsOpen;
        opened.Close();
        _ = app.PumpAndSettle();

        Assert.True(open);
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// An effect that a frame runs opens a window whose first frame comes after that frame, and closes a window, whose OS window goes
    /// after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with an effect that reads its box's laid out width: it opens another window the first time the width is 60, and
    ///   closes it the first time the width is 70. It records the opened window's presents right after the opening.
    ///
    /// Steps:
    /// - Set the width to 60 and settle; read the opened window's presents. Set it to 70 and settle.
    ///
    /// Expected:
    /// - No frame of the opened window ran inside the effect; it presented after the settling. It is closed at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowOpenedInsideAFrame_DrawsItsFirstFrameAfterIt()
    {
        Element box = default;
        WindowHandle? opened = null;
        int presentsInside = -1;
        bool inFrame = false;
        HeadlessApp? running = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var size = new LayoutSizeState();
            box = Box().Height(20).Width(50).LayoutSize(size);
            Effect.Create(() =>
            {
                float laidOut = size.Size.Get().Width;
                if (laidOut == 60 && opened is null)
                {
                    inFrame = WindowFrames.IsRunning;
                    opened = XylemApp.OpenWindow(Box);
                    presentsInside = running!.Windows[1].PresentCount;
                }
                else if (laidOut == 70)
                {
                    opened!.Close();
                }
            });
            return Row(box);
        });
        running = app;
        _ = app.PumpAndSettle();

        _ = box.Width(60);
        _ = app.PumpAndSettle();
        int presentsAfter = app.Windows[1].PresentCount;
        _ = box.Width(70);
        _ = app.PumpAndSettle();

        Assert.True(inFrame);
        Assert.Equal(0, presentsInside);
        Assert.True(presentsAfter > 0);
        Assert.False(opened!.IsOpen);
        _ = Assert.Single(app.Windows);
    }

    /// <summary>
    /// A hidden window that an effect closes inside the frame of its picture gives no picture, and says so at once (design §12.6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A second window, hidden, whose effect closes it when its box is laid out 60 wide.
    ///
    /// Steps:
    /// - Make the box 60 wide, and ask for the window's picture.
    ///
    /// Expected:
    /// - The window is closed, and the one answer has no pixels.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PictureOfAHiddenWindow_ThatClosesInItsFrame_AnswersWithNone()
    {
        Element box = default;
        WindowHandle? opened = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        opened = XylemApp.OpenWindow(() =>
        {
            var size = new LayoutSizeState();
            box = Box().Height(20).Width(50).LayoutSize(size);
            Effect.Create(() =>
            {
                if (size.Size.Get().Width == 60)
                {
                    opened!.Close();
                }
            });
            return Row(box);
        });
        _ = app.PumpAndSettle();
        HeadlessWindow window = app.Windows[1];
        window.SetVisible(false);
        _ = box.Width(60);
        var answers = new List<bool>();

        window.Core.Frames.CaptureNextFrame((pixels, _, _) => answers.Add(pixels is not null));

        Assert.False(opened.IsOpen);
        Assert.Equal([false], answers);
    }

    /// <summary>
    /// Activating a window moves the keyboard: the focused node of the window that was active hears that it lost the focus first,
    /// then the node the other window remembered hears that it has it; and the keys go there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a focused box that logs its focus and its keys; the second opened last, so it is active.
    ///
    /// Steps:
    /// - Activate the first; press A in it. Activate the second. Close the second.
    ///
    /// Expected:
    /// - The log of each step: "second out", "first in", "first key"; "first out", "second in"; and the first window is the active one
    ///   after the second closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SetActive_MovesTheFocus_BetweenWindows()
    {
        var log = new List<string>();
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => first = Logging("first"));
        HeadlessWindow other = app.OpenWindow(() => second = Logging("second"));
        Assert.True(app.Focus(first));
        Assert.True(other.Focus(second));
        _ = app.PumpAndSettle();
        bool[] activeAtFirst = [app.Windows[0].IsActive, other.IsActive];
        log.Clear();

        app.Windows[0].SetActive(true);
        _ = app.Keyboard.Press(Key.A);
        other.SetActive(true);
        string[] moves = [.. log];
        other.Close();

        Assert.Equal([false, true], activeAtFirst);
        Assert.Equal(["second out", "first in", "first key", "first out", "second in"], moves);
        Assert.True(app.Windows[0].IsActive);

        Element Logging(string name) =>
            Box()
                .Width(20)
                .Height(20)
                .Focusable()
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => log.Add(name + " in"))
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => log.Add(name + " out"))
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => log.Add(name + " key"));
    }

    /// <summary>
    /// A handler of the app takes an action that no node of the active window's route took, in every window, until its scope goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows with a focused box each; the box of the first handles <c>Ping</c> while a signal says so. The app handles
    ///   <c>Ping</c> in a scope of its own, and counts how often it is asked whether it can, which a signal answers.
    ///
    /// Steps:
    /// - Dispatch <c>Ping</c> at each box. Ask a computed value whether <c>Ping</c> can run at the second box, before and after the
    ///   signal changes, and at the first box. Dispose the scope; dispatch at the second.
    ///
    /// Expected:
    /// - The first box takes its own; the app takes the second's. The answer follows the signal, and the app is not asked for the first
    ///   box. After the scope is disposed, nothing takes the action, and the answer is no.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OnAction_TakesWhatNoNodeTook_InEveryWindow()
    {
        var log = new List<string>();
        Signal<bool> can = Signal.Create(false);
        int asked = 0;
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            first = Box().Focusable().OnAction((in ActionEvent<Ping> _) => log.Add("node"))
        );
        HeadlessWindow other = app.OpenWindow(() => second = Box().Focusable());
        ScopeHandle scope = Scope.Create(() =>
            XylemApp.OnAction(
                (in ActionEvent<Ping> _) => log.Add("app"),
                _ =>
                {
                    asked++;
                    return can.Get();
                }
            )
        );
        Computed<bool> atSecond = Computed.Create(() =>
        {
            other.Tree.MainWindow.Actions.TrackAvailability(second.Node, atFocus: false);
            return other.Tree.MainWindow.Actions.IsAvailable(second.Node, new Ping());
        });

        bool atNode = app.Tree.MainWindow.Actions.Dispatch(first.Node, new Ping());
        bool atApp = other.Tree.MainWindow.Actions.Dispatch(second.Node, new Ping());
        bool before = atSecond.Get();
        can.Set(true);
        bool after = atSecond.Get();
        int askedBefore = asked;
        bool own = app.Tree.MainWindow.Actions.IsAvailable(first.Node, new Ping());
        int askedForOwn = asked - askedBefore;
        Scope.Dispose(scope);
        bool gone = other.Tree.MainWindow.Actions.Dispatch(second.Node, new Ping());

        Assert.True(atNode);
        Assert.True(atApp);
        Assert.Equal(["node", "app"], log);
        Assert.False(before);
        Assert.True(after);
        Assert.True(own);
        Assert.Equal(0, askedForOwn);
        Assert.False(gone);
        Assert.False(atSecond.Get());
    }

    /// <summary>
    /// A handler of the app for a part's action registers the part's group of default rows and actions, as a node's handler does
    /// (design §7, "アプリが受ける部品の動作").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app, and an action whose group counts its registrations, as the actions of a part register theirs.
    ///
    /// Steps:
    /// - Read the count; add a handler of the action with <c>XylemApp.OnAction</c>.
    ///
    /// Expected:
    /// - No registration before the handler, and one with it.
    /// </remarks>
    /// <returns>The test's task.</returns>
    [UiFact]
    public async Task OnAction_OfAPartsAction_RegistersThePartsGroup()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);

        int before = Grouped.Registrations;
        XylemApp.OnAction((in ActionEvent<Grouped> _) => { });

        Assert.Equal(0, before);
        Assert.Equal(1, Grouped.Registrations);
    }

    /// <summary>
    /// Each window of the app is wrapped by the root wrapper and has its own surface.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose root wrapper sets a backdrop, red for its first window and blue for the next.
    ///
    /// Steps:
    /// - Open a second window.
    ///
    /// Expected:
    /// - The first window's surface is red, the second's blue.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EveryWindow_IsWrapped_WithItsOwnSurface()
    {
        int wrapped = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            Box,
            new HeadlessOptions
            {
                RootWrapper = root =>
                {
                    WindowSurface.Current.Use().SetBackdrop(Color.FromRgb(wrapped++ == 0 ? 0xFF0000u : 0x0000FFu));
                    return root();
                },
            }
        );
        HeadlessWindow second = app.OpenWindow(Box);

        Assert.Equal(Color.FromRgb(0xFF0000), app.Backdrop);
        Assert.Equal(Color.FromRgb(0x0000FF), second.Backdrop);
    }

    /// <summary>
    /// The frames of two windows whose boxes both change allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows, each with a box whose background reads one signal.
    ///
    /// Steps:
    /// - In the windows of <c>PerformanceAssert.DoesNotAllocate</c>, 1,000 times: set the signal to another color and run a frame of
    ///   each window.
    ///
    /// Expected:
    /// - No bytes are allocated, and both windows presented every time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FramesOfTwoWindows_AllocateNothing()
    {
        Signal<Paint> color = Signal.Create<Paint>(Color.FromRgb(0));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box().Width(20).Height(20).Background(color));
        HeadlessWindow second = app.OpenWindow(() => Box().Width(20).Height(20).Background(color));
        _ = app.PumpAndSettle();
        uint step = 0;
        int before = second.PresentCount;

        PerformanceAssert.DoesNotAllocate(1_000, _ =>
        {
            color.Set(Color.FromRgb(++step & 0xFFFFFF));
            app.Pump(TimeSpan.FromMilliseconds(1));
        });
        _ = app.PumpAndSettle();

        Assert.Equal((int)step, second.PresentCount - before);
    }

    /// <summary>
    /// Outside a run, the members that need the app throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The UI thread, with no app; then a headless app, which has started.
    ///
    /// Steps:
    /// - Call each member with no app; provide a value in the app that started.
    ///
    /// Expected:
    /// - Each throws <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WithNoApp_TheMembersThrow()
    {
        var key = new Context<int>();

        Assert.Throws<InvalidOperationException>(() => XylemApp.OpenWindow(Box));
        Assert.Throws<InvalidOperationException>(() => XylemApp.Windows);
        Assert.Throws<InvalidOperationException>(() => XylemApp.Quit());
        Assert.Throws<InvalidOperationException>(() => XylemApp.Provide(key, 1));
        Assert.Throws<InvalidOperationException>(() => XylemApp.OnAction((in ActionEvent<Ping> _) => { }));

        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        Assert.Throws<InvalidOperationException>(() => XylemApp.Provide(key, 1));
    }

    private sealed class Ping : IAction;

    private sealed class Grouped : IAction
    {
        public static int Registrations { get; private set; }

        static void IAction.RegisterGroup() => Registrations++;
    }
}
