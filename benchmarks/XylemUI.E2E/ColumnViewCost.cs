using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a column view (row B4's ninth implementation PR, design §13.1, "The list and data group", "What the implementation PRs
// measure", and question 50 asked on Issue #1323), with no window and no GPU: 100 roots of 100 children each, each child with 10
// children that have none (100,000 leaves), in a view of 400 x 400 whose columns are 220 wide, in a window of 420 x 420. Each row is
// a box 20 high whose background follows its selection. A node's key is an int, and its children's lists are signals the app made
// before. The clock is the scene's own and moves 16 ms a frame.
//
// Each measured step is timed in three stages, as in the tree's scene (TreeCost.cs): the input (the key's down and up, or the scroll
// position set, with the effects they run: the path written, the columns followed, the rows' selection, and the reveal's scroll), the
// materialization and layout (the rows made for the columns' ranges and the layout passes), and the rest of the frame. The bytes are
// those of the whole step on the thread, and the rows a step made are counted.
//
//   1. Down and Up by turns in the third column, of leaves, on the path 0, 1000, 100000 (down_leaf): the path changes and no column
//      does; the bytes are the path's array alone (question 51 (a), the exception Issue #1323 records).
//   2. Down and Up by turns in the second column on the path 0, 1000, which choose 1000 and 1001 (down_rebuild): the third column is
//      made again for the new node, with its 10 rows.
//   3. Down and Up by turns in the first column on the path 0, which choose roots 0 and 1 (down_root): the second column is made
//      again for the new root, with the rows of its 100 children that its range shows.
//   4. Right on root 0 with the path 0 and Left on child 1000, by turns (right_column, left_column): Right moves to the first child,
//      which adds child 1000 to the path, shows the third column, and scrolls the view across to show it (440 + 220 past 400);
//      Left moves back to the root, cuts the path, and drops the third column.
//   5. The view scrolled across by turns between 0 and 200 with the three columns shown (scroll_across): no column or row is made.
internal static class ColumnViewCost
{
    private const int Steps = 1_000;
    private const int Warm = 200;
    private const float RowHeight = 20;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("columnview");
        using var scene = new ColumnScene();
        report.Number("nodes", ColumnScene.Roots + (ColumnScene.Roots * ColumnScene.Children) + ColumnScene.Leaves);

        scene.Choose([0, 1_000, 100_000], focus: 100_000);
        Turns(report, scene, "down_leaf", Key.Down, "down_leaf_up", Key.Up);
        scene.CheckPath(3, 100_000);

        scene.Choose([0, 1_000], focus: 1_000);
        Turns(report, scene, "down_rebuild", Key.Down, "down_rebuild_up", Key.Up);
        scene.CheckPath(2, 1_000);

        scene.Choose([0], focus: 0);
        Turns(report, scene, "down_root", Key.Down, "down_root_up", Key.Up);
        scene.CheckPath(1, 0);

        scene.Choose([0], focus: 0);
        Turns(report, scene, "right_column", Key.Right, "left_column", Key.Left);
        scene.CheckPath(1, 0);
        scene.Key(Key.Right);
        scene.Settle();
        report.Number("right_column_offset", scene.Offset);

        Across(report, scene);
        return 0;
    }

    // Two keys by turns, each step measured; the second key's steps put the path back.
    private static void Turns(Report report, ColumnScene scene, string first, Key firstKey, string second, Key secondKey)
    {
        var one = new Figures(Steps);
        var two = new Figures(Steps);
        for (int i = -Warm; two.Count < Steps; i++)
        {
            bool forward = (i & 1) == 0;
            Stage stage = scene.Step(() => scene.Key(forward ? firstKey : secondKey));
            if (i >= 0)
            {
                (forward ? one : two).Add(stage);
            }
        }

        one.Write(report, first);
        two.Write(report, second);
    }

    // The view scrolled across by turns, with three columns shown.
    private static void Across(Report report, ColumnScene scene)
    {
        scene.Choose([0, 1_000], focus: 1_000);
        var steps = new Figures(Steps);
        for (int i = -Warm; steps.Count < Steps; i++)
        {
            float offset = (i & 1) == 0 ? 200 : 0;
            Stage stage = scene.Step(() => scene.ScrollAcross(offset));
            if (i >= 0)
            {
                steps.Add(stage);
            }
        }

        steps.Write(report, "scroll_across");
    }

    // The times of a step's stages, its bytes, and the rows it made.
    private readonly record struct Stage(double Input, double Layout, double Rest, long Bytes, int Made);

    // At most a number of steps: the medians of their stages and of their whole, their bytes, and their rows made.
    private sealed class Figures(int steps)
    {
        private readonly double[] _input = new double[steps];
        private readonly double[] _layout = new double[steps];
        private readonly double[] _rest = new double[steps];
        private readonly double[] _total = new double[steps];
        private readonly long[] _stepBytes = new long[steps];
        private long _bytes;
        private long _made;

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
            _stepBytes[Count] = stage.Bytes;
            _bytes += stage.Bytes;
            _made += stage.Made;
            Count++;
        }

        // The medians in microseconds, the bytes a step and the most in one, and the rows made a step.
        public void Write(Report report, string name)
        {
            report.Number(name + "_steps", Count);
            report.Number(name + "_input_us_p50", Median(_input));
            report.Number(name + "_layout_us_p50", Median(_layout));
            report.Number(name + "_rest_us_p50", Median(_rest));
            report.Number(name + "_us_p50", Median(_total));
            report.Number(name + "_bytes_per_step", Count == 0 ? 0 : (double)_bytes / Count);
            report.Number(name + "_bytes_max", Count == 0 ? 0 : _stepBytes.Take(Count).Max());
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

    // The window with the column view, its input, and its clock.
    private sealed class ColumnScene : IDisposable
    {
        public const int Roots = 100;
        public const int Children = 100;
        public const int Leaves = Roots * Children * 10;

        private static readonly IReadOnlySignal<IReadOnlyList<int>> NoChildren = Signal.Create<IReadOnlyList<int>>(Array.Empty<int>());

        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Signal<IReadOnlyList<int>> _path = Signal.Create<IReadOnlyList<int>>(Array.Empty<int>());
        private readonly IReadOnlySignal<IReadOnlyList<int>>[] _children = new IReadOnlySignal<IReadOnlyList<int>>[Roots + (Roots * Children)];

        // The row of each key made last.
        private readonly Dictionary<int, NodeHandle> _rows = [];
        private Element _box;
        private ScrollState? _scroll;
        private int _made;

        public ColumnScene()
        {
            for (int r = 0; r < Roots; r++)
            {
                _children[r] = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(1_000 + (r * Children), Children)]);
            }

            for (int c = 0; c < Roots * Children; c++)
            {
                _children[Roots + c] = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(100_000 + (c * 10), 10)]);
            }

            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English strings, which the scroll bars of the view and of its columns read for their names: without them
                    // each column's list box throws while it is made, and the view shows error nodes in its place.
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), View).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 420), 1);
            Frame();
            _scroll = _tree.ScrollStateOf(_box.Node) ?? throw new InvalidOperationException("The column view has no scroll state.");
            Settle();
            if (_made == 0)
            {
                throw new InvalidOperationException("The column view made no row.");
            }

            Element View()
            {
                _box = ColumnView(
                        Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Roots)]),
                        static k => k,
                        ChildrenOf,
                        static k => k < 100_000,
                        _path,
                        static _ => "node",
                        MakeRow,
                        new ColumnViewOptions<int> { ColumnWidth = 220 }
                    )
                    .Width(400)
                    .Height(400);
                return Column(_box);
            }
        }

        public float Offset => _scroll!.OffsetValue.X;

        // Writes the path and focuses the row of a key on it.
        public void Choose(int[] path, int focus)
        {
            _path.Set(path);
            Settle();
            if (!_rows.TryGetValue(focus, out NodeHandle row) || !_tree.Nodes.IsAlive(row))
            {
                throw new InvalidOperationException($"No row of {focus} is made.");
            }

            _ = _tree.MainWindow.Focus.Focus(row);
            Settle();
        }

        // One step: the input, the materialization and layout, and the rest of the frame with any frame it asked for after it.
        public Stage Step(Action input)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int made = _made;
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
            for (int extra = 0; extra < 4 && _scheduler.Run(); extra++) { }

            long t3 = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            return new Stage(
                Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds,
                Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds,
                bytes,
                _made - made
            );
        }

        public void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Drop();
            _frames.RunFrame();
        }

        // Runs the frames asked for until none is, at most 8.
        public void Settle()
        {
            Frame();
            for (int i = 0; i < 8 && _scheduler.Run(); i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }
        }

        public void Key(Key key)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
        }

        public void ScrollAcross(float offset) => _scroll!.ScrollTo(new Vector2(offset, 0));

        // The path has that many keys and ends at the key.
        public void CheckPath(int count, int last)
        {
            IReadOnlyList<int> path = _path.Peek();
            if (path.Count != count || path[^1] != last)
            {
                throw new InvalidOperationException($"The path is {string.Join(' ', path)}, not {count} keys ending at {last}.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private IReadOnlySignal<IReadOnlyList<int>> ChildrenOf(int k) =>
            k < Roots ? _children[k]
            : k is >= 1_000 and < 1_000 + (Roots * Children) ? _children[Roots + k - 1_000]
            : NoChildren;

        private Element MakeRow(TreeRowLook<int> look)
        {
            _made++;
            IReadOnlySignal<bool> selected = look.IsSelected;
            Element row = Box()
                .Height(RowHeight)
                .Background(Computed.Create(() => new Paint(selected.Get() ? Color.FromRgb(0x3F4A66) : Color.FromRgb(0x2B3245))))
                .Focused(new PaintStyle { Background = Color.FromRgb(0x4F5A76) });
            _rows[look.Item.Get()] = row.Node;
            return row;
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

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
