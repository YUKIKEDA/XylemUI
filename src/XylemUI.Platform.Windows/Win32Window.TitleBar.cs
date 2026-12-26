using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// Answers the OS's hit test of a point of a window from its tree's window control areas.
/// </summary>
/// <param name="x">The point's column, in physical pixels of the client area.</param>
/// <param name="y">The point's row, in physical pixels of the client area.</param>
/// <returns>The area, or <see langword="null"/> for the client area.</returns>
internal delegate WindowControlArea? WindowControlHitTest(int x, int y);

/// <content>
/// The title bar the tree draws (design §6.0.2, row TB1): with <see cref="TitleBarKind.Custom"/>, the window keeps its
/// <c>WS_OVERLAPPEDWINDOW</c> style and takes the top edge off its frame (<c>WM_NCCALCSIZE</c>), answers <c>WM_NCHITTEST</c> with the
/// band of the top edge and the tree's window control areas, turns the input over the minimize, maximize, and close buttons into the
/// tree's pointer input, and opens the system menu on a right click of the bar. The shapes are GPUI's (<c>events.rs</c> lines 764
/// to 785, 853 to 860, and 955 to 1021), with the tree's hit test of the message's point, as Avalonia's
/// <c>WindowImpl.CustomCaptionProc.cs</c> does (lines 104 to 123).
/// </content>
public sealed unsafe partial class Win32Window
{
    private const uint WmCreate = WM.WM_CREATE;
    private const uint WmNcCalcSize = WM.WM_NCCALCSIZE;
    private const uint WmGetMinMaxInfo = WM.WM_GETMINMAXINFO;
    private const uint WmNcHitTest = WM.WM_NCHITTEST;
    private const uint WmNcMouseMove = WM.WM_NCMOUSEMOVE;
    private const uint WmNcMouseLeave = WM.WM_NCMOUSELEAVE;
    private const uint WmNcLButtonDown = WM.WM_NCLBUTTONDOWN;
    private const uint WmNcLButtonUp = WM.WM_NCLBUTTONUP;
    private const uint WmNcLButtonDblClk = WM.WM_NCLBUTTONDBLCLK;
    private const uint WmNcRButtonDown = WM.WM_NCRBUTTONDOWN;
    private const uint WmNcRButtonUp = WM.WM_NCRBUTTONUP;
    private const uint WmNcMButtonDown = WM.WM_NCMBUTTONDOWN;
    private const uint WmNcMButtonUp = WM.WM_NCMBUTTONUP;
    private const uint WmNcPointerUpdate = WM.WM_NCPOINTERUPDATE;
    private const uint WmNcPointerDown = WM.WM_NCPOINTERDOWN;
    private const uint WmNcPointerUp = WM.WM_NCPOINTERUP;

    // The smallest width of the client area of a window whose tree draws its title bar, in logical pixels: three caption buttons of
    // 46 (design §6.0.2, "最小の幅"; the Fluent bar's buttons, §13.2). The OS's smallest window, 136 wide at 100 %, leaves a client
    // area of 120, where the close button would be cut.
    private const float CaptionButtonsWidth = 3 * 46;

    private readonly TitleBarKind _titleBar;

    // Whether the mouse is over one of the three buttons, as the last WM_NCMOUSEMOVE found it, and whether WM_NCMOUSELEAVE is asked
    // for (TME_LEAVE | TME_NONCLIENT).
    private bool _overButton;
    private bool _trackingNonClientLeave;

    // Whether a mouse press began over a button and is not released: its inputs, which come as the client area's messages while
    // the tree captures the mouse, go the window control's way. The same for the touch or pen whose Win32 id is held, from its
    // WM_NCPOINTERDOWN over a button to its release; null for none. Win32's pages do not say that an id is never 0, so 0 is an id.
    private bool _windowControlPress;
    private uint? _windowControlPointer;

    // Whether the message being handled is a button's, which goes the window control's way (Deliver).
    private bool _windowControlDelivery;

    /// <summary>
    /// Gets who draws the window's title bar, as it was made with.
    /// </summary>
    internal TitleBarKind TitleBar => _titleBar;

    /// <summary>
    /// Gets or sets what answers the OS's hit test of a point of the client area of a window whose tree draws its title bar: the
    /// window core's <c>HitTestWindowControl</c>; <see langword="null"/> answers every point with the client area.
    /// </summary>
    internal WindowControlHitTest? WindowControlHitTest { get; set; }

    /// <summary>
    /// Gets or sets what receives the pointer input over the minimize, maximize, and close buttons, and the input of a press that
    /// began there until its release (design §6.0.2, "クライアント領域でない所の入力"): the window input's
    /// <c>HandleWindowControlInput</c>, which passes a modal popup's backdrop. <see langword="null"/> gives it to
    /// <see cref="PointerInputReceived"/>.
    /// </summary>
    internal PointerInputHandler? WindowControlInputReceived { get; set; }

    /// <summary>
    /// Gets or sets what reads a window's DPI for the thickness of its frame (<c>GetDpiForWindow</c>), for the tests of a scale the
    /// test machine's display does not have. A function pointer, not a delegate: with a delegate type for the two seams, Counter's
    /// executable was 2,560 B larger and Todo's 2,048 B (PR #1077).
    /// </summary>
    internal static delegate* managed<HWND, uint> DpiReader { get; set; } = &ReadDpi;

    /// <summary>
    /// Gets or sets what shows the system menu and returns the command chosen (<c>TrackPopupMenu</c> with <c>TPM_RETURNCMD</c>), for
    /// the tests, which cannot leave the menu's modal loop: the menu, the point in screen coordinates, and the window.
    /// </summary>
    internal static delegate* managed<HMENU, int, int, HWND, uint> MenuTracker { get; set; } = &TrackMenu;

    // The thickness of the frame at a DPI: the resize frame and its padding, as GPUI's get_frame_thicknessx (events.rs lines 1771 to
    // 1781). The top band and the maximized window's top use the horizontal one, as GPUI's do (design §6.0.2, "当たり判定" step 2).
    private static int FrameThickness(uint dpi) => GetSystemMetricsForDpi(SM.SM_CXSIZEFRAME, dpi) + GetSystemMetricsForDpi(SM.SM_CXPADDEDBORDER, dpi);

    private static bool IsButton(nuint hit) => hit is HTMINBUTTON or HTMAXBUTTON or HTCLOSE;

    private static uint ReadDpi(HWND hwnd) => GetDpiForWindow(hwnd);

    private static uint TrackMenu(HMENU menu, int x, int y, HWND hwnd) =>
        (uint)TrackPopupMenu(menu, TPM.TPM_RETURNCMD | TPM.TPM_RIGHTBUTTON, x, y, 0, hwnd, null).Value;

    private static POINT ScreenPoint(LPARAM lParam) => new() { x = (short)((nuint)lParam & 0xFFFF), y = (short)(((nuint)lParam >> 16) & 0xFFFF) };

    // The messages of a window whose tree draws its title bar. Returns whether the message was handled, with the result it returns.
    private bool HandleTitleBarMessage(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam, ref LRESULT result)
    {
        // In the full screen the window has no frame: the OS answers for it, the client area is the whole window, and the bar's
        // buttons are plain buttons of the client area (design §6.0.2, "全画面（行 MW1）との関係").
        if (_titleBar != TitleBarKind.Custom || _fullScreen)
        {
            return false;
        }

        switch (message)
        {
            case WmCreate:
                // The frame is computed again with WM_NCCALCSIZE's answer (GPUI's notify_frame_changed, events.rs lines 853 to 860).
                _ = SetWindowPos(
                    hwnd,
                    HWND.NULL,
                    0,
                    0,
                    0,
                    0,
                    SWP.SWP_FRAMECHANGED | SWP.SWP_NOACTIVATE | SWP.SWP_NOMOVE | SWP.SWP_NOSIZE | SWP.SWP_NOZORDER | SWP.SWP_NOOWNERZORDER
                );
                return false;
            case WmNcCalcSize when wParam != 0:
                result = CalculateClientArea(hwnd, wParam, lParam);
                return true;
            case WmGetMinMaxInfo:
                KeepCaptionButtonsWidth(hwnd, lParam);
                return true;
            case WmNcHitTest:
                return HitTest(hwnd, lParam, ref result);
            case WmNcMouseMove:
                MoveOverNonClient(hwnd, wParam, lParam);
                return false;
            case WmNcMouseLeave:
                LeaveNonClient();
                return false;
            case WmNcLButtonDown or WmNcLButtonDblClk or WmNcRButtonDown or WmNcMButtonDown when IsButton(wParam):
                // Not DefWindowProc's: it would run the OS's old loop of a pressed button (GPUI's events.rs lines 1079 to 1090). A
                // double click is a press, as GPUI's lines 118 to 120 take it.
                PressOrReleaseButton(hwnd, message, lParam, PointerInputKind.Down);
                return true;
            case WmNcLButtonUp or WmNcMButtonUp or WmNcRButtonUp when IsButton(wParam):
                // A release over a button with no capture: the tree captures the mouse on a press, after which the release comes as
                // the client area's.
                PressOrReleaseButton(hwnd, message, lParam, PointerInputKind.Up);
                return true;
            case WmNcRButtonUp when (nuint)wParam == HTCAPTION:
                // DefWindowProc opens no menu over HTCAPTION in a window without a caption's top edge (spike #1010, "右クリック").
                ShowSystemMenu(hwnd, ScreenPoint(lParam));
                return true;
            case WmNcPointerDown or WmNcPointerUpdate or WmNcPointerUp:
                return TouchOrPenOverButton(message, wParam, lParam, ref result);
            default:
                return false;
        }
    }

    // WM_NCCALCSIZE with the rectangles (design §6.0.2, "枠"): DefWindowProc computes the frame, and its top edge is put back, so the
    // client area reaches the window's top; a maximized window, which the OS places a frame's thickness above the work area, keeps
    // that thickness off the top (GPUI's events.rs lines 764 to 785).
    private static LRESULT CalculateClientArea(HWND hwnd, WPARAM wParam, LPARAM lParam)
    {
        var parameters = (NCCALCSIZE_PARAMS*)lParam;
        int top = parameters->rgrc[0].top;
        LRESULT result = DefWindowProcW(hwnd, WmNcCalcSize, wParam, lParam);
        parameters->rgrc[0].top = top;
        if (IsZoomed(hwnd) != BOOL.FALSE)
        {
            parameters->rgrc[0].top += FrameThickness(DpiReader(hwnd));
        }

        return result;
    }

    // WM_GETMINMAXINFO (design §6.0.2, "最小の幅"): the smallest width the window is tracked to is at least the caption buttons'
    // width at the window's DPI with the frame of that DPI on the left and right, and the OS's own when that is wider. GPUI writes
    // its window's smallest size here in the same way (gpui_windows' events.rs lines 218 to 221). The first WM_GETMINMAXINFO comes
    // before WM_NCCREATE, with no window object to answer it; the window is sized after it is made (ResizeClient). The structure
    // arrives holding the OS's defaults, so the other fields keep them without DefWindowProc, as in GPUI. The DPI is the window's
    // when asked: a query before WM_DPICHANGED on a monitor of another DPI answers with the old one, as GPUI's does.
    private void KeepCaptionButtonsWidth(HWND hwnd, LPARAM lParam)
    {
        uint dpi = DpiReader(hwnd);
        var frame = new RECT { right = (int)MathF.Ceiling(CaptionButtonsWidth * dpi / 96f) };
        if (AdjustWindowRectExForDpi(&frame, Style, BOOL.FALSE, 0, dpi) == BOOL.FALSE)
        {
            return;
        }

        var info = (MINMAXINFO*)lParam;
        info->ptMinTrackSize.x = Math.Max(info->ptMinTrackSize.x, frame.right - frame.left);
    }

    // WM_NCHITTEST in the order of design §6.0.2, "当たり判定": the band of the top edge when not maximized, DefWindowProc for the
    // frame the OS keeps on the left, right, and bottom, and the tree's areas in the client area.
    private bool HitTest(HWND hwnd, LPARAM lParam, ref LRESULT result)
    {
        POINT point = ScreenPoint(lParam);
        _ = ScreenToClient(hwnd, &point);
        RECT client;
        _ = GetClientRect(hwnd, &client);
        if (IsZoomed(hwnd) == BOOL.FALSE)
        {
            int frame = FrameThickness(DpiReader(hwnd));
            if (point.y >= 0 && point.y <= frame)
            {
                // The band's ends are the corners: its left end, the client area's first column and the frame left of it; its right
                // end, the last column and the frame right of it. GPUI's lines 1000 to 1016 take the right end as the window's width
                // less both frames, which is the client area's width only while the frame read at the window's DPI is the one the OS
                // drew; the client area's own edge is that column at any DPI.
                result =
                    point.x <= 0 ? HTTOPLEFT
                    : point.x >= client.right - 1 ? HTTOPRIGHT
                    : HTTOP;
                return true;
            }
        }

        if (point.x < 0 || point.y < 0 || point.x >= client.right || point.y >= client.bottom)
        {
            return false;
        }

        result = WindowControlHitTest?.Invoke(point.x, point.y) switch
        {
            WindowControlArea.Drag => HTCAPTION,
            WindowControlArea.Minimize => HTMINBUTTON,
            WindowControlArea.Maximize => HTMAXBUTTON,
            WindowControlArea.Close => HTCLOSE,
            _ => HTCLIENT,
        };
        return true;
    }

    // WM_NCMOUSEMOVE (design §6.0.2, "マウスの移動"): over a button, a move of the tree's pointer, with WM_NCMOUSELEAVE asked for;
    // elsewhere, a leave of the tree when the mouse was over a button. DefWindowProc still runs, for the snap layouts' flyout.
    private void MoveOverNonClient(HWND hwnd, WPARAM wParam, LPARAM lParam)
    {
        if (IsButton(wParam))
        {
            if (!_trackingNonClientLeave)
            {
                var track = new TRACKMOUSEEVENT
                {
                    cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                    dwFlags = TME.TME_LEAVE | TME.TME_NONCLIENT,
                    hwndTrack = hwnd,
                };
                _trackingNonClientLeave = TrackMouseEvent(&track) != BOOL.FALSE;
            }

            _overButton = true;
            _ = DeliverMouse(hwnd, WmMouseMove, lParam, PointerButton.None, PointerInputKind.Move);
        }
        else if (_overButton)
        {
            _overButton = false;
            LeaveButton();
        }
    }

    // WM_NCMOUSELEAVE (design §6.0.2, decided in PR #1012's question 7): a leave of the tree only while the client area's leave is
    // not tracked, since the mouse that went from a button to the client area may send it after the client area's move.
    private void LeaveNonClient()
    {
        _trackingNonClientLeave = false;
        if (_overButton)
        {
            _overButton = false;
            if (!_trackingLeave)
            {
                LeaveButton();
            }
        }
    }

    // The tree's leave of a title bar's button, the window control's way: after the release of a press the mouse is no longer the
    // window control's, and Deliver alone would give the leave to the client area's input.
    private void LeaveButton()
    {
        _windowControlDelivery = true;
        try
        {
            Deliver(new PointerInput(PointerInputKind.Leave, 0, 0, PointerButton.None, 0, 0, 0, Now(), PointerType.Mouse));
        }
        finally
        {
            _windowControlDelivery = false;
        }
    }

    private void PressOrReleaseButton(HWND hwnd, uint message, LPARAM lParam, PointerInputKind kind)
    {
        (uint client, PointerButton button) = message switch
        {
            WmNcLButtonDown or WmNcLButtonDblClk => (WmLButtonDown, PointerButton.Left),
            WmNcLButtonUp => (WmLButtonUp, PointerButton.Left),
            WmNcRButtonDown => (WmRButtonDown, PointerButton.Right),
            WmNcRButtonUp => (WmRButtonUp, PointerButton.Right),
            WmNcMButtonDown => (WmMButtonDown, PointerButton.Middle),
            _ => (WmMButtonUp, PointerButton.Middle),
        };

        // A release ends the press only when no button is left held, as Deliver ends it for the client area's messages.
        if (DeliverMouse(hwnd, client, lParam, button, kind) is { } delivered)
        {
            _windowControlPress = kind == PointerInputKind.Down || (_windowControlPress && delivered.Buttons != 0);
        }
    }

    // Delivers a mouse message of the frame as the client area's message it stands for, the window control's way: the point in the
    // client area's coordinates, and the buttons and keys held, which a frame's message does not carry, read from the keyboard's state
    // with the button of a press or a release set or cleared. A message the OS made from touch or a pen gives nothing, as in the
    // client area (design §6.0.2, decided in PR #1012's question 26). Returns the input delivered, or null for none.
    private PointerInput? DeliverMouse(HWND hwnd, uint client, LPARAM lParam, PointerButton button, PointerInputKind kind)
    {
        POINT point = ScreenPoint(lParam);
        _ = ScreenToClient(hwnd, &point);
        nuint keys =
            (IsDown(VK.VK_LBUTTON) ? MK.MK_LBUTTON : 0u)
            | (IsDown(VK.VK_RBUTTON) ? MK.MK_RBUTTON : 0u)
            | (IsDown(VK.VK_MBUTTON) ? MK.MK_MBUTTON : 0u)
            | (IsDown(VK.VK_XBUTTON1) ? MK.MK_XBUTTON1 : 0u)
            | (IsDown(VK.VK_XBUTTON2) ? MK.MK_XBUTTON2 : 0u)
            | (IsDown(VK.VK_CONTROL) ? MK.MK_CONTROL : 0u)
            | (IsDown(VK.VK_SHIFT) ? MK.MK_SHIFT : 0u);
        uint flag = button switch
        {
            PointerButton.Left => MK.MK_LBUTTON,
            PointerButton.Right => MK.MK_RBUTTON,
            PointerButton.Middle => MK.MK_MBUTTON,
            _ => 0,
        };
        keys =
            kind == PointerInputKind.Down ? keys | flag
            : kind == PointerInputKind.Up ? keys & ~(nuint)flag
            : keys;
        nint clientLParam = (nint)(((uint)(ushort)(short)point.y << 16) | (ushort)(short)point.x);
        KeyModifiers keyState = (IsDown(VK.VK_MENU) ? KeyModifiers.Alt : 0) | (IsMetaDown() ? KeyModifiers.Meta : 0);
        if (Decode(client, keys, clientLParam, keyState, GetMessageExtraInfo(), 0, Now(), _wheelLines, _wheelChars) is not { } input)
        {
            return null;
        }

        if (input.Kind is PointerInputKind.Down or PointerInputKind.Up)
        {
            input = input with { ClickCount = Count(input) };
        }

        _windowControlDelivery = true;
        try
        {
            Deliver(input);
        }
        finally
        {
            _windowControlDelivery = false;
        }

        return input;
    }

    // WM_NCPOINTER* (design §6.0.2, "タッチとペン"): over a button, and for the touch or pen that pressed one until it is released,
    // the tree's input as in the client area, and not DefWindowProc's, which would make mouse messages of the same contact (decided in
    // PR #1012's question 26). Over HTCAPTION DefWindowProc moves the window. The high word of wParam is the hit test's answer. Only
    // a press over a button holds the pointer: a pen hovering over a button and then touching the content is the content's input,
    // which a modal popup's backdrop stops.
    private bool TouchOrPenOverButton(uint message, WPARAM wParam, LPARAM lParam, ref LRESULT result)
    {
        uint win32 = (uint)((nuint)wParam & 0xFFFF);
        nuint hit = ((nuint)wParam >> 16) & 0xFFFF;
        if (!IsButton(hit) && win32 != _windowControlPointer)
        {
            return false;
        }

        uint client = message switch
        {
            WmNcPointerDown => WM.WM_POINTERDOWN,
            WmNcPointerUp => WM.WM_POINTERUP,
            _ => WM.WM_POINTERUPDATE,
        };
        if (message == WmNcPointerDown)
        {
            _windowControlPointer = win32;
        }
        else if (message == WmNcPointerUp && win32 == _windowControlPointer)
        {
            _windowControlPointer = null;
        }

        _windowControlDelivery = true;
        try
        {
            HandleTouchOrPen(client, win32, lParam);
        }
        finally
        {
            _windowControlDelivery = false;
        }

        return true;
    }

    // The system menu on a right click of the bar (design §6.0.2, "右クリック", decided in PR #1012's question 8): its items enabled
    // as the window's state allows, Close the default item, shown at the point with the window in front, and the command chosen
    // posted as the menu's own would be (a post that fails throws, as PostSysCommand's). WM_NULL after the menu is the pattern of
    // TrackPopupMenu's remarks; it only wakes the loop, and its failure loses nothing.
    private void ShowSystemMenu(HWND hwnd, POINT screen)
    {
        HMENU menu = GetSystemMenu(hwnd, BOOL.FALSE);
        if (menu == HMENU.NULL)
        {
            return;
        }

        bool maximized = IsZoomed(hwnd) != BOOL.FALSE;
        uint normalOnly = (uint)(MF.MF_BYCOMMAND | (maximized ? MF.MF_GRAYED : MF.MF_ENABLED));
        _ = EnableMenuItem(menu, SC.SC_RESTORE, (uint)(MF.MF_BYCOMMAND | (maximized ? MF.MF_ENABLED : MF.MF_GRAYED)));
        _ = EnableMenuItem(menu, SC.SC_MAXIMIZE, normalOnly);
        _ = EnableMenuItem(menu, SC.SC_MOVE, normalOnly);
        _ = EnableMenuItem(menu, SC.SC_SIZE, normalOnly);
        _ = SetMenuDefaultItem(menu, SC.SC_CLOSE, 0);
        _ = SetForegroundWindow(hwnd);
        WorkKind waiting = UiWork.Pause();
        uint command = MenuTracker(menu, screen.x, screen.y, hwnd);
        UiWork.Resume(waiting);
        _ = PostMessageW(hwnd, WM.WM_NULL, default, default);
        if (command != 0)
        {
            Post(WmSysCommand, command);
        }
    }
}
