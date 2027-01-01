using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// Where a Win32 window is and how it is shown (row MW1, design §6.0.1, "窓の位置と状態"): the placement it reads and opens with, the
// changes of its state, the full screen, which Windows has no state for, and the notices of what the user and the OS change. The
// tests open windows on screen.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32WindowPlacementTests(UiThreadFixture ui)
{
    private const int Width = 320;
    private const int Height = 200;

    // How far the fake work area's corner is from the monitor's.
    private const int WorkLeft = 30;
    private const int WorkTop = 50;

    /// <summary>
    /// The placement's corner is on the screen, not in the work area: the work area's corner is added to the rectangle Windows
    /// keeps, and a window opened at the corner read comes out at the same rectangle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A reader of the monitor whose work area begins at (30, 50) from the monitor's corner. A shown window.
    ///
    /// Steps:
    /// - Read the window's placement and <c>rcNormalPosition</c>. Open another at the placement's corner and size; read its
    ///   <c>rcNormalPosition</c>.
    ///
    /// Expected:
    /// - The corner is the rectangle's moved by (30, 50), the size is the one the window was made with, and the second window has the
    ///   same rectangle.
    /// </remarks>
    [Fact]
    public void Placement_IsOnTheScreen_WhereTheWorkAreaDoesNotBeginAtTheCorner() =>
        ui.Invoke(() =>
        {
            delegate* managed<HMONITOR, MONITORINFO*, BOOL> reader = Win32Window.MonitorReader;
            Win32Window.MonitorReader = &FakeWorkArea;
            try
            {
                using var window = new Win32Window("work area", Width, Height);
                window.Show();
                RECT kept = NormalPosition(window);
                WindowPlacement placement = window.Placement;
                using var again = new Win32Window(
                    "work area again",
                    placement.Width,
                    placement.Height,
                    TitleBarKind.System,
                    position: placement.Position
                );
                RECT second = NormalPosition(again);

                Assert.Equal(new XylemUI.ScreenPoint(kept.left + WorkLeft, kept.top + WorkTop), placement.Position);
                Assert.Equal((Width, Height), (placement.Width, placement.Height));
                Assert.Equal((kept.left, kept.top, kept.right, kept.bottom), (second.left, second.top, second.right, second.bottom));
            }
            finally
            {
                Win32Window.MonitorReader = reader;
            }
        });

    /// <summary>
    /// A window opens at the position and in the state it is given, and one whose position is on no monitor opens where it can be
    /// seen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of each state at (60, 70), and one at (-30000, -30000).
    ///
    /// Steps:
    /// - Read each window's placement before and after it shows.
    ///
    /// Expected:
    /// - The position, the size, and the state are the ones given, before and after. The last window's rectangle is on a monitor.
    /// </remarks>
    [Fact]
    public void Open_WithAPositionAndAState() =>
        ui.Invoke(() =>
        {
            foreach (WindowState state in (WindowState[])[WindowState.Normal, WindowState.Maximized, WindowState.Minimized, WindowState.FullScreen])
            {
                using var window = new Win32Window(
                    "placed",
                    Width,
                    Height,
                    TitleBarKind.System,
                    position: new XylemUI.ScreenPoint(60, 70),
                    state: state
                );
                WindowPlacement hidden = window.Placement;
                window.Show();

                var expected = new WindowPlacement(new XylemUI.ScreenPoint(60, 70), Width, Height, state);
                Assert.Equal(expected, hidden);
                Assert.Equal(expected, window.Placement);
            }

            using var lost = new Win32Window("lost", Width, Height, TitleBarKind.System, position: new XylemUI.ScreenPoint(-30000, -30000));
            RECT rect;
            Assert.True(GetWindowRect(lost.Hwnd, &rect));
            Assert.NotEqual(HMONITOR.NULL, MonitorFromRect(&rect, MONITOR.MONITOR_DEFAULTTONULL));
        });

    /// <summary>
    /// The user's move and size tell once, at their end, and not at all when nothing moved; the OS's maximize and restore tell once
    /// each.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window that counts its notices.
    ///
    /// Steps:
    /// - Send <c>WM_ENTERSIZEMOVE</c>, move and size the window twice, and send <c>WM_EXITSIZEMOVE</c>; read the count before and
    ///   after the last. Send the pair with nothing between. Maximize and restore the window with <c>ShowWindow</c>.
    ///
    /// Expected:
    /// - 0 before the end of the move, 1 after; still 1; 2 after the maximize and 3 after the restore.
    /// </remarks>
    [Fact]
    public void PlacementChanged_ComesOnceForEachOperation() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("moves", Width, Height, TitleBarKind.System, position: new XylemUI.ScreenPoint(60, 70));
            window.Show();
            int told = 0;
            window.PlacementChanged = () => told++;
            var counts = new List<int>();

            _ = SendMessageW(window.Hwnd, WM.WM_ENTERSIZEMOVE, 0, 0);
            Assert.True(SetWindowPos(window.Hwnd, HWND.NULL, 80, 90, 500, 400, SWP.SWP_NOZORDER));
            Assert.True(SetWindowPos(window.Hwnd, HWND.NULL, 90, 95, 520, 410, SWP.SWP_NOZORDER));
            counts.Add(told);
            _ = SendMessageW(window.Hwnd, WM.WM_EXITSIZEMOVE, 0, 0);
            counts.Add(told);
            _ = SendMessageW(window.Hwnd, WM.WM_ENTERSIZEMOVE, 0, 0);
            _ = SendMessageW(window.Hwnd, WM.WM_EXITSIZEMOVE, 0, 0);
            counts.Add(told);
            _ = ShowWindow(window.Hwnd, SW.SW_MAXIMIZE);
            counts.Add(told);
            _ = ShowWindow(window.Hwnd, SW.SW_RESTORE);
            counts.Add(told);

            Assert.Equal([0, 1, 1, 2, 3], counts);
            Assert.Equal(new XylemUI.ScreenPoint(90, 95), window.Placement.Position);
        });

    /// <summary>
    /// The full screen covers the monitor with no frame, and the placement keeps the rectangle the window returns to, whichever
    /// state it entered from and leaves to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window at (60, 70).
    ///
    /// Steps:
    /// - Set each state of the list and read the placement; in the full screen, read the window's rectangle and its style too.
    ///
    /// Expected:
    /// - Every placement has the first corner and size, and the state set. In the full screen the window's rectangle is its
    ///   monitor's and its style has no frame; outside it, the style has the frame.
    /// - After the last state, the window's rectangle is the first one.
    /// </remarks>
    [Fact]
    public void FullScreen_CoversTheMonitor_AndKeepsTheRectangle() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("full", Width, Height, TitleBarKind.System, position: new XylemUI.ScreenPoint(60, 70));
            window.Show();
            RECT first = WindowRect(window);
            WindowState[] states =
            [
                WindowState.FullScreen,
                WindowState.Normal,
                WindowState.Maximized,
                WindowState.FullScreen,
                WindowState.Maximized,
                WindowState.FullScreen,
                WindowState.Minimized,
                WindowState.FullScreen,
                WindowState.Minimized,
                WindowState.Maximized,
                WindowState.Minimized,
                WindowState.FullScreen,
                WindowState.Normal,
            ];

            foreach (WindowState state in states)
            {
                window.SetState(state);

                Assert.Equal(new WindowPlacement(new XylemUI.ScreenPoint(60, 70), Width, Height, state), window.Placement);
                if (state == WindowState.FullScreen)
                {
                    Assert.Equal(Text(MonitorRect(window)), Text(WindowRect(window)));
                    Assert.Equal(0u, Style(window) & (uint)WS.WS_OVERLAPPEDWINDOW);
                }
                else if (state != WindowState.Minimized)
                {
                    Assert.Equal((uint)WS.WS_OVERLAPPEDWINDOW, Style(window) & (uint)WS.WS_OVERLAPPEDWINDOW);
                }
            }

            Assert.Equal(Text(first), Text(WindowRect(window)));
        });

    /// <summary>
    /// What the OS does to a window in the full screen: minimizing and restoring it from the taskbar comes back to the full screen,
    /// and maximizing it leaves the full screen for the maximized state; each tells once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window at (60, 70) in the full screen, which logs its state at each notice.
    ///
    /// Steps:
    /// - Minimize it and restore it with the taskbar button's commands (<c>SC_MINIMIZE</c>, <c>SC_RESTORE</c>). Then maximize it, and
    ///   dispatch what is posted.
    ///
    /// Expected:
    /// - The log is minimized, full screen, maximized. At the end the window has its frame, is maximized, and keeps its rectangle.
    /// </remarks>
    [Fact]
    public void FullScreen_WhenTheOSMinimizesRestoresAndMaximizes() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("full by the OS", Width, Height, TitleBarKind.System, position: new XylemUI.ScreenPoint(60, 70));
            window.Show();
            window.SetState(WindowState.FullScreen);
            var log = new List<WindowState>();
            window.PlacementChanged = () => log.Add(window.Placement.State);

            _ = SendMessageW(window.Hwnd, WM.WM_SYSCOMMAND, SC.SC_MINIMIZE, 0);
            _ = SendMessageW(window.Hwnd, WM.WM_SYSCOMMAND, SC.SC_RESTORE, 0);
            _ = ShowWindow(window.Hwnd, SW.SW_MAXIMIZE);
            MSG message;
            while (PeekMessageW(&message, window.Hwnd, 0, 0, PM.PM_REMOVE) != BOOL.FALSE)
            {
                _ = DispatchMessageW(&message);
            }

            Assert.Equal([WindowState.Minimized, WindowState.FullScreen, WindowState.Maximized], log);
            Assert.Equal((uint)WS.WS_OVERLAPPEDWINDOW, Style(window) & (uint)WS.WS_OVERLAPPEDWINDOW);
            Assert.True(IsZoomed(window.Hwnd));
            Assert.Equal(new WindowPlacement(new XylemUI.ScreenPoint(60, 70), Width, Height, WindowState.Maximized), window.Placement);
        });

    /// <summary>
    /// In the full screen, a window whose tree draws its title bar has the OS's answers: the client area is the whole window, and
    /// the bar's points are the client area's; its frame is back after it (design §6.0.2, "全画面（行 MW1）との関係").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with a custom title bar whose every point is the bar's.
    ///
    /// Steps:
    /// - Read its client size, and the hit test in the middle of its top, before, in, and after the full screen.
    ///
    /// Expected:
    /// - Before and after: the client size it was made with, and <c>HTCAPTION</c> below the resize band. In the full screen: the
    ///   monitor's size and <c>HTCLIENT</c>, also at the first row. <c>IsMaximized</c> is false throughout, and stays true when the
    ///   full screen is entered from the maximized state.
    /// </remarks>
    [Fact]
    public void FullScreen_WithACustomTitleBar_LeavesTheFrameToTheOS() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("custom full", Width, Height, TitleBarKind.Custom);
            window.WindowControlHitTest = static (_, _) => WindowControlArea.Drag;
            window.Show();
            (int Width, int Height) before = window.ClientSize;
            nint bar = HitTest(window, 25);
            window.SetState(WindowState.FullScreen);
            (int Width, int Height) full = window.ClientSize;
            nint[] inFull = [HitTest(window, 0), HitTest(window, 25)];
            bool maximized = window.IsMaximized;
            window.SetState(WindowState.Normal);

            RECT monitor = MonitorRect(window);
            Assert.Equal(HTCAPTION, bar);
            Assert.Equal((monitor.right - monitor.left, monitor.bottom - monitor.top), full);
            Assert.All(inFull, hit => Assert.Equal(HTCLIENT, hit));
            Assert.False(maximized);
            Assert.Equal(before, window.ClientSize);
            Assert.Equal(HTCAPTION, HitTest(window, 25));

            window.SetState(WindowState.Maximized);
            window.SetState(WindowState.FullScreen);
            Assert.True(window.IsMaximized);
        });

    /// <summary>
    /// The placement of a destroyed window is the last one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window in the full screen.
    ///
    /// Steps:
    /// - Read its placement, destroy it, and read it again.
    ///
    /// Expected:
    /// - The two are the same.
    /// </remarks>
    [Fact]
    public void Placement_AfterTheWindowIsDestroyed_IsTheLast() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("destroyed", Width, Height);
            window.Show();
            window.SetState(WindowState.FullScreen);
            WindowPlacement last = window.Placement;

            window.Dispose();

            Assert.Equal(last, window.Placement);
        });

    private static BOOL FakeWorkArea(HMONITOR monitor, MONITORINFO* info)
    {
        BOOL read = GetMonitorInfoW(monitor, info);
        info->rcWork = info->rcMonitor;
        info->rcWork.left += WorkLeft;
        info->rcWork.top += WorkTop;
        return read;
    }

    private static RECT NormalPosition(Win32Window window)
    {
        WINDOWPLACEMENT placement = default;
        placement.length = (uint)sizeof(WINDOWPLACEMENT);
        Assert.True(GetWindowPlacement(window.Hwnd, &placement));
        return placement.rcNormalPosition;
    }

    private static RECT WindowRect(Win32Window window)
    {
        RECT rect;
        Assert.True(GetWindowRect(window.Hwnd, &rect));
        return rect;
    }

    private static RECT MonitorRect(Win32Window window)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        Assert.True(GetMonitorInfoW(MonitorFromWindow(window.Hwnd, MONITOR.MONITOR_DEFAULTTONEAREST), &info));
        return info.rcMonitor;
    }

    private static string Text(RECT rect) => $"{rect.left},{rect.top},{rect.right},{rect.bottom}";

    private static uint Style(Win32Window window) => (uint)GetWindowLongPtrW(window.Hwnd, GWL.GWL_STYLE);

    // WM_NCHITTEST in the middle of a row of the client area.
    private static nint HitTest(Win32Window window, int row)
    {
        var point = new POINT { x = window.ClientSize.Width / 2, y = row };
        _ = ClientToScreen(window.Hwnd, &point);
        return SendMessageW(window.Hwnd, WM.WM_NCHITTEST, 0, (nint)(((uint)(ushort)(short)point.y << 16) | (ushort)(short)point.x));
    }
}
