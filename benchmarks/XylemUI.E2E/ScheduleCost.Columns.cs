using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;

namespace XylemUI.E2E;

// The schedule with a column for each resource (row SC11, design §13.1, "予定表の列の表示", "測ること"): a day of 100 resources, and the
// week of 2000-01-02 of 30, with 8 appointments a day each, in groups of ten, in a window of 1280 x 640 with text and no GPU. Timed are
// the frames that open it, scroll it 48 across and down, move it by a view across, show the period after or before, and give it
// another width; first without a look, then the Fluent one.
internal static partial class ScheduleCost
{
    private const int PerDay = 8;
    private const float ColumnsWidth = 1280;

    public static int RunColumns(bool a11yTree)
    {
        UiThread.Initialize();
        using var report = new Report("schedule-columns" + (a11yTree ? "-a11y-tree" : string.Empty));
        foreach ((int people, int days) in new[] { (100, 1), (30, 7) })
        {
            foreach (bool fluent in new[] { false, true })
            {
                using var scene = ScheduleScene.Columns(fluent, a11yTree, people, days);
                string name = $"{people}x{days}_{(fluent ? "fluent" : "plain")}_";
                scene.MeasureOpen(report, name + "open_");
                scene.MeasurePeriod(report, name + "period_", days);
                scene.MeasureScroll(report, name + "across_", new Vector2(48, 0));
                scene.MeasureScroll(report, name + "down_", new Vector2(0, 12));
                scene.MeasureView(report, name + "view_");
                scene.MeasureColumnsWidth(report, name + "width_");
            }
        }

        return 0;
    }

    // Each resource's appointments of each day: eight from 6:00, an hour and a half apart, of an hour or two, so that some overlap.
    private static Appointment<int>[] ColumnsOf(DateRange range, int people)
    {
        int days = range.End.DayNumber - range.Start.DayNumber + 1;
        DateTime first = range.Start.ToDateTime(TimeOnly.MinValue);
        var all = new Appointment<int>[people * days * PerDay];
        for (int i = 0; i < all.Length; i++)
        {
            (int column, int at) = (i / PerDay, i % PerDay);
            DateTime start = first.AddDays(column % days).AddHours(6 + (at * 1.5));
            all[i] = new Appointment<int>(
                (range.Start.DayNumber * 10_000) + i,
                $"Appointment {i + range.Start.Day}",
                start,
                start.AddHours(1 + (i % 2))
            )
            {
                Resources = [Resources[column / days].Key],
            };
        }

        return all;
    }

    private sealed partial class ScheduleScene
    {
        public static ScheduleScene Columns(bool fluent, bool a11y, int people, int days, bool drags = false)
        {
            var scene = new ScheduleScene(fluent, a11y, people * days * PerDay, month: false, timeline: true, made =>
                made.ColumnsOf(fluent, people, days, drags)
            );
            scene._width.Set(ColumnsWidth);
            scene._frames.Resize(new Size((int)ColumnsWidth, 640), 1);
            _ = scene.Fill();
            return scene;
        }

        // The frame that shows the days after or before.
        public void MeasurePeriod(Report report, string prefix, int days)
        {
            int on = 0;
            Measure(report, prefix, samples: 31, sample =>
            {
                int made = _made;
                on = days - on;
                Stage stage = Time(() => _date.Set(Sunday.AddDays(on)));
                Require(_made > made, "The other days were not made.");
                return stage;
            });
        }

        // The frame that moves the columns by a whole view, where every column is another.
        public void MeasureView(Report report, string prefix)
        {
            ScrollState columns = RowsOf();
            float view = columns.ViewportValue.Width;
            Measure(report, prefix, samples: 101, sample =>
            {
                float to = columns.OffsetValue.X > 0 ? 0 : view;
                Stage stage = Time(() => columns.ScrollTo(columns.OffsetValue with { X = to }));
                Require(columns.OffsetValue.X == to, "The columns did not scroll.");
                return stage;
            });
        }

        // The frame of a window 10 wider or narrower, which shows other columns at the least width of each.
        public void MeasureColumnsWidth(Report report, string prefix) =>
            Measure(report, prefix, samples: 31, sample => Time(() => _width.Set(_width.Peek() == ColumnsWidth ? ColumnsWidth - 10 : ColumnsWidth)));

        private Element ColumnsOf(bool fluent, int people, int days, bool drags)
        {
            var options = new ScheduleOptions<int>
            {
                Date = _date,
                View = Signal.Create(days == 7 ? ScheduleView.ResourceWeek : ScheduleView.ResourceDays(days)),
                Resources = () => Resources[..people],
                ResourceColumns = [new ScheduleResourceColumn("Seats", static one => "8"), new ScheduleResourceColumn("Floor", static one => "2")],
            };
            if (drags)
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
                return ScheduleCost.ColumnsOf(range, people);
            }

            return fluent ? Fluent.Schedule(Appointments, options) : Primitive.Schedule(Appointments, options);
        }
    }
}
