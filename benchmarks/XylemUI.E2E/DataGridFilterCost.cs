using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The filter of a data grid's rows by its headers (row DG1c, design §13.1, "絞り込みの形", "測ること"): Primitive.DataGrid over 100,000
// and 1,000,000 rows of five typed columns (int, double, DateTime, string, bool) in a window of 800 x 600 with text and no GPU, en.
// A sample of the filter writes it, in turn hiding "False" in the bool column (half the rows) and 100 of the 50,000 names, and runs
// the frame, so that each sample filters all the rows again. A sample of the value list opens the filter of the name column, which
// lists its 50,000 texts in order, runs the frame, and closes it with a frame. For each, the median and the largest milliseconds of
// a sample and the bytes a sample allocates on the thread, the frames included; and the median microseconds of a frame that changes
// nothing, as the baseline.
internal static class DataGridFilterCost
{
    private const int Width = 800;
    private const int Height = 600;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("datagrid-filter");
        foreach ((int rows, string name, int samples) in new[] { (100_000, "rows100k", 11), (1_000_000, "rows1m", 5) })
        {
            using var scene = new FilterScene(rows);
            report.Number(name + "_idle_frame_us_p50", scene.Idle(31));
            Measure(report, name + "_filter_", scene.Filter, samples);
            report.Number(name + "_filter_shown_rows", scene.Shown());
            Measure(report, name + "_values_", scene.OpenValues, samples);
            report.Number(name + "_values_popups", scene.Popups());
            scene.CloseValues();
        }

        return 0;
    }

    private static void Measure(Report report, string prefix, Action sample, int samples)
    {
        // Two samples to warm the code and the arrays.
        sample();
        sample();
        var times = new double[samples];
        long bytes = 0;
        for (int i = 0; i < samples; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            sample();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Array.Sort(times);
        report.Number(prefix + "ms_p50", times[samples / 2]);
        report.Number(prefix + "ms_max", times[^1]);
        report.Number(prefix + "bytes_per_sample", (double)bytes / samples);
    }

    private sealed class FilterScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly Signal<IReadOnlyList<DataGridFilter<int>>> _filter = Signal.Create<IReadOnlyList<DataGridFilter<int>>>([]);
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Item[] _rows;
        private readonly DataGridFilter<int> _halves = new(4, new HashSet<string>(["False"], StringComparer.Ordinal));
        private readonly DataGridFilter<int> _names;
        private Element _nameHeader;
        private bool _byNames;

        public FilterScene(int count)
        {
            _rows = Rows(count);
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 100; i++)
            {
                _ = names.Add(NameOf((uint)(i * 500)));
            }

            _names = new DataGridFilter<int>(3, names);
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
                                Signal.Create<IReadOnlyList<IDataGridColumn<Item, int>>>(Columns()),
                                new SelectionModel<int>(SelectionMode.Single),
                                new DataGridOptions<Item, int, int> { Filter = _filter, Cell = static cell => Elements.Row(cell.Content).Height(20) }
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

        // Writes the filter, by the bool column or by the names in turn, and runs the frame.
        public void Filter()
        {
            _byNames = !_byNames;
            _filter.Set([_byNames ? _names : _halves]);
            Frame();
        }

        // The rows the filter the scene wrote last leaves, counted from the rows, so that the report says the filter hid rows.
        public int Shown()
        {
            int shown = 0;
            foreach (Item row in _rows)
            {
                shown += (_byNames ? !_names.Hidden.Contains(row.Name) : row.Done) ? 1 : 0;
            }

            return shown;
        }

        // Opens the name column's filter, and runs the frame; closes it first with a frame when it is open.
        public void OpenValues()
        {
            if (_tree.Popups.Count != 0)
            {
                CloseValues();
            }

            UiTree.Current = _tree;
            try
            {
                _ = _nameHeader.Dispatch(new DataGridActions.OpenFilter());
            }
            finally
            {
                UiTree.Current = null;
            }

            Frame();
        }

        public void CloseValues()
        {
            UiTree.Current = _tree;
            try
            {
                _ = new Element(_tree, _tree.Focus.Focused).Dispatch(new DialogActions.Cancel());
            }
            finally
            {
                UiTree.Current = null;
            }

            Frame();
        }

        public int Popups() => _tree.Popups.Count;

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }

        private static string NameOf(uint value) => "Name " + (value % 50_000).ToString("D5", System.Globalization.CultureInfo.InvariantCulture);

        // Rows in an order no column sorts: a fixed sequence of a linear congruential generator, so that each run filters the same
        // rows; the same as DataGridSortCost's.
        private static Item[] Rows(int count)
        {
            var rows = new Item[count];
            uint state = 2_463_534_242;
            var start = new DateTime(2020, 1, 1);
            for (int i = 0; i < count; i++)
            {
                state = (state * 1_664_525) + 1_013_904_223;
                uint value = state >> 8;
                rows[i] = new Item(i, value / 1000.0, start.AddDays(value % 3_650), NameOf(value), (value & 1) == 0);
            }

            return rows;
        }

        private IDataGridColumn<Item, int>[] Columns() =>
            [
                Column(0, static row => row.Id),
                Column(1, static row => row.Ratio),
                Column(2, static row => row.At),
                new DataGridColumn<Item, int, string>(
                    3,
                    () => _nameHeader = Elements.Text("Column").Height(24),
                    static row => row.Name,
                    Signal.Create(ColumnWidth.Fixed(150))
                ),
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
