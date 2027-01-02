using System.Diagnostics;
using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The scroll of a list by where its rows' lengths come from (row SC8, design §3.4, VirtualOptions.ExtentOf), with no window and no
// GPU: a VirtualFor of 10,000 rows in a box 600 high, 420 wide, whose rows are 20 to 42 high, 20 + (i * 7 % 23). The forms: the rows
// are measured (measured_), all have one length of 31 (fixed_), or take the length the app gives (given_). Each form also runs with
// the items in a list signal (_list). The clock is the scene's own and moves 16 ms a frame.
//
// Each step is timed in three stages, as in the tilegrid scene: the input, the materialization and layout, and the rest of the frame,
// with the bytes of the whole step on the thread. A step that makes rows is counted apart from one that makes none.
//
//   1. Scrolls back and forth by 10 at row 5,000, inside the rows made (scroll_inside), and down by 26 a step (scroll_down).
//   2. ScrollToIndex by turns to row 9,000 and to row 1,000, aligned at the start (far).
//   3. The same 10,000 items again in another array (items), which reads every length again in the forms with a signal of a list.
//   4. In the given_ forms, a row far above the viewport that gets 1 longer and shorter by turns (invalidate); the scene checks that the
//      rows moved.
internal static class ListExtentCost
{
    private const int Items = 10_000;
    private const int Steps = 300;
    private const int Warm = 40;

    private static int _longer;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("list-extent");
        report.Number("items", Items);
        foreach (bool signal in (bool[])[false, true])
        {
            string kind = signal ? "list_" : string.Empty;
            Measure(report, "measured_" + kind, signal, new VirtualOptions());
            Measure(report, "fixed_" + kind, signal, new VirtualOptions { FixedExtent = 31 });
        }

        // Last: what they allocate, and the collection it brings, would else come before a form that a build without them runs too.
        foreach (bool signal in (bool[])[false, true])
        {
            string kind = signal ? "list_" : string.Empty;
            Measure(report, "given_" + kind, signal, new VirtualOptions { ExtentOf = static index => LengthOf(index) + (index == 10 ? _longer : 0) });
        }

        return 0;
    }

    private static float LengthOf(int index) => 20 + ((index * 7) % 23);

    private static void Measure(Report report, string prefix, bool signal, VirtualOptions options)
    {
        using var scene = new ListScene(signal, options);
        scene.ScrollToIndex(5_000);
        scene.Settle();
        float inside = scene.Offset;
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

        float down = inside;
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

        var far = new Figures(Steps);
        for (int i = -Warm; i < Steps; i++)
        {
            int index = (i & 1) == 0 ? 9_000 : 1_000;
            Stage stage = scene.Step(() => scene.ScrollToIndex(index));
            scene.CheckFirst(index);
            if (i >= 0)
            {
                far.Add(stage);
            }
        }

        far.Write(report, prefix + "far");

        if (!signal)
        {
            var items = new Figures(Steps);
            for (int i = -Warm; i < Steps; i++)
            {
                Stage stage = scene.Step(scene.SetItems);
                if (i >= 0)
                {
                    items.Add(stage);
                }
            }

            items.Write(report, prefix + "items");
        }

        if (options.ExtentOf is not null)
        {
            var changes = new Figures(Steps);
            for (int i = -Warm; i < Steps; i++)
            {
                float before = scene.Offset;
                _longer = 1 - _longer;
                Stage stage = scene.Step(() => scene.InvalidateExtent(10));
                if (scene.Offset - before != (_longer == 1 ? 1 : -1))
                {
                    throw new InvalidOperationException($"The rows moved by {scene.Offset - before}.");
                }

                if (i >= 0)
                {
                    changes.Add(stage);
                }
            }

            changes.Write(report, prefix + "invalidate");
        }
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

    // The window with the list and its clock.
    private sealed class ListScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly VirtualListState _state = new();

        private readonly int[][] _items =
        [
            [.. Enumerable.Range(0, Items)],
            [.. Enumerable.Range(0, Items)],
        ];

        private readonly Signal<IReadOnlyList<int>> _shown;
        private int _turn;
        private int _made;

        public ListScene(bool signal, VirtualOptions options)
        {
            _shown = Signal.Create<IReadOnlyList<int>>(_items[0]);
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element box = Box().Height(600).Overflow(Overflow.Visible, Overflow.Scroll);
                    box = signal
                        ? box.VirtualFor(Signal.CreateList<int, int>(_items[0], static i => i), MakeRow, _state, options)
                        : box.VirtualFor(_shown, static i => i, MakeRow, _state, options);
                    _tree.AppendChild(root, Column(box).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(420, 620), 1);
            Settle();
        }

        public float Offset => _state.Scroll.OffsetValue.Y;

        public void ScrollTo(float offset) => _state.Scroll.ScrollTo(new Vector2(0, offset));

        public void ScrollToIndex(int index) => _state.ScrollToIndex(index, ScrollAlign.Top);

        public void InvalidateExtent(int index) => _state.InvalidateExtent(index);

        // The same items in the other array.
        public void SetItems()
        {
            _turn = 1 - _turn;
            _shown.Set(_items[_turn]);
        }

        // The first row shown is an item's.
        public void CheckFirst(int index)
        {
            int first = _state.VisibleRange.Get().Start;
            if (first != index)
            {
                throw new InvalidOperationException($"The first row shown is {first}, not {index}.");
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

        private Element MakeRow(IReadOnlySignal<int> item)
        {
            _made++;
            return Box(Box().Height(LengthOf(item.Get()))).Background(new Paint(Color.FromRgb(0x2B3245)));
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
