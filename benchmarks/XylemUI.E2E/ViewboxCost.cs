using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a viewbox that the window's resize scales (row B3, design §13.1, "Measures" 7): a viewbox that the window's width
// stretches, whose content is a row of 10 columns of 10 rows, each row a text of one word and 8 boxes of 8 x 8 (1,012 nodes under the
// viewbox's own node), in a window of 800 x 600 with text and no GPU. The content is wider than high, so that the window's width
// bounds the scale. A frame tells the tree of a new width, 800 and 820 in turn, and is timed in
// three stages: the input (the new size marked on the root), the layout pass (the viewbox scales its content again), and the rest of
// the frame (the draw stage); with the median and the largest of each. Over 1,000 such frames it counts the bytes, the layouts the
// algorithm runs, and the ones that ran on a node under the viewbox's own node, which the design says are none: the content keeps its
// last layout and only its scale changes.
internal static class ViewboxCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Rows = 100;
    private const int Columns = 10;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("viewbox");
        using var scene = new ViewboxScene();
        scene.Write(report);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class ViewboxScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly HashSet<NodeHandle> _content = [];
        private NodeHandle _inner;
        private int _step;
        private int _layouts;
        private int _contentLayouts;

        public ViewboxScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var columns = new Element[Columns];
                    for (int c = 0; c < Columns; c++)
                    {
                        var rows = new Element[Rows / Columns];
                        for (int i = 0; i < rows.Length; i++)
                        {
                            rows[i] = Row(Elements.Text($"Row{(c * rows.Length) + i + 1}"), Dot(), Dot(), Dot(), Dot(), Dot(), Dot(), Dot(), Dot());
                        }

                        columns[c] = Column(rows);
                    }

                    Element viewbox = Viewbox(Row(columns));
                    _inner = _tree.Nodes.GetRef(viewbox.Node).FirstChild;
                    _tree.AppendChild(root, viewbox.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            Collect(_inner);
            _tree.LayoutRunHook = node =>
            {
                _layouts++;
                if (_content.Contains(node))
                {
                    _contentLayouts++;
                }
            };
        }

        // Times the input, the layout pass, and the frame after it over the samples; then the bytes and the layouts of 1,000 frames,
        // which run their own passes.
        public void Write(Report report)
        {
            for (int i = 0; i < 200; i++)
            {
                Frame();
            }

            report.Number("content_nodes", _content.Count);
            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Resize();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                input[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
            }

            report.Number("resize_input_us_p50", Median(input));
            report.Number("resize_input_us_max", input.Max());
            report.Number("resize_layout_us_p50", Median(layout));
            report.Number("resize_layout_us_max", layout.Max());
            report.Number("resize_frame_us_p50", Median(draw));
            report.Number("resize_frame_us_max", draw.Max());
            int layouts = _layouts;
            int contentLayouts = _contentLayouts;
            float scaleBefore = Scale();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Frame();
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            float scaleAfter = Scale();
            report.Number("resize_bytes_per_frame", (double)bytes / Frames);
            report.Number("resize_bytes", bytes);
            report.Number("resize_layouts_per_frame", (double)(_layouts - layouts) / Frames);
            report.Number("resize_content_layouts", _contentLayouts - contentLayouts);
            report.Number("scale_first", scaleBefore);
            report.Number("scale_last", scaleAfter);

            // The window's width bounds the scale: the last frame's is the viewbox's width over the content's, and the next frame's
            // other width gives another.
            float expected = _tree.GetRect(_tree.Nodes.GetRef(_inner).Parent).Width / _tree.GetRect(_inner).Width;
            Frame();
            if (MathF.Abs(scaleAfter - expected) > 1e-4f || Scale() == scaleAfter)
            {
                throw new InvalidOperationException($"The viewbox's scale {scaleAfter} does not follow the window's width ({expected}).");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static Element Dot() => Box().Width(8).Height(8).Background(Color.FromRgb(0x0078D4));

        // The viewbox's horizontal scale, from its node's transform.
        private float Scale() => _tree.Nodes.GetRef(_inner).Visual?.Transform?.M11 ?? float.NaN;

        // The node between the viewbox and its content, and every node under it.
        private void Collect(NodeHandle node)
        {
            _ = _content.Add(node);
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                Collect(child);
            }
        }

        // A new size of the window's root, 800 or 820 wide in turn, which asks for a layout.
        private void Resize()
        {
            _step++;
            Invalidation.NotifyWindowResized(_tree, _root, new Size(800 + ((_step & 1) * 20), 600));
        }

        private void Frame()
        {
            Resize();
            _frames.RunFrame();
        }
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
