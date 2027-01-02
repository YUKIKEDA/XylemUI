using System.Globalization;
using XylemUI.Testing.XUnit;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The windows that another window owns (row MW1, design §6.0.1): Elements.Window on headless windows, under the rules AppCore gives
// every host. The real ones, which Windows keeps above their owner and hides with it, are in OwnedWindowRunTests.
public sealed class OwnedWindowTests
{
    private static readonly Context<string> Name = new("none");

    /// <summary>
    /// The signal opens and closes the window: it is in the headless app's list and not in the app's, its owner is the window its
    /// element is in, and closing it by the signal asks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose window holds a Window element, closed at first, whose content shows a text and registers a cleanup. Its Closing
    ///   records.
    ///
    /// Steps:
    /// - Write true; settle; write false; settle; write true again; settle.
    ///
    /// Expected:
    /// - Open: two headless windows, the second active, owned by the first, with no handle, and the text in its tree alone.
    ///   <c>XylemApp.Windows</c> holds the first alone.
    /// - Closed: one headless window, active; the cleanup ran, and Closing was not asked. The second opening is a new window.
    /// - The element takes no room: its box is empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Signal_OpensAndCloses_WithoutAsking()
    {
        Signal<bool> open = Signal.Create(false);
        int cleanups = 0;
        int asked = 0;
        var size = new LayoutSizeState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Window(
                    open,
                    () =>
                    {
                        Scope.OnCleanup(() => cleanups++);
                        return Elements.Text("inside");
                    },
                    new OwnedWindowOptions("owned") { Closing = _ => asked++ }
                )
                .LayoutSize(size)
        );
        HeadlessWindow main = app.Windows[0];

        open.Set(true);
        _ = app.PumpAndSettle();
        HeadlessWindow owned = app.Windows[1];

        Assert.Equal(2, app.Windows.Count);
        Assert.Same(main, owned.Owner);
        Assert.Null(owned.Handle);
        Assert.Null(main.Owner);
        Assert.Equal((false, true), (main.IsActive, owned.IsActive));
        Assert.False(owned.Find("inside").IsNone);
        Assert.Empty(main.FindAll("inside"));
        Assert.Same(main.Handle, Assert.Single(XylemApp.Windows));
        Assert.Equal(default, size.Size.Get());

        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.Same(main, Assert.Single(app.Windows));
        Assert.True(main.IsActive);
        Assert.Equal((1, 0), (cleanups, asked));
        Assert.Throws<InvalidOperationException>(() => owned.Find("inside"));

        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.NotSame(owned, app.Windows[1]);
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// A window whose signal is true from the start opens after its owner, which opened first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root whose Window element is open from the start, with an element of the same kind in its content.
    ///
    /// Steps:
    /// - Start the app; settle.
    ///
    /// Expected:
    /// - Three windows, each owned by the one before it, the last one active.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenFromTheStart_OpensAfterItsOwner()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(Signal.Create(true), () => Window(Signal.Create(true), Box)));
        _ = app.PumpAndSettle();

        Assert.Equal([null, app.Windows[0], app.Windows[1]], app.Windows.Select(window => window.Owner));
        Assert.Equal([false, false, true], app.Windows.Select(window => window.IsActive));
    }

    /// <summary>
    /// The user's close asks the window and then writes false to its signal; the question and the placement's notice run in the scope
    /// the element was made in, unlike the events of a top-level window's handle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Window element under a provided value, whose Closing reads the value and cancels while a flag is set, and whose
    ///   PlacementChanged reads it too. A handler of Closing of the main window's handle reads it as well.
    ///
    /// Steps:
    /// - Move the window; close it as the user with the flag set, then with the flag cleared. Close the main window as the user.
    ///
    /// Expected:
    /// - The value is read in both callbacks. PlacementChanged came once, with the new placement.
    /// - The cancelled close leaves the window open and the signal true; the other writes false.
    /// - In the handle's event, <see cref="Context{T}.Use"/> throws.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UsersClose_AsksInTheOpenersScope_AndWritesFalse()
    {
        Signal<bool> open = Signal.Create(true);
        var log = new List<string>();
        var placed = new List<WindowPlacement>();
        bool cancel = true;
        var options = new OwnedWindowOptions
        {
            Closing = question =>
            {
                log.Add(question.Reason + " " + Name.Use());
                question.Cancel = cancel;
            },
            PlacementChanged = placement =>
            {
                log.Add("placed " + Name.Use());
                placed.Add(placement);
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Name.Provide("opener", () => Window(open, Box, options)),
            new HeadlessOptions { QuitMode = QuitMode.Explicit }
        );
        HeadlessWindow owned = app.Windows[1];
        var moved = new WindowPlacement(new ScreenPoint(7, 8), 320, 240, WindowState.Normal);

        owned.MoveTo(moved);
        owned.Close();
        bool kept = open.Get();
        cancel = false;
        owned.Close();

        Assert.Equal([moved], placed);
        Assert.Equal(["placed opener", "User opener", "User opener"], log);
        Assert.True(kept);
        Assert.False(open.Get());
        HeadlessWindow main = Assert.Single(app.Windows);
        bool threw = false;
        main.Handle!.Closing += (_, _) => threw = Record.Exception(() => Name.Use()) is InvalidOperationException;
        main.Close();
        Assert.True(threw);
    }

    /// <summary>
    /// The part that declares a window takes it with it when the part goes, also inside an effect.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Window element, open, in a part of Show; its content holds another open one.
    ///
    /// Steps:
    /// - Turn the part's signal false; settle.
    ///
    /// Expected:
    /// - Only the main window is left, no question was asked, and the window's own signal stays true, as a popup's does.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PartThatGoes_ClosesItsWindows()
    {
        Signal<bool> part = Signal.Create(true);
        Signal<bool> open = Signal.Create(true);
        int asked = 0;
        var options = new OwnedWindowOptions { Closing = _ => asked++ };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Show(part, () => Window(open, () => Window(Signal.Create(true), Box, options), options))
        );
        _ = app.PumpAndSettle();
        int before = app.Windows.Count;

        part.Set(false);
        _ = app.PumpAndSettle();

        Assert.Equal(3, before);
        _ = Assert.Single(app.Windows);
        Assert.Equal(0, asked);
        Assert.True(open.Get());
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// Closing an owner asks the windows it owns first, the deepest first, in the order they opened, and closes in that order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A main window that owns "one" and "two"; "one" owns "deep". Each logs its question and its cleanup. "one" cancels while a flag is
    ///   set.
    ///
    /// Steps:
    /// - Close the main window with its handle with the flag set; then with the flag cleared.
    ///
    /// Expected:
    /// - First: deep, one, and two are asked with OwnerClosing, the main window is not, and all are open.
    /// - Then: the same, the main window with Code, and the cleanups deep, one, two, main; no window is left and the app ended with 0.
    ///   The signals are not written.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerCloses_AsksAndClosesTheOwnedFirst()
    {
        var log = new List<string>();
        bool cancel = true;
        Signal<bool> open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Scope.OnCleanup(() => log.Add("main gone"));
            return Column(Make("one", () => Make("deep", Box)), Make("two", Box));
        });
        _ = app.PumpAndSettle();
        WindowHandle main = app.Windows[0].Handle!;
        main.Closing += (_, question) => log.Add("main " + question.Reason);

        main.Close();

        Assert.Equal(["deep OwnerClosing", "one OwnerClosing", "two OwnerClosing"], log);
        Assert.Equal(4, app.Windows.Count);
        Assert.True(main.IsOpen);

        log.Clear();
        cancel = false;
        main.Close();
        _ = app.PumpAndSettle();

        Assert.Equal(
            ["deep OwnerClosing", "one OwnerClosing", "two OwnerClosing", "main Code", "deep gone", "one gone", "two gone", "main gone"],
            log
        );
        Assert.Empty(app.Windows);
        Assert.Equal(0, app.ExitCode);
        Assert.True(open.Get());
        app.AssertNoLeakedScopes();

        Element Make(string name, Func<Element> content) =>
            Window(
                open,
                () =>
                {
                    Scope.OnCleanup(() => log.Add(name + " gone"));
                    return content();
                },
                new OwnedWindowOptions(name)
                {
                    Closing = question =>
                    {
                        log.Add(name + " " + question.Reason);
                        question.Cancel = cancel && name == "one";
                    },
                }
            );
    }

    /// <summary>
    /// The app's quit asks an owned window with AppQuit, and one that cancels keeps every window open; inside an owned window's Closing,
    /// a quit and a close of its owner do nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A main window that owns an open one, whose Closing quits the app and closes the owner, logs the reason and the quit's answer,
    ///   and cancels while a flag is set.
    ///
    /// Steps:
    /// - Close the owned window as the user; quit; clear the flag; quit with 3.
    ///
    /// Expected:
    /// - The log: "User False", "AppQuit False", "AppQuit False". The first two leave both windows open; the last ends the app with 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Quit_AsksTheOwnedWindows()
    {
        var log = new List<string>();
        bool cancel = true;
        WindowHandle? main = null;
        var options = new OwnedWindowOptions
        {
            Closing = question =>
            {
                main!.Close();
                log.Add(question.Reason + " " + XylemApp.Quit(9));
                question.Cancel = cancel;
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(Signal.Create(true), Box, options));
        main = app.Windows[0].Handle;

        app.Windows[1].Close();
        bool ended = XylemApp.Quit(3);
        int left = app.Windows.Count;
        cancel = false;
        bool endedThen = XylemApp.Quit(3);

        Assert.Equal((false, 2, true), (ended, left, endedThen));
        Assert.Equal(["User False", "AppQuit False", "AppQuit False"], log);
        Assert.Equal(3, app.ExitCode);
        Assert.Empty(app.Windows);
    }

    /// <summary>
    /// The window has the locale, the values, and the OS's appearance of where it was declared, its own surface and controls, and the
    /// root wrapper around it as every window has.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose wrapper paints the window's surface with a color it counts up, and whose Window element is in a subtree in
    ///   French under a provided value. A top-level window is opened too.
    ///
    /// Steps:
    /// - Read the values in the owned window's root function. Change the OS's appearance.
    ///
    /// Expected:
    /// - The locale is the subtree's, the value the provided one, the appearance's signal the owner's, and it follows the change.
    /// - The surface and the controls are not the owner's; the title is the window's. Each of the three windows got its own color.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Root_InheritsTheOpener_ButTheWindowsOwnValues()
    {
        uint wrapped = 0;
        var french = Signal.Create(LocaleData.Root.WithLocale(Locale.Parse("fr")));
        IReadOnlySignal<SystemAppearance>? ofOwner = null;
        IReadOnlySignal<SystemAppearance>? ofOwned = null;
        WindowControls? ownersControls = null;
        WindowControls? controls = null;
        string seen = string.Empty;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                ofOwner = SystemAppearance.Current.Use();
                ownersControls = WindowControls.Current.Use();
                return Localization.Provide(french, () =>
                    Name.Provide("opener", () =>
                        Window(
                            Signal.Create(true),
                            () =>
                            {
                                ofOwned = SystemAppearance.Current.Use();
                                controls = WindowControls.Current.Use();
                                seen = Name.Use() + " " + Localization.Data.Use().Get().Locale;
                                return Box();
                            },
                            new OwnedWindowOptions("panel")
                        )
                    )
                );
            },
            new HeadlessOptions
            {
                RootWrapper = root =>
                {
                    WindowSurface.Current.Use().SetBackdrop(Color.FromRgb(++wrapped));
                    return Box(root());
                },
            }
        );
        _ = app.OpenWindow(Box);
        _ = app.PumpAndSettle();

        Assert.Equal("opener fr", seen);
        Assert.Same(ofOwner, ofOwned);
        Assert.NotSame(ownersControls, controls);
        Assert.Equal("panel", controls!.Title);
        Assert.Equal([Color.FromRgb(1), Color.FromRgb(2), Color.FromRgb(3)], app.Windows.Select(window => window.Backdrop!.Value));
    }

    /// <summary>
    /// The Fluent theme of an owned window begins as the one its owner asked for, not the subtree's, and what it asks for itself stays
    /// its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A light OS and an app wrapped by <see cref="FluentRoot.Wrap"/>, whose root asks for a dark theme; its Window element is in a
    ///   light subtree.
    ///
    /// Steps:
    /// - Open the owned window; read its theme; ask for a light theme in it.
    ///
    /// Expected:
    /// - The owned window's theme is dark at first and light after; the owner's title bar stays dark.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FluentTheme_BeginsAsTheOwnersRequest()
    {
        Signal<FluentTheme> dark = Signal.Create(FluentTheme.Create(ThemeVariant.Dark, Density.Standard, null));
        Signal<FluentTheme> light = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
        Signal<bool> asks = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
            {
                FluentTheme.RequestForWindow(dark);
                return FluentTheme.ProvideVariant(ThemeVariant.Light, () =>
                    Window(Signal.Create(true), () =>
                    {
                        _ = Effect.Create(() =>
                        {
                            if (asks.Get())
                            {
                                FluentTheme.RequestForWindow(light);
                            }
                        });
                        return Box();
                    })
                );
            },
            new HeadlessOptions { RootWrapper = FluentRoot.Wrap }
        );
        _ = app.PumpAndSettle();
        bool?[] before = [.. app.Windows.Select(window => window.DarkTitleBar)];

        asks.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal([true, true], before);
        Assert.Equal([true, false], app.Windows.Select(window => window.DarkTitleBar));
    }

    /// <summary>
    /// A window with no position opens in the middle of its owner, inside the screen where it fits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A screen of 1,000 × 800 at scale 2; the main window is 300 × 200 logical pixels, moved to the corner of the case.
    ///
    /// Steps:
    /// - Open a window of 100 × 50 with no position.
    ///
    /// Expected:
    /// - Its corner is the case's: half the difference of the sizes, in physical pixels, from the owner's, moved into the screen.
    /// </remarks>
    /// <param name="x">The owner's column.</param>
    /// <param name="y">The owner's row.</param>
    /// <param name="left">The window's column.</param>
    /// <param name="top">The window's row.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(100, 60, 300, 210)]
    [InlineData(-400, 700, 0, 700)]
    public async Task NoPosition_CentersOnTheOwner(int x, int y, int left, int top)
    {
        Signal<bool> open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Window(open, Box, new OwnedWindowOptions(Width: 100, Height: 50)),
            new HeadlessOptions
            {
                Width = 300,
                Height = 200,
                Scale = 2,
                Screen = new Rect(0, 0, 1000, 800),
            }
        );
        app.Windows[0].MoveTo(new WindowPlacement(new ScreenPoint(x, y), 300, 200, WindowState.Normal));

        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal(new ScreenPoint(left, top), app.Windows[1].Placement.Position);
    }

    /// <summary>
    /// The owner that is minimized has no place on the screen, so the window opens in the middle of the work area.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A screen of 1,000 × 800; the main window is 300 × 200 at (10, 20), and minimized.
    ///
    /// Steps:
    /// - Open a window of 100 × 50 with no position, and one of 1,200 × 50.
    ///
    /// Expected:
    /// - The corners are (450, 375) and (0, 375): the second is longer than the screen, and begins at its left edge.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoPosition_MinimizedOwner_CentersOnTheScreen()
    {
        Signal<bool> open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(
                    Window(open, Box, new OwnedWindowOptions(Width: 100, Height: 50)),
                    Window(open, Box, new OwnedWindowOptions(Width: 1200, Height: 50))
                ),
            new HeadlessOptions
            {
                Width = 300,
                Height = 200,
                Screen = new Rect(0, 0, 1000, 800),
            }
        );
        app.Windows[0].MoveTo(new WindowPlacement(new ScreenPoint(10, 20), 300, 200, WindowState.Minimized));

        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal([new ScreenPoint(450, 375), new ScreenPoint(0, 375)], app.Windows.Skip(1).Select(window => window.Placement.Position));
    }

    /// <summary>
    /// A window that cannot open is reported and leaves the signal true and its owner open; false and then true open it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose root wrapper throws while a flag is set, with a Window element whose signal is false.
    ///
    /// Steps:
    /// - Set the flag; write true; settle. Clear the flag; settle; write false and true in one batch; settle.
    ///
    /// Expected:
    /// - Flag set: one report, of the wrapper's exception and <see cref="ExceptionSource.Window"/>; the signal is true, and the owner is
    ///   the only window and is active.
    /// - Flag cleared: nothing opens by itself; after false and true the window is open, with no report, and no
    ///   scope is left at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WindowThatCannotOpen_IsReported_AndLeavesTheSignalTrue()
    {
        Signal<bool> open = Signal.Create(false);
        var failure = new InvalidOperationException("The wrapper failed.");
        bool fails = false;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Window(open, Box),
            new HeadlessOptions { RootWrapper = root => fails ? throw failure : root() }
        );

        fails = true;
        open.Set(true);
        _ = app.PumpAndSettle();
        ErrorReport report = Assert.Single(app.TakeExceptions());

        Assert.Same(failure, report.Exception);
        Assert.Equal(ExceptionSource.Window, report.Source);
        Assert.True(open.Get());
        Assert.True(Assert.Single(app.Windows).IsActive);

        fails = false;
        _ = app.PumpAndSettle();
        _ = Assert.Single(app.Windows);

        ReactiveRuntime.Batch(() =>
        {
            open.Set(false);
            open.Set(true);
        });
        _ = app.PumpAndSettle();

        Assert.Empty(app.TakeExceptions());
        Assert.Equal(2, app.Windows.Count);
        app.AssertNoLeakedScopes();
    }

    /// <summary>
    /// The state's signal goes both ways: its value when the window opens is the first state, the app's writes change the window, and
    /// the user's change is written back once and applied no second time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Window element with a state signal of the full screen, whose PlacementChanged records the state, and an effect that records
    ///   the signal's values.
    ///
    /// Steps:
    /// - Read the state; write normal; maximize as the user; close; write minimized to the signal; open again.
    ///
    /// Expected:
    /// - The states: full screen, normal, maximized, and minimized for the second window.
    /// - PlacementChanged came once for normal and once for maximized; the signal had each value once, and the OS was asked for a state
    ///   once, for normal: not for the user's change written back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StateSignal_GoesBothWays()
    {
        Signal<bool> open = Signal.Create(true);
        Signal<WindowState> state = Signal.Create(WindowState.FullScreen);
        var placed = new List<WindowState>();
        var values = new List<WindowState>();
        var options = new OwnedWindowOptions { State = state, PlacementChanged = placement => placed.Add(placement.State) };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            _ = Effect.Create(() => values.Add(state.Get()));
            return Window(open, Box, options);
        });
        _ = app.PumpAndSettle();
        WindowState first = app.Windows[1].Placement.State;

        state.Set(WindowState.Normal);
        _ = app.PumpAndSettle();
        WindowState written = app.Windows[1].Placement.State;
        app.Windows[1].MoveTo(app.Windows[1].Placement with { State = WindowState.Maximized });
        _ = app.PumpAndSettle();

        Assert.Equal((WindowState.FullScreen, WindowState.Normal), (first, written));
        Assert.Equal(1, ((HeadlessPlatformWindow)app.Windows[1].Core.Window).SetStateCalls);
        Assert.Equal(WindowState.Maximized, app.Windows[1].Placement.State);
        Assert.Equal([WindowState.Normal, WindowState.Maximized], placed);
        Assert.Equal([WindowState.FullScreen, WindowState.Normal, WindowState.Maximized], values);

        open.Set(false);
        _ = app.PumpAndSettle();
        state.Set(WindowState.Minimized);
        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal(WindowState.Minimized, app.Windows[1].Placement.State);
        Assert.Equal(2, placed.Count);
    }

    /// <summary>
    /// The owner of an open modal window takes no input until the last one closed; the owner of another window does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A main window with a button-like box that counts its presses, and two Window elements, modal or not.
    ///
    /// Steps:
    /// - Press the box; open both windows; press; close one; press; close the other; press.
    ///
    /// Expected:
    /// - Modal: only the first and the last press are counted. Not modal: all four.
    /// </remarks>
    /// <param name="modal">Whether the windows are modal.</param>
    /// <param name="expected">How many presses the owner takes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, 2)]
    [InlineData(false, 4)]
    public async Task Modal_TakesTheInputFromItsOwner(bool modal, int expected)
    {
        Signal<bool>[] open = [Signal.Create(false), Signal.Create(false)];
        int presses = 0;
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                box = Box().Width(50).Height(50).On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => presses++),
                Window(open[0], Box, new OwnedWindowOptions { IsModal = modal }),
                Window(open[1], Box, new OwnedWindowOptions { IsModal = modal })
            )
        );
        _ = app.PumpAndSettle();

        Press();
        open[0].Set(true);
        open[1].Set(true);
        Press();
        open[0].Set(false);
        Press();
        open[1].Set(false);
        Press();

        Assert.Equal(expected, presses);

        void Press()
        {
            _ = app.PumpAndSettle();
            app.Windows[0].Pointer.Click(box);
        }
    }

    /// <summary>
    /// A minimized owner hides the windows it owns: they run no frame until it is back, and none of them becomes active.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A main window that owns an open one, whose text reads a signal, and another top-level window opened before the owned one.
    ///
    /// Steps:
    /// - Activate and minimize the main window; change the signal and settle; set the main window normal and settle.
    ///
    /// Expected:
    /// - Minimized: the other top-level window is active, and the owned window presented nothing. Back: it presented once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MinimizedOwner_HidesTheOwned()
    {
        Signal<string> text = Signal.Create("a");
        Signal<bool> open = Signal.Create(false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(open, () => Elements.Text(text.Get)));
        HeadlessWindow other = app.OpenWindow(Box);
        open.Set(true);
        _ = app.PumpAndSettle();
        HeadlessWindow main = app.Windows[0];
        HeadlessWindow owned = app.Windows[2];
        int presents = owned.PresentCount;

        main.SetActive(true);
        main.Handle!.SetState(WindowState.Minimized);
        text.Set("b");
        _ = app.PumpAndSettle();
        int hidden = owned.PresentCount - presents;
        bool otherActive = other.IsActive;
        main.Handle!.SetState(WindowState.Normal);
        _ = app.PumpAndSettle();

        Assert.Equal((0, true), (hidden, otherActive));
        Assert.Equal(presents + 1, owned.PresentCount);
    }

    /// <summary>
    /// A window opened by an effect of another window's frame draws its first frame after that frame, and the options are checked when
    /// the element is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root whose box's laid-out width opens the window when it is above 0.
    ///
    /// Steps:
    /// - Start and settle. Make an element with a width of 0, and one with no app.
    ///
    /// Expected:
    /// - The window is open and presented, and no error was reported.
    /// - The bad size throws <see cref="ArgumentException"/> in the root function, which is reported.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OpenedInAFrame_DrawsAfterIt()
    {
        Signal<bool> open = Signal.Create(false);
        var size = new LayoutSizeState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            _ = Effect.Create(() => open.Set(size.Size.Get().Width > 0));
            return Column(Box().Width(10).Height(10).LayoutSize(size), Window(open, () => Elements.Text("x")));
        });
        _ = app.PumpAndSettle();

        Assert.Equal(2, app.Windows.Count);
        Assert.True(app.Windows[1].PresentCount > 0);
        Assert.Empty(app.TakeExceptions());

        _ = app.OpenWindow(() => Window(open, Box, new OwnedWindowOptions(Width: 0)));
        ErrorReport report = Assert.Single(app.TakeExceptions());
        _ = Assert.IsType<ArgumentException>(report.Exception);
        Assert.Throws<InvalidOperationException>(() => Window(open, Box));
    }

    /// <summary>
    /// A part of an owned window opens its file dialogs over that window, not over the owner, and they close with it (design §6.0.3,
    /// "持ち主" and "持ち主の窓が閉じる時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless window with a Window element, open, whose content reads <see cref="FileDialogs.Current"/>.
    ///
    /// Steps:
    /// - Open a file from the owned window's dialogs and pump; close the owned window with its signal and pump.
    ///
    /// Expected:
    /// - The request is over the owned window. The close ends the call with null and leaves no request.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FileDialog_OpensOverTheOwnedWindow()
    {
        Signal<bool> open = Signal.Create(true);
        IFileDialogs? dialogs = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(open, () =>
            {
                dialogs = FileDialogs.Current.Use();
                return Box();
            }));
        _ = app.PumpAndSettle();
        HeadlessWindow owned = app.Windows[1];

        Task<string?> opened = dialogs!.OpenFileAsync();
        _ = app.PumpAndSettle();
        HeadlessWindow over = Assert.Single(app.FileDialogs.Requests).Window;
        open.Set(false);
        _ = app.PumpAndSettle();

        Assert.Same(owned, over);
        Assert.Empty(app.FileDialogs.Requests);
        Assert.Null(await opened);
    }

    /// <summary>
    /// A window takes input again only after both its modal window and its file dialog closed, whichever closes first: the OS enables
    /// the window again when its dialog closes (design §6.0.3, "持ち主を使えなくすること").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless window with a modal Window element, open, and a file dialog of its own, open.
    ///
    /// Steps:
    /// - Close one of the two, then the other; pump after each.
    ///
    /// Expected:
    /// - The window takes no input until the second one closed.
    /// </remarks>
    /// <param name="dialogFirst">Whether the dialog closes first.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ModalAndFileDialog_EnableTheirOwnerAfterBothClosed(bool dialogFirst)
    {
        Signal<bool> open = Signal.Create(true);
        IFileDialogs? dialogs = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            dialogs = FileDialogs.Current.Use();
            return Window(open, Box, new OwnedWindowOptions { IsModal = true });
        });
        _ = app.PumpAndSettle();
        HeadlessWindow owner = app.Windows[0];
        Task<string?> opened = dialogs!.OpenFileAsync();
        _ = app.PumpAndSettle();
        bool atFirst = owner.TakesInput;

        CloseOne(dialogFirst);
        bool afterOne = owner.TakesInput;
        CloseOne(!dialogFirst);

        Assert.False(atFirst);
        Assert.False(afterOne);
        Assert.True(owner.TakesInput);
        Assert.Null(await opened);

        void CloseOne(bool dialog)
        {
            if (dialog)
            {
                Assert.Single(app.FileDialogs.Requests).Cancel();
            }
            else
            {
                open.Set(false);
            }

            _ = app.PumpAndSettle();
        }
    }

    /// <summary>
    /// A window given another owner is that one's from then on: it is hidden with it, closes with it, and stays open when the old owner
    /// closes (design §2.7, "別の窓へ移す時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two top-level windows, the first of which owns an open one, whose text reads a signal and whose Closing logs the reason. Its
    ///   scope is the app's, as that of a part that outlives the window it was made in.
    ///
    /// Steps:
    /// - Move the window to the second inside a batch, and read its owner there and after it. Minimize the first and write the text; set
    ///   it normal. The same with the second. Close the first, and then the second, with their handles.
    ///
    /// Expected:
    /// - The app's list has it under the second inside the batch already, and the OS's window after it.
    /// - It draws the text while the first is minimized, and not while the second is.
    /// - It is open after the first closed, which asks nothing, and the second's close asks it with OwnerClosing and closes it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerChanges_TheWindowFollowsTheNewOne()
    {
        var log = new List<WindowCloseReason>();
        Signal<string> text = Signal.Create("a");
        OwnedWindow block = null!;
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow first = app.Windows[0];
        HeadlessWindow second = app.OpenWindow(Box);
        _ = Scope.Run(AppCore.Current!.RootScope, () =>
            block = OwnedWindow.Create(
                first.Core,
                Signal.Create(true),
                () => Elements.Text(text.Get),
                new OwnedWindowOptions { Closing = question => log.Add(question.Reason) }
            )
        );
        _ = app.PumpAndSettle();
        HeadlessWindow owned = app.Windows[2];
        HeadlessWindow? before = owned.Owner;
        HeadlessWindow? inside = null;
        WindowHandle[] inList = [];

        ReactiveRuntime.Batch(() =>
        {
            block.MoveTo(second.Core);
            inList = [.. second.Handle!.Owns];
            inside = owned.Owner;
        });
        _ = app.PumpAndSettle();

        Assert.Equal((first, first, second), (before, inside, owned.Owner));
        Assert.Equal([owned.Core.Handle!], inList);
        Assert.Empty(first.Handle!.Owns);
        Assert.Equal((1, 0), (PresentsWhileMinimized(first, "b"), PresentsWhileMinimized(second, "c")));

        first.Handle.Close();
        _ = app.PumpAndSettle();
        Assert.Equal([second, owned], app.Windows);
        Assert.Empty(log);

        second.Handle!.Close();
        Assert.Empty(app.Windows);
        Assert.Equal([WindowCloseReason.OwnerClosing], log);

        int PresentsWhileMinimized(HeadlessWindow window, string written)
        {
            window.Handle!.SetState(WindowState.Minimized);
            _ = app.PumpAndSettle();
            int presents = owned.PresentCount;
            text.Set(written);
            _ = app.PumpAndSettle();
            int drawn = owned.PresentCount - presents;
            window.Handle.SetState(WindowState.Normal);
            _ = app.PumpAndSettle();
            return drawn;
        }
    }

    /// <summary>
    /// An open modal window stays with the window that waits for its answer when its part moves; opened again, it is the new owner's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two top-level windows, the first of which owns an open modal one.
    ///
    /// Steps:
    /// - Move the part to the second; close the modal window by its signal and open it again.
    ///
    /// Expected:
    /// - After the move: the modal window's owner is the first, which takes no input; the second does.
    /// - Closed: both do. Open again: its owner is the second, which takes no input; the first does.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerChanges_OpenModalWindowStaysUntilItCloses()
    {
        Signal<bool> open = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Window(open, Box, new OwnedWindowOptions { IsModal = true }));
        HeadlessWindow first = app.Windows[0];
        HeadlessWindow second = app.OpenWindow(Box);
        _ = app.PumpAndSettle();
        HeadlessWindow modal = app.Windows.Single(window => window.Owner is not null);

        modal.Core.Owned!.MoveTo(second.Core);
        _ = app.PumpAndSettle();
        Assert.Equal((first, false, true), (modal.Owner, first.TakesInput, second.TakesInput));

        open.Set(false);
        _ = app.PumpAndSettle();
        Assert.Equal((2, true, true), (app.Windows.Count, first.TakesInput, second.TakesInput));

        open.Set(true);
        _ = app.PumpAndSettle();
        Assert.Equal((second, true, false), (app.Windows[2].Owner, first.TakesInput, second.TakesInput));
    }

    /// <summary>
    /// A part whose new window fails to open, or closes before the modal window is answered, keeps the old owner: closed and opened
    /// again, its window is there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A top-level window that owns an open window, modal or not.
    ///
    /// Steps:
    /// - Move the part to another window: inside its root function, and fail it with a wrapper that throws afterwards; or one that is open,
    ///   and close it. Close the owned window by its signal and open it again.
    ///
    /// Expected:
    /// - The owner is the first window before and after, and the first takes input unless the window is open and modal.
    /// </remarks>
    /// <param name="modal">Whether the owned window is modal.</param>
    /// <param name="fails">Whether the other window fails to open, or opens and closes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task OwnerChanges_NewOneGoes_OpensAgainOverTheOldOne(bool modal, bool fails)
    {
        Signal<bool> open = Signal.Create(true);
        OwnedWindow block = null!;
        bool moves = false;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            Box,
            new HeadlessOptions
            {
                RootWrapper = root =>
                {
                    Element made = root();
                    if (moves)
                    {
                        block.MoveTo(UiWindow.Current!.Core!);
                    }

                    return moves && fails ? throw new InvalidOperationException("The wrapper failed.") : made;
                },
            }
        );
        HeadlessWindow first = app.Windows[0];
        _ = Scope.Run(AppCore.Current!.RootScope, () =>
            block = OwnedWindow.Create(first.Core, open, Box, new OwnedWindowOptions { IsModal = modal })
        );
        _ = app.PumpAndSettle();

        moves = true;
        if (fails)
        {
            _ = Assert.Throws<InvalidOperationException>(() => app.OpenWindow(Box));
        }
        else
        {
            app.OpenWindow(Box).Handle!.Close();
        }

        moves = false;
        _ = app.PumpAndSettle();
        HeadlessWindow? kept = app.Windows[1].Owner;
        open.Set(false);
        _ = app.PumpAndSettle();
        (int Count, bool TakesInput) closed = (app.Windows.Count, first.TakesInput);
        open.Set(true);
        _ = app.PumpAndSettle();

        Assert.Equal(first, kept);
        Assert.Equal((1, true), closed);
        Assert.Equal(2, app.Windows.Count);
        Assert.Equal((first, !modal), (app.Windows[1].Owner, first.TakesInput));
        Assert.Empty(app.TakeExceptions());
    }

    /// <summary>
    /// A part that moves while its window waits for the old owner to show opens it over the new one, once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open top-level window, and the root function of another, which declares an open window and moves it to the first.
    ///
    /// Steps:
    /// - Open the other one.
    ///
    /// Expected:
    /// - One owned window, whose owner is the first window; it opened inside the root function, before the other window had its handle.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerChanges_WindowThatWaits_OpensOverTheNewOne()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(Box);
        HeadlessWindow first = app.Windows[0];
        int inside = 0;

        HeadlessWindow second = app.OpenWindow(() =>
        {
            OwnedWindow.Create(UiWindow.Current!.Core!, Signal.Create(true), Box, new OwnedWindowOptions()).MoveTo(first.Core);
            inside = first.Handle!.Owns.Count;
            return Box();
        });
        _ = app.PumpAndSettle();

        Assert.Equal(1, inside);
        Assert.Equal(first, Assert.Single(app.Windows, window => window.Owner is not null).Owner);
        Assert.Empty(second.Handle!.Owns);
    }

    /// <summary>
    /// A part that the root function of a new window takes brings its open window along, once the new window is open; a new window that
    /// fails to open leaves it with the old owner.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A top-level window that owns an open one.
    ///
    /// Steps:
    /// - Open a window whose root function moves the part to itself, and whose wrapper throws after it or not.
    ///
    /// Expected:
    /// - Inside the root function the first window owns it. Afterwards the new window does, or, when the wrapper threw, still the first.
    /// </remarks>
    /// <param name="fails">Whether the wrapper throws.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnerChanges_ToAWindowThatOpens(bool fails)
    {
        bool failsNow = false;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Window(Signal.Create(true), Box),
            new HeadlessOptions
            {
                RootWrapper = root =>
                {
                    Element made = root();
                    return failsNow ? throw new InvalidOperationException("The wrapper failed.") : made;
                },
            }
        );
        _ = app.PumpAndSettle();
        HeadlessWindow first = app.Windows[0];
        HeadlessWindow owned = app.Windows[1];
        int inside = 0;
        failsNow = fails;
        HeadlessWindow? made = null;

        Exception? thrown = Record.Exception(() =>
            made = app.OpenWindow(() =>
            {
                owned.Core.Owned!.MoveTo(UiWindow.Current!.Core!);
                inside = first.Handle!.Owns.Count;
                return Box();
            })
        );
        _ = app.PumpAndSettle();

        Assert.Equal((fails, 1), (thrown is not null, inside));
        Assert.Equal(fails ? first : made, owned.Owner);
        Assert.Equal(fails ? 1 : 0, first.Handle!.Owns.Count);
    }
}
