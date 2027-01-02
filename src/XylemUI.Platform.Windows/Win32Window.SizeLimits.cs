using System.ComponentModel;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <content>
/// The smallest and the largest size of the client area (design §6.0.1, "窓の大きさの範囲"): Windows asks for them in
/// <c>WM_GETMINMAXINFO</c>. A window whose smallest size is its largest has neither the frame that resizes nor the maximize box, as
/// Flutter's and Avalonia's windows that cannot be resized (<c>host_window_regular.cc</c> lines 16 to 21, <c>WindowImpl.cs</c> lines
/// 1485 to 1489).
/// </content>
public sealed unsafe partial class Win32Window
{
    private const uint WmGetMinMaxInfo = WM.WM_GETMINMAXINFO;

    /// <summary>
    /// Gets the smallest and the largest size of the client area.
    /// </summary>
    internal WindowSizeLimits SizeLimits { get; private set; }

    // The styles of the window's frame, but for the maximize box a maximized window keeps to be restored with (WriteStyle).
    private uint Style => SizeLimits.IsFixed ? (uint)(WS.WS_OVERLAPPEDWINDOW & ~(WS.WS_THICKFRAME | WS.WS_MAXIMIZEBOX)) : WS.WS_OVERLAPPEDWINDOW;

    /// <summary>
    /// Changes the smallest and the largest size of the client area. The window takes the nearest size inside them, with its corner
    /// where it is; one that is not normal returns to that size.
    /// </summary>
    /// <param name="limits">The limits.</param>
    /// <exception cref="Win32Exception">Windows refused a part of the change.</exception>
    [UiThreadOnly]
    internal void SetSizeLimits(WindowSizeLimits limits)
    {
        UiThread.VerifyAccess();
        if (!IsAlive)
        {
            return;
        }

        // Read with the frame the window has until now.
        WindowPlacement before = Placement;
        bool restyled = limits.IsFixed != SizeLimits.IsFixed;
        SizeLimits = limits;
        TakeSizeInside(new Size(before.Width, before.Height), restyled);
        if (!_sizeMoving && Placement != before)
        {
            RaisePlacementChanged();
        }
    }

    private void TakeSizeInside(Size size, bool restyled)
    {
        bool maximized = IsZoomed(_hwnd) != BOOL.FALSE;
        if (restyled && !_fullScreen)
        {
            WriteStyle(maximized);
        }

        size = SizeLimits.Clamp(size);
        RECT frame = Frame();
        int width = ToPixels(size.Width, ScaleFactor) + frame.right - frame.left;
        int height = ToPixels(size.Height, ScaleFactor) + frame.bottom - frame.top;
        if (_fullScreen)
        {
            _beforeFullScreen.rcNormalPosition = SizedFromCorner(_beforeFullScreen.rcNormalPosition, width, height);
            return;
        }

        uint flags = SWP.SWP_NOZORDER | SWP.SWP_NOOWNERZORDER | SWP.SWP_NOACTIVATE | (restyled ? (uint)SWP.SWP_FRAMECHANGED : 0);
        if (!maximized && IsIconic(_hwnd) == BOOL.FALSE)
        {
            Move(0, 0, width, height, flags | SWP.SWP_NOMOVE);
            return;
        }

        // SW_SHOWNA keeps the window maximized or minimized, and writes the rectangle it returns to.
        WINDOWPLACEMENT placement = ReadPlacement();
        placement.rcNormalPosition = SizedFromCorner(placement.rcNormalPosition, width, height);
        placement.flags = _wasMaximized && !maximized ? (uint)WPF_RESTORETOMAXIMIZED : 0;
        placement.showCmd = SW.SW_SHOWNA;
        if (SetWindowPlacement(_hwnd, &placement) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        if (maximized)
        {
            // As Windows places a maximized window: over the work area with the frame outside it, from its top left corner, and no larger
            // than the largest size (LimitSize).
            RECT work = MonitorInfo(MonitorFromWindow(_hwnd, MONITOR.MONITOR_DEFAULTTONEAREST)).rcWork;
            var info = new MINMAXINFO
            {
                ptMaxTrackSize = new POINT { x = work.right - work.left + frame.right - frame.left, y = work.bottom - work.top + (2 * frame.bottom) },
            };
            _ = LimitSize(_hwnd, &info);
            Move(work.left + frame.left, work.top - frame.bottom, info.ptMaxTrackSize.x, info.ptMaxTrackSize.y, flags);
        }
    }

    private static int ToPixels(float length, float scale) => (int)DisplayList.RoundToPixel(length * scale);

    private static RECT SizedFromCorner(RECT rect, int width, int height)
    {
        rect.right = rect.left + width;
        rect.bottom = rect.top + height;
        return rect;
    }

    private void Move(int x, int y, int width, int height, uint flags)
    {
        if (SetWindowPos(_hwnd, HWND.NULL, x, y, width, height, flags) == BOOL.FALSE)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }
    }

    // A maximized window keeps the maximize box, which restores it, as Avalonia's that can be resized but not maximized (WindowImpl.cs
    // line 1485).
    private void WriteStyle(bool maximized)
    {
        nint style = GetWindowLongPtrW(_hwnd, GWL.GWL_STYLE);
        nint wanted = (style & ~(nint)(uint)WS.WS_OVERLAPPEDWINDOW) | (nint)(Style | (maximized ? (uint)WS.WS_MAXIMIZEBOX : 0));
        if (wanted != style)
        {
            _ = SetWindowLongPtrW(_hwnd, GWL.GWL_STYLE, wanted);
        }
    }

    // WM_GETMINMAXINFO: the client area's limits at the window's DPI, with the frame of that DPI. The smallest width of a window whose
    // tree draws its title bar is at least the caption buttons' (design §6.0.2, "最小の幅"), and the OS's own smallest size stays when
    // it is larger. The first WM_GETMINMAXINFO comes before WM_NCCREATE, with no window object to answer it; the window is sized after
    // it is made (ResizeClient). The structure arrives holding the OS's defaults, so the other fields keep them without DefWindowProc,
    // as in GPUI (gpui_windows' events.rs lines 210 to 221). The DPI is the window's when asked: a query before WM_DPICHANGED on a
    // monitor of another DPI answers with the old one, as GPUI's does.
    private bool LimitSize(HWND hwnd, MINMAXINFO* info)
    {
        bool custom = _titleBar == TitleBarKind.Custom;
        WindowSizeLimits limits = SizeLimits;
        if (!custom && limits == default)
        {
            return false;
        }

        uint dpi = DpiReader(hwnd);
        float scale = dpi / BaseDpi;
        RECT frame = default;
        if (AdjustWindowRectExForDpi(&frame, Style, BOOL.FALSE, 0, dpi) == BOOL.FALSE)
        {
            return false;
        }

        int across = frame.right - frame.left;

        // The top edge of a window whose tree draws its title bar is the client area's, but for the part a maximized one has off the
        // screen (CalculateClientArea).
        int down =
            frame.bottom
            - (
                custom
                    ? IsZoomed(hwnd) != BOOL.FALSE
                        ? -frame.bottom
                        : 0
                    : frame.top
            );
        int smallestWidth = ToPixels(limits.MinWidth, scale);
        if (custom)
        {
            smallestWidth = Math.Max(smallestWidth, (int)MathF.Ceiling(CaptionButtonsWidth * scale));
        }

        if (smallestWidth > 0)
        {
            info->ptMinTrackSize.x = Math.Max(info->ptMinTrackSize.x, smallestWidth + across);
        }

        if (limits.MinHeight > 0)
        {
            info->ptMinTrackSize.y = Math.Max(info->ptMinTrackSize.y, ToPixels(limits.MinHeight, scale) + down);
        }

        if (limits.MaxWidth > 0)
        {
            info->ptMaxTrackSize.x = Math.Max(Math.Min(info->ptMaxTrackSize.x, ToPixels(limits.MaxWidth, scale) + across), info->ptMinTrackSize.x);
        }

        if (limits.MaxHeight > 0)
        {
            info->ptMaxTrackSize.y = Math.Max(Math.Min(info->ptMaxTrackSize.y, ToPixels(limits.MaxHeight, scale) + down), info->ptMinTrackSize.y);
        }

        return true;
    }
}
