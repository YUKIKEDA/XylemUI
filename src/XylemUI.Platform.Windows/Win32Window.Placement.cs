using System.ComponentModel;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <content>
/// Where the window is and how it is shown (design §6.0.1, "窓の位置と状態"). Windows keeps the normal, maximized, and minimized
/// states; the full screen is the window's own: a window without its frame over its whole monitor, in the shape of The Old New
/// Thing's "How do I switch a window between normal and fullscreen?" (2010-04-12).
/// </content>
public sealed unsafe partial class Win32Window
{
    /// <summary>
    /// The message that takes a full screen window the OS maximized out of the full screen, after the size message it came with.
    /// </summary>
    internal const uint WmLeaveFullScreen = WM.WM_APP + 3;

    private const uint WmEnterSizeMove = WM.WM_ENTERSIZEMOVE;
    private const uint WmExitSizeMove = WM.WM_EXITSIZEMOVE;
    private const uint WmEnterMenuLoop = WM.WM_ENTERMENULOOP;
    private const uint WmExitMenuLoop = WM.WM_EXITMENULOOP;
    private const uint WmDisplayChange = WM.WM_DISPLAYCHANGE;

    // The timer that runs the other windows' frames while the OS runs its own loop for this window (design §2.11.1): the message
    // loop, which waits for their clocks, stands still. The id is the window's own.
    private const nuint OtherFramesTimer = 0xD7A7;
    private const uint OtherFramesMilliseconds = 16;

    // The OS loops of the window that run now: the size and move loop, the menu loop.
    private int _osLoops;

    // The state the window opens with, until Show.
    private WindowState _openState;
    private bool _shown;

    // The last state that was not minimized, from WM_SIZE; the full screen has a mark of its own. GetWindowPlacement's flags do not
    // tell it: they are always 0 (Microsoft's page).
    private bool _wasMaximized;
    private bool _fullScreen;

    // The placement the window had when it entered the full screen: whether it was maximized, and the rectangle it returns to.
    private WINDOWPLACEMENT _beforeFullScreen;

    // The state the last notice told; inside a move or a change of the size by the user, with the placement it began at; and the
    // placement the window was destroyed with.
    private WindowState _toldState;
    private bool _sizeMoving;
    private WindowPlacement _sizeMoveStart;
    private WindowPlacement _lastPlacement;
    private Action? _raisePlacementChanged;

    /// <summary>
    /// Gets or sets what reads a monitor's rectangle and its work area (<c>GetMonitorInfoW</c>), for the tests of a work area that
    /// does not begin at the monitor's corner, which the test machine's taskbar does not give.
    /// </summary>
    internal static delegate* managed<HMONITOR, MONITORINFO*, BOOL> MonitorReader { get; set; } = &ReadMonitor;

    /// <summary>
    /// Gets or sets what receives that the user or the OS moved the window, changed its size, or changed its state: once at the end
    /// of a move or a change of the size, and once for each change of the state. The changes of the state <see cref="SetState"/>
    /// makes come too, inside its call.
    /// </summary>
    internal Action? PlacementChanged { get; set; }

    /// <summary>
    /// Gets the window's placement: the corner and the client size it has or returns to, and its state. After the window is
    /// destroyed, it is the last one.
    /// </summary>
    /// <exception cref="Win32Exception">The placement could not be read.</exception>
    internal WindowPlacement Placement
    {
        get
        {
            if (!IsAlive)
            {
                return _lastPlacement;
            }

            // In the full screen the OS's normal rectangle is the monitor's: the one kept is the window's.
            WINDOWPLACEMENT placement = _fullScreen ? _beforeFullScreen : ReadPlacement();
            RECT window = placement.rcNormalPosition;
            RECT frame = Frame();
            (int x, int y) = WorkAreaOffset();
            return new WindowPlacement(
                new XylemUI.ScreenPoint(window.left + x, window.top + y),
                (window.right - window.left - (frame.right - frame.left)) / ScaleFactor,
                (window.bottom - window.top - (frame.bottom - frame.top)) / ScaleFactor,
                State
            );
        }
    }

    /// <summary>
    /// Gets how the window is shown; before <see cref="Show"/>, the state it opens with.
    /// </summary>
    private WindowState State =>
        !_shown ? _openState
        : IsIconic(_hwnd) != BOOL.FALSE ? WindowState.Minimized
        : _fullScreen ? WindowState.FullScreen
        : IsZoomed(_hwnd) != BOOL.FALSE ? WindowState.Maximized
        : WindowState.Normal;

    /// <summary>
    /// Changes how the window is shown (design §6.0.1, "開いた後に状態を変える"). A window made normal, maximized, or full screen is
    /// activated; of one minimized, Windows activates the next window.
    /// </summary>
    /// <param name="state">The state, another than the window has.</param>
    /// <exception cref="Win32Exception">Windows refused a part of the change.</exception>
    [UiThreadOnly]
    internal void SetState(WindowState state)
    {
        UiThread.VerifyAccess();
        if (!_shown)
        {
            _openState = state;
            return;
        }

        switch (state)
        {
            case WindowState.Minimized:
                // Not SW_SHOWMINIMIZED, which leaves the minimized window active. The full screen keeps its mark and its placement.
                _ = ShowWindow(_hwnd, SW.SW_MINIMIZE);
                return;
            case WindowState.FullScreen:
                if (IsIconic(_hwnd) != BOOL.FALSE)
                {
                    _ = ShowWindow(_hwnd, _wasMaximized && !_fullScreen ? SW.SW_SHOWMAXIMIZED : SW.SW_SHOWNORMAL);
                }

                if (!_fullScreen)
                {
                    EnterFullScreen();
                }

                _ = SetForegroundWindow(_hwnd);
                return;
            default:
                if (_fullScreen)
                {
                    LeaveFullScreen(state);
                    _ = SetForegroundWindow(_hwnd);
                    return;
                }

                // Not SW_RESTORE, whose page does not say to which state a minimized window returns.
                _ = ShowWindow(_hwnd, state == WindowState.Maximized ? SW.SW_SHOWMAXIMIZED : SW.SW_SHOWNORMAL);
                return;
        }
    }

    // WM_DESTROY: what follows it runs also when the placement cannot be read, and the window keeps the one it began a move with.
    private void KeepLastPlacement()
    {
        try
        {
            _lastPlacement = Placement;
        }
        catch (Win32Exception)
        {
            _lastPlacement = _sizeMoveStart;
        }
    }

    private static BOOL ReadMonitor(HMONITOR monitor, MONITORINFO* info) => GetMonitorInfoW(monitor, info);

    private static MONITORINFO MonitorInfo(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        return MonitorReader(monitor, &info) != BOOL.FALSE ? info : throw new Win32Exception(Marshal.GetLastSystemError());
    }

    // The placement's rectangle is in the coordinates of the work area, whose corner is (0, 0), and not of the screen (Microsoft's
    // page of WINDOWPLACEMENT).
    private (int X, int Y) WorkAreaOffset()
    {
        MONITORINFO info = MonitorInfo(MonitorFromWindow(_hwnd, MONITOR.MONITOR_DEFAULTTONEAREST));
        return (info.rcWork.left - info.rcMonitor.left, info.rcWork.top - info.rcMonitor.top);
    }

    private XylemUI.ScreenPoint WorkAreaCorner()
    {
        RECT work = MonitorInfo(MonitorFromWindow(_hwnd, MONITOR.MONITOR_DEFAULTTONEAREST)).rcWork;
        return new XylemUI.ScreenPoint(work.left, work.top);
    }

    // The corner that centers the window on its owner; on the work area of the owner's monitor while the owner is minimized, as
    // Avalonia and WPF do.
    private XylemUI.ScreenPoint? CenterOn(Win32Window? owner)
    {
        if (owner is null)
        {
            return null;
        }

        // The monitor of a minimized window is the one it was on before (Microsoft's page of MonitorFromWindow).
        RECT work = MonitorInfo(MonitorFromWindow(owner._hwnd, MONITOR.MONITOR_DEFAULTTONEAREST)).rcWork;
        RECT around = work;
        if (IsIconic(owner._hwnd) == BOOL.FALSE && GetWindowRect(owner._hwnd, &around) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        RECT window;
        if (GetWindowRect(_hwnd, &window) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        return WindowCentering.Corner(
            new Rect(around.left, around.top, around.right - around.left, around.bottom - around.top),
            window.right - window.left,
            window.bottom - window.top,
            new Rect(work.left, work.top, work.right - work.left, work.bottom - work.top)
        );
    }

    private WINDOWPLACEMENT ReadPlacement()
    {
        WINDOWPLACEMENT placement = default;
        placement.length = (uint)sizeof(WINDOWPLACEMENT);
        return GetWindowPlacement(_hwnd, &placement) != BOOL.FALSE ? placement : throw new Win32Exception(Marshal.GetLastSystemError());
    }

    private void WritePlacement(WINDOWPLACEMENT placement, int showCommand)
    {
        placement.flags = 0;
        placement.showCmd = (uint)showCommand;
        if (SetWindowPlacement(_hwnd, &placement) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }
    }

    private RECT Frame() => Frame(GetDpiForWindow(_hwnd));

    // The frame around a client area of size 0 at a DPI; a window whose tree draws its title bar has no top edge.
    private RECT Frame(uint dpi)
    {
        RECT frame = default;
        if (AdjustWindowRectExForDpi(&frame, Style, BOOL.FALSE, 0, dpi) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        if (_titleBar == TitleBarKind.Custom)
        {
            frame.top = 0;
        }

        return frame;
    }

    // The window was made with its corner at the position, on the monitor there. SetWindowPlacement moves a rectangle that is on no
    // monitor to where it can be seen, as one saved on a monitor that is gone now; the client area has its size at the scale there.
    private void PlaceAt(XylemUI.ScreenPoint position, float width, float height)
    {
        float scale = ScaleFactor;
        WINDOWPLACEMENT placement = ReadPlacement();
        RECT window;
        if (GetWindowRect(_hwnd, &window) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        (int x, int y) = WorkAreaOffset();
        placement.rcNormalPosition = new RECT
        {
            left = position.X - x,
            top = position.Y - y,
            right = position.X - x + window.right - window.left,
            bottom = position.Y - y + window.bottom - window.top,
        };
        WritePlacement(placement, SW.SW_HIDE);
        ScaleFactor = GetDpiForWindow(_hwnd) / BaseDpi;
        if (ScaleFactor != scale)
        {
            ResizeClient(_hwnd, width, height);
        }
    }

    // The first show of the window, in the state it opens with.
    private void ShowFirst()
    {
        WindowState state = _openState;
        if (state == WindowState.FullScreen)
        {
            EnterFullScreen();
        }

        _toldState = state;
        _shown = true;
        _ = ShowWindow(
            _hwnd,
            state switch
            {
                WindowState.Maximized => SW.SW_SHOWMAXIMIZED,
                WindowState.Minimized => SW.SW_SHOWMINNOACTIVE,
                _ => SW.SW_SHOW,
            }
        );
    }

    private void EnterFullScreen()
    {
        _beforeFullScreen = ReadPlacement();
        _fullScreen = true;

        // The mark of a maximized window goes with the frame: with it, Windows would maximize the window again when it returns from
        // the taskbar.
        nint style = GetWindowLongPtrW(_hwnd, GWL.GWL_STYLE);
        _ = SetWindowLongPtrW(_hwnd, GWL.GWL_STYLE, style & ~(nint)(uint)(WS.WS_OVERLAPPEDWINDOW | WS.WS_MAXIMIZE));
        CoverMonitor(MonitorFromWindow(_hwnd, MONITOR.MONITOR_DEFAULTTONEAREST));
    }

    private void CoverMonitor(HMONITOR monitor)
    {
        RECT screen = MonitorInfo(monitor).rcMonitor;
        if (
            SetWindowPos(
                _hwnd,
                HWND.HWND_TOP,
                screen.left,
                screen.top,
                screen.right - screen.left,
                screen.bottom - screen.top,
                SWP.SWP_NOACTIVATE | SWP.SWP_NOOWNERZORDER | SWP.SWP_FRAMECHANGED
            ) == BOOL.FALSE
        )
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }
    }

    // Whether the window was maximized before the full screen does not count: it goes to the state asked for.
    private void LeaveFullScreen(WindowState state)
    {
        _fullScreen = false;
        nint style = GetWindowLongPtrW(_hwnd, GWL.GWL_STYLE);
        _ = SetWindowLongPtrW(_hwnd, GWL.GWL_STYLE, style | (nint)Style);
        WritePlacement(_beforeFullScreen, state == WindowState.Maximized ? SW.SW_SHOWMAXIMIZED : SW.SW_SHOWNORMAL);

        // The frame is computed again, with the custom title bar's edge too (design §6.0.2, "全画面（行 MW1）との関係").
        const uint Flags = SWP.SWP_NOMOVE | SWP.SWP_NOSIZE | SWP.SWP_NOZORDER | SWP.SWP_NOOWNERZORDER | SWP.SWP_NOACTIVATE | SWP.SWP_FRAMECHANGED;
        _ = SetWindowPos(_hwnd, HWND.NULL, 0, 0, 0, 0, Flags);
    }

    // WM_SIZE, after the window rendered its new size: the state it tells. In the full screen, SIZE_MINIMIZED and the SIZE_RESTORED
    // after it keep the mark, and SIZE_MAXIMIZED is the OS's way out of it (Win+Up), done after this message.
    private void ReadState(WPARAM wParam)
    {
        if (!_shown)
        {
            return;
        }

        nuint kind = (nuint)wParam;
        if (_fullScreen)
        {
            if (kind == SizeMaximized)
            {
                Post(WmLeaveFullScreen, 0);
                return;
            }
        }
        else if (kind is SizeMaximized or SizeRestored)
        {
            _wasMaximized = kind == SizeMaximized;
            if (SizeLimits.IsFixed)
            {
                WriteStyle(_wasMaximized);
            }
        }

        TellState();
    }

    private void TellState()
    {
        WindowState state = State;
        if (state != _toldState && !_sizeMoving)
        {
            _toldState = state;
            RaisePlacementChanged();
        }
    }

    private void RaisePlacementChanged() => SynchronousRenderGuard.RunOrDefer(_raisePlacementChanged ??= () => PlacementChanged?.Invoke());

    /// <summary>
    /// Gets or sets the scheduler of the window's frames, which stay with the window's own synchronous path while the OS runs a loop
    /// for it.
    /// </summary>
    internal Win32FrameScheduler? Frames { get; set; }

    // A window that is alone starts no timer: its size and move loop is as it was before an app had several windows.
    private void EnterOSLoop()
    {
        if (_osLoops++ == 0 && Win32MessageLoop.Clocks.Count > 1)
        {
            _ = SetTimer(_hwnd, OtherFramesTimer, OtherFramesMilliseconds, null);
        }
    }

    private void LeaveOSLoop()
    {
        if (_osLoops > 0 && --_osLoops == 0)
        {
            _ = KillTimer(_hwnd, OtherFramesTimer);
        }
    }

    // Returns whether the message was handled.
    private bool HandlePlacementMessage(HWND hwnd, uint message, nuint wParam, LPARAM lParam)
    {
        switch (message)
        {
            case WmGetMinMaxInfo when !_fullScreen:
                return LimitSize(hwnd, (MINMAXINFO*)lParam);
            case WmEnterMenuLoop:
                EnterOSLoop();
                return false;
            case WmExitMenuLoop:
                LeaveOSLoop();
                return false;
            case WmEnterSizeMove:
                EnterOSLoop();
                _sizeMoving = true;
                _sizeMoveStart = Placement;
                return false;
            case WmExitSizeMove:
                LeaveOSLoop();
                _sizeMoving = false;
                _toldState = State;

                // A press of the title bar that moved nothing enters and leaves the loop too.
                if (Placement != _sizeMoveStart)
                {
                    RaisePlacementChanged();
                }

                return false;
            case WmTimer when wParam == OtherFramesTimer:
                Win32MessageLoop.RunPendingFrames(except: Frames);
                return true;
            case WmDisplayChange when _fullScreen && IsIconic(hwnd) == BOOL.FALSE:
                // The monitor has another size, or the window is on another one.
                CoverMonitor(MonitorFromWindow(hwnd, MONITOR.MONITOR_DEFAULTTONEAREST));
                return false;
            case WmLeaveFullScreen:
                if (_fullScreen && IsZoomed(hwnd) != BOOL.FALSE)
                {
                    LeaveFullScreen(WindowState.Maximized);
                    _wasMaximized = true;
                    TellState();
                }

                return true;
            default:
                return false;
        }
    }
}
