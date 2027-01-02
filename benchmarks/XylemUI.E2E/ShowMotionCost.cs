using System.Diagnostics;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The draw stage of parts on their way in or out (design §2.14, "Extending ShowMotion"; the review of PR #1414, O1), with no GPU
// and no text, in a window of 1,000 x 2,100. Three scenes, each with its own tree:
// - show: a column of 1,000 Shows of a 20 x 2 box, all made false at once.
// - popup: an anchor of 10 x 10 at the top with a popup below it of a column of 1,000 such boxes, opened (one popup: a popup that
//   opens closes the others that are not its parents).
// - stack: a column of 500 Primitive.Stacks of two 20 x 2 boxes, all moved to the other box at once (one panel out, one in).
// Each runs under a motion of an hour, linear, so that every part stays on its way for the whole measurement: fade (no offset,
// scale 1), slide (FadeSlide of (0, 8)), scale (a fade scaled from 0.9), and bysize (FadeSlideBySize of (0, 1)); to measure a build
// from before PR #1414, which has only the first two, the last two are taken out of a copy. A sample moves the clock by 16 ms, moves the animation list and lays out apart, and then times the
// frame: what is left of it is the draw stage (the lists of the window and of the popups built). 201 samples after 20 unmeasured;
// the bytes of 200 such frames are counted by stage (the list's move, the layout pass, and the frame), with the number of frames
// that allocated. The bytes of one
// NodeVisual are counted around 1,000 of them made.
internal static class ShowMotionCost
{
    private const int Samples = 201;
    private const int Warmup = 20;
    private const int Counted = 200;

    public static int Run()
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report("show-motion");
        report.Number("node_visual_bytes", NodeVisualBytes());
        foreach (string kind in new[] { "show", "popup", "stack" })
        {
            foreach ((string name, ShowMotion motion) in Motions())
            {
                using var scene = new MotionScene(kind, motion);
                (double draw, long[] bytes, bool moving) = scene.Time();
                report.Number($"{kind}_{name}_draw_stage_us_p50", draw);
                report.Number($"{kind}_{name}_tick_bytes", bytes[0]);
                report.Number($"{kind}_{name}_layout_bytes", bytes[1]);
                report.Number($"{kind}_{name}_frame_bytes", bytes[2]);
                report.Number($"{kind}_{name}_allocating_frames", bytes[3]);
                report.Number($"{kind}_{name}_moving", moving ? 1 : 0);
            }
        }

        return 0;
    }

    private static IEnumerable<(string Name, ShowMotion Motion)> Motions()
    {
        TimeSpan hour = TimeSpan.FromHours(1);
        yield return ("fade", ShowMotion.Fade(hour, Curve.Linear));
        yield return ("slide", ShowMotion.FadeSlide(0, 8, hour, Curve.Linear));
        yield return ("scale", ShowMotion.Fade(hour, Curve.Linear).Scale(0.9f));
        yield return ("bysize", ShowMotion.FadeSlideBySize(0, 1, hour, Curve.Linear));
    }

    private static double NodeVisualBytes()
    {
        var made = new object[1_000];
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < made.Length; i++)
        {
            made[i] = new NodeVisual();
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        GC.KeepAlive(made);
        return (after - before) / (double)made.Length;
    }

    private sealed class MotionScene : IDisposable
    {
        private const int Shows = 1_000;
        private const int Stacks = 500;

        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly UiTree _tree = new();
        private readonly StepClock _time = new();
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly Signal<bool> _on = Signal.Create(true);
        private readonly Signal<int> _selected = Signal.Create(0);
        private readonly List<Signal<bool>> _opens = [];
        private bool _counting;

        public MotionScene(string kind, ShowMotion motion)
        {
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(root, Column(Parts(kind, motion)).Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1_000, 2_100), 1);
            _frames.RunFrame();

            // Every part on its way: the shows out, the popups in, the stacks to the other box.
            _time.Now += TimeSpan.FromMilliseconds(16);
            if (kind == "stack")
            {
                _selected.Set(1);
            }
            else if (kind == "popup")
            {
                foreach (Signal<bool> open in _opens)
                {
                    open.Set(true);
                }
            }
            else
            {
                _on.Set(false);
            }
        }

        // The bytes of the counted frames by stage: the list's move, the layout pass, and the frame; and the number of frames that
        // allocated.
        public long[] StageBytes { get; } = new long[4];

        // The median of the draw stage in microseconds, the bytes of the counted frames by stage, and whether the parts were still
        // moving at the end.
        public (double Draw, long[] Bytes, bool Moving) Time()
        {
            for (int i = 0; i < Warmup; i++)
            {
                _ = Frame();
            }

            var draws = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                draws[i] = Frame();
            }

            // A background GC that the garbage of the scenes before started, whose mark ends in the counted span, adds up to about
            // 8 KB to the thread's count (Issue #332, .cursor/rules/bench.mdc): a blocking collection ends it first, untimed.
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
            _counting = true;
            for (int i = 0; i < Counted; i++)
            {
                _ = Frame();
            }

            _counting = false;
            Array.Sort(draws);
            return (draws[Samples / 2], StageBytes, _tree.MainWindow.Animations.Count > 0);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
        }

        private Element[] Parts(string kind, ShowMotion motion)
        {
            switch (kind)
            {
                case "show":
                {
                    var parts = new Element[Shows];
                    for (int i = 0; i < Shows; i++)
                    {
                        parts[i] = Show(_on, Bar, motion: motion);
                    }

                    return parts;
                }

                case "popup":
                {
                    _opens.Add(Signal.Create(false));
                    var options = new PopupOptions { Motion = motion };
                    return [Box().Width(10).Height(10).Popup(_opens[0], static () => Column(Bars()), options)];
                }

                default:
                {
                    var parts = new Element[Stacks];
                    IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([0, 1]);
                    var options = new StackOptions { Motion = motion };
                    for (int i = 0; i < Stacks; i++)
                    {
                        parts[i] = Primitive.Stack(items, static item => item, _selected, static _ => Bar(), options);
                    }

                    return parts;
                }
            }
        }

        private static Element[] Bars()
        {
            var bars = new Element[Shows];
            for (int i = 0; i < Shows; i++)
            {
                bars[i] = Bar();
            }

            return bars;
        }

        private static Element Bar() => Box().Height(2).Width(20).Background(new Paint(Color.FromRgb(0x808080)));

        // One sample: the clock moved by 16 ms, the animation list moved and the layout pass run apart, and the frame timed.
        private double Frame()
        {
            _time.Now += TimeSpan.FromMilliseconds(16);
            long first = _counting ? GC.GetAllocatedBytesForCurrentThread() : 0;
            _tree.MainWindow.Animations.Tick(_time.Now);
            long ticked = _counting ? GC.GetAllocatedBytesForCurrentThread() : 0;
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = _counting ? GC.GetAllocatedBytesForCurrentThread() : 0;
            long start = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long end = Stopwatch.GetTimestamp();
            if (_counting)
            {
                long drawn = GC.GetAllocatedBytesForCurrentThread();
                StageBytes[0] += ticked - first;
                StageBytes[1] += laidOut - ticked;
                StageBytes[2] += drawn - laidOut;
                StageBytes[3] += drawn > first ? 1 : 0;
            }

            return Stopwatch.GetElapsedTime(start, end).TotalMicroseconds;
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
