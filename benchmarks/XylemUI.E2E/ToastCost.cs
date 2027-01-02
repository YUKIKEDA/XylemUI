using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a toast (row B6's third PR, design §13.1, "The status and notification group", "How it is checked"): 1,000 buttons
// (Primitive.Button over a text of their number, 96 x 32) in 50 rows of 20, in a window of 1,920 x 1,600 with text by DirectWrite and
// no GPU, with a toast host whose panel is the toast's own row (no paint). A toast of a title and a message, with no action and a
// time of an hour, so that its timer does not fire in the run, is shown and closed by its handle, one at a time.
//
// Figures:
// - show: the frame that shows the toast, timed in three stages as the popup-kinds scene does: the change (ToastHost.Show, which
//   opens the popup and makes its part), the layout pass, and the rest of the frame (the window's list and the popup's built, their
//   glyphs resolved). 31 after 3 unmeasured, each closed after it; the bytes of the three stages of one show, counted around them.
// - close: the frame that closes it (ToastHandle.Close), timed and counted the same way.
// - a frame of the pointer moved between buttons 501 and 502 with the toast shown, and with none (none_), 31 timed after 100
//   unmeasured, and the bytes of 1,000 such frames: a toast that waits for its time adds no work to a frame.
internal static class ToastCost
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

        // ToastHost.Show needs the UI thread's context. Nothing posts to it in this run: no toast waits behind another, and no timer
        // falls due.
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        using var report = new Report("toast");
        using var scene = new ToastScene();
        report.Number("buttons", Buttons);

        var show = new double[3, Samples];
        var close = new double[3, Samples];
        long showBytes = 0;
        long closeBytes = 0;
        for (int i = -Warmup; i < Samples; i++)
        {
            (double c, double l, double d, long sb) = scene.TimeShow();
            (double cc, double cl, double cd, long cb) = scene.TimeClose();
            if (i >= 0)
            {
                (show[0, i], show[1, i], show[2, i]) = (c, l, d);
                (close[0, i], close[1, i], close[2, i]) = (cc, cl, cd);
                showBytes = sb;
                closeBytes = cb;
            }
        }

        report.Number("show_change_us_p50", Median(show, 0));
        report.Number("show_layout_us_p50", Median(show, 1));
        report.Number("show_draw_stage_us_p50", Median(show, 2));
        report.Number("show_bytes", showBytes);
        report.Number("close_change_us_p50", Median(close, 0));
        report.Number("close_layout_us_p50", Median(close, 1));
        report.Number("close_draw_stage_us_p50", Median(close, 2));
        report.Number("close_bytes", closeBytes);

        (double noneUs, long noneBytes) = scene.TimeHovers();
        report.Number("none_hover_frame_us_p50", noneUs);
        report.Number("none_hover_bytes", noneBytes);
        _ = scene.TimeShow();
        (double shownUs, long shownBytes) = scene.TimeHovers();
        report.Number("shown_hover_frame_us_p50", shownUs);
        report.Number("shown_hover_bytes", shownBytes);
        _ = scene.TimeClose();
        return 0;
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

    private sealed class ToastScene : IDisposable
    {
        private static readonly ToastRequest Request = new("Saved") { Message = "The file was saved.", Duration = TimeSpan.FromHours(1) };

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly Element[] _buttons = new Element[Buttons];
        private ToastHost? _host;
        private ToastHandle? _shown;
        private int _step;

        public ToastScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var rows = new Element[Buttons / PerRow];
                    for (int row = 0; row < rows.Length; row++)
                    {
                        var line = new Element[PerRow];
                        for (int column = 0; column < PerRow; column++)
                        {
                            int index = (row * PerRow) + column;
                            line[column] = _buttons[index] = Primitive
                                .Button(index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), static () => { })
                                .Width(96)
                                .Height(32);
                        }

                        rows[row] = Row(line);
                    }

                    // The close button reads the primitives' strings of the locale.
                    Func<Element> window = () =>
                    {
                        _host = Toasts.Use();
                        return Column(rows);
                    };
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), window).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(1_920, 1_600), 1);
            _frames.RunFrame();
        }

        // The microseconds of the show, of the layout pass after it, and of the rest of the frame, and the bytes of the three.
        public (double Change, double Layout, double Draw, long Bytes) TimeShow()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _shown = _host!.Show(Request);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(1, "The toast did not show.");
            return (Us(start, changed), Us(changed, laidOut), Us(laidOut, end), bytes);
        }

        // The same for the close by the handle.
        public (double Change, double Layout, double Draw, long Bytes) TimeClose()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _shown!.Close();
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Check(0, "The toast did not close.");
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

        private static double Us(long from, long to) => Stopwatch.GetElapsedTime(from, to).TotalMicroseconds;

        private void Check(int popups, string message)
        {
            if (_tree.MainWindow.Popups.Count != popups)
            {
                throw new InvalidOperationException(message);
            }
        }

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
