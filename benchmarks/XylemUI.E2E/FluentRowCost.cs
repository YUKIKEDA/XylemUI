using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of making the Fluent list's, tree's, and column view's rows (Issue #1800, which draws each row's focus ring outside its
// ground, on the row itself), with text and no GPU, in a window of 1,200 x 800 in the light theme: a Fluent.ListBox of 10,000 items,
// a Fluent.Tree of 10,000 roots with no children, and a Fluent.ColumnView of 10,000 roots with no children and an empty path, each
// row a text, 1,200 x 800, the first item of the list and the tree selected. A pass makes the part in a
// scope of its own under the root with the layout pass and a frame, which makes the rows its range shows (20 of 40 high and 25 of
// 32 high), then takes it out with the scope disposed and runs a frame. For each part, the median microseconds of the making and of
// the taking out over 31 passes after 10, the bytes of one pass, and the nodes the part made.
internal static class FluentRowCost
{
    private const int Items = 10_000;
    private const int Warmup = 10;
    private const int Samples = 31;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("fluent-rows");
        using var scene = new RowScene();
        scene.Measure(report, "list", List);
        scene.Measure(report, "tree", Tree);
        scene.Measure(report, "columns", static (items, _) => Columns(items));
        return 0;
    }

    private static Element List(IReadOnlySignal<IReadOnlyList<int>> items, SelectionModel<int> selection) =>
        Fluent.ListBox(items, static i => i, selection, Label).Width(1_200).Height(800);

    private static Element Tree(IReadOnlySignal<IReadOnlyList<int>> items, SelectionModel<int> selection) =>
        Fluent
            .Tree(
                items,
                static i => i,
                static _ => Leaves,
                static _ => false,
                Signal.Create<IReadOnlySet<int>>(new HashSet<int>()),
                selection,
                static i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Label
            )
            .Width(1_200)
            .Height(800);

    // A column view has no selection model: its path says what is chosen.
    private static Element Columns(IReadOnlySignal<IReadOnlyList<int>> items) =>
        Fluent
            .ColumnView(
                items,
                static i => i,
                static _ => Leaves,
                static _ => false,
                Signal.Create<IReadOnlyList<int>>([]),
                static i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Label
            )
            .Width(1_200)
            .Height(800);

    private static readonly IReadOnlySignal<IReadOnlyList<int>> Leaves = Signal.Create<IReadOnlyList<int>>([]);

    private static Element Label(ListRowLook<int> look) =>
        Elements.Text(() => look.Item.Get().ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static Element Label(TreeRowLook<int> look) =>
        Elements.Text(() => look.Item.Get().ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private sealed class RowScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly NodeHandle _root;
        private readonly Signal<FluentTheme> _theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));

        // The locale a window provides, which the lists' scroll bars read for their strings.
        private readonly Signal<LocaleData> _locale = Signal.Create(CldrLocales.En);
        private readonly IReadOnlySignal<IReadOnlyList<int>> _items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Items)]);

        public RowScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            _frames.Resize(new Size(1_200, 800), 1);
            _frames.RunFrame();
        }

        public void Dispose()
        {
            _atlas.Dispose();
            _fonts.Dispose();
        }

        public void Measure(Report report, string name, Func<IReadOnlySignal<IReadOnlyList<int>>, SelectionModel<int>, Element> make)
        {
            var made = new double[Samples];
            var removed = new double[Samples];
            long madeBytes = 0;
            long removedBytes = 0;
            int nodes = 0;
            for (int pass = 0; pass < Warmup + Samples; pass++)
            {
                var selection = new SelectionModel<int>(SelectionMode.Single);
                selection.Select(0);
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                (ScopeHandle scope, NodeHandle part) = Make(make, selection);
                LayoutEngine.RunLayoutPass(_tree);
                _frames.RunFrame();
                double making = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long between = GC.GetAllocatedBytesForCurrentThread();
                nodes = Count(part);
                start = Stopwatch.GetTimestamp();
                _tree.Remove(part);
                Scope.Dispose(scope);
                _frames.RunFrame();
                double removing = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                long after = GC.GetAllocatedBytesForCurrentThread();
                if (pass >= Warmup)
                {
                    made[pass - Warmup] = making;
                    removed[pass - Warmup] = removing;
                    (madeBytes, removedBytes) = (between - before, after - between);
                }
            }

            report.Number(name + "_nodes", nodes);
            report.Number(name + "_make_us_p50", Median(made));
            report.Number(name + "_make_bytes", madeBytes);
            report.Number(name + "_remove_us_p50", Median(removed));
            report.Number(name + "_remove_bytes", removedBytes);
        }

        private (ScopeHandle Scope, NodeHandle Part) Make(
            Func<IReadOnlySignal<IReadOnlyList<int>>, SelectionModel<int>, Element> make,
            SelectionModel<int> selection
        )
        {
            NodeHandle part = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                ScopeHandle scope = Scope.Create(() =>
                {
                    part = Localization.Provide(_locale, () => FluentTheme.Current.Provide(_theme, () => make(_items, selection))).Node;
                    _tree.AppendChild(_root, part);
                });
                return (scope, part);
            }
            finally
            {
                UiWindow.Current = null;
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

    private sealed class StepClock : TimeProvider
    {
        public TimeSpan Now { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Now.Ticks;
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
