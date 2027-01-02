using System.Diagnostics;
using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The frame of a scroll container whose position moves (row I2, design §7, "Gestures", the box's zoom), with no GPU, in a window of
// 400 x 300: the container fills it, and holds a column of 1,000 boxes 400 x 10 with a background. Each sample sets the position 3
// pixels further down, by turns over the first 1,000 pixels, and runs a frame, which draws the boxes moved with no layout. The setup
// given to Run can make the container zoom (on the branch of row I2); with none, the container is the plain one main has.
internal static class ScrollFrameCost
{
    private const int Boxes = 1_000;
    private const int Samples = 2_001;

    public static int Run(Action<UiTree, NodeHandle, ScrollState>? setup)
    {
        UiThread.Initialize();
        using var report = new Report("scroll-frames");
        report.Text("zoom", setup is null ? "no" : "yes");
        using var scene = new ScrollScene(setup);
        report.Number("frame_us_p50", scene.Time(Samples));
        return 0;
    }

    private sealed class ScrollScene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly StepClock _time = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _state;

        public ScrollScene(Action<UiTree, NodeHandle, ScrollState>? setup)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            NodeHandle container = default;
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    var boxes = new Element[Boxes];
                    for (int i = 0; i < Boxes; i++)
                    {
                        boxes[i] = Box().Height(10).Width(400).Background(new Paint(Color.FromRgb(0x808080u + (uint)i)));
                    }

                    Element box = Box(Column(boxes)).Width(400).Height(300).Overflow(Overflow.Visible, Overflow.Scroll);
                    container = box.Node;
                    _tree.AppendChild(root, box.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _state = _tree.ScrollStateFor(container);
            setup?.Invoke(_tree, container, _state);
            _frames.Resize(new Size(400, 300), 1);
        }

        // The median of the frames, in microseconds, each 16 ms after the one before and after a move of the position.
        public double Time(int samples)
        {
            var frames = new double[samples];
            for (int i = -50; i < samples; i++)
            {
                _ = _state.SetOffset(new Vector2(0, ((i + 50) * 3) % 1_000));
                _time.Now += TimeSpan.FromMilliseconds(16);
                long start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                if (i >= 0)
                {
                    frames[i] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                }
            }

            Array.Sort(frames);
            return frames[samples / 2];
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
