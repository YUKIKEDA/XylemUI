using System.Diagnostics;
using System.Globalization;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.E2E;

// Startup of an app of the component API (row V1d): launch to the first desktop image that shows the app's marker color #3366CC at
// a point of its client area (DisplayWatch, the definition of design §11.3's startup target), then a WM_CLOSE to its window, as its
// close button sends, and the exit code it returns. samples/Counter has the color in its button: --at 20,40 is inside the button at
// the scales of 100 % to 150 % (its text row is about 19 logical pixels high). --at-logical x,y gives the point in logical pixels,
// read at the physical pixel that holds it at the window's DPI (DisplayWatch), for a control away from the client area's corner:
// samples/Todo's Add button starts 278 logical pixels from the left, past the 260-wide field, so that no physical point lies in
// it at every scale from 100 % to 150 %; the --at 24,60 of the V3c record lay in the field once P02b put the field before the
// button, and no run found the marker (row M1c, Issue #947). A pointer over the button shows its hovered color, and the run is
// counted as missed. The app's window must open uncovered: launched by a harness that was not in the foreground, Todo's window
// opened under another window and was not the foreground window, and the watch now throws (DisplayWatch); minimize the other
// windows first, as benchmarks/compare/measure.ps1 does. With --idle, each run then waits 3 s and measures the idle app as the comparison of frameworks does
// (External.Idle, row M1a): the CPU time of 10 s, then its working set and private bytes (row V3c). --app-args gives the app its
// arguments, as one string: "app --tree --mica" makes XylemUI.E2E's own app a Mica window (row TB1, design §6.0.2, "測ること" 2).
// The report names the outputs the marker was seen on (screen_outputs, \\.\DISPLAYn), since DisplayWatch reads every output: the
// check of row M1b's widgets.ps1 runs it once for each app to see that its window is on one.
//   app-startup <exe> [--app-args <args>] [--at x,y | --at-logical x,y] [--runs N] [--idle]
internal static class AppStartup
{
    public static int Run(string[] args)
    {
        string app = args.Length > 1 ? args[1] : throw new ArgumentException("app-startup needs the app's executable.");
        int runs = Array.IndexOf(args, "--runs") is int runsAt and >= 0 ? int.Parse(args[runsAt + 1], CultureInfo.InvariantCulture) : 10;
        bool idle = args.Contains("--idle");
        string appArgs = Array.IndexOf(args, "--app-args") is int appArgsAt and >= 0 ? args[appArgsAt + 1] : string.Empty;
        var idleCpu = new List<double>();
        var idleWorkingSet = new List<double>();
        var idlePrivate = new List<double>();
        (int x, int y) = (20, 40);
        int at = Array.IndexOf(args, "--at");
        int atLogical = Array.IndexOf(args, "--at-logical");
        if (at >= 0 && atLogical >= 0)
        {
            throw new ArgumentException("app-startup takes --at or --at-logical, not both.");
        }

        bool logical = atLogical >= 0;
        if (at >= 0 || logical)
        {
            string[] parts = args[(logical ? atLogical : at) + 1].Split(',');
            (x, y) = (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        var toScreen = new List<double>();
        var seenOutputs = new SortedSet<string>(StringComparer.Ordinal);
        int missed = 0;
        int closedWithZero = 0;
        for (int i = 0; i < runs; i++)
        {
            double? ms = DisplayWatch.LaunchToMarkerOnScreen(app, appArgs, out Process process, out _, out string? seenOn, x, y, logical: logical);
            using (process)
            {
                if (ms is double value)
                {
                    toScreen.Add(value);
                    seenOutputs.Add(seenOn!);
                }
                else
                {
                    missed++;
                }

                if (idle && !process.HasExited)
                {
                    Thread.Sleep(3_000);
                    process.Refresh();
                    TimeSpan before = process.TotalProcessorTime;
                    Thread.Sleep(10_000);
                    process.Refresh();
                    idleCpu.Add((process.TotalProcessorTime - before).TotalMilliseconds);
                    idleWorkingSet.Add(process.WorkingSet64 / 1048576.0);
                    idlePrivate.Add(process.PrivateMemorySize64 / 1048576.0);
                }

                if (Close(process) == 0)
                {
                    closedWithZero++;
                }
            }

            Thread.Sleep(500);
        }

        toScreen.Sort();
        using var report = new Report("app-startup");
        report.Text("app", Path.GetFileName(app));
        report.Text("marker_point", string.Create(CultureInfo.InvariantCulture, $"{x},{y} {(logical ? "logical" : "physical")}"));
        report.Series("startup_screen_ms", toScreen);
        report.Number("startup_screen_missed", missed);
        report.Text("screen_outputs", string.Join(",", seenOutputs));
        report.Number("closed_with_exit_code_0", closedWithZero);
        report.Number("runs", runs);
        report.Number("exe_bytes", new FileInfo(app).Length);
        if (idle)
        {
            report.Number("idle_seconds", 10);
            report.Series("idle_cpu_ms", idleCpu);
            report.Series("idle_working_set_mb", idleWorkingSet);
            report.Series("idle_private_mb", idlePrivate);
        }

        return missed == 0 && closedWithZero == runs ? 0 : 1;
    }

    // Asks the app's window to close and waits 5 s for the process to end; one that does not is ended, and counts as -1.
    private static int Close(Process process)
    {
        process.Refresh();
        var window = (HWND)process.MainWindowHandle;
        if (window != HWND.NULL)
        {
            _ = PostMessageW(window, WM.WM_CLOSE, 0, 0);
        }

        if (process.WaitForExit(5_000))
        {
            return process.ExitCode;
        }

        process.Kill(entireProcessTree: true);
        return -1;
    }
}
