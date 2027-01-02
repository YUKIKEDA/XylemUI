using System.Diagnostics;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.E2E;

// The timeline of a schedule (row SC8, design §13.1, "予定表のタイムライン", "測ること"): the week of 2000-01-02 of 300 resources in groups
// of ten, with 60 appointments each and three columns beside their names, in the same window. First the layout of the rows alone, and
// the app's own making of the appointments, for which the frames of the opening and of another week wait; then the frames that open
// it, show the week after or before, scroll it 48 across and down, give it another width of the time, drag the end of the names'
// head, and fold and open a group. A pair differs in one thing: "lines_" from "plain_" by the lines of the times, and "filled_" from "plain_" by a look of the app's
// that fills the box, whose title does not stay in view.
internal static partial class ScheduleCost
{
    private const int Rows = 300;
    private const int PerRow = 60;

    private static readonly ScheduleResource[] Resources =
    [
        .. Enumerable.Range(0, Rows).Select(static i => new ScheduleResource($"r{i}", $"Resource {i}") { Group = $"Group {i / 10}" }),
    ];

    public static int RunTimeline(bool a11yTree)
    {
        UiThread.Initialize();
        using var report = new Report("schedule-timeline" + (a11yTree ? "-a11y-tree" : string.Empty));
        MeasureLayout(report);
        foreach (string look in new[] { "plain", "lines", "filled", "fluent" })
        {
            using var scene = ScheduleScene.Timeline(look, a11yTree);
            string name = look + "_";
            if (look is "plain" or "fluent")
            {
                scene.MeasureOpen(report, name + "open_");
                scene.MeasureOtherWeek(report, name + "week_");
            }

            scene.MeasureScroll(report, name + "across_", new Vector2(48, 0));
            scene.MeasureScroll(report, name + "down_", new Vector2(0, 48));
            if (look is "plain" or "fluent")
            {
                scene.MeasureWidth(report, name + "width_");
                scene.MeasureColumn(report, name + "column_");
                scene.MeasureFold(report, name + "fold_");
            }
        }

        return 0;
    }

    private static void MeasureLayout(Report report)
    {
        Appointment<int>[] appointments = TimelineWeek(new DateRange(Sunday, Sunday.AddDays(6)));
        var axis = new ScheduleTimelineAxis([.. Enumerable.Range(0, 7).Select(Sunday.AddDays)], wholeDays: false, leastMinutes: 30);
        MeasureAlone(report, "rows_", () =>
            ScheduleTimelineLayout<int>.Create(appointments, Resources, axis, null).Rows.Length == Rows + (Rows / 10)
        );

        // What the app itself does in the frames that open the timeline and show another week.
        MeasureAlone(report, "app_", static () => TimelineWeek(new DateRange(Sunday, Sunday.AddDays(6))).Length == Rows * PerRow);
    }

    private static void MeasureAlone(Report report, string prefix, Func<bool> work)
    {
        double[] times = new double[101];
        long bytes = 0;
        for (int i = -20; i < times.Length; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            bool isWhole = work();
            double time = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (!isWhole)
            {
                throw new InvalidOperationException($"The work of {prefix} gave another number of rows or appointments.");
            }

            if (i >= 0)
            {
                times[i] = time;
            }
        }

        Array.Sort(times);
        report.Number(prefix + "us_p50", times[times.Length / 2]);
        report.Number(prefix + "us_max", times[^1]);
        report.Number(prefix + "bytes", bytes);
    }

    // A row's appointments: eight or nine a day from 6:00, an hour and a half apart, of an hour or two, so that some overlap. With
    // two, the first row's first one is the second row's too.
    private static Appointment<int>[] TimelineWeek(DateRange range, bool two = false)
    {
        DateTime first = range.Start.ToDateTime(TimeOnly.MinValue);
        var week = new Appointment<int>[Rows * PerRow];
        for (int i = 0; i < week.Length; i++)
        {
            (int row, int at) = (i / PerRow, i % PerRow);
            DateTime start = first.AddDays(at % 7).AddHours(6 + (at / 7 * 1.5));
            week[i] = new Appointment<int>(
                (range.Start.DayNumber * 100_000) + i,
                $"Appointment {i + range.Start.Day}",
                start,
                start.AddHours(1 + (i % 2))
            )
            {
                Resources = two && i == 0 ? [Resources[0].Key, Resources[1].Key] : [Resources[row].Key],
            };
        }

        return week;
    }

    private sealed partial class ScheduleScene
    {
        private readonly Signal<float> _names = Signal.Create(160f);
        private readonly Signal<IReadOnlySet<string>> _folded = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());

        public static ScheduleScene Timeline(string look, bool a11y) =>
            new(look == "fluent", a11y, Rows * PerRow, month: false, timeline: true, scene => scene.TimelineOf(look));

        // The frame that shows the week after or before.
        public void MeasureOtherWeek(Report report, string prefix)
        {
            int week = 0;
            Measure(report, prefix, samples: 31, sample =>
            {
                int made = _made;
                week = 7 - week;
                Stage stage = Time(() => _date.Set(Sunday.AddDays(week)));
                Require(_made > made, "The other week was not made.");
                return stage;
            });
        }

        // The frames of a scroll that goes on for a screen and comes back, so that boxes come in and go.
        public void MeasureScroll(Report report, string prefix, Vector2 by)
        {
            ScrollState rows = RowsOf();
            int step = 0;
            Measure(report, prefix, samples: 501, sample =>
            {
                Vector2 before = rows.OffsetValue;
                Vector2 way = step++ % 40 < 20 ? by : -by;
                Stage stage = Time(() => rows.ScrollTo(before + way));
                Require(rows.OffsetValue == before + way, "The rows did not scroll.");
                return stage;
            });
        }

        // The frame of a window so wide that the time is wider than its least, and one wider.
        public void MeasureWidth(Report report, string prefix)
        {
            Measure(report, prefix, samples: 31, sample => Time(() => _width.Set(_width.Peek() == 12_000 ? 12_100 : 12_000)));
            _width.Set(960);
            _frames.RunFrame();
        }

        // A frame of a drag of the end of the names' head, 3 wider each, over and back.
        public void MeasureColumn(Report report, string prefix)
        {
            int step = 0;
            Measure(report, prefix, samples: 501, sample => Time(() => _names.Set(_names.Peek() + (step++ % 40 < 20 ? 3 : -3))));
        }

        // The frame that folds the first group or opens it.
        public void MeasureFold(Report report, string prefix)
        {
            RowsOf().ScrollTo(Vector2.Zero);
            _frames.RunFrame();
            Measure(report, prefix, samples: 31, sample =>
                Time(() => _folded.Set(_folded.Peek().Count > 0 ? new HashSet<string>() : new HashSet<string> { "Group 0" }))
            );
        }

        private Element TimelineOf(string look)
        {
            var options = new ScheduleOptions<int>
            {
                Date = _date,
                View = Signal.Create(ScheduleView.TimelineWeek),
                Resources = static () => Resources,
                ResourceNameWidth = _names,
                ResourceColumns =
                [
                    new ScheduleResourceColumn("Seats", static one => "8"),
                    new ScheduleResourceColumn("Floor", static one => "2"),
                    new ScheduleResourceColumn("Phone", static one => "100"),
                ],
                CollapsedGroups = _folded,
                Appointment = look == "filled" ? static one => Elements.Text(() => one.Appointment.Get().Title) : null,
            };
            if (look is "drag" or "drag-two")
            {
                options = options with
                {
                    Change = static _ => null,
                    CanChange = _ =>
                    {
                        _asked++;
                        return true;
                    },
                    OpenEditor = request => _draft = request.Draft,
                };
            }

            Appointment<int>[] Appointments(DateRange range)
            {
                _made += _appointments;
                return TimelineWeek(range, two: look == "drag-two");
            }

            return look switch
            {
                "fluent" => Fluent.Schedule(Appointments, options),
                "lines" => Primitive.Schedule(Appointments, options, new ScheduleDress(timelineLines: Lines)),
                _ => Primitive.Schedule(Appointments, options),
            };
        }

        // The lines of a day's hours and halves, as a theme draws them.
        private static void Lines(Element node, IReadOnlySignal<(float DayWidth, bool HasHours)> days) =>
            _ = Effect.Create(() =>
            {
                float step = days.Get().DayWidth / 48;
                _ = node.Draw(
                    (context, bounds) =>
                    {
                        for (float at = 0; at < bounds.Width; at += step)
                        {
                            context.FillRect(bounds.X + at, bounds.Y, 1, bounds.Height, Color.FromRgb(0xE0E0E0));
                        }
                    }
                );
            });

        // The scroll of the rows, which is the one that reaches over the days.
        private ScrollState RowsOf()
        {
            var open = new Stack<NodeHandle>([_root]);
            while (open.TryPop(out NodeHandle node))
            {
                if (_tree.ScrollStateOf(node) is { } scroll && scroll.MaxOffsetValue.X > 5_000)
                {
                    return scroll;
                }

                for (NodeHandle child = _tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
                {
                    open.Push(child);
                }
            }

            throw new InvalidOperationException("Nothing scrolls over the days.");
        }
    }
}
