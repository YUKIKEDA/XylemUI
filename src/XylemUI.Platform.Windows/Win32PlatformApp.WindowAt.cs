using System.Numerics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <content>
/// The app's window at a point of the screen (design §6.0.1, "窓をまたぐドラッグ").
/// </content>
internal sealed unsafe partial class Win32PlatformApp
{
    // The app's windows that exist, in the order they opened: the few a drag may go over.
    private readonly List<(HWND Hwnd, WindowCore Core)> _windows = [];

    /// <inheritdoc/>
    /// <remarks>
    /// <c>WindowFromPoint</c> passes over a disabled window (Microsoft's page of it), and would give the one behind. When a disabled
    /// window of the app holds the point, <c>EnumWindows</c>, which goes from the front to the back, tells which of the two is in front.
    /// </remarks>
    [UiThreadOnly]
    public WindowCore? WindowAt(Vector2 screenPoint)
    {
        UiThread.VerifyAccess();
        var point = new POINT { x = (int)screenPoint.X, y = (int)screenPoint.Y };
        HWND front = GetAncestor(WindowFromPoint(point), GA.GA_ROOT);
        bool anyDisabled = false;
        foreach ((HWND hwnd, _) in _windows)
        {
            anyDisabled |= IsDisabledAt(hwnd, point);
        }

        if (anyDisabled)
        {
            GCHandle app = GCHandle.Alloc(this);
            try
            {
                var search = new FrontSearch
                {
                    App = GCHandle.ToIntPtr(app),
                    Point = point,
                    Enabled = front,
                    Found = front,
                };
                _ = EnumWindows(&FindFront, (LPARAM)(nint)(&search));
                front = search.Found;
            }
            finally
            {
                app.Free();
            }
        }

        foreach ((HWND hwnd, WindowCore core) in _windows)
        {
            if (hwnd == front)
            {
                return core;
            }
        }

        return null;
    }

    // Keeps the window until the OS destroys it.
    private void Keep(Win32Window window, WindowCore core)
    {
        HWND hwnd = window.Hwnd;
        _windows.Add((hwnd, core));
        window.Closed += (_, _) => _windows.RemoveAll(other => other.Hwnd == hwnd);
    }

    // Whether a window is one that WindowFromPoint passes over though the user sees it at the point: disabled, shown, and not hidden by
    // DWM, as a window on another virtual desktop is.
    private static bool IsDisabledAt(HWND hwnd, POINT point)
    {
        RECT rect;
        uint cloaked = 0;
        return IsWindowEnabled(hwnd) == BOOL.FALSE
            && IsWindowVisible(hwnd) != BOOL.FALSE
            && IsIconic(hwnd) == BOOL.FALSE
            && GetWindowRect(hwnd, &rect) != BOOL.FALSE
            && PtInRect(&rect, point) != BOOL.FALSE
            && (DwmGetWindowAttribute(hwnd, (uint)DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)) < 0 || cloaked == 0);
    }

    // One window, from the front to the back: the search ends at the first of the enabled one and the app's disabled ones.
    [UnmanagedCallersOnly]
    private static BOOL FindFront(HWND hwnd, LPARAM lParam)
    {
        var search = (FrontSearch*)(nint)lParam;
        if (hwnd == search->Enabled)
        {
            return BOOL.FALSE;
        }

        var app = (Win32PlatformApp)GCHandle.FromIntPtr(search->App).Target!;
        foreach ((HWND own, _) in app._windows)
        {
            if (own == hwnd && IsDisabledAt(hwnd, search->Point))
            {
                search->Found = hwnd;
                return BOOL.FALSE;
            }
        }

        return BOOL.TRUE;
    }

    private struct FrontSearch
    {
        public nint App;
        public POINT Point;
        public HWND Enabled;
        public HWND Found;
    }
}
