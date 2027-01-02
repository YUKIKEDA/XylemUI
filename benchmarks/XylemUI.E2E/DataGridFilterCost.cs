using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The filter of a data grid's rows by its headers (row DG1c, design §13.1, "絞り込みの形", "測ること"): Primitive.DataGrid over 100,000
// and 1,000,000 rows of five typed columns (int, double, DateTime, string, bool) in a window of 800 x 600 with text and no GPU (the
// theme-follow scene's window tier), en.
// A sample of the filter writes it, in turn hiding "False" in the bool column (half the rows) and 100 of the 50,000 names, and runs
// the frame, so that each sample filters all the rows again. A sample of the value list focuses the name column's header and opens
// its filter with Alt+Down, which lists its 50,000 texts in order, and runs the frame; Escape closes the panel between the samples,
// outside the time. For each, the median and the largest milliseconds of a sample and the bytes a sample allocates on the thread,
// the frames included; and the median microseconds and the bytes of a frame that changes nothing, before the filter, as the
// baseline, and while it hides rows (Issue #2347: the frame after the filter, and its 0 B).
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
            (double idle, double idleBytes) = scene.Idle(31);
            report.Number(name + "_idle_frame_us_p50", idle);
            report.Number(name + "_idle_frame_bytes", idleBytes);

            // The heap the filter keeps: the view, and the kinds of the two filtered columns' texts, which the first samples make.
            long heap = GC.GetTotalMemory(forceFullCollection: true);
            Measure(report, name + "_filter_", scene.Filter, samples);
            report.Number(name + "_filter_kept_mb", (GC.GetTotalMemory(forceFullCollection: true) - heap) / 1048576.0);
            report.Number(name + "_filter_shown_rows", scene.Shown());

            // A frame that changes nothing while the filter hides rows: its time, and the bytes it allocates, which should be 0.
            (double filtered, double filteredBytes) = scene.Idle(31);
            report.Number(name + "_filtered_frame_us_p50", filtered);
            report.Number(name + "_filtered_frame_bytes", filteredBytes);
            Measure(report, name + "_values_", scene.OpenValues, samples, scene.CloseValues);
            report.Number(name + "_values_popups", scene.Popups());
            scene.CloseValues();
        }

        return 0;
    }

    private static void Measure(Report report, string prefix, Action sample, int samples, Action? reset = null)
    {
        // Two samples to warm the code and the arrays, timed apart: the first filter of a column makes the kinds of its texts.
        // The reset, outside the time, undoes a sample.
        for (int i = 1; i <= 2; i++)
        {
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long at = Stopwatch.GetTimestamp();
            sample();
            report.Number(prefix + "warm" + i + "_ms", Stopwatch.GetElapsedTime(at).TotalMilliseconds);
            report.Number(prefix + "warm" + i + "_bytes", GC.GetAllocatedBytesForCurrentThread() - allocated);
            reset?.Invoke();
        }

        var times = new double[samples];
        long bytes = 0;
        for (int i = 0; i < samples; i++)
        {
            if (i > 0)
            {
                reset?.Invoke();
            }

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
        private static readonly SystemAppearance Os = new(ColorScheme.Light, false, Color.FromRgb(0x0078D4), null);

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly TextContext _text;
        private readonly ThemeFollowCost.FlagScheduler _scheduler = new();
        private readonly ThemeFollowCost.NoWindow _window;
        private readonly WindowCore _core;
        private readonly GlyphAtlas _atlas;
        private readonly UiTree _tree;
        private readonly SceneTime _time = new();
        private readonly Signal<IReadOnlyList<DataGridFilter<int>>> _filter = Signal.Create<IReadOnlyList<DataGridFilter<int>>>([]);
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

            // The theme-follow scene's window tier, as CommandBarFlyoutCost's: a window core with no GPU, whose popups the flyout opens.
            _text = new TextContext(_fonts);
            _window = new ThemeFollowCost.NoWindow(_scheduler);
            _core = new WindowCore(new UiTree(_text), new ThemeFollowCost.SceneSettings(Os), null, null, null, null);
            _tree = _core.Tree;
            _atlas = new GlyphAtlas(static () => new DirectWriteGlyphRasterizer());
            _core.Connect(_window, _atlas, Color.FromRgb(0xFFFFFF), _time);
            _window.Attach();
            _core.Mount(
                Grid,
                static root => Localization.Provide(Signal.Create(CldrLocales.En), root),
                Os,
                "datagrid-filter",
                new Size(Width, Height),
                1
            );
            _window.RootMounted();
            _core.Input.SetActive(true);
            _core.Frames.RunFrame();
            _core.Frames.RunFrame();
        }

        // The median microseconds of a frame that changes nothing.
        // The median microseconds of a frame that changes nothing, and the bytes the frames allocate on the thread, per frame.
        public (double Us, double Bytes) Idle(int samples)
        {
            var times = new double[samples];
            long bytes = 0;
            for (int i = 0; i < samples; i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                _core.Frames.RunFrame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                bytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
            }

            Array.Sort(times);
            return (times[samples / 2], (double)bytes / samples);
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

        // Opens the name column's filter from its focused header, as Alt+Down does, and runs the frame that lays out and draws the
        // list of the texts of the column's cells.
        public void OpenValues()
        {
            if (_tree.MainWindow.Popups.Count != 0)
            {
                throw new InvalidOperationException("The filter's panel is open already.");
            }

            UiWindow.Current = _tree.MainWindow;
            try
            {
                NodeHandle header = _nameHeader.Node;
                while (_tree.Nodes.GetRef(header).Input is not { Focusable: true })
                {
                    header = _tree.Nodes.GetRef(header).Parent;
                }

                _ = _tree.MainWindow.Focus.Focus(header);
                _ = _core.Input.Handle(new KeyInput(KeyEventKind.Down, Key.Down, PhysicalKey.None, default, KeyModifiers.Alt, false, TimeSpan.Zero));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Frame();
            if (_tree.MainWindow.Popups.Count != 1)
            {
                throw new InvalidOperationException("The filter's panel did not open.");
            }
        }

        public void CloseValues()
        {
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _ = _core.Input.Handle(
                    new KeyInput(KeyEventKind.Down, Key.Escape, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero)
                );
            }
            finally
            {
                UiWindow.Current = null;
            }

            // The panel's closing motion takes frames; the clock steps 16 ms a frame.
            for (int i = 0; i < 120 && _tree.MainWindow.Popups.Count != 0; i++)
            {
                Frame();
            }

            if (_tree.MainWindow.Popups.Count != 0)
            {
                string at = _tree.MainWindow.Popups.PopupContaining(_tree.MainWindow.Focus.Focused) is null ? "outside" : "inside";
                throw new InvalidOperationException($"The filter's panel did not close; the focus is {at} it.");
            }
        }

        public int Popups() => _tree.MainWindow.Popups.Count;

        public void Dispose()
        {
            _core.Dispose();
            _atlas.Dispose();
            _text.Dispose();
            _fonts.Dispose();
        }

        private void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _core.Frames.RunFrame();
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

        private Element Grid() =>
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
}
