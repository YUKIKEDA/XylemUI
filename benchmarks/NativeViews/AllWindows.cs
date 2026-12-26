using System.Diagnostics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace NativeViews;

/// <summary>
/// Part uia: every window of this process and of the WebView2 processes started after it (top-level, message-only, and
/// all their descendants), with class, parent and size; for each Chrome_RenderWidgetHostHWND, what MSAA's
/// AccessibleObjectFromWindow(OBJID_CLIENT) gives there (role, name, child count). NVDA reads Chromium through that window.
/// </summary>
internal static unsafe partial class AllWindows
{
    private static readonly Guid IID_IAccessible = new("618736e0-3c3d-11cf-810c-00aa00389b71");
    private static HashSet<uint> s_processes = [];
    private static int s_count;

    /// <summary>The visible top-level Chrome_WidgetWin_1 of a WebView2 process, from the last report; 0 if none.</summary>
    public static nint BrowserWindow { get; private set; }

    /// <summary>Our process and the WebView2 processes started after it, from the last report, comma-separated.</summary>
    public static string Processes => string.Join(",", s_processes);

    [LibraryImport("oleacc.dll")]
    private static partial int AccessibleObjectFromWindow(nint hwnd, uint objectId, Guid* iid, void** result);

    public static void Report()
    {
        s_processes = [(uint)Environment.ProcessId];
        DateTime start = Process.GetCurrentProcess().StartTime;
        foreach (Process p in Process.GetProcessesByName("msedgewebview2"))
        {
            try
            {
                if (p.StartTime >= start)
                {
                    _ = s_processes.Add((uint)p.Id);
                }
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        s_count = 0;
        BrowserWindow = 0;
        Console.WriteLine($"all_windows processes={string.Join(",", s_processes)}");
        _ = EnumWindows(&Top, 0);
        HWND message = HWND.NULL;
        while ((message = FindWindowExW(HWND.HWND_MESSAGE, message, null, null)) != HWND.NULL)
        {
            Visit(message, 0, "message");
        }

        NativeViews.Report.Line("all_windows", ("count", s_count));
    }

    [UnmanagedCallersOnly]
    private static BOOL Top(HWND window, LPARAM _)
    {
        Visit(window, 0, "top");
        return BOOL.TRUE;
    }

    private static void Visit(HWND window, int depth, string kind)
    {
        uint process;
        _ = GetWindowThreadProcessId(window, &process);
        if (!s_processes.Contains(process))
        {
            return;
        }

        s_count++;
        char* name = stackalloc char[128];
        int length = GetClassNameW(window, name, 128);
        string cls = new(name, 0, Math.Max(0, length));
        RECT r;
        _ = GetWindowRect(window, &r);
        string image;
        try
        {
            using Process owner = Process.GetProcessById((int)process);
            image = owner.ProcessName;
        }
        catch (ArgumentException)
        {
            image = "?";
        }

        Console.WriteLine(
            $"window {new string(' ', depth * 2)}{kind} hwnd={(nint)window} class={cls} pid={process} process={image} parent={(nint)GetParent(window)} "
                + $"owner={(nint)GetWindow(window, GW_OWNER)} visible={IsWindowVisible(window) != 0} rect={r.left},{r.top},{r.right - r.left}x{r.bottom - r.top}"
        );
        if (kind == "top" && cls == "Chrome_WidgetWin_1" && IsWindowVisible(window) != 0 && process != (uint)Environment.ProcessId)
        {
            BrowserWindow = window;
        }

        if (cls == "Chrome_RenderWidgetHostHWND")
        {
            Msaa(window, depth);
        }

        HWND child = GetWindow(window, GW_CHILD);
        while (child != HWND.NULL)
        {
            Visit(child, depth + 1, "child");
            child = GetWindow(child, GW_HWNDNEXT);
        }
    }

    // IAccessible (IDispatch's 7 slots first): 8 get_accChildCount, 10 get_accName, 13 get_accRole.
    private static void Msaa(HWND window, int depth)
    {
        Guid iid = IID_IAccessible;
        void* accessible = null;
        int hr = AccessibleObjectFromWindow(window, unchecked((uint)-4), &iid, &accessible);
        if (hr < 0 || accessible == null)
        {
            Console.WriteLine($"msaa {new string(' ', depth * 2)}hr=0x{hr:X8}");
            return;
        }

        int children = -1;
        _ = ((delegate* unmanaged<void*, int*, int>)Native.Slot(accessible, 8))(accessible, &children);
        ProviderWalk.Variant self = default;
        self.Type = 3;
        nint bstr = 0;
        _ = ((delegate* unmanaged<void*, ProviderWalk.Variant*, nint*, int>)Native.Slot(accessible, 10))(accessible, &self, &bstr);
        string nameText = bstr != 0 ? Marshal.PtrToStringBSTR(bstr) : "";
        ProviderWalk.Variant role = default;
        _ = ((delegate* unmanaged<void*, ProviderWalk.Variant*, ProviderWalk.Variant*, int>)Native.Slot(accessible, 13))(accessible, &self, &role);
        Console.WriteLine(
            $"msaa {new string(' ', depth * 2)}hr=0x{hr:X8} role={(role.Type == 3 ? role.Value : -1)} name=\"{nameText}\" children={children}"
        );
        Native.Release(accessible);
    }
}
