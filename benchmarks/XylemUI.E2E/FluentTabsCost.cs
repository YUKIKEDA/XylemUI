using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of the slide of a Fluent tab strip's selected indicator (row B3's theme, design §13.1, "テーマ", Q2), in a window of
// 1,200 x 800 with text and no GPU: a Fluent.Tabs of 10 tabs ("Tab 0" to "Tab 9", transparent, medium) in the light theme, each
// content a column of 10 rows (a text and 8 boxes of 8 x 8), every content made. The indicator slides 300 ms on
// curveDecelerateMax; the clock moves 16 ms a frame.
//
// A switch writes the next key: the frame of the write (the input runs the tabs' effects, which start the slide, show the new
// content, and hide the old), and the frames after it while the indicator slides, checked to have one motion running. Each frame is
// timed in three stages: the input or the animations' move, the layout pass, and the rest of the frame; with the median and the
// largest. Then 1,000 timed switches count the frames over 100 us in each stage. Over 1,000 more switches (each to its end) it counts
// the bytes of the switch frames and of the slide frames apart.
//
// With "plain", the same set of tabs is Primitive.Tabs with no look, the tab being the text: the switch frame's stages and bytes of
// the headless part, against which the Fluent switch frame's are read (no slide runs). With "bold", the same with each tab's text
// at weight 600 while selected and 400 else, as the Fluent tab's text changes: the part of the Fluent switch frame that the change
// of weight takes.
internal static class FluentTabsCost
{
    private const int TabCount = 10;
    private const int Switches = 1_000;
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(16);

    public static int Run(string mode)
    {
        UiThread.Initialize();

        // The clock's first read runs Stopwatch's static constructor: before any counted window (.cursor/rules/bench.mdc).
        _ = Stopwatch.GetTimestamp();
        _ = Stopwatch.Frequency;
        using var report = new Report(mode.Length == 0 ? "fluent-tabs" : "fluent-tabs-" + mode);
        using var scene = new TabsScene(mode);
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

    private sealed class TabsScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly StepClock _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly Signal<int> _selected = Signal.Create(0);
        private readonly int _motions;
        private int _next;

        public TabsScene(string mode)
        {
            bool plain = mode.Length > 0;
            _motions = plain ? 0 : 1;
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);
            var items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, TabCount)]);
            var theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element tabs = plain
                        ? Primitive.Tabs(items, static t => t, _selected, mode == "bold" ? BoldLabel : Label, Content)
                        : FluentTheme.Current.Provide(theme, () => Fluent.Tabs(items, static t => t, _selected, Label, Content));
                    _tree.AppendChild(root, tabs.Node);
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
            for (int i = 0; i < TabCount + 50; i++)
            {
                _ = Switch(null);
            }

            report.Number("nodes", Count(_root));
            var stages = new Stages();
            int slideFrames = 0;
            for (int i = 0; i < 31; i++)
            {
                slideFrames += Switch(stages);
            }

            report.Number("slide_frames_per_switch", slideFrames / 31.0);
            report.Number("switch_input_us_p50", Median(stages.Input));
            report.Number("switch_input_us_max", stages.Input.Max());
            report.Number("switch_layout_us_p50", Median(stages.InputLayout));
            report.Number("switch_layout_us_max", stages.InputLayout.Max());
            report.Number("switch_frame_us_p50", Median(stages.InputFrame));
            report.Number("switch_frame_us_max", stages.InputFrame.Max());
            if (stages.Frame.Count > 0)
            {
                report.Number("slide_tick_us_p50", Median(stages.Tick));
                report.Number("slide_tick_us_max", stages.Tick.Max());
                report.Number("slide_layout_us_p50", Median(stages.Layout));
                report.Number("slide_layout_us_max", stages.Layout.Max());
                report.Number("slide_frame_us_p50", Median(stages.Frame));
                report.Number("slide_frame_us_max", stages.Frame.Max());
            }

            // The frames over 100 us in each stage, over 1,000 timed switches: how often a large frame comes, and in which stage.
            var tail = new Stages();
            for (int i = 0; i < Switches; i++)
            {
                _ = Switch(tail);
            }

            report.Number("tail_switch_frames", tail.Input.Count);
            report.Number("tail_slide_frames", tail.Frame.Count);
            report.Number("tail_switch_input_over_100us", Over(tail.Input));
            report.Number("tail_switch_layout_over_100us", Over(tail.InputLayout));
            report.Number("tail_switch_frame_over_100us", Over(tail.InputFrame));
            report.Number("tail_slide_tick_over_100us", Over(tail.Tick));
            report.Number("tail_slide_layout_over_100us", Over(tail.Layout));
            report.Number("tail_slide_frame_over_100us", Over(tail.Frame));
            report.Number("tail_slide_frame_us_max", tail.Frame.Count > 0 ? tail.Frame.Max() : 0);

            var bytes = new Bytes();
            for (int i = 0; i < Switches; i++)
            {
                _ = Switch(null, bytes);
            }

            report.Number("switch_bytes", bytes.Switch);
            report.Number("switch_frames", bytes.SwitchFrames);
            report.Number("slide_bytes", bytes.Slide);
            report.Number("slide_frames", bytes.SlideFrames);
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // Selects the next tab and runs the frames to the end of the slide; times the write's frame and the slide's frames when given
        // the lists, or counts their bytes apart. Returns the slide's frames.
        private int Switch(Stages? stages, Bytes? bytes = null)
        {
            _next = (_next + 1) % TabCount;
            _time.Now += Step;
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            _selected.Set(_next);
            long changed = Stopwatch.GetTimestamp();
            LayoutEngine.RunLayoutPass(_tree);
            long laidOut = Stopwatch.GetTimestamp();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            if (bytes is not null)
            {
                bytes.Switch += GC.GetAllocatedBytesForCurrentThread() - allocated;
                bytes.SwitchFrames++;
            }

            if (_tree.MainWindow.Animations.Count != _motions)
            {
                throw new InvalidOperationException($"After the write, {_tree.MainWindow.Animations.Count} motions run, not {_motions}.");
            }

            stages?.Input.Add(Stopwatch.GetElapsedTime(start, changed).TotalMicroseconds);
            stages?.InputLayout.Add(Stopwatch.GetElapsedTime(changed, laidOut).TotalMicroseconds);
            stages?.InputFrame.Add(Stopwatch.GetElapsedTime(laidOut, drawn).TotalMicroseconds);
            int frames = 0;
            while (_tree.MainWindow.Animations.Count > 0)
            {
                _time.Now += Step;
                allocated = GC.GetAllocatedBytesForCurrentThread();
                long tickStart = Stopwatch.GetTimestamp();
                _tree.MainWindow.Animations.Tick(_time.Now);
                long ticked = Stopwatch.GetTimestamp();
                LayoutEngine.RunLayoutPass(_tree);
                long frameLaidOut = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                long frameDrawn = Stopwatch.GetTimestamp();
                if (bytes is not null)
                {
                    bytes.Slide += GC.GetAllocatedBytesForCurrentThread() - allocated;
                    bytes.SlideFrames++;
                }

                frames++;
                stages?.Tick.Add(Stopwatch.GetElapsedTime(tickStart, ticked).TotalMicroseconds);
                stages?.Layout.Add(Stopwatch.GetElapsedTime(ticked, frameLaidOut).TotalMicroseconds);
                stages?.Frame.Add(Stopwatch.GetElapsedTime(frameLaidOut, frameDrawn).TotalMicroseconds);
            }

            return frames;
        }

        private static Element Label(TabLook<int> look) => Elements.Text(() => $"Tab {look.Item.Get()}");

        private static Element BoldLabel(TabLook<int> look)
        {
            Element text = Label(look);
            _ = Effect.Create(() => text.FontWeight(look.IsSelected.Get() ? new FontWeight(600) : new FontWeight(400)));
            return text;
        }

        // A tab's content: 10 rows of a text and 8 boxes of 8 x 8.
        private static Element Content(IReadOnlySignal<int> item)
        {
            int t = item.Get();
            var rows = new Element[10];
            for (int r = 0; r < 10; r++)
            {
                var cells = new Element[9];
                cells[0] = Elements.Text($"Setting {t}.{r}");
                for (int c = 1; c < 9; c++)
                {
                    cells[c] = Box().Width(8).Height(8).Background(Color.FromRgb(0x3F4A66));
                }

                rows[r] = Row(cells);
            }

            return Column(rows);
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

    // The times of the stages: the write's frame and the slide's frames.
    private sealed class Stages
    {
        public List<double> Input { get; } = [];

        public List<double> InputLayout { get; } = [];

        public List<double> InputFrame { get; } = [];

        public List<double> Tick { get; } = [];

        public List<double> Layout { get; } = [];

        public List<double> Frame { get; } = [];
    }

    // The bytes of the switch frames and of the slide frames, and how many of each.
    private sealed class Bytes
    {
        public long Switch { get; set; }

        public int SwitchFrames { get; set; }

        public long Slide { get; set; }

        public int SlideFrames { get; set; }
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
