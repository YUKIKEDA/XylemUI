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
    /// <c>WM_GETMINMAXINFO</c> of a window whose tree draws its title bar raises the smallest width it is tracked to, so that its
    /// client area holds three caption buttons of 46 at the window's DPI (design §6.0.2, "最小の幅"), at 100 % and 150 %; a window
    /// with the OS's title bar keeps the OS's answer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window with the title bar the tree draws and one with the OS's; the window's DPI read as the value given.
    ///
    /// Steps:
    /// - Send each <c>WM_GETMINMAXINFO</c> with a smallest tracked width of 1, and with one of 10,000; pass the same to
    ///   <c>DefWindowProc</c> for the OS's answer.
    ///
    /// Expected:
    /// - The first: 138 at the DPI, rounded up, with the frame's thickness at the DPI on the left and right; the width of 10,000 kept.
    ///   The second: the OS's answer.
    /// </remarks>
    /// <param name="dpi">The window's DPI, as the host reads it.</param>
    [Theory]
    [InlineData(96u)]
    [InlineData(144u)]
    public void GetMinMaxInfo_KeepsTheCaptionButtonsWidth(uint dpi) =>
        ui.Invoke(() =>
        {
            delegate* managed<HWND, uint> reader = Win32Window.DpiReader;
            _fakeDpi = dpi;
            Win32Window.DpiReader = &FakeDpi;
            try
            {
                using var custom = new Win32Window("custom", Width, Height, TitleBarKind.Custom);
                using var system = new Win32Window("system", Width, Height, TitleBarKind.System);

                int expected = (int)Math.Ceiling(138 * dpi / 96.0) + (2 * Thickness(dpi));
                Assert.Equal(expected, SmallestTrackedWidth(custom.Hwnd, 1, false));
                Assert.Equal(10_000, SmallestTrackedWidth(custom.Hwnd, 10_000, false));
                Assert.Equal(SmallestTrackedWidth(system.Hwnd, 1, true), SmallestTrackedWidth(system.Hwnd, 1, false));
            }
            finally
            {
                Win32Window.DpiReader = reader;
            }
        });

    /// <summary>
    /// A window whose tree draws its title bar, sized narrower than its caption buttons, keeps a client area as wide as three
    /// caption buttons of 46 at its DPI (design §6.0.2, "最小の幅").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws.
    ///
    /// Steps:
    /// - Size the window to 50 × 300 physical pixels with <c>SetWindowPos</c>; read the client area's width.
    ///
    /// Expected:
    /// - 138 at the window's DPI, rounded up.
    /// </remarks>
    [Fact]
    public void NarrowWindow_KeepsTheCaptionButtonsWidth() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("narrow", Width, Height, TitleBarKind.Custom);
            window.Show();
            HWND hwnd = window.Hwnd;
            _ = SetWindowPos(hwnd, HWND.NULL, 0, 0, 50, 300, SWP.SWP_NOMOVE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE);
            RECT client;
            _ = GetClientRect(hwnd, &client);

            Assert.Equal((int)Math.Ceiling(138 * GetDpiForWindow(hwnd) / 96.0), client.right);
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

    /// <summary>
    /// A touch over a button is the tree's input by the window control's way, and the message returns 0 without
    /// <c>DefWindowProc</c>; the touch that pressed a button stays the window control's in the client area until it is released.
    /// Over the bar (<c>HTCAPTION</c>) the message is not the tree's, so <c>DefWindowProc</c> moves the window (design §6.0.2,
    /// "タッチとペン", decided in PR #1012's question 26). Win32's pages do not say that a pointer id is never 0, so the test's touch
    /// uses id 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws, a fake pointer reader, and records of the inputs of the window control's
    ///   way and the others.
    ///
    /// Steps:
    /// - Touch 0: <c>WM_NCPOINTERDOWN</c> and <c>WM_NCPOINTERUPDATE</c> over the close button at (260, 20), then
    ///   <c>WM_POINTERUPDATE</c> and <c>WM_POINTERUP</c> in the client area at (100, 100), then <c>WM_POINTERDOWN</c> there again.
    /// - Touch 1: <c>WM_NCPOINTERDOWN</c>, <c>WM_NCPOINTERUPDATE</c>, and <c>WM_NCPOINTERUP</c> over the bar (<c>HTCAPTION</c>).
    ///
    /// Expected:
    /// - The window control's way: a press and a move at (260, 20), a move and a release at (100, 100); the two button messages
    ///   return 0. The others: the second press of touch 0 only. Touch 1 gives no input.
    /// </remarks>
    [Fact]
    public void TouchOverAButton_IsTheTreesInputUntilReleased_AndOverTheBarIsTheOs() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("touch", Width, Height, TitleBarKind.Custom);
            var reader = new Win32WindowTouchPenTests.FakeReader(window);
            window.PointerReader = reader;
            window.WindowControlHitTest = Bar;
            var controls = new List<string>();
            var others = new List<string>();
            window.WindowControlInputReceived = (in PointerInput input) => controls.Add($"{input.Kind} {input.X},{input.Y}");
            window.PointerInputReceived = (in PointerInput input) => others.Add($"{input.Kind} {input.X},{input.Y}");
            window.Show();
            HWND hwnd = window.Hwnd;
            const uint contact = Win32WindowTouchPenTests.InContact | Win32WindowTouchPenTests.FirstButton;

            reader.Touch(0, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_DOWN, contact, 260, 20);
            nint down = NcPointer(hwnd, WM.WM_NCPOINTERDOWN, 0, HTCLOSE, 260, 20);
            reader.Touch(0, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_NONE, contact, 260, 20);
            nint update = NcPointer(hwnd, WM.WM_NCPOINTERUPDATE, 0, HTCLOSE, 260, 20);
            reader.Touch(0, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_NONE, contact, 100, 100);
            _ = SendMessageW(hwnd, WM.WM_POINTERUPDATE, 0, 0);
            reader.Touch(0, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_UP, 0, 100, 100);
            _ = SendMessageW(hwnd, WM.WM_POINTERUP, 0, 0);
            reader.Touch(0, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_DOWN, contact, 100, 100);
            _ = SendMessageW(hwnd, WM.WM_POINTERDOWN, 0, 0);
            reader.Touch(1, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_DOWN, contact, 100, 20);
            _ = NcPointer(hwnd, WM.WM_NCPOINTERDOWN, 1, HTCAPTION, 100, 20);
            reader.Touch(1, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_NONE, contact, 100, 20);
            _ = NcPointer(hwnd, WM.WM_NCPOINTERUPDATE, 1, HTCAPTION, 100, 20);
            reader.Touch(1, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_UP, 0, 100, 20);
            _ = NcPointer(hwnd, WM.WM_NCPOINTERUP, 1, HTCAPTION, 100, 20);

            Assert.Equal(["Down 260,20", "Move 260,20", "Move 100,100", "Up 100,100"], controls);
            Assert.Equal((0, 0), ((nint)down, (nint)update));
            Assert.Equal(["Down 100,100"], others);
        });

    /// <summary>
    /// A touch that lifts over a button without leaving it is released there (<c>WM_NCPOINTERUP</c>), and its later press in the
    /// client area is the client area's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws and a fake pointer reader.
    ///
    /// Steps:
    /// - <c>WM_NCPOINTERDOWN</c> and <c>WM_NCPOINTERUP</c> over the minimize button at (160, 20); then <c>WM_POINTERDOWN</c> of the same
    ///   pointer at (100, 100).
    ///
    /// Expected:
    /// - The window control's way: a press and a release at (160, 20); the release returns 0. The others: the press at (100, 100).
    /// </remarks>
    [Fact]
    public void TouchReleasedOverAButton_EndsTheWindowControlsTouch() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("lift", Width, Height, TitleBarKind.Custom);
            var reader = new Win32WindowTouchPenTests.FakeReader(window);
            window.PointerReader = reader;
            window.WindowControlHitTest = Bar;
            var controls = new List<string>();
            var others = new List<string>();
            window.WindowControlInputReceived = (in PointerInput input) => controls.Add($"{input.Kind} {input.X},{input.Y}");
            window.PointerInputReceived = (in PointerInput input) => others.Add($"{input.Kind} {input.X},{input.Y}");
            window.Show();
            HWND hwnd = window.Hwnd;
            const uint contact = Win32WindowTouchPenTests.InContact | Win32WindowTouchPenTests.FirstButton;

            reader.Touch(5, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_DOWN, contact, 160, 20);
            _ = NcPointer(hwnd, WM.WM_NCPOINTERDOWN, 5, HTMINBUTTON, 160, 20);
            reader.Touch(5, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_UP, 0, 160, 20);
            nint up = NcPointer(hwnd, WM.WM_NCPOINTERUP, 5, HTMINBUTTON, 160, 20);
            reader.Touch(5, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_DOWN, contact, 100, 100);
            _ = SendMessageW(hwnd, WM.WM_POINTERDOWN, 5, 0);

            Assert.Equal(["Down 160,20", "Up 160,20"], controls);
            Assert.Equal(0, up);
            Assert.Equal(["Down 100,100"], others);
        });

    /// <summary>
    /// A pen that only hovers over a button does not make its later touch of the content the window control's: only a press over a
    /// button holds the pointer, so a modal popup's backdrop still stops the content's press (PR #1077's review, O1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws and a fake pointer reader.
    ///
    /// Steps:
    /// - A pen with no contact: <c>WM_NCPOINTERUPDATE</c> over the close button at (260, 20). Then the same pen touches the client
    ///   area at (100, 100) (<c>WM_POINTERDOWN</c>).
    ///
    /// Expected:
    /// - The window control's way: the hover's move at (260, 20) only. The others: the press at (100, 100).
    /// </remarks>
    [Fact]
    public void PenHoveringOverAButton_LeavesItsLaterTouchToTheContent() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("hover", Width, Height, TitleBarKind.Custom);
            var reader = new Win32WindowTouchPenTests.FakeReader(window);
            window.PointerReader = reader;
            window.WindowControlHitTest = Bar;
            var controls = new List<string>();
            var others = new List<string>();
            window.WindowControlInputReceived = (in PointerInput input) => controls.Add($"{input.Kind} {input.X},{input.Y}");
            window.PointerInputReceived = (in PointerInput input) => others.Add($"{input.Kind} {input.X},{input.Y}");
            window.Show();
            HWND hwnd = window.Hwnd;

            reader.Pen(9, POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_NONE, 0, 260, 20, 0, 0);
            _ = NcPointer(hwnd, WM.WM_NCPOINTERUPDATE, 9, HTCLOSE, 260, 20);
            reader.Pen(
                9,
                POINTER_BUTTON_CHANGE_TYPE.POINTER_CHANGE_FIRSTBUTTON_DOWN,
                Win32WindowTouchPenTests.InContact | Win32WindowTouchPenTests.FirstButton,
                100,
                100,
                0,
                0
            );
            _ = SendMessageW(hwnd, WM.WM_POINTERDOWN, 9, 0);

            Assert.Equal(["Move 260,20"], controls);
            Assert.Equal(["Down 100,100"], others);
        });

    /// <summary>
    /// <c>WM_NCMOUSELEAVE</c> is the tree's leave of a button only while the client area's leave is not tracked (design §6.0.2,
    /// decided in PR #1012's question 7): the mouse that went from a button to the client area may send it after the client
    /// area's move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws.
    ///
    /// Steps:
    /// - <c>WM_NCMOUSEMOVE</c> over the close button and <c>WM_NCMOUSELEAVE</c>. Then <c>WM_MOUSEMOVE</c> at (100, 100), which
    ///   tracks the client area's leave, <c>WM_NCMOUSEMOVE</c> over the close button, and <c>WM_NCMOUSELEAVE</c>.
    ///
    /// Expected:
    /// - The window control's way: a move, a leave, and a move; no leave while the client area's leave is tracked. The others:
    ///   the move at (100, 100).
    /// </remarks>
    [Fact]
    public void NcMouseLeave_IsTheTreesLeaveOnlyWhileTheClientAreasIsNotTracked() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("leave", Width, Height, TitleBarKind.Custom);
            window.WindowControlHitTest = Bar;
            var controls = new List<string>();
            var others = new List<string>();
            window.WindowControlInputReceived = (in PointerInput input) => controls.Add($"{input.Kind}");
            window.PointerInputReceived = (in PointerInput input) => others.Add($"{input.Kind} {input.X},{input.Y}");
            window.Show();
            HWND hwnd = window.Hwnd;
            nint close = ScreenLParam(hwnd, 260, 20);

            _ = SendMessageW(hwnd, WM.WM_NCMOUSEMOVE, HTCLOSE, close);
            _ = SendMessageW(hwnd, WM.WM_NCMOUSELEAVE, 0, 0);
            _ = SendMessageW(hwnd, WM.WM_MOUSEMOVE, 0, (100 << 16) | 100);
            _ = SendMessageW(hwnd, WM.WM_NCMOUSEMOVE, HTCLOSE, close);
            _ = SendMessageW(hwnd, WM.WM_NCMOUSELEAVE, 0, 0);

            Assert.Equal(["Move", "Leave", "Move"], controls);
            Assert.Equal(["Move 100,100"], others);
        });

    /// <summary>
    /// The frame's other mouse messages over a button are the tree's input (design §6.0.2, "クライアント領域でない所の入力"): a right
    /// and a middle press, a double click as a press, and a release that comes with no capture.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws.
    ///
    /// Steps:
    /// - Over the maximize button at (210, 20), each followed by its client area's release at the same point: <c>WM_NCRBUTTONDOWN</c>,
    ///   <c>WM_NCMBUTTONDOWN</c>, <c>WM_NCLBUTTONDBLCLK</c>. Then <c>WM_NCLBUTTONUP</c> there with no press before it.
    ///
    /// Expected:
    /// - The window control's way: a right press and release, a middle press and release, a left press and release, and a left
    ///   release; each frame's message returns 0. The others: none.
    /// </remarks>
    [Fact]
    public void OtherButtonsDoubleClickAndUncapturedRelease_OverAButton_AreTheTreesInput() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("buttons", Width, Height, TitleBarKind.Custom);
            window.WindowControlHitTest = Bar;
            var controls = new List<string>();
            var others = new List<string>();
            window.WindowControlInputReceived = (in PointerInput input) => controls.Add($"{input.Kind} {input.Button}");
            window.PointerInputReceived = (in PointerInput input) => others.Add($"{input.Kind}");
            window.Show();
            HWND hwnd = window.Hwnd;
            nint maximize = ScreenLParam(hwnd, 210, 20);
            const nint client = (20 << 16) | 210;

            nint right = SendMessageW(hwnd, WM.WM_NCRBUTTONDOWN, HTMAXBUTTON, maximize);
            _ = SendMessageW(hwnd, WM.WM_RBUTTONUP, 0, client);
            nint middle = SendMessageW(hwnd, WM.WM_NCMBUTTONDOWN, HTMAXBUTTON, maximize);
            _ = SendMessageW(hwnd, WM.WM_MBUTTONUP, 0, client);
            nint doubleClick = SendMessageW(hwnd, WM.WM_NCLBUTTONDBLCLK, HTMAXBUTTON, maximize);
            _ = SendMessageW(hwnd, WM.WM_LBUTTONUP, 0, client);
            nint release = SendMessageW(hwnd, WM.WM_NCLBUTTONUP, HTMAXBUTTON, maximize);

            Assert.Equal(["Down Right", "Up Right", "Down Middle", "Up Middle", "Down Left", "Up Left", "Up Left"], controls);
            Assert.Equal((0, 0, 0, 0), (right, middle, doubleClick, release));
            Assert.Empty(others);
        });

    /// <summary>
    /// The release of one button over a title bar's button while another mouse button is held keeps the press the window
    /// control's, as the client area's release does (PR #1077's review, O3): the press ends when no button is left held.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shown window with the title bar the tree draws; the thread's keyboard state set with the left button held.
    ///
    /// Steps:
    /// - <c>WM_NCRBUTTONDOWN</c> and <c>WM_NCRBUTTONUP</c> over the close button at (260, 20); then <c>WM_MOUSEMOVE</c> at
    ///   (100, 100). The keyboard state is put back after.
    ///
    /// Expected:
    /// - The window control's way: the right press, the right release, and the move at (100, 100). The others: none.
    /// </remarks>
    [Fact]
    public void ReleaseOverAButton_WithAnotherButtonHeld_KeepsThePressTheWindowControls() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("held", Width, Height, TitleBarKind.Custom);
            window.WindowControlHitTest = Bar;
            var controls = new List<string>();
            var others = new List<string>();
            window.WindowControlInputReceived = (in PointerInput input) => controls.Add($"{input.Kind} {input.Button} {input.X},{input.Y}");
            window.PointerInputReceived = (in PointerInput input) => others.Add($"{input.Kind}");
            window.Show();
            HWND hwnd = window.Hwnd;
            nint close = ScreenLParam(hwnd, 260, 20);
            byte* saved = stackalloc byte[256];
            byte* held = stackalloc byte[256];
            _ = GetKeyboardState(saved);
            new Span<byte>(saved, 256).CopyTo(new Span<byte>(held, 256));
            held[VK.VK_LBUTTON] = 0x80;
            _ = SetKeyboardState(held);
            try
            {
                _ = SendMessageW(hwnd, WM.WM_NCRBUTTONDOWN, HTCLOSE, close);
                _ = SendMessageW(hwnd, WM.WM_NCRBUTTONUP, HTCLOSE, close);
                _ = SendMessageW(hwnd, WM.WM_MOUSEMOVE, MK.MK_LBUTTON, (100 << 16) | 100);
            }
            finally
            {
                _ = SetKeyboardState(saved);
            }

            Assert.Equal(["Down Right 260,20", "Up Right 260,20", "Move None 100,100"], controls);
            Assert.Empty(others);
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

    // The smallest width the window is tracked to, as WM_GETMINMAXINFO answers it from the width given, or DefWindowProc.
    private static int SmallestTrackedWidth(HWND hwnd, int width, bool byTheOs)
    {
        var info = new MINMAXINFO
        {
            ptMinTrackSize = new POINT { x = width, y = 1 },
        };
        _ = byTheOs ? DefWindowProcW(hwnd, WM.WM_GETMINMAXINFO, 0, (nint)(&info)) : SendMessageW(hwnd, WM.WM_GETMINMAXINFO, 0, (nint)(&info));
        return info.ptMinTrackSize.x;
    }

    private static nint HitTest(HWND hwnd, int x, int y) => SendMessageW(hwnd, WM.WM_NCHITTEST, 0, ScreenLParam(hwnd, x, y));

    // A WM_NCPOINTER* message: the pointer id in the low word of wParam and the hit test's answer in the high word, the point in
    // screen coordinates.
    private static nint NcPointer(HWND hwnd, uint message, uint pointerId, nuint hit, int x, int y) =>
        SendMessageW(hwnd, message, (hit << 16) | pointerId, ScreenLParam(hwnd, x, y));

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
