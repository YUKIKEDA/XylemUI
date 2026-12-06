using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// Scratch scenes of row B3's design PR (Issue #1089): the three measurements the Grill's first round left to the design PR.
//   b3-tabs [paused|running]: 20 tabs of about 2,000 nodes, 19 hidden; each tab has 20 effects that read one clock signal.
//   b3-split: two panes of about 5,000 nodes in a row; a drag moves the weights of both every frame.
//   b3-expand [height|factor]: a settings screen of about 3,000 nodes; one section's body opens over 30 frames, by its height (B)
//     or by a scratch height factor in Core (C).
internal static class B3DesignCost
{
    private const int Samples = 61;
    private const int Frames = 1_000;

    public static int Run(string scene, string variant)
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report(scene + "-" + variant);
        using var s = new Scene();
        switch (scene)
        {
            case "b3-tabs":
                s.BuildTabs(report, variant == "paused");
                s.Write(report, "idle_", () => { }, Scene.CheckNothing);
                s.Write(report, "tick_", s.Tick, s.CheckTick);
                break;
            case "b3-split":
                s.BuildSplit(report, variant == "notext");
                s.Write(report, "drag_", s.Drag, s.CheckDrag);
                break;
            default:
                s.BuildExpand(report, variant == "factor");
                s.Write(report, "open_", s.Open, s.CheckOpen);
                break;
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class Scene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private readonly Signal<int> _clock = Signal.Create(0);
        private readonly List<ScopeHandle> _scopes = [];
        private ScopeHandle _scope;
        private NodeHandle _left;
        private NodeHandle _right;
        private NodeHandle _body;
        private bool _factor;
        private int _step;
        private int _effects;
        private int _expectedEffects;
        private int _layouts;
        private float _lastHeight;

        public Scene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default);
        }

        // 20 tabs in one column; each is a column of 100 rows of a text and 18 boxes (about 2,000 nodes) with 20 effects on the clock.
        public void BuildTabs(Report report, bool paused)
        {
            long heapBefore = Heap();
            long start = Stopwatch.GetTimestamp();
            Build(() =>
            {
                var tabs = new Element[20];
                for (int t = 0; t < 20; t++)
                {
                    Element tab = default!;
                    ScopeHandle scope = Scope.Create(() =>
                    {
                        var rows = new Element[100];
                        for (int r = 0; r < 100; r++)
                        {
                            var cells = new Element[19];
                            cells[0] = Elements.Text($"Tab {t} row {r}");
                            for (int c = 1; c < 19; c++)
                            {
                                cells[c] = Box().Width(8).Height(8).Background(Color.FromRgb(0x3F4A66));
                            }

                            rows[r] = Row(cells);
                        }

                        tab = Column(rows);
                        for (int e = 0; e < 20; e++)
                        {
                            _ = Effect.Create(() =>
                            {
                                _ = _clock.Get();
                                _effects++;
                            });
                        }
                    });
                    _scopes.Add(scope);
                    if (t > 0)
                    {
                        ref UiNode n = ref _tree.Nodes.GetRef(tab.Node);
                        _tree.SetStyle(tab.Node, n.Layout.Style with { Hidden = true });
                        if (paused)
                        {
                            Scope.Pause(scope);
                        }
                    }

                    tabs[t] = tab;
                }

                return Column(tabs);
            });
            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            report.Number("build_ms", Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            report.Number("nodes", Count(_root));
            report.Number("heap_bytes", Heap() - heapBefore);
            report.Number("working_set_bytes", Environment.WorkingSet);
            _expectedEffects = paused ? 20 : 400;
        }

        // Two panes of 500 rows of a text and 8 boxes (about 5,000 nodes each), with flex weights 1 and 1.
        public void BuildSplit(Report report, bool noText)
        {
            Build(() =>
            {
                Element Pane(string name)
                {
                    var rows = new Element[500];
                    for (int r = 0; r < 500; r++)
                    {
                        var cells = new Element[9];
                        cells[0] = noText ? Box().Width(200).Height(16) : Elements.Text($"{name} row {r} with some words to wrap");
                        for (int c = 1; c < 9; c++)
                        {
                            cells[c] = Box().Width(8).Height(8).Background(Color.FromRgb(0x3F4A66));
                        }

                        rows[r] = Row(cells);
                    }

                    return Column(rows).Overflow(Overflow.Clip, Overflow.Clip);
                }

                Element left = Pane("Left");
                Element right = Pane("Right");
                _left = left.Node;
                _right = right.Node;
                return Row(left, Box().Width(1).Background(Color.FromRgb(0x000000)), right);
            });
            Grow(_left, 1);
            Grow(_right, 1);
            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            report.Number("nodes", Count(_root));
            _tree.LayoutRunHook = _ => _layouts++;
        }

        // 30 sections of a header and a body of 10 rows of a text and 8 boxes (about 3,000 nodes); section 15's body opens.
        public void BuildExpand(Report report, bool factor)
        {
            _factor = factor;
            Build(() =>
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
                    }

                    sections[s] = Column(Elements.Text($"Section {s}"), body);
                }

                return Column(sections);
            });
            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
            report.Number("nodes", Count(_root));
            report.Number("body_height", _tree.Nodes.GetRef(_tree.Nodes.GetRef(_body).FirstChild).Layout.Rect.Height);
            _tree.LayoutRunHook = _ => _layouts++;
        }

        // One tick of the clock that the tabs' effects read.
        public void Tick()
        {
            _step++;
            _clock.Set(_step);
        }

        public static bool CheckNothing() => true;

        public bool CheckTick() => _effects == _expectedEffects;

        // One move of a drag: the left weight goes from 0.5 to 1.5 and back over 100 moves, the right one is 2 less it.
        public void Drag()
        {
            _step++;
            float w = 0.5f + (Math.Abs((_step % 200) - 100) / 100f);
            Grow(_left, w);
            Grow(_right, 2 - w);
        }

        private float _lastLeft;

        public bool CheckDrag()
        {
            float width = _tree.Nodes.GetRef(_left).Layout.Rect.Width;
            bool moved = width != _lastLeft;
            _lastLeft = width;
            return moved;
        }

        // One frame of the opening: t goes 1/30 .. 29/30 and back to 1/30.
        public void Open()
        {
            _step++;
            float t = ((_step % 29) + 1) / 30f;
            ref UiNode n = ref _tree.Nodes.GetRef(_body);
            float full = _tree.Nodes.GetRef(n.FirstChild).Layout.Rect.Height;
            LayoutStyle style = n.Layout.Style;
            _tree.SetStyle(_body, _factor ? style with { HeightFactor = t } : style with { Height = Length.Px(t * full) });
        }

        public bool CheckOpen()
        {
            float height = _tree.Nodes.GetRef(_body).Layout.Rect.Height;
            bool moved = height != _lastHeight;
            _lastHeight = height;
            return moved;
        }

        // Times the input, the layout pass, and the frame after it over the samples; then the bytes of 1,000 frames.
        public void Write(Report report, string prefix, Action input, Func<bool> check)
        {
            for (int i = 0; i < 200; i++)
            {
                _effects = 0;
                input();
                _frames.RunFrame();
            }

            var change = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            int failed = 0;
            for (int i = 0; i < Samples; i++)
            {
                _effects = 0;
                long start = Stopwatch.GetTimestamp();
                input();
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                change[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds;
                if (!check())
                {
                    failed++;
                }
            }

            report.Number(prefix + "input_us_p50", Median(change));
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            report.Number(prefix + "total_us_p50", Median([.. change.Select((c, i) => c + layout[i] + draw[i])]));
            report.Number(prefix + "failed_checks", failed);
            report.Number(prefix + "last_effects", _effects);
            int layouts = _layouts;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                _effects = 0;
                long before = GC.GetAllocatedBytesForCurrentThread();
                input();
                _frames.RunFrame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            report.Number(prefix + "bytes_per_1000_frames", bytes);
            report.Number(prefix + "layout_runs_per_frame", (double)(_layouts - layouts) / Frames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static long Heap()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return GC.GetTotalMemory(true);
        }

        private void Grow(NodeHandle node, float weight)
        {
            ref UiNode n = ref _tree.Nodes.GetRef(node);
            _tree.SetStyle(node, n.Layout.Style with { FlexGrow = weight, FlexBasis = Length.Px(0), MinWidth = Length.Px(0) });
        }

        private void Build(Func<Element> content)
        {
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(_root, content().Node));
            }
            finally
            {
                UiTree.Current = null;
            }
        }

        private int Count(NodeHandle node)
        {
            int count = 1;
            for (NodeHandle c = _tree.Nodes.GetRef(node).FirstChild; !c.IsNone; c = _tree.Nodes.GetRef(c).NextSibling)
            {
                count += Count(c);
            }

            return count;
        }
    }

    private sealed class NoTarget : IRenderTarget
    {
        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void Present() { }
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
