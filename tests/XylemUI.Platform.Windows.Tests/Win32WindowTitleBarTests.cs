using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The title bar the tree draws on a Win32 window (row TB1's second implementation PR, design §6.0.2): the frame without its top
// edge (WM_NCCALCSIZE), the OS's hit test answered with the band of the top edge, the OS's frame, and the tree's areas
// (WM_NCHITTEST), the input over the three buttons turned into the tree's, and the system menu of a right click of the bar. A
// window with the OS's title bar keeps all of the OS's answers.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32WindowTitleBarTests(UiThreadFixture ui)
{
    // The client area of the windows the tests make, in physical pixels: the bar is the top 30 rows, with the minimize, maximize,
    // and close boxes at x 150, 200, and 250, 50 wide each.
    private const int Width = 300;
    private const int Height = 200;
    private const int BarHeight = 30;

    /// <summary>
    /// With the title bar the tree draws, the client area reaches the window's top: the top edge of the frame is taken off
    /// (design §6.0.2, "枠"). A maximized window keeps the frame's thickness off the top, which the OS places above the work area;
    /// a window with the OS's title bar keeps its caption.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws, and one with the OS's.
    ///
    /// Steps:
    /// - Read the top of each window's client area and of its window rectangle in screen coordinates. Maximize the first and read
    ///   the same.
    ///
    /// Expected:
    /// - The first: the same top. The second: the client area starts below the window's top by more than the frame. Maximized:
    ///   the client area starts the frame's thickness (the resize frame and its padding at the window's DPI) below the window's
    ///   top.
    /// </remarks>
    [Fact]
    public void NcCalcSize_TakesTheTopEdgeOff_AndKeepsTheThicknessWhenMaximized() =>
        ui.Invoke(() =>
        {
            using var custom = new Win32Window("custom", Width, Height, TitleBarKind.Custom);
            using var system = new Win32Window("system", Width, Height, TitleBarKind.System);
            custom.Show();
            system.Show();
            int customGap = ClientTop(custom.Hwnd) - WindowTop(custom.Hwnd);
            int systemGap = ClientTop(system.Hwnd) - WindowTop(system.Hwnd);
            _ = ShowWindow(custom.Hwnd, SW.SW_MAXIMIZE);
            int maximizedGap = ClientTop(custom.Hwnd) - WindowTop(custom.Hwnd);

            Assert.Equal(0, customGap);
            Assert.True(systemGap > Thickness(GetDpiForWindow(system.Hwnd)), $"gap {systemGap}");
            Assert.Equal(Thickness(GetDpiForWindow(custom.Hwnd)), maximizedGap);
        });

    /// <summary>
    /// <c>WM_NCHITTEST</c> answers in the order of design §6.0.2, "当たり判定": the band of the top edge (its left and right ends
    /// the corners), the OS's frame on the left, right, and bottom, and the tree's areas in the client area. The band is the frame's
    /// thickness at the window's DPI, at 100 % and 150 %; a maximized window has no band.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws, whose hit test answers Drag in the bar and the three buttons at its right
    ///   end; the window's DPI read as the value given.
    ///
    /// Steps:
    /// - Send <c>WM_NCHITTEST</c> at client points: (100, 1), (0, 1), the last column at y 1, (100, 10), (160, 20), (210, 20),
    ///   (260, 20), (100, 100), (-3, 100), and 3 below the client area at x 100. Maximize the window and send it at (100, 1).
    ///
    /// Expected:
    /// - <c>HTTOP</c>, <c>HTTOPLEFT</c>, <c>HTTOPRIGHT</c>; at (100, 10), <c>HTTOP</c> when the band is thicker than 10 (150 %) and
    ///   <c>HTCAPTION</c> otherwise; <c>HTMINBUTTON</c>, <c>HTMAXBUTTON</c>, <c>HTCLOSE</c>, <c>HTCLIENT</c>, <c>HTLEFT</c>,
    ///   <c>HTBOTTOM</c>. Maximized: <c>HTCAPTION</c>.
    /// </remarks>
    /// <param name="dpi">The window's DPI, as the frame's thickness reads it.</param>
    [Theory]
    [InlineData(96u)]
    [InlineData(144u)]
    public void NcHitTest_AnswersTheBandTheFrameAndTheTreesAreas(uint dpi) =>
        ui.Invoke(() =>
        {
            delegate* managed<HWND, uint> reader = Win32Window.DpiReader;
            _fakeDpi = dpi;
            Win32Window.DpiReader = &FakeDpi;
            try
            {
                using var window = new Win32Window("hit test", Width, Height, TitleBarKind.Custom);
                window.WindowControlHitTest = Bar;
                window.Show();
                HWND hwnd = window.Hwnd;
                int band = Thickness(dpi);
                RECT client;
                _ = GetClientRect(hwnd, &client);
                nint[] answers =
                [
                    HitTest(hwnd, 100, 1),
                    HitTest(hwnd, 0, 1),
                    HitTest(hwnd, client.right - 1, 1),
                    HitTest(hwnd, 100, 10),
                    HitTest(hwnd, 160, 20),
                    HitTest(hwnd, 210, 20),
                    HitTest(hwnd, 260, 20),
                    HitTest(hwnd, 100, 100),
                    HitTest(hwnd, -3, 100),
                    HitTest(hwnd, 100, client.bottom + 3),
                ];
                _ = ShowWindow(hwnd, SW.SW_MAXIMIZE);
                nint maximized = HitTest(hwnd, 100, 1);

                Assert.Equal(
                    [HTTOP, HTTOPLEFT, HTTOPRIGHT, band >= 10 ? HTTOP : HTCAPTION, HTMINBUTTON, HTMAXBUTTON, HTCLOSE, HTCLIENT, HTLEFT, HTBOTTOM],
                    answers
                );
                Assert.Equal(HTCAPTION, maximized);
            }
            finally
            {
                Win32Window.DpiReader = reader;
            }
        });

    /// <summary>
    /// A window with the OS's title bar answers <c>WM_NCHITTEST</c> as the OS does and never asks the tree (design §6.0.2, "OS の
    /// タイトルバーの窓": the marks are not read).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the OS's title bar, whose hit test counts its calls and answers Close everywhere.
    ///
    /// Steps:
    /// - Send <c>WM_NCHITTEST</c> at the client point (10, 10) and in the caption, 10 pixels above the client area at x 100 (clear of
    ///   the window icon at the left end and of the caption buttons at the right).
    ///
    /// Expected:
    /// - <c>HTCLIENT</c> and <c>HTCAPTION</c>; the tree was asked 0 times.
    /// </remarks>
    [Fact]
    public void NcHitTest_WithTheOsTitleBar_IsTheOsAnswer() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("system", Width, Height, TitleBarKind.System);
            int asked = 0;
            window.WindowControlHitTest = (_, _) =>
            {
                asked++;
                return WindowControlArea.Close;
            };
            window.Show();

            nint client = HitTest(window.Hwnd, 10, 10);
            nint caption = HitTest(window.Hwnd, 100, -10);

            Assert.Equal((HTCLIENT, HTCAPTION), (client, caption));
            Assert.Equal(0, asked);
        });

    /// <summary>
    /// The mouse over a button is the tree's pointer (design §6.0.2, "クライアント領域でない所の入力"): a move and a press of the
    /// frame over a button go to the window control's input at the client point, and so does the release of the press, which comes
    /// as the client area's; a move over the bar leaves. The window's other pointer input gets none of them. A message the OS made
    /// from touch or a pen gives nothing (decided in PR #1012's question 26).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws, which records the inputs of the window control's way and the others.
    ///
    /// Steps:
    /// - Send <c>WM_NCMOUSEMOVE</c> over the close button at the client point (260, 20), <c>WM_NCLBUTTONDOWN</c> there, and
    ///   <c>WM_LBUTTONUP</c> at the same client point; <c>WM_NCMOUSEMOVE</c> over the bar (<c>HTCAPTION</c>). Then, with the
    ///   message's extra information set to the signature of touch, <c>WM_NCLBUTTONDOWN</c> over the close button again.
    ///
    /// Expected:
    /// - The window control's way: a move at (260, 20), a left press, a left release, and a leave; nothing after the touch's
    ///   message, which returns 0. The other input: none.
    /// </remarks>
    [Fact]
    public void MouseOverAButton_IsTheTreesPointer_AndTouchMadeMessagesGiveNothing() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("buttons", Width, Height, TitleBarKind.Custom);
            window.WindowControlHitTest = Bar;
            var controls = new List<string>();
            var others = new List<string>();
            window.WindowControlInputReceived = (in PointerInput input) => controls.Add($"{input.Kind} {input.Button} {input.X},{input.Y}");
            window.PointerInputReceived = (in PointerInput input) => others.Add($"{input.Kind}");
            window.Show();
            HWND hwnd = window.Hwnd;
            nint close = ScreenLParam(hwnd, 260, 20);

            _ = SendMessageW(hwnd, WM.WM_NCMOUSEMOVE, HTCLOSE, close);
            _ = SendMessageW(hwnd, WM.WM_NCLBUTTONDOWN, HTCLOSE, close);
            _ = SendMessageW(hwnd, WM.WM_LBUTTONUP, 0, (20 << 16) | 260);
            _ = SendMessageW(hwnd, WM.WM_NCMOUSEMOVE, HTCAPTION, ScreenLParam(hwnd, 100, 20));
            int before = controls.Count;
            LPARAM extra = SetMessageExtraInfo(unchecked((nint)0xFF515780));
            LRESULT touch;
            try
            {
                touch = SendMessageW(hwnd, WM.WM_NCLBUTTONDOWN, HTCLOSE, close);
            }
            finally
            {
                _ = SetMessageExtraInfo(extra);
            }

            Assert.Equal(["Move None 260,20", "Down Left 260,20", "Up Left 260,20", "Leave None 0,0"], controls);
            Assert.Equal(before, controls.Count);
            Assert.Equal(0, (nint)touch);
            Assert.Empty(others);
        });

    /// <summary>
    /// A right click of the bar opens the system menu (design §6.0.2, "右クリック", decided in PR #1012's question 8): its items
    /// enabled as the window's state allows, and the command chosen posted as <c>WM_SYSCOMMAND</c>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window, not maximized, with the title bar the tree draws; the menu's tracking replaced by one that records the
    ///   state of Restore and Maximize and chooses Minimize.
    ///
    /// Steps:
    /// - Send <c>WM_NCRBUTTONUP</c> over the bar (<c>HTCAPTION</c>); take the posted <c>WM_SYSCOMMAND</c> off the queue.
    ///
    /// Expected:
    /// - The menu was shown once, at the message's point: Restore grayed, Maximize enabled. The command posted is
    ///   <c>SC_MINIMIZE</c>.
    /// </remarks>
    [Fact]
    public void RightClickOfTheBar_ShowsTheSystemMenu_AndPostsTheCommand() =>
        ui.Invoke(() =>
        {
            delegate* managed<HMENU, int, int, HWND, uint> tracker = Win32Window.MenuTracker;
            List<(int X, int Y, bool RestoreGrayed, bool MaximizeGrayed)> shown = [];
            _menusShown = shown;
            Win32Window.MenuTracker = &RecordMenu;
            try
            {
                using var window = new Win32Window("menu", Width, Height, TitleBarKind.Custom);
                window.WindowControlHitTest = Bar;
                window.Show();
                HWND hwnd = window.Hwnd;
                nint point = ScreenLParam(hwnd, 100, 20);

                _ = SendMessageW(hwnd, WM.WM_NCRBUTTONUP, HTCAPTION, point);
                MSG message;
                bool posted = PeekMessageW(&message, hwnd, WM.WM_SYSCOMMAND, WM.WM_SYSCOMMAND, PM.PM_REMOVE) != BOOL.FALSE;

                (int X, int Y, bool RestoreGrayed, bool MaximizeGrayed) menu = Assert.Single(shown);
                Assert.Equal(((short)(point & 0xFFFF), (short)((point >> 16) & 0xFFFF)), (menu.X, menu.Y));
                Assert.True(menu.RestoreGrayed);
                Assert.False(menu.MaximizeGrayed);
                Assert.True(posted);
                Assert.Equal((nuint)SC.SC_MINIMIZE, (nuint)message.wParam);
            }
            finally
            {
                Win32Window.MenuTracker = tracker;
            }
        });

    // The bar of the tests: Drag across the top 30 rows, with the three buttons at its right end.
    private static WindowControlArea? Bar(int x, int y) =>
        y >= BarHeight ? null
        : x >= 250 ? WindowControlArea.Close
        : x >= 200 ? WindowControlArea.Maximize
        : x >= 150 ? WindowControlArea.Minimize
        : WindowControlArea.Drag;

    // The seams are function pointers, which take no closure: the tests' values go through these fields, on the UI thread only.
    private static uint _fakeDpi;
    private static List<(int X, int Y, bool RestoreGrayed, bool MaximizeGrayed)> _menusShown = [];

    private static uint FakeDpi(HWND hwnd) => _fakeDpi;

    // Records the menu's state and point, and chooses Minimize.
    private static uint RecordMenu(HMENU menu, int x, int y, HWND hwnd)
    {
        _menusShown.Add((x, y, Grayed(menu, SC.SC_RESTORE), Grayed(menu, SC.SC_MAXIMIZE)));
        return SC.SC_MINIMIZE;
    }

    private static int Thickness(uint dpi) => GetSystemMetricsForDpi(SM.SM_CXSIZEFRAME, dpi) + GetSystemMetricsForDpi(SM.SM_CXPADDEDBORDER, dpi);

    private static nint HitTest(HWND hwnd, int x, int y) => SendMessageW(hwnd, WM.WM_NCHITTEST, 0, ScreenLParam(hwnd, x, y));

    // A client point as a message's screen point (the low word x, the high word y).
    private static nint ScreenLParam(HWND hwnd, int x, int y)
    {
        var point = new POINT { x = x, y = y };
        _ = ClientToScreen(hwnd, &point);
        return (nint)(((uint)(ushort)(short)point.y << 16) | (ushort)(short)point.x);
    }

    private static int ClientTop(HWND hwnd)
    {
        var point = default(POINT);
        _ = ClientToScreen(hwnd, &point);
        return point.y;
    }

    private static int WindowTop(HWND hwnd)
    {
        RECT rect;
        _ = GetWindowRect(hwnd, &rect);
        return rect.top;
    }

    private static bool Grayed(HMENU menu, int command) => (GetMenuState(menu, (uint)command, MF.MF_BYCOMMAND) & MF.MF_GRAYED) != 0;
}
