using System.Globalization;

namespace XylemUI.Primitives.Tests;

// Where a month of a schedule places its appointments and how many it shows (row SC3, design §13.1, "予定表", "月の格子"):
// ScheduleMonthLayout over the 42 days from Sunday 1999-12-26, the six weeks of January 2000. Day 0 is that Sunday; January 1 is day 6.
public sealed class ScheduleMonthLayoutTests
{
    private static readonly DateOnly First = new(1999, 12, 26);

    /// <summary>
    /// An appointment of many days is one band in each week it touches, and says on which side it goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An all-day appointment from day 5, a Friday, to day 15, which ends on day 16.
    ///
    /// Steps:
    /// - Read its parts by the day each starts in, where every line fits.
    ///
    /// Expected:
    /// - Day 5 for 2 days, that goes on after; day 7 for 7 days, that goes on on both sides; day 14 for 2 days, that began before.
    /// </remarks>
    [Fact]
    public void ManyDays_AreABandAWeek()
    {
        ScheduleMonthFit<string> fit = Create(AllDay("trip", 5, 16)).Fit(10);

        Assert.Equal(
            [(5, 2, false, true), (7, 7, true, true), (14, 2, true, false)],
            fit.Starts.SelectMany(static day => day).Select(static s => (s.Day, s.Days, s.ContinuesBefore, s.ContinuesAfter))
        );
    }

    /// <summary>
    /// An appointment over midnight is a band of its days; one that ends at midnight, or has no length, is a line of its day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - On day 8: night, 22:00 to 2:00 of the next day; late, 23:00 to midnight; point, 9:00 to 9:00; and day, all day.
    ///
    /// Steps:
    /// - Read each one's days and whether it is a line, whose end is above 0.
    ///
    /// Expected:
    /// - night and day are bands of 2 days and 1 day; point and late are lines.
    /// </remarks>
    [Fact]
    public void OverMidnight_IsABand()
    {
        ScheduleMonthFit<string> fit = Create(At("night", 8, 22, 26), At("late", 8, 23, 24), At("point", 8, 9, 9), AllDay("day", 8, 9)).Fit(10);

        Assert.Equal(
            [("night", 2, false), ("day", 1, false), ("point", 1, true), ("late", 1, true)],
            fit.Days[8].Select(static s => (s.Appointment.Key, s.Days, s.End > 0))
        );
    }

    /// <summary>
    /// The lines go under the bands of their day in the order of their starts, and take a line the bands leave free.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Bands: a of days 7 and 8, and b of days 8 and 9. Lines on day 9: late, at 15:00, and early, at 8:00; on day 8: noon.
    ///
    /// Steps:
    /// - Read the line of each on days 8 and 9.
    ///
    /// Expected:
    /// - Day 8: a, b, noon in 0, 1, 2. Day 9: b in 1, with early in the free line 0 over it, and late in 2.
    /// </remarks>
    [Fact]
    public void Lines_TakeTheFreePlacesUnderTheBands()
    {
        ScheduleMonthFit<string> fit = Create(
                At("late", 9, 15, 16),
                At("early", 9, 8, 9),
                At("noon", 8, 12, 13),
                AllDay("a", 7, 9),
                AllDay("b", 8, 10)
            )
            .Fit(10);

        Assert.Equal([("a", 0), ("b", 1), ("noon", 2)], fit.Days[8].Select(static s => (s.Appointment.Key, s.Lane)));
        Assert.Equal([("early", 0), ("b", 1), ("late", 2)], fit.Days[9].Select(static s => (s.Appointment.Key, s.Lane)));
    }

    /// <summary>
    /// A day shows all of its appointments where they fit, else all but the last line and the number of the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A day with 4 appointments of an hour.
    ///
    /// Steps:
    /// - Fit it into a number of lines.
    ///
    /// Expected:
    /// - 1 line: none and 4 more; 2: 1 and 3; 3: 2 and 2; 4 and 5: all 4. With 0, before the first layout, nothing and no number.
    /// </remarks>
    /// <param name="lines">The lines there is room for.</param>
    /// <param name="shown">How many show.</param>
    /// <param name="hidden">The number of the others.</param>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 4)]
    [InlineData(2, 1, 3)]
    [InlineData(3, 2, 2)]
    [InlineData(4, 4, 0)]
    [InlineData(5, 4, 0)]
    public void Fit_LeavesTheLastLineForTheNumber(int lines, int shown, int hidden)
    {
        ScheduleMonthFit<string> fit = Create(At("a", 8, 8, 9), At("b", 8, 9, 10), At("c", 8, 10, 11), At("d", 8, 11, 12)).Fit(lines);

        Assert.Equal((shown, hidden), (fit.Starts[8].Length, fit.Hidden[8]));
    }

    /// <summary>
    /// A band that has no line on some of its days shows on the others, in one row, open where it goes on, and counts among those
    /// without a line only on the days it has none; what covers a day has the band whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A band "week" of days 7 to 13, "trip" of days 8 to 12 under it, and a line on each of some days, which then has three
    ///   appointments.
    ///
    /// Steps:
    /// - Fit it into 2 lines; read the parts of the trip: the day and the days, whether it goes on before and after, whether it follows
    ///   a part; and the numbers of days 7 to 13.
    ///
    /// Expected:
    /// - The parts of the case, all in line 1; 2 more on each day with a line, and none on the others. Each day of the trip has it
    ///   second, 5 days long and open on no side.
    /// </remarks>
    /// <param name="busy">The days with a line.</param>
    /// <param name="parts">The parts, first day + days, with ".." on a side that goes on and "*" on one that follows another.</param>
    [Theory]
    [InlineData(new[] { 10 }, "8+2.. ..11+2*")]
    [InlineData(new[] { 8 }, "..9+4")]
    [InlineData(new[] { 12 }, "8+4..")]
    [InlineData(new[] { 9, 11 }, "8+1.. ..10+1..* ..12+1*")]
    [InlineData(new[] { 8, 9, 10, 11, 12 }, "")]
    [InlineData(new int[0], "8+5")]
    public void Fit_CutsABandWhereADayIsFull(int[] busy, string parts)
    {
        Appointment<string>[] lines = [.. busy.Select(static day => At($"line {day}", day, 9, 10))];
        ScheduleMonthFit<string> fit = Create([AllDay("week", 7, 14), AllDay("trip", 8, 13), .. lines]).Fit(2);
        ScheduleSegment<string>[] trip = [.. fit.Starts.SelectMany(static day => day).Where(static s => s.Appointment.Key == "trip")];

        Assert.Equal(parts, string.Join(' ', trip.Select(Text)));
        Assert.All(trip, static s => Assert.Equal(1, s.Lane));
        Assert.Equal(Enumerable.Range(7, 7).Select(day => busy.Contains(day) ? 2 : 0), fit.Hidden[7..14]);
        Assert.All(fit.Days[8..13], static day =>
            Assert.Equal((8, 5, false, false), (day[1].Day, day[1].Days, day[1].ContinuesBefore, day[1].ContinuesAfter))
        );
    }

    /// <summary>
    /// A band without one line that is free on all of its days takes another where the first is taken, so that no day with room is
    /// without it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Bands: a of days 7 to 9, b of days 8 and 9, and c of days 9 to 11. Two lines on day 9.
    ///
    /// Steps:
    /// - Fit them into 3 lines, of which day 9 with its five appointments has two.
    ///
    /// Expected:
    /// - c shows from day 10 on, in line 0; 3 more on day 9 and none elsewhere.
    /// </remarks>
    [Fact]
    public void Fit_ShowsABandOnEveryDayWithRoom()
    {
        ScheduleMonthFit<string> fit = Create(AllDay("a", 7, 10), AllDay("b", 8, 10), AllDay("c", 9, 12), At("x", 9, 9, 10), At("y", 9, 10, 11))
            .Fit(3);

        ScheduleSegment<string> c = Assert.Single(fit.Starts[10]);
        Assert.Equal(("c", 2, 0, true, false), (c.Appointment.Key, c.Days, c.Lane, c.ContinuesBefore, c.FollowsPart));
        Assert.Equal(3, fit.Hidden[9]);
        Assert.Equal(3, fit.Hidden.Sum());
    }

    /// <summary>
    /// Whatever the appointments and the room, no two share a line of a day, each day shows as many as it has room for and counts the
    /// others, and the number has a line of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 sets of up to 120 random appointments (seed 1949) that start in the month or up to 10 days around it, a third of them
    ///   of up to 12 days.
    ///
    /// Steps:
    /// - Place each set, and fit it into 1 to 8 lines.
    ///
    /// Expected:
    /// - A day shows all of its appointments where they are no more than its lines, else one less than the lines, and its number is that
    ///   of the others. The lines of those that show are all different, and the last one is free on a day with a number. A day lists
    ///   all of its appointments, those that show first. A band has one part that follows none in a week, its first.
    /// </remarks>
    [Fact]
    public void AnyAppointments_AreShownOrCounted()
    {
        var random = new Random(1949);
        for (int set = 0; set < 200; set++)
        {
            var appointments = new Appointment<string>[random.Next(1, 121)];
            for (int i = 0; i < appointments.Length; i++)
            {
                int day = random.Next(-10, 52);
                appointments[i] =
                    random.Next(3) == 0
                        ? AllDay($"{i}", day, day + random.Next(1, 13))
                        : At($"{i}", day, random.Next(0, 24), 24 + (random.Next(0, 24) * random.Next(0, 2)));
            }

            ScheduleMonthLayout<string> layout = Create(appointments);
            for (int lines = 1; lines <= 8; lines++)
            {
                ScheduleMonthFit<string> fit = layout.Fit(lines);
                ScheduleSegment<string>[] shown = [.. fit.Starts.SelectMany(static day => day)];
                for (int day = 0; day < layout.Counts.Length; day++)
                {
                    ScheduleSegment<string>[] here = [.. shown.Where(s => day >= s.Day && day < s.Day + s.Days).OrderBy(static s => s.Lane)];
                    int count = layout.Counts[day];
                    Assert.Equal(count > lines ? lines - 1 : count, here.Length);
                    Assert.Equal(count - here.Length, fit.Hidden[day]);
                    Assert.Equal(here.Length, here.Select(static s => s.Lane).Distinct().Count());
                    Assert.All(here, s => Assert.InRange(s.Lane, 0, fit.Hidden[day] > 0 ? lines - 2 : lines - 1));
                    Assert.Equal(count, fit.Days[day].Select(static s => s.Appointment.Key).Distinct().Count());
                    Assert.Equal(here.Select(static s => s.Appointment.Key), fit.Days[day][..here.Length].Select(static s => s.Appointment.Key));
                }

                foreach (IGrouping<(string, int), ScheduleSegment<string>> band in shown.GroupBy(static s => (s.Appointment.Key, s.Day / 7)))
                {
                    Assert.Equal(band.Min(static s => s.Day), Assert.Single(band, static s => !s.FollowsPart).Day);
                }
            }
        }
    }

    /// <summary>
    /// The appointments of a day are in one order: the bands first, then the earlier, then the longer, then the app's order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 sets of 120 appointments of whole days and of hours, in 42 days, so that many are equal but for the app's order, which is
    ///   their key.
    ///
    /// Steps:
    /// - Read what covers each day where no line fits, which is the order alone.
    ///
    /// Expected:
    /// - Each day is in that order.
    /// </remarks>
    [Fact]
    public void AnyAppointments_AreInTheirOrder()
    {
        var random = new Random(1950);
        for (int set = 0; set < 200; set++)
        {
            var appointments = new Appointment<string>[120];
            for (int i = 0; i < appointments.Length; i++)
            {
                int day = random.Next(0, 42);
                int hour = random.Next(8, 12);
                appointments[i] =
                    random.Next(3) == 0 ? AllDay($"{i}", day, day + random.Next(1, 4)) : At($"{i}", day, hour, hour + random.Next(1, 3));
            }

            Assert.All(Create(appointments).Fit(0).Days, static day =>
                Assert.Equal(
                    day.OrderBy(static s => s.End > 0)
                        .ThenBy(static s => s.Day)
                        .ThenBy(static s => s.Start)
                        .ThenByDescending(static s => s.Days)
                        .ThenByDescending(static s => s.End)
                        .ThenBy(static s => int.Parse(s.Appointment.Key, CultureInfo.InvariantCulture)),
                    day
                )
            );
        }
    }

    /// <summary>
    /// Appointments outside the weeks are left out, at the ends of the dates too, and the app's mistakes throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Appointments that end on the day before the first, that start on the day after the last, and on the last day.
    ///
    /// Steps:
    /// - Place them; then two of one key, and one that ends before it starts.
    ///
    /// Expected:
    /// - The one of the last day alone; an ArgumentException for each mistake.
    /// </remarks>
    [Fact]
    public void Outside_IsLeftOut_AndMistakesThrow()
    {
        ScheduleMonthLayout<string> layout = Create(AllDay("before", -3, 0), At("after", 42, 9, 10), At("last", 41, 9, 10));

        Assert.Equal(["last"], layout.Fit(10).Days.SelectMany(static day => day).Select(static s => s.Appointment.Key));
        _ = Assert.Throws<ArgumentException>(() => Create(At("a", 1, 9, 10), At("a", 2, 9, 10)));
        _ = Assert.Throws<ArgumentException>(() => Create(At("a", 1, 10, 9)));
    }

    private static string Text(ScheduleSegment<string> part) =>
        (part.ContinuesBefore ? ".." : string.Empty)
        + $"{part.Day}+{part.Days}"
        + (part.ContinuesAfter ? ".." : string.Empty)
        + (part.FollowsPart ? "*" : string.Empty);

    private static ScheduleMonthLayout<string> Create(params Appointment<string>[] appointments) =>
        ScheduleMonthLayout<string>.Create(appointments, [.. Enumerable.Range(0, 42).Select(static day => First.AddDays(day))]);

    private static Appointment<string> At(string key, int day, double from, double to)
    {
        DateTime midnight = First.AddDays(day).ToDateTime(TimeOnly.MinValue);
        return new Appointment<string>(key, key, midnight.AddHours(from), midnight.AddHours(to));
    }

    private static Appointment<string> AllDay(string key, int from, int to) => At(key, from, 0, (to - from) * 24) with { AllDay = true };
}
