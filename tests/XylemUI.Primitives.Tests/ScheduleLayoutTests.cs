namespace XylemUI.Primitives.Tests;

// Where a schedule places its appointments (row SC2, design §13.1, "予定表", "日と週の格子"): ScheduleLayout over the days from Monday
// 2000-01-03, with a box of at least 15 minutes.
public sealed class ScheduleLayoutTests
{
    private static readonly DateOnly Monday = new(2000, 1, 3);

    /// <summary>
    /// Appointments that overlap in a chain share the day's width equally, by the most that overlap at one time; one that starts as
    /// another ends does not overlap it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One day with a 9:00 to 11:00, b 10:00 to 12:00, c 11:00 to 13:00, d 13:00 to 14:00, given as d, c, b, a.
    ///
    /// Steps:
    /// - Place them.
    ///
    /// Expected:
    /// - In the order a, b, c, d: a and c in the first of 2 columns, b in the second, and d alone in 1 column.
    /// </remarks>
    [Fact]
    public void Overlapping_ShareTheWidth()
    {
        ScheduleLayout<string> layout = Create(1, At("d", 13, 14), At("c", 11, 13), At("b", 10, 12), At("a", 9, 11));

        Assert.Equal([("a", 0, 2), ("b", 1, 2), ("c", 0, 2), ("d", 0, 1)], layout.Timed[0].Select(s => (s.Appointment.Key, s.Lane, s.Lanes)));
    }

    /// <summary>
    /// For any appointments, no two boxes of a day overlap both in time and across, a chain's boxes have one width, and the chain
    /// has as many columns as overlap at one time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 sets of 1 to 40 appointments of one day, from a random source with a fixed seed, of 0 to 239 minutes.
    ///
    /// Steps:
    /// - Place each set, and compare each pair of its boxes; count the boxes over each box's start.
    ///
    /// Expected:
    /// - Two boxes that overlap in time differ in the column and agree in the number of columns, which is above their columns; the
    ///   most boxes over one start of a chain is its number of columns.
    /// </remarks>
    [Fact]
    public void AnyAppointments_DoNotOverlap()
    {
        var random = new Random(1915);
        for (int set = 0; set < 200; set++)
        {
            var appointments = new Appointment<string>[random.Next(1, 41)];
            for (int i = 0; i < appointments.Length; i++)
            {
                DateTime start = Monday.ToDateTime(TimeOnly.MinValue).AddMinutes(random.Next(0, 1200));
                appointments[i] = new Appointment<string>($"{i}", "t", start, start.AddMinutes(random.Next(0, 240)));
            }

            ScheduleSegment<string>[] segments = Create(1, appointments).Timed[0];

            Assert.Equal(appointments.Length, segments.Length);
            var most = new Dictionary<int, int>();
            var chains = new int[segments.Length];
            float end = 0;
            int chain = -1;
            for (int i = 0; i < segments.Length; i++)
            {
                chain += segments[i].Start >= end ? 1 : 0;
                chains[i] = chain;
                end = Math.Max(end, segments[i].End);
                int over = 0;
                for (int j = 0; j < segments.Length; j++)
                {
                    over += segments[j].Start <= segments[i].Start && segments[j].End > segments[i].Start ? 1 : 0;
                    if (i != j && segments[j].Start < segments[i].End && segments[i].Start < segments[j].End)
                    {
                        Assert.NotEqual(segments[i].Lane, segments[j].Lane);
                        Assert.Equal(segments[i].Lanes, segments[j].Lanes);
                    }
                }

                Assert.InRange(segments[i].Lane, 0, segments[i].Lanes - 1);
                most[chain] = Math.Max(most.GetValueOrDefault(chain), over);
            }

            for (int i = 0; i < segments.Length; i++)
            {
                Assert.Equal(most[chains[i]], segments[i].Lanes);
            }
        }
    }

    /// <summary>
    /// An appointment over midnight shorter than 24 hours has a box in each day, and one of 24 hours or more is in the all-day row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two days with night, 22:00 to 6:00 on the next day, and whole, 12:00 to 12:00 on the next day.
    ///
    /// Steps:
    /// - Place them.
    ///
    /// Expected:
    /// - night from minute 1320 to 1440 on the first day, which goes on after, and from 0 to 360 on the second, which began before;
    ///   whole over both days in the all-day row.
    /// </remarks>
    [Fact]
    public void OverMidnight_IsSplitByDay()
    {
        DateTime day = Monday.ToDateTime(TimeOnly.MinValue);
        ScheduleLayout<string> layout = Create(
            2,
            new Appointment<string>("night", "t", day.AddHours(22), day.AddHours(30)),
            new Appointment<string>("whole", "t", day.AddHours(12), day.AddHours(36))
        );

        Assert.Equal(
            [("night", 1320f, 1440f, false, true), ("night", 0f, 360f, true, false)],
            layout.Timed.SelectMany(d => d).Select(s => (s.Appointment.Key, s.Start, s.End, s.ContinuesBefore, s.ContinuesAfter))
        );
        ScheduleSegment<string> whole = Assert.Single(layout.AllDay);
        Assert.Equal(("whole", 0, 2), (whole.Appointment.Key, whole.Day, whole.Days));
    }

    /// <summary>
    /// A short appointment gets a box of the least minutes, also at the end of the day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One day with point, 9:00 to 9:00, and late, 23:55 to 24:00.
    ///
    /// Steps:
    /// - Place them.
    ///
    /// Expected:
    /// - point from 540 to 555, and late from 1425 to 1440.
    /// </remarks>
    [Fact]
    public void Short_HasTheLeastHeight()
    {
        DateTime day = Monday.ToDateTime(TimeOnly.MinValue);
        ScheduleLayout<string> layout = Create(1, At("point", 9, 9), new Appointment<string>("late", "t", day.AddMinutes(1435), day.AddDays(1)));

        Assert.Equal([("point", 540f, 555f), ("late", 1425f, 1440f)], layout.Timed[0].Select(s => (s.Appointment.Key, s.Start, s.End)));
    }

    /// <summary>
    /// The end of an all-day appointment is the day after its last one; the ones that share a day are in rows of their own, the
    /// longer first, and a row takes the next one that is free.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Monday to Wednesday; one of Monday, given with the same start and end; long from the Sunday before to Tuesday; next of
    ///   Wednesday alone; out of the Thursday after.
    ///
    /// Steps:
    /// - Place them.
    ///
    /// Expected:
    /// - 2 rows: long over 2 days in the first, which began before; one in the second; next in the first. out is left out.
    /// </remarks>
    [Fact]
    public void AllDay_InRows()
    {
        ScheduleLayout<string> layout = Create(3, Days("one", 0, 0), Days("long", -1, 2), Days("next", 2, 3), Days("out", 3, 4));

        Assert.Equal(2, layout.AllDayRows);
        Assert.Equal(
            [("long", 0, 2, 0, true), ("one", 0, 1, 1, false), ("next", 2, 1, 0, false)],
            layout.AllDay.Select(s => (s.Appointment.Key, s.Day, s.Days, s.Lane, s.ContinuesBefore))
        );
    }

    /// <summary>
    /// An all-day appointment over a weekend that is not shown covers the days on both sides of it, and one inside it is left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The days Thursday, Friday, Monday; over from Friday to Monday; inside of Saturday.
    ///
    /// Steps:
    /// - Place them.
    ///
    /// Expected:
    /// - over covers the second and the third day; nothing else is in the row.
    /// </remarks>
    [Fact]
    public void AllDay_OverHiddenDays()
    {
        DateOnly[] days = [Monday.AddDays(3), Monday.AddDays(4), Monday.AddDays(7)];
        ScheduleLayout<string> layout = ScheduleLayout<string>.Create([Days("over", 4, 8), Days("inside", 5, 6)], days, 15);

        Assert.Equal([("over", 1, 2)], layout.AllDay.Select(s => (s.Appointment.Key, s.Day, s.Days)));
    }

    /// <summary>
    /// Two appointments of one key, and one that ends before it starts, are the app's mistakes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Place two appointments of the key a; place one from 10:00 to 9:00.
    ///
    /// Expected:
    /// - ArgumentException for both.
    /// </remarks>
    [Fact]
    public void Mistakes_Throw()
    {
        _ = Assert.Throws<ArgumentException>(() => Create(1, At("a", 9, 10), At("a", 11, 12)));
        _ = Assert.Throws<ArgumentException>(() => Create(1, At("a", 10, 9)));
    }

    /// <summary>
    /// The last day that a date has can be shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The day 9999-12-31 with an appointment from 10:00 to 11:00.
    ///
    /// Steps:
    /// - Place it.
    ///
    /// Expected:
    /// - A box from minute 600 to 660.
    /// </remarks>
    [Fact]
    public void LastDate_IsPlaced()
    {
        DateTime day = DateOnly.MaxValue.ToDateTime(TimeOnly.MinValue);
        ScheduleLayout<string> layout = ScheduleLayout<string>.Create(
            [new Appointment<string>("a", "t", day.AddHours(10), day.AddHours(11))],
            [DateOnly.MaxValue],
            15
        );

        Assert.Equal((600f, 660f), (layout.Timed[0][0].Start, layout.Timed[0][0].End));
    }

    private static ScheduleLayout<string> Create(int days, params Appointment<string>[] appointments) =>
        ScheduleLayout<string>.Create(appointments, [.. Enumerable.Range(0, days).Select(Monday.AddDays)], 15);

    // An appointment of Monday from an hour to another.
    private static Appointment<string> At(string key, int from, int to) =>
        new(key, "t", Monday.ToDateTime(new TimeOnly(from, 0)), Monday.ToDateTime(new TimeOnly(to, 0)));

    // An all-day appointment from a day after Monday to the day before another.
    private static Appointment<string> Days(string key, int from, int to) =>
        new(key, "t", Monday.AddDays(from).ToDateTime(TimeOnly.MinValue), Monday.AddDays(to).ToDateTime(TimeOnly.MinValue)) { AllDay = true };
}
