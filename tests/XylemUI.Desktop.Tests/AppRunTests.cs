using System.Runtime.ExceptionServices;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// Several windows of an app that runs for real (row MW1, design §6.0.1): XylemApp.Run with the Windows host and its loop. The rules
// themselves are checked on headless windows (AppWindowsTests, WindowPlacementTests); here is what only the OS's messages show. The
// tests open windows on screen.
[Collection(UiThreadGroup.Name)]
public sealed partial class AppRunTests(UiThreadFixture ui)
{
    private static readonly WindowOptions Small = new("AppRunTests", 320, 200);

    /// <summary>
    /// The close button asks the app: a window whose handler cancels stays, one whose handler does not closes, and the app ends with
    /// 0 when the last window closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app that opens two windows in its start function. The first's handler of Closing cancels the first time.
    ///
    /// Steps:
    /// - Send the first window <c>WM_CLOSE</c> twice, then the second one.
    ///
    /// Expected:
    /// - The reasons are <see cref="WindowCloseReason.User"/>, twice. After the first message the first window is open and its OS
    ///   window exists; after the second it is closed and the OS window is gone, and the app still runs. Run returns 0 after the
    ///   last.
    /// </remarks>
    [Fact]
    public void CloseButton_AsksTheApp() =>
        ui.Invoke(() =>
        {
            var reasons = new List<WindowCloseReason>();
            var states = new List<(bool Open, bool Native)>();
            WindowHandle first = null!;
            WindowHandle second = null!;
            HWND native = default;
            int exitCode = RunApp(
                () =>
                {
                    first = XylemApp.OpenWindow(Box, Small);
                    second = XylemApp.OpenWindow(Box, Small);
                    native = Native(first).Hwnd;
                    first.Closing += (_, question) =>
                    {
                        reasons.Add(question.Reason);
                        question.Cancel = reasons.Count == 1;
                    };
                },
                () => Close(first),
                () => states.Add((first.IsOpen, IsWindow(native) != BOOL.FALSE)),
                () => Close(first),
                () => states.Add((first.IsOpen, IsWindow(native) != BOOL.FALSE)),
                () => Close(second)
            );

            Assert.Equal([WindowCloseReason.User, WindowCloseReason.User], reasons);
            Assert.Equal([(true, true), (false, false)], states);
            Assert.Equal(0, exitCode);

            void Close(WindowHandle handle) => _ = SendMessageW(Native(handle).Hwnd, WM.WM_CLOSE, 0, 0);
        });

    /// <summary>
    /// Run returns the code Quit was given, also when it was called in the start function, and the values the start function provides
    /// are read in every window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose start function provides 7 for a key and opens two windows that read it.
    ///
    /// Steps:
    /// - Quit with 3 from the loop. Run another app that quits with 4 in its start function.
    ///
    /// Expected:
    /// - Both windows read 7. Providing after the first window throws. The runs return 3 and 4.
    /// </remarks>
    [Fact]
    public void Run_ReturnsTheCodeOfQuit_AndProvidesTheAppsValues() =>
        ui.Invoke(() =>
        {
            var key = new Context<int>();
            var read = new List<int>();
            Exception? late = null;
            int fromLoop = RunApp(
                () =>
                {
                    XylemApp.Provide(key, 7);
                    _ = XylemApp.OpenWindow(Reader, Small);
                    late = Record.Exception(() => XylemApp.Provide(key, 8));
                    _ = XylemApp.OpenWindow(Reader, Small);
                },
                () => Assert.True(XylemApp.Quit(3))
            );
            int fromStart = XylemApp.Run(() =>
            {
                _ = XylemApp.OpenWindow(Box, Small);
                Assert.True(XylemApp.Quit(4));
            });

            Assert.Equal([7, 7], read);
            _ = Assert.IsType<InvalidOperationException>(late);
            Assert.Equal(3, fromLoop);
            Assert.Equal(4, fromStart);

            Element Reader()
            {
                read.Add(key.Use());
                return Box();
            }
        });

    /// <summary>
    /// A real app that runs while a headless one does takes the entries of <see cref="XylemApp"/>, and gives them back when it ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app.
    ///
    /// Steps:
    /// - Run an app that opens a window and quits; read <see cref="XylemApp.Windows"/> inside it and after it. Open a window after it.
    ///
    /// Expected:
    /// - Inside, the real window alone; after, the headless window, and the window opened then is a headless one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Run_InsideAHeadlessApp_GivesTheEntriesBack()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        IReadOnlyList<WindowHandle> inside = [];
        int exitCode = XylemApp.Run(() =>
        {
            _ = XylemApp.OpenWindow(Box, Small);
            inside = [.. XylemApp.Windows];
            Assert.True(XylemApp.Quit(1));
        });
        IReadOnlyList<WindowHandle> after = [.. XylemApp.Windows];
        WindowHandle opened = XylemApp.OpenWindow(Box);

        Assert.Equal(1, exitCode);
        Assert.NotSame(app.Windows[0].Handle, Assert.Single(inside));
        Assert.Same(app.Windows[0].Handle, Assert.Single(after));
        Assert.Same(opened, app.Windows[1].Handle);
    }

    /// <summary>
    /// Maximizing a window that is not active activates it, and minimizing one that is not active does not: the focus goes from one
    /// tree to the other, outside the batch that asked for the state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows with a focused box each, which log their focus, and whether the batch still runs; the second opened last, so it is
    ///   active.
    ///
    /// Steps:
    /// - In a batch, set the first maximized. Then set the second minimized.
    ///
    /// Expected:
    /// - The log is "second out", "first in", after the batch, and nothing for the minimizing. The state in the batch is still normal.
    /// - PlacementChanged came once for each of the two states.
    /// </remarks>
    [Fact]
    public void SetState_ActivatesTheWindow_AfterTheBatch() =>
        ui.Invoke(() =>
        {
            var log = new List<string>();
            WindowHandle first = null!;
            WindowHandle second = null!;
            WindowState inside = default;
            bool asking = false;
            string[] moves = [];
            var placed = new List<WindowState>();
            _ = RunApp(
                () =>
                {
                    first = Open("first");
                    second = Open("second");
                    first.PlacementChanged += (_, _) => placed.Add(first.Placement.State);
                    second.PlacementChanged += (_, _) => placed.Add(second.Placement.State);
                },
                log.Clear,
                () =>
                    ReactiveRuntime.Batch(() =>
                    {
                        asking = true;
                        first.SetState(WindowState.Maximized);
                        inside = first.Placement.State;
                        asking = false;
                    }),
                () => { },
                () =>
                {
                    moves = [.. log];
                    log.Clear();
                    Assert.Equal(WindowState.Maximized, first.Placement.State);
                    second.SetState(WindowState.Minimized);
                },
                () => Assert.Empty(log)
            );

            Assert.Equal(WindowState.Normal, inside);
            Assert.Equal(["second out", "first in"], moves);
            Assert.Equal([WindowState.Maximized, WindowState.Minimized], placed);

            WindowHandle Open(string name)
            {
                Element box = default;
                WindowHandle handle = XylemApp.OpenWindow(
                    () =>
                        box = Box()
                            .Focusable()
                            .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => Log(name + " in"))
                            .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => Log(name + " out")),
                    Small
                );
                Assert.True(handle.Core.Tree.MainWindow.Focus.Focus(box.Node));
                return handle;
            }

            void Log(string entry) => log.Add(asking ? entry + " in the batch" : entry);
        });

    /// <summary>
    /// The input method works in each of two windows: a composition in the field of either is shown there and committed there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows with a text field each, focused.
    ///
    /// Steps:
    /// - For the first window, the second, and the first again: activate it; in a read-write lock of its field's TSF document, start
    ///   a composition of "に" at the end of the text and end it, as an input method does.
    ///
    /// Expected:
    /// - Each window has a document of its own. The first field's text is "にに", the second's "に".
    /// </remarks>
    [Fact]
    public void InputMethod_ComposesInEachOfTwoWindows() =>
        ui.Invoke(() =>
        {
            Signal<string>[] texts = [Signal.Create(string.Empty), Signal.Create(string.Empty)];
            var windows = new WindowHandle[2];
            var documents = new TsfDocument?[2];
            _ = RunApp(
                () =>
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Signal<string> text = texts[i];
                        Element field = default;
                        windows[i] = XylemApp.OpenWindow(() => field = TextField(text).Width(200), Small);
                        Assert.True(windows[i].Core.Tree.MainWindow.Focus.Focus(field.Node));
                    }
                },
                () => Compose(0),
                () => Compose(1),
                () => Compose(0)
            );

            Assert.NotNull(documents[0]);
            Assert.NotNull(documents[1]);
            Assert.NotSame(documents[0], documents[1]);
            Assert.Equal("にに", texts[0].Get());
            Assert.Equal("に", texts[1].Get());

            void Compose(int index)
            {
                windows[index].Activate();
                TsfDocument document = ((TsfTextInput)windows[index].Core.Window.TextInput!).Attached!;
                documents[index] = document;
                WithLock(document, () => Insert(document));
            }
        });

    private static Win32Window Native(WindowHandle handle) => ((Win32PlatformWindow)handle.Core.Window).Window;

    private static unsafe void Insert(TsfDocument document)
    {
        int end;
        TS_TEXTCHANGE change;
        Assert.Equal(0, document.GetEndAcp(&end));
        Assert.True(document.StartComposition(null));
        fixed (char* text = "に")
        {
            Assert.Equal(0, document.SetText(end, end, text, 1, &change));
        }

        document.EndComposition();
    }

    // Runs an edit in a read-write lock, as an input method's edit session does; the manager's own sink is back after it.
    private static unsafe void WithLock(TsfDocument document, Action edit)
    {
        ITsfSink? manager = document.Sink;
        document.Sink = new EditSink(edit);
        try
        {
            int session;
            Assert.Equal(0, document.RequestLock((uint)(TS.TS_LF_READWRITE | TS.TS_LF_SYNC), &session));
        }
        finally
        {
            document.Sink = manager;
        }
    }

    // Runs an app whose start function opens the windows, then one step for each turn of the loop's queue, outside a batch as a
    // message of the OS is; the app quits after the last. What a step throws ends the app and comes out.
    private static int RunApp(Action start, params Action[] steps)
    {
        Exception? error = null;
        int next = 0;
        bool ended = false;
        int exitCode;
        try
        {
            exitCode = XylemApp.Run(() =>
            {
                start();
                Post();
            });
        }
        finally
        {
            ended = true;
        }

        if (error is not null)
        {
            ExceptionDispatchInfo.Throw(error);
        }

        return exitCode;

        void Post() => Win32MessageLoop.Dispatcher.PostCallback(_ => Step(), null, batched: false);

        void Step()
        {
            // The step posted after the one that ended the app: the loop's queue is the process's, and the next app would run it.
            if (ended)
            {
                return;
            }

            try
            {
                if (next < steps.Length)
                {
                    steps[next++]();
                    Post();
                    return;
                }
            }
            catch (Exception exception)
            {
                error = exception;
            }

            _ = XylemApp.Quit();
        }
    }

    private sealed class EditSink(Action edit) : ITsfSink
    {
        public int OnLockGranted(uint flags)
        {
            edit();
            return 0;
        }

        public void OnTextChange(int start, int oldEnd, int newEnd) { }

        public void OnSelectionChange() { }

        public void OnLayoutChange() { }
    }
}
