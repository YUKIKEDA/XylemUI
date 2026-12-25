using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// Watches the app's window for the scene's marker rectangle (#3366CC at (0, 0, 40, 40) of the client area, Scene.cs) to measure
// startup the same way for every framework: the window's content as the desktop compositor has it (PrintWindow with
// PW_RENDERFULLCONTENT, into a small bitmap), read in a tight loop. The window's own content is read, not the screen: a window
// that a background process starts may open behind another window, and the screen would show that one.
// Unelevated PresentMon misses the first presents of a process it learns of late (S8b/M1a: the first recorded present came
// 656 ms after a launch whose first frame was on screen at about 270 ms), so it is not used for startup.
internal static unsafe class ScreenWatch
{
    // How long BringToFront waits. The time to the window is no part of what its callers measure, and an app that measures well took
    // more than 10 s to its window on a busy machine (PR #1652).
    private static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(30);

    // Makes the app's main window topmost once it exists, and returns it, so that the compositor shows every frame: a window that a background
    // process starts may open behind another one, and the frames of a covered window are not displayed (M1a: 210 of 582).
    // With `title`, the window is the app's visible one with that title: the main window of an app that opens several is whichever is
    // topmost or shows first. An app with no window by the timeout throws, with whether it still ran and the CPU time it had used,
    // which tell an app that ended, one that waited, and one that worked apart.
    public static HWND BringToFront(Process process, string? title = null)
    {
        long start = Stopwatch.GetTimestamp();
        HWND window = HWND.NULL;
        while (window == HWND.NULL && !process.HasExited && Stopwatch.GetElapsedTime(start) < WindowTimeout)
        {
            Thread.Sleep(10);
            process.Refresh();
            window = title is null ? (HWND)process.MainWindowHandle : Titled(process.Id, title);
        }

        if (window == HWND.NULL)
        {
            string state = process.HasExited
                ? $"it ended with exit code {process.ExitCode}"
                : $"it still runs, with {process.TotalProcessorTime.TotalMilliseconds:F0} ms of CPU time";
            throw new InvalidOperationException(
                $"The app showed no window in {Stopwatch.GetElapsedTime(start).TotalSeconds:F1} s after its launch; {state}."
            );
        }

        _ = SetWindowPos(window, HWND.HWND_TOPMOST, 0, 0, 0, 0, SWP.SWP_NOMOVE | SWP.SWP_NOSIZE | SWP.SWP_SHOWWINDOW);
        return window;
    }

    // The process's visible top-level window with this title, or null.
    private static HWND Titled(int processId, string title)
    {
        HWND window = HWND.NULL;
        fixed (char* name = title)
        {
            while ((window = FindWindowExW(HWND.NULL, window, null, name)) != HWND.NULL)
            {
                uint owner;
                _ = GetWindowThreadProcessId(window, &owner);
                if (owner == (uint)processId && IsWindowVisible(window) != BOOL.FALSE)
                {
                    return window;
                }
            }
        }

        return HWND.NULL;
    }

    // Launches the app and returns the milliseconds from just before the launch to the first read of the marker on screen, or
    // null after 10 s.
    public static double? LaunchToMarker(string app, string arguments, out Process process)
    {
        HDC screen = GetDC(HWND.NULL);
        HDC memory = CreateCompatibleDC(screen);
        HBITMAP bitmap = CreateCompatibleBitmap(screen, 64, 64);
        HGDIOBJ previous = SelectObject(memory, (HGDIOBJ)bitmap);
        try
        {
            long launched = Stopwatch.GetTimestamp();
            process = Process.Start(new ProcessStartInfo(app, arguments) { UseShellExecute = false })!;
            HWND window = HWND.NULL;
            while (Stopwatch.GetElapsedTime(launched).TotalSeconds < 10)
            {
                if (window == HWND.NULL)
                {
                    process.Refresh();
                    window = (HWND)process.MainWindowHandle;
                    continue;
                }

                // PW_CLIENTONLY | PW_RENDERFULLCONTENT: the client area's composed content, clipped to the 64 x 64 bitmap.
                if (!PrintWindow(window, memory, 1 | 2))
                {
                    continue;
                }

                COLORREF color = GetPixel(memory, 20, 20);

                // COLORREF is 0x00BBGGRR; the marker is RGB 0x33, 0x66, 0xCC.
                if ((uint)color == 0x00CC6633)
                {
                    return Stopwatch.GetElapsedTime(launched).TotalMilliseconds;
                }
            }

            return null;
        }
        finally
        {
            _ = SelectObject(memory, previous);
            _ = DeleteObject((HGDIOBJ)bitmap);
            _ = DeleteDC(memory);
            _ = ReleaseDC(HWND.NULL, screen);
        }
    }
}
