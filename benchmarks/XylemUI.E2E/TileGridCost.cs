using System.Diagnostics;
using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a grid of tiles (row P02e2, design §3.4, "タイルの格子", "測ること"), with no window and no GPU: a VirtualFor of
// 10,000 tiles laid out as a grid (VirtualOptions.Tiles) in a box 600 high that takes the window's width, in a window 620 high. A
// tile is a box with a background, 100 along, with 4 between the lines and 4 between the tiles of a line. The grid runs in two forms:
// a fixed count of 4 tiles a line (columns_), and tiles at least 100 across, counted from the width (min_), which at the window's
// 420 is 4 a line and at 520 is 5. The clock is the scene's own and moves 16 ms a frame.
//
// Each measured step is timed in three stages, as in the listbox scene: the input (the scroll position set, the window's size, or the
// state's ScrollToIndex), the materialization and layout (the rows made for the range and the layout passes, as RunFrame runs them),
// and the rest of the frame (RunFrame, which then finds no layout to do, and builds the display list). The bytes are those of the
// whole step on the thread. A step that makes rows is counted apart from one that makes none. The steps' gen0 collections are
// counted, and the slowest step without one is given beside the slowest of all.
//
//   1. Scrolls back and forth by 10 around line 120, inside the rows made (scroll_inside), and scrolls down by 26 a step from line
//      100 (scroll_down): a quarter of a line a step, so that every fourth step or so makes a line of tiles.
//   2. In the min_ form, the window's width by turns 520 and 420, which changes the count of tiles in a line from 4 to 5 and back
//      (resize_wider, resize_narrower). The window's Resize runs the frame itself, as a window's size change does, so the step's
//      time is in its input stage. The scene checks that the first item shown keeps its node across the change.
//   3. ScrollToIndex by turns to item 9,000 and to item 1,000, aligned at the start (far): each makes the rows of the new range.
//   4. The line cache alone (TileLines), at 1,000,000 tiles, with no item that takes a line and with one in 41 that does (a header):
//      the time and the bytes of its rebuild from the items (reset), of a change of the count in a line (columns), its retained
//      bytes, the time of PositionOf and of IndexAt at random places, and of a header's insert and removal at random places. A
//      change of the count reports the steps that allocated, as well as the most bytes of one.
internal static class TileGridCost
{
    private const int Items = 10_000;
    private const int Steps = 300;
    private const int Warm = 40;
    private const float Stride = 104;
    private const int CacheTiles = 1_000_000;
    private const int Lookups = 1_000_000;
    private const int Splices = 10_000;

    // minFirst: the min_ form runs before the columns_ form, so that a figure that depends on the order shows.
    public static int Run(bool minFirst = false)
    {
        UiThread.Initialize();
        using var report = new Report("tilegrid");
        report.Number("items", Items);
        report.Text("order", minFirst ? "min_first" : "columns_first");
        foreach (bool counted in minFirst ? (bool[])[true, false] : [false, true])
        {
            string prefix = counted ? "min_" : "columns_";
            using var scene = new TileScene(counted);
            Scrolls(report, scene, prefix);
            if (counted)
            {
                Resizes(report, scene, prefix);
            }

            Far(report, scene, prefix);
        }

        Cache(report, headers: false);
        Cache(report, headers: true);
        return 0;
    }

    // Back and forth inside the rows made, then down a quarter of a line a step.
    private static void Scrolls(Report report, TileScene scene, string prefix)
    {
        float inside = 120 * Stride;
        scene.ScrollTo(inside);
        var steps = new Tally(Steps);
        for (int i = -Warm; steps.Inside.Count < Steps; i++)
        {
            float offset = (i & 1) == 0 ? inside + 10 : inside;
            Stage stage = scene.Step(() => scene.ScrollTo(offset));
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        steps.Inside.Write(report, prefix + "scroll_inside");
        report.Number(prefix + "scroll_inside_making_steps", steps.Made.Count);

        float down = 100 * Stride;
        scene.ScrollTo(down);
        steps = new Tally(Steps);
        for (int i = -Warm; i < Steps; i++)
        {
            down += 26;
            float offset = down;
            Stage stage = scene.Step(() => scene.ScrollTo(offset));
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        steps.Inside.Write(report, prefix + "scroll_down");
        steps.Made.Write(report, prefix + "scroll_down_making");
    }

    // The window's width by turns 520 and 420: 5 tiles a line and 4.
    private static void Resizes(Report report, TileScene scene, string prefix)
    {
        scene.ScrollTo(120 * Stride);
        scene.Settle();
        var wider = new Figures(Steps);
        var narrower = new Figures(Steps);
        for (int i = -Warm; i < Steps * 2; i++)
        {
            bool wide = (i & 1) == 0;
            int first = scene.FirstShown;
            NodeHandle node = scene.NodeOf(first);
            Stage stage = scene.Step(() => scene.Resize(wide ? 520 : 420));
            scene.CheckColumns(wide ? 5 : 4);
            if (scene.NodeOf(first) != node)
            {
                throw new InvalidOperationException($"Item {first} lost its node when the count in a line changed.");
            }

            if (i >= 0)
            {
                (wide ? wider : narrower).Add(stage);
            }
        }

        wider.Write(report, prefix + "resize_wider");
        narrower.Write(report, prefix + "resize_narrower");
    }

    // ScrollToIndex by turns to item 9,000 and item 1,000.
    private static void Far(Report report, TileScene scene, string prefix)
    {
        var steps = new Figures(Steps);
        for (int i = -Warm; i < Steps; i++)
        {
            int index = (i & 1) == 0 ? 9_000 : 1_000;
            Stage stage = scene.Step(() => scene.ScrollToIndex(index));
            scene.CheckFirst(index);
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        steps.Write(report, prefix + "far");
    }

    // The line cache of a million tiles: its rebuild, a change of the count in a line, its lookups, and a header's splices.
    private static void Cache(Report report, bool headers)
    {
        string prefix = headers ? "cache_headers_" : "cache_";
        Func<int, bool>? fullLine = headers ? static i => i % 41 == 0 : null;
        var layout = new TileLayout
        {
            MinTileExtent = 100,
            TileExtent = 100,
            MainSpacing = 4,
            CrossSpacing = 4,
            FullLine = fullLine,
        };
        var random = new Random(1503);
        int[] places = [.. Enumerable.Range(0, 4_096).Select(_ => random.Next(CacheTiles))];
        float[] positions = new float[places.Length];

        long retainedBefore = GC.GetTotalMemory(forceFullCollection: true);
        var lines = new TileLines(layout, 30);
        lines.Begin(420);
        lines.Reset(CacheTiles, fullLine, default);
        long retained = GC.GetTotalMemory(forceFullCollection: true) - retainedBefore;
        report.Number(prefix + "tiles", CacheTiles);
        report.Number(prefix + "full_lines", lines.FullCount);
        report.Number(prefix + "segments", lines.SegmentCount);
        report.Number(prefix + "retained_bytes", retained);

        var resets = new List<double>(12);
        long resetBytes = 0;
        for (int i = 0; i < 12; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            lines.Reset(CacheTiles, fullLine, default);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            resets.Add(microseconds);
            resetBytes = Math.Max(resetBytes, i < 2 ? 0 : bytes);
        }

        report.Number(prefix + "reset_us_p50", Median(resets.Skip(2).ToList()));
        report.Number(prefix + "reset_bytes_max", resetBytes);

        var columns = new List<double>(200);
        long columnBytes = 0;
        int allocating = 0;
        for (int i = 0; i < 202; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            lines.Begin((i & 1) == 0 ? 520 : 420);
            double microseconds = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (i >= 2)
            {
                columns.Add(microseconds);
                columnBytes = Math.Max(columnBytes, bytes);
                allocating += bytes > 0 ? 1 : 0;
            }
        }

        report.Number(prefix + "columns_us_p50", Median(columns));
        report.Number(prefix + "columns_bytes_max", columnBytes);
        report.Number(prefix + "columns_allocating_steps", allocating);

        for (int i = 0; i < places.Length; i++)
        {
            positions[i] = lines.PositionOf(places[i]);
        }

        report.Number(prefix + "position_of_ns", Lookup(i => lines.PositionOf(places[i & 4_095])));
        report.Number(prefix + "index_at_ns", Lookup(i => lines.IndexAt(positions[i & 4_095])));

        var splices = new List<double>();
        for (int i = 0; i < Splices; i++)
        {
            int at = places[i & 4_095];
            long start = Stopwatch.GetTimestamp();
            lines.Insert(at, 1, static _ => true);
            lines.Remove(at, 1);
            splices.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        }

        report.Number(prefix + "header_insert_remove_us_p50", Median(splices));
        if (lines.Violation() is string violation)
        {
            throw new InvalidOperationException(violation);
        }
    }

    // The mean of a lookup over a million calls, in nanoseconds, after a warm-up of the same number.
    private static double Lookup(Func<int, float> lookup)
    {
        float sink = 0;
        for (int i = 0; i < Lookups; i++)
        {
            sink += lookup(i);
        }

        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < Lookups; i++)
        {
            sink += lookup(i);
        }

        double nanoseconds = Stopwatch.GetElapsedTime(start).TotalNanoseconds / Lookups;
        return float.IsNaN(sink) ? -1 : nanoseconds;
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0)
        {
            return 0;
        }

        values.Sort();
        return values[values.Count / 2];
    }

    // The times of a step's stages, its bytes, and the rows it made.
    private readonly record struct Stage(double Input, double Layout, double Rest, long Bytes, int Made, int Collections);

    // The steps of one kind, split by whether they made rows.
    private sealed class Tally(int steps)
    {
        public Figures Inside { get; } = new(steps);

        public Figures Made { get; } = new(steps);

        public void Add(Stage stage) => (stage.Made > 0 ? Made : Inside).Add(stage);
    }

    // At most a number of steps: the medians of their stages and of their whole, their bytes, and the rows they made.
    private sealed class Figures(int steps)
    {
        private readonly double[] _input = new double[steps];
        private readonly double[] _layout = new double[steps];
        private readonly double[] _rest = new double[steps];
        private readonly double[] _total = new double[steps];
        private long _bytes;
        private long _bytesMax;
        private long _made;
        private int _collections;
        private double _quietMax;

        public int Count { get; private set; }

        public void Add(Stage stage)
        {
            if (Count == _input.Length)
            {
                return;
            }

            _input[Count] = stage.Input;
            _layout[Count] = stage.Layout;
            _rest[Count] = stage.Rest;
            _total[Count] = stage.Input + stage.Layout + stage.Rest;
            _bytes += stage.Bytes;
            _bytesMax = Math.Max(_bytesMax, stage.Bytes);
            _made += stage.Made;
            _collections += stage.Collections;
            if (stage.Collections == 0)
            {
                _quietMax = Math.Max(_quietMax, _total[Count]);
            }

            Count++;
        }

        public void Write(Report report, string name)
        {
            report.Number(name + "_steps", Count);
            report.Number(name + "_input_us_p50", Median(_input));
            report.Number(name + "_layout_us_p50", Median(_layout));
            report.Number(name + "_rest_us_p50", Median(_rest));
            report.Number(name + "_us_p50", Median(_total));
            report.Number(name + "_us_max", Count == 0 ? 0 : _total.Take(Count).Max());
            report.Number(name + "_us_max_without_gc", _quietMax);
            report.Number(name + "_gen0_collections", _collections);
            report.Number(name + "_bytes_per_step", Count == 0 ? 0 : (double)_bytes / Count);
            report.Number(name + "_bytes_max", _bytesMax);
            report.Number(name + "_rows_per_step", Count == 0 ? 0 : (double)_made / Count);
        }

        private double Median(double[] values)
        {
            if (Count == 0)
            {
                return 0;
            }

            Array.Sort(values, 0, Count);
            return values[Count / 2];
        }
    }

    // The window with the grid and its clock.
    private sealed class TileScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly VirtualListState _state = new();

        // The node of each item's row, by the item: sized for every item, so that the steps do not count its growth.
        private readonly Dictionary<int, NodeHandle> _nodes = new(Items);
        private Element _box;
        private int _made;

        // counted: whether the count in a line comes from the tiles' least length across (MinTileExtent) rather than Columns.
        public TileScene(bool counted)
        {
            int[] items = [.. Enumerable.Range(0, Items)];
            var tiles = new TileLayout
            {
                Columns = counted ? null : 4,
                MinTileExtent = counted ? 100 : null,
                TileExtent = 100,
                MainSpacing = 4,
                CrossSpacing = 4,
            };
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    _box = Box()
                        .Height(600)
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .VirtualFor(Signal.Create<IReadOnlyList<int>>(items), static i => i, MakeTile, _state, new VirtualOptions { Tiles = tiles });
                    _tree.AppendChild(root, Column(_box).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(420, 620), 1);
            Settle();
        }

        // The first item the viewport shows.
        public int FirstShown => _state.VisibleRange.Get().Start;

        // The node of an item's row, or none when the scene has not made it.
        public NodeHandle NodeOf(int item) => _nodes.TryGetValue(item, out NodeHandle node) && _tree.Nodes.IsAlive(node) ? node : default;

        public void ScrollTo(float offset) => _state.Scroll.ScrollTo(new Vector2(0, offset));

        public void ScrollToIndex(int index) => _state.ScrollToIndex(index, ScrollAlign.Top);

        public void Resize(float width) => _frames.Resize(new Size(width, 620), 1);

        // The grid holds a count of tiles in a line.
        public void CheckColumns(int columns)
        {
            int count = _tree.VirtualHostOf(_box.Node)?.Tiles?.Columns ?? 0;
            if (count != columns)
            {
                throw new InvalidOperationException($"The grid holds {count} tiles a line, not {columns}.");
            }
        }

        // The first item shown is in the line of an item.
        public void CheckFirst(int index)
        {
            int first = FirstShown;
            if (first > index || first + 4 <= index)
            {
                throw new InvalidOperationException($"The first item shown is {first}, not in the line of item {index}.");
            }
        }

        // One step: the input, the materialization and layout, and the rest of the frame with any frame it asked for after it.
        public Stage Step(Action input)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int made = _made;
            int collections = GC.CollectionCount(0);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            input();
            long t1 = Stopwatch.GetTimestamp();
            _ = _tree.Materialize(0);
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            _tree.TellWatchersAfterLayout();
            _tree.PublishLayoutValues();
            long t2 = Stopwatch.GetTimestamp();
            _scheduler.Drop();
            _frames.RunFrame();
            for (int extra = 0; extra < 4 && _scheduler.Run(); extra++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }

            long t3 = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return new Stage(
                Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds,
                bytes,
                _made - made,
                GC.CollectionCount(0) - collections
            );
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        public void Settle()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Drop();
            _frames.RunFrame();
            for (int i = 0; i < 200 && _scheduler.Run(); i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }
        }

        private Element MakeTile(IReadOnlySignal<int> item)
        {
            _made++;
            Element made = Box().Background(new Paint(Color.FromRgb(0x2B3245)));
            _nodes[item.Get()] = made.Node;
            return made;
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

    private sealed class HeldFrames : IFrameScheduler
    {
        private Action? _callback;

        public void RequestFrame(Action callback) => _callback = callback;

        public void CancelFrame() => _callback = null;

        public void Drop() => _callback = null;

        // Runs the frame asked for, if any; whether there was one.
        public bool Run()
        {
            Action? callback = _callback;
            _callback = null;
            callback?.Invoke();
            return callback is not null;
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
