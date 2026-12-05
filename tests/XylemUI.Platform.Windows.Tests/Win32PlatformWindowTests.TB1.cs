using TerraFX.Interop.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// Row TB1's first implementation PR on the Windows host (design §6.0.2, "変わる契約"): the window reports its title, its title bar,
// and whether it is maximized; minimize and maximize post the system menu's commands; WM_SIZE's maximized and restored kinds reach
// the core before the synchronous resize path; the activation reaches the window's controls; and the host refuses the title bar
// the tree draws until the second PR answers the OS's hit test.
public sealed partial class Win32PlatformWindowTests
{
    /// <summary>
    /// The window reports the title and the title bar it was opened with, and the core's controls take them; the host refuses the
    /// title bar the tree draws and opens no window for it (design §6.0.2, "実装の PR": the second PR draws it).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A Windows host whose windows draw on WARP, and two window cores.
    ///
    /// Steps:
    /// - Open a window titled "Custom" with <see cref="TitleBarKind.Custom"/> for the first core. Open a hidden window titled
    ///   "Notes" with <see cref="TitleBarKind.System"/> for the second, connect the core to it, and read the window and the core's
    ///   controls.
    ///
    /// Expected:
    /// - The first open throws <see cref="ArgumentOutOfRangeException"/> for <c>titleBar</c>; the second opens (no window was
    ///   counted open). The window and the controls report "Notes" and <see cref="TitleBarKind.System"/>.
    /// </remarks>
    [Fact]
    public void OpenWindow_ReportsItsTitleAndTitleBar_AndRefusesTheCustomOneForNow() =>
        ui.Invoke(() =>
        {
            using var app = new Win32PlatformApp { UseWarp = true };
            using var first = new WindowCore(null, app.Settings, app.Clipboard, null, null);
            using var second = new WindowCore(null, app.Settings, app.Clipboard, null, null);
            Exception? thrown = Record.Exception(() => app.OpenWindow(first, "Custom", 200, 100, TitleBarKind.Custom));

            IPlatformWindow window = app.OpenWindow(second, "Notes", 200, 100, TitleBarKind.System);
            second.Connect(window, new GlyphAtlas(static () => new DirectWriteGlyphRasterizer(), threads: 1), Color.FromRgb(0xFFFFFF));

            ArgumentOutOfRangeException refused = Assert.IsType<ArgumentOutOfRangeException>(thrown);
            Assert.Equal("titleBar", refused.ParamName);
            Assert.Equal(("Notes", TitleBarKind.System), (window.Title, window.TitleBar));
            Assert.Equal(("Notes", TitleBarKind.System), (second.Controls.Title, second.Controls.TitleBar));
        });

    /// <summary>
    /// Minimize and ToggleMaximize post the system menu's commands to the window and return at once (design §6.0.2, decided in PR
    /// #1012's question 10): <c>SC_MINIMIZE</c>, and <c>SC_MAXIMIZE</c> or <c>SC_RESTORE</c> by whether the window is maximized,
    /// which <see cref="IPlatformWindow.IsMaximized"/> reads (<c>IsZoomed</c>). After the window is destroyed they post nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A core mounted in a hidden window on WARP, with a box; no loop runs.
    ///
    /// Steps:
    /// - Call Minimize, then ToggleMaximize; take each posted <c>WM_SYSCOMMAND</c> off the queue. Set <c>WS_MAXIMIZE</c> on the
    ///   window's style, which <c>IsZoomed</c> reads, without showing it; read IsMaximized; call ToggleMaximize and take the message.
    ///   Destroy the window; call both and read IsMaximized.
    ///
    /// Expected:
    /// - <c>SC_MINIMIZE</c>, <c>SC_MAXIMIZE</c>; IsMaximized is true with the style; <c>SC_RESTORE</c>. After the window is
    ///   destroyed: nothing throws, and IsMaximized is false.
    /// </remarks>
    [Fact]
    public void MinimizeAndToggleMaximize_PostTheSystemMenusCommands() =>
        ui.Invoke(() =>
        {
            (WindowCore core, Win32PlatformWindow window) = Open(Elements.Box);
            using (core)
            {
                HWND hwnd = window.Window.Hwnd;
                window.Minimize();
                nuint minimize = TakeSysCommand(hwnd);
                window.ToggleMaximize();
                nuint maximize = TakeSysCommand(hwnd);
                _ = SetWindowLongPtrW(hwnd, GWL.GWL_STYLE, GetWindowLongPtrW(hwnd, GWL.GWL_STYLE) | WS.WS_MAXIMIZE);
                bool zoomed = window.IsMaximized;
                window.ToggleMaximize();
                nuint restore = TakeSysCommand(hwnd);
                window.Window.Dispose();
                Exception? afterDestroy = Record.Exception(() =>
                {
                    window.Minimize();
                    window.ToggleMaximize();
                });

                Assert.Equal((nuint)SC.SC_MINIMIZE, minimize);
                Assert.Equal((nuint)SC.SC_MAXIMIZE, maximize);
                Assert.True(zoomed);
                Assert.Equal((nuint)SC.SC_RESTORE, restore);
                Assert.Null(afterDestroy);
                Assert.False(window.IsMaximized);
            }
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
            (WindowCore core, Win32PlatformWindow window) = Open(Elements.Box);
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
            (WindowCore core, Win32PlatformWindow window) = Open(Elements.Box);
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

    // Takes the WM_SYSCOMMAND posted to the window off its queue, undispatched, and returns its command; 0 when none was posted.
    private static unsafe nuint TakeSysCommand(HWND hwnd)
    {
        MSG message;
        return PeekMessageW(&message, hwnd, WM.WM_SYSCOMMAND, WM.WM_SYSCOMMAND, PM.PM_REMOVE) != BOOL.FALSE ? message.wParam : 0;
    }
}
