using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a navigation view (row B5, design §13.1, "ナビゲーションの組", "測ること" 1 to 3 and 6; §3.4.1, "layout が出す値を
// Signal に書く時"), in a window of 1,200 x 800 with text and no GPU. The view is Primitive.NavigationView in the automatic form: its
// row reads its own width (a LayoutSizeState) and turns it into the left form from 1,008, the compact form from 641 (and at 0), and
// the minimal form below. Its main list holds 10 items, each a row of an 8 x 8 box and a text; the first is selected. Each content
// is a column of 100 rows, each a text of one word and 8 boxes of 8 x 8 (1,001 nodes), made the first time its item is selected.
//
// 1. Frames inside a band: the window's width 1,200 and 1,220 in turn. Timed in three stages: the input (the new size marked on the
//    root), the layout pass (with the layouts it runs counted), and the batch that writes the size (the Computed runs and gives the
//    same band); then whole frames, whose median less the stages' is the draw stage (a frame after a layout run apart draws
//    nothing). Its bytes over 1,000 whole frames. Then the same view in the fixed left form, which reads no size: the difference is
//    the cost of writing and comparing the size.
// 2. Frames that cross a band: 1,100 and 900 in turn (the left form and the compact one: the pane closes and narrows to the strip,
//    and opens and widens back), and 700 and 600 (the compact form and the minimal one: the pane is hidden, and the button over the
//    content made, and back), each direction apart. Timed in five stages: the input, the first layout pass, the batch (the form, the
//    open state, and the pane's width or hide written), the second layout pass, and the rest of the frame, with the layouts of each
//    pass counted. Then whole frames, each checked to run two layout passes, with their bytes.
// 3. An effect that changes the tree after every layout: the view is Resizable, and the effect reads the open pane's size (a second
//    LayoutSizeState, on the pane through NavigationViewOptions.Pane) and writes the pane's length, 260 or 261, the other one each
//    time, so that every layout makes a new request. A frame stops at 10 layout passes; its time, and the passes, checked.
// 6. The first selection of an item, which makes its content: a view of 32 items whose first is made, items 2 to 32 selected in
//    turn, each timed in three stages: the input (the selection written: the Stack makes the content and shows it, the old one
//    hidden), the layout pass, and the rest of the frame; and the bytes of each, as the median of 31.
internal static class NavigationCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;

    // With noSizeFirst, the fixed form runs its frames inside a band first: the frames of the scene that runs first are longer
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

        using (var scene = new NavigationScene(NavigationViewMode.Auto, endless: false, items: 10))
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

        using (var scene = new NavigationScene(NavigationViewMode.Auto, endless: true, items: 10))
        {
            scene.Endless(report);
        }

        using (var scene = new NavigationScene(NavigationViewMode.Auto, endless: false, items: Samples + 1))
        {
            scene.First(report);
        }

        return 0;
    }

    // A view of a number of items, the first made, whose other items are selected for the first time in turn, for a trace that
    // counts their objects (design §13.1, "測ること" 6). The count of a first selection is the difference of the objects of two runs
    // over the difference of their selections, so that the start of the app is taken out.
    public static int Count(int items)
    {
        if (items < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(items), items, "A count needs two items or more.");
        }

        UiThread.Initialize();
        using var scene = new NavigationScene(NavigationViewMode.Auto, endless: false, items);
        for (int i = 2; i <= items; i++)
        {
            _ = scene.Select(i);
        }

        scene.CheckMade(items);
        return 0;
    }

    private static void InsideNoSize(Report report)
    {
        using var scene = new NavigationScene(NavigationViewMode.Left, endless: false, items: 10);
        scene.Inside(report, "inside_nosize");
    }

    private static double Median(IEnumerable<double> values)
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
        private readonly LayoutSizeState _paneSize = new();
        private readonly Signal<double> _paneLength = Signal.Create(260d);
        private readonly Signal<string?> _selected = Signal.Create<string?>("Item1");
        private readonly string[] _names;
        private IReadOnlySignal<NavigationViewMode>? _mode;
        private int _made;
        private int _writes;
        private int _runs;

        public NavigationScene(NavigationViewMode mode, bool endless, int items)
        {
            _names = [.. Enumerable.Range(1, items).Select(i => $"Item{i}")];
            var roots = Signal.Create<IReadOnlyList<string>>(_names);
            var noChildren = Signal.Create<IReadOnlyList<string>>([]);
            var options = new NavigationViewOptions<string, string> { Mode = mode };
            if (endless)
            {
                options = options with { Resizable = true, PaneLength = _paneLength, Pane = (_, pane) => pane.LayoutSize(_paneSize) };
            }

            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The window's locale, as a window gives it at its root: the view's strings come from it.
                    Element Window()
                    {
                        Element view = NavigationView(roots, static s => s, _ => noChildren, static _ => false, _selected, Item, Content, options);
                        if (endless)
                        {
                            _ = Effect.Create(() =>
                            {
                                float width = _paneSize.Size.Get().Width;
                                if (width > 0)
                                {
                                    _writes++;
                                    _paneLength.Set(width == 260 ? 261 : 260);
                                }
                            });
                        }

                        _tree.SetStyle(view.Node, _tree.Nodes.GetRef(view.Node).Layout.Style with { FlexGrow = 1, FlexShrink = 1 });
                        return view;
                    }

                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1_200, 800), 1);
            _frames.RunFrame();
            _tree.LayoutRunHook = _ => _runs++;
            CheckMade(1);
        }

        public int ContentNodes { get; } = 1 + (100 * 10);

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
                Check(NavigationViewMode.Left, passes: 0);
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
                Check(NavigationViewMode.Left, passes: 1);
            }

            report.Number($"{name}_frame_us_p50", Median(whole));
            report.Number($"{name}_frame_us_max", whole.Max());
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                width = width == 1_200 ? 1_220 : 1_200;
                Frame(width);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(NavigationViewMode.Left, passes: 1);
            report.Number($"{name}_bytes_per_frame", (double)bytes / Frames);
        }

        // Frames that cross a band, from one width to the other in turn: the stages over the samples, with the layout of the second
        // pass apart; then the whole frames, each checked to run two passes, and the median of their bytes.
        public void Cross(Report report, string name, int from, int to)
        {
            NavigationViewMode high = ModeOf(from);
            NavigationViewMode low = ModeOf(to);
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
                Check(width == from ? high : low, passes: 0);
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
                Check(width == from ? high : low, passes: 2);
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
                report.Number($"{side}_layout_runs_p50", Median(firstRuns[d]));
                report.Number($"{side}_second_layout_runs_p50", Median(secondRuns[d]));
                report.Number($"{side}_bytes_p50", Median(bytes[d]));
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
                Check(NavigationViewMode.Left, passes: 10);
                if (_writes - writes != 10 || _tree.MainWindow.LayoutRoots.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"The effect wrote {_writes - writes} times, with {_tree.MainWindow.LayoutRoots.Count} requests left."
                    );
                }
            }

            report.Number("endless_frame_us_p50", Median(whole));
            report.Number("endless_frame_us_max", whole.Max());
            report.Number("endless_passes", _frames.LayoutPasses);
        }

        // Items 2 to the last selected for the first time in turn: the median of each stage and of the bytes, and their extremes.
        public void First(Report report)
        {
            var input = new List<double>();
            var layout = new List<double>();
            var draw = new List<double>();
            var bytes = new List<double>();
            for (int i = 2; i <= _names.Length; i++)
            {
                (double inputUs, double layoutUs, double drawUs, long frameBytes) = Select(i);
                input.Add(inputUs);
                layout.Add(layoutUs);
                draw.Add(drawUs);
                bytes.Add(frameBytes);
            }

            CheckMade(_names.Length);
            report.Number("first_count", input.Count);
            report.Number("first_input_us_p50", Median(input));
            report.Number("first_input_us_max", input.Max());
            report.Number("first_layout_us_p50", Median(layout));
            report.Number("first_layout_us_max", layout.Max());
            report.Number("first_draw_stage_us_p50", Median(draw));
            report.Number("first_draw_stage_us_max", draw.Max());
            report.Number("first_bytes_p50", Median(bytes));
            report.Number("first_bytes_min", bytes.Min());
            report.Number("first_bytes_max", bytes.Max());
        }

        // Selects an item (from 1) for the first time: the input, the layout pass, the rest of the frame, and the bytes of all three.
        public (double Input, double Layout, double Draw, long Bytes) Select(int item)
        {
            string name = _names[item - 1];
            int made = _made;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _selected.Set(name);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (_made != made + 1)
            {
                throw new InvalidOperationException($"Selecting {name} made {_made - made} contents, not one.");
            }

            return (
                Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds,
                Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds,
                bytes
            );
        }

        // Every content of the count made, once each.
        public void CheckMade(int count)
        {
            if (_made != count)
            {
                throw new InvalidOperationException($"{_made} contents are made, not {count}.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The form of a width, as the automatic view gives it.
        private static NavigationViewMode ModeOf(int width) =>
            width >= 1_008 ? NavigationViewMode.Left
            : width >= 641 ? NavigationViewMode.LeftCompact
            : NavigationViewMode.LeftMinimal;

        private static void Write(Report report, string name, params (string Stage, double[] Values)[] stages)
        {
            foreach ((string stage, double[] values) in stages)
            {
                report.Number($"{name}_{stage}_us_p50", Median(values));
                report.Number($"{name}_{stage}_us_max", values.Max());
            }
        }

        private static Element Dot() => Box().Width(8).Height(8).Background(Color.FromRgb(0x0078D4));

        private Element Item(NavigationItemLook<string> look)
        {
            _mode ??= look.Mode;
            return Row(Dot(), Elements.Text(() => look.Item.Get())).Height(40);
        }

        private Element Content(IReadOnlySignal<string> item)
        {
            _made++;
            var rows = new Element[100];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = Row(Elements.Text($"Row{i + 1}"), Dot(), Dot(), Dot(), Dot(), Dot(), Dot(), Dot(), Dot());
            }

            return Column(rows);
        }

        // The form the view applied, and the layout passes of the last whole frame, as expected.
        private void Check(NavigationViewMode mode, int passes)
        {
            NavigationViewMode now = _mode!.Get();
            if (now != mode || (passes > 0 && _frames.LayoutPasses != passes))
            {
                throw new InvalidOperationException($"{now} and {_frames.LayoutPasses} passes, where {mode} and {passes} were expected.");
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

        public PresentResult Present() => PresentResult.Shown;
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
