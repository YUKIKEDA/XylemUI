using System.Diagnostics;
using XylemUI.Primitives;

namespace XylemUI.E2E;

// The index of a data grid's row groups (row DG1e, design §13.1, "行のグループの形"): the lines of 100,000 rows in 10, 100, and 10,000
// groups, made again as a toggle of a group makes them, with a key's index over them as the grid's current line needs. The rows come
// with their groups mixed, so that every group gathers rows from all over the list. For each, the median milliseconds of the lines
// and of the index, and the bytes each allocates on the thread, with every group open and with half of them closed.
internal static class DataGridGroupCost
{
    private const int Rows = 100_000;
    private const int Samples = 11;

    public static int Run()
    {
        using var report = new Report("datagrid-groups");
        foreach (int groups in new[] { 10, 100, 10_000 })
        {
            var items = new (int Key, int Group)[Rows];
            for (int i = 0; i < Rows; i++)
            {
                items[i] = (i, (int)((i * 2654435761u) % (uint)groups));
            }

            Measure(report, $"groups{groups}_open_", items, static _ => true);
            Measure(report, $"groups{groups}_half_", items, static g => (g & 1) == 0);
        }

        return 0;
    }

    private static void Measure(Report report, string prefix, (int Key, int Group)[] items, Func<int, bool> isExpanded)
    {
        // Two runs to warm the code.
        _ = Lines(items, isExpanded);
        _ = Lines(items, isExpanded);
        var lineTimes = new double[Samples];
        var indexTimes = new double[Samples];
        long lineBytes = 0;
        long indexBytes = 0;
        int lineCount = 0;
        for (int s = 0; s < Samples; s++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            var rows = DataGridGroupRows<(int Key, int Group), int>.Of(items, items, static i => i.Group, isExpanded);
            lineTimes[s] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long middle = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
            var lines = new DataGridLines<(int Key, int Group), int, int>(rows, items, static i => i.Key);
            indexTimes[s] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            (lineBytes, indexBytes, lineCount) = (middle - before, after - middle, lines.Count);
        }

        Array.Sort(lineTimes);
        Array.Sort(indexTimes);
        report.Number(prefix + "lines", lineCount);
        report.Number(prefix + "lines_ms_p50", lineTimes[Samples / 2]);
        report.Number(prefix + "lines_bytes", lineBytes);
        report.Number(prefix + "index_ms_p50", indexTimes[Samples / 2]);
        report.Number(prefix + "index_bytes", indexBytes);
    }

    private static int Lines((int Key, int Group)[] items, Func<int, bool> isExpanded) =>
        DataGridGroupRows<(int Key, int Group), int>.Of(items, items, static i => i.Group, isExpanded).Count;
}
