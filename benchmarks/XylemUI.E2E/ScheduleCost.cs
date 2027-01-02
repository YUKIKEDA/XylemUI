using System.Diagnostics;
using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Primitives;
using XylemUI.Text;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The costs of a schedule (row SC2, design §13.1, "予定表", "測ること"): the week of 2000-01-02 with N appointments of an hour (500 when
// none is given), spread over its days and half hours, in the "en" locale, in a window of 960 x 640 with text and no GPU; first the
// schedule of the Primitives without a look, then the Fluent one under a light theme. Timed are the frame that makes the schedule
// (it is shown and hidden), the frame that shows the week after and before, each with as many appointments, the frame of a wheel
// of 48 over the hours, and the frames of two drags (row SC4): of an appointment, a move to another slot, whose input makes the
// appointment the app is asked about, and a move within one; and over free time, a move that stretches the range by a slot or takes
// it back. Each is timed in four stages, as the scene calendar does: the input, the materialization and the layout pass, the
// accessibility tree's update (with --a11y-tree, the tree alone, handed to no adapter), and the rest of the frame, with the most
// bytes each stage allocates. Of the longest frame, its number, its stages, the collections during it, and the cycles its thread
// ran are written beside the median frame's cycles: a frame that was only kept waiting has no more cycles. With --month, the month
// of January 2000 with N appointments over its 42 days (row SC3): the frame that makes it, the frame that shows February or January
// again, and the frame of a height that leaves room for a line less or more. A step that asked for no appointments, or did not move
// the hours, throws.
internal static partial class ScheduleCost
{
    private static readonly DateOnly Sunday = new(2000, 1, 2);

    public static int Run(int appointments, bool a11yTree, bool month)
    {
        UiThread.Initialize();
        using var report = new Report((month ? "schedule-month" : "schedule") + (a11yTree ? "-a11y-tree" : string.Empty));
        report.Number("appointments", appointments);
        foreach ((bool fluent, string name) in new[] { (false, "plain_"), (true, "fluent_") })
        {
            using var scene = new ScheduleScene(fluent, a11yTree, appointments, month);
            scene.MeasureOpen(report, name + "open_");
            if (month)
            {
                scene.MeasureMonth(report, name + "month_");
                scene.MeasureHeight(report, name + "height_");
                continue;
            }

            scene.MeasureWeek(report, name + "week_");
            scene.MeasureWheel(report, name + "wheel_");
            scene.MeasureDrag(report, name + "drag_");
            scene.MeasureTrace(report, name + "trace_");
        }

        return 0;
    }

    // One step's frame: the microseconds and the bytes of its four stages.
    private readonly record struct Stage(
        double InputUs,
        double LayoutUs,
        double A11yUs,
        double DrawUs,
        long InputBytes,
        long LayoutBytes,
        long A11yBytes,
        long DrawBytes,
        ulong Cycles,
        int Collections
    );

    // The cycles the calling thread has run, without the time it waited for a processor.
    private static ulong Cycles() =>
        ThreadCycleTime.Query(-2, out ulong cycles)
            ? cycles
            : throw new InvalidOperationException("QueryThreadCycleTime did not return the thread's cycles.");

    private sealed partial class ScheduleScene : IDisposable
    {
        private readonly DirectWriteFontProvider _fonts = new();
        private readonly GlyphAtlas _atlas = new(static () => new DirectWriteGlyphRasterizer());
        private readonly UiTree _tree;
        private readonly WindowFrames _frames;
        private readonly WindowInput _input;
        private readonly ScopeHandle _scope;
        private readonly NodeHandle _root;
        private readonly bool _a11y;
        private readonly int _appointments;
        private readonly bool _month;
        private readonly bool _timeline;
        private readonly Signal<bool> _shown = Signal.Create(true);
        private readonly Signal<DateOnly> _date = Signal.Create(Sunday);
        private readonly Signal<float> _height = Signal.Create(640f);
        private readonly Signal<float> _width = Signal.Create(960f);
        private int _made;
        private int _asked;
        private AppointmentDraft? _draft;

        public ScheduleScene(bool fluent, bool a11y, int appointments, bool month)
            : this(fluent, a11y, appointments, month, timeline: false, scene => scene.Hours(fluent, month)) { }

        private ScheduleScene(bool fluent, bool a11y, int appointments, bool month, bool timeline, Func<ScheduleScene, Element> schedule)
        {
            (_a11y, _appointments, _month, _timeline) = (a11y, appointments, month, timeline);
            _tree = new UiTree(new TextContext(_fonts));
            NodeHandle root = _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, root, new NoTarget(), _atlas, new NoScheduler(), default);
            _input = new WindowInput(_tree, _frames, new NoPlatform());
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Element Window() => Show(_shown, () =>
                        {
                            Element shown = schedule(this);
                            _ = Effect.Create(() => shown.Height(_height.Get()).Width(_width.Get()));
                            return shown;
                        });

                    Signal<FluentTheme> theme = Signal.Create(FluentTheme.Create(ThemeVariant.Light, Density.Standard, null));
                    Element Themed() => fluent ? FluentTheme.Current.Provide(theme, Window) : Window();
                    _tree.AppendChild(root, Localization.Provide(Signal.Create(CldrLocales.En), Themed).Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            _input.SetActive(true);
            _frames.Resize(new Size(960, 640), 1);
            _ = Fill();
            if (a11y)
            {
                _tree.MainWindow.Accessibility.Start();
                _tree.MainWindow.Accessibility.Update();
            }
        }

        // The frame that makes the schedule: what an app waits for when it opens the page of one.
        public void MeasureOpen(Report report, string prefix)
        {
            var fills = new List<(int Frames, double LongestUs, double QuietUs)>();
            Measure(report, prefix, samples: 31, sample =>
            {
                _ = Time(() => _shown.Set(false));
                int made = _made;
                Stage stage = Time(() => _shown.Set(true));
                Require(_made >= made + _appointments, "The schedule was not made.");
                (int, double, double) fill = Fill();
                if (sample >= 0)
                {
                    fills.Add(fill);
                }

                return stage;
            });
            if (_timeline)
            {
                return;
            }

            if (_month)
            {
                // The month makes its boxes in the one frame, and shows only those with a line.
                Require(fills.TrueForAll(static fill => fill.Frames == 1), "The month left boxes for later frames.");
                return;
            }

            Require(TitlesShown(Sunday.Day) == _appointments, "The titles of the first week do not show.");
            double[] longest = [.. fills.Select(static fill => fill.LongestUs).Order()];
            report.Number(prefix + "fill_frames_max", fills.Max(static fill => fill.Frames));
            report.Number(prefix + "fill_longest_us_p50", longest[longest.Length / 2]);
            report.Number(prefix + "fill_longest_us_max", longest[^1]);
            report.Number(prefix + "fill_longest_us_max_without_gc", fills.Max(static fill => fill.QuietUs));
        }

        // The frames that make the boxes out of view, each with the accessibility tree's update: how many, the longest
        // one, and the longest one with no collection.
        private (int Frames, double LongestUs, double QuietUs) Fill()
        {
            (int frames, double longest, double quiet) = (0, 0, 0);

            // A timeline makes the boxes in view alone; its scroll bars fade by the clock, which would keep this going.
            while (frames == 0 || (!_timeline && _tree.MainWindow.Animations.Count > 0))
            {
                int collections = GC.CollectionCount(0);
                long start = Stopwatch.GetTimestamp();
                _frames.RunFrame();
                if (_a11y)
                {
                    _tree.MainWindow.Accessibility.Update();
                }

                double took = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                longest = Math.Max(longest, took);
                quiet = GC.CollectionCount(0) == collections ? Math.Max(quiet, took) : quiet;
                frames++;
                Require(frames < 1000, "The boxes out of view were not all made.");
            }

            return (frames, longest, quiet);
        }

        // The frame that shows the week after or before.
        public void MeasureWeek(Report report, string prefix)
        {
            int week = 0;
            Measure(report, prefix, samples: 31, sample =>
            {
                int made = _made;
                week = 7 - week;
                Stage stage = Time(() => _date.Set(Sunday.AddDays(week)));
                Require(_made >= made + _appointments, "The other week was not made.");
                return stage;
            });
            Require(TitlesShown(Sunday.AddDays(week).Day) == _appointments, "The other week's titles do not show.");
        }

        // The frame that shows February, or January again.
        public void MeasureMonth(Report report, string prefix)
        {
            int month = 0;
            Measure(report, prefix, samples: 31, sample =>
            {
                int made = _made;
                month = 1 - month;
                Stage stage = Time(() => _date.Set(Sunday.AddMonths(month)));
                Require(_made >= made + _appointments, "The other month was not made.");
                return stage;
            });
        }

        // The frame of another height: 36 more or less a week, a line or two of every day.
        public void MeasureHeight(Report report, string prefix) => Measure(report, prefix, samples: 31, sample =>
            {
                int made = _made;
                Stage stage = Time(() => _height.Set(_height.Peek() > 640 ? 640 : 640 + (6 * 36)));
                Require(_made == made, "The height asked for the appointments again.");
                return stage;
            });

        // The frame of a wheel over the hours, down and back.
        public void MeasureWheel(Report report, string prefix)
        {
            NodeHandle body = Hours();
            float step = -48;
            Measure(report, prefix, samples: 501, sample =>
            {
                float before = _tree.ScrollOffsetOf(body).Y;
                step = -step;
                Stage stage = Time(() => _input.Handle(Wheel(step)));
                Require(_tree.ScrollOffsetOf(body).Y != before, "The wheel did not move the hours.");
                return stage;
            });
        }

        // The frames of a drag of the appointment that Tab stops at: to the slot below and the one after it in turn, then a pixel to
        // the side and back.
        public void MeasureDrag(Report report, string prefix)
        {
            _ = Hours();
            Rect box = _tree.WindowBoxOf(_tree.MainWindow.Focus.Focused);
            (int x, int y) = ((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
            _input.Handle(Mouse(PointerInputKind.Move, x, y));
            _input.Handle(Mouse(PointerInputKind.Down, x, y));
            _input.Handle(Mouse(PointerInputKind.Move, x, y + 24));
            _frames.RunFrame();
            int slot = 0;
            Measure(report, prefix + "slot_", samples: 501, sample =>
            {
                int asked = _asked;
                slot = 1 - slot;
                Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, x, y + 24 + (slot * 24))));
                Require(_asked == asked + 1, "The drag did not come to another slot.");
                return stage;
            });
            int side = 0;
            Measure(report, prefix + "stay_", samples: 501, sample =>
            {
                int asked = _asked;
                side = 1 - side;
                Stage stage = Time(() => _input.Handle(Mouse(PointerInputKind.Move, x + side, y + 24 + (slot * 24))));
                Require(_asked == asked, "The drag left its slot.");
                return stage;
            });
            _input.Handle(Mouse(PointerInputKind.Up, x, y));
            _frames.RunFrame();
        }

        // The frames of a drag over the last hour of a day, which no appointment covers: from its second slot to its first and back.
        public void MeasureTrace(Report report, string prefix)
        {
            for (int i = 0; i < 40; i++)
            {
                _input.Handle(Wheel(480));
                _frames.RunFrame();
            }

            _input.Handle(Mouse(PointerInputKind.Move, 500, 628));
            _input.Handle(Mouse(PointerInputKind.Down, 500, 628));
            _input.Handle(Mouse(PointerInputKind.Move, 500, 604));
            _frames.RunFrame();
            int slot = 1;
            Measure(report, prefix, samples: 501, sample =>
            {
                slot = 1 - slot;
                return Time(() => _input.Handle(Mouse(PointerInputKind.Move, 500, 628 - (slot * 24))));
            });
            _input.Handle(Mouse(PointerInputKind.Up, 500, 628 - (slot * 24)));
            _frames.RunFrame();
            TimeSpan traced = _draft is { } draft ? draft.End - draft.Start : TimeSpan.Zero;
            Require(traced == TimeSpan.FromMinutes(30 * (slot + 1)), $"The drag over free time gave {traced}.");
        }

        public void Dispose()
        {
            Scope.Dispose(_scope);
            _atlas.Dispose();
            _fonts.Dispose();
        }

        // The schedule of a week or a month.
        private Element Hours(bool fluent, bool month)
        {
            var options = new ScheduleOptions<int>
            {
                Date = _date,
                View = Signal.Create(month ? ScheduleView.Month : ScheduleView.Week),
                Change = static _ => null,
                CanChange = _ =>
                {
                    _asked++;
                    return true;
                },
                OpenEditor = request => _draft = request.Draft,
            };
            return fluent ? Fluent.Schedule(Week, options) : Primitive.Schedule(Week, options);
        }

        private static PointerInput Wheel(float step) =>
            new(PointerInputKind.Wheel, 500, 400, PointerButton.None, 0, 0, 0, TimeSpan.Zero, PointerType.Mouse, new Vector2(0, step));

        private static PointerInput Mouse(PointerInputKind kind, int x, int y) =>
            new(
                kind,
                x,
                y,
                kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                0,
                1,
                TimeSpan.Zero,
                PointerType.Mouse
            );

        private static void Require(bool holds, string message)
        {
            if (!holds)
            {
                throw new InvalidOperationException(message);
            }
        }

        // The appointments of the days asked for: other keys and titles for each week or month, so that no appointment and no title stays.
        private Appointment<int>[] Week(DateRange range)
        {
            _made += _appointments;
            DateTime first = range.Start.ToDateTime(TimeOnly.MinValue);
            int days = range.End.DayNumber - range.Start.DayNumber + 1;
            var week = new Appointment<int>[_appointments];
            for (int i = 0; i < week.Length; i++)
            {
                DateTime start = first.AddDays(i % days).AddMinutes(((i / days) % 45) * 30);
                week[i] = new Appointment<int>((range.Start.DayNumber * 10_000) + i, $"Appointment {i + range.Start.Day}", start, start.AddHours(1));
            }

            return week;
        }

        // How many appointments of the week that starts on a day of the month have their title laid out in a text.
        private int TitlesShown(int day)
        {
            var wanted = Enumerable.Range(day, _appointments).Select(static i => $"Appointment {i}").ToHashSet();
            var open = new Stack<NodeHandle>([_root]);
            while (open.TryPop(out NodeHandle node))
            {
                ref UiNode at = ref _tree.Nodes.GetRef(node);
                if (at.Text is { } leaf && LayoutEngine.IsShaped(leaf))
                {
                    _ = wanted.Remove(leaf.Text.ToString());
                }

                for (NodeHandle child = at.FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
                {
                    open.Push(child);
                }
            }

            return _appointments - wanted.Count;
        }

        // The box that scrolls the hours: the nearest one that scrolls around a stop of Tab.
        private NodeHandle Hours()
        {
            for (int i = 0; i < 20; i++)
            {
                _ = _tree.MainWindow.Focus.MoveInTabOrder(backward: false);
                _frames.RunFrame();
                for (NodeHandle node = _tree.MainWindow.Focus.Focused; !node.IsNone; node = _tree.Nodes.GetRef(node).Parent)
                {
                    if (_tree.ScrollStateOf(node) is not null)
                    {
                        return node;
                    }
                }
            }

            throw new InvalidOperationException("No stop of Tab is in a box that scrolls.");
        }

        // Runs a step over the samples, after 100 that are not counted (10 of the ones that make boxes), and writes the medians, the
        // longest frame, and the most bytes of each stage.
        private static void Measure(Report report, string prefix, int samples, Func<int, Stage> step)
        {
            int warmUp = samples > 100 ? 100 : 10;
            var stages = new Stage[samples];
            for (int i = -warmUp; i < samples; i++)
            {
                Stage stage = step(i);
                if (i >= 0)
                {
                    stages[i] = stage;
                }
            }

            double Median(Func<Stage, double> read, bool quiet = false)
            {
                double[] sorted = [.. stages.Where(s => !quiet || s.Collections == 0).Select(read)];
                Array.Sort(sorted);
                return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
            }

            static double Whole(Stage s) => s.InputUs + s.LayoutUs + s.A11yUs + s.DrawUs;
            report.Number(prefix + "input_us_p50", Median(static s => s.InputUs));
            report.Number(prefix + "layout_us_p50", Median(static s => s.LayoutUs));
            report.Number(prefix + "a11y_us_p50", Median(static s => s.A11yUs));
            report.Number(prefix + "draw_stage_us_p50", Median(static s => s.DrawUs));
            report.Number(prefix + "frame_us_p50", Median(Whole));
            report.Number(prefix + "frame_us_max", stages.Max(Whole));

            // Where about half the frames have a collection, the median of all of them tells little.
            report.Number(prefix + "quiet_frame_us_p50", Median(Whole, quiet: true));
            report.Number(prefix + "frames", stages.Length);
            report.Number(prefix + "collecting_frames", stages.Count(static s => s.Collections > 0));
            report.Number(prefix + "bytes_p50", Median(static s => s.InputBytes + s.LayoutBytes + s.A11yBytes + s.DrawBytes));
            report.Number(prefix + "frame_cycles_p50", Median(static s => s.Cycles));
            int slowest = Array.IndexOf(stages, stages.MaxBy(Whole));
            report.Number(prefix + "slowest_number", slowest);
            report.Number(prefix + "slowest_input_us", stages[slowest].InputUs);
            report.Number(prefix + "slowest_layout_us", stages[slowest].LayoutUs);
            report.Number(prefix + "slowest_a11y_us", stages[slowest].A11yUs);
            report.Number(prefix + "slowest_draw_stage_us", stages[slowest].DrawUs);
            report.Number(prefix + "slowest_cycles", stages[slowest].Cycles);
            report.Number(prefix + "slowest_collections", stages[slowest].Collections);
            report.Number(prefix + "input_bytes_max", stages.Max(static s => s.InputBytes));
            report.Number(prefix + "layout_bytes_max", stages.Max(static s => s.LayoutBytes));
            report.Number(prefix + "a11y_bytes_max", stages.Max(static s => s.A11yBytes));
            report.Number(prefix + "draw_stage_bytes_max", stages.Max(static s => s.DrawBytes));
        }

        private Stage Time(Action input)
        {
            int collections = GC.CollectionCount(0);
            ulong cycles = Cycles();
            long bytes0 = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            input();
            long read = Stopwatch.GetTimestamp();
            long bytes1 = GC.GetAllocatedBytesForCurrentThread();

            // The materialization and the layout pass, as the frame runs them (WindowFrames.RunFrame),
            // and again for what the values it gave the nodes change (WindowFrames.Settle).
            bool layout = true;
            for (int pass = 0; pass < 10 && layout; pass++)
            {
                _ = _tree.Materialize(0);
                layout = _tree.MainWindow.LayoutRoots.Count > 0;
                LayoutEngine.RunLayoutPass(_tree);
                for (int round = 1; round <= 32 && _tree.Materialize(round); round++)
                {
                    LayoutEngine.RunLayoutPass(_tree);
                }

                if (layout)
                {
                    _tree.TellWatchersAfterLayout();
                    _tree.PublishLayoutValues();
                }
            }

            long laidOut = Stopwatch.GetTimestamp();
            long bytes2 = GC.GetAllocatedBytesForCurrentThread();
            if (_a11y)
            {
                _tree.MainWindow.Accessibility.Update();
            }

            long updated = Stopwatch.GetTimestamp();
            long bytes3 = GC.GetAllocatedBytesForCurrentThread();
            _frames.RunFrame();
            long drawn = Stopwatch.GetTimestamp();
            long bytes4 = GC.GetAllocatedBytesForCurrentThread();
            cycles = Cycles() - cycles;
            return new Stage(
                Stopwatch.GetElapsedTime(start, read).TotalMicroseconds,
                Stopwatch.GetElapsedTime(read, laidOut).TotalMicroseconds,
                Stopwatch.GetElapsedTime(laidOut, updated).TotalMicroseconds,
                Stopwatch.GetElapsedTime(updated, drawn).TotalMicroseconds,
                bytes1 - bytes0,
                bytes2 - bytes1,
                bytes3 - bytes2,
                bytes4 - bytes3,
                cycles,
                GC.CollectionCount(0) - collections
            );
        }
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

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }

        public int ReadHistory(int pointerId, Span<PointerHistoryPoint> destination) => 0;
    }
}
