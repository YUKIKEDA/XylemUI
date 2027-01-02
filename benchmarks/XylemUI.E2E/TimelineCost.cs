using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The cost of scrolling a timeline whose events are spans (row V2D, design §3.4, "列をまたぐ項目", "測ること"): a box of 1,200 x 600
// that scrolls along both axes over 300 rows 40 high made with VirtualFor, each a week 8,400 wide (50 a hour) with 60 events, the
// event i of row r from i x 140 plus (r x 37) mod 40 for 60 plus (i x 13) mod 80, at 50 a hour, in a window of 1,200 x 600 with text and no GPU.
// Each row is a strip of VirtualSpans ("spans"), or a box with every event made by For at its place ("all"). The app sets the
// position 3 px a frame, across (0 to 540 and back) and then down (0 to 540 and back, so that the list makes rows and drops them);
// then, at the position 0, it widens the hour by 0.1 a frame (50 to 68 and back, as a wheel zooms the time scale), which places
// every event anew each frame (the places read the scale; in "all" an effect of each event does). A
// frame is timed in three stages, as table-scroll times them: the input, the materialization with its layout passes and the batch
// after them, and the rest of the frame; with the median and the largest of each over the samples. Then over 1,000 such frames: the
// bytes each stage allocates, the events made, the frames whose batch after the layout asked for another layout, and the frames
// that made no event with the bytes they allocated, and of those the frames that dropped none either with theirs.
internal static class TimelineCost
{
    private const int Samples = 31;
    private const int Frames = 1_000;
    private const int Rows = 300;
    private const int Events = 60;
    private const float Week = 8_400;
    private const float RowHeight = 40;
    private const float Width = 1_200;
    private const float Height = 600;

    public static int Run()
    {
        UiThread.Initialize();
        _ = Stopwatch.GetTimestamp();
        using var report = new Report("timeline");
        report.Number("rows", Rows);
        report.Number("events_per_row", Events);
        report.Number("week_width", Week);
        using (var scene = new TimelineScene(spans: true))
        {
            report.Number("spans_events_made_at_start", scene.Made);
            scene.Write(report, "spans_across", Move.Across);
            scene.Write(report, "spans_down", Move.Down);
            scene.Write(report, "spans_zoom", Move.Zoom);
        }

        using (var scene = new TimelineScene(spans: false))
        {
            report.Number("all_events_made_at_start", scene.Made);
            scene.Write(report, "all_across", Move.Across);
            scene.Write(report, "all_down", Move.Down);
            scene.Write(report, "all_zoom", Move.Zoom);
        }

        return 0;
    }

    private static double Median(double[] values)
    {
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted[sorted.Length / 2];
    }

    // What a frame changes.
    private enum Move
    {
        Across,
        Down,
        Zoom,
    }

    // The place of the event i of row r at an hour's width.
    private static SpanPlace PlaceOf(int row, int i, float hour)
    {
        float k = hour / 50;
        return new(((i * 140) + ((row * 37) % 40)) * k, (60 + ((i * 13) % 80)) * k);
    }

    private sealed class TimelineScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly SceneTime _time = new();
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly ScopeHandle _scope;
        private readonly ScrollState _scroll;
        private readonly Signal<float> _hour = Signal.Create(50f);
        private int _step;
        private int _made;
        private int _dropped;

        public TimelineScene(bool spans)
        {
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default, time: _time);

            // The window's size first, as a window lays its root out before the app's function mounts.
            _frames.Resize(new Size(Width, Height), 1);
            IReadOnlySignal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Rows)]);
            IReadOnlySignal<IReadOnlyList<int>> events = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, Events)]);
            var state = new VirtualListState();
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    // An event's key is its number, and a row's its item, so one read is the event's color and place (XYLEM110).
#pragma warning disable XYLEM110
                    Element Event(int row, IReadOnlySignal<int> item)
                    {
                        _made++;
                        Scope.OnCleanup(() => _dropped++);
                        int i = item.Get();
                        Element box = Box()
                            .Height(32)
                            .Margin(0, 4, 0, 0)
                            .Background(new Paint(((row + i) & 1) == 0 ? Color.FromRgb(0xCC3333) : Color.FromRgb(0x33AA66)));
                        if (spans)
                        {
                            return box;
                        }

                        _ = Effect.Create(() =>
                        {
                            SpanPlace at = PlaceOf(row, i, _hour.Get());
                            _ = box.Absolute(left: at.Start, top: 0).Width(at.Length);
                        });
                        return box;
                    }

                    Element Row(IReadOnlySignal<int> item)
                    {
                        int row = item.Get();
                        Element strip = Box().Height(RowHeight);
                        _ = Effect.Create(() => strip.Width(Week * _hour.Get() / 50));
                        return spans
                            ? strip.VirtualSpans(state, events, static i => i, i => PlaceOf(row, i, _hour.Get()), e => Event(row, e))
                            : strip.For(events, static i => i, e => Event(row, e));
                    }
#pragma warning restore XYLEM110

                    Element Body() =>
                        Box()
                            .Width(Width)
                            .Height(Height)
                            .Overflow(Overflow.Scroll, Overflow.Scroll)
                            .VirtualFor(rows, static i => i, Row, state, new VirtualOptions { Axis = ScrollAxis.Vertical });
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Body).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _scroll = state.Scroll;
            Frame();
        }

        // The events made since the scene was made.
        public int Made => _made;

        // Times the stages over the samples, then counts the bytes, the items made, and the layouts asked again of 1,000 frames.
        public void Write(Report report, string name, Move move)
        {
            _step = 0;
            for (int i = 0; i < 400; i++)
            {
                _ = Step(move, out _, out _, out _);
            }

            var input = new double[Samples];
            var layout = new double[Samples];
            var draw = new double[Samples];
            for (int i = 0; i < Samples; i++)
            {
                _ = Step(move, out input[i], out layout[i], out draw[i]);
            }

            report.Number(name + "_input_us_p50", Median(input));
            report.Number(name + "_input_us_max", input.Max());
            report.Number(name + "_layout_us_p50", Median(layout));
            report.Number(name + "_layout_us_max", layout.Max());
            report.Number(name + "_frame_us_p50", Median(draw));
            report.Number(name + "_frame_us_max", draw.Max());

            int made = _made;
            int extraPasses = 0;
            int quiet = 0;
            long quietBytes = 0;
            int still = 0;
            long stillBytes = 0;
            var bytes = default(StageBytes);
            for (int i = 0; i < Frames; i++)
            {
                int before = _made;
                int droppedBefore = _dropped;
                StageBytes step = Step(move, out _, out _, out _);
                bytes = new StageBytes(bytes.Input + step.Input, bytes.Layout + step.Layout, bytes.Frame + step.Frame, false);
                extraPasses += step.LaidOutAgain ? 1 : 0;
                if (_made == before)
                {
                    quiet++;
                    quietBytes += step.Input + step.Layout + step.Frame;
                    if (_dropped == droppedBefore)
                    {
                        still++;
                        stillBytes += step.Input + step.Layout + step.Frame;
                    }
                }
            }

            report.Number(name + "_input_bytes_per_frame", (double)bytes.Input / Frames);
            report.Number(name + "_layout_bytes_per_frame", (double)bytes.Layout / Frames);
            report.Number(name + "_frame_bytes_per_frame", (double)bytes.Frame / Frames);
            report.Number(name + "_items_made", _made - made);
            report.Number(name + "_frames_laid_out_again", extraPasses);
            report.Number(name + "_frames_making_nothing", quiet);
            report.Number(name + "_bytes_of_frames_making_nothing", quietBytes);
            report.Number(name + "_frames_making_and_dropping_nothing", still);
            report.Number(name + "_bytes_of_frames_making_and_dropping_nothing", stillBytes);
            _ = _scroll.SetOffset(Vector2.Zero);
            _hour.Set(50);
            Frame();
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // One frame: the position 3 px further along the axis, over 540 px and back; the materialization with its layout passes and
        // the batch after them, as RunFrame runs them; and the frame.
        private StageBytes Step(Move move, out double input, out double layout, out double draw)
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            int t = _step++ % 360;
            float at = (t < 180 ? t : 360 - t) * 3;
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            if (move == Move.Zoom)
            {
                _hour.Set(50 + (at / 30));
            }
            else
            {
                _ = _scroll.SetOffset(move == Move.Across ? new Vector2(at, 0) : new Vector2(0, at));
            }

            long t1 = Stopwatch.GetTimestamp();
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            _ = _tree.Materialize(0);
            LayoutEngine.RunLayoutPass(_tree);
            for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(_tree);
            }

            _tree.TellWatchersAfterLayout();
            int requests = _tree.MainWindow.LayoutRequestsMade;
            _tree.PublishLayoutValues();
            bool again = _tree.MainWindow.LayoutRequestsMade != requests;
            long t2 = Stopwatch.GetTimestamp();
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long t3 = Stopwatch.GetTimestamp();
            long b3 = GC.GetAllocatedBytesForCurrentThread();
            input = Stopwatch.GetElapsedTime(t0, t1).TotalMicroseconds;
            layout = Stopwatch.GetElapsedTime(t1, t2).TotalMicroseconds;
            draw = Stopwatch.GetElapsedTime(t2, t3).TotalMicroseconds;
            return new StageBytes(b1 - b0, b2 - b1, b3 - b2, again);
        }

        private void Frame()
        {
            _time.Advance(TimeSpan.FromMilliseconds(16));
            _frames.RunFrame();
        }
    }

    // The bytes each stage of a frame allocated: the input, the materialization with its layout passes, and the rest of the frame;
    // and whether the batch after the layout asked for another layout (a value it wrote changed the tree).
    private readonly record struct StageBytes(long Input, long Layout, long Frame, bool LaidOutAgain);

    // The scene's clock, which moves only when told.
    private sealed class SceneTime : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks;

        public void Advance(TimeSpan time) => _ticks += time.Ticks;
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
