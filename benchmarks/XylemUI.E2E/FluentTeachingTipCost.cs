using System.Diagnostics;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of building the lists of open Fluent teaching tips (row B6; design §13.1, "状態と知らせの組", "テーマ", the tail): 100
// Fluent teaching tips, open, each below an 18 x 20 anchor (the default placement) with a 40 x 20 box for content and light dismiss
// on, so with no close button and no text; the anchors in a row after a spacer, in a window of 1,920 x 1,080 with no glyphs and no
// GPU, in the light theme and the English locale. Each timed frame changes the spacer's width between 10 and 20, so that the layout
// moves every anchor, the window's list is built again, and with it the list of every teaching tip, which draws its tail. The frames
// are 16 ms apart on a clock the scene moves, so the tips' motion has ended before the first timed frame. The scene compiles on main
// too, where the teaching tip has no tail, so that main and the branch are timed by the same code.
//
// Figures: frame_us_p50 and frame_us_min, of 301 frames after 300 unmeasured; bytes, of 1,000 frames each counted around its
// change and its frame. Each frame is checked to move the first teaching tip and to build the window's list and every tip's.
internal static class FluentTeachingTipCost
{
    private const int Tips = 100;
    private const int Samples = 301;
    private const int Warmup = 300;
    private const int Frames = 1_000;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("fluent-teaching-tip");
        using var scene = new TipScene();
        report.Number("tips", Tips);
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

    private sealed class TipScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(static () => new NoGlyphs());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Signal<bool> _open = Signal.Create(false);
        private Element _spacer;
        private bool _wide;

        public TipScene()
        {
            _tree = new UiTree();
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            var options = new TeachingTipOptions { IsLightDismissEnabled = true };
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element tips = Localization.Provide(Signal.Create(CldrLocales.En), () =>
                        FluentTheme.Current.Provide(theme, () => Anchors(options))
                    );
                    _tree.AppendChild(root, tips.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1_920, 1_080), 1);
            _open.Set(true);
            for (int i = 0; i < 60; i++)
            {
                Frame();
            }

            if (_tree.MainWindow.Popups.Opened.Count != Tips)
            {
                throw new InvalidOperationException($"{_tree.MainWindow.Popups.Opened.Count} teaching tips are open, not {Tips}.");
            }
        }

        // One frame: the spacer's width changed, the layout run, every teaching tip placed again and its list built; checked to move
        // the first teaching tip and to build the 101 lists.
        public void Step()
        {
            PopupHandle first = _tree.MainWindow.Popups.Opened[0];
            float before = _tree.GetRect(first.Frame).X;
            int builds = _frames.Builds;
            _wide = !_wide;
            _tree.SetStyle(_spacer.Node, _tree.Nodes.GetRef(_spacer.Node).Layout.Style with { Width = Length.Px(_wide ? 20 : 10) });
            Frame();
            if (_tree.GetRect(first.Frame).X == before)
            {
                throw new InvalidOperationException("The frame did not place the teaching tips again.");
            }

            if (_frames.Builds - builds != Tips + 1)
            {
                throw new InvalidOperationException($"The frame built {_frames.Builds - builds} lists, not {Tips + 1}.");
            }
        }

        public void Dispose()
        {
            _open.Set(false);
            Frame();
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        // The spacer and the anchors, each with its teaching tip, in a row.
        private Element Anchors(TeachingTipOptions options)
        {
            _spacer = Box().Width(10).Height(20);
            var children = new Element[Tips + 1];
            children[0] = _spacer;
            for (int i = 1; i <= Tips; i++)
            {
                children[i] = Fluent.TeachingTip(Box().Width(18).Height(20), _open, static () => Box().Width(40).Height(20), options);
            }

            return Row(children).Gap(1);
        }

        private void Frame()
        {
            _time.Now += TimeSpan.FromMilliseconds(16);
            _frames.RunFrame();
        }
    }

    // A clock that moves only when the scene moves it.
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

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("The scene draws no glyph.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) =>
            throw new InvalidOperationException("The scene draws no glyph.");
    }
}
