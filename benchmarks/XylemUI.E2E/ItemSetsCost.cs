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
// made with VirtualFor; beside it, in one scene (none_) nothing, and in the other (sets_) ten radio groups of five radios and an open
// menu of ten items. The scene uses what main had before PR #1629, so the same file builds there.
//
// Each workload is 2,000 frames timed after 400 unmeasured, the position set and the frame together: *_us_p50 and *_us_p95, and the
// bytes of a frame.
// - row: the list moves by one row a frame: a row or two is made and dropped.
// - page: the list moves by its height a frame: thirty rows are.
// - item (sets_ only): the second radio of the first group is hidden and shown by turns: the places of one group are counted.
internal static class ItemSetsCost
{
    private const int Warm = 400;
    private const int Frames = 2_000;
    private const int Rows = 10_000;
    private const float RowHeight = 20;
    private const float Height = 600;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("item-sets");
        foreach (bool sets in new[] { false, true })
        {
            string prefix = sets ? "sets_" : "none_";
            using var scene = new SetsScene(sets);
            scene.Write(report, prefix + "row", () => scene.Scroll(RowHeight));
            scene.Write(report, prefix + "page", () => scene.Scroll(Height));
            if (sets)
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
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private float _offset;
        private int _made;

        public SetsScene(bool sets)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _frames.Resize(new Size(800, Height), 1);
            Signal<bool> open = Signal.Create(false);
            UiTree.Current = _tree;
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
                        return sets ? Row(list, Column([.. Enumerable.Range(0, 10).Select(Group)]).Menu(open, Items)) : Row(list);
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.RunFrame();
            open.Set(true);
            _frames.RunFrame();
            if (_tree.Popups.Count != (sets ? 1 : 0))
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

        public void Present() { }
    }

    private sealed class NoScheduler : IFrameScheduler
    {
        public void RequestFrame(Action callback) { }

        public void CancelFrame() { }
    }
}
