using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of switching an accordion's open section (row B3, design §13.1, "The container group", "What to measure" 6), in a window
// of 1,200 x 800 with text and no GPU: an accordion that opens one section, of 20 sections, each a header text and a content of 10
// rows (a text and 8 boxes of 8 x 8), every content made; the motion is WinUI's Expander's (Expander.xaml lines 43 to 44 and 56 to
// 57 at 3f2cbed9): 333 ms on (0, 0, 0, 1) to open and 167 ms on (1, 1, 0, 1) to close. The clock moves 16 ms a frame.
//
// A switch writes the next key: the frame of the write (the input runs the sections' effects, which start the two motions), and the
// frames after it while the section that closes and the one that opens both move, checked to have two motions running. Each frame
// is timed in three stages: the input or the animations' move, the layout pass, and the rest of the frame; with the median and the
// largest. Then 1,000 timed switches count the frames over 100 us in each stage. Over 1,000 more switches (each to its end) it counts
// the bytes of every frame.
internal static class ExpanderCost
{
    private const int Sections = 20;
    private const int Switches = 1_000;
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(16);

    public static int Run()
    {
        UiThread.Initialize();
        using var report = new Report("expander");
        using var scene = new AccordionScene();
        scene.Write(report);
        return 0;
    }

    private static int Over(List<double> values) => values.Count(static v => v > 100);

    private static double Median(List<double> values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    private sealed class AccordionScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly Signal<int?> _expanded = Signal.Create<int?>(0);
        private int _next;

        public AccordionScene()
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            var motion = new ExpandMotion(
                TimeSpan.FromMilliseconds(333),
                Curve.CubicBezier(0, 0, 0, 1),
                TimeSpan.FromMilliseconds(167),
                Curve.CubicBezier(1, 1, 0, 1)
            );
            var items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Sections)]);
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element accordion = Accordion(
                        items,
                        static s => s,
                        _expanded,
                        static s => Elements.Text($"Section {s}"),
                        static item =>
                        {
                            int s = item.Get();
                            var rows = new Element[10];
                            for (int r = 0; r < 10; r++)
                            {
                                var cells = new Element[9];
                                cells[0] = Elements.Text($"Setting {s}.{r}");
                                for (int c = 1; c < 9; c++)
                                {
                                    cells[c] = Box().Width(8).Height(8).Background(Color.FromRgb(0x3F4A66));
                                }

                                rows[r] = Row(cells);
                            }

                            return Column(rows);
                        },
                        new AccordionOptions { Motion = motion }
                    );
                    _tree.AppendChild(root, accordion.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _frames.Resize(new Size(1200, 800), 1);
            _frames.RunFrame();
        }

        public void Write(Report report)
        {
            // Every content made, then a warm-up of switches.
            for (int i = 0; i < Sections + 50; i++)
            {
                _ = Switch(null);
            }

            report.Number("nodes", Count(_root));
            var input = new List<double>();
            var inputLayout = new List<double>();
            var inputFrame = new List<double>();
            var tick = new List<double>();
            var layout = new List<double>();
            var frame = new List<double>();
            var stages = new Stages(input, inputLayout, inputFrame, tick, layout, frame);
            int overlapFrames = 0;
            for (int i = 0; i < 31; i++)
            {
                overlapFrames += Switch(stages);
            }

            report.Number("overlap_frames_per_switch", overlapFrames / 31.0);
            report.Number("switch_input_us_p50", Median(input));
            report.Number("switch_input_us_max", input.Max());
            report.Number("switch_layout_us_p50", Median(inputLayout));
            report.Number("switch_layout_us_max", inputLayout.Max());
            report.Number("switch_frame_us_p50", Median(inputFrame));
            report.Number("switch_frame_us_max", inputFrame.Max());
            report.Number("overlap_tick_us_p50", Median(tick));
            report.Number("overlap_tick_us_max", tick.Max());
            report.Number("overlap_layout_us_p50", Median(layout));
            report.Number("overlap_layout_us_max", layout.Max());
            report.Number("overlap_frame_us_p50", Median(frame));
            report.Number("overlap_frame_us_max", frame.Max());

            // The frames over 100 us in each stage, over 1,000 timed switches: how often a large frame comes, and in which stage.
            var tail = new Stages([], [], [], [], [], []);
            for (int i = 0; i < Switches; i++)
            {
                _ = Switch(tail);
            }

            report.Number("tail_switch_frames", tail.Input.Count);
            report.Number("tail_overlap_frames", tail.Frame.Count);
            report.Number("tail_switch_input_over_100us", Over(tail.Input));
            report.Number("tail_switch_layout_over_100us", Over(tail.InputLayout));
            report.Number("tail_switch_frame_over_100us", Over(tail.InputFrame));
            report.Number("tail_overlap_tick_over_100us", Over(tail.Tick));
            report.Number("tail_overlap_layout_over_100us", Over(tail.Layout));
            report.Number("tail_overlap_frame_over_100us", Over(tail.Frame));
            report.Number("tail_overlap_frame_us_max", tail.Frame.Max());

            long before = GC.GetAllocatedBytesForCurrentThread();
            int frames = 0;
            for (int i = 0; i < Switches; i++)
            {
                frames += Switch(null, counting: true);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            report.Number("switch_bytes", bytes);
            report.Number("switch_frames", frames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // Opens the next section and runs the frames to the end of both motions; times the write's frame and the frames where two
        // motions run when given the lists. Returns the frames where two run, or every frame when counting.
        private int Switch(Stages? stages, bool counting = false)
        {
            _next = (_next + 1) % Sections;
            _time.Now += Step;
            long start = Stopwatch.GetTimestamp();
            _expanded.Set(_next);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            if (_tree.MainWindow.Animations.Count != 2)
            {
                throw new InvalidOperationException($"After the write, {_tree.MainWindow.Animations.Count} motions run, not 2.");
            }

            stages?.Input.Add(Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds);
            stages?.InputLayout.Add(Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds);
            stages?.InputFrame.Add(Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds);
            int overlap = 0;
            int frames = 1;
            while (_tree.MainWindow.Animations.Count > 0)
            {
                bool two = _tree.MainWindow.Animations.Count == 2;
                _time.Now += Step;
                long tickStart = Stopwatch.GetTimestamp();
                _tree.MainWindow.Animations.Tick(_time.Now);
                long ticked = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long frameLaidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long frameDrawn = Stopwatch.GetTimestamp();
                frames++;
                if (two)
                {
                    overlap++;
                    stages?.Tick.Add(Stopwatch.GetElapsedTime(tickStart, ticked).TotalMicroseconds);
                    stages?.Layout.Add(Stopwatch.GetElapsedTime(ticked, frameLaidOut).TotalMicroseconds);
                    stages?.Frame.Add(Stopwatch.GetElapsedTime(frameLaidOut, frameDrawn).TotalMicroseconds);
                }
            }

            return counting ? frames : overlap;
        }

        private int Count(NodeHandle node)
        {
            int count = 1;
            for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                count += Count(child);
            }

            return count;
        }
    }

    // The times of the stages: the write's frame and the frames where two motions run.
    private sealed class Stages(
        List<double> input,
        List<double> inputLayout,
        List<double> inputFrame,
        List<double> tick,
        List<double> layout,
        List<double> frame
    )
    {
        public List<double> Input { get; } = input;

        public List<double> InputLayout { get; } = inputLayout;

        public List<double> InputFrame { get; } = inputFrame;

        public List<double> Tick { get; } = tick;

        public List<double> Layout { get; } = layout;

        public List<double> Frame { get; } = frame;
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
