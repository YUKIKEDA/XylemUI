using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The smallest and the largest size of a Win32 window (row MW1, design §6.0.1, "窓の大きさの範囲"): what Windows keeps when it is asked
// for another size, the maximized window, a change while the window is open, and the window whose size the user cannot change. The
// tests open windows on screen.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32WindowSizeLimitsTests(UiThreadFixture ui)
{
    private const int Width = 320;
    private const int Height = 200;

    // STATE_SYSTEM_UNAVAILABLE (oleacc.h).
    private const uint Unavailable = 0x00000001;

    private static readonly WindowSizeLimits Limits = new(250, 150, 400, 300);
    private static readonly WindowSizeLimits Fixed = new(Width, Height, Width, Height);

    /// <summary>
    /// The user's sizing stops at the limits of the client area at the window's scale, with either title bar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window of 320 × 200 with limits of 250 × 150 to 400 × 300, whose DPI is read as the scale's.
    ///
    /// Steps:
    /// - Ask for a window of 10 × 10 and of 3,000 × 3,000 pixels with <c>SetWindowPos</c>, which asks <c>WM_GETMINMAXINFO</c> as the
    ///   user's sizing does; read the sizes Windows gave. Remove the limits and ask for 3,000 × 3,000 again.
    ///
    /// Expected:
    /// - The client area is the limits times the scale at 100 %; at 150 % the window is that much larger than its frame at 144 DPI.
    ///   With no limits it is larger than the largest.
    /// </remarks>
    /// <param name="custom">Whether the tree draws the title bar.</param>
    /// <param name="scale">The display's scale.</param>
    [Theory]
    [InlineData(false, 1f)]
    [InlineData(false, 1.5f)]
    [InlineData(true, 1f)]
    [InlineData(true, 1.5f)]
    public void Sizing_StopsAtTheLimits(bool custom, float scale) =>
        ui.Invoke(() =>
        {
            delegate* managed<HWND, uint> reader = Win32Window.DpiReader;
            using Win32Window window = Open(custom, Limits);
            window.Show();
            try
            {
                Win32Window.DpiReader = scale == 1 ? &Dpi96 : &Dpi144;
                RECT frame = default;
                Assert.True(AdjustWindowRectExForDpi(&frame, WS.WS_OVERLAPPEDWINDOW, BOOL.FALSE, 0, (uint)(96 * scale)));
                int across = frame.right - frame.left;
                int down = frame.bottom - (custom ? 0 : frame.top);
                (int Width, int Height) Client((int Width, int Height) outer) => (outer.Width - across, outer.Height - down);

                (int, int) smallest = Client(Resize(window, 10, 10));
                (int, int) largest = Client(Resize(window, 3000, 3000));
                window.SetSizeLimits(default);
                (int Width, int Height) free = Client(Resize(window, 1000, 900));

                Assert.Equal(((int)(250 * scale), (int)(150 * scale)), smallest);
                Assert.Equal(((int)(400 * scale), (int)(300 * scale)), largest);
                Assert.True(free.Width > 400 * scale && free.Height > 300 * scale);
            }
            finally
            {
                Win32Window.DpiReader = reader;
            }
        });

    /// <summary>
    /// A maximized window stops at its largest size, stands at the top left corner of the work area, and returns to its size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window opened maximized, and one maximized by the OS, with limits of 250 × 150 to 400 × 300.
    ///
    /// Steps:
    /// - Read the client size, the corner of the client area, and the placement; restore the window and read its size.
    ///
    /// Expected:
    /// - 400 × 300 at the window's scale; the client area's left edge is the work area's; its top is the work area's when the tree draws the
    ///   title bar, and the caption's height below it otherwise; the placement keeps 320 × 200, and the restored window has it.
    /// </remarks>
    /// <param name="custom">Whether the tree draws the title bar.</param>
    /// <param name="open">Whether the window opens maximized.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Maximized_StopsAtTheLargestSize_AtTheWorkAreasCorner(bool custom, bool open) =>
        ui.Invoke(() =>
        {
            using Win32Window window = Open(custom, Limits, open ? WindowState.Maximized : WindowState.Normal);
            window.Show();
            if (!open)
            {
                _ = SendMessageW(window.Hwnd, WM.WM_SYSCOMMAND, SC.SC_MAXIMIZE, 0);
            }

            AssertMaximizedAtTheLargestSize(window, custom);
            WindowPlacement placement = window.Placement;
            _ = SendMessageW(window.Hwnd, WM.WM_SYSCOMMAND, SC.SC_RESTORE, 0);

            Assert.Equal((Width, Height, WindowState.Maximized), (placement.Width, placement.Height, placement.State));
            Assert.Equal((Pixels(window, Width), Pixels(window, Height)), window.ClientSize);
        });

    /// <summary>
    /// Limits changed while the window is open give it the nearest size inside them, in each state: at once when it is normal, and
    /// when it returns otherwise; a maximized window takes the new largest size at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window of 320 × 200 at (60, 70) with no limits, that counts its notices.
    ///
    /// Steps:
    /// - Set the state; set limits of at least 360 × 260 and at most 400 × 300; read the client size and the placement; set the window
    ///   normal and read both.
    ///
    /// Expected:
    /// - The placement is (60, 70), 360 × 260, with the state; the maximized window is 400 × 300 at the work area's corner; the state
    ///   is as it was, and the change of the limits told once; the same limits again told nothing. The window returns to (60, 70), 360 × 260.
    /// </remarks>
    /// <param name="custom">Whether the tree draws the title bar.</param>
    /// <param name="state">The state.</param>
    [Theory]
    [InlineData(false, WindowState.Normal)]
    [InlineData(false, WindowState.Maximized)]
    [InlineData(false, WindowState.Minimized)]
    [InlineData(false, WindowState.FullScreen)]
    [InlineData(true, WindowState.Normal)]
    [InlineData(true, WindowState.Maximized)]
    [InlineData(true, WindowState.Minimized)]
    [InlineData(true, WindowState.FullScreen)]
    public void SetSizeLimits_WhileOpen_KeepsTheStateAndTheCorner(bool custom, WindowState state) =>
        ui.Invoke(() =>
        {
            using Win32Window window = Open(custom, default);
            window.Show();
            if (state != WindowState.Normal)
            {
                window.SetState(state);
            }

            int told = 0;
            window.PlacementChanged = () => told++;
            (int Width, int Height) before = window.ClientSize;
            window.SetSizeLimits(new WindowSizeLimits(360, 260, 400, 300));

            var expected = new WindowPlacement(new XylemUI.ScreenPoint(60, 70), 360, 260, state);
            Assert.Equal(expected, window.Placement);
            Assert.Equal(1, told);
            window.SetSizeLimits(new WindowSizeLimits(360, 260, 400, 300));
            Assert.Equal(1, told);
            if (state == WindowState.Maximized)
            {
                AssertMaximizedAtTheLargestSize(window, custom);
            }
            else if (state == WindowState.FullScreen)
            {
                Assert.Equal(before, window.ClientSize);
            }

            if (state != WindowState.Normal)
            {
                window.SetState(WindowState.Normal);
            }

            Assert.Equal(expected with { State = WindowState.Normal }, window.Placement);
            Assert.Equal((Pixels(window, 360), Pixels(window, 260)), window.ClientSize);
        });

    /// <summary>
    /// A window whose smallest size is its largest has the client size it was made with, a maximize button Windows shows as
    /// unavailable, edges that do not size it, and nothing that maximizes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window of 320 × 200 with both limits 320 × 200, opened with them or given them while open.
    ///
    /// Steps:
    /// - Read the client size and the style, and ask <c>WM_NCHITTEST</c> on the left edge. With the OS's title bar, read the buttons with
    ///   <c>WM_GETTITLEBARINFOEX</c>. Send <c>SC_MAXIMIZE</c>, and ask to toggle as a title bar does. Then remove the limits and
    ///   read the style, the button, and the client size again.
    ///
    /// Expected:
    /// - 320 × 200 throughout. While fixed: neither <c>WS_THICKFRAME</c> nor <c>WS_MAXIMIZEBOX</c>, no sizing edge, the button
    ///   unavailable, and the window normal. After: both styles, and the button available.
    /// </remarks>
    /// <param name="custom">Whether the tree draws the title bar.</param>
    /// <param name="later">Whether the window gets the limits while it is open.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void FixedSize_CannotBeSizedNorMaximized(bool custom, bool later) =>
        ui.Invoke(() =>
        {
            const uint Sizing = WS.WS_THICKFRAME | WS.WS_MAXIMIZEBOX;
            using Win32Window window = Open(custom, later ? default : Fixed);
            window.WindowControlHitTest = static (_, _) => WindowControlArea.Drag;
            window.Show();
            if (later)
            {
                window.SetSizeLimits(Fixed);
            }

            (int, int) size = (Pixels(window, Width), Pixels(window, Height));
            Assert.Equal(size, window.ClientSize);
            Assert.Equal(0u, Style(window) & Sizing);
            Assert.NotEqual(HTLEFT, EdgeHitTest(window));
            if (!custom)
            {
                Assert.Equal(Unavailable, MaximizeButtonState(window) & Unavailable);
            }

            _ = SendMessageW(window.Hwnd, WM.WM_SYSCOMMAND, SC.SC_MAXIMIZE, 0);
            bool byCommand = window.IsMaximized;
            window.ToggleMaximize();
            Pump(window);
            Assert.False(byCommand || window.IsMaximized);

            window.SetSizeLimits(default);
            Assert.Equal(size, window.ClientSize);
            Assert.Equal(Sizing, Style(window) & Sizing);
            Assert.Equal(HTLEFT, EdgeHitTest(window));
            if (!custom)
            {
                Assert.Equal(0u, MaximizeButtonState(window) & Unavailable);
            }
        });

    /// <summary>
    /// A window that is maximized when its size becomes fixed stays maximized at that size with a button that restores it, and cannot
    /// be maximized again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown, maximized window of 320 × 200 with no limits.
    ///
    /// Steps:
    /// - Set both limits to 320 × 200; read the state, the client size, and the style. Send <c>SC_RESTORE</c>; read them again. Send
    ///   <c>SC_MAXIMIZE</c>. Maximize the window with <c>SetState</c>, as the app's code does.
    ///
    /// Expected:
    /// - Maximized, 320 × 200, with the maximize box and no sizing frame; then normal at (60, 70), 320 × 200, without the box; still normal;
    ///   then maximized, 320 × 200.
    /// </remarks>
    /// <param name="custom">Whether the tree draws the title bar.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FixedSize_WhileMaximized_CanBeRestored(bool custom) =>
        ui.Invoke(() =>
        {
            using Win32Window window = Open(custom, default, WindowState.Maximized);
            window.Show();
            window.SetSizeLimits(Fixed);
            (int, int) size = (Pixels(window, Width), Pixels(window, Height));

            Assert.True(window.IsMaximized);
            Assert.Equal(size, window.ClientSize);
            Assert.Equal((uint)WS.WS_MAXIMIZEBOX, Style(window) & (WS.WS_THICKFRAME | WS.WS_MAXIMIZEBOX));

            _ = SendMessageW(window.Hwnd, WM.WM_SYSCOMMAND, SC.SC_RESTORE, 0);
            Assert.Equal(new WindowPlacement(new XylemUI.ScreenPoint(60, 70), Width, Height, WindowState.Normal), window.Placement);
            Assert.Equal(size, window.ClientSize);
            Assert.Equal(0u, Style(window) & (WS.WS_THICKFRAME | WS.WS_MAXIMIZEBOX));

            _ = SendMessageW(window.Hwnd, WM.WM_SYSCOMMAND, SC.SC_MAXIMIZE, 0);
            Assert.False(window.IsMaximized);

            window.SetState(WindowState.Maximized);
            Assert.True(window.IsMaximized);
            Assert.Equal(size, window.ClientSize);
        });

    private static Win32Window Open(bool custom, WindowSizeLimits limits, WindowState state = WindowState.Normal) =>
        new(
            "size limits",
            Width,
            Height,
            custom ? TitleBarKind.Custom : TitleBarKind.System,
            position: new XylemUI.ScreenPoint(60, 70),
            state: state,
            sizeLimits: limits
        );

    private static uint Dpi96(HWND window) => 96;

    private static uint Dpi144(HWND window) => 144;

    private static int Pixels(Win32Window window, float length) => (int)MathF.Round(length * window.ScaleFactor);

    private static uint Style(Win32Window window) => (uint)GetWindowLongPtrW(window.Hwnd, GWL.GWL_STYLE);

    private static (int Width, int Height) Resize(Win32Window window, int width, int height)
    {
        Assert.True(SetWindowPos(window.Hwnd, HWND.NULL, 0, 0, width, height, SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE));
        RECT rect;
        Assert.True(GetWindowRect(window.Hwnd, &rect));
        return (rect.right - rect.left, rect.bottom - rect.top);
    }

    private static void AssertMaximizedAtTheLargestSize(Win32Window window, bool custom)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        Assert.True(GetMonitorInfoW(MonitorFromWindow(window.Hwnd, MONITOR.MONITOR_DEFAULTTONEAREST), &info));
        RECT frame = default;
        Assert.True(AdjustWindowRectExForDpi(&frame, WS.WS_OVERLAPPEDWINDOW, BOOL.FALSE, 0, GetDpiForWindow(window.Hwnd)));
        POINT corner = default;
        Assert.True(ClientToScreen(window.Hwnd, &corner));

        Assert.True(window.IsMaximized);
        Assert.Equal((Pixels(window, 400), Pixels(window, 300)), window.ClientSize);
        Assert.Equal((info.rcWork.left, info.rcWork.top + (custom ? 0 : -frame.top - frame.bottom)), (corner.x, corner.y));
    }

    private static void Pump(Win32Window window)
    {
        MSG message;
        while (PeekMessageW(&message, window.Hwnd, 0, 0, PM.PM_REMOVE) != BOOL.FALSE)
        {
            _ = DispatchMessageW(&message);
        }
    }

    // WM_NCHITTEST on the left edge of the window, in the middle of its height.
    private static nint EdgeHitTest(Win32Window window)
    {
        RECT rect;
        Assert.True(GetWindowRect(window.Hwnd, &rect));
        int x = rect.left + 2;
        int y = (rect.top + rect.bottom) / 2;
        return SendMessageW(window.Hwnd, WM.WM_NCHITTEST, 0, (nint)(((uint)(ushort)(short)y << 16) | (ushort)(short)x));
    }

    // The index 3 of the elements of WM_GETTITLEBARINFOEX: the title bar, a reserved one, minimize, maximize, help, and close.
    private static uint MaximizeButtonState(Win32Window window)
    {
        var info = new TITLEBARINFOEX { cbSize = (uint)sizeof(TITLEBARINFOEX) };
        _ = SendMessageW(window.Hwnd, WM.WM_GETTITLEBARINFOEX, 0, (nint)(&info));
        return info.rgstate[3];
    }
}
