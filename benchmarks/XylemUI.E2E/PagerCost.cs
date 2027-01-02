using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the pagers (row B5, design §13.1, "PipsPager", "PagerControl", and "Measures" 5 and 8), in a window 800 × 600 with
// text and no GPU, each pager alone in it:
// - pips: Primitive.PipsPager of 20 pages, 5 pips shown, both buttons Visible; a pip is a box 8 high, 8 wide and 16 when selected.
// - panel: Primitive.PagerControl of 20 pages in ButtonPanel, its default page buttons (the page's number in a box) and the
//   default glyphs of the four buttons.
// - field: Primitive.PagerControl of 20 pages in NumberBox, the text "Page [field] of 20" around it.
// For each, a frame of Right or Left in turn, the focus moved between two items (pips and panel), and frames of a selection set
// from outside: two pages in turn. For pips the two pages move the window of pips (4 and 5); for panel two pairs, one that keeps
// the row's shape (1 and 2, "1 2 3 4 5 … 20") and one that changes it (1 and 10, "1 … 10 11 12 … 20"), which makes and disposes the
// page buttons the shapes do not share; for field the number box's text written again. A frame is timed whole, input and frame,
// with the median and the largest over 31 samples; over 1,000 frames it counts the bytes and the layouts. Each frame checks where
// the focus or the selection went.
// Then total: frames of a new number of pages, two numbers in turn, with the field focused, for a PagerControl in NumberBox (20 and
// 21 pages) and one in Select (8 and 9 pages), the four buttons Hidden; each frame checks that the field kept its node and its focus.
// Then build: 1,000 pips pagers of 10 pages made in one scope: the time, the bytes, and the scopes alive with them and after.
internal static class PagerCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Pages = 20;
    private const int Built = 1_000;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("pager");
        using (var pips = new PagerScene("pips"))
        {
            pips.WriteArrow(report, 2, 3);
            pips.WriteSelection(report, "window", 4, 5);
        }

        using (var panel = new PagerScene("panel"))
        {
            panel.WriteArrow(report, 2, 3);
            panel.WriteSelection(report, "keep", 1, 2);
            panel.WriteSelection(report, "shape", 1, 10);
        }

        using (var field = new PagerScene("field"))
        {
            field.WriteSelection(report, "text", 1, 2);
        }

        using (var total = new PagerScene("total_box"))
        {
            total.WriteTotal(report, 20, 21);
        }

        using (var total = new PagerScene("total_select"))
        {
            total.WriteTotal(report, 8, 9);
        }

        var options = new PipsPagerOptions();
        Signal<int> ten = Signal.Create(10);
        Signal<int> none = Signal.Create(0);
        WriteBuild(report, "build_", selected => Primitive.PipsPager(ten, selected, static _ => Box().Width(8).Height(8), options));
        WriteBuild(report, "build_empty_", selected => Primitive.PipsPager(none, selected, static _ => Box().Width(8).Height(8), options));
        WriteBuild(report, "build_boxes_", Boxes);
        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // The baseline of a pager of 10 pips: a row of 10 boxes 8 × 8 that take the focus and a press, with no list, keys, or roles.
    private static Element Boxes(Signal<int> selected)
    {
        var boxes = new Element[10];
        for (int i = 0; i < boxes.Length; i++)
        {
            int page = i;
            boxes[i] = Box().Width(8).Height(8).Focusable().OnClick(() => selected.Set(page));
        }

        return Row(boxes);
    }

    // 1,000 elements made by a function in one scope in a new tree, twice: the second time is reported, with the collections it
    // ran and the time the collector paused the thread. The scopes alive are counted with the elements made, and after their scope is disposed.
    private static void WriteBuild(Report report, string prefix, Func<Signal<int>, Element> make)
    {
        using var fonts = new DirectWriteFontProvider();
        Signal<LocaleData> locale = Signal.Create(CldrLocales.En);
        var selected = new Signal<int>[Built];
        for (int i = 0; i < Built; i++)
        {
            selected[i] = Signal.Create(0);
        }

        for (int round = 0; round < 2; round++)
        {
            var tree = new UiTree(new TextContext(fonts));
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            int before = Scope.LiveCount;
            UiWindow.Current = tree.MainWindow;
            int gen0 = GC.CollectionCount(0);
            int gen2 = GC.CollectionCount(2);
            TimeSpan paused = GC.GetTotalPauseDuration();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            ScopeHandle scope;
            try
            {
                scope = Scope.Create(() =>
                {
                    Element made = Localization.Provide(locale, () =>
                    {
                        Element column = Column();
                        for (int i = 0; i < Built; i++)
                        {
                            tree.AppendChild(column.Node, make(selected[i]).Node);
                        }

                        return column;
                    });
                    tree.AppendChild(root, made.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            double us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            (gen0, gen2) = (GC.CollectionCount(0) - gen0, GC.CollectionCount(2) - gen2);
            double pause = (GC.GetTotalPauseDuration() - paused).TotalMicroseconds;
            int alive = Scope.LiveCount - before;
            Scope.Dispose(scope);
            int after = Scope.LiveCount - before;
            if (round == 1)
            {
                report.Number(prefix + "us", us);
                report.Number(prefix + "bytes", bytes);
                report.Number(prefix + "bytes_per_pager", (double)bytes / Built);
                report.Number(prefix + "gen0", gen0);
                report.Number(prefix + "gen2", gen2);
                report.Number(prefix + "gc_pause_us", pause);
                report.Number(prefix + "scopes_alive", alive);
                report.Number(prefix + "scopes_after", after);
            }
        }
    }

    private sealed class PagerScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly string _name;
        private readonly WindowInput _input;
        private readonly Signal<int> _count = Signal.Create(Pages);
        private readonly Signal<int> _selected = Signal.Create(0);

        // The focusable items by their pages, the newest for a page last.
        private readonly List<(int Page, NodeHandle Node)> _items = [];
        private readonly NodeHandle _root;
        private int _layouts;

        public PagerScene(string name)
        {
            _name = name;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _root = root;
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element made = Localization.Provide(Signal.Create(CldrLocales.En), Make);
                    _tree.AppendChild(root, made.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(800, 600), 1);
            _frames.RunFrame();
            _input.SetActive(true);
            _tree.LayoutRunHook = _ => _layouts++;
        }

        // A frame of Right or Left in turn, the focus moved between the items of two pages: its median and largest time, input and
        // frame, over the samples; then its bytes and layouts over 1,000 frames.
        public void WriteArrow(Report report, int first, int second)
        {
            _selected.Set(0);
            _frames.RunFrame();
            NodeHandle left = Item(first);
            NodeHandle right = Item(second);
            if (!_tree.MainWindow.Focus.Focus(left))
            {
                throw new InvalidOperationException($"{_name}: page {first + 1} takes no focus.");
            }

            _frames.RunFrame();
            int step = 0;
            for (int i = 0; i < 200; i++)
            {
                Arrow(step++);
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                bool toRight = step % 2 == 0;
                long start = Stopwatch.GetTimestamp();
                Arrow(step++);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (_tree.MainWindow.Focus.Focused != (toRight ? right : left))
                {
                    throw new InvalidOperationException($"{_name}: the arrow did not move the focus to the next page.");
                }
            }

            if (_selected.Peek() != 0)
            {
                throw new InvalidOperationException($"{_name}: the arrows changed the selection.");
            }

            Write(report, "arrow", times, Arrow, ref step);
        }

        // Frames of a selection set from outside, two pages in turn.
        public void WriteSelection(Report report, string kind, int first, int second)
        {
            int step = 0;
            void Select(int at)
            {
                _selected.Set(at % 2 == 0 ? first : second);
                _frames.RunFrame();
            }

            for (int i = 0; i < 200; i++)
            {
                Select(step++);
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                int page = step % 2 == 0 ? first : second;
                long start = Stopwatch.GetTimestamp();
                Select(step++);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (_selected.Peek() != page || (_name != "field" && !_tree.Nodes.IsAlive(Item(page))))
                {
                    throw new InvalidOperationException($"{_name}: page {page + 1} is not selected and shown.");
                }
            }

            Write(report, "select_" + kind, times, Select, ref step);
        }

        // Frames of a new number of pages, two in turn, with the field focused: the field keeps its node and its focus.
        public void WriteTotal(Report report, int first, int second)
        {
            NodeHandle field = FirstFocusable(_root);
            if (field.IsNone || !_tree.MainWindow.Focus.Focus(field))
            {
                throw new InvalidOperationException($"{_name}: the field takes no focus.");
            }

            int step = 0;
            void Total(int at)
            {
                _count.Set(at % 2 == 0 ? first : second);
                _frames.RunFrame();
            }

            for (int i = 0; i < 200; i++)
            {
                Total(step++);
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Total(step++);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (_tree.MainWindow.Focus.Focused != field)
                {
                    throw new InvalidOperationException($"{_name}: the field lost its node or its focus.");
                }
            }

            Write(report, "total", times, Total, ref step);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private void Write(Report report, string kind, double[] times, Action<int> frame, ref int step)
        {
            string prefix = $"{_name}_{kind}_";
            report.Number(prefix + "us_p50", Median(times));
            report.Number(prefix + "us_max", times.Max());
            int layouts = _layouts;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                frame(step++);
            }

            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "layouts_per_frame", (double)(_layouts - layouts) / Frames);
        }

        // The first node under a node that can take the focus, in the order of the tree, or none.
        private NodeHandle FirstFocusable(NodeHandle node)
        {
            if (_tree.MainWindow.Focus.CanFocus(node))
            {
                return node;
            }

            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                NodeHandle found = FirstFocusable(child);
                if (!found.IsNone)
                {
                    return found;
                }
            }

            return default;
        }

        // The item of a page that is alive now.
        private NodeHandle Item(int page)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (_items[i].Page == page && _tree.Nodes.IsAlive(_items[i].Node))
                {
                    return _items[i].Node;
                }
            }

            throw new InvalidOperationException($"{_name}: page {page + 1} has no item.");
        }

        private Element Make() =>
            _name switch
            {
                "pips" => Primitive.PipsPager(
                    _count,
                    _selected,
                    look =>
                    {
                        Element pip = Box().Height(8);
                        UiTree tree = pip.Tree!;
                        NodeHandle node = pip.Node;
                        _ = Effect.Create(() =>
                            tree.SetStyle(node, tree.Nodes.GetRef(node).Layout.Style with { Width = Length.Px(look.IsSelected.Get() ? 16 : 8) })
                        );
                        _items.Add((look.Index, node));
                        return pip;
                    },
                    new PipsPagerOptions { PreviousButton = PagerButtonVisibility.Visible, NextButton = PagerButtonVisibility.Visible }
                ),
                "panel" => Primitive.PagerControl(
                    _count,
                    _selected,
                    new PagerControlOptions
                    {
                        DisplayMode = PagerDisplayMode.ButtonPanel,
                        PageButton = look =>
                        {
                            string label = (look.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                            Element button = Box(Elements.Text(label));
                            _items.Add((look.Index, button.Node));
                            return button;
                        },
                    }
                ),
                "total_box" => Primitive.PagerControl(_count, _selected, FieldOnly(PagerDisplayMode.NumberBox)),
                "total_select" => Primitive.PagerControl(_count, _selected, FieldOnly(PagerDisplayMode.Select)),
                _ => Primitive.PagerControl(_count, _selected, new PagerControlOptions { DisplayMode = PagerDisplayMode.NumberBox }),
            };

        private static PagerControlOptions FieldOnly(PagerDisplayMode mode) =>
            new()
            {
                DisplayMode = mode,
                FirstButton = PagerEdgeButton.Hidden,
                PreviousButton = PagerEdgeButton.Hidden,
                NextButton = PagerEdgeButton.Hidden,
                LastButton = PagerEdgeButton.Hidden,
            };

        private void Arrow(int step)
        {
            Key key = step % 2 == 0 ? Key.Right : Key.Left;
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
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

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
