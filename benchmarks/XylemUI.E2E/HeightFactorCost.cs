using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a box that opens by its height factor on every frame (row L14, design §3.2, "高さの倍率"): a settings screen of 30
// sections in a column, each a header text and a body that clips a column of 10 rows (a text and 8 boxes of 8 x 8), about 3,100
// nodes, in a window of 1,200 x 800 with text and no GPU, as row B3's design measured it (docs/benchmarks/b3-design.md). Section 15's
// body opens: the factor goes 1/30 .. 29/30 and back, one step a frame. Variant `factor` sets the factor through a signal bound with
// NodeProperties.HeightFactor; variant `height` writes the body's Height (t times the content's height) through SetStyle, row B3's
// form B, which main runs too. A frame is timed in three stages: the input (the signal's set and its effect, or the style's write),
// the layout pass, and the rest of the frame (the draw stage); with the median and the largest of each. Over 1,000 frames it counts
// the bytes and the layouts the algorithm runs, and each frame checks that the body's height is t times the content's.
internal static class HeightFactorCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    public static int Run(string variant)
    {
        if (variant is not ("factor" or "height"))
        {
            throw new ArgumentException($"The variant {variant} is not factor or height.", nameof(variant));
        }

        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("height-factor");
        report.Text("variant", variant);
        using var scene = new OpeningScene(variant == "factor");
        scene.Write(report);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class OpeningScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly bool _byFactor;
        private readonly Signal<float> _factor = Signal.Create(1f);
        private NodeHandle _body;
        private float _full;
        private int _step;
        private int _layouts;
        private int _wrong;

        public OpeningScene(bool byFactor)
        {
            _byFactor = byFactor;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var sections = new Element[30];
                    for (int s = 0; s < 30; s++)
                    {
                        var rows = new Element[10];
                        for (int r = 0; r < 10; r++)
                        {
                            var cells = new Element[9];
                            cells[0] = Elements.Text($"Setting {s}.{r}");
                            for (int c = 1; c < 9; c++)
                            {
                                cells[c] = Box().Width(8).Height(8).Background(Color.FromRgb(0x3F4A66));
                            }

                            rows[r] = Row(cells);
                        }

                        Element body = Box(Column(rows)).Overflow(Overflow.Clip, Overflow.Clip);
                        if (s == 15)
                        {
                            _body = body.Node;
                            if (byFactor)
                            {
                                _ = body.Bind(NodeProperties.HeightFactor, _factor);
                            }
                        }

                        sections[s] = Column(Elements.Text($"Section {s}"), body);
                    }

                    _tree.AppendChild(root, Column(sections).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            _full = _tree.GetRect(_tree.Nodes.GetRef(_body).FirstChild).Height;
            _tree.LayoutRunHook = _ => _layouts++;
        }

        // Times the input, the layout pass, and the frame after it over the samples; then the bytes and the layouts of 1,000 frames.
        public void Write(Report report)
        {
            report.Number("nodes", Count(_root));
            report.Number("body_content_height", _full);
            for (int i = 0; i < 200; i++)
            {
                Frame();
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                float t = Open();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                input[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
                Check(t);
            }

            report.Number("open_input_us_p50", Median(input));
            report.Number("open_input_us_max", input.Max());
            report.Number("open_layout_us_p50", Median(layout));
            report.Number("open_layout_us_max", layout.Max());
            report.Number("open_frame_us_p50", Median(draw));
            report.Number("open_frame_us_max", draw.Max());
            int layouts = _layouts;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                float t = Open();
                _frames.RunFrame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                Check(t);
            }

            report.Number("open_bytes", bytes);
            report.Number("open_bytes_per_frame", (double)bytes / Frames);
            report.Number("open_layouts_per_frame", (double)(_layouts - layouts) / Frames);
            if (_wrong > 0)
            {
                throw new InvalidOperationException($"In {_wrong} frames the body's height was not the factor times {_full}.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // One frame of the opening: t goes 1/30 .. 29/30 and back to 1/30.
        private float Open()
        {
            _step++;
            float t = ((_step % 29) + 1) / 30f;
            if (_byFactor)
            {
                _factor.Set(t);
            }
            else
            {
                _tree.SetStyle(_body, _tree.Nodes.GetRef(_body).Layout.Style with { Height = Length.Px(t * _full) });
            }

            return t;
        }

        private void Frame() => Check(OpenAndRun());

        private float OpenAndRun()
        {
            float t = Open();
            _frames.RunFrame();
            return t;
        }

        // Counts a frame whose body is not t times the content high.
        private void Check(float t)
        {
            if (_tree.GetRect(_body).Height != t * _full)
            {
                _wrong++;
            }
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
