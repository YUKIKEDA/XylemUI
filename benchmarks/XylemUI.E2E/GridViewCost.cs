using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a grid view (row B4's twelfth implementation PR, design §13.1, "GridView", "測ること"; PR #1505's proposal 12): the
// scene tilegrid with its VirtualFor replaced by an extended GridView, with no window and no GPU. The grid has the 10,000 tiles of
// tilegrid, 4 a line, 100 along, with 4 between the lines and between the tiles of a line, in a box 600 high with a padding of 20 at its
// right (the grid's own room beside its lines, where a band starts), in a window of 420 × 620. A tile is a box whose background follows
// its selection and its focus. A second grid has the same items in groups of 10 (two full lines, then a short line of 2), each under
// a header 40 high that stays at the viewport's start. The clock is the scene's own and moves 16 ms a frame.
//
// Each measured step is timed in three stages, as in the listbox scene: the input (the key's down and up, or the pointer's move), the
// materialization and layout (the rows made for the range and the layout passes, as RunFrame runs them), and the rest of the frame
// (RunFrame, which then finds no layout to do, and builds the display list, with any frame the step asked for after it). The bytes are
// those of the whole step on the thread. A step that makes rows, because the range moved, is counted apart from one that makes none.
//
//   1. Right from Home (along a line), a run of 40 (ten lines): the first steps move inside the rows made, the later ones scroll the
//      grid a line when they wrap to a line past the viewport and make that line's tiles (right, right_making).
//   2. Down from Home (across the lines), a run of 40: the first steps move inside the rows made, the later ones scroll the grid a line
//      and make a line of tiles (down, down_making). Shift+Down runs the same way (shift_down, shift_down_making).
//   3. PageDown from Home, a run of 20: each step moves by the lines the viewport shows; a step that stays inside the rows made makes
//      none (page_down), and one that scrolls makes the lines it brings (page_down_making).
//   4. Down in the grid in groups, a run of 40 from Home: it crosses a header every three steps, through the groups' short lines
//      (group_down, group_down_making).
//   5. The band from the room beside the lines at the first line: moves between two points inside the viewport, over the fourth and
//      the fifth line at the second and the third place (band_move).
internal static class GridViewCost
{
    private const int Items = 10_000;
    private const int Steps = 300;
    private const int Warm = 40;
    private const int Run40 = 40;
    private const int PageRun = 20;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("tilegrid-gridview");
        report.Number("items", Items);
        using (var scene = new GridScene(groups: 0))
        {
            Runs(report, scene, "right", Key.Right, KeyModifiers.None, Run40, 40);
            Runs(report, scene, "down", Key.Down, KeyModifiers.None, Run40, 160);
            Runs(report, scene, "shift_down", Key.Down, KeyModifiers.Shift, Run40, 160);
            Runs(report, scene, "page_down", Key.PageDown, KeyModifiers.None, PageRun, -1);
            Band(report, scene);
        }

        using (var scene = new GridScene(groups: 10))
        {
            // A run of 40 Downs from item 0 in groups of 10: each group takes three steps (items 0, 4, and 8 of the group), so the run
            // ends in group 13 at its second line: item 134.
            Runs(report, scene, "group_down", Key.Down, KeyModifiers.None, Run40, 134);
        }

        return 0;
    }

    // Runs of a key from Home, the first steps not measured; the item the last run ends on is checked (-1: not checked).
    private static void Runs(Report report, GridScene scene, string name, Key key, KeyModifiers modifiers, int length, int end)
    {
        var steps = new Tally(Steps);
        int run = 0;
        for (int i = -Warm; steps.Inside.Count < Steps || steps.Made.Count < Steps; i++)
        {
            if (run == 0)
            {
                scene.Key(Key.Home, KeyModifiers.None);
                scene.Settle();
            }

            Stage stage = scene.Step(() => scene.Key(key, modifiers));
            run = (run + 1) % length;
            if (i >= 0)
            {
                steps.Add(stage);
            }

            // A key whose steps never make rows, or always do, fills one tally only.
            if (i > 20 * Steps && (steps.Inside.Count == 0 || steps.Made.Count == 0))
            {
                break;
            }
        }

        if (end >= 0 && run == 0)
        {
            scene.CheckFocus(end);
        }

        steps.Inside.Write(report, name);
        steps.Made.Write(report, name + "_making");
    }

    private static void Band(Report report, GridScene scene)
    {
        scene.Key(Key.Home, KeyModifiers.None);
        scene.Settle();

        // In the room beside the lines (x 400 to 420), left of the grid's scroll bar, which lies over the room's right 12.
        scene.Press(402, 10);
        scene.Move(150, 400);
        scene.Settle();
        var moves = new Tally(Steps);
        for (int i = -Warm; moves.Inside.Count < Steps; i++)
        {
            int y = (i & 1) == 0 ? 400 : 500;
            Stage stage = scene.Step(() => scene.Move(150, y));
            if (i >= 0)
            {
                moves.Add(stage);
            }
        }

        // From x 150 to 402 and y 10 to 400 the band meets the places 1 to 3 of lines 0 to 3 (tiles 97 across, lines 104 apart): 12
        // tiles; to y 500 it meets line 4 too.
        scene.Move(150, 400);
        scene.CheckBand(12);
        moves.Inside.Write(report, "band_move");
        report.Number("band_move_making_steps", moves.Made.Count);
        scene.Release(150, 400);
        scene.Settle();
    }

    // The times of a step's stages, its bytes, the rows it made, and the gen0 collections that ran in it.
    private readonly record struct Stage(double Input, double Layout, double Rest, long Bytes, int Made, int Collections);

    // The steps of one kind, split by whether they made rows.
    private sealed class Tally(int steps)
    {
        public Figures Inside { get; } = new(steps);

        public Figures Made { get; } = new(steps);

        public void Add(Stage stage) => (stage.Made > 0 ? Made : Inside).Add(stage);
    }

    // At most a number of steps: the medians of their stages and of their whole, their bytes, the rows they made, their gen0
    // collections, and the slowest step with none.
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
        private double _maxQuiet;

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
                _maxQuiet = Math.Max(_maxQuiet, _total[Count]);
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
            report.Number(name + "_bytes_per_step", Count == 0 ? 0 : (double)_bytes / Count);
            report.Number(name + "_bytes_max", _bytesMax);
            report.Number(name + "_rows_per_step", Count == 0 ? 0 : (double)_made / Count);
            report.Number(name + "_gen0", _collections);
            report.Number(name + "_us_max_no_gc", _maxQuiet);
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

    // The window with the grid, its input, and its clock.
    private sealed class GridScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree = new();
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly SelectionModel<int> _selection = new(SelectionMode.Extended);

        // The item of each tile, by its node's slot: a slot a dropped tile frees is taken by a tile made after it.
        private readonly Dictionary<int, int> _tileItems = [];
        private Element _box;
        private int _made;

        // groups: the items in a group, 0 for a grid with no groups.
        public GridScene(int groups)
        {
            int[] items = [.. Enumerable.Range(0, Items)];
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiTree.Current = _tree;
            try
            {
                // The English strings, which the grid's scroll bar reads for its name.
                _scope = Scope.Create(() => _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), View).Node));
            }
            finally
            {
                UiTree.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(420, 620), 1);
            Frame();
            _ = _tree.Focus.Focus(_box.Node);
            Settle();

            Element View()
            {
                var tiles = new TileLayout
                {
                    Columns = 4,
                    TileExtent = 100,
                    MainSpacing = 4,
                    CrossSpacing = 4,
                };
                var options = new ListBoxOptions<int, int> { RubberBandLook = static () => Box().Background(new Paint(Color.FromRgb(0x3366CC))) };
                Signal<IReadOnlyList<int>> list = Signal.Create<IReadOnlyList<int>>(items);
                _box = (
                    groups > 0
                        ? GridView(list, static i => i, _selection, MakeTile, i => i / groups, MakeHeader, tiles, options)
                        : GridView(list, static i => i, _selection, MakeTile, tiles, options)
                )
                    .Height(600)
                    .Padding(0, 0, 20, 0);
                return Column(_box);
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

        public void Key(Key key, KeyModifiers modifiers)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
        }

        public void Press(int x, int y)
        {
            Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.None, 0);
            Pointer(PointerInputKind.Down, x, y, PointerButton.Left, PointerButtons.Left, 1);
        }

        public void Move(int x, int y) => Pointer(PointerInputKind.Move, x, y, PointerButton.None, PointerButtons.Left, 0);

        public void Release(int x, int y) => Pointer(PointerInputKind.Up, x, y, PointerButton.Left, PointerButtons.None, 1);

        // The focus is on an item's tile.
        public void CheckFocus(int item)
        {
            NodeHandle focused = _tree.Focus.Focused;
            if (!_tileItems.TryGetValue(focused.Index, out int at) || at != item)
            {
                throw new InvalidOperationException($"The focus is not on item {item}'s tile.");
            }
        }

        // The band selects a number of tiles.
        public void CheckBand(int count)
        {
            if (_selection.Count != count)
            {
                throw new InvalidOperationException($"The band selects {_selection.Count} tiles, not {count}.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private void Pointer(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons, int clicks) =>
            _input.Handle(new PointerInput(kind, x, y, button, buttons, KeyModifiers.None, clicks, TimeSpan.Zero, PointerType.Mouse));

        private Element MakeTile(ListRowLook<int> look)
        {
            _made++;
            IReadOnlySignal<bool> selected = look.IsSelected;
            Element tile = Box()
                .Background(Computed.Create(() => new Paint(selected.Get() ? Color.FromRgb(0x3F4A66) : Color.FromRgb(0x2B3245))))
                .Focused(new PaintStyle { Background = Color.FromRgb(0x4F5A76) });
            _tileItems[tile.Node.Index] = look.Item.Get();
            return tile;
        }

        private Element MakeHeader(int group)
        {
            _made++;
            return Box().Height(40).Background(new Paint((group & 1) == 0 ? Color.FromRgb(0x1B2030) : Color.FromRgb(0x202638)));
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

        public void Present() { }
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
