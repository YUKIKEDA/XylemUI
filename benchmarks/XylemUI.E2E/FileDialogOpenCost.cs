using System.Diagnostics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// The time a file dialog takes to open (design §6.0.3, "測ること": from the call of Show until its window is visible), on a real
// window, with Windows' own dialog: from the call of ShowAsync until the dialog's top-level window (class #32770) sends
// EVENT_OBJECT_SHOW. Each open closes itself through its token once it is visible, so no one answers it. The first open, which
// loads the shell's code, is reported apart from the others. It shows windows on the screen: run it only in the owner's window
// time. It reads no user file: the dialogs open in a folder of the scene's own under the temporary folder, removed at the end.
// Each opening writes a line when it is called, shown, cancelled, and ended, before the report's line: a run that hangs (the night
// run of 2026-12-23 at 3c4df31d gave no result in 60 s) says which opening it hung in and at which step.
internal static unsafe class FileDialogOpenCost
{
    private static long _shownAt;
    private static uint _uiThread;

    public static int Run(int opens)
    {
        UiThread.Initialize();
        string folder = Path.Combine(Path.GetTempPath(), "XylemUI.E2E", "file-dialog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            return Measure(Math.Max(2, opens), folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static int Measure(int opens, string folder)
    {
        using var app = new Win32PlatformApp();
        using var window = new Win32Window("XylemUI file dialog open", 400, 300);
        window.Show();
        var dialogs = new Win32FileDialogs(window);
        _uiThread = GetCurrentThreadId();
        HWINEVENTHOOK hook = SetWinEventHook(
            EVENT.EVENT_OBJECT_SHOW,
            EVENT.EVENT_OBJECT_SHOW,
            HMODULE.NULL,
            &OnShow,
            (uint)Environment.ProcessId,
            0,
            WINEVENT_OUTOFCONTEXT
        );
        var times = new List<double>();
        double first = 0;
        int failures = 0;
        CancellationTokenSource? close = null;
        Task<string[]?>? shown = null;
        long calledAt = 0;
        try
        {
            void Open()
            {
                close = new CancellationTokenSource();
                _shownAt = 0;
                calledAt = Stopwatch.GetTimestamp();
                Step("called");
                shown = dialogs.ShowAsync(
                    new FileDialogRequest(FileDialogKind.OpenFile, new OpenFileOptions { SuggestedFolder = folder }),
                    close.Token
                );
            }

            int done = 0;

            // One line of the opening's step, with the time since its call.
            void Step(string what) =>
                Console.Out.WriteLine($"open {done + 1}: {what} at {Stopwatch.GetElapsedTime(calledAt).TotalMilliseconds:F0} ms");
            Win32MessageLoop.IterationHook = () =>
            {
                if (_shownAt != 0 && !close!.IsCancellationRequested)
                {
                    double ms = Stopwatch.GetElapsedTime(calledAt, _shownAt).TotalMilliseconds;
                    if (done == 0)
                    {
                        first = ms;
                    }
                    else
                    {
                        times.Add(ms);
                    }

                    Step($"shown after {ms:F1} ms");
                    close.Cancel();
                    Step("token cancelled");
                }

                if (shown is { IsCompleted: true })
                {
                    failures += shown.IsFaulted ? 1 : 0;
                    Step("ended " + shown.Status);
                    close!.Dispose();
                    shown = null;
                    if (++done == opens)
                    {
                        Win32MessageLoop.Quit();
                    }
                    else
                    {
                        Open();
                    }
                }
            };
            Open();
            _ = Win32MessageLoop.Run();
        }
        finally
        {
            Win32MessageLoop.IterationHook = null;
            _ = UnhookWinEvent(hook);
        }

        using var report = new Report("file-dialog-open");
        report.Number("first_ms", first);
        report.Series("open_ms", times);
        report.Number("failures", failures);
        return failures == 0 ? 0 : 1;
    }

    // A top-level window of the dialog's thread, of the dialog's class, became visible.
    [UnmanagedCallersOnly]
    private static void OnShow(HWINEVENTHOOK hook, uint winEvent, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != OBJID.OBJID_WINDOW || thread == _uiThread || _shownAt != 0 || GetAncestor(hwnd, GA.GA_ROOT) != hwnd)
        {
            return;
        }

        char* name = stackalloc char[16];
        int length = GetClassNameW(hwnd, name, 16);
        if (new ReadOnlySpan<char>(name, length).SequenceEqual("#32770"))
        {
            _shownAt = Stopwatch.GetTimestamp();
        }
    }
}
