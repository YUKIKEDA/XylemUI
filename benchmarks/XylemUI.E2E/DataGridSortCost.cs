using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The sort of a data grid's rows by its headers (row DG1b, design §13.1, "測ること", the rest 2 of row DG1): Primitive.DataGrid over
// 100,000 and 1,000,000 rows of five typed columns (int, double, DateTime, string, bool) in a window of 800 x 600 with text and no
// GPU, en. The rows come in an order no column sorts. A sample writes the grid's sort, by one column (the string, Ordinal) or by
// three (the bool, the DateTime, the string), rising and falling in turn, so that each sample sorts all the rows again; and runs
// the frame. For each, the median milliseconds of a sample and the bytes a sample allocates on the thread, the frame included; then,
// over the rows as the last sample sorted them, the median microseconds of a frame that changes nothing and of a frame that scrolls
// the rows by 40 px, and the bytes each allocates (the frame stage of the sorted view); and, before any sort, the same frames over
// the rows in the app's order, as the baseline the sorted view adds to. Then the stages of a sort, each timed on its own: reading the
// sort columns' values through the columns' functions, comparing the rows by them, and moving the rows; and Array.Sort of the
// strings with the indexes by the ordinal comparer, the floor of the comparisons.
internal static class DataGridSortCost
{
    private const int Width = 800;
    private const int Height = 600;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("datagrid-sort");
        if (Environment.GetEnvironmentVariable("SORT_PROBE") is not null)
        {
            using var probe = new SortScene(100_000);
            Probe("unsorted", probe);
            probe.Sort([new(0, SortDirection.Ascending)]);
            probe.Sort([new(0, SortDirection.Ascending)]);
            Probe("byid", probe);
            probe.Sort([new(3, SortDirection.Ascending)]);
            probe.Sort([new(3, SortDirection.Ascending)]);
            Probe("byname", probe);
            return 0;
        }

        foreach ((int rows, string name, int samples) in new[] { (100_000, "rows100k", 11), (1_000_000, "rows1m", 5) })
        {
            using var scene = new SortScene(rows);
            report.Number(name + "_idle_frame_us_p50", scene.Idle(31));
            Frames(report, name + "_unsorted_", scene);
            Write(report, name + "_one_", scene, [new(3, SortDirection.Ascending)], samples);
            Write(
                report,
                name + "_three_",
                scene,
                [new(4, SortDirection.Ascending), new(2, SortDirection.Ascending), new(3, SortDirection.Ascending)],
                samples
            );
        }

        return 0;
    }

    private static void Probe(string name, SortScene scene)
    {
        using var listener = new AllocListener();
        for (int round = 0; round < 60; round++)
        {
            _ = scene.Frames(31);
        }

        foreach (KeyValuePair<string, long> type in listener.Bytes.OrderByDescending(p => p.Value).Take(20))
        {
            Console.Error.WriteLine($"{name} {type.Value / 1024} KB {type.Key}");
        }
    }

    private sealed class AllocListener : System.Diagnostics.Tracing.EventListener
    {
        public Dictionary<string, long> Bytes { get; } = [];

        protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
            {
                EnableEvents(eventSource, System.Diagnostics.Tracing.EventLevel.Verbose, (System.Diagnostics.Tracing.EventKeywords)0x1);
            }
        }

        protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs eventData)
        {
            if (eventData.EventName?.StartsWith("GCAllocationTick", StringComparison.Ordinal) == true && eventData.Payload is { } payload)
            {
                int at = eventData.PayloadNames!.IndexOf("TypeName");
                string type = at >= 0 ? payload[at]?.ToString() ?? "?" : "?";
                lock (Bytes)
                {
                    Bytes[type] = Bytes.GetValueOrDefault(type) + 100_000;
                }
            }
        }
    }

    private static void Write(Report report, string prefix, SortScene scene, DataGridSort<int>[] sort, int samples)
    {
        // Two samples to warm the code and the arrays, which turn the direction as every sample does.
        scene.Sort(sort);
        scene.Sort(sort);
        var times = new double[samples];
        long bytes = 0;
        for (int i = 0; i < samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            scene.Sort(sort);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Array.Sort(times);
        report.Number(prefix + "sort_ms_p50", times[samples / 2]);
        report.Number(prefix + "sort_ms_max", times[^1]);
        report.Number(prefix + "bytes_per_sort", (double)bytes / samples);
        report.Number(prefix + "first_shown_id", scene.FirstShown());
        Frames(report, prefix + "sorted_", scene);
        Stages(report, prefix, scene, sort, samples);
    }

    // The stages of a sort as the grid runs them, each on its own: reading each sort column's values through the column's
    // function, comparing the rows by those values, and moving the rows into the sorted view; and, as the floor the comparisons
    // come down to, Array.Sort of the string column's values with the indexes by the ordinal comparer, which is not stable.
    private static void Stages(Report report, string prefix, SortScene scene, DataGridSort<int>[] sort, int samples)
    {
        var keys = new double[samples];
        var compare = new double[samples];
        var move = new double[samples];
        var floor = new double[samples];
        for (int i = 0; i < samples; i++)
        {
            (keys[i], compare[i], move[i], floor[i]) = scene.Stages(sort);
        }

        Array.Sort(keys);
        Array.Sort(compare);
        Array.Sort(move);
        Array.Sort(floor);
        report.Number(prefix + "keys_ms_p50", keys[samples / 2]);
        report.Number(prefix + "compare_ms_p50", compare[samples / 2]);
        report.Number(prefix + "move_ms_p50", move[samples / 2]);
        report.Number(prefix + "floor_ms_p50", floor[samples / 2]);
    }

    // The frames over the rows as they are ordered now: one that changes nothing and one that scrolls, with the bytes of each.
    private static void Frames(Report report, string prefix, SortScene scene)
    {
        (double idle, double scroll, double idleBytes, double scrollBytes) = scene.Frames(31);
        report.Number(prefix + "idle_frame_us_p50", idle);
        report.Number(prefix + "idle_frame_bytes", idleBytes);
        report.Number(prefix + "scroll_frame_us_p50", scroll);
        report.Number(prefix + "scroll_frame_bytes", scrollBytes);
    }

    private sealed class SortScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly Signal<IReadOnlyList<DataGridSort<int>>> _sort = Signal.Create<IReadOnlyList<DataGridSort<int>>>([]);
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;
        private readonly Item[] _rows;
        private readonly IDataGridColumn<Item, int>[] _columns = Columns();
        private bool _falls;

        public SortScene(int count)
        {
            _rows = Rows(count);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _frames.Resize(new Size(Width, Height), 1);
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element Grid() =>
                        Primitive
                            .DataGrid(
                                Signal.Create<IReadOnlyList<Item>>(_rows),
                                static row => row.Id,
                                Signal.Create<IReadOnlyList<IDataGridColumn<Item, int>>>(_columns),
                                new SelectionModel<int>(SelectionMode.Single),
                                new DataGridOptions<Item, int, int> { Sort = _sort, Cell = static cell => Elements.Row(cell.Content).Height(20) }
                            )
                            .Width(Width)
                            .Height(Height);
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Grid).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.RunFrame();
            _frames.RunFrame();
            _scroll = ScrollOf(root) ?? throw new InvalidOperationException("The data grid's rows do not scroll.");
        }

        // Over the rows as they are ordered now: the median microseconds of a frame that changes nothing and of a frame that
        // scrolls the rows down by 40 px (two rows), and the bytes a frame of each allocates on the thread. The scroll goes back to
        // the top after.
        public (double Idle, double Scroll, double IdleBytes, double ScrollBytes) Frames(int samples)
        {
            var idle = new double[samples];
            var scroll = new double[samples];
            long idleBytes = 0;
            long scrollBytes = 0;
            for (int i = 0; i < samples; i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                idle[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                idleBytes += GC.GetAllocatedBytesForCurrentThread() - before;
                _ = _scroll.SetOffset(new Vector2(0, (i + 1) * 40));
                _time.Advance(TimeSpan.FromMilliseconds(16));
                before = GC.GetAllocatedBytesForCurrentThread();
                start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                scroll[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                scrollBytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            _ = _scroll.SetOffset(Vector2.Zero);
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
            Array.Sort(idle);
            Array.Sort(scroll);
            return (idle[samples / 2], scroll[samples / 2], (double)idleBytes / samples, (double)scrollBytes / samples);
        }

        // The median microseconds of a frame that changes nothing.
        public double Idle(int samples)
        {
            var times = new double[samples];
            for (int i = 0; i < samples; i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
                long start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            Array.Sort(times);
            return times[samples / 2];
        }

        // Writes the sort, rising or falling in turn, and runs the frame.
        public void Sort(DataGridSort<int>[] by)
        {
            _falls = !_falls;
            var sort = new DataGridSort<int>[by.Length];
            for (int i = 0; i < by.Length; i++)
            {
                sort[i] = by[i] with { Direction = _falls ? SortDirection.Descending : SortDirection.Ascending };
            }

            _sort.Set(sort);
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }

        // The milliseconds of each stage of a sort of the rows, the grid's own (DataGrid's RowOrder), and of the floor.
        public (double Keys, double Compare, double Move, double Floor) Stages(DataGridSort<int>[] sort)
        {
            IReadOnlyList<Item> items = _rows;
            long start = Stopwatch.GetTimestamp();
            var by = new (DataGridSortKeys Keys, int Sign)[sort.Length];
            for (int i = 0; i < sort.Length; i++)
            {
                by[i] = (_columns[sort[i].Column].SortKeys(items), sort[i].Direction == SortDirection.Ascending ? 1 : -1);
            }

            double keys = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            int[] indexes = new int[items.Count];
            for (int i = 0; i < indexes.Length; i++)
            {
                indexes[i] = i;
            }

            start = Stopwatch.GetTimestamp();
            Array.Sort(indexes, (x, y) =>
            {
                foreach ((DataGridSortKeys column, int sign) in by)
                {
                    int compared = column.Compare(x, y);
                    if (compared != 0)
                    {
                        return compared * sign;
                    }
                }

                return x.CompareTo(y);
            });
            double compare = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            start = Stopwatch.GetTimestamp();
            var sorted = new Item[indexes.Length];
            for (int i = 0; i < sorted.Length; i++)
            {
                sorted[i] = items[indexes[i]];
            }

            double move = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            GC.KeepAlive(sorted);
            var values = new string[_rows.Length];
            var order = new int[_rows.Length];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = _rows[i].Name;
                order[i] = i;
            }

            start = Stopwatch.GetTimestamp();
            Array.Sort(values, order, StringComparer.Ordinal);
            return (keys, compare, move, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        // The id of the first row the grid shows, read from the sort the scene wrote, so that the report says the rows moved.
        public int FirstShown()
        {
            IReadOnlyList<DataGridSort<int>> sort = _sort.Peek();
            Item first = _rows[0];
            foreach (Item row in _rows)
            {
                if (Before(row, first, sort))
                {
                    first = row;
                }
            }

            return first.Id;
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The first node under the root, depth first, that scrolls: the grid's rows.
        private ScrollState? ScrollOf(NodeHandle node)
        {
            if (_tree.ScrollStateOf(node) is { } state)
            {
                return state;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (ScrollOf(child) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        private static bool Before(Item x, Item y, IReadOnlyList<DataGridSort<int>> sort)
        {
            foreach (DataGridSort<int> by in sort)
            {
                int compared = by.Column switch
                {
                    2 => x.At.CompareTo(y.At),
                    3 => string.CompareOrdinal(x.Name, y.Name),
                    _ => x.Done.CompareTo(y.Done),
                };
                if (compared != 0)
                {
                    return by.Direction == SortDirection.Ascending ? compared < 0 : compared > 0;
                }
            }

            return x.Id < y.Id;
        }

        // Rows in an order no column sorts: a fixed sequence of a linear congruential generator, so that each run sorts the same
        // rows. The names repeat (one in 50,000) and the dates repeat (one in 3,650), so that the three columns break ties.
        private static Item[] Rows(int count)
        {
            var rows = new Item[count];
            uint state = 2_463_534_242;
            var start = new DateTime(2020, 1, 1);
            for (int i = 0; i < count; i++)
            {
                state = (state * 1_664_525) + 1_013_904_223;
                uint value = state >> 8;
                rows[i] = new Item(
                    i,
                    value / 1000.0,
                    start.AddDays(value % 3_650),
                    "Name " + (value % 50_000).ToString("D5", System.Globalization.CultureInfo.InvariantCulture),
                    (value & 1) == 0
                );
            }

            return rows;
        }

        private static IDataGridColumn<Item, int>[] Columns() =>
            [
                Column(0, static row => row.Id),
                Column(1, static row => row.Ratio),
                Column(2, static row => row.At),
                Column(3, static row => row.Name),
                Column(4, static row => row.Done),
            ];

        private static DataGridColumn<Item, int, TValue> Column<TValue>(int key, Func<Item, TValue> value) =>
            new(key, () => Elements.Text("Column").Height(24), value, Signal.Create(ColumnWidth.Fixed(150)));
    }

    private sealed record Item(int Id, double Ratio, DateTime At, string Name, bool Done);

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
