using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a teaching tip (row B6's fourth PR, design §13.1, "The status and notification group", "TeachingTip"): 1,000 buttons
// (Primitive.Button over a text of their number, 96 x 32) in 50 rows of 20, in a window of 1,920 x 1,600 with text by DirectWrite and
// no GPU. Button 500 holds a teaching tip, and the root column a teaching tip with no target; each has the content of a title and a
// text, and the defaults: no light dismiss, so its close button, no motion. Each is opened and closed by its signal, one at a time.
//
// Figures:
// - open and close (target, the one on button 500; root_, the one with no target): the frame that opens it and the one that closes
//   it, timed in three stages as the popup-kinds and toast scenes do: the change (the signal written, which opens the popup and
//   makes its part), the layout pass, and the rest of the frame (the window's list and the popup's built, their glyphs resolved). 31
//   after 3 unmeasured; the bytes of the three stages of one, counted around them.
// - a frame of the pointer moved between buttons 501 and 502 with the targeted one open, and with none open (none_), 31 timed after
//   100 unmeasured, and the bytes of 1,000 such frames.
internal static class TeachingTipCost
{
    private const int Samples = 31;
    private const int Warmup = 3;
    private const int Frames = 1_000;
    private const int Buttons = 1_000;
    private const int PerRow = 20;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("teaching-tip");
        using var scene = new TipScene();
        report.Number("buttons", Buttons);
        Measure(report, scene, scene.Targeted, "target");
        Measure(report, scene, scene.Rooted, "root");

        (double noneUs, long noneBytes) = scene.TimeHovers();
        report.Number("none_hover_frame_us_p50", noneUs);
        report.Number("none_hover_bytes", noneBytes);
        _ = scene.Time(scene.Targeted, true);
        (double shownUs, long shownBytes) = scene.TimeHovers();
        report.Number("open_hover_frame_us_p50", shownUs);
        report.Number("open_hover_bytes", shownBytes);
        _ = scene.Time(scene.Targeted, false);
        return 0;
    }

    private static void Measure(Report report, TipScene scene, Signal<bool> tip, string name)
    {
        var open = new double[3, Samples];
        var close = new double[3, Samples];
        long openBytes = 0;
        long closeBytes = 0;
        for (int i = -Warmup; i < Samples; i++)
        {
            (double c, double l, double d, long ob) = scene.Time(tip, true);
            (double cc, double cl, double cd, long cb) = scene.Time(tip, false);
            if (i >= 0)
            {
                (open[0, i], open[1, i], open[2, i]) = (c, l, d);
                (close[0, i], close[1, i], close[2, i]) = (cc, cl, cd);
                openBytes = ob;
                closeBytes = cb;
            }
        }

        report.Number(name + "_open_change_us_p50", Median(open, 0));
        report.Number(name + "_open_layout_us_p50", Median(open, 1));
        report.Number(name + "_open_draw_stage_us_p50", Median(open, 2));
        report.Number(name + "_open_bytes", openBytes);
        report.Number(name + "_close_change_us_p50", Median(close, 0));
        report.Number(name + "_close_layout_us_p50", Median(close, 1));
        report.Number(name + "_close_draw_stage_us_p50", Median(close, 2));
        report.Number(name + "_close_bytes", closeBytes);
    }

    private static double Median(double[,] values, int stage)
    {
        var row = new double[Samples];
        for (int i = 0; i < Samples; i++)
        {
            row[i] = values[stage, i];
        }

        Array.Sort(row);
        return row[Samples / 2];
    }

    private sealed class TipScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Element[] _buttons = new Element[Buttons];
        private int _step;

        public TipScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                // The close button reads the primitives' strings of the locale, where the teaching tip is declared.
                _scope = Scope.Create(() => _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), () => Column(Rows())).Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(1_920, 1_600), 1);
            _frames.RunFrame();
        }

        public Signal<bool> Targeted { get; } = Signal.Create(false);

        public Signal<bool> Rooted { get; } = Signal.Create(false);

        // The microseconds of the signal's write, of the layout pass after it, and of the rest of the frame, and the bytes of the
        // three.
        public (double Change, double Layout, double Draw, long Bytes) Time(Signal<bool> tip, bool open)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            tip.Set(open);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (_tree.MainWindow.Popups.Count != (open ? 1 : 0))
            {
                throw new InvalidOperationException(open ? "The teaching tip did not open." : "The teaching tip did not close.");
            }

            return (Us(start, changed), Us(changed, laidOut), Us(laidOut, end), bytes);
        }

        // The median microseconds of a frame of the pointer moved between buttons 501 and 502, and the bytes of 1,000 after a
        // warm-up.
        public (double Us, long Bytes) TimeHovers()
        {
            for (int i = 0; i < 100; i++)
            {
                Hover();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Hover();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            // The median first: its sort allocates the first time, and is not a frame's.
            Array.Sort(times);
            double median = times[Samples / 2];
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Frames; i++)
            {
                Hover();
            }

            return (median, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The rows of buttons, button 500 with its teaching tip, and the teaching tip with no target after them.
        private Element[] Rows()
        {
            var rows = new Element[(Buttons / PerRow) + 1];
            for (int row = 0; row < Buttons / PerRow; row++)
            {
                var line = new Element[PerRow];
                for (int column = 0; column < PerRow; column++)
                {
                    int index = (row * PerRow) + column;
                    Element button = Primitive
                        .Button(index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), static () => { })
                        .Width(96)
                        .Height(32);
                    line[column] = _buttons[index] = index == 500 ? button.TeachingTip(Targeted, Content) : button;
                }

                rows[row] = Row(line);
            }

            rows[^1] = TeachingTip(Rooted, Content);
            return rows;
        }

        private static Element Content() =>
            Column(DialogTitle(Elements.Text("Save your work")), Elements.Text("Press here to keep the file on the disk."));

        private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

        // A frame of the pointer moved to the next of buttons 501 and 502.
        private void Hover()
        {
            Element target = _buttons[501 + (_step++ & 1)];
            (int x, int y) = Center(target);
            _input.Handle(
                new PointerInput(
                    PointerInputKind.Move,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
            _frames.RunFrame();
            if ((_tree.Nodes.GetRef(target.Node).Pseudo & PseudoState.Hovered) == 0)
            {
                throw new InvalidOperationException("The button did not take the hover.");
            }
        }

        private (int X, int Y) Center(Element element)
        {
            Rect rect = _tree.GetRect(element.Node);
            float x = rect.X + (rect.Width / 2);
            float y = rect.Y + (rect.Height / 2);
            for (NodeHandle parent = _tree.Nodes.GetRef(element.Node).Parent; !parent.IsNone; parent = _tree.Nodes.GetRef(parent).Parent)
            {
                Rect box = _tree.GetRect(parent);
                x += box.X;
                y += box.Y;
            }

            return ((int)x, (int)y);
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
