using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of an indeterminate progress ring on a window's steady frames (row B6, before its design PR; design §13.1, "状態と知らせ
// の組", the indeterminate motion): 1,000 buttons (Primitive.Button over a text of their number, 96 x 32, with a hovered look) in 50
// rows of 20, as the popup-kinds scene has them, in a window of 1,920 x 1,600 with text by DirectWrite and no GPU. With ring, a box
// of 32 x 32 before the rows draws an arc of 270 degrees that turns with an Animation moving over an hour: the way a theme would draw
// the ring until row B6's Progress exists. An effect reads the animation's value and swaps the box's draw function (as the dial's
// face of Theme.Fluent does), so that the box draws again; layout is not touched.
//
// Each scene runs frames 16 ms apart on a clock the scene moves:
// - frame: the median microseconds of a frame (the animation list's move, the effect, and the frame), 201 after 100 unmeasured
// - bytes: the bytes of 1,000 such frames, each counted around its clock move and frame
// - window_builds: the builds of the window's display list in those 1,000 frames
// - layout_us_p50: the median of the layout pass run alone after the animation's move (0 nodes to lay out is the claim)
// Without the ring (none_), nothing changes between frames: the frame of a window at rest. --ring-first runs the ring's scene first, so that
// rounds can alternate the order (.cursor/rules/bench.mdc).
internal static class ProgressRingCost
{
    private const int Samples = 201;
    private const int Warmup = 100;
    private const int Frames = 1_000;
    private const int Buttons = 1_000;
    private const int PerRow = 20;

    public static int Run(bool ringFirst)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("progress-ring");
        report.Number("buttons", Buttons);
        foreach (bool ring in ringFirst ? new[] { true, false } : new[] { false, true })
        {
            string prefix = ring ? "ring_" : "none_";
            using var scene = new RingScene(ring);
            (double frame, long bytes, int builds, double layout) = scene.Time();
            report.Number(prefix + "frame_us_p50", frame);
            report.Number(prefix + "bytes", bytes);
            report.Number(prefix + "window_builds", builds);
            report.Number(prefix + "layout_us_p50", layout);
        }

        return 0;
    }

    private sealed class RingScene : IDisposable
    {
        private static readonly PaintStyle Look = new() { Background = new Paint(Color.FromRgb(0x336699)) };
        private static readonly Paint Arc = new(Color.FromRgb(0x0F6CBD));

        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Animation? _animation;
        private readonly DrawFunc _one;
        private readonly DrawFunc _other;
        private Element _ring;
        private bool _flip;
        private float _angle;

        public RingScene(bool ring)
        {
            _one = Draw;
            _other = DrawAgain;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                Animation? animation = null;
                _scope = Scope.Create(() =>
                {
                    var rows = new Element[(Buttons / PerRow) + (ring ? 1 : 0)];
                    int first = 0;
                    if (ring)
                    {
                        animation = Animation.Create(TimeSpan.FromHours(1));
                        Animation moving = animation;
                        _ring = Box().Width(32).Height(32).Draw(_one);
                        _ = Effect.Create(() =>
                        {
                            // One turn a second: an hour's move is 3,600 turns.
                            _angle = (moving.Value.Get() * 3_600f * 360f) % 360f;
                            _flip = !_flip;
                            _ = _ring.Draw(_flip ? _other : _one);
                        });
                        rows[0] = Row(_ring);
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
                _animation = animation;
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1_920, 1_600), 1);
            _frames.RunFrame();
            _animation?.AnimateTo(1);
        }

        // The median microseconds of a frame, the bytes and the window's list builds of 1,000 frames, and the median microseconds of
        // the layout pass run alone after the animation's move.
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

        private void Draw(DrawingContext context, Rect box) => Paint(context, box);

        private void DrawAgain(DrawingContext context, Rect box) => Paint(context, box);

        // An arc of 270 degrees, 3 thick, starting at the turning angle.
        private void Paint(DrawingContext context, Rect box)
        {
            float radius = (Math.Min(box.Width, box.Height) / 2) - 2;
            context.DrawArc(box.X + (box.Width / 2), box.Y + (box.Height / 2), radius, _angle, 270, new Stroke(Arc, 3, LineCap.Round));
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
