using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a split view (row B3, design §13.1, "The container group", "What to measure" 5, and round 3's decision 3), in a window
// with text and no GPU, its frames run by the scene. A row of a pane is a text of a few words and eight 8 x 8 boxes, 10 nodes; the
// lines are 1 logical pixel wide.
//
// 1. The drag (round 3's decision 3): two panes of weight 1 with 500 rows each (5,000 nodes of rows each) in a window
//    of 1,200 x 800, the design PR's scene (10,008 nodes with the view's own, each pane's box and column, the line, and the band). The band is pressed, and each frame moves the pointer 2 logical pixels along a sweep of
//    200 and back, so that each frame gives the panes new widths. The frame is timed in four stages: the input (the pointer's move,
//    which writes the two weights), the layout pass, the watchers after it (the bands placed), and the rest of the frame (the
//    window's list built; the target draws nothing). Its bytes over 1,000 frames, and the layouts the algorithm runs in a frame, in
//    all and on the texts, the rows, and the boxes of the rows.
// 2. The keys (what to measure 5): three panes in a window of 1,200 x 800, the first keeping 300 pixels and collapsing, the other two
//    of weight 1, each with 100 rows (3,000 nodes); the focus on the first splitter. The frame of the right and the left arrow in
//    turn, twenty of each, and the frame of Enter, which collapses the first pane and gives it back in turn. The same stages and
//    bytes.
// 3. A resize of the window (what to measure 5): the same three panes, the window 2 logical pixels wider each frame from 1,200 to
//    1,398; the same stages and bytes. The first pane keeps its 300 pixels, and the other two share the change.
//
// A width that comes back every other frame finds the layouts of the rows in the layout's cache: two widths in turn ran 1 layout of
// each row whose width changed, and new widths 3 (measured when the scene was written). So the drag, the arrows, and the resize
// give new widths, as a user's drag of a splitter or of the window's edge does.
internal static class SplitViewCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("splitview");
        using (var drag = new SplitScene(keepsPixels: false, rows: 500))
        {
            report.Number("drag_nodes", drag.ViewNodes);
            drag.Press();
            drag.Write(report, "drag", drag.DragStep);
            drag.Release();
        }

        using (var keys = new SplitScene(keepsPixels: true, rows: 100))
        {
            report.Number("keys_nodes", keys.ViewNodes);
            keys.FocusSplitter();
            keys.Write(report, "arrow", keys.Arrow);
            keys.Write(report, "enter", keys.Enter);
            keys.CheckEnters();
            keys.Write(report, "resize", keys.Resize);
            keys.CheckPixels();
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class SplitScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly SplitPane[] _panes;
        private readonly Element _view;
        private readonly HashSet<NodeHandle> _texts = [];
        private readonly HashSet<NodeHandle> _rows = [];
        private readonly HashSet<NodeHandle> _dots = [];
        private int _step;
        private int _layouts;
        private int _textLayouts;
        private int _rowLayouts;
        private int _dotLayouts;
        private int _enters;

        public SplitScene(bool keepsPixels, int rows)
        {
            _panes = keepsPixels
                ?
                [
                    new SplitPane(Signal.Create(300.0))
                    {
                        KeepsPixels = true,
                        Collapsible = true,
                        IsCollapsed = Signal.Create(false),
                        Name = "Pane 1",
                    },
                    new SplitPane(Signal.Create(1.0)) { Name = "Pane 2" },
                    new SplitPane(Signal.Create(1.0)) { Name = "Pane 3" },
                ]
                : [new SplitPane(Signal.Create(1.0)) { Name = "Pane 1" }, new SplitPane(Signal.Create(1.0)) { Name = "Pane 2" }];
            var items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, _panes.Length)]);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new HeldFrames(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                Element view = default;
                _scope = Scope.Create(() =>
                {
                    view = SplitView(
                            items,
                            static i => i,
                            i => _panes[i],
                            item => Content(item.Get(), rows, _texts, _rows, _dots),
                            new SplitViewOptions { Splitter = static _ => Box().Width(1).Background(Color.FromRgb(0x808080)) }
                        )
                        .WidthFraction(1)
                        .HeightFraction(1);
                    _tree.AppendChild(root, view.Node);
                });
                _view = view;
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            _tree.LayoutRunHook = node =>
            {
                _layouts++;
                _textLayouts += _texts.Contains(node) ? 1 : 0;
                _rowLayouts += _rows.Contains(node) ? 1 : 0;
                _dotLayouts += _dots.Contains(node) ? 1 : 0;
            };
        }

        // The nodes under the view's own node and the view's.
        public int ViewNodes => Count(_view.Node);

        // Times the stages of an input's frame over the samples, after 200 to warm up; then the bytes and the layouts of 1,000 frames.
        public void Write(Report report, string name, Action input)
        {
            for (int i = 0; i < 200; i++)
            {
                input();
                _frames.RunFrame();
            }

            var inputs = new double[Samples];
            var layouts = new double[Samples];
            var watchers = new double[Samples];
            var draws = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                input();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();

                // The frame tells the watchers only after a layout it runs itself, so the scene tells them here, as the frame would.
                _tree.TellWatchersAfterLayout();
                long told = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                inputs[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layouts[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                watchers[i] = Stopwatch.GetElapsedTime(laidOut, told).TotalMicroseconds;
                draws[i] = Stopwatch.GetElapsedTime(told, drawn).TotalMicroseconds;
            }

            report.Number(name + "_input_us_p50", Median(inputs));
            report.Number(name + "_layout_us_p50", Median(layouts));
            report.Number(name + "_layout_us_max", layouts.Max());
            report.Number(name + "_watchers_us_p50", Median(watchers));
            report.Number(name + "_draw_stage_us_p50", Median(draws));
            report.Number(name + "_draw_stage_us_max", draws.Max());
            (int layoutsBefore, int textsBefore, int rowsBefore, int dotsBefore) = (_layouts, _textLayouts, _rowLayouts, _dotLayouts);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                input();
                _frames.RunFrame();
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            report.Number(name + "_bytes_per_frame", (double)bytes / Frames);
            report.Number(name + "_layouts_per_frame", (double)(_layouts - layoutsBefore) / Frames);
            report.Number(name + "_text_layouts_per_frame", (double)(_textLayouts - textsBefore) / Frames);
            report.Number(name + "_row_layouts_per_frame", (double)(_rowLayouts - rowsBefore) / Frames);
            report.Number(name + "_dot_layouts_per_frame", (double)(_dotLayouts - dotsBefore) / Frames);
        }

        // Presses the first band at its center.
        public void Press()
        {
            Rect line = _frames.WindowBox(Line());
            Pointer(PointerInputKind.Down, (int)(line.X + (line.Width / 2)), 400, PointerButton.Left, PointerButtons.Left);
            _frames.RunFrame();
            if (_tree.MainWindow.Focus.Focused != Band())
            {
                throw new InvalidOperationException("The press did not focus the splitter.");
            }
        }

        public void Release()
        {
            Pointer(PointerInputKind.Up, 0, 400, PointerButton.Left, PointerButtons.None);
            _frames.RunFrame();
        }

        // One move of the drag: 2 logical pixels along a sweep of 200 from the press and back, so that each frame's widths differ
        // from the last frame's; checked to have moved the first pane's weight.
        public void DragStep()
        {
            _step++;
            int phase = _step % 200;
            int offset = (phase < 100 ? phase : 200 - phase) * 2;
            double before = _panes[0].Size.Get();
            Pointer(PointerInputKind.Move, 600 + offset, 400, PointerButton.None, PointerButtons.Left);
            if (_panes[0].Size.Get() == before)
            {
                throw new InvalidOperationException("The drag did not move the first pane.");
            }
        }

        public void FocusSplitter()
        {
            if (!_tree.MainWindow.Focus.Focus(Band()))
            {
                throw new InvalidOperationException("The splitter did not take the focus.");
            }

            _frames.RunFrame();
        }

        // Twenty right arrows, then twenty left ones, each moving the splitter 10 logical pixels, so that a frame's widths are mostly
        // new ones and not the two that the arrows in turn would give, which the layout's cache keeps.
        public void Arrow()
        {
            _step++;
            double before = _panes[0].Size.Get();
            Press(((_step / 20) & 1) == 0 ? Key.Right : Key.Left);
            if (_panes[0].Size.Get() == before)
            {
                throw new InvalidOperationException("The arrow did not move the splitter.");
            }
        }

        // Enter, which collapses the first pane and gives it back in turn.
        public void Enter()
        {
            bool before = _panes[0].IsCollapsed!.Get();
            Press(Key.Enter);
            if (_panes[0].IsCollapsed!.Get() == before)
            {
                throw new InvalidOperationException("Enter did not collapse the first pane or give it back.");
            }

            _enters++;
        }

        // Every Enter changed the collapse; an even count leaves the pane shown.
        public void CheckEnters()
        {
            if (_panes[0].IsCollapsed!.Get())
            {
                Press(Key.Enter);
                _frames.RunFrame();
            }

            if (_enters == 0)
            {
                throw new InvalidOperationException("No Enter ran.");
            }
        }

        // A new size of the window's root, which asks for a layout: 2 logical pixels wider each frame from 1,200 to 1,398 and back
        // to 1,200, so that each frame's width differs from the last frame's, as a drag of the window's edge gives.
        public void Resize()
        {
            _step++;
            Invalidation.NotifyWindowResized(_tree, _root, new Size(1200 + ((_step % 100) * 2), 800));
        }

        // The first pane keeps its pixels while the window's width changes.
        public void CheckPixels()
        {
            float width = _tree.GetRect(_tree.Nodes.GetRef(_view.Node).FirstChild).Width;
            if (MathF.Abs(width - (float)_panes[0].Size.Get()) > 0.01f)
            {
                throw new InvalidOperationException($"The first pane is {width} wide, not its {_panes[0].Size.Get()} pixels.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // A pane's content, whose rows, texts, and boxes are kept apart, so that the layouts of each kind are counted.
        private static Element Content(int pane, int rows, HashSet<NodeHandle> texts, HashSet<NodeHandle> rowNodes, HashSet<NodeHandle> dots)
        {
            var made = new Element[rows];
            for (int r = 0; r < rows; r++)
            {
                Element text = Elements.Text($"Pane {pane + 1} row {r} with some words to wrap");
                _ = texts.Add(text.Node);
                var children = new Element[9];
                children[0] = text;
                for (int d = 1; d < 9; d++)
                {
                    children[d] = Box().Width(8).Height(8).Background(Color.FromRgb(0x0078D4));
                    _ = dots.Add(children[d].Node);
                }

                made[r] = Row(children);
                _ = rowNodes.Add(made[r].Node);
            }

            return Column(made);
        }

        // The first line: the view's second child.
        private NodeHandle Line() => _tree.Nodes.GetRef(_tree.Nodes.GetRef(_view.Node).FirstChild).NextSibling;

        // The first band: the first child the view places itself.
        private NodeHandle Band()
        {
            for (NodeHandle child = _tree.Nodes.GetRef(_view.Node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (_tree.Nodes.GetRef(child).Layout.Style.Position == Position.Absolute)
                {
                    return child;
                }
            }

            throw new InvalidOperationException("The view has no splitter.");
        }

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

        private void Press(Key key)
        {
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _ = _input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
        }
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
