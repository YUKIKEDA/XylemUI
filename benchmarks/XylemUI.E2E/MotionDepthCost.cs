using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of an indeterminate motion's look whether its part is seen (Issue #2506, PR #2552): indeterminate Fluent progress rings
// of 32 under 30 nested boxes, in a window of 1,920 x 1,600 with text by DirectWrite and no GPU, in the light theme. The sides:
// one ring (one_), 100 rings in one row at the bottom of the 30 boxes (shared_), and 100 rings each at the bottom of its own 30 boxes
// (apart_), the 100 chains side by side in one row.
//
// Each side runs frames 16 ms apart on a clock the scene moves:
// - tick_us_p50: the median microseconds of the window's animation tick run alone after the clock's move, 201 after 100 unmeasured:
//   where each motion asks whether its part is seen
// - frame_us_p50: the median microseconds of a frame, 201 after 100 unmeasured
// - bytes: the bytes of 1,000 such frames, each counted around its clock move and frame
// --reverse runs the sides in the reverse order, so that rounds can alternate the order (.cursor/rules/bench.mdc).
internal static class MotionDepthCost
{
    private const int Samples = 201;
    private const int Warmup = 100;
    private const int Frames = 1_000;
    private const int Depth = 30;
    private const int Many = 100;

    public static int Run(bool reverse)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("motion-depth");
        report.Number("depth", Depth);
        string[] sides = ["one", "shared", "apart"];
        if (reverse)
        {
            Array.Reverse(sides);
        }

        foreach (string side in sides)
        {
            using var scene = new DepthScene(side);
            (double tick, double frame, long bytes) = scene.Time();
            report.Number(side + "_tick_us_p50", tick);
            report.Number(side + "_frame_us_p50", frame);
            report.Number(side + "_bytes", bytes);
        }

        return 0;
    }

    private sealed class DepthScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;

        public DepthScene(string side)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            UiTree.Current = _tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element page = Localization.Provide(Signal.Create(CldrLocales.En), () =>
                        FluentTheme.Current.Provide(theme, () =>
                            side switch
                            {
                                "one" => Nest(Ring()),
                                "shared" => Nest(Row(Rings(Many))),
                                _ => Row(Chains(Many)),
                            }
                        )
                    );
                    _tree.AppendChild(root, page.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            _frames.Resize(new Size(1_920, 1_600), 1);
            _frames.RunFrame();
        }

        // The median microseconds of the animation tick run alone and of a frame, and the bytes of 1,000 frames.
        public (double Tick, double Frame, long Bytes) Time()
        {
            for (int i = 0; i < Warmup; i++)
            {
                Frame();
            }

            var ticks = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                _time.Now += TimeSpan.FromMilliseconds(16);
                long start = Stopwatch.GetTimestamp();
                _tree.MainWindow.Animations.Tick(_time.Now);
                ticks[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                _frames.RunFrame();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Frame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            return (Median(ticks), Median(times), bytes);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        private static Element Ring() => Fluent.ProgressRing(Signal.Create<double?>(null));

        private static Element[] Rings(int count)
        {
            var rings = new Element[count];
            for (int i = 0; i < count; i++)
            {
                rings[i] = Ring();
            }

            return rings;
        }

        private static Element[] Chains(int count)
        {
            var chains = new Element[count];
            for (int i = 0; i < count; i++)
            {
                chains[i] = Nest(Ring());
            }

            return chains;
        }

        // The element under 30 nested boxes.
        private static Element Nest(Element inner)
        {
            Element at = inner;
            for (int i = 0; i < Depth; i++)
            {
                at = Box(at);
            }

            return at;
        }

        private static double Median(double[] values)
        {
            Array.Sort(values);
            return values[values.Length / 2];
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
}
