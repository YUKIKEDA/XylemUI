using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a dock (row DK3, design §13.1, "ドッキング"), in a window with text and no GPU, its frames run by the scene. The dock is
// Fluent.Dock in the light theme. A row of a panel's content is a text of a few words and eight 8 x 8 boxes, 10 nodes.
//
// 1. The layout: 20 panels in 16 groups, split in two four times, left and right and top and bottom in turn, each panel's content 100
//    nodes, in a window of 1,600 x 1,000. The first frame, which makes the dock; then the layout pass of a window 2 logical pixels
//    wider each frame from 1,600 to 1,798, and the whole frame of it with its bytes.
// 2. The drag of the line between two groups side by side, each with a small panel and a selected panel of 1,000 or of 10,000 nodes, in
//    a window of 1,200 x 800: each frame moves the pointer 2 logical pixels along a sweep of 200 and back.
// 3. The move of a selected panel of that size from its group to the other ("there") and back, the two groups as wide as each other, and
//    the left one 200 wider: the write of the layout, the layout pass, and the rest of the frame. The two ways are apart, since each
//    shows another panel, which had no layout while it was hidden: "there" the small one of the left group, "back" the large one of
//    the right group.
internal static class DockCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Sweep = 200;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("dock");
        using (var many = new DockScene(Many(), 10, new Size(1600, 1000)))
        {
            report.Number("many_first_frame_us", many.FirstFrame);
            report.Number("many_nodes", many.Nodes);
            many.Write(report, "many_resize", many.Resize, Frames, 2 * Sweep);
        }

        foreach (int rows in new[] { 100, 1_000 })
        {
            string name = $"n{rows * 10}";
            using var two = new DockScene(Two(), rows, new Size(1200, 800));
            report.Number(name + "_nodes", two.Nodes);
            two.WriteMoves(report, name + "_move_even");
            two.Press();
            two.Write(report, name + "_drag", two.DragStep, Frames, 2 * Sweep);
            two.Release();
            two.WriteMoves(report, name + "_move_uneven");
        }

        return 0;
    }

    // 16 groups of a tree four splits deep, 4 of them with a second panel.
    private static Func<DockLayout, DockLayout> Many() =>
        static layout =>
        {
            layout = layout.Open("p0");
            int made = 1;
            for (int depth = 0; depth < 4; depth++)
            {
                DockSide side = (depth & 1) == 0 ? DockSide.Right : DockSide.Bottom;
                int groups = made;
                for (int i = 0; i < groups; i++)
                {
                    layout = layout.Open($"p{made++}", DockTarget.Split($"p{i}", side));
                }
            }

            for (int i = 0; i < 4; i++)
            {
                layout = layout.Open($"p{made++}", DockTarget.Tabs($"p{i}"));
            }

            return layout;
        };

    // Two groups, each with a small panel ("s1", "s2") that keeps it while the large one is in the other.
    private static Func<DockLayout, DockLayout> Two() =>
        static layout =>
            layout
                .Open("s1")
                .Open("s2", DockTarget.Split("s1", DockSide.Right))
                .Open("other", DockTarget.Tabs("s2"))
                .Open("moved", DockTarget.Tabs("s1"));

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class DockScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly Size _size;
        private readonly Signal<DockLayout> _layout;
        private readonly Dictionary<string, NodeHandle> _contents = [];
        private readonly HashSet<NodeHandle> _texts = [];
        private readonly HashSet<NodeHandle> _rows = [];
        private DockLayout? _pressed;
        private int _step;
        private int _layouts;
        private int _textLayouts;
        private int _rowLayouts;
        private bool _moved;

        public DockScene(Func<DockLayout, DockLayout> shape, int rows, Size size)
        {
            _size = size;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new HeldFrames(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            _layout = Signal.Create(
                shape(DockLayout.Create(id => new DockPanel(Signal.Create(id), () => Content(id, id.StartsWith('s') ? 1 : rows))))
            );
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            UiTree.Current = _tree;
            long start;
            try
            {
                start = Stopwatch.GetTimestamp();
                _scope = Scope.Create(() =>
                {
                    Func<Element> dock = () => Fluent.Dock(_layout).WidthFraction(1).HeightFraction(1);
                    Func<Element> themed = () => FluentTheme.Current.Provide(theme, dock);
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), themed).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(size, 1);
            _frames.RunFrame();
            FirstFrame = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            _frames.RunFrame();
            _tree.LayoutRunHook = node =>
            {
                _layouts++;
                _textLayouts += _texts.Contains(node) ? 1 : 0;
                _rowLayouts += _rows.Contains(node) ? 1 : 0;
            };
        }

        // The microseconds of making the dock and of its first frame.
        public double FirstFrame { get; }

        public int Nodes => Count(_root);

        // Times the stages of an input's frame over the samples, after a warm-up; then the bytes and the layouts of a number of frames.
        // The warm-up of a sweep is two of them: a text keeps its lines at the last four widths, and each of the four grows when it
        // first meets a width that gives the text more lines. From the third sweep on, the drag allocates nothing.
        // Between two of the frames, undo is another input with its frame, neither timed nor counted.
        public void Write(Report report, string name, Action input, int frames, int warmUp = 40, Action? undo = null)
        {
            for (int i = 0; i < warmUp; i++)
            {
                input();
                _frames.RunFrame();
                Undo(undo);
            }

            var inputs = new double[Samples];
            var layouts = new double[Samples];
            var draws = new double[Samples];
            var wholes = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                input();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();

                // The frame tells the watchers only after a layout it runs itself, so the scene tells them here, as the frame would.
                _tree.TellWatchersAfterLayout();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                inputs[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layouts[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draws[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
                wholes[i] = Stopwatch.GetElapsedTime(start, drawn).TotalMicroseconds;
                Undo(undo);
            }

            report.Number(name + "_input_us_p50", Median(inputs));
            report.Number(name + "_layout_us_p50", Median(layouts));
            report.Number(name + "_draw_stage_us_p50", Median(draws));
            report.Number(name + "_frame_us_p50", Median(wholes));
            report.Number(name + "_frame_us_max", wholes.Max());
            long allocated = 0;
            (int Layouts, int Texts, int Rows) counted = default;
            for (int i = 0; i < frames; i++)
            {
                (int layoutsBefore, int textsBefore, int rowsBefore) = (_layouts, _textLayouts, _rowLayouts);
                long before = GC.GetAllocatedBytesForCurrentThread();
                input();
                _frames.RunFrame();
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                counted.Layouts += _layouts - layoutsBefore;
                counted.Texts += _textLayouts - textsBefore;
                counted.Rows += _rowLayouts - rowsBefore;
                Undo(undo);
            }

            report.Number(name + "_bytes_per_frame", (double)allocated / frames);
            report.Number(name + "_layouts_per_frame", (double)counted.Layouts / frames);
            report.Number(name + "_text_layouts_per_frame", (double)counted.Texts / frames);
            report.Number(name + "_row_layouts_per_frame", (double)counted.Rows / frames);
        }

        // Writes the two ways of the move apart. The large panel is in the left group before and after.
        public void WriteMoves(Report report, string name)
        {
            Write(report, name + "_there", Move, 100, undo: Move);
            Move();
            _frames.RunFrame();
            Write(report, name + "_back", Move, 100, undo: Move);
            Move();
            _frames.RunFrame();
        }

        public void Resize()
        {
            _step++;
            Invalidation.NotifyWindowResized(_tree, _root, new Size(_size.Width + ((_step % 100) * 2), _size.Height));
        }

        // The large panel goes to the other group and back; checked to have gone.
        public void Move()
        {
            _moved = !_moved;
            DockLayout before = _layout.Get();
            _layout.Set(before.Move("moved", DockTarget.Tabs(_moved ? "s2" : "s1")));
            if (_layout.Get().Equals(before))
            {
                throw new InvalidOperationException("The panel did not move.");
            }
        }

        // Presses the line between the two groups, which are as wide as each other.
        public void Press()
        {
            if (_moved)
            {
                Move();
                _frames.RunFrame();
            }

            _pressed = _layout.Get();
            _step = 0;
            Pointer(PointerInputKind.Move, 600, 400, PointerButton.None, PointerButtons.None);
            Pointer(PointerInputKind.Down, 600, 400, PointerButton.Left, PointerButtons.Left);
            _frames.RunFrame();
            float before = Width();
            DragStep();
            _frames.RunFrame();
            if (Width() == before)
            {
                throw new InvalidOperationException("The drag did not move the line.");
            }
        }

        // One move of the drag: 2 logical pixels along a sweep of 200 from the press and back.
        public void DragStep()
        {
            _step++;
            int phase = _step % Sweep;
            Pointer(PointerInputKind.Move, 600 + ((phase < 100 ? phase : 200 - phase) * 2), 400, PointerButton.None, PointerButtons.Left);
        }

        // Releases the line 100 right of its first place, which makes the left group 200 wider than the right one.
        public void Release()
        {
            Pointer(PointerInputKind.Move, 700, 400, PointerButton.None, PointerButtons.Left);
            Pointer(PointerInputKind.Up, 700, 400, PointerButton.Left, PointerButtons.None);
            _frames.RunFrame();
            if (_layout.Get().Equals(_pressed))
            {
                throw new InvalidOperationException("The release did not write the sizes.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Undo(Action? undo)
        {
            if (undo is not null)
            {
                undo();
                _frames.RunFrame();
            }
        }

        private Element Content(string id, int rows)
        {
            var made = new Element[rows];
            for (int r = 0; r < rows; r++)
            {
                var children = new Element[9];
                children[0] = Elements.Text($"{id} row {r} with some words to wrap");
                for (int d = 1; d < 9; d++)
                {
                    children[d] = Box().Width(8).Height(8).Background(Color.FromRgb(0x0078D4));
                }

                made[r] = Row(children);
                _ = _texts.Add(children[0].Node);
                _ = _rows.Add(made[r].Node);
            }

            Element column = Column(made);
            _contents[id] = column.Node;
            return column;
        }

        private float Width() => _tree.GetRect(_contents["moved"]).Width;

        private int Count(NodeHandle node)
        {
            int count = 1;
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                count += Count(child);
            }

            return count;
        }

        private void Pointer(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons) =>
            _input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
    }

    // The scene runs each frame itself.
    private sealed class HeldFrames : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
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
