using System.Diagnostics;
using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of running transitions on a window's frames (design §2.14, "Transitions"; Issue #1165), with no GPU, in a window of
// 400 x 300: a column of 1,000 boxes, of which the first N follow their background, text color, opacity, corner radii, and shadow
// over an hour along a linear curve, so that every value is on its way for the whole measurement. After a first frame the five
// values of each box are changed at once. Each sample moves the clock by 16 ms and times one whole frame: the animation list's move
// and the build of the lists, where the values are mixed. The move is not timed apart, as the "animations" scene does: a transition
// that is moved without being drawn after it ends at its targets (NodeTransitions.Tick). 2,001 samples after 20 unmeasured; the
// median and the 90th percentile are reported.
internal static class TransitionCost
{
    private const int Boxes = 1_000;
    private const int Samples = 2_001;
    private const int Warmup = 20;

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("transitions");
        foreach (int count in new[] { 100, 1_000 })
        {
            using var scene = new TransitionScene(count);
            (double frame, double frame90) = scene.Time();
            report.Number($"frame_us_p50_{count}", frame);
            report.Number($"frame_us_p90_{count}", frame90);
        }

        return 0;
    }

    private sealed class TransitionScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly StepClock _time = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Signal<bool> _moved = Signal.Create(false);

        public TransitionScene(int moving)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            Color black = Color.FromRgb(0x000000);
            Color white = Color.FromRgb(0xFFFFFF);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var boxes = new Element[Boxes];
                    var hour = TimeSpan.FromHours(1);
                    var background = Computed.Create(() => new Paint(_moved.Get() ? white : black));
                    var text = Computed.Create(() => _moved.Get() ? black : white);
                    var opacity = Computed.Create(() => _moved.Get() ? 0.25f : 1f);
                    var radii = Computed.Create(() => new CornerRadii(_moved.Get() ? 0 : 8));
                    var shadow = Computed.Create(() => (BoxShadow?)new BoxShadow(black, Vector2.Zero, _moved.Get() ? 0 : 4));
                    for (int i = 0; i < Boxes; i++)
                    {
                        Element box = Box().Height(0.25f).Width(100).Background(new Paint(Color.FromRgb(0x808080)));
                        if (i < moving)
                        {
                            box = box.Bind(NodeProperties.Background, background)
                                .Bind(NodeProperties.Foreground, text)
                                .Bind(NodeProperties.Opacity, opacity)
                                .Bind(NodeProperties.CornerRadius, radii)
                                .Bind(NodeProperties.Shadow, shadow)
                                .Transition(NodeProperties.Background, hour)
                                .Transition(NodeProperties.Foreground, hour)
                                .Transition(NodeProperties.Opacity, hour)
                                .Transition(NodeProperties.CornerRadius, hour)
                                .Transition(NodeProperties.Shadow, hour);
                        }

                        boxes[i] = box;
                    }

                    _tree.AppendChild(root, Column(boxes).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(400, 300), 1);
            _frames.RunFrame();
            _moved.Set(true);
        }

        // The median and the 90th percentile of the frame, in microseconds.
        public (double Frame, double Frame90) Time()
        {
            var frames = new double[Samples];
            for (int i = -Warmup; i < Samples; i++)
            {
                _time.Now += TimeSpan.FromMilliseconds(16);
                long frameStart = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long frameEnd = Stopwatch.GetTimestamp();
                if (i >= 0)
                {
                    frames[i] = Stopwatch.GetElapsedTime(frameStart, frameEnd).TotalMicroseconds;
                }
            }

            if (_tree.MainWindow.Animations.Count == 0)
            {
                throw new InvalidOperationException("The transitions ended before the measurement did.");
            }

            Array.Sort(frames);
            return (frames[Samples / 2], frames[Samples * 9 / 10]);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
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
        public GlyphBox Measure(in GlyphKey glyph) => throw new InvalidOperationException("No glyph is drawn.");

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) => throw new InvalidOperationException("No glyph is drawn.");
    }
}
