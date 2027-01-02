namespace XylemUI.Primitives.Tests;

// The columns of a schedule that has one for each resource, and the places in them (row SC11, design §13.1, "予定表の列の表示"):
// ScheduleColumnLayout over the days from Monday 2000-01-03, with a box of at least 15 minutes. Times are in hours from that Monday's
// midnight.
public sealed class ScheduleColumnLayoutTests
{
    private const int Hour = 60;

    private static readonly DateOnly Monday = new(2000, 1, 3);
    private static readonly ScheduleResource[] People = [new("t", "Tanaka"), new("s", "Sato"), new("z", "Suzuki")];

    // Two in no group, two in G, and one in H; G comes in between those in none.
    private static readonly ScheduleResource[] Grouped =
    [
        new("a", "a"),
        new("b", "b") { Group = "G" },
        new("c", "c"),
        new("d", "d") { Group = "H" },
        new("e", "e") { Group = "G" },
    ];

    /// <summary>
    /// The days come first, each with all the resources, or the resources do, each with all the days; a single day has one order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three people over two days and over one.
    ///
    /// Steps:
    /// - Read each column's resource and day in both orders, and go back from them to the column.
    ///
    /// Expected:
    /// - Days first: t, s, z of Monday and then of Tuesday. Resources first: t of both days, then s, then z. One day: t, s, z in both.
    /// </remarks>
    [Fact]
    public void Columns_GoByDay_OrByResource()
    {
        ScheduleColumnLayout<string> days = Create(People, [], 2);
        ScheduleColumnLayout<string> resources = Create(People, [], 2, ScheduleResourceLayout.ResourcesFirst);

        Assert.Equal(["t0", "s0", "z0", "t1", "s1", "z1"], Names(days));
        Assert.Equal(["t0", "t1", "s0", "s1", "z0", "z1"], Names(resources));
        Assert.Equal(["t0", "s0", "z0"], Names(Create(People, [], 1)));
        Assert.Equal(["t0", "s0", "z0"], Names(Create(People, [], 1, ScheduleResourceLayout.ResourcesFirst)));
        foreach (ScheduleColumnLayout<string> layout in new[] { days, resources })
        {
            Assert.All(
                Enumerable.Range(0, layout.Count),
                column => Assert.Equal(column, layout.ColumnOf(layout.At(column).Line, layout.At(column).Day))
            );
        }
    }

    /// <summary>
    /// The columns fill a view they have room in, and keep their least width in a narrower one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Six columns of at least 120, which take 720; and no resource at all.
    ///
    /// Steps:
    /// - Ask for the width in views of 719, 720, and 726.
    ///
    /// Expected:
    /// - 120, 120, and 121. With no resource there is no column, and the width is the least.
    /// </remarks>
    [Fact]
    public void Columns_FillAWideView_AndKeepTheirLeastWidth()
    {
        ScheduleColumnLayout<string> layout = Create(People, [], 2);

        Assert.Equal([120f, 120f, 121f], new[] { 719f, 720, 726 }.Select(view => layout.WidthIn(view, 120)));
        Assert.Equal((0, 120f), (Create([], [], 2).Count, Create([], [], 2).WidthIn(500, 120)));
    }

    /// <summary>
    /// The appointments given to nobody have the first column of every day, while one of them is in the days shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days. An appointment of nobody on Tuesday; one of a key no resource has on Tuesday; one of nobody on Wednesday.
    ///
    /// Steps:
    /// - Make the columns with the first, with the second, and with the third.
    ///
    /// Expected:
    /// - The first and the second put a column before the people in both days; with the third, which no day shows, there is none.
    /// </remarks>
    [Fact]
    public void Unassigned_HasAColumnInEveryDay_WhileOneIsShown()
    {
        string[] with = ["-0", "t0", "s0", "z0", "-1", "t1", "s1", "z1"];

        Assert.Equal(with, Names(Create(People, [At("1", 33, 34)], 2)));
        Assert.Equal(with, Names(Create(People, [At("1", 33, 34, "gone")], 2)));
        Assert.Equal(6, Create(People, [At("1", 57, 58)], 2).Count);
        Assert.True(Create(People, [At("1", 33, 34)], 2).Lines[0].IsUnassigned);
    }

    /// <summary>
    /// An appointment is in the column of each of its resources, and those that overlap share the width of their own column alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One day. An appointment of Tanaka and Sato, who is named twice, from 9:00 to 11:00; one of Tanaka from 10:00 to 12:00.
    ///
    /// Steps:
    /// - Read the boxes of each column.
    ///
    /// Expected:
    /// - Tanaka has both, side by side in two halves; Sato has the first alone in the whole width; Suzuki has none.
    /// </remarks>
    [Fact]
    public void Overlaps_ShareTheirOwnColumn()
    {
        ScheduleColumnLayout<string> layout = Create(People, [At("both", 9, 11, "t", "s", "s"), At("one", 10, 12, "t")], 1);

        Assert.Equal([("both", 0, 2), ("one", 1, 2)], Boxes(0));
        Assert.Equal([("both", 0, 1)], Boxes(1));
        Assert.Empty(Boxes(2));

        IEnumerable<(string, int, int)> Boxes(int line) =>
            layout.Lines[line].Places.Timed[0].Select(static box => (box.Appointment.Key, box.Lane, box.Lanes));
    }

    /// <summary>
    /// An appointment of whole days is one bar where the days of a resource are side by side, and one in each day where they are not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four days. An all-day appointment of Tanaka over Monday to Wednesday, and one from the Sunday before to Monday.
    ///
    /// Steps:
    /// - Read Tanaka's bars in both orders.
    ///
    /// Expected:
    /// - Resources first: a bar of three days, and one of a day that starts before. Days first: three bars of a day for the first, that
    ///   go on before and after where there is more of it, and one for the second. Each takes two rows.
    /// </remarks>
    [Fact]
    public void ABar_IsInParts_WhereItsDaysAreApart()
    {
        Appointment<string>[] appointments = [AllDay("trip", 0, 3, "t"), AllDay("end", -1, 1, "t")];

        Assert.Equal(
            [("trip", 0, 3, false, false), ("end", 0, 1, true, false)],
            Bars(Create(People, appointments, 4, ScheduleResourceLayout.ResourcesFirst))
        );
        Assert.Equal(
            [
                ("trip", 0, 1, false, true),
                ("end", 0, 1, true, false),
                ("trip", 1, 1, true, true),
                ("trip", 2, 1, true, false),
            ],
            Bars(Create(People, appointments, 4))
        );

        static IEnumerable<(string, int, int, bool, bool)> Bars(ScheduleColumnLayout<string> layout)
        {
            Assert.Equal(2, layout.Lines[0].Places.AllDayRows);
            return layout.Lines[0].Places.AllDay.Select(
                static bar => (bar.Appointment.Key, bar.Day, bar.Days, bar.ContinuesBefore, bar.ContinuesAfter)
            );
        }
    }

    /// <summary>
    /// Those in no group come first, then the groups in the order they first come in, with a heading over each run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Five resources: a and c in no group, b and e in G, d in H; over two days in both orders, and people without groups.
    ///
    /// Steps:
    /// - Read the columns and the headings of the days, the groups, and the resources.
    ///
    /// Expected:
    /// - a, c, b, e, d. Days first: a day over five columns, in each the groups over 2 (none), 2 (G), and 1 (H), and a resource over
    ///   each. Resources first: a day over each, a resource over two, and the groups over 4, 4, and 2. Without groups, no heading.
    /// </remarks>
    [Fact]
    public void Headings_AreOverTheirRuns()
    {
        ScheduleColumnLayout<string> days = Create(Grouped, [], 2);
        ScheduleColumnLayout<string> resources = Create(Grouped, [], 2, ScheduleResourceLayout.ResourcesFirst);

        Assert.Equal(["a0", "c0", "b0", "e0", "d0", "a1", "c1", "b1", "e1", "d1"], Names(days));
        Assert.Equal([(0, 5), (5, 5)], Runs(days.DayHeadings()));
        Assert.Equal([(0, 2), (2, 2), (4, 1), (5, 2), (7, 2), (9, 1)], Runs(days.GroupHeadings()));
        Assert.Equal(Enumerable.Range(0, 10).Select(static column => (column, 1)), Runs(days.LineHeadings()));
        Assert.Equal(Enumerable.Range(0, 10).Select(static column => (column, 1)), Runs(resources.DayHeadings()));
        Assert.Equal([(0, 4), (4, 4), (8, 2)], Runs(resources.GroupHeadings()));
        Assert.Equal([(0, 2), (2, 2), (4, 2), (6, 2), (8, 2)], Runs(resources.LineHeadings()));
        Assert.Empty(Create(People, [], 2).GroupHeadings());

        // One resource has a heading in each of its days where the days come first.
        Assert.Equal([(0, 1), (1, 1)], Runs(Create([new("a", "a")], [], 2).LineHeadings()));

        static IEnumerable<(int, int)> Runs(ScheduleHeading[] headings) => headings.Select(static one => (one.Column, one.Columns));
    }

    /// <summary>
    /// A folded group has one column in every day, whose band covers a minute exactly when an appointment of the group does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 times, with a seeded random source: up to 12 appointments of 15 minutes to 20 hours over three days, each of one or both
    ///   members of G, and the unknown name "gone" folded too. Both orders.
    ///
    /// Steps:
    /// - Fold G, and compare each minute of each day with the appointments of the hours.
    ///
    /// Expected:
    /// - The columns are a, c, G, and d in each day. Each minute an appointment covers is in one band, the others in none, and there is
    ///   a gap between two bands. An appointment of both members counts once.
    /// </remarks>
    [Fact]
    public void AFoldedGroup_ShowsWhenItIsBusy()
    {
        var random = new Random(2367);
        for (int run = 0; run < 200; run++)
        {
            Appointment<string>[] appointments =
            [
                .. Enumerable
                    .Range(0, random.Next(1, 13))
                    .Select(i =>
                    {
                        double start = random.Next(0, 280) / 4.0;
                        string[] members = random.Next(3) switch
                        {
                            0 => ["b"],
                            1 => ["e"],
                            _ => ["b", "e"],
                        };
                        return At($"{i}", start, start + (random.Next(1, 81) / 4.0), members);
                    }),
            ];
            ScheduleResourceLayout order = run % 2 == 0 ? ScheduleResourceLayout.DaysFirst : ScheduleResourceLayout.ResourcesFirst;
            ScheduleColumnLayout<string> layout = Create(Grouped, appointments, 3, order, "G", "gone");
            ScheduleLine<string> group = layout.Lines[2];

            Assert.Equal(["a", "c", null, "d"], layout.Lines.Select(static line => line.Resource?.Key));
            Assert.Equal(("G", 2, false), (group.Group, group.Folded, group.IsUnassigned));
            for (int day = 0; day < 3; day++)
            {
                (float Start, float End)[] busy = group.Busy[day];
                int midnight = day * 24 * Hour;
                for (int minute = 0; minute < 24 * Hour; minute++)
                {
                    int covering = appointments.Count(one => Covers(one, midnight + minute));
                    Assert.Equal(covering > 0 ? 1 : 0, busy.Count(span => minute >= span.Start && minute < span.End));
                }

                Assert.All(busy.Zip(busy.Skip(1)), static pair => Assert.True(pair.First.End < pair.Second.Start));
                Assert.Equal(
                    appointments.Count(one => Minute(one.Start) < midnight + (24 * Hour) && Minute(one.End) > midnight),
                    group.CountOf(day)
                );
            }
        }

        static double Minute(DateTime time) => (time - Monday.ToDateTime(TimeOnly.MinValue)).TotalMinutes;
        static bool Covers(Appointment<string> one, int minute) => minute >= Minute(one.Start) && minute < Minute(one.End);
    }

    /// <summary>
    /// The slot goes over the folded groups with the arrows and the pages, a page goes no farther than the view, and it stops at the
    /// ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One day of a, c, the folded G, and d; and the same with both groups folded.
    ///
    /// Steps:
    /// - Step right and left from the ends, and page by views of 0, 2, 3, and 9 whole columns.
    ///
    /// Expected:
    /// - Right goes a, c, d, d, and left goes back to c, a, a. From a, a view of none goes to c, of 2 to c (the second is folded), of 3
    ///   and of 9 to d. From d, 1 goes to c and 9 to a. With both folded, c is the last.
    /// </remarks>
    [Fact]
    public void TheSlot_GoesOverFoldedGroups()
    {
        ScheduleColumnLayout<string> layout = Create(Grouped, [], 1, ScheduleResourceLayout.DaysFirst, "G");

        Assert.Equal([1, 3, 3], Walk(0, 1));
        Assert.Equal([1, 0, 0], Walk(3, -1));
        Assert.Equal([1, 1, 3, 3], new[] { 0, 2, 3, 9 }.Select(whole => layout.PageColumn(0, 1, whole)));
        Assert.Equal([1, 0], new[] { 1, 9 }.Select(whole => layout.PageColumn(3, -1, whole)));
        Assert.Equal(1, Create(Grouped, [], 1, ScheduleResourceLayout.DaysFirst, "G", "H").PageColumn(1, 1, 9));

        IEnumerable<int> Walk(int column, int sign) => Enumerable.Range(0, 3).Select(_ => column = layout.NextColumn(column, sign));
    }

    /// <summary>
    /// Two resources or two appointments of one key throw, and so does an appointment that ends before it starts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two resources of the key t; two appointments of the key a, of different people; an appointment from 10:00 to 9:00.
    ///
    /// Steps:
    /// - Make the columns with each.
    ///
    /// Expected:
    /// - ArgumentException for each.
    /// </remarks>
    [Fact]
    public void Mistakes_Throw()
    {
        _ = Assert.Throws<ArgumentException>(static () => Create([new("t", "Tanaka"), new("t", "Toda")], [], 1));
        _ = Assert.Throws<ArgumentException>(static () => Create(People, [At("a", 9, 10, "t"), At("a", 11, 12, "s")], 1));
        _ = Assert.Throws<ArgumentException>(static () => Create(People, [At("a", 10, 9)], 1));
    }

    /// <summary>
    /// The views with a column for each resource show the same days as the ones without, and are equal to none of the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The views of 1 and 14 days, the week, and the work week, on Wednesday 2000-01-05.
    ///
    /// Steps:
    /// - Compare the days and the step of each with those of its twin; ask for 0 and 15 days.
    ///
    /// Expected:
    /// - The same days and the same step; each is different from its twin, and no timeline. 0 and 15 throw.
    /// </remarks>
    [Fact]
    public void Views_ShowTheDaysOfTheirTwins()
    {
        (ScheduleView, ScheduleView)[] twins =
        [
            (ScheduleView.ResourceDays(1), ScheduleView.Days(1)),
            (ScheduleView.ResourceDays(14), ScheduleView.Days(14)),
            (ScheduleView.ResourceWeek, ScheduleView.Week),
            (ScheduleView.ResourceWorkWeek, ScheduleView.WorkWeek),
        ];
        foreach ((ScheduleView view, ScheduleView twin) in twins)
        {
            Assert.Equal(DatesOf(twin), DatesOf(view));
            Assert.Equal((twin.Step, true, false, false), (view.Step, view.HasResourceColumns, view.IsTimeline, view.IsMonth));
            Assert.False(twin.HasResourceColumns);
            Assert.NotEqual(twin, view);
        }

        Assert.DoesNotContain(
            true,
            new[] { ScheduleView.Month, ScheduleView.TimelineDay, ScheduleView.TimelineMonth }.Select(static view => view.HasResourceColumns)
        );
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ScheduleView.ResourceDays(0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ScheduleView.ResourceDays(15));

        static IReadOnlyList<DateOnly> DatesOf(ScheduleView view) =>
            Primitive.ScheduleDates(view, new DateOnly(2000, 1, 5), null, CldrLocales.En);
    }

    private static IEnumerable<string> Names(ScheduleColumnLayout<string> layout) =>
        Enumerable
            .Range(0, layout.Count)
            .Select(column => $"{layout.Lines[layout.At(column).Line].Resource?.Key ?? "-"}{layout.At(column).Day}");

    private static Appointment<string> At(string key, double start, double end, params string[] resources)
    {
        DateTime midnight = Monday.ToDateTime(TimeOnly.MinValue);
        return new Appointment<string>(key, "t", midnight.AddMinutes(Math.Round(start * Hour)), midnight.AddMinutes(Math.Round(end * Hour)))
        {
            Resources = resources,
        };
    }

    private static Appointment<string> AllDay(string key, int first, int end, params string[] resources) =>
        At(key, first * 24, end * 24, resources) with
        {
            AllDay = true,
        };

    private static ScheduleColumnLayout<string> Create(
        ScheduleResource[] resources,
        Appointment<string>[] appointments,
        int days,
        ScheduleResourceLayout order = ScheduleResourceLayout.DaysFirst,
        params string[] collapsed
    ) =>
        ScheduleColumnLayout<string>
            .Create(appointments, resources, [.. Enumerable.Range(0, days).Select(static day => Monday.AddDays(day))], order, 15)
            .Collapse(new HashSet<string>(collapsed));
}
