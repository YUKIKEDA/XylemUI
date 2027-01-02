using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the Fluent looks that move on every frame (row B6's sixth implementation PR; design §13.1, "状態と知らせの組", "テーマ"):
// the 1,000 buttons of the progress-ring scene (ProgressRingCost.cs), in a window of 1,920 x 1,600 with text by DirectWrite and no GPU,
// with one of: nothing (none_), an indeterminate Fluent progress ring of 32 (ring_), an indeterminate Fluent progress bar 300 wide
// (bar_), or a Fluent skeleton of a circle of 32 and a rectangle 300 x 12 that shimmer (skeleton_), in the light theme. Each part
// moves its look through the progress's phase or the skeleton's shared clock and swaps its draw function; layout is not touched.
//
// Each side runs frames 16 ms apart on a clock the scene moves:
// - frame: the median microseconds of a frame, 201 after 100 unmeasured
// - bytes: the bytes of 1,000 such frames, each counted around its clock move and frame
// - window_builds: the builds of the window's display list in those 1,000 frames
// - layout_us_p50: the median of the layout pass run alone after the clock's move (0 nodes to lay out is the claim)
// --reverse runs the sides in the reverse order, so that rounds can alternate the order (.cursor/rules/bench.mdc).
internal static class FluentStatusCost
{
    private const int Samples = 201;
    private const int Warmup = 100;
    private const int Frames = 1_000;
    private const int Buttons = 1_000;
    private const int PerRow = 20;

    public static int Run(bool reverse)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("fluent-status");
        report.Number("buttons", Buttons);
        string[] sides = ["none", "ring", "bar", "skeleton"];
        if (reverse)
        {
            Array.Reverse(sides);
        }

        foreach (string side in sides)
        {
            using var scene = new StatusScene(side);
            (double frame, long bytes, int builds, double layout) = scene.Time();
            report.Number(side + "_frame_us_p50", frame);
            report.Number(side + "_bytes", bytes);
            report.Number(side + "_window_builds", builds);
            report.Number(side + "_layout_us_p50", layout);
        }

        return 0;
    }

    private sealed class StatusScene : IDisposable
    {
        private static readonly PaintStyle Look = new() { Background = new Paint(Color.FromRgb(0x336699)) };

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;

        public StatusScene(string side)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // The English locale and the light theme, as the Fluent input scene provides them (FluentInputsCost.cs).
                    Func<Element>? make = side switch
                    {
                        "ring" => static () => Fluent.ProgressRing(Signal.Create<double?>(null)),
                        "bar" => static () => Fluent.ProgressBar(Signal.Create<double?>(null)).Width(300),
                        "skeleton" => static () =>
                            Fluent.Skeleton(Row(Fluent.SkeletonItem(SkeletonShape.Circle, 32), Fluent.SkeletonItem(size: 12).Width(300)).Gap(8)),
                        _ => null,
                    };
                    Element? part = make is null
                        ? null
                        : Localization.Provide(Signal.Create(CldrLocales.En), () => FluentTheme.Current.Provide(theme, make));
                    var rows = new Element[(Buttons / PerRow) + (part is null ? 0 : 1)];
                    int first = 0;
                    if (part is { } given)
                    {
                        rows[0] = Row(given);
                        first = 1;
                    }

                    for (int row = 0; row < Buttons / PerRow; row++)
                    {
                        var line = new Element[PerRow];
                        for (int column = 0; column < PerRow; column++)
                        {
                            int index = (row * PerRow) + column;
                            line[column] = Primitive
                                .Button(index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), static () => { })
                                .Width(96)
                                .Height(32)
                                .Hovered(Look);
                        }

                        rows[first + row] = Row(line);
                    }

                    _tree.AppendChild(root, Column(rows).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1_920, 1_600), 1);
            _frames.RunFrame();
        }

        // The median microseconds of a frame, the bytes and the window's list builds of 1,000 frames, and the median microseconds of
        // the layout pass run alone after the clock's move.
        public (double Us, long Bytes, int Builds, double Layout) Time()
        {
            for (int i = 0; i < Warmup; i++)
            {
                Frame();
            }

            var times = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                Frame();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            }

            int builds = _frames.MainBuilds;
            long bytes = 0;
            for (int i = 0; i < Frames; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                Frame();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            builds = _frames.MainBuilds - builds;
            var layouts = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                _time.Now += TimeSpan.FromMilliseconds(16);
                _tree.MainWindow.Animations.Tick(_time.Now);
                long start = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                layouts[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                _frames.RunFrame();
            }

            return (Median(times), bytes, builds, Median(layouts));
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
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
