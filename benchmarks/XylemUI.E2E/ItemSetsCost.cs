using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// What the places of the items of a menu and of radio groups cost the rest of a window (Issue #1623, design §4.4.1, "Level, place, and
// count"; PR #1629's review, B1): a list that scrolls beside them puts nodes in and takes them out each frame. No window opens and
// nothing is drawn: 800 x 600 at scale 1, text by DirectWrite. A list of 400 x 600 over 10,000 rows 20 high, each a row of two boxes,
// made with VirtualFor; beside it nothing (none_), one radio group of five radios (one_), or ten such groups and an open menu of ten
// items (sets_). The scene uses what main had before PR #1629, so the same file builds there.
//
// Each workload is 2,000 frames timed after 400 unmeasured, the position set and the frame together: *_us_p50 and *_us_p95, and the
// bytes of a frame.
// - row: the list moves by one row a frame: a row or two is made and dropped.
// - page: the list moves by its height a frame: thirty rows are.
// - add: 1,000 empty boxes are put, one by one, into a box ten boxes deep in no group, in one batch as a For puts its rows in, and
//   taken out with one call; the boxes are kept. In a tree with a group each box put in looks up its parents for the nearest group.
// - item (sets_ only): the second radio of the first group is hidden and shown by turns: the places of one group are counted.
internal static class ItemSetsCost
{
    private const int Warm = 400;
    private const int Frames = 2_000;
    private const int Rows = 10_000;
    private const int Added = 1_000;
    private const float RowHeight = 20;
    private const float Height = 600;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("item-sets");
        foreach ((string prefix, int groups) in new[] { ("none_", 0), ("one_", 1), ("sets_", 10) })
        {
            using var scene = new SetsScene(groups);
            scene.Write(report, prefix + "row", () => scene.Scroll(RowHeight));
            scene.Write(report, prefix + "page", () => scene.Scroll(Height));
            scene.Write(report, prefix + "add", scene.AddAndTakeOut);
            if (groups > 1)
            {
                scene.Write(report, prefix + "item", scene.Toggle);
            }
        }

        return 0;
    }

    private sealed class SetsScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly VirtualListState _list = new();
        private readonly Signal<Visibility> _shown = Signal.Create(Visibility.Visible);
        private readonly NodeHandle[] _added = new NodeHandle[Added];
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private NodeHandle _deep;
        private float _offset;
        private int _made;

        public SetsScene(int groups)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _frames.Resize(new Size(800, Height), 1);
            Signal<bool> open = Signal.Create(false);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Func<Element> window = () =>
                    {
                        Element list = Box()
                            .Width(400)
                            .Height(Height)
                            .Overflow(Overflow.Visible, Overflow.Scroll)
                            .VirtualFor(
                                Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Rows)]),
                                static i => i,
                                _ =>
                                {
                                    _made++;
                                    return Row(Box().Width(20).Height(RowHeight), Box().Width(200).Height(RowHeight));
                                },
                                _list
                            );
                        for (int i = 0; i < Added; i++)
                        {
                            _added[i] = Box().Node;
                        }

                        Element deep = Box();
                        _deep = deep.Node;
                        for (int i = 0; i < 9; i++)
                        {
                            deep = Box(deep);
                        }

                        Element beside = Column([.. Enumerable.Range(0, groups).Select(Group)]);
                        return Row(list, deep, groups > 1 ? beside.Menu(open, Items) : beside);
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.RunFrame();
            open.Set(true);
            _frames.RunFrame();
            if (_tree.MainWindow.Popups.Count != (groups > 1 ? 1 : 0))
            {
                throw new InvalidOperationException("The menu did not open.");
            }
        }

        // The list moved on, and back to the start at its end.
        public void Scroll(float by)
        {
            _offset = _offset + by > (Rows * RowHeight) - Height ? 0 : _offset + by;
            _list.Scroll.ScrollTo(new Vector2(0, _offset));
        }

        public void AddAndTakeOut()
        {
            ReactiveRuntime.Batch(() =>
            {
                foreach (NodeHandle node in _added)
                {
                    _tree.AppendChild(_deep, node);
                }
            });
            _tree.DetachChildren(_deep);
        }

        public void Toggle() => _shown.Set(_shown.Peek() == Visibility.Visible ? Visibility.Hidden : Visibility.Visible);

        public void Write(Report report, string name, Action change)
        {
            for (int i = 0; i < Warm; i++)
            {
                change();
                _frames.RunFrame();
            }

            int made = _made;
            var times = new double[Frames];
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                long start = Stopwatch.GetTimestamp();
                change();
                _frames.RunFrame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Array.Sort(times);
            report.Number(name + "_us_p50", times[Frames / 2]);
            report.Number(name + "_us_p95", times[(int)(Frames * 0.95)]);
            report.Number(name + "_bytes_per_frame", (double)bytes / Frames);
            report.Number(name + "_rows_made", _made - made);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static Element Items() =>
            Column([.. Enumerable.Range(1, 10).Select(static i => MenuItem(Elements.Text("Item " + i), static () => { }))]);

        private Element Group(int group) =>
            RadioGroup(Signal.Create<string?>("1"), () =>
                Row([
                    .. Enumerable
                        .Range(1, 5)
                        .Select(i =>
                        {
                            Element radio = Radio(i.ToString(System.Globalization.CultureInfo.InvariantCulture), Box().Width(16).Height(16));
                            return group == 0 && i == 2 ? radio.Visibility(_shown) : radio;
                        }),
                ])
            );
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
