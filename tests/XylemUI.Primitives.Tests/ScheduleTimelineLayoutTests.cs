namespace XylemUI.Primitives.Tests;

// The rows of a schedule's timeline and the places in them (row SC8, design §13.1, "予定表のタイムライン"): ScheduleTimelineLayout and
// ScheduleTimelineAxis over the days from Monday 2000-01-03, with a box of at least 15 minutes. Times are given in hours from that
// Monday's midnight.
public sealed class ScheduleTimelineLayoutTests
{
    private const int Hour = 60;
    private const int Day = 24 * Hour;

    private static readonly DateOnly Monday = new(2000, 1, 3);
    private static readonly ScheduleResource[] People = [new("t", "Tanaka"), new("s", "Sato"), new("z", "Suzuki")];

    /// <summary>
    /// An appointment is one band from its start to its end, over midnight and over more than a day too, and a weekend that is not
    /// shown takes no width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The work week of Monday 3 to Friday 7 and Monday 10. Appointments from Monday 22:00 to Tuesday 2:00, from Tuesday 12:00 to
    ///   Thursday 12:00, from Friday 12:00 to Monday 12:00, from Friday 22:00 to Saturday 2:00, from Saturday 9:00 to 10:00, and from
    ///   Sunday 9:00 to Monday 9:00.
    ///
    /// Steps:
    /// - Place each.
    ///
    /// Expected:
    /// - The first three are as long as their hours, the third without the weekend's. The fourth ends with Friday and goes on after it.
    ///   The fifth has no place. The last starts with Monday and starts before it.
    /// </remarks>
    [Fact]
    public void ABand_GoesOverMidnight_AndOverAWeekendLeftOut()
    {
        var axis = new ScheduleTimelineAxis([.. Days(5), Monday.AddDays(7)], false, 15);

        Assert.Equal(new ScheduleTimelineSpan(22 * Hour, 26 * Hour, false, false), Span(axis, At("night", 22, 26)));
        Assert.Equal(new ScheduleTimelineSpan(36 * Hour, 84 * Hour, false, false), Span(axis, At("long", 36, 84)));
        Assert.Equal(new ScheduleTimelineSpan(108 * Hour, 132 * Hour, false, false), Span(axis, At("weekend", 108, 180)));
        Assert.Equal(new ScheduleTimelineSpan(118 * Hour, 120 * Hour, false, true), Span(axis, At("friday", 118, 122)));
        Assert.Null(Span(axis, At("saturday", 129, 130)));
        Assert.Equal(new ScheduleTimelineSpan(120 * Hour, 129 * Hour, true, false), Span(axis, At("sunday", 153, 177)));
    }

    /// <summary>
    /// An appointment that ends at midnight goes on after no day, also when the day after is not shown; a short one covers the least
    /// minutes inside the days shown; one outside them has no place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Monday to Friday. Appointments that end at Friday's end, that last no time at 9:00, that last no time and 5 minutes at
    ///   Friday's end, that end as Monday starts, that last no time as Saturday starts, and from Sunday to Saturday.
    ///
    /// Steps:
    /// - Place each.
    ///
    /// Expected:
    /// - The first does not go on. The next cover 9:00 to 9:15 and Friday's last 15 minutes. The two outside have no place. The last
    ///   covers all the days, and goes on at both ends.
    /// </remarks>
    [Fact]
    public void Ends_AndShortOnes_StayInTheDays()
    {
        var axis = new ScheduleTimelineAxis(Days(5), false, 15);

        Assert.Equal(new ScheduleTimelineSpan(118 * Hour, 120 * Hour, false, false), Span(axis, At("evening", 118, 120)));
        Assert.Equal(new ScheduleTimelineSpan(9 * Hour, (9 * Hour) + 15, false, false), Span(axis, At("point", 9, 9)));
        Assert.Equal(new ScheduleTimelineSpan((120 * Hour) - 15, 120 * Hour, false, false), Span(axis, At("late", 120 - (5 / 60.0), 120)));
        Assert.Null(Span(axis, At("before", -2, 0)));
        Assert.Null(Span(axis, At("after", 120, 120)));
        Assert.Equal(new ScheduleTimelineSpan(0, 120 * Hour, true, true), Span(axis, At("all", -3, 122)));
    }

    /// <summary>
    /// In a month each appointment covers the whole of the days it touches, and an all-day one does in every view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The 31 days from Monday over whole days, and 5 days over hours. Appointments of an hour on Tuesday, from Tuesday 22:00 to
    ///   Wednesday 2:00, from Tuesday 22:00 to midnight, and all day on Tuesday and Wednesday.
    ///
    /// Steps:
    /// - Place the first three over whole days, and the last over both.
    ///
    /// Expected:
    /// - Tuesday; Tuesday and Wednesday; Tuesday; and Tuesday and Wednesday in both.
    /// </remarks>
    [Fact]
    public void AMonth_DrawsWholeDays()
    {
        var month = new ScheduleTimelineAxis(Days(31), true, 15);
        var tuesday = new ScheduleTimelineSpan(Day, 2 * Day, false, false);
        ScheduleTimelineSpan both = tuesday with { End = 3 * Day };

        Assert.Equal(tuesday, Span(month, At("hour", 33, 34)));
        Assert.Equal(both, Span(month, At("night", 46, 50)));
        Assert.Equal(tuesday, Span(month, At("midnight", 46, 48)));
        Assert.Equal(both, Span(month, AllDay("trip", 1, 3)));
        Assert.Equal(both, Span(new ScheduleTimelineAxis(Days(5), false, 15), AllDay("trip", 1, 3)));
    }

    /// <summary>
    /// The days fill a view that is wider than they are at their least width, and keep that width in a narrower one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 5 days of at least 100.
    ///
    /// Steps:
    /// - Ask for a day's width in views of 499, 500, and 501.
    ///
    /// Expected:
    /// - 100, 100, and a fifth of 501.
    /// </remarks>
    [Fact]
    public void TheDays_FillAWiderView()
    {
        var axis = new ScheduleTimelineAxis(Days(5), false, 15);

        Assert.Equal((100f, 100f, 501 / 5f), (axis.DayWidth(499, 100), axis.DayWidth(500, 100), axis.DayWidth(501, 100)));
    }

    /// <summary>
    /// The row of the appointments given to nobody is first and only there with one; the resources in no group come next, and the
    /// groups in the order they first come in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Resources a of group 2, b of none, c of group 1, d of group 2. An appointment of b, and one more that names nobody, or only
    ///   a key that no resource has, or that key and b.
    ///
    /// Steps:
    /// - Make the rows with no more, and with each of the three.
    ///
    /// Expected:
    /// - b, 2, a, d, 1, c; with the row of nobody before them for the first two of the three, and not for the third, which is in b's
    ///   row. A row in a group knows its heading.
    /// </remarks>
    [Fact]
    public void TheRows_AreInTheirOrder()
    {
        ScheduleResource[] resources = [new("a", "A") { Group = "2" }, new("b", "B"), new("c", "C") { Group = "1" }, new("d", "D") { Group = "2" }];
        Appointment<string> given = At("given", 9, 10, "b");
        string[] rows = ["b", "2", "a", "d", "1", "c"];

        ScheduleTimelineLayout<string> layout = Create(resources, [given]);
        Assert.Equal(rows, layout.Rows.Select(Name));
        Assert.Equal([-1, -1, 1, 1, -1, 4], layout.Rows.Select(static row => row.Heading));
        Assert.Equal([string.Empty, .. rows], Create(resources, [given, At("free", 9, 10)]).Rows.Select(Name));
        Assert.Equal([string.Empty, .. rows], Create(resources, [given, At("gone", 9, 10, "x")]).Rows.Select(Name));
        ScheduleTimelineLayout<string> partly = Create(resources, [given, At("partly", 9, 10, "x", "b")]);
        Assert.Equal(rows, partly.Rows.Select(Name));
        Assert.Equal(2, partly.Rows[0].Appointments);
    }

    /// <summary>
    /// An appointment is in the row of each resource it names, once, and every one is in the one row of a timeline with no resources.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An appointment that names Tanaka, Sato, and Tanaka again, and one of nobody.
    ///
    /// Steps:
    /// - Make the rows of three people, and the rows with no resources.
    ///
    /// Expected:
    /// - Tanaka and Sato have it once and Suzuki has none, in a row 1 line tall. Without resources there is one row, with both.
    /// </remarks>
    [Fact]
    public void AnAppointmentOfTwo_IsInBothRows()
    {
        Appointment<string>[] appointments = [At("both", 9, 10, "t", "s", "t"), At("free", 9, 10)];

        ScheduleTimelineLayout<string> layout = Create(People, appointments);
        Assert.Equal([1, 1, 1, 0], layout.Rows.Select(static row => row.Items.Length));
        Assert.Equal(1, layout.Rows[3].Lanes);
        ScheduleTimelineRow<string> only = Assert.Single(Create(null, appointments).Rows);
        Assert.Equal((ScheduleTimelineRowKind.All, 2, 2), (only.Kind, only.Items.Length, only.Lanes));
    }

    /// <summary>
    /// For any appointments, no two of a line overlap, each is on the highest line that is free for it, and the all-day ones are over
    /// the others. The row is as tall as its lines.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 sets of 1 to 60 appointments over a week and the days around it, from a random source with a fixed seed: one in four is
    ///   all day.
    ///
    /// Steps:
    /// - Place each set in one row, and compare each box with those placed before it.
    ///
    /// Expected:
    /// - Two boxes that overlap are on different lines. Each line over a box, among those its kind can use, has a box over the box's
    ///   start. The lines of the timed ones are under all those of the all-day ones. The height is the lines' and the padding.
    /// </remarks>
    [Fact]
    public void AnyAppointments_TakeTheHighestFreeLine()
    {
        var random = new Random(2030);
        for (int set = 0; set < 200; set++)
        {
            Appointment<string>[] appointments = Any(random, 60);
            ScheduleTimelineLayout<string> layout = Create(null, appointments);
            ScheduleTimelineRow<string> row = layout.Rows[0];
            int allDay = row.Items.Where(static item => item.Appointment.AllDay).Select(static item => item.Lane + 1).DefaultIfEmpty(0).Max();
            for (int i = 0; i < row.Items.Length; i++)
            {
                ScheduleTimelineItem<string> item = row.Items[i];
                int top = item.Appointment.AllDay ? 0 : allDay;
                Assert.True(item.Lane >= top);
                ScheduleTimelineItem<string>[] before = [.. row.Items[..i].Where(other => other.Span.End > item.Span.Start && other.Lane >= top)];
                Assert.DoesNotContain(before, other => other.Lane == item.Lane);
                Assert.Equal(
                    Enumerable.Range(top, item.Lane - top),
                    before.Select(static other => other.Lane).Where(lane => lane < item.Lane).Order()
                );
            }

            Assert.Empty(row.More);
            Assert.Equal(Math.Max(1, row.Items.Select(static item => item.Lane + 1).DefaultIfEmpty(0).Max()), row.Lanes);
            Assert.Equal((row.Lanes * 20) + 8, layout.HeightOf(0, 20, 4));
        }
    }

    /// <summary>
    /// For any appointments and any limit, each is drawn or among those over the limit, which are where no line was free, and one
    /// more line is there for them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 sets as in the test above, with limits of 1 to 5 lines.
    ///
    /// Steps:
    /// - Place each set in one row, with the limit.
    ///
    /// Expected:
    /// - The drawn ones and those over the limit are all there are, once each. No line is at the limit or under it. The groups of
    ///   those over it do not overlap, and each reaches from the first start to the last end of its own. The row is one line taller
    ///   than its lines when there is such a group.
    /// </remarks>
    [Fact]
    public void AnyLimit_KeepsTheRestTogether()
    {
        var random = new Random(8088473);
        for (int set = 0; set < 200; set++)
        {
            int most = random.Next(1, 6);
            Appointment<string>[] appointments = Any(random, 60);
            var axis = new ScheduleTimelineAxis(Days(7), false, 15);
            ScheduleTimelineRow<string> row = Create(null, appointments, most).Rows[0];

            Assert.Equal(
                appointments.Where(appointment => Span(axis, appointment) is not null).Select(static appointment => appointment.Key).Order(),
                row.Items.Select(static item => item.Appointment.Key)
                    .Concat(row.More.SelectMany(static more => more.Appointments.Select(static a => a.Key)))
                    .Order()
            );
            Assert.All(row.Items, item => Assert.InRange(item.Lane, 0, most - 1));
            for (int i = 0; i < row.More.Length; i++)
            {
                ScheduleTimelineMore<string> more = row.More[i];
                ScheduleTimelineSpan[] spans = [.. more.Appointments.Select(appointment => Span(axis, appointment)!.Value)];
                Assert.Equal((spans.Min(static span => span.Start), spans.Max(static span => span.End)), (more.Start, more.End));
                Assert.True(i == 0 || row.More[i - 1].End <= more.Start);
            }

            int lines = row.Items.Select(static item => item.Lane + 1).DefaultIfEmpty(0).Max();
            Assert.Equal(Math.Max(1, lines + (row.More.Length > 0 ? 1 : 0)), row.Lanes);
        }
    }

    /// <summary>
    /// For any appointments, a folded group has no rows, and its band covers the minutes that at least one of its appointments covers;
    /// an open one has its rows and no band.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 50 sets as above, each appointment given to some of three people of one group. The folded groups name one that nobody has too.
    ///
    /// Steps:
    /// - Make the rows with the group folded and open, and look at each minute of the week.
    ///
    /// Expected:
    /// - Folded, the heading is the only row of the group, and a minute is in one band exactly when one of the group's appointments
    ///   covers it. The bands do not touch. Open, three rows follow the heading. Both count 3 people, and each appointment once.
    /// </remarks>
    [Fact]
    public void AFoldedGroup_ShowsWhenItIsBusy()
    {
        var random = new Random(8088352);
        var axis = new ScheduleTimelineAxis(Days(7), false, 15);
        ScheduleResource[] resources = [.. People.Select(static person => person with { Group = "sales" })];
        for (int set = 0; set < 50; set++)
        {
            Appointment<string>[] appointments =
            [
                .. Any(random, 12)
                    .Select(appointment => appointment with { Resources = [.. People.Where(_ => random.Next(2) == 0).Select(static p => p.Key)] }),
            ];
            ScheduleTimelineRow<string> folded = Create(resources, appointments, null, "sales", "gone").Rows[^1];
            ScheduleTimelineRow<string>[] open = Create(resources, appointments).Rows[^4..];
            ScheduleTimelineSpan[] own =
            [
                .. appointments
                    .Where(static appointment => appointment.Resources.Count > 0)
                    .Select(appointment => Span(axis, appointment))
                    .OfType<ScheduleTimelineSpan>(),
            ];

            Assert.Equal(
                (ScheduleTimelineRowKind.Group, true, 3, own.Length),
                (folded.Kind, folded.IsCollapsed, folded.Resources, folded.Appointments)
            );
            Assert.Equal(
                (ScheduleTimelineRowKind.Group, false, 3, own.Length),
                (open[0].Kind, open[0].IsCollapsed, open[0].Resources, open[0].Appointments)
            );
            Assert.Empty(open[0].Busy);
            Assert.All(open[1..], static row => Assert.Equal(ScheduleTimelineRowKind.Resource, row.Kind));
            for (int minute = 0; minute < 7 * Day; minute++)
            {
                Assert.Equal(own.Any(Covers) ? 1 : 0, folded.Busy.Count(Covers));
                bool Covers(ScheduleTimelineSpan span) => minute >= span.Start && minute < span.End;
            }

            Assert.All(folded.Busy.Zip(folded.Busy.Skip(1)), static pair => Assert.True(pair.First.End < pair.Second.Start));
        }
    }

    /// <summary>
    /// Two resources or two appointments of one key throw, and so does an appointment that ends before it starts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two resources of the key t; two appointments of the key a; an appointment from 10:00 to 9:00.
    ///
    /// Steps:
    /// - Make the rows with each.
    ///
    /// Expected:
    /// - ArgumentException for each.
    /// </remarks>
    [Fact]
    public void Mistakes_Throw()
    {
        _ = Assert.Throws<ArgumentException>(static () => Create([new("t", "Tanaka"), new("t", "Toda")], []));
        _ = Assert.Throws<ArgumentException>(static () => Create(People, [At("a", 9, 10), At("a", 11, 12)]));
        _ = Assert.Throws<ArgumentException>(static () => Create(People, [At("a", 10, 9)]));
    }

    /// <summary>
    /// The slot goes over the headings with the arrows and with Page Up and Page Down, a page goes no farther than the view, and it
    /// stops at the first and the last row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The rows a, the group G with b and c, the folded group H with d, and the group I with e; b has two appointments at one time. A
    ///   line is 20 high with no space around it: the rows' tops are at 0 (a), 20 (G), 40 (b), 80 (c), 100 (H), 120 (I), and 140 (e).
    ///
    /// Steps:
    /// - Step down and up from each end, and page by views of 10, 80, 119, 140, and 1,000.
    ///
    /// Expected:
    /// - Down goes a, b, c, e, e and up goes back to a, a. From a, the views reach b, c, c, e, and e; from e, a view of 10 reaches c, of
    ///   80 reaches c, of 119 reaches b, and of 140 reaches a.
    /// </remarks>
    [Fact]
    public void TheSlot_GoesOverHeadings_ByRowsAndPages()
    {
        ScheduleResource[] resources =
        [
            new("a", "a"),
            new("b", "b") { Group = "G" },
            new("c", "c") { Group = "G" },
            new("d", "d") { Group = "H" },
            new("e", "e") { Group = "I" },
        ];
        ScheduleTimelineLayout<string> layout = Create(resources, [At("1", 9, 10, "b"), At("2", 9, 10, "b")], null, "H");

        Assert.Equal([2, 3, 6, 6], Walk(0, 1));
        Assert.Equal([3, 2, 0, 0], Walk(6, -1));
        Assert.Equal([2, 3, 3, 6, 6], new[] { 10f, 80, 119, 140, 1_000 }.Select(view => layout.PageRow(0, 1, view, 20, 0)));
        Assert.Equal([3, 3, 2, 0], new[] { 10f, 80, 119, 140 }.Select(view => layout.PageRow(6, -1, view, 20, 0)));
        Assert.Equal(6, layout.PageRow(6, 1, 1_000, 20, 0));

        IEnumerable<int> Walk(int row, int sign) => Enumerable.Range(0, 4).Select(_ => row = layout.NextRow(row, sign));
    }

    /// <summary>
    /// From an appointment the arrows and the pages reach the one nearest in time of a row that has one, over the rows with none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Six rows of one line, 20 high. The first has an appointment at 10:00; the second none; the third at 9:00 and at 12:00; the
    ///   fourth at 8:00 and at 12:00; the last two none.
    ///
    /// Steps:
    /// - Go down from 10:00 by an arrow, and from there to the end and back. Page down by 1, 3, and 5 rows, and up from the fourth by 5.
    ///
    /// Expected:
    /// - The arrow goes to 9:00 of the third, then 8:00 of the fourth, and stays; back it goes to 9:00 and 10:00. A page of one row goes
    ///   to the third, one of three to the fourth at 8:00 (as near as 12:00, and earlier), and one of five, where no row after has any,
    ///   to the fourth too. Up it goes to 10:00.
    /// </remarks>
    [Fact]
    public void AnAppointment_GoesToTheNearestInTime_OfARowThatHasOne()
    {
        ScheduleTimelineLayout<string> layout = Create(
            [.. "abcdef".Select(static name => new ScheduleResource($"{name}", $"{name}"))],
            [At("1", 10, 11, "a"), At("2", 9, 10, "c"), At("3", 12, 13, "c"), At("4", 8, 9, "d"), At("5", 12, 13, "d")]
        );

        Assert.Equal((2, 0), layout.NextItem(0, 0, 1));
        Assert.Equal((3, 0), layout.NextItem(2, 0, 1));
        Assert.Equal((3, 0), layout.NextItem(3, 0, 1));
        Assert.Equal((2, 0), layout.NextItem(3, 0, -1));
        Assert.Equal((0, 0), layout.NextItem(2, 0, -1));
        Assert.Equal((0, 0), layout.NextItem(0, 0, -1));
        Assert.Equal([(2, 0), (3, 0), (3, 0)], new[] { 20f, 60, 100 }.Select(view => layout.PageItem(0, 0, 1, view, 20, 0)));
        Assert.Equal((0, 0), layout.PageItem(3, 0, -1, 100, 20, 0));
        Assert.Equal((3, 1), layout.PageItem(3, 1, 1, 100, 20, 0));
    }

    private static string Name(ScheduleTimelineRow<string> row) => row.Resource?.Key ?? row.Group ?? string.Empty;

    private static DateOnly[] Days(int count) => [.. Enumerable.Range(0, count).Select(static day => Monday.AddDays(day))];

    private static Appointment<string> At(string key, double start, double end, params string[] resources)
    {
        DateTime midnight = Monday.ToDateTime(TimeOnly.MinValue);
        return new Appointment<string>(key, "t", midnight.AddMinutes(Math.Round(start * Hour)), midnight.AddMinutes(Math.Round(end * Hour)))
        {
            Resources = resources,
        };
    }

    private static Appointment<string> AllDay(string key, int first, int end) => At(key, first * 24, end * 24) with { AllDay = true };

    private static ScheduleTimelineSpan? Span(ScheduleTimelineAxis axis, Appointment<string> appointment) =>
        axis.TryPlace(appointment, out ScheduleTimelineSpan span) ? span : null;

    private static ScheduleTimelineLayout<string> Create(
        ScheduleResource[]? resources,
        Appointment<string>[] appointments,
        int? most = null,
        params string[] collapsed
    ) =>
        ScheduleTimelineLayout<string>.Create(
            appointments,
            resources,
            new ScheduleTimelineAxis(Days(7), false, 15),
            new HashSet<string>(collapsed),
            most
        );

    // Up to `most` appointments of a week and the days around it.
    private static Appointment<string>[] Any(Random random, int most)
    {
        var appointments = new Appointment<string>[random.Next(1, most + 1)];
        for (int i = 0; i < appointments.Length; i++)
        {
            int day = random.Next(-2, 9);
            appointments[i] =
                random.Next(4) == 0
                    ? AllDay($"{i}", day, day + random.Next(1, 5))
                    : At($"{i}", (day * 24) + (random.Next(0, 288) / 12.0), (day * 24) + 24 + (random.Next(0, 288) / 12.0));
        }

        return appointments;
    }
}
