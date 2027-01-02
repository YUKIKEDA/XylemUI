using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The index of a data grid's row groups (row DG1e, design §13.1, "行のグループの形"): the lines of 100,000 rows in 10, 100, and 10,000
// groups, made as a change of the shown rows makes them, and the first group opened or closed in place as a toggle does. The rows come
// with their groups mixed, so that every group gathers rows from all over the list. For each, the median milliseconds of the lines
// and of the toggle in place, and the bytes each allocates on the thread, with every group open and with half of them closed. Then the whole
// toggle: the grid with groups over the same rows in a window of 800 x 600 with text and no GPU, en, where a sample closes the first
// group or opens it again, in turn, and runs the frame; the median and the largest milliseconds of a sample and the bytes a sample
// allocates on the thread, the frame included; and the median microseconds of a frame that changes nothing, of a frame that scrolls
// the rows by 40 px, and of a frame that jumps a page of 600 px, with the bytes of each (datagrid-scroll measures the same frames
// without groups).
internal static class DataGridGroupCost
{
    private const int Rows = 100_000;
    private const int Samples = 11;
    private const int Width = 800;
    private const int Height = 600;

    public static int Pages(int count)
    {
        UiThread.Initialize();
        using var scene = new ToggleScene(10);
        scene.Pages(200);
        MeasureBytes.On = true;
        long all = GC.GetAllocatedBytesForCurrentThread();
        scene.Pages(count);
        all = GC.GetAllocatedBytesForCurrentThread() - all;
        MeasureBytes.On = false;
        Console.WriteLine($"page {all / (double)count:F1}");
        string[] names = ["materialize", "virtual make", "list MakeRow", "MakeLook", "cells", "name row", "MakeLine row", "headers"];
        for (int i = 0; i < names.Length; i++)
        {
            Console.WriteLine($"{names[i]} {MeasureBytes.Slots[i] / (double)count:F1} B/page, {MeasureBytes.Counts[i] / (double)count:F2} calls/page");
        }
        return 0;
    }

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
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

        foreach (int groups in new[] { 10, 100, 10_000 })
        {
            Splice(report, $"splice{groups}_", groups);
        }

        foreach (int groups in new[] { 10, 100, 10_000 })
        {
            Toggle(report, $"toggle{groups}_", groups);
        }

        return 0;
    }

    private static void Toggle(Report report, string prefix, int groups)
    {
        using var scene = new ToggleScene(groups);
        (double idle, double idleBytes) = scene.Frames(31, 0);
        (double scroll, double scrollBytes) = scene.Frames(31, 40);
        (double page, double pageBytes) = scene.Frames(31, Height);
        report.Number(prefix + "idle_frame_us_p50", idle);
        report.Number(prefix + "idle_frame_bytes", idleBytes);
        report.Number(prefix + "scroll_frame_us_p50", scroll);
        report.Number(prefix + "scroll_frame_bytes", scrollBytes);
        report.Number(prefix + "page_frame_us_p50", page);
        report.Number(prefix + "page_frame_bytes", pageBytes);

        // Two samples to warm the code: a close and an open.
        scene.Toggle();
        scene.Toggle();
        var times = new double[Samples];
        long bytes = 0;
        for (int i = 0; i < Samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            scene.Toggle();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Array.Sort(times);
        report.Number(prefix + "toggle_ms_p50", times[Samples / 2]);
        report.Number(prefix + "toggle_ms_max", times[^1]);
        report.Number(prefix + "bytes_per_toggle", (double)bytes / Samples);
    }

    // The splices of a toggle on the list signal of the lines' keys: the first group's rows taken out after its header, and put back,
    // with the lines' key (a row's line hashes as the row's key) and with the same key hashed as HashCode.Combine of the pair.
    private static void Splice(Report report, string prefix, int groups)
    {
        var rows = new (int Key, int Group)[Rows];
        for (int i = 0; i < Rows; i++)
        {
            rows[i] = (i, (int)((i * 2654435761u) % (uint)groups));
        }

        var lines = new List<DataGridLineKey<int, int>>(Rows + groups);
        int firstCount = 0;
        foreach (IGrouping<int, (int Key, int Group)> group in rows.GroupBy(static r => r.Group))
        {
            lines.Add(DataGridLineKey<int, int>.OfHeader(group.Key));
            int before = lines.Count;
            lines.AddRange(group.Select(static r => DataGridLineKey<int, int>.OfRow(r.Key)));
            firstCount = firstCount == 0 ? lines.Count - before : firstCount;
        }

        SpliceOf(report, prefix + "line_key_", [.. lines], firstCount);
        SpliceOf(report, prefix + "mixed_key_", [.. lines.Select(static l => new MixedLineKey(l))], firstCount);
    }

    private static void SpliceOf<TLine>(Report report, string prefix, TLine[] lines, int count)
        where TLine : notnull
    {
        ListSignal<TLine, TLine> list = Signal.CreateList<TLine, TLine>(lines, static l => l);
        TLine[] group = lines[1..(1 + count)];
        var outTimes = new double[Samples];
        var inTimes = new double[Samples];
        long outBytes = 0;
        long inBytes = 0;
        for (int s = -2; s < Samples; s++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            list.Splice(1, count, []);
            double outMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long middle = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
            list.Splice(1, 0, group);
            double inMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (s >= 0)
            {
                (outTimes[s], inTimes[s]) = (outMs, inMs);
                (outBytes, inBytes) = (outBytes + middle - before, inBytes + after - middle);
            }
        }

        Array.Sort(outTimes);
        Array.Sort(inTimes);
        report.Number(prefix + "rows", count);
        report.Number(prefix + "out_ms_p50", outTimes[Samples / 2]);
        report.Number(prefix + "out_bytes", (double)outBytes / Samples);
        report.Number(prefix + "in_ms_p50", inTimes[Samples / 2]);
        report.Number(prefix + "in_bytes", (double)inBytes / Samples);
    }

    private static void Measure(Report report, string prefix, (int Key, int Group)[] items, Func<int, bool> isExpanded)
    {
        // Two runs to warm the code.
        _ = Lines(items, isExpanded);
        _ = Lines(items, isExpanded);
        var lineTimes = new double[Samples];
        var toggleTimes = new double[Samples];
        long lineBytes = 0;
        long toggleBytes = 0;
        int lineCount = 0;
        for (int s = 0; s < Samples; s++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            var rows = DataGridGroupRows<(int Key, int Group), int>.Of(items, items, static i => i.Group, isExpanded);
            lineTimes[s] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long middle = GC.GetAllocatedBytesForCurrentThread();
            lineCount = rows.Count;
            start = Stopwatch.GetTimestamp();
            _ = rows.SetExpanded(0, !rows.IsExpanded(0));
            toggleTimes[s] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            (lineBytes, toggleBytes) = (middle - before, after - middle);
        }

        Array.Sort(lineTimes);
        Array.Sort(toggleTimes);
        report.Number(prefix + "lines", lineCount);
        report.Number(prefix + "lines_ms_p50", lineTimes[Samples / 2]);
        report.Number(prefix + "lines_bytes", lineBytes);
        report.Number(prefix + "in_place_ms_p50", toggleTimes[Samples / 2]);
        report.Number(prefix + "in_place_bytes", toggleBytes);
    }

    private static int Lines((int Key, int Group)[] items, Func<int, bool> isExpanded) =>
        DataGridGroupRows<(int Key, int Group), int>.Of(items, items, static i => i.Group, isExpanded).Count;

    private sealed class ToggleScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly Signal<DataGridGroupState<int>> _open = Signal.Create(DataGridGroupState<int>.AllExpanded);
        private readonly DataGridGroupState<int> _firstClosed;
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;

        public ToggleScene(int groups)
        {
            var rows = new (int Key, int Group)[Rows];
            for (int i = 0; i < Rows; i++)
            {
                rows[i] = (i, (int)((i * 2654435761u) % (uint)groups));
            }

            int first = rows[0].Group;
            _firstClosed = new DataGridGroupState<int>(true, new HashSet<int> { first });
            IDataGridColumn<(int Key, int Group), int>[] columns =
            [
                new DataGridColumn<(int Key, int Group), int, int>(
                    0,
                    () => Elements.Text("Key").Height(24),
                    static r => r.Key,
                    Signal.Create(ColumnWidth.Fixed(150))
                ),
                new DataGridColumn<(int Key, int Group), int, int>(
                    1,
                    () => Elements.Text("Group").Height(24),
                    static r => r.Group,
                    Signal.Create(ColumnWidth.Fixed(150))
                ),
            ];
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
                            .GroupedDataGrid(
                                Signal.Create<IReadOnlyList<(int Key, int Group)>>(rows),
                                static row => row.Key,
                                Signal.Create<IReadOnlyList<IDataGridColumn<(int Key, int Group), int>>>(columns),
                                new SelectionModel<int>(SelectionMode.Single),
                                static row => row.Group,
                                _open,
                                new DataGridOptions<(int Key, int Group), int, int> { Cell = static cell => Elements.Row(cell.Content).Height(20) }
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

        // Closes the first group, or opens it again, and runs the frame.
        public void Toggle()
        {
            _open.Set(ReferenceEquals(_open.Peek(), _firstClosed) ? DataGridGroupState<int>.AllExpanded : _firstClosed);
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }

        // The median microseconds of a frame after the rows scroll down by a step (none for 0), and the bytes a frame allocates on the
        // thread; two frames of the step first warm the code. The scroll goes back to the top after.
        // Many page jumps inside the rows, for an allocation profile.
        public void Pages(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _ = _scroll.SetOffset(new Vector2(0, ((i % 3000) + 1) * Height));
                _time.Advance(TimeSpan.FromMilliseconds(16));
                _frames.RunFrame();
            }
        }

        public (double Micros, double Bytes) Frames(int samples, float step)
        {
            var times = new double[samples];
            long bytes = 0;
            for (int i = -2; i < samples; i++)
            {
                _ = _scroll.SetOffset(new Vector2(0, (i + 3) * step));
                _time.Advance(TimeSpan.FromMilliseconds(16));
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                if (i >= 0)
                {
                    times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                }
            }

            _ = _scroll.SetOffset(Vector2.Zero);
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
            Array.Sort(times);
            return (times[samples / 2], (double)bytes / samples);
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
    }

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

    // The lines' key with the hash a pair of values has, for the splices to compare with.
    private readonly struct MixedLineKey(DataGridLineKey<int, int> key) : IEquatable<MixedLineKey>
    {
        public DataGridLineKey<int, int> Key { get; } = key;

        public bool Equals(MixedLineKey other) => Key.Equals(other.Key);

        public override bool Equals(object? obj) => obj is MixedLineKey other && Equals(other);

        public override int GetHashCode() => Key.IsHeader ? HashCode.Combine(true, Key.Group) : HashCode.Combine(false, Key.Row);
    }
}
