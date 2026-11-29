using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace TitleBarSpike;

// The window of the spike (docs/benchmarks/tb1-title-bar.md). One window a process, so the state is static.
//
// Custom modes (A, B): WM_NCCALCSIZE gives DefWindowProc the frame and puts the top back (GPUI, events.rs 764-785); maximized, the
// top moves down by the frame thickness. WM_NCHITTEST answers the top band (HTTOP*, GPUI 987-1018) and then from the fake hit list
// (HitList). Buttons: WM_NCLBUTTONDOWN on HTMINBUTTON/HTMAXBUTTON/HTCLOSE is kept from DefWindowProc and acted on at
// WM_NCLBUTTONUP over the same button (GPUI 1046-1157). Everything else (drag, double-click, system menu, Alt+Space, Snap) is
// DefWindowProc's.
internal static unsafe partial class Probe
{
    public const int LogicalWidth = 960;
    public const int LogicalHeight = 640;
    public const int LogicalStrip = 32;
    public const int LogicalButton = 46;

    private const int Capacity = 1 << 20;
    private const int NestedCapacity = 40;
    private const nuint SecondTimer = 1;
    private const nuint FrameTimer = 2;
    private const nuint CloseTimer = 3;

    // Samples of the answers inside WM_NCHITTEST: Stopwatch ticks of the hit-list answer alone and of the whole handler.
    private static readonly int[] AnswerTicks = new int[Capacity];
    private static readonly int[] HandlerTicks = new int[Capacity];

    // The messages that arrived inside DefWindowProc's WM_NCLBUTTONDOWN, a repeat of the previous one left out.
    private static readonly uint[] NestedMessage = new uint[NestedCapacity];
    private static readonly long[] NestedTicks = new long[NestedCapacity];
    private static readonly List<string> Downs = [];

    private static Options _options = null!;
    private static uint _style;
    private static uint _dpi = 96;
    private static float _scale = 1;
    private static int _strip = LogicalStrip;
    private static int _button = LogicalButton;
    private static HFONT _iconFont;
    private static HFONT _textFont;
    private static bool _active = true;
    private static int _hover;
    private static int _pressed;
    private static bool _ncTracking;
    private static nuint _lastSizeType = nuint.MaxValue;
    private static int _calcLogged;
    private static bool _lastCalcZoomed;
    private static long _runStart;

    // Counts of the current second, logged and reset by the second timer.
    private static int _secHits;
    private static int _secMouseMoves;
    private static int _secNcMoves;
    private static int _secSetCursors;
    private static int _secCrossThread;
    private static int _secGetObjects;
    private static int _secNcPointerUpdates;
    private static int _secFrameTicks;
    private static long _secMaxAnswerTicks;
    private static long _secMaxGapTicks;

    // Totals and maxima of the run.
    private static long _hits;
    private static long _mouseMoves;
    private static long _ncMoves;
    private static long _setCursors;
    private static long _crossThread;
    private static long _getObjects;
    private static long _ncPointerDowns;
    private static long _ncPointerUps;
    private static long _ncPointerUpdates;
    private static long _frameTicks;
    private static int _maxHitsPerSecond;
    private static int _maxMouseMovesPerSecond;
    private static int _maxNcMovesPerSecond;
    private static long _lastFrameTick;
    private static long _maxGapTicks;
    private static int _answers;
    private static long _answerBytes;
    private static int _answersWithBytes;
    private static long _scannedSum;
    private static int _scannedMax;
    private static int _mismatches;
    private static long _topBandAnswers;
    private static bool _pointerUpdateLogged;

    // The WM_NCLBUTTONDOWN that DefWindowProc is running, if any.
    private static bool _downActive;
    private static long _downStart;
    private static long _downLastTick;
    private static long _downMaxGap;
    private static int _nested;
    private static int _nestedTotal;
    private static long _firstSysCommand;
    private static long _firstEnterSizeMove;
    private static long _firstMoving;
    private static long _firstCaptureChanged;
    private static bool _awaitNext;

    public static int Run(Options options)
    {
        _options = options;
        _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        HINSTANCE instance = GetModuleHandleW(null);
        _style = options.NoCaption ? Ws.SysMenu | Ws.ThickFrame | Ws.MinimizeBox | Ws.MaximizeBox : Ws.OverlappedWindow;

        HWND hwnd;
        fixed (char* className = "XylemUI.TitleBarSpike")
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                style = 0x0001 | 0x0002, // CS_VREDRAW | CS_HREDRAW
                lpfnWndProc = &WindowProcedure,
                hInstance = instance,
                hCursor = LoadCursorW(HINSTANCE.NULL, IDC.IDC_ARROW),
                lpszClassName = className,
            };
            if (RegisterClassExW(&windowClass) == 0)
            {
                throw new InvalidOperationException("RegisterClassExW failed: " + Marshal.GetLastSystemError());
            }

            string title = "TB1 spike (" + options.Mode + ")";
            fixed (char* windowName = title)
            {
                hwnd = CreateWindowExW(
                    0,
                    className,
                    windowName,
                    _style,
                    CW_USEDEFAULT,
                    CW_USEDEFAULT,
                    CW_USEDEFAULT,
                    CW_USEDEFAULT,
                    HWND.NULL,
                    HMENU.NULL,
                    instance,
                    null
                );
            }
        }

        if (hwnd == HWND.NULL)
        {
            throw new InvalidOperationException("CreateWindowExW failed: " + Marshal.GetLastSystemError());
        }

        _dpi = GetDpiForWindow(hwnd);
        _scale = _dpi / 96f;
        UpdateMetrics();

        // The outer size of a standard window whose client area is the logical size; a custom window's client area is taller by
        // the caption and the top frame. SWP_FRAMECHANGED makes WM_NCCALCSIZE run with the custom frame (GPUI's WM_CREATE).
        var frame = new RECT { right = Scale(LogicalWidth), bottom = Scale(LogicalHeight) };
        _ = AdjustWindowRectExForDpi(&frame, _style, BOOL.FALSE, 0, _dpi);
        _ = SetWindowPos(
            hwnd,
            HWND.NULL,
            0,
            0,
            frame.right - frame.left,
            frame.bottom - frame.top,
            Swp.NoMove | Swp.NoZOrder | Swp.NoActivate | Swp.FrameChanged
        );

        ApplyDwm(hwnd);
        _ = ShowWindow(hwnd, Sw.Show);
        _ = UpdateWindow(hwnd);
        LogWindow(hwnd, "window", null);

        _ = SetTimer(hwnd, SecondTimer, 1000, null);
        _ = SetTimer(hwnd, FrameTimer, 15, null);
        if (options.Seconds > 0)
        {
            _ = SetTimer(hwnd, CloseTimer, (uint)(options.Seconds * 1000), null);
        }

        _runStart = Stopwatch.GetTimestamp();
        _lastFrameTick = _runStart;
        MSG message;
        while ((int)GetMessageW(&message, HWND.NULL, 0, 0) > 0)
        {
            _ = TranslateMessage(&message);
            _ = DispatchMessageW(&message);
        }

        Summary();
        return 0;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetMessageExtraInfo();

    // No managed exception leaves the window procedure; a failed message is logged and goes to DefWindowProc.
    [UnmanagedCallersOnly]
    private static LRESULT WindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            LRESULT result = 0;
            if (Handle(hwnd, message, wParam, lParam, ref result))
            {
                return result;
            }
        }
        catch (Exception exception)
        {
            try
            {
                new JsonLine("exception").Str("message", Wm.Name(message)).Str("exception", exception.ToString()).Write();
            }
            catch (IOException) { }
        }

        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private static bool Handle(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam, ref LRESULT result)
    {
        if (_downActive)
        {
            RecordNested(message);
        }
        else if (_awaitNext && message != Wm.Timer)
        {
            _awaitNext = false;
            new JsonLine("after_down")
                .Str("message", Wm.Name(message))
                .Num("ms_since_down", Log.TicksToMs(Stopwatch.GetTimestamp() - _downStart))
                .Write();
        }

        switch (message)
        {
            case Wm.NcCalcSize:
                return _options.Custom && NcCalcSize(hwnd, wParam, lParam, ref result);
            case Wm.NcHitTest:
                return NcHitTest(hwnd, lParam, ref result);
            case Wm.NcMouseMove:
                _ncMoves++;
                _secNcMoves++;
                if (_options.Custom)
                {
                    SetHover(hwnd, (int)(nuint)wParam);
                    TrackNonClientLeave(hwnd);
                    if (_options.EatNcMouseMove)
                    {
                        result = 0;
                        return true;
                    }
                }

                return false;
            case Wm.NcMouseLeave:
                _ncTracking = false;
                if (_options.Custom)
                {
                    SetHover(hwnd, 0);
                }

                return false;
            case Wm.MouseMove:
                _mouseMoves++;
                _secMouseMoves++;
                if (_options.Custom)
                {
                    SetHover(hwnd, 0);
                }

                return false;
            case Wm.SetCursor:
                _setCursors++;
                _secSetCursors++;
                return false;
            case Wm.GetObject:
                _getObjects++;
                _secGetObjects++;
                return false;
            case Wm.NcLButtonDown:
                return NcLButtonDown(hwnd, wParam, lParam, ref result);
            case Wm.NcLButtonUp:
                return NcLButtonUp(hwnd, wParam, ref result);
            case Wm.NcLButtonDblClk:
            case Wm.NcRButtonDown:
            case Wm.NcRButtonUp:
                new JsonLine("nc_button")
                    .Str("message", Wm.Name(message))
                    .Str("ht", Ht.Name((int)(nuint)wParam))
                    .Str("source", Source())
                    .Write();
                if (message == Wm.NcRButtonUp && _options.Custom && (int)(nuint)wParam == Ht.Caption)
                {
                    // DefWindowProc showed no system menu on the drawn strip (the top edge is client area), so the window shows
                    // it itself, as Windows Terminal does: the menu at the pointer, and its command sent as WM_SYSCOMMAND.
                    ShowSystemMenu(hwnd, lParam);
                    result = 0;
                    return true;
                }

                return false;
            case Wm.NcPointerDown:
            case Wm.NcPointerUp:
            case Wm.NcPointerUpdate:
                NcPointer(message, wParam, lParam);
                return false;
            case Wm.SysCommand:
                new JsonLine("syscommand")
                    .Str("command", "0x" + ((nuint)wParam & 0xFFF0).ToString("X4", CultureInfo.InvariantCulture))
                    .Num("low_bits", (long)((nuint)wParam & 0xF))
                    .Write();
                return false;
            case Wm.EnterSizeMove:
            case Wm.ExitSizeMove:
            case Wm.EnterMenuLoop:
            case Wm.ExitMenuLoop:
                new JsonLine("modal").Str("message", Wm.Name(message)).Write();
                return false;
            case Wm.Activate:
                _active = ((nuint)wParam & 0xFFFF) != 0;
                new JsonLine("activate").Bool("active", _active).Write();
                InvalidateStrip(hwnd);
                return false;
            case Wm.NcActivate:
                new JsonLine("ncactivate").Bool("active", (nuint)wParam != 0).Write();
                return false;
            case Wm.Size:
                OnSize(hwnd, (nuint)wParam);
                return false;
            case Wm.DpiChanged:
                OnDpiChanged(hwnd, wParam, lParam);
                result = 0;
                return true;
            case Wm.EraseBkgnd:
                result = 1;
                return true;
            case Wm.Paint:
                Paint(hwnd);
                result = 0;
                return true;
            case Wm.Timer:
                OnTimer(hwnd, (nuint)wParam);
                result = 0;
                return true;
            case Wm.Close:
                new JsonLine("close").Write();
                _ = DestroyWindow(hwnd);
                result = 0;
                return true;
            case Wm.Destroy:
                PostQuitMessage(0);
                result = 0;
                return true;
            default:
                return false;
        }
    }

    // GPUI's form: DefWindowProc computes the frame, the top is put back, and a maximized window's top moves down by the frame
    // thickness (it hangs over the monitor by that much).
    private static bool NcCalcSize(HWND hwnd, WPARAM wParam, LPARAM lParam, ref LRESULT result)
    {
        if ((nuint)wParam == 0)
        {
            return false;
        }

        // rgrc[0], the first field of NCCALCSIZE_PARAMS: the proposed window rectangle, which becomes the client rectangle.
        var rect = (RECT*)lParam;
        RECT proposed = *rect;
        int top = rect->top;
        result = DefWindowProcW(hwnd, Wm.NcCalcSize, wParam, lParam);
        RECT byDefault = *rect;
        rect->top = top;
        bool zoomed = IsZoomed(hwnd) != BOOL.FALSE;
        int autoHideEdges = 0;
        if (zoomed)
        {
            rect->top += FrameX(GetDpiForWindow(hwnd));
            if (_options.AutoHideFix)
            {
                autoHideEdges = AutoHideEdges(hwnd, rect);
            }
        }

        if (_calcLogged < 3 || zoomed != _lastCalcZoomed)
        {
            _calcLogged++;
            _lastCalcZoomed = zoomed;
            new JsonLine("nccalcsize")
                .Bool("zoomed", zoomed)
                .Raw("proposed", Rect(proposed))
                .Raw("by_defwindowproc", Rect(byDefault))
                .Raw("client", Rect(*rect))
                .Num("autohide_edges", autoHideEdges)
                .Write();
        }

        return true;
    }

    // Windows Terminal's form (research §4): leave 2 px at each edge that has an auto-hide taskbar, so that it can show.
    private static int AutoHideEdges(HWND hwnd, RECT* rect)
    {
        if ((AutoHideState() & Misc.AbsAutoHide) == 0)
        {
            return 0;
        }

        HMONITOR monitor = MonitorFromWindow(hwnd, MONITOR.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        _ = GetMonitorInfoW(monitor, &info);
        int edges = 0;
        for (uint edge = 0; edge < 4; edge++)
        {
            var data = new APPBARDATA
            {
                cbSize = (uint)sizeof(APPBARDATA),
                uEdge = edge,
                rc = info.rcMonitor,
            };
            if (SHAppBarMessage(Misc.AbmGetAutoHideBarEx, &data) == 0)
            {
                continue;
            }

            edges |= 1 << (int)edge;
            switch (edge)
            {
                case 0:
                    rect->left += 2;
                    break;
                case 1:
                    rect->top += 2;
                    break;
                case 2:
                    rect->right -= 2;
                    break;
                default:
                    rect->bottom -= 2;
                    break;
            }
        }

        return edges;
    }

    private static bool NcHitTest(HWND hwnd, LPARAM lParam, ref LRESULT result)
    {
        long handlerStart = Stopwatch.GetTimestamp();
        _hits++;
        _secHits++;
        if ((InSendMessageEx(null) & (Misc.IsmexSend | Misc.IsmexNotify)) != 0)
        {
            _crossThread++;
            _secCrossThread++;
        }

        if (!_options.Custom)
        {
            return false;
        }

        var point = new POINT { x = (short)((nint)lParam & 0xFFFF), y = (short)(((nint)lParam >> 16) & 0xFFFF) };
        _ = ScreenToClient(hwnd, &point);
        RECT client = default;
        _ = GetClientRect(hwnd, &client);

        // DefWindowProc gives the removed top edge 1 px, so the band is answered here (GPUI 987-1018; its frame_y is
        // get_frame_thicknessx). x runs from -frame to 0 on the left frame; the right test matches GPUI's right - 2 * frame_x.
        if (IsZoomed(hwnd) == BOOL.FALSE && point.y >= 0 && point.y <= FrameX(_dpi))
        {
            _topBandAnswers++;
            result = point.x <= 0 ? Ht.TopLeft
                : point.x >= client.right - 1 ? Ht.TopRight
                : Ht.Top;
            return true;
        }

        // The left, right, and bottom frames are the OS's (DefWindowProc).
        if (point.x < 0 || point.y < 0 || point.x >= client.right || point.y >= client.bottom)
        {
            return false;
        }

        float x = point.x / _scale;
        float y = point.y / _scale;
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        long answerStart = Stopwatch.GetTimestamp();
        byte mark = HitList.Answer(x, y);
        long answerEnd = Stopwatch.GetTimestamp();
        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();

        int ht = mark switch
        {
            HitList.Drag => Ht.Caption,
            HitList.Minimize => Ht.MinButton,
            HitList.Maximize => Ht.MaxButton,
            HitList.Close => Ht.Close,
            _ => Ht.Client,
        };
        if (ht != Geometry(point.x, point.y, client.right))
        {
            _mismatches++;
        }

        long handlerEnd = Stopwatch.GetTimestamp();
        Record(answerEnd - answerStart, handlerEnd - handlerStart, bytesAfter - bytesBefore);
        result = ht;
        return true;
    }

    // The same answer from the strip's arithmetic (Windows Terminal's form), to check the hit list's answer.
    private static int Geometry(int x, int y, int width)
    {
        if (y >= _strip)
        {
            return Ht.Client;
        }

        return x >= width - _button ? Ht.Close
            : x >= width - (2 * _button) ? Ht.MaxButton
            : x >= width - (3 * _button) ? Ht.MinButton
            : Ht.Caption;
    }

    private static void Record(long answer, long handler, long bytes)
    {
        if (_answers < Capacity)
        {
            AnswerTicks[_answers] = (int)Math.Min(answer, int.MaxValue);
            HandlerTicks[_answers] = (int)Math.Min(handler, int.MaxValue);
        }

        _answers++;
        if (bytes != 0)
        {
            _answerBytes += bytes;
            _answersWithBytes++;
        }

        int scanned = HitList.LastScanned;
        _scannedSum += scanned;
        if (scanned > _scannedMax)
        {
            _scannedMax = scanned;
        }

        if (answer > _secMaxAnswerTicks)
        {
            _secMaxAnswerTicks = answer;
        }
    }

    private static void SetHover(HWND hwnd, int ht)
    {
        int hover = ht is Ht.MinButton or Ht.MaxButton or Ht.Close ? ht : 0;
        if (hover != _hover)
        {
            _hover = hover;
            InvalidateStrip(hwnd);
        }
    }

    private static void TrackNonClientLeave(HWND hwnd)
    {
        if (_ncTracking)
        {
            return;
        }

        var track = new TRACKMOUSEEVENT
        {
            cbSize = (uint)sizeof(TRACKMOUSEEVENT),
            dwFlags = Misc.TmeLeave | Misc.TmeNonClient,
            hwndTrack = hwnd,
        };
        _ = TrackMouseEvent(&track);
        _ncTracking = true;
    }

    private static bool NcLButtonDown(HWND hwnd, WPARAM wParam, LPARAM lParam, ref LRESULT result)
    {
        int ht = (int)(nuint)wParam;
        string source = Source();
        if (_options.Custom && ht is Ht.MinButton or Ht.MaxButton or Ht.Close)
        {
            // Kept from DefWindowProc, which would draw and track the old caption buttons (GPUI 1079-1090).
            _pressed = ht;
            InvalidateStrip(hwnd);
            new JsonLine("nc_down").Str("ht", Ht.Name(ht)).Str("source", source).Str("handled", "own").Write();
            result = 0;
            return true;
        }

        if (_options.PostMouseMove && ht == Ht.Caption)
        {
            // Flutter's fix (host_window.cc 411-426): a posted WM_MOUSEMOVE ends DefWindowProc's wait for a move.
            POINT cursor = default;
            _ = GetCursorPos(&cursor);
            _ = ScreenToClient(hwnd, &cursor);
            _ = PostMessageW(hwnd, Wm.MouseMove, 0, (nint)(((cursor.y & 0xFFFF) << 16) | (cursor.x & 0xFFFF)));
        }

        _nested = 0;
        _nestedTotal = 0;
        _downMaxGap = 0;
        _firstSysCommand = -1;
        _firstEnterSizeMove = -1;
        _firstMoving = -1;
        _firstCaptureChanged = -1;
        _downStart = Stopwatch.GetTimestamp();
        _downLastTick = _downStart;
        _downActive = true;
        try
        {
            result = DefWindowProcW(hwnd, Wm.NcLButtonDown, wParam, lParam);
        }
        finally
        {
            _downActive = false;
        }

        long end = Stopwatch.GetTimestamp();
        if (end - _downLastTick > _downMaxGap)
        {
            _downMaxGap = end - _downLastTick;
        }

        var nested = new StringBuilder("[");
        for (int i = 0; i < _nested; i++)
        {
            if (i > 0)
            {
                nested.Append(',');
            }

            nested.Append("[\"").Append(Wm.Name(NestedMessage[i])).Append("\",").Append(Log.Num(Log.TicksToMs(NestedTicks[i]))).Append(']');
        }

        nested.Append(']');
        double total = Log.TicksToMs(end - _downStart);
        double firstMessage = _nested > 0 ? Log.TicksToMs(NestedTicks[0]) : double.NaN;
        new JsonLine("nc_down")
            .Str("ht", Ht.Name(ht))
            .Str("source", source)
            .Str("handled", "DefWindowProc")
            .Bool("post_mousemove", _options.PostMouseMove)
            .Num("defwindowproc_ms", total)
            .Num("first_nested_ms", firstMessage)
            .Num("first_syscommand_ms", Ms(_firstSysCommand))
            .Num("first_entersizemove_ms", Ms(_firstEnterSizeMove))
            .Num("first_moving_ms", Ms(_firstMoving))
            .Num("first_capturechanged_ms", Ms(_firstCaptureChanged))
            .Num("max_frame_timer_gap_ms", Log.TicksToMs(_downMaxGap))
            .Num("nested_total", _nestedTotal)
            .Raw("nested", nested.ToString())
            .Write();

        Downs.Add(
            "{\"ht\":\""
                + Ht.Name(ht)
                + "\",\"source\":\""
                + source
                + "\",\"defwindowproc_ms\":"
                + Log.Num(total)
                + ",\"first_syscommand_ms\":"
                + Log.Num(Ms(_firstSysCommand))
                + ",\"max_frame_timer_gap_ms\":"
                + Log.Num(Log.TicksToMs(_downMaxGap))
                + "}"
        );
        _awaitNext = true;
        return true;
    }

    private static double Ms(long ticks) => ticks < 0 ? double.NaN : Log.TicksToMs(ticks);

    private static void RecordNested(uint message)
    {
        long t = Stopwatch.GetTimestamp() - _downStart;
        switch (message)
        {
            case Wm.SysCommand when _firstSysCommand < 0:
                _firstSysCommand = t;
                break;
            case Wm.EnterSizeMove when _firstEnterSizeMove < 0:
                _firstEnterSizeMove = t;
                break;
            case Wm.Moving when _firstMoving < 0:
                _firstMoving = t;
                break;
            case Wm.CaptureChanged when _firstCaptureChanged < 0:
                _firstCaptureChanged = t;
                break;
        }

        _nestedTotal++;
        if (_nested > 0 && NestedMessage[_nested - 1] == message)
        {
            return;
        }

        if (_nested < NestedCapacity)
        {
            NestedMessage[_nested] = message;
            NestedTicks[_nested] = t;
            _nested++;
        }
    }

    private static void ShowSystemMenu(HWND hwnd, LPARAM lParam)
    {
        // WM_NCRBUTTONUP's point is in screen coordinates. TPM_RETURNCMD (0x100) | TPM_RIGHTBUTTON (0x2).
        int x = (short)((nint)lParam & 0xFFFF);
        int y = (short)(((nint)lParam >> 16) & 0xFFFF);
        HMENU menu = GetSystemMenu(hwnd, BOOL.FALSE);
        int command = TrackPopupMenu(menu, 0x0100 | 0x0002, x, y, 0, hwnd, null);
        new JsonLine("system_menu").Num("x", x).Num("y", y).Str("menu", menu == HMENU.NULL ? "null" : "ok").Num("command", command).Write();
        if (command != 0)
        {
            _ = PostMessageW(hwnd, Wm.SysCommand, (nuint)command, 0);
        }
    }

    // GPUI's form: an action only on a release over the button that was pressed.
    private static bool NcLButtonUp(HWND hwnd, WPARAM wParam, ref LRESULT result)
    {
        int ht = (int)(nuint)wParam;
        if (!_options.Custom || _pressed == 0)
        {
            new JsonLine("nc_up").Str("ht", Ht.Name(ht)).Str("handled", "DefWindowProc").Write();
            return false;
        }

        int pressed = _pressed;
        _pressed = 0;
        InvalidateStrip(hwnd);
        string action = "none";
        if (ht == pressed)
        {
            switch (ht)
            {
                case Ht.MinButton:
                    _ = ShowWindowAsync(hwnd, Sw.Minimize);
                    action = "minimize";
                    break;
                case Ht.MaxButton:
                    bool zoomed = IsZoomed(hwnd) != BOOL.FALSE;
                    _ = ShowWindowAsync(hwnd, zoomed ? Sw.Normal : Sw.Maximize);
                    action = zoomed ? "restore" : "maximize";
                    break;
                case Ht.Close:
                    _ = PostMessageW(hwnd, Wm.Close, 0, 0);
                    action = "close";
                    break;
            }
        }

        new JsonLine("nc_up").Str("ht", Ht.Name(ht)).Str("pressed", Ht.Name(pressed)).Str("action", action).Write();
        result = 0;
        return true;
    }

    // Where the mouse message came from: a mouse, or a pen or touch that Windows turned into mouse messages.
    private static string Source()
    {
        uint extra = (uint)GetMessageExtraInfo();
        if ((extra & Misc.SignatureMask) != Misc.MiFromPenOrTouch)
        {
            return "mouse";
        }

        return (extra & Misc.TouchBit) != 0 ? "touch" : "pen";
    }

    private static void NcPointer(uint message, WPARAM wParam, LPARAM lParam)
    {
        uint id = (uint)((nuint)wParam & 0xFFFF);
        int ht = (int)(((nuint)wParam >> 16) & 0xFFFF);
        uint type = 0;
        _ = GetPointerType(id, &type);
        if (message == Wm.NcPointerUpdate)
        {
            _ncPointerUpdates++;
            _secNcPointerUpdates++;
            if (_pointerUpdateLogged)
            {
                return;
            }

            _pointerUpdateLogged = true;
        }
        else if (message == Wm.NcPointerDown)
        {
            _ncPointerDowns++;
            _pointerUpdateLogged = false;
        }
        else
        {
            _ncPointerUps++;
        }

        new JsonLine("nc_pointer")
            .Str("message", Wm.Name(message))
            .Num("pointer_id", id)
            .Str("type", Misc.PointerType(type))
            .Str("ht", Ht.Name(ht))
            .Num("x", (short)((nint)lParam & 0xFFFF))
            .Num("y", (short)(((nint)lParam >> 16) & 0xFFFF))
            .Write();
    }

    private static void OnTimer(HWND hwnd, nuint id)
    {
        switch (id)
        {
            case FrameTimer:
                long now = Stopwatch.GetTimestamp();
                long gap = now - _lastFrameTick;
                _lastFrameTick = now;
                _frameTicks++;
                _secFrameTicks++;
                if (gap > _secMaxGapTicks)
                {
                    _secMaxGapTicks = gap;
                }

                if (gap > _maxGapTicks)
                {
                    _maxGapTicks = gap;
                }

                if (_downActive)
                {
                    long downGap = now - _downLastTick;
                    if (downGap > _downMaxGap)
                    {
                        _downMaxGap = downGap;
                    }

                    _downLastTick = now;
                }

                break;
            case SecondTimer:
                LogSecond();
                break;
            case CloseTimer:
                _ = KillTimer(hwnd, CloseTimer);
                _ = PostMessageW(hwnd, Wm.Close, 0, 0);
                break;
        }
    }

    private static void LogSecond()
    {
        bool any = _secHits != 0 || _secMouseMoves != 0 || _secNcMoves != 0 || _secNcPointerUpdates != 0 || _secGetObjects != 0;
        if (any)
        {
            new JsonLine("second")
                .Num("nchittest", _secHits)
                .Num("mousemove", _secMouseMoves)
                .Num("ncmousemove", _secNcMoves)
                .Num("setcursor", _secSetCursors)
                .Num("nchittest_cross_thread", _secCrossThread)
                .Num("getobject", _secGetObjects)
                .Num("ncpointerupdate", _secNcPointerUpdates)
                .Num("frame_timer_ticks", _secFrameTicks)
                .Num("max_frame_timer_gap_ms", Log.TicksToMs(_secMaxGapTicks))
                .Num("max_answer_ns", Log.TicksToNs(_secMaxAnswerTicks))
                .Write();
        }

        _maxHitsPerSecond = Math.Max(_maxHitsPerSecond, _secHits);
        _maxMouseMovesPerSecond = Math.Max(_maxMouseMovesPerSecond, _secMouseMoves);
        _maxNcMovesPerSecond = Math.Max(_maxNcMovesPerSecond, _secNcMoves);
        _secHits = 0;
        _secMouseMoves = 0;
        _secNcMoves = 0;
        _secSetCursors = 0;
        _secCrossThread = 0;
        _secGetObjects = 0;
        _secNcPointerUpdates = 0;
        _secFrameTicks = 0;
        _secMaxAnswerTicks = 0;
        _secMaxGapTicks = 0;
    }

    private static void OnSize(HWND hwnd, nuint type)
    {
        RECT client = default;
        _ = GetClientRect(hwnd, &client);
        HitList.Layout(client.right, client.bottom, _strip, _button, _scale);
        _ = InvalidateRect(hwnd, null, BOOL.FALSE);
        if (type != _lastSizeType)
        {
            _lastSizeType = type;
            string name = type switch
            {
                Misc.SizeRestored => "restored",
                Misc.SizeMinimized => "minimized",
                Misc.SizeMaximized => "maximized",
                _ => type.ToString(CultureInfo.InvariantCulture),
            };
            LogWindow(hwnd, "size", name);
        }
    }

    private static void OnDpiChanged(HWND hwnd, WPARAM wParam, LPARAM lParam)
    {
        _dpi = (uint)(((nuint)wParam >> 16) & 0xFFFF);
        _scale = _dpi / 96f;
        UpdateMetrics();
        var suggested = (RECT*)lParam;
        _ = SetWindowPos(
            hwnd,
            HWND.NULL,
            suggested->left,
            suggested->top,
            suggested->right - suggested->left,
            suggested->bottom - suggested->top,
            Swp.NoZOrder | Swp.NoActivate
        );
        LogWindow(hwnd, "dpi_changed", null);
    }

    private static void ApplyDwm(HWND hwnd)
    {
        if (_options.Dark)
        {
            BOOL dark = BOOL.TRUE;
            int hr = DwmSetWindowAttribute(hwnd, Dwma.UseImmersiveDarkMode, &dark, (uint)sizeof(BOOL));
            new JsonLine("dark_mode").Str("hr", Hr(hr)).Write();
        }

        if (_options.Mica)
        {
            int backdrop = _options.Backdrop;
            int setResult = DwmSetWindowAttribute(hwnd, Dwma.SystemBackdropType, &backdrop, sizeof(int));
            var margins = new MARGINS
            {
                cxLeftWidth = -1,
                cxRightWidth = -1,
                cyTopHeight = -1,
                cyBottomHeight = -1,
            };
            int extendResult = DwmExtendFrameIntoClientArea(hwnd, &margins);
            int read = -1;
            int readResult = DwmGetWindowAttribute(hwnd, Dwma.SystemBackdropType, &read, sizeof(int));
            new JsonLine("backdrop")
                .Num("requested", backdrop)
                .Str("set_hr", Hr(setResult))
                .Str("extend_hr", Hr(extendResult))
                .Str("read_hr", Hr(readResult))
                .Num("read", read)
                .Write();
        }
    }

    private static void Paint(HWND hwnd)
    {
        PAINTSTRUCT paint;
        HDC dc = BeginPaint(hwnd, &paint);
        RECT client = default;
        _ = GetClientRect(hwnd, &client);
        bool mica = _options.Mica;
        int top = _options.Custom ? _strip : 0;
        Fill(dc, 0, top, client.right, client.bottom, mica ? 0x000000u : 0xFFFFFFu);
        if (_options.Custom)
        {
            PaintStrip(hwnd, dc, client.right);
        }

        _ = SetBkMode(dc, Misc.Transparent);
        _ = SetTextColor(dc, new COLORREF(mica ? 0xFFFFFFu : 0x202020u));
        HGDIOBJ old = SelectObject(dc, new HGDIOBJ(_textFont.Value));
        string text =
            "TB1 spike, mode "
            + _options.Mode
            + "\nMove the mouse over the window for 10 s, hover the maximize button, press Win+Z, minimize, maximize."
            + "\nThe console and the log file get one JSON line a second while the mouse moves.\nLog: "
            + (Log.FilePath ?? "");
        var textRect = new RECT
        {
            left = Scale(16),
            top = top + Scale(16),
            right = client.right - Scale(16),
            bottom = client.bottom,
        };
        fixed (char* chars = text)
        {
            _ = DrawTextW(dc, chars, text.Length, &textRect, Misc.DtLeft | Misc.DtNoPrefix);
        }

        _ = SelectObject(dc, old);
        _ = EndPaint(hwnd, &paint);
    }

    private static void PaintStrip(HWND hwnd, HDC dc, int width)
    {
        bool mica = _options.Mica;
        Fill(dc, 0, 0, width, _strip, mica ? 0x000000u : _active ? 0xF3F3F3u : 0xFAFAFAu);
        uint ink = mica ? 0xFFFFFFu : _active ? 0x1A1A1Au : 0x8A8A8Au;
        _ = SetBkMode(dc, Misc.Transparent);

        HGDIOBJ old = SelectObject(dc, new HGDIOBJ(_textFont.Value));
        _ = SetTextColor(dc, new COLORREF(ink));
        string title = "TB1 spike (" + _options.Mode + ")";
        var titleRect = new RECT
        {
            left = Scale(12),
            top = 0,
            right = width - (3 * _button),
            bottom = _strip,
        };
        fixed (char* chars = title)
        {
            _ = DrawTextW(dc, chars, title.Length, &titleRect, Misc.DtLeft | Misc.DtVCenter | Misc.DtSingleLine | Misc.DtNoPrefix);
        }

        _ = SelectObject(dc, new HGDIOBJ(_iconFont.Value));
        bool zoomed = IsZoomed(hwnd) != BOOL.FALSE;
        for (int i = 0; i < 3; i++)
        {
            int ht = i == 0 ? Ht.MinButton : i == 1 ? Ht.MaxButton : Ht.Close;
            int left = width - ((3 - i) * _button);
            bool isClose = ht == Ht.Close;
            bool lit = ht == _pressed || ht == _hover;
            if (ht == _pressed)
            {
                Fill(dc, left, 0, left + _button, _strip, isClose ? 0x7A70F1u : 0xCCCCCCu);
            }
            else if (ht == _hover)
            {
                // #E81123, Windows' close button on hover (COLORREF is 0x00BBGGRR).
                Fill(dc, left, 0, left + _button, _strip, isClose ? 0x2311E8u : 0xE5E5E5u);
            }

            _ = SetTextColor(dc, new COLORREF(isClose && lit ? 0xFFFFFFu : ink));
            string glyph = ht switch
            {
                Ht.MinButton => "",
                Ht.MaxButton => zoomed ? "" : "",
                _ => "",
            };
            var glyphRect = new RECT
            {
                left = left,
                top = 0,
                right = left + _button,
                bottom = _strip,
            };
            fixed (char* chars = glyph)
            {
                _ = DrawTextW(dc, chars, glyph.Length, &glyphRect, Misc.DtCenter | Misc.DtVCenter | Misc.DtSingleLine | Misc.DtNoPrefix);
            }
        }

        _ = SelectObject(dc, old);
    }

    private static void Fill(HDC dc, int left, int top, int right, int bottom, uint color)
    {
        HBRUSH brush = CreateSolidBrush(new COLORREF(color));
        var rect = new RECT
        {
            left = left,
            top = top,
            right = right,
            bottom = bottom,
        };
        _ = FillRect(dc, &rect, brush);
        _ = DeleteObject(new HGDIOBJ(brush.Value));
    }

    private static void InvalidateStrip(HWND hwnd)
    {
        if (!_options.Custom)
        {
            return;
        }

        RECT client = default;
        _ = GetClientRect(hwnd, &client);
        var rect = new RECT
        {
            left = 0,
            top = 0,
            right = client.right,
            bottom = _strip,
        };
        _ = InvalidateRect(hwnd, &rect, BOOL.FALSE);
    }

    private static void UpdateMetrics()
    {
        _strip = Scale(LogicalStrip);
        _button = Scale(LogicalButton);
        if (_iconFont != HFONT.NULL)
        {
            _ = DeleteObject(new HGDIOBJ(_iconFont.Value));
        }

        if (_textFont != HFONT.NULL)
        {
            _ = DeleteObject(new HGDIOBJ(_textFont.Value));
        }

        fixed (char* icon = "Segoe Fluent Icons")
        {
            _iconFont = CreateFontW(-Scale(10), 0, 0, 0, 400, 0, 0, 0, Misc.DefaultCharset, 0, 0, Misc.ClearTypeQuality, 0, icon);
        }

        fixed (char* face = "Segoe UI")
        {
            _textFont = CreateFontW(-Scale(12), 0, 0, 0, 400, 0, 0, 0, Misc.DefaultCharset, 0, 0, Misc.ClearTypeQuality, 0, face);
        }
    }

    private static int Scale(int logical) => (int)MathF.Round(logical * _scale);

    private static int FrameX(uint dpi) =>
        GetSystemMetricsForDpi(Sm.CxSizeFrame, dpi) + GetSystemMetricsForDpi(Sm.CxPaddedBorder, dpi);

    private static int FrameY(uint dpi) =>
        GetSystemMetricsForDpi(Sm.CySizeFrame, dpi) + GetSystemMetricsForDpi(Sm.CxPaddedBorder, dpi);

    private static uint AutoHideState()
    {
        var data = new APPBARDATA { cbSize = (uint)sizeof(APPBARDATA) };
        return (uint)SHAppBarMessage(Misc.AbmGetState, &data);
    }

    private static void LogWindow(HWND hwnd, string name, string? sizeType)
    {
        uint dpi = GetDpiForWindow(hwnd);
        RECT window = default;
        RECT client = default;
        _ = GetWindowRect(hwnd, &window);
        _ = GetClientRect(hwnd, &client);
        RECT insets = default;
        _ = AdjustWindowRectExForDpi(&insets, _style, BOOL.FALSE, 0, dpi);
        HMONITOR monitor = MonitorFromWindow(hwnd, MONITOR.MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        _ = GetMonitorInfoW(monitor, &info);
        string frame =
            "{\"cxsizeframe\":"
            + Log.Num(GetSystemMetricsForDpi(Sm.CxSizeFrame, dpi))
            + ",\"cysizeframe\":"
            + Log.Num(GetSystemMetricsForDpi(Sm.CySizeFrame, dpi))
            + ",\"cxpaddedborder\":"
            + Log.Num(GetSystemMetricsForDpi(Sm.CxPaddedBorder, dpi))
            + ",\"cycaption\":"
            + Log.Num(GetSystemMetricsForDpi(Sm.CyCaption, dpi))
            + ",\"cxsize\":"
            + Log.Num(GetSystemMetricsForDpi(Sm.CxSize, dpi))
            + ",\"cysize\":"
            + Log.Num(GetSystemMetricsForDpi(Sm.CySize, dpi))
            + ",\"frame_x\":"
            + Log.Num(FrameX(dpi))
            + ",\"frame_y\":"
            + Log.Num(FrameY(dpi))
            + "}";
        var line = new JsonLine(name)
            .Str("hwnd", "0x" + ((nint)hwnd.Value).ToString("X", CultureInfo.InvariantCulture))
            .Str("mode", _options.Mode)
            .Str("style", "0x" + _style.ToString("X8", CultureInfo.InvariantCulture))
            .Num("dpi", dpi)
            .Num("scale", _scale)
            .Num("strip_px", _strip)
            .Num("button_px", _button)
            .Raw("frame", frame)
            .Raw("adjust_insets", Rect(insets))
            .Raw("window_rect", Rect(window))
            .Raw("client_rect", Rect(client))
            .Raw("extended_frame_bounds", DwmRect(hwnd, Dwma.ExtendedFrameBounds))
            .Raw("caption_button_bounds", DwmRect(hwnd, Dwma.CaptionButtonBounds))
            .Bool("zoomed", IsZoomed(hwnd) != BOOL.FALSE)
            .Bool("iconic", IsIconic(hwnd) != BOOL.FALSE)
            .Raw("monitor_rect", Rect(info.rcMonitor))
            .Raw("work_rect", Rect(info.rcWork))
            .Num("taskbar_state", AutoHideState());
        if (sizeType is not null)
        {
            line.Str("size_type", sizeType);
        }

        line.Write();
    }

    // DWMWA_CAPTION_BUTTON_BOUNDS is in the window's coordinates; DWMWA_EXTENDED_FRAME_BOUNDS in the screen's.
    private static string DwmRect(HWND hwnd, uint attribute)
    {
        RECT rect = default;
        int hr = DwmGetWindowAttribute(hwnd, attribute, &rect, (uint)sizeof(RECT));
        return hr == 0 ? Rect(rect) : "{\"hr\":\"" + Hr(hr) + "\"}";
    }

    private static string Rect(RECT r) =>
        "[" + Log.Num(r.left) + "," + Log.Num(r.top) + "," + Log.Num(r.right) + "," + Log.Num(r.bottom) + "]";

    private static string Hr(int hr) => "0x" + hr.ToString("X8", CultureInfo.InvariantCulture);

    private static void Summary()
    {
        LogSecond();
        int n = Math.Min(_answers, Capacity);
        int[] answers = new int[n];
        int[] handlers = new int[n];
        Array.Copy(AnswerTicks, answers, n);
        Array.Copy(HandlerTicks, handlers, n);
        Array.Sort(answers);
        Array.Sort(handlers);
        long moves = _mouseMoves + _ncMoves;
        new JsonLine("summary")
            .Str("mode", _options.Mode)
            .Num("run_s", Stopwatch.GetElapsedTime(_runStart).TotalSeconds)
            .Num("stopwatch_resolution_ns", 1_000_000_000.0 / Stopwatch.Frequency)
            .Num("nchittest_total", _hits)
            .Num("nchittest_per_s_max", _maxHitsPerSecond)
            .Num("mousemove_total", _mouseMoves)
            .Num("mousemove_per_s_max", _maxMouseMovesPerSecond)
            .Num("ncmousemove_total", _ncMoves)
            .Num("ncmousemove_per_s_max", _maxNcMovesPerSecond)
            .Num("nchittest_per_move", moves == 0 ? double.NaN : (double)_hits / moves)
            .Num("setcursor_total", _setCursors)
            .Num("nchittest_cross_thread", _crossThread)
            .Num("getobject_total", _getObjects)
            .Num("answers", _answers)
            .Num("answers_sampled", n)
            .Num("answer_ns_p50", Percentile(answers, 0.50))
            .Num("answer_ns_p99", Percentile(answers, 0.99))
            .Num("answer_ns_max", Percentile(answers, 1.0))
            .Num("handler_ns_p50", Percentile(handlers, 0.50))
            .Num("handler_ns_p99", Percentile(handlers, 0.99))
            .Num("handler_ns_max", Percentile(handlers, 1.0))
            .Num("answer_bytes_total", _answerBytes)
            .Num("answers_with_bytes", _answersWithBytes)
            .Num("entries", HitList.Count)
            .Num("scanned_avg", _answers == 0 ? double.NaN : (double)_scannedSum / _answers)
            .Num("scanned_max", _scannedMax)
            .Num("mismatches", _mismatches)
            .Num("top_band_answers", _topBandAnswers)
            .Num("frame_timer_ticks", _frameTicks)
            .Num("max_frame_timer_gap_ms", Log.TicksToMs(_maxGapTicks))
            .Num("ncpointer_down", _ncPointerDowns)
            .Num("ncpointer_up", _ncPointerUps)
            .Num("ncpointer_update", _ncPointerUpdates)
            .Raw("nc_downs_through_defwindowproc", "[" + string.Join(",", Downs) + "]")
            .Write();
    }

    private static double Percentile(int[] sorted, double q)
    {
        if (sorted.Length == 0)
        {
            return double.NaN;
        }

        int index = (int)Math.Min(sorted.Length - 1, Math.Floor(q * sorted.Length));
        return Log.TicksToNs(sorted[index]);
    }
}
