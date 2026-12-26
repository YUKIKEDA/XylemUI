using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace NativeViews;

/// <summary>Part uia: the child windows of the host window, with their class, process, visibility and rectangle.</summary>
internal static unsafe class ChildWindows
{
    public static void Report(HWND parent)
    {
        int count = 0;
        HWND child = GetWindow(parent, GW_CHILD);
        while (child != HWND.NULL)
        {
            Line(child, 1);
            HWND inner = GetWindow(child, GW_CHILD);
            while (inner != HWND.NULL)
            {
                Line(inner, 2);
                inner = GetWindow(inner, GW_HWNDNEXT);
                count++;
            }

            child = GetWindow(child, GW_HWNDNEXT);
            count++;
        }

        NativeViews.Report.Line("child_windows", ("count", count));
    }

    private static void Line(HWND window, int depth)
    {
        char* name = stackalloc char[128];
        int length = GetClassNameW(window, name, 128);
        uint process;
        _ = GetWindowThreadProcessId(window, &process);
        RECT r;
        _ = GetWindowRect(window, &r);
        Console.WriteLine(
            $"child_window {new string(' ', depth * 2)}hwnd={(nint)window} class={new string(name, 0, Math.Max(0, length))} "
                + $"own={process == (uint)Environment.ProcessId} visible={IsWindowVisible(window) != 0} rect={r.left},{r.top},{r.right - r.left}x{r.bottom - r.top}"
        );
    }
}
