using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a property grid (row B4, design §13.1, "PropertyGrid", and "What the implementation PRs measure": the time of one
// keystroke in the search field, measured in the 11th implementation PR; its scroll is the list box's virtualized path, which the
// listbox scene measures), with no window and no GPU: 1,000 items in 10 categories of 100, each named "Setting n" and described
// "Changes the value of setting n", whose editor is a focusable box 120 x 24, in a grid of 400 x 600 with its search field, above a
// search field of its own, in a window of 400 x 680 with text. The clock is the scene's own and moves 16 ms a frame.
//
// Each measured step is timed in three stages: the input (the text or the key handled, with the search field's text written and
// the grid's filter run), the materialization and layout (the rows made for the range and the layout passes, as RunFrame runs them),
// and the rest of the frame (RunFrame, which then finds no layout to do, and builds the display list). The bytes are those of the
// whole step on the thread.
//
//   1. type_keep: with "se" in the field, "t" typed and Backspace by turns: "set" and "se" both keep the 1,000 items, so the grid
//      compares each item and splices nothing; the field writes its text. field_keep: the same in a search field of its own below
//      the grid, which no grid reads: what the field costs alone, so that the difference is the grid's.
//   2. type_filter: with "set " in the field, "5" typed and Backspace by turns: "set 5" keeps the 111 items whose number starts with
//      5 (5, 50 to 59, and 500 to 599) and the categories they are in, and "set " brings the 1,000 back: the splices of the shown
//      list and the rows they make.
//   3. scroll: the list's position set 3 px a frame from 0 to 540 and back, which makes rows and drops them; row_bytes is the
//      median, over the steps that make rows, of their bytes for each row made.
//   4. tab: Tab from the first editor, 200 steps forward and back, each to the next editor in the items' order, which makes the rows
//      past the ones made as it goes.
internal static class PropertyGridCost
{
    private const int Items = 1_000;
    private const int Categories = 10;
    private const int Steps = 1_000;
    private const int Warm = 200;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("propertygrid");
        using var scene = new GridScene();
        report.Number("items", Items);
        report.Number("categories", Categories);

        // The rows each query leaves: the items and a header before each run of a category. "set 5" keeps 5 and 50 to 59 of
        // Category 0 and 500 to 599 of Category 5.
        Typing(report, scene, scene.SearchField, "se", "t", "type_keep", Items + Categories, Items + Categories);
        Typing(report, scene, scene.PlainField, "se", "t", "field_keep", Items + Categories, Items + Categories);
        Typing(report, scene, scene.SearchField, "set ", "5", "type_filter", 111 + 2, Items + Categories);
        Scroll(report, scene);
        Tabs(report, scene);
        return 0;
    }

    // Types a letter and Backspace by turns after a start, and checks the rows each leaves: the items shown and their categories'
    // headers.
    private static void Typing(Report report, GridScene scene, NodeHandle field, string start, string letter, string name, int typed, int erased)
    {
        scene.ClearSearch();
        scene.Focus(field);
        foreach (char c in start)
        {
            scene.Type(c.ToString());
        }

        scene.Settle();
        var timed = new Tally(Steps);
        int checkedTyped = -1;
        int checkedErased = -1;
        for (int i = -Warm; timed.Count < Steps; i++)
        {
            bool type = (i & 1) == 0;
            Stage stage = scene.Step(() =>
            {
                if (type)
                {
                    scene.Type(letter);
                }
                else
                {
                    scene.Key(Key.Back);
                }
            });
            if (i >= 0)
            {
                timed.Add(stage);
            }

            if (type)
            {
                checkedTyped = scene.Rows;
            }
            else
            {
                checkedErased = scene.Rows;
            }
        }

        if (checkedTyped != typed || checkedErased != erased)
        {
            throw new InvalidOperationException($"{name}: {checkedTyped} and {checkedErased} rows, not {typed} and {erased}.");
        }

        timed.Write(report, name);
        report.Number(name + "_rows_made", scene.TakeMade());
    }

    // The list's position 3 px a frame from 0 to 540 and back, with every item shown.
    private static void Scroll(Report report, GridScene scene)
    {
        scene.ClearSearch();
        scene.Settle();
        _ = scene.TakeMade();
        var timed = new Tally(Steps);
        var perRow = new List<double>();
        float last = 0;
        for (int i = -Warm; timed.Count < Steps; i++)
        {
            int t = (i + Warm) % 360;
            float at = (t < 180 ? t : 360 - t) * 3;
            Stage stage = scene.Step(() => scene.ScrollTo(at));
            if (i >= 0)
            {
                timed.Add(stage);
                if (stage.Made > 0)
                {
                    perRow.Add((double)stage.Bytes / stage.Made);
                }
            }

            last = at;
        }

        if (scene.Offset != last)
        {
            throw new InvalidOperationException($"scroll: the list is at {scene.Offset}, not {last}.");
        }

        timed.Write(report, "scroll");
        report.Number("scroll_rows_made", scene.TakeMade());
        perRow.Sort();
        report.Number("row_bytes_p50", perRow.Count == 0 ? 0 : perRow[perRow.Count / 2]);
    }

    // Tab and Shift+Tab from the first editor, 200 each way by turns of 200, each step to the next or previous editor.
    private static void Tabs(Report report, GridScene scene)
    {
        scene.ScrollTo(0);
        scene.Settle();
        var timed = new Tally(Steps);
        int moved = 0;
        for (int i = -Warm; timed.Count < Steps; i++)
        {
            if ((i + Warm) % 400 == 0)
            {
                scene.Focus(scene.Editor(0));
                scene.ScrollTo(0);
                scene.Settle();
            }

            bool back = (i + Warm) % 400 >= 200;
            int before = scene.FocusedItem;
            Stage stage = scene.Step(() => scene.Key(Key.Tab, back ? KeyModifiers.Shift : KeyModifiers.None));
            int after = scene.FocusedItem;
            if (after == before + (back ? -1 : 1))
            {
                moved++;
            }

            if (i >= 0)
            {
                timed.Add(stage);
            }
        }

        // A turn starts at the first editor, from which Shift+Tab's last step goes to the search field: one step of each 400 moves
        // to no editor.
        int expected = (Steps + Warm) - ((Steps + Warm) / 400);
        if (moved < expected)
        {
            throw new InvalidOperationException($"tab: {moved} steps moved to the next editor, not {expected}.");
        }

        timed.Write(report, "tab");
        report.Number("tab_rows_made", scene.TakeMade());
    }

    // The stages of one step: microseconds of each, the bytes of the whole step.
    private readonly record struct Stage(double Input, double Layout, double Frame, long Bytes, int Made);

    // The stages of the measured steps.
    private sealed class Tally(int capacity)
    {
        private readonly double[] _input = new double[capacity];
        private readonly double[] _layout = new double[capacity];
        private readonly double[] _frame = new double[capacity];
        private readonly double[] _total = new double[capacity];
        private readonly long[] _bytes = new long[capacity];

        public int Count { get; private set; }

        public void Add(Stage stage)
        {
            _input[Count] = stage.Input;
            _layout[Count] = stage.Layout;
            _frame[Count] = stage.Frame;
            _total[Count] = stage.Input + stage.Layout + stage.Frame;
            _bytes[Count] = stage.Bytes;
            Count++;
        }

        public void Write(Report report, string name)
        {
            report.Number(name + "_steps", Count);
            report.Number(name + "_input_us_p50", Percentile(_input, 0.5));
            report.Number(name + "_layout_us_p50", Percentile(_layout, 0.5));
            report.Number(name + "_frame_us_p50", Percentile(_frame, 0.5));
            report.Number(name + "_total_us_p50", Percentile(_total, 0.5));
            report.Number(name + "_total_us_p99", Percentile(_total, 0.99));
            report.Number(name + "_total_us_max", Percentile(_total, 1));
            long[] bytes = _bytes[..Count];
            Array.Sort(bytes);
            report.Number(name + "_bytes_p50", bytes[Count / 2]);
            report.Number(name + "_bytes_max", bytes[^1]);
            report.Number(name + "_steps_with_bytes", bytes.Count(b => b > 0));
        }

        private double Percentile(double[] values, double p)
        {
            double[] sorted = values[..Count];
            Array.Sort(sorted);
            return sorted[Math.Min(Count - 1, (int)(Count * p))];
        }
    }

    // The window with the grid, its input, and its clock.
    private sealed class GridScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly HeldFrames _scheduler = new();
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;

        // The editor made last for each item: a row dropped and made again makes its editor again.
        private readonly Element[] _editors = new Element[Items];
        private Element _grid;
        private Element _plain;
        private int _made;

        public GridScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, _scheduler, default, time: _time);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            PropertyItem[] items =
            [
                .. Enumerable
                    .Range(0, Items)
                    .Select(i => new PropertyItem($"Setting {i}", $"Category {i / (Items / Categories)}", () => MakeEditor(i))
                    {
                        Description = $"Changes the value of setting {i}",
                    }),
            ];
            IReadOnlySignal<IReadOnlyList<PropertyItem>> list = Signal.Create<IReadOnlyList<PropertyItem>>(items);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                Element View()
                {
                    _grid = PropertyGrid(list, static p => p.Name).Width(400).Height(600);
                    _plain = SearchField(Signal.Create(string.Empty)).Width(400);
                    return Column(_grid, _plain);
                }

                _scope = Scope.Create(() => _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), View).Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(400, 680), 1);
            Settle();
            SearchField = FindSearchField(_grid.Node);
            PlainField = FindSearchField(_plain.Node);
        }

        public NodeHandle SearchField { get; }

        // The search field of its own below the grid.
        public NodeHandle PlainField { get; }

        // The list: the grid's last child.
        public NodeHandle List
        {
            get
            {
                NodeHandle last = default;
                for (NodeHandle at = _tree.Nodes.GetRef(_grid.Node).FirstChild; !at.IsNone; at = _tree.Nodes.GetRef(at).NextSibling)
                {
                    last = at;
                }

                return last;
            }
        }

        // The list's rows, the items' and the headers'.
        public int Rows => _tree.VirtualHostOf(List)!.Count;

        public float Offset => _tree.ScrollStateOf(List)!.Offset.Get().Y;

        // The item whose editor has the focus, or -1.
        public int FocusedItem
        {
            get
            {
                NodeHandle focused = _tree.MainWindow.Focus.Focused;
                for (int i = 0; i < Items; i++)
                {
                    if (!_editors[i].IsNone && _editors[i].Node == focused)
                    {
                        return i;
                    }
                }

                return -1;
            }
        }

        public NodeHandle Editor(int item) =>
            !_editors[item].IsNone && _tree.Nodes.IsAlive(_editors[item].Node)
                ? _editors[item].Node
                : throw new InvalidOperationException($"No editor of item {item} is made.");

        public int TakeMade()
        {
            int made = _made;
            _made = 0;
            return made;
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

        // Runs the frames asked for until none is, at most 8.
        public void Settle()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _scheduler.Drop();
            _frames.RunFrame();
            for (int i = 0; i < 8 && _scheduler.Run(); i++)
            {
                _time.Advance(TimeSpan.FromMilliseconds(16));
            }
        }

        public void Focus(NodeHandle node)
        {
            if (!_tree.MainWindow.Focus.Focus(node))
            {
                throw new InvalidOperationException("The node takes no focus.");
            }

            Settle();
        }

        // Clears both search fields with Escape, their clear key.
        public void ClearSearch()
        {
            foreach (NodeHandle field in (NodeHandle[])[SearchField, PlainField])
            {
                Focus(field);
                Key(XylemUI.Key.Escape);
                Settle();
            }
        }

        public void Type(string text) => _ = _input.Handle(new TextInput(text, TimeSpan.Zero));

        public void Key(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
        }

        public void ScrollTo(float offset) => _tree.ScrollStateOf(List)!.ScrollTo(new Vector2(0, offset));

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private Element MakeEditor(int item)
        {
            _made++;
            Element editor = Box().Width(120).Height(24).Focusable();
            _editors[item] = editor;
            return editor;
        }

        // The search field: the node under the grid that is a search box.
        private NodeHandle FindSearchField(NodeHandle node)
        {
            if (_tree.PartAccessibilityOf(node) is { Role: SemanticsRole.SearchBox })
            {
                return node;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (FindSearchField(child) is { IsNone: false } found)
                {
                    return found;
                }
            }

            return default;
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

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
