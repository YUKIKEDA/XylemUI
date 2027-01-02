using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of a breadcrumb bar (row B5, design §13.1, "BreadcrumbBar", and "Measures" 5): a row the window's width stretches, of
// 20 crumbs ("Folder 1" to "Folder 20"), each a label with padding and a ">" after it, the last one's hidden, and a "…" button
// first, in a window 600 high with text and no GPU. Two forms are measured:
// - row, the mechanism of Core alone: the same slots by hand in an OverflowItems box that hides from the start, the "…" button its
//   overflow button and the last crumb kept.
// - bar, Primitive.BreadcrumbBar: the 20 items, the same look, separator, and "…" text; its keyed list, its buttons, its roles,
//   and its one Tab stop over them.
// Two kinds of resize are timed for each, alternating between two widths: one that hides and shows crumbs each frame (600 and 900),
// and one that keeps them (600 and 605). A frame is timed in stages: the input (the new size marked on the root), the layout pass,
// the step after it (the count written), and the rest of the frame (the effects the count woke, the bar's Tab stops among them, and
// the draw stage); with the median and the largest of each. Over 1,000 such frames it counts the bytes and the layouts. Each frame
// checks that the number of hidden crumbs is the one its width gives. For bar it also times a frame of Right or Left in turn, the
// focus moved between the last two crumbs, with its bytes.
internal static class BreadcrumbCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Crumbs = 20;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("breadcrumb");
        foreach (bool bar in (bool[])[false, true])
        {
            using var scene = new BreadcrumbScene(bar);
            scene.Write(report, "change", 600, 900);
            scene.Write(report, "keep", 600, 605);
            if (bar)
            {
                scene.WriteArrow(report);
            }
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // A crumb's look: its label with padding.
    private static Element Label(Func<string> text) => Row(Elements.Text(text)).Padding(4, 4, 4, 4);

    private sealed class BreadcrumbScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly string _name;
        private readonly WindowInput _input;
        private readonly OverflowState _state = new();

        // The slots of the crumbs, by their places, and their widths with all of them shown; the "…" slot's width.
        private readonly NodeHandle[] _slots = new NodeHandle[Crumbs];
        private readonly float[] _widths = new float[Crumbs];
        private float _ellipsisWidth;
        private NodeHandle _row;
        private int _layouts;

        public BreadcrumbScene(bool bar)
        {
            _name = bar ? "bar" : "row";
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The window's locale, as a window gives it at its root: the "…" button's name comes from it.
                    Element made = Localization.Provide(Signal.Create(CldrLocales.En), () => bar ? MakeBar() : MakeRow());
                    _tree.AppendChild(root, made.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            NodeHandle slot = _tree.Nodes.GetRef(_row).FirstChild;
            NodeHandle ellipsis = slot;
            for (int i = 0; i < Crumbs; i++)
            {
                slot = _tree.Nodes.GetRef(slot).NextSibling;
                _slots[i] = slot;
            }

            // The crumbs' widths, from a window wide enough for all of them; the "…" slot's, from one that shows it.
            _frames.Resize(new Size(4_000, 600), 1);
            _frames.RunFrame();
            for (int i = 0; i < Crumbs; i++)
            {
                _widths[i] = _tree.GetRect(_slots[i]).Width;
            }

            _frames.Resize(new Size(300, 600), 1);
            _frames.RunFrame();
            _ellipsisWidth = _tree.GetRect(ellipsis).Width;
            _tree.LayoutRunHook = _ => _layouts++;
        }

        // Times the stages over the samples; then the bytes and the layouts of 1,000 frames.
        public void Write(Report report, string kind, float first, float second)
        {
            string prefix = $"{_name}_{kind}_";
            int expectedFirst = Hidden(first);
            int expectedSecond = Hidden(second);
            report.Number(prefix + "hidden_first", expectedFirst);
            report.Number(prefix + "hidden_second", expectedSecond);
            if ((kind == "change") == (expectedFirst == expectedSecond))
            {
                throw new InvalidOperationException($"The widths {first} and {second} do not give the kind {kind}.");
            }

            int step = 0;
            for (int i = 0; i < 200; i++)
            {
                Frame(step++ % 2 == 0 ? first : second);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var after = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                float width = step++ % 2 == 0 ? first : second;
                long start = Stopwatch.GetTimestamp();
                Resize(width);
                long changed = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long laidOut = Stopwatch.GetTimestamp();

                // What the frame writes after its own layout pass, which this sample ran apart.
                _tree.PublishOverflow();
                long published = Stopwatch.GetTimestamp();

                // The frame's draw stage runs after a layout pass of its own; with the passes run apart, a paint mark on the root, made
                // untimed, has it build the whole list as that frame does.
                Invalidation.Invalidate(_tree, _root, ChangeKind.Color);
                long again = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long drawn = Stopwatch.GetTimestamp();
                Check(width);
                input[i] = Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds;
                layout[i] = Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds;
                after[i] = Stopwatch.GetElapsedTime(laidOut, published).TotalMicroseconds;
                draw[i] = Stopwatch.GetElapsedTime(again, drawn).TotalMicroseconds;
            }

            report.Number(prefix + "input_us_p50", Median(input));
            report.Number(prefix + "input_us_max", input.Max());
            report.Number(prefix + "layout_us_p50", Median(layout));
            report.Number(prefix + "layout_us_max", layout.Max());
            report.Number(prefix + "after_us_p50", Median(after));
            report.Number(prefix + "after_us_max", after.Max());
            report.Number(prefix + "frame_us_p50", Median(draw));
            report.Number(prefix + "frame_us_max", draw.Max());
            int layouts = _layouts;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Frame(step++ % 2 == 0 ? first : second);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            report.Number(prefix + "bytes_per_frame", (double)bytes / Frames);
            report.Number(prefix + "layouts_per_frame", (double)(_layouts - layouts) / Frames);
        }

        // A frame of Right or Left in turn at 900, the focus moved between the last two crumbs: its median time, input and frame,
        // over the samples; then its bytes over 1,000 frames.
        public void WriteArrow(Report report)
        {
            Frame(900);
            _input.SetActive(true);
            NodeHandle last = Button(Crumbs - 1);
            NodeHandle before = Button(Crumbs - 2);
            if (!_tree.MainWindow.Focus.Focus(before))
            {
                throw new InvalidOperationException($"{_name}: the crumb before the last takes no focus.");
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
                bool right = step % 2 == 0;
                long start = Stopwatch.GetTimestamp();
                Arrow(step++);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                if (_tree.MainWindow.Focus.Focused != (right ? last : before))
                {
                    throw new InvalidOperationException($"{_name}: the arrow did not move the focus to the next crumb.");
                }
            }

            report.Number(_name + "_arrow_us_p50", Median(times));
            report.Number(_name + "_arrow_us_max", times.Max());
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Arrow(step++);
            }

            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            report.Number(_name + "_arrow_bytes_per_frame", (double)bytes / Frames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The number of crumbs a row of the width hides from the start: none when all fit; else the ones before those that fit,
        // from the last, beside the "…" button.
        private int Hidden(float width)
        {
            if (_widths.Sum() <= width)
            {
                return 0;
            }

            float used = _ellipsisWidth;
            for (int i = Crumbs - 1; i >= 0; i--)
            {
                used += _widths[i];
                if (used > width)
                {
                    return i + 1;
                }
            }

            return 0;
        }

        // The frame hid the number of crumbs its width gives, the first ones.
        private void Check(float width)
        {
            int expected = Hidden(width);
            for (int i = 0; i < Crumbs; i++)
            {
                if (_tree.Nodes.GetRef(_slots[i]).HidesSubtree != (i < expected))
                {
                    throw new InvalidOperationException($"{_name}: at {width} crumb {i + 1} is hidden against the {expected} the width gives.");
                }
            }

            if (_state.HiddenCountValue != expected && _name == "row")
            {
                throw new InvalidOperationException($"{_name}: at {width} the row counts {_state.HiddenCountValue} hidden, not {expected}.");
            }
        }

        // The button of the crumb at a place: the slot's first child.
        private NodeHandle Button(int index) => _tree.Nodes.GetRef(_slots[index]).FirstChild;

        // row: the slots by hand, each a label and a ">" after it, the last one's hidden and the last crumb kept.
        private Element MakeRow()
        {
            var slots = new Element[Crumbs + 1];
            slots[0] = Row(Row(Elements.Text("…")).Focusable(), Elements.Text(">")).OverflowButton();
            for (int i = 0; i < Crumbs; i++)
            {
                string label = $"Folder {i + 1}";
                Element separator = Elements.Text(">");
                if (i == Crumbs - 1)
                {
                    _tree.SetStyle(separator.Node, _tree.Nodes.GetRef(separator.Node).Layout.Style with { Hidden = true });
                }

                slots[i + 1] = Row(Label(() => label).Focusable(), separator);
            }

            slots[Crumbs] = slots[Crumbs].OverflowKeep(Signal.Create(true));
            Element row = Row(slots).OverflowItems(_state, OverflowFrom.Start).MinWidth(0);
            _row = row.Node;
            return row;
        }

        // bar: Primitive.BreadcrumbBar of the 20 items, the same look, separator, and "…" text.
        private Element MakeBar()
        {
            var items = new string[Crumbs];
            for (int i = 0; i < Crumbs; i++)
            {
                items[i] = $"Folder {i + 1}";
            }

            Element bar = Primitive.BreadcrumbBar<string>(
                Signal.Create<IReadOnlyList<string>>(items),
                static look => Label(() => look.Item.Get()),
                static (_, _) => { },
                new BreadcrumbBarOptions { Separator = static () => Elements.Text(">") }
            );
            _row = bar.Node;
            return bar;
        }

        private void Arrow(int step)
        {
            Key key = step % 2 == 0 ? Key.Right : Key.Left;
            _ = _input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            _frames.RunFrame();
        }

        // A new width of the window's root, which asks for a layout.
        private void Resize(float width) => Invalidation.NotifyWindowResized(_tree, _root, new Size(width, 600));

        private void Frame(float width)
        {
            Resize(width);
            _frames.RunFrame();
            Check(width);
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
