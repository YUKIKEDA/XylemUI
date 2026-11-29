using System.Diagnostics;
using System.Globalization;

namespace TitleBarSpike;

internal static class Program
{
    private static int Main(string[] args)
    {
        Options? options = Options.Parse(args, out string? error);
        if (options is null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(Options.Usage);
            return 2;
        }

        if (options.Pin)
        {
            using Process self = Process.GetCurrentProcess();
            self.ProcessorAffinity = 1 << 2;
            self.PriorityClass = ProcessPriorityClass.High;
        }

        // The clock and the allocation counter are read once before the first measured window (bench.mdc, PR #951).
        _ = Stopwatch.Frequency;
        _ = Stopwatch.GetTimestamp();
        _ = GC.GetAllocatedBytesForCurrentThread();

        string path =
            options.LogPath
            ?? "titlebar-" + options.Mode + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".jsonl";
        Log.Open(path);
        try
        {
            new JsonLine("start")
                .Str("args", string.Join(' ', args))
                .Str("mode", options.Mode)
                .Str("os", Environment.OSVersion.Version.ToString())
                .Str("runtime", Environment.Version.ToString())
                .Bool("aot", !System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)
                .Num("pid", Environment.ProcessId)
                .Num("stopwatch_frequency", Stopwatch.Frequency)
                .Num("entries", options.Entries)
                .Bool("pinned", options.Pin)
                .Str("log", Log.FilePath ?? "")
                .Write();

            HitList.Build(options.Entries);
            if (!options.NoBench)
            {
                HitList.Bench(Probe.LogicalWidth, Probe.LogicalHeight, Probe.LogicalStrip, Probe.LogicalButton);
            }

            return Probe.Run(options);
        }
        catch (Exception exception)
        {
            new JsonLine("fatal").Str("exception", exception.ToString()).Write();
            return 1;
        }
        finally
        {
            Log.Close();
        }
    }
}
