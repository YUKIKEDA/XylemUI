using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a part that reads its own size and changes its tree when the size crosses a threshold (row B5, design §13.1, "ナビゲーション
// の組", "測ること" 1 to 3; §3.4.1, "layout が出す値を Signal に書く時"), in a window of 1,200 x 800 with text and no GPU. Row B5's
// NavigationView is not built yet (its fourth implementation PR); the scene stands in for it with the Core alone, in the shape its
// design gives: a row with a LayoutSizeState, a Computed that turns the row's width into three bands at 1,008 and 641 (the left pane, the
// compact strip, the minimal form; 0 counts as the compact form), and a Show of each band's pane before the content. The left pane is
// a column of 10 items 260 wide, each a text and a box; the compact strip a column of 10 boxes 48 wide; the minimal form one box
// 48 x 48. The content is a column of 100 rows, each a text of one word and 8 boxes of 8 x 8 (1,000 nodes).
//
// 1. Frames inside a band: the window's width 1,200 and 1,220 in turn. Timed in three stages: the input (the new size marked on the
//    root), the layout pass (with the layouts it runs counted), and the batch that writes the size (the Computed runs and gives the
//    same band); then whole frames, whose median less the stages' is the draw stage (a frame after a layout run apart draws
//    nothing). Its bytes over 1,000 whole frames. Then the same tree with no LayoutSizeState and the band fixed: the difference is
//    the cost of writing and comparing the size.
// 2. Frames that cross a band: 1,100 and 900 in turn (the left pane and the compact strip), and 700 and 600 (the strip and the minimal
//    form), each direction apart. Timed in five stages: the input, the first layout pass, the batch (the Show disposes one pane and
//    makes the other), the second layout pass, and the rest of the frame, with the layouts of each pass counted. Then whole frames,
//    each checked to run two layout passes, with their bytes.
// 3. An effect that changes the tree after every layout: it reads the left pane's size (a second LayoutSizeState) and writes the
//    pane's width, 260 or 261, the other one each time, so that every layout makes a new request. A frame stops at 10 layout passes;
//    its time, and the passes, checked.
internal static class NavigationCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    // With noSizeFirst, the tree with no size runs its frames inside a band first: the frames of the scene that runs first are longer
    // whichever tree it is (docs/benchmarks/b5-layout-size.md, "場面の順").
    public static int Run(bool noSizeFirst)
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("navigation");
        if (noSizeFirst)
        {
            InsideNoSize(report);
        }

        using (var scene = new NavigationScene(withSize: true, endless: false))
        {
            report.Number("content_nodes", scene.ContentNodes);
            scene.Inside(report, "inside");
            scene.Cross(report, "cross_left", 1_100, 900);
            scene.Cross(report, "cross_minimal", 700, 600);
        }

        if (!noSizeFirst)
        {
            InsideNoSize(report);
        }

        using (var scene = new NavigationScene(withSize: true, endless: true))
        {
            scene.Endless(report);
        }

        return 0;
    }

    private static void InsideNoSize(Report report)
    {
        using var scene = new NavigationScene(withSize: false, endless: false);
        scene.Inside(report, "inside_nosize");
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class NavigationScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly LayoutSizeState _size = new();
        private readonly LayoutSizeState _paneSize = new();
        private readonly Signal<float> _paneWidth = Signal.Create(260f);
        private readonly bool _endless;
        private int _band = -1;
        private int _bandChanges;
        private int _writes;
        private int _runs;

        public NavigationScene(bool withSize, bool endless)
        {
            _endless = endless;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // 0 is the width before the first layout: the compact form, as the design makes it.
                    Computed<int> band = Computed.Create(() => withSize ? Band(_size.Size.Get().Width) : 2);
                    _ = Effect.Create(() =>
                    {
                        _band = band.Get();
                        _bandChanges++;
                    });
                    Computed<bool> left = Computed.Create(() => band.Get() == 2);
                    Computed<bool> compact = Computed.Create(() => band.Get() == 1);
                    Element pane = Show(left, LeftPane, () => Show(compact, CompactStrip, MinimalForm));
                    var rows = new Element[100];
                    for (int i = 0; i < rows.Length; i++)
                    {
                        rows[i] = Row(Elements.Text($"Row{i + 1}"), Dot(), Dot(), Dot(), Dot(), Dot(), Dot(), Dot(), Dot());
                    }

                    Element content = Column(rows);
                    ContentNodes = Count(content.Node);
                    _tree.SetStyle(content.Node, _tree.Nodes.GetRef(content.Node).Layout.Style with { FlexGrow = 1, FlexShrink = 1 });
                    Element navigation = Row(pane, content);
                    if (withSize)
                    {
                        _ = navigation.LayoutSize(_size);
                    }

                    if (endless)
                    {
                        _ = Effect.Create(() =>
                        {
                            float width = _paneSize.Size.Get().Width;
                            if (width > 0)
                            {
                                _writes++;
                                _paneWidth.Set(width == 260 ? 261 : 260);
                            }
                        });
                    }

                    _tree.AppendChild(root, navigation.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(1_200, 800), 1);
            _frames.RunFrame();
            _tree.LayoutRunHook = _ => _runs++;
        }

        public int ContentNodes { get; private set; }

        // Frames inside the left band (1,200 and 1,220): the stages over the samples, then the bytes of 1,000 whole frames.
        public void Inside(Report report, string name)
        {
            int width = 1_200;
            for (int i = 0; i < 200; i++)
            {
                width = width == 1_200 ? 1_220 : 1_200;
                Frame(width);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var publish = new double[Samples];
            var runs = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                width = width == 1_200 ? 1_220 : 1_200;
                long start = Stopwatch.GetTimestamp();
                Invalidation.NotifyWindowResized(_tree, _root, new Size(width, 800));
                long changed = Stopwatch.GetTimestamp();
                _runs = 0;
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                runs[i] = _runs;
                _tree.PublishLayoutValues();
                long written = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                input[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                publish[i] = Stopwatch.GetElapsedTime(laidOut, written).TotalMicroseconds;
                Check(band: 2, passes: 0);
            }

            Write(report, name, ("input", input), ("layout", layout), ("publish", publish));
            report.Number($"{name}_layout_runs_p50", Median(runs));

            // The frame after a layout run apart draws nothing (the layout's changes are what ask for the list): the draw stage is
            // the whole frame's median less the stages' (bench.mdc, "skip the stage and take the difference").
            var whole = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                width = width == 1_200 ? 1_220 : 1_200;
                long start = Stopwatch.GetTimestamp();
                Frame(width);
                whole[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                Check(band: 2, passes: 1);
            }

            report.Number($"{name}_frame_us_p50", Median(whole));
            report.Number($"{name}_frame_us_max", whole.Max());
            int changes = _bandChanges;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                width = width == 1_200 ? 1_220 : 1_200;
                Frame(width);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(band: 2, passes: 1);
            if (_bandChanges != changes || _size.Size.Get().Width != (_size.Tree is null ? 0 : width))
            {
                throw new InvalidOperationException($"The band changed or the size is not the window's ({_size.Size.Get()}).");
            }

            report.Number($"{name}_bytes_per_frame", (double)bytes / Frames);
        }

        // Frames that cross a band, from one width to the other in turn: the stages over the samples, with the layout of the second
        // pass apart; then the whole frames, each checked to run two passes, and the median of their bytes.
        public void Cross(Report report, string name, int from, int to)
        {
            int high = Band(from);
            int low = Band(to);
            int width = from;
            Frame(width);
            for (int i = 0; i < 20; i++)
            {
                width = width == from ? to : from;
                Frame(width);
            }

            // The samples of each direction apart: [0] to the lower band, [1] back to the higher one.
            var input = new List<double>[] { [], [] };
            var layout = new List<double>[] { [], [] };
            var publish = new List<double>[] { [], [] };
            var second = new List<double>[] { [], [] };
            var draw = new List<double>[] { [], [] };
            var firstRuns = new List<double>[] { [], [] };
            var secondRuns = new List<double>[] { [], [] };
            for (int i = 0; i < 2 * Samples; i++)
            {
                width = width == from ? to : from;
                int d = width == from ? 1 : 0;
                long start = Stopwatch.GetTimestamp();
                Invalidation.NotifyWindowResized(_tree, _root, new Size(width, 800));
                long changed = Stopwatch.GetTimestamp();
                _runs = 0;
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();
                firstRuns[d].Add(_runs);
                _tree.PublishLayoutValues();
                long written = Stopwatch.GetTimestamp();
                _runs = 0;
                LayoutEngine.RunLayoutPass(_tree);
                long again = Stopwatch.GetTimestamp();
                secondRuns[d].Add(_runs);
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                input[d].Add(Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds);
                layout[d].Add(Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds);
                publish[d].Add(Stopwatch.GetElapsedTime(laidOut, written).TotalMicroseconds);
                second[d].Add(Stopwatch.GetElapsedTime(written, again).TotalMicroseconds);
                draw[d].Add(Stopwatch.GetElapsedTime(again, drawn).TotalMicroseconds);
                Check(band: width == from ? high : low, passes: 0);
            }

            var whole = new List<double>[] { [], [] };
            var bytes = new List<double>[] { [], [] };
            for (int i = 0; i < 2 * Samples; i++)
            {
                width = width == from ? to : from;
                int d = width == from ? 1 : 0;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                Frame(width);
                long end = Stopwatch.GetTimestamp();
                bytes[d].Add(GC.GetAllocatedBytesForCurrentThread() - before);
                whole[d].Add(Stopwatch.GetElapsedTime(start, end).TotalMicroseconds);
                Check(band: width == from ? high : low, passes: 2);
            }

            for (int d = 0; d < 2; d++)
            {
                string side = $"{name}_{(d == 0 ? "down" : "up")}";
                Write(
                    report,
                    side,
                    ("input", [.. input[d]]),
                    ("layout", [.. layout[d]]),
                    ("publish", [.. publish[d]]),
                    ("second_layout", [.. second[d]]),
                    ("draw_stage", [.. draw[d]]),
                    ("frame", [.. whole[d]])
                );
                report.Number($"{side}_layout_runs_p50", Median([.. firstRuns[d]]));
                report.Number($"{side}_second_layout_runs_p50", Median([.. secondRuns[d]]));
                report.Number($"{side}_bytes_p50", Median([.. bytes[d]]));
                report.Number($"{side}_bytes_min", bytes[d].Min());
                report.Number($"{side}_bytes_max", bytes[d].Max());
            }
        }

        // Whole frames of a width change inside the left band, whose effect changes the tree after every layout: each runs 10 passes.
        public void Endless(Report report)
        {
            int width = 1_200;
            for (int i = 0; i < 20; i++)
            {
                width = width == 1_200 ? 1_220 : 1_200;
                Frame(width);
            }

            var whole = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                width = width == 1_200 ? 1_220 : 1_200;
                int writes = _writes;
                long start = Stopwatch.GetTimestamp();
                Frame(width);
                whole[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                Check(band: 2, passes: 10);
                if (_writes - writes != 10 || _tree.LayoutRoots.Count == 0)
                {
                    throw new InvalidOperationException($"The effect wrote {_writes - writes} times, with {_tree.LayoutRoots.Count} requests left.");
                }
            }

            report.Number("endless_frame_us_p50", Median(whole));
            report.Number("endless_frame_us_max", whole.Max());
            report.Number("endless_passes", _frames.LayoutPasses);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The band of a width: 2 for the left pane, 1 for the compact strip (0, before the first layout, included), 0 for the minimal
        // form.
        private static int Band(float width) =>
            width >= 1_008 ? 2
            : width >= 641 || width == 0 ? 1
            : 0;

        private static void Write(Report report, string name, params (string Stage, double[] Values)[] stages)
        {
            foreach ((string stage, double[] values) in stages)
            {
                report.Number($"{name}_{stage}_us_p50", Median(values));
                report.Number($"{name}_{stage}_us_max", values.Max());
            }
        }

        private static Element Dot() => Box().Width(8).Height(8).Background(Color.FromRgb(0x0078D4));

        private Element LeftPane()
        {
            var items = new Element[10];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = Row(Dot(), Elements.Text($"Item{i + 1}"));
            }

            Element pane = Column(items);
            if (_endless)
            {
                _ = Effect.Create(() => _ = pane.Width(_paneWidth.Get()));
                _ = pane.LayoutSize(_paneSize);
            }
            else
            {
                _ = pane.Width(260);
            }

            return pane;
        }

        private static Element CompactStrip()
        {
            var items = new Element[10];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = Dot();
            }

            return Column(items).Width(48);
        }

        private static Element MinimalForm() => Box().Width(48).Height(48);

        private int Count(NodeHandle node)
        {
            int count = 1;
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                count += Count(child);
            }

            return count;
        }

        // The band the effect saw, and the layout passes of the last whole frame, as expected.
        private void Check(int band, int passes)
        {
            if (_band != band || (passes > 0 && _frames.LayoutPasses != passes))
            {
                throw new InvalidOperationException($"Band {_band} and {_frames.LayoutPasses} passes, where {band} and {passes} were expected.");
            }
        }

        private void Frame(int width)
        {
            Invalidation.NotifyWindowResized(_tree, _root, new Size(width, 800));
            _frames.RunFrame();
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
