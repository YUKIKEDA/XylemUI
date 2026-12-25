using TerraFX.Interop.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// Row TB1's first implementation PR on the Windows host (design §6.0.2, "変わる契約"): the window reports its title, its title bar,
// and whether it is maximized; minimize posts the system menu's command, and maximize a request decided when the loop handles it;
// WM_SIZE's maximized and restored kinds reach the core before the synchronous resize path, and after a synchronous render that
// is running, as the activation does; and the host opens a window with either title bar.
public sealed partial class Win32PlatformWindowTests
{
    /// <summary>
    /// The window reports the title and the title bar it was opened with, and the core's controls take them; the host opens a window
    /// whose tree draws its title bar (design §6.0.2, "実装の PR" 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, and two window cores.
    ///
    /// Steps:
    /// - Open a hidden window titled "Notes" with <see cref="TitleBarKind.Custom"/> for the first core, connect the core to it, read
    ///   the window and the core's controls, and dispose the core. Open one titled "Plain" with <see cref="TitleBarKind.System"/>
    ///   for the second, and read the same.
    ///
    /// Expected:
    /// - ("Notes", Custom) for the first window, its native window, and the controls; ("Plain", System) for the second.
    /// </remarks>
    [Fact]
    public void OpenWindow_ReportsItsTitleAndTitleBar() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            var first = new WindowCore(null, app.Settings, app.Clipboard, null, null, null);
            using var second = new WindowCore(null, app.Settings, app.Clipboard, null, null, null);
            (string, TitleBarKind) custom;
            (string, TitleBarKind) customNative;
            (string, TitleBarKind) customControls;
            using (first)
            {
                IPlatformWindow window = app.OpenWindow(
                    first,
                    new WindowSpec
                    {
                        Title = "Notes",
                        Width = 200,
                        Height = 100,
                        TitleBar = TitleBarKind.Custom,
                    }
                );
                first.Connect(window, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1), Color.FromRgb(0xFFFFFF));
                custom = (window.Title, window.TitleBar);
                customNative = (window.Title, ((Win32PlatformWindow)window).Window.TitleBar);
                customControls = (first.Controls.Title, first.Controls.TitleBar);
            }

            IPlatformWindow plain = app.OpenWindow(
                second,
                new WindowSpec
                {
                    Title = "Plain",
                    Width = 200,
                    Height = 100,
                }
            );
            second.Connect(plain, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1), Color.FromRgb(0xFFFFFF));

            Assert.Equal(("Notes", TitleBarKind.Custom), custom);
            Assert.Equal(("Notes", TitleBarKind.Custom), customNative);
            Assert.Equal(("Notes", TitleBarKind.Custom), customControls);
            Assert.Equal(("Plain", TitleBarKind.System), (plain.Title, plain.TitleBar));
            Assert.Equal(("Plain", TitleBarKind.System), (second.Controls.Title, second.Controls.TitleBar));
        });

    /// <summary>
    /// Minimize posts the system menu's command to the window and returns at once (design §6.0.2, decided in PR #1012's question
    /// 10); ToggleMaximize posts the window's own request, which is decided when the loop handles it (decided in PR #1066's review,
    /// finding O4). <see cref="IPlatformWindow.IsMaximized"/> reads <c>IsZoomed</c>. After the window is destroyed they post
    /// nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; no loop runs.
    ///
    /// Steps:
    /// - Call Minimize and take the posted <c>WM_SYSCOMMAND</c> off the queue. Call ToggleMaximize and take the window's request
    ///   off the queue, and see that no <c>WM_SYSCOMMAND</c> was posted. Set <c>WS_MAXIMIZE</c> on the window's style, which
    ///   <c>IsZoomed</c> reads, without showing it; read IsMaximized. Destroy the window; call both and read IsMaximized.
    ///
    /// Expected:
    /// - <c>SC_MINIMIZE</c>; one request and no command; IsMaximized is true with the style. After the window is destroyed:
    ///   nothing throws, nothing is posted, and IsMaximized is false.
    /// </remarks>
    [Fact]
    public void Minimize_PostsTheSystemMenusCommand_AndToggleMaximize_PostsTheWindowsRequest() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                HWND hwnd = window.Window.Hwnd;
                window.Minimize();
                nuint minimize = TakeSysCommand(hwnd);
                window.ToggleMaximize();
                int requests = TakeToggleRequests(hwnd, dispatch: false);
                nuint commandOfToggle = TakeSysCommand(hwnd);
                _ = SetWindowLongPtrW(hwnd, GWL.GWL_STYLE, GetWindowLongPtrW(hwnd, GWL.GWL_STYLE) | WS.WS_MAXIMIZE);
                bool zoomed = window.IsMaximized;
                window.Window.Dispose();
                Exception? afterDestroy = Record.Exception(() =>
                {
                    window.Minimize();
                    window.ToggleMaximize();
                });

                Assert.Equal((nuint)SC.SC_MINIMIZE, minimize);
                Assert.Equal(1, requests);
                Assert.Equal(0u, commandOfToggle);
                Assert.True(zoomed);
                Assert.Null(afterDestroy);
                Assert.Equal((0, 0u), (TakeToggleRequests(hwnd, dispatch: false), TakeSysCommand(hwnd)));
                Assert.False(window.IsMaximized);
            }
        });

    /// <summary>
    /// ToggleMaximize reads the window's state when the loop handles the request, not when it is made (design §6.0.2, "操作",
    /// decided in PR #1066's review, finding O4): two requests made before the loop runs maximize and then restore the window, as
    /// two clicks of the button do.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a window on WARP, with a box, shown normal.
    ///
    /// Steps:
    /// - Call ToggleMaximize twice; then handle the requests one by one, reading whether the window is maximized after each.
    ///
    /// Expected:
    /// - Two requests; maximized after the first, restored after the second; the core's IsMaximized follows: true, then false.
    /// </remarks>
    [Fact]
    public void ToggleMaximize_TwiceBeforeTheLoopRuns_MaximizesAndThenRestores() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                HWND hwnd = window.Window.Hwnd;
                _ = ShowWindow(hwnd, SW.SW_SHOWNORMAL);
                window.ToggleMaximize();
                window.ToggleMaximize();
                var states = new List<(bool Zoomed, bool Core)>();

                int first = TakeToggleRequests(hwnd, dispatch: true, limit: 1);
                states.Add((IsZoomed(hwnd) != BOOL.FALSE, core.Controls.IsMaximized.Get()));
                int second = TakeToggleRequests(hwnd, dispatch: true, limit: 1);
                states.Add((IsZoomed(hwnd) != BOOL.FALSE, core.Controls.IsMaximized.Get()));

                Assert.Equal((1, 1), (first, second));
                Assert.Equal([(true, true), (false, false)], states);
            }
        });

    /// <summary>
    /// A minimized window turns to the other of the two states it was in before it was minimized (design §6.0.2, "操作", decided in
    /// PR #1066's review, finding O4): minimized from maximized, the request restores it to normal; minimized from normal, it
    /// maximizes it. <c>IsZoomed</c> is false while the window is minimized, and the placement keeps whether it returns maximized.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a window on WARP, with a box.
    ///
    /// Steps:
    /// - Show it maximized, minimize it, call ToggleMaximize and handle the request; read whether it is minimized and maximized.
    ///   Minimize it again (now from normal), call ToggleMaximize and handle the request; read the same.
    ///
    /// Expected:
    /// - Minimized, IsMaximized (<c>IsZoomed</c>) is false. The first: neither minimized nor maximized, and the core's IsMaximized
    ///   is false. The second: maximized, not minimized, and
    ///   the core's IsMaximized is true.
    /// </remarks>
    [Fact]
    public void ToggleMaximize_OfAMinimizedWindow_TurnsToTheOtherStateItWasIn() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                HWND hwnd = window.Window.Hwnd;
                _ = ShowWindow(hwnd, SW.SW_SHOWMAXIMIZED);
                _ = ShowWindow(hwnd, SW.SW_MINIMIZE);
                bool minimizedFromMaximized = IsIconic(hwnd) != BOOL.FALSE;
                bool zoomedWhileMinimized = window.IsMaximized;
                window.ToggleMaximize();
                _ = TakeToggleRequests(hwnd, dispatch: true);
                (bool Iconic, bool Zoomed, bool Core) fromMaximized = (
                    IsIconic(hwnd) != BOOL.FALSE,
                    IsZoomed(hwnd) != BOOL.FALSE,
                    core.Controls.IsMaximized.Get()
                );
                _ = ShowWindow(hwnd, SW.SW_MINIMIZE);
                window.ToggleMaximize();
                _ = TakeToggleRequests(hwnd, dispatch: true);
                (bool Iconic, bool Zoomed, bool Core) fromNormal = (
                    IsIconic(hwnd) != BOOL.FALSE,
                    IsZoomed(hwnd) != BOOL.FALSE,
                    core.Controls.IsMaximized.Get()
                );

                Assert.True(minimizedFromMaximized);
                Assert.False(zoomedWhileMinimized);
                Assert.Equal((false, false, false), fromMaximized);
                Assert.Equal((false, true, true), fromNormal);
            }
        });

    /// <summary>
    /// A request that cannot be posted throws, and does not vanish with no sign (PR #1066's review, finding O8): the thread's
    /// message queue holds 10,000 messages by default.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; the thread's queue filled with a message of the application's
    ///   range until a post fails.
    ///
    /// Steps:
    /// - Call Minimize, ToggleMaximize, and RequestClose; then empty the queue.
    ///
    /// Expected:
    /// - Each throws <see cref="System.ComponentModel.Win32Exception"/>.
    /// </remarks>
    [Fact]
    public unsafe void Requests_WhenTheQueueIsFull_Throw() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                const uint Filler = WM.WM_APP + 50;
                HWND hwnd = window.Window.Hwnd;
                int posted = 0;
                while (posted < 100_000 && PostMessageW(hwnd, Filler, 0, 0) != BOOL.FALSE)
                {
                    posted++;
                }

                Exception? minimize = Record.Exception(window.Minimize);
                Exception? toggle = Record.Exception(window.ToggleMaximize);
                Exception? close = Record.Exception(window.RequestClose);
                MSG message;
                while (PeekMessageW(&message, hwnd, Filler, Filler, PM.PM_REMOVE) != BOOL.FALSE) { }

                Assert.InRange(posted, 1, 99_999);
                Assert.IsType<System.ComponentModel.Win32Exception>(minimize);
                Assert.IsType<System.ComponentModel.Win32Exception>(toggle);
                Assert.IsType<System.ComponentModel.Win32Exception>(close);
            }
        });

    /// <summary>
    /// The window refuses, in its constructor, a value that is no title bar (PR #1066's review, finding O8): the benchmark's scene
    /// and the tests make the window directly, not through the host's OpenWindow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host's settings and a window core.
    ///
    /// Steps:
    /// - Make a window with the value 7.
    ///
    /// Expected:
    /// - It throws <see cref="ArgumentOutOfRangeException"/> for <c>titleBar</c>.
    /// </remarks>
    [Fact]
    public void Constructor_RefusesAValueThatIsNoTitleBar() =>
        ui.Invoke(() =>
        {
            using var settings = new Win32PlatformSettings();
            using var core = new WindowCore(null, settings, null, null, null, null);

            Exception? undefined = Record.Exception(() => new Win32PlatformWindow(core, settings, "x", 200, 100, titleBar: (TitleBarKind)7));

            Assert.Equal("titleBar", Assert.IsType<ArgumentOutOfRangeException>(undefined).ParamName);
        });

    /// <summary>
    /// <c>WM_SIZE</c>'s maximized and restored kinds tell the core whether the window is maximized before the synchronous resize path
    /// runs the frame of the same size (design §6.0.2, "状態の値"); a minimized one tells nothing, and the value stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; the window's notice of the maximized state and its synchronous
    ///   render wrapped so that each call is logged before it is passed on.
    ///
    /// Steps:
    /// - Send <c>WM_SIZE</c> with <c>SIZE_MAXIMIZED</c> and 300 x 200, then <c>SIZE_MINIMIZED</c> and 0 x 0, then
    ///   <c>SIZE_RESTORED</c> and 200 x 100; read the controls' IsMaximized after each.
    ///
    /// Expected:
    /// - The log: "maximized True", "render 300", "maximized False", "render 200". IsMaximized: true, true, false.
    /// </remarks>
    [Fact]
    public void SizeMessage_MaximizedAndRestored_ReachTheCoreBeforeTheFrame() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                Win32Window native = window.Window;
                var log = new List<string>();
                Action<bool> maximized = native.MaximizedChanged!;
                Action<Win32Window, int, int> render = native.SynchronousRender!;
                native.MaximizedChanged = value =>
                {
                    log.Add($"maximized {value}");
                    maximized(value);
                };
                native.SynchronousRender = (w, width, height) =>
                {
                    log.Add($"render {width}");
                    render(w, width, height);
                };
                var values = new List<bool>();

                _ = SendMessageW(native.Hwnd, WM.WM_SIZE, SIZE_MAXIMIZED, (200 << 16) | 300);
                values.Add(core.Controls.IsMaximized.Get());
                _ = SendMessageW(native.Hwnd, WM.WM_SIZE, SIZE_MINIMIZED, 0);
                values.Add(core.Controls.IsMaximized.Get());
                _ = SendMessageW(native.Hwnd, WM.WM_SIZE, SIZE_RESTORED, (100 << 16) | 200);
                values.Add(core.Controls.IsMaximized.Get());

                Assert.Equal(["maximized True", "render 300", "maximized False", "render 200"], log);
                Assert.Equal([true, true, false], values);
            }
        });

    /// <summary>
    /// The window's activation reaches the core's controls as well as its input (design §6.0.2, "状態の値"), and the notice of the
    /// maximized state is the core's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box.
    ///
    /// Steps:
    /// - Send <c>WM_ACTIVATE</c> with <c>WA_ACTIVE</c>, then with <c>WA_INACTIVE</c>, reading the controls' IsActive after each.
    ///
    /// Expected:
    /// - The notices of the activation and of the maximized state are bound to the core. IsActive is true, then false.
    /// </remarks>
    [Fact]
    public void Attach_BindsTheActivationAndTheMaximizedStateToTheCore() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                Win32Window native = window.Window;
                _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_ACTIVE, 0);
                bool activeAfterFirst = core.Controls.IsActive.Get();
                _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_INACTIVE, 0);
                bool activeAfterSecond = core.Controls.IsActive.Get();

                Assert.Same(core, native.ActivationChanged!.Target);
                Assert.Same(core, native.MaximizedChanged!.Target);
                Assert.True(activeAfterFirst);
                Assert.False(activeAfterSecond);
            }
        });

    /// <summary>
    /// <c>WM_SIZE</c>'s maximized and restored kinds that come during a synchronous render wait for its end (design §6.0.2, "状態の
    /// 値", decided again in PR #1066's review, finding B1): the core is in a frame, and the notice writes a signal. One notice
    /// waits, with the latest value, and comes before the render of the pending size, so that the render draws with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; the window's notice of the maximized state and its synchronous
    ///   render wrapped so that each call is logged before it is passed on.
    ///
    /// Steps:
    /// - Enter a synchronous render; send <c>WM_SIZE</c> with <c>SIZE_RESTORED</c> and 250 x 150, then with <c>SIZE_MAXIMIZED</c>
    ///   and 300 x 200; log "frame" and read the controls' IsMaximized; end the render.
    ///
    /// Expected:
    /// - The log: "frame", "maximized True", "render 300": one notice with the latest value, then the nested resize, once, at the
    ///   latest size. IsMaximized was false inside the render and is true after it.
    /// </remarks>
    [Fact]
    public void SizeMessage_DuringASynchronousRender_ReachesTheCoreAfterTheFrame() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                Win32Window native = window.Window;
                var log = new List<string>();
                Action<bool> maximized = native.MaximizedChanged!;
                Action<Win32Window, int, int> render = native.SynchronousRender!;
                native.MaximizedChanged = value =>
                {
                    log.Add($"maximized {value}");
                    maximized(value);
                };
                native.SynchronousRender = (w, width, height) =>
                {
                    log.Add($"render {width}");
                    render(w, width, height);
                };
                bool inside;

                using (SynchronousRenderGuard.Enter())
                {
                    _ = SendMessageW(native.Hwnd, WM.WM_SIZE, SIZE_RESTORED, (150 << 16) | 250);
                    _ = SendMessageW(native.Hwnd, WM.WM_SIZE, SIZE_MAXIMIZED, (200 << 16) | 300);
                    log.Add("frame");
                    inside = core.Controls.IsMaximized.Get();
                }

                Assert.Equal(["frame", "maximized True", "render 300"], log);
                Assert.False(inside);
                Assert.True(core.Controls.IsMaximized.Get());
            }
        });

    /// <summary>
    /// <c>WM_ACTIVATE</c> that comes during a synchronous render waits for its end (design §6.0.2, "状態の値", decided in PR #1066's
    /// review, finding B2): the core is in a frame, and the notice writes a signal and closes popups. Each notice keeps its own
    /// value, in order, so that an inactive notice still closes what it closes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box, made active by a <c>WM_ACTIVATE</c> with <c>WA_ACTIVE</c> before
    ///   the render: <c>DefWindowProc</c> gives it the focus then, which activates it for real, so that the messages sent during the
    ///   render cause no activation of their own. The window's notice of the activation wrapped so that each call is logged before
    ///   it is passed on.
    ///
    /// Steps:
    /// - Enter a synchronous render; send <c>WM_ACTIVATE</c> with <c>WA_INACTIVE</c>, then <c>WA_CLICKACTIVE</c>, then
    ///   <c>WA_INACTIVE</c>; log "frame" and read the controls' IsActive; end the render.
    ///
    /// Expected:
    /// - The log: "frame", "active False", "active True", "active False". IsActive was true inside the render and is false after
    ///   it.
    /// </remarks>
    [Fact]
    public void ActivateMessage_DuringASynchronousRender_ReachesTheCoreAfterTheFrame() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(Elements.Box);
            using (hostSettings)
            using (core)
            {
                Win32Window native = window.Window;
                _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_ACTIVE, 0);
                var log = new List<string>();
                Action<bool> activation = native.ActivationChanged!;
                native.ActivationChanged = value =>
                {
                    log.Add($"active {value}");
                    activation(value);
                };
                bool inside;

                using (SynchronousRenderGuard.Enter())
                {
                    _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_INACTIVE, 0);
                    _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_CLICKACTIVE, 0);
                    _ = SendMessageW(native.Hwnd, WM.WM_ACTIVATE, WA_INACTIVE, 0);
                    log.Add("frame");
                    inside = core.Controls.IsActive.Get();
                }

                Assert.Equal(["frame", "active False", "active True", "active False"], log);
                Assert.True(inside);
                Assert.False(core.Controls.IsActive.Get());
            }
        });

    /// <summary>
    /// A window whose tree draws its title bar answers the OS's hit test with the tree's marks, and a press over a button reaches the
    /// tree through the window control's input, past a modal popup's backdrop (design §6.0.2, "当たり判定" and "クライアント領域でない所の
    /// 入力"): the host binds both to the core when it attaches the window, and lets go of them when it is disposed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP with the title bar the tree draws: a bar 30 high marked Drag, holding a box of
    ///   40 x 30 at its right end marked Close, which counts its presses.
    ///
    /// Steps:
    /// - Show the window; send <c>WM_NCHITTEST</c> at the client points (20, 20) and (180, 20); send <c>WM_NCLBUTTONDOWN</c> over the
    ///   close box. Dispose the core and read the native window's bindings.
    ///
    /// Expected:
    /// - <c>HTCAPTION</c> and <c>HTCLOSE</c>; the close box counted 1 press; after the dispose, both bindings are null.
    /// </remarks>
    [Fact]
    public void Attach_BindsTheHitTestAndTheWindowControlInputToTheCore() =>
        ui.Invoke(() =>
        {
            int presses = 0;
            (WindowCore core, Win32PlatformWindow window, Win32PlatformSettings hostSettings) = Open(
                () =>
                    Elements
                        .Row(
                            Elements.Box().Width(160),
                            Elements
                                .Box()
                                .Width(40)
                                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => presses++)
                                .WindowControlArea(WindowControlArea.Close)
                        )
                        .Width(200)
                        .Height(30)
                        .WindowControlArea(WindowControlArea.Drag),
                titleBar: TitleBarKind.Custom
            );
            Win32Window native = window.Window;
            nint drag;
            nint close;
            using (hostSettings)
            using (core)
            {
                native.Show();
                float scale = window.ScaleFactor;
                drag = SendMessageW(native.Hwnd, WM.WM_NCHITTEST, 0, Screen(native.Hwnd, (int)(20 * scale), (int)(20 * scale)));
                nint closePoint = Screen(native.Hwnd, (int)(180 * scale), (int)(20 * scale));
                close = SendMessageW(native.Hwnd, WM.WM_NCHITTEST, 0, closePoint);
                _ = SendMessageW(native.Hwnd, WM.WM_NCLBUTTONDOWN, HTCLOSE, closePoint);
            }

            Assert.Equal((HTCAPTION, HTCLOSE), (drag, close));
            Assert.Equal(1, presses);
            Assert.Null(native.WindowControlHitTest);
            Assert.Null(native.WindowControlInputReceived);
        });

    // A client point as a message's screen point.
    private static unsafe nint Screen(HWND hwnd, int x, int y)
    {
        var point = new POINT { x = x, y = y };
        _ = ClientToScreen(hwnd, &point);
        return (nint)(((uint)(ushort)(short)point.y << 16) | (ushort)(short)point.x);
    }

    // Takes the window's ToggleMaximize requests off its queue, up to the limit, and dispatches each when asked; returns how many.
    private static unsafe int TakeToggleRequests(HWND hwnd, bool dispatch, int limit = int.MaxValue)
    {
        int taken = 0;
        MSG message;
        while (taken < limit && PeekMessageW(&message, hwnd, Win32Window.WmToggleMaximize, Win32Window.WmToggleMaximize, PM.PM_REMOVE) != BOOL.FALSE)
        {
            taken++;
            if (dispatch)
            {
                _ = DispatchMessageW(&message);
            }
        }

        return taken;
    }

    // Takes the WM_SYSCOMMAND posted to the window off its queue, undispatched, and returns its command; 0 when none was posted.
    private static unsafe nuint TakeSysCommand(HWND hwnd)
    {
        MSG message;
        return PeekMessageW(&message, hwnd, WM.WM_SYSCOMMAND, WM.WM_SYSCOMMAND, PM.PM_REMOVE) != BOOL.FALSE ? message.wParam : 0;
    }
}
