using System.Globalization;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// The monitor the scenes' windows open on (roadmap row R3, Issue #184): `--monitor N` takes \\.\DISPLAYN; without it, the monitor
// with the highest refresh rate, the primary one among equals. Windows otherwise opens a window wherever it last was, and a
// measuring machine can have monitors with different refresh rates, so each report names the monitor and its refresh rate.
internal static unsafe class MonitorChoice
{
    // ENUM_CURRENT_SETTINGS (winuser.h).
    private const uint EnumCurrentSettings = unchecked((uint)-1);

    // Carries `--monitor N` to the child processes, which inherit the environment: `startup-child` and XylemUI.E2E itself as the
    // app of `external` open their windows on the output the parent duplicates (PR #670's review). Other frameworks' apps do not
    // read it.
    private const string MonitorVariable = "XYLEMUI_E2E_MONITOR";

    // What a report names when the session has no monitor.
    private static readonly Choice NoMonitor = new("none", 0, false, 0, 0);

    private static Choice? _choice;

    public static string Device => Get().Device;

    public static int RefreshHz => Get().RefreshHz;

    // Reads `--monitor N` from the process's arguments once, or else the number a parent process passed down.
    public static void Configure(string[] args)
    {
        int at = Array.IndexOf(args, "--monitor");
        string? text = at >= 0 && at + 1 < args.Length ? args[at + 1] : Environment.GetEnvironmentVariable(MonitorVariable);
        int? number = text is null ? null : int.Parse(text, CultureInfo.InvariantCulture);
        if (number is int n)
        {
            Environment.SetEnvironmentVariable(MonitorVariable, n.ToString(CultureInfo.InvariantCulture));
        }

        _choice = Choose(number);
    }

    // Moves a window to 40 x 40 pixels inside the chosen monitor's work area, keeping its size. Called before the window is shown,
    // it costs no repaint: moving the shown window took about 3 ms and made the startup scene's launch to display 5 to 8 ms later.
    // `index` puts a window to the right of `index` others of its size, 20 pixels apart, so that none covers another.
    public static void Place(nint window, int index = 0)
    {
        Choice choice = Get();
        RECT bounds = default;
        if (index > 0 && GetWindowRect((HWND)window, &bounds) == BOOL.FALSE)
        {
            throw new InvalidOperationException($"GetWindowRect failed for the window 0x{window:X} (error {GetLastError()}).");
        }

        if (
            SetWindowPos(
                (HWND)window,
                HWND.NULL,
                choice.WorkLeft + 40 + (index * (bounds.right - bounds.left + 20)),
                choice.WorkTop + 40,
                0,
                0,
                SWP.SWP_NOSIZE | SWP.SWP_NOZORDER | SWP.SWP_NOACTIVATE
            ) == BOOL.FALSE
        )
        {
            throw new InvalidOperationException($"SetWindowPos did not move the window 0x{window:X} (error {GetLastError()}).");
        }
    }

    // Keeps a shown window above the windows that are not topmost. A covered window is composed by DWM instead of flipped on an
    // overlay plane, and then shows each frame about a refresh later and misses frames (Issue #184, docs/benchmarks/r3-latency.md).
    // On a hidden window, SetWindowPos returned success but the window did not become topmost.
    public static void KeepOnTop(nint window)
    {
        BOOL raised = SetWindowPos((HWND)window, HWND.HWND_TOPMOST, 0, 0, 0, 0, SWP.SWP_NOMOVE | SWP.SWP_NOSIZE | SWP.SWP_NOACTIVATE);
        if (raised == BOOL.FALSE || !IsTopmost(window))
        {
            throw new InvalidOperationException(
                $"SetWindowPos did not make the window 0x{window:X} topmost (returned {(int)raised}, error {GetLastError()})."
            );
        }
    }

    // The monitor a window is on (the one that holds most of it), its refresh rate, and the window's DPI, for the report: the chosen
    // monitor is where Place puts it, and this reads where it is.
    public static (string Device, int RefreshHz, uint Dpi) Of(nint window)
    {
        HMONITOR monitor = MonitorFromWindow((HWND)window, MONITOR.MONITOR_DEFAULTTONEAREST);
        MONITORINFOEXW info = default;
        info.Base.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!GetMonitorInfoW(monitor, (MONITORINFO*)&info))
        {
            return ("none", 0, GetDpiForWindow((HWND)window));
        }

        string device = new((char*)&info.szDevice);
        var mode = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
        int refresh = 0;
        fixed (char* name = device)
        {
            if (EnumDisplaySettingsW(name, EnumCurrentSettings, &mode))
            {
                refresh = (int)mode.dmDisplayFrequency;
            }
        }

        return (device, refresh, GetDpiForWindow((HWND)window));
    }

    // Whether a window is still topmost, for the report.
    public static bool IsTopmost(nint window) => (GetWindowLongW((HWND)window, GWL.GWL_EXSTYLE) & WS.WS_EX_TOPMOST) != 0;

    private static Choice Get() => _choice ??= Choose(null);

    private static Choice Choose(int? number)
    {
        var monitors = new List<Choice>();
        GCHandle handle = GCHandle.Alloc(monitors);
        try
        {
            _ = EnumDisplayMonitors(HDC.NULL, null, &Collect, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        if (number is int n)
        {
            string device = @"\\.\DISPLAY" + n.ToString(CultureInfo.InvariantCulture);
            return monitors.FirstOrDefault(m => m.Device == device)
                ?? throw new ArgumentException($"No monitor is {device}; the monitors are {string.Join(", ", monitors.Select(m => m.Device))}.");
        }

        // Every scenario's report names the monitor, the headless ones included, and a session with no monitor (a service, a
        // disconnected remote session) still runs those (PR #664's review).
        return monitors.OrderByDescending(m => m.RefreshHz).ThenByDescending(m => m.Primary).FirstOrDefault() ?? NoMonitor;
    }

    [UnmanagedCallersOnly]
    private static BOOL Collect(HMONITOR monitor, HDC context, RECT* bounds, LPARAM state)
    {
        MONITORINFOEXW info = default;
        info.Base.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (GetMonitorInfoW(monitor, (MONITORINFO*)&info))
        {
            string device = new((char*)&info.szDevice);
            var mode = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
            int refresh = 0;
            fixed (char* name = device)
            {
                if (EnumDisplaySettingsW(name, EnumCurrentSettings, &mode))
                {
                    refresh = (int)mode.dmDisplayFrequency;
                }
            }

            var list = (List<Choice>)GCHandle.FromIntPtr(state).Target!;
            list.Add(new Choice(device, refresh, (info.Base.dwFlags & MONITORINFOF_PRIMARY) != 0, info.Base.rcWork.left, info.Base.rcWork.top));
        }

        return true;
    }

    private sealed record Choice(string Device, int RefreshHz, bool Primary, int WorkLeft, int WorkTop);
}
