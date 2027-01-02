using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Owned windows as Windows keeps them (row MW1, design §6.0.1, "Win32 の持ち主のある窓").
public sealed partial class AppRunTests
{
    /// <summary>
    /// Windows keeps an owned window above its owner and hides it while the owner is minimized, and its frames stop then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app whose window owns an open one with no position.
    ///
    /// Steps:
    /// - Activate the owner; minimize it; set it normal.
    ///
    /// Expected:
    /// - The owned window's owner is the window's HWND, and it is centered on it: the centers are at most 1 pixel apart, or the window
    ///   is at an edge of the work area.
    /// - With the owner active, the owned window is still above it.
    /// - Minimized, the owned window is not visible and runs no frame; back, it is visible and does.
    /// </remarks>
    [Fact]
    public void OwnedWindow_StaysAboveItsOwner_AndHidesWithIt() =>
        ui.Invoke(() =>
        {
            WindowHandle main = null!;
            WindowHandle owned = null!;
            bool above = false;
            (bool Visible, bool Runs) minimized = default;
            (bool Visible, bool Runs) back = default;
            _ = RunApp(
                () => main = XylemApp.OpenWindow(() => Window(Signal.Create(true), Box, new OwnedWindowOptions("owned", 200, 100)), Small),
                () =>
                {
                    owned = Assert.Single(main.Owns);
                    Assert.Equal((nint)Native(main).Hwnd, (nint)GetWindow(Native(owned).Hwnd, GW_OWNER));
                    AssertCentered(Native(owned).Hwnd, Native(main).Hwnd);
                    main.Activate();
                },
                () =>
                {
                    above = IsAbove(Native(owned).Hwnd, Native(main).Hwnd);
                    main.SetState(WindowState.Minimized);
                },
                () => minimized = (IsWindowVisible(Native(owned).Hwnd) != BOOL.FALSE, owned.Core.Window.IsShowing),
                () => main.SetState(WindowState.Normal),
                () => back = (IsWindowVisible(Native(owned).Hwnd) != BOOL.FALSE, owned.Core.Window.IsShowing)
            );

            Assert.True(above);
            Assert.Equal((false, false), minimized);
            Assert.Equal((true, true), back);
        });

    /// <summary>
    /// The hidden window that receives a tray icon's messages owns none of the app's windows, and keeps no app open: the app ends with
    /// its last window (design §6.0.3, "トレイ"; §6.0.1, "Win32 の持ち主のある窓").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An app of the default quit mode that adds a tray icon, which makes the hidden window, and then opens a window that owns an open
    ///   modal one. The owner and the owned window each handle an action.
    ///
    /// Steps:
    /// - Read the windows' owners. Put the hidden window in front, as the icon's menu does, and send the action as the menu does.
    ///   Close the owner from code.
    ///
    /// Expected:
    /// - The hidden window exists and is not visible. The window has no owner, and the owned window's is the window.
    /// - The owned window's handler alone took the action.
    /// - The app ended with 0 inside the close, before anything called Quit, and Run returned 0. The icon is gone.
    /// </remarks>
    [Fact]
    public void TrayIconsHiddenWindow_OwnsNoWindow_AndKeepsNoAppOpen() =>
        ui.Invoke(() =>
        {
            var log = new List<string>();
            WindowHandle main = null!;
            TrayIcon icon = null!;
            int? ended = null;
            int exitCode = RunApp(
                () =>
                {
                    icon = XylemApp.AddTrayIcon(new TrayIconOptions(ImageSource.FromBytes(new byte[] { 1 }), "Tray"));
                    main = XylemApp.OpenWindow(
                        () =>
                            Column(
                                    Window(
                                        Signal.Create(true),
                                        () => Box().OnAction((in ActionEvent<Ping> _) => log.Add("owned")),
                                        new OwnedWindowOptions("owned", 200, 100) { IsModal = true }
                                    )
                                )
                                .OnAction((in ActionEvent<Ping> _) => log.Add("owner")),
                        Small
                    );
                },
                () =>
                {
                    WindowHandle owned = Assert.Single(main.Owns);
                    HWND hidden = Win32SessionWindow.Current!.Hwnd;
                    Assert.NotEqual((nint)HWND.NULL, (nint)hidden);
                    Assert.Equal(BOOL.FALSE, IsWindowVisible(hidden));
                    Assert.Equal((nint)HWND.NULL, (nint)GetWindow(Native(main).Hwnd, GW_OWNER));
                    Assert.Equal((nint)Native(main).Hwnd, (nint)GetWindow(Native(owned).Hwnd, GW_OWNER));
                    _ = SetForegroundWindow(hidden);
                },
                () =>
                {
                    Assert.True(main.App.CanDispatch(new Ping()));
                    Assert.True(main.App.Dispatch(new Ping()));
                    main.Close();
                    ended = main.App.ExitCode;
                }
            );

            Assert.Equal(["owned"], log);
            Assert.Equal(0, ended);
            Assert.Equal(0, exitCode);
            Assert.False(icon.IsAdded);
        });

    /// <summary>
    /// Closing the active owned window by its signal, inside an effect, gives the owner its focus back after the flow; a modal window
    /// gives the owner its input back too, and the owner is the active window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a focused box that logs its focus, and an owned window, modal or not, that its signal opens.
    ///
    /// Steps:
    /// - In a batch, write true. In a batch, write false.
    ///
    /// Expected:
    /// - Open: the owner takes no input exactly when the window is modal, and lost the focus after the batch.
    /// - Closed: the owner takes input, is active, and got the focus after the batch.
    /// </remarks>
    /// <param name="modal">Whether the owned window is modal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnedWindow_ClosedInTheFlow_GivesTheFocusBackAfterIt(bool modal) =>
        ui.Invoke(() =>
        {
            var log = new List<string>();
            Signal<bool> open = Signal.Create(false);
            WindowHandle main = null!;
            bool enabledOpen = false;
            bool enabledClosed = false;
            bool active = false;
            _ = RunApp(
                () =>
                {
                    Element box = default;
                    main = XylemApp.OpenWindow(
                        () =>
                            Column(
                                box = Box()
                                    .Focusable()
                                    .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => Log("in"))
                                    .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => Log("out")),
                                Window(open, Box, new OwnedWindowOptions("owned", 200, 100) { IsModal = modal })
                            ),
                        Small
                    );
                    Assert.True(main.Core.Tree.MainWindow.Focus.Focus(box.Node));
                },
                () =>
                {
                    WatchActivation(main, "main", log);
                    log.Clear();
                },
                () => ReactiveRuntime.Batch(() => open.Set(true)),
                () => { },
                () =>
                {
                    enabledOpen = IsWindowEnabled(Native(main).Hwnd) != BOOL.FALSE;
                    ReactiveRuntime.Batch(() => open.Set(false));
                },
                () => { },
                () =>
                {
                    enabledClosed = IsWindowEnabled(Native(main).Hwnd) != BOOL.FALSE;
                    active = main.Core.Window.IsActive;
                }
            );

            Assert.Equal((!modal, true, true), (enabledOpen, enabledClosed, active));
            Assert.Equal(["out", "in"], log);

            void Log(string entry) => log.Add(entry);
        });

    /// <summary>
    /// The state's signal goes both ways on a real window, and a window it activates tells the focus after the flow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with a focused box that logs its focus, and an owned window with a focused box of its own and a state signal, normal at
    ///   first.
    ///
    /// Steps:
    /// - Activate the owner; in an effect, write the full screen; write normal; maximize the window as the OS does.
    ///
    /// Expected:
    /// - The placement has each state written, and the signal the one the OS set.
    /// - PlacementChanged came once for each of the three.
    /// - The write of the full screen gives "owner out" and "owned in", after the flow.
    /// </remarks>
    [Fact]
    public void OwnedWindow_StateSignal_GoesBothWays() =>
        ui.Invoke(() =>
        {
            var log = new List<string>();
            string[] moves = [];
            var placed = new List<WindowState>();
            Signal<WindowState> state = Signal.Create(WindowState.Normal);
            Signal<bool> asks = Signal.Create(false);
            WindowHandle main = null!;
            WindowHandle owned = null!;
            var options = new OwnedWindowOptions("owned", 200, 100) { State = state, PlacementChanged = placement => placed.Add(placement.State) };
            _ = RunApp(
                () =>
                {
                    Element box = default;
                    main = XylemApp.OpenWindow(
                        () =>
                        {
                            _ = Effect.Create(() =>
                            {
                                if (asks.Get())
                                {
                                    state.Set(WindowState.FullScreen);
                                }
                            });
                            return Column(box = Logged("owner"), Window(Signal.Create(true), () => Logged("owned"), options));
                        },
                        Small
                    );
                    Assert.True(main.Core.Tree.MainWindow.Focus.Focus(box.Node));
                },
                () =>
                {
                    owned = Assert.Single(main.Owns);
                    Element inner = new(owned.Core.Tree, owned.Core.Tree.Nodes.GetRef(owned.Core.RootNode).FirstChild);
                    Assert.True(owned.Core.Tree.MainWindow.Focus.Focus(inner.Node));
                    main.Activate();
                },
                () =>
                {
                    WatchActivation(main, "owner", log);
                    WatchActivation(owned, "owned", log);
                    log.Clear();
                    asks.Set(true);
                },
                () => { },
                () =>
                {
                    moves = [.. log];
                    Assert.Equal(WindowState.FullScreen, owned.Placement.State);
                    state.Set(WindowState.Normal);
                },
                () => { },
                () =>
                {
                    Assert.Equal(WindowState.Normal, owned.Placement.State);
                    _ = ShowWindow(Native(owned).Hwnd, SW.SW_SHOWMAXIMIZED);
                },
                () => { },
                () => Assert.Equal(WindowState.Maximized, owned.Placement.State)
            );

            Assert.Equal(WindowState.Maximized, state.Get());
            Assert.Equal([WindowState.FullScreen, WindowState.Normal, WindowState.Maximized], placed);
            Assert.Equal(["owner out", "owned in"], moves);

            Element Logged(string name) =>
                Box()
                    .Focusable()
                    .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => Log(name + " in"))
                    .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => Log(name + " out"));

            void Log(string entry) => log.Add(entry);
        });

    // Logs a change of the window's activation that the OS tells inside the reactive flow. It is read here, where the message comes in:
    // the focus manager runs the focus handlers in a batch of its own, so a handler is always in one.
    private static void WatchActivation(WindowHandle window, string name, List<string> log)
    {
        Win32Window native = Native(window);
        Action<bool> deliver = native.ActivationChanged!;
        native.ActivationChanged = active =>
        {
            if (ReactiveRuntime.IsInFlow)
            {
                log.Add(name + " told in the flow");
            }

            deliver(active);
        };
    }

    private static unsafe void AssertCentered(HWND window, HWND owner)
    {
        RECT inner;
        RECT outer;
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        Assert.NotEqual(0, (int)GetWindowRect(window, &inner));
        Assert.NotEqual(0, (int)GetWindowRect(owner, &outer));
        Assert.NotEqual(0, (int)GetMonitorInfoW(MonitorFromWindow(owner, MONITOR.MONITOR_DEFAULTTONEAREST), &info));
        RECT work = info.rcWork;
        Assert.True(
            Math.Abs(inner.left + inner.right - outer.left - outer.right) <= 2 || inner.left == work.left || inner.right == work.right,
            $"{inner.left}-{inner.right} in {outer.left}-{outer.right}"
        );
        Assert.True(
            Math.Abs(inner.top + inner.bottom - outer.top - outer.bottom) <= 2 || inner.top == work.top || inner.bottom == work.bottom,
            $"{inner.top}-{inner.bottom} in {outer.top}-{outer.bottom}"
        );
    }

    // Whether a window comes before another in the z order.
    private static bool IsAbove(HWND window, HWND other)
    {
        for (HWND at = GetWindow(other, GW_HWNDPREV); at != HWND.NULL; at = GetWindow(at, GW_HWNDPREV))
        {
            if (at == window)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Ping : IAction;
}
