using System.Diagnostics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of placing open popups against their anchors (design §7.3, "Placement"; row B6, "The side it was placed on"): 100
// popups of PopupShowMode.Transient, which close none of the others, each a 40 x 20 box below a 20 x 20 anchor; the anchors in a row
// after a spacer, in a window of 1,920 x 1,080 with no text and no GPU. Each timed frame changes the spacer's width between 10 and 20,
// so that the layout moves every anchor and the frame places every popup again. The scene compiles on main too, so that main's
// placement and the branch's are timed by the same code.
//
// Figures: frame_us_p50 and frame_us_min, of 301 frames after 300 unmeasured; bytes, of 1,000 frames each counted around its
// change and its frame. Each frame is checked to move the first popup.
internal static class PopupPlaceCost
{
    private const int Popups = 100;
    private const int Samples = 301;
    private const int Warmup = 300;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("popup-place");
        using var scene = new PopupPlaceScene();
        report.Number("popups", Popups);
        for (int i = 0; i < Warmup; i++)
        {
            scene.Step();
        }

        var times = new double[Samples];
        for (int i = 0; i < Samples; i++)
        {
            long start = Stopwatch.GetTimestamp();
            scene.Step();
            times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }

        Array.Sort(times);
        report.Number("frame_us_p50", times[Samples / 2]);
        report.Number("frame_us_min", times[0]);
        long bytes = 0;
        for (int i = 0; i < Frames; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            scene.Step();
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        report.Number("bytes", bytes);
        return 0;
    }

    private sealed class PopupPlaceScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(static () => new NoGlyphs());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Signal<bool> _open = Signal.Create(false);
        private Element _spacer;
        private bool _wide;

        public PopupPlaceScene()
        {
            _tree = new UiTree();
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            var options = new PopupOptions { ShowMode = PopupShowMode.Transient };
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    _spacer = Box().Width(10).Height(20);
                    var children = new Element[Popups + 1];
                    children[0] = _spacer;
                    for (int i = 1; i <= Popups; i++)
                    {
                        children[i] = Box().Width(18).Height(20).Popup(_open, static () => Box().Width(40).Height(20), options);
                    }

                    _tree.AppendChild(root, Row(children).Gap(1).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1_920, 1_080), 1);
            _open.Set(true);
            for (int i = 0; i < 3; i++)
            {
                _frames.RunFrame();
            }

            if (_tree.MainWindow.Popups.Opened.Count != Popups)
            {
                throw new InvalidOperationException($"{_tree.MainWindow.Popups.Opened.Count} popups are open, not {Popups}.");
            }
        }

        // One frame: the spacer's width changed, the layout run, and every popup placed again; checked to move the first popup.
        public void Step()
        {
            PopupHandle first = _tree.MainWindow.Popups.Opened[0];
            float before = _tree.GetRect(first.Frame).X;
            _wide = !_wide;
            _tree.SetStyle(_spacer.Node, _tree.Nodes.GetRef(_spacer.Node).Layout.Style with { Width = Length.Px(_wide ? 20 : 10) });
            _frames.RunFrame();
            if (_tree.GetRect(first.Frame).X == before)
            {
                throw new InvalidOperationException("The frame did not place the popups again.");
            }
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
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

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("The scene draws no glyph.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) =>
            throw new InvalidOperationException("The scene draws no glyph.");
    }
}
