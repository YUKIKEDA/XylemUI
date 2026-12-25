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
        ScheduleMonthLayout<string> layout = Create(At("night", 8, 22, 26), At("late", 8, 23, 24), At("point", 8, 9, 9), AllDay("day", 8, 9));

        Assert.Equal(
            [("night", 2, false), ("day", 1, false), ("point", 1, true), ("late", 1, true)],
            layout.Days[8].Select(static s => (s.Appointment.Key, s.Days, s.End > 0))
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
        ScheduleMonthLayout<string> layout = Create(
            At("late", 9, 15, 16),
            At("early", 9, 8, 9),
            At("noon", 8, 12, 13),
            AllDay("a", 7, 9),
            AllDay("b", 8, 10)
        );

        Assert.Equal([("a", 0), ("b", 1), ("noon", 2)], layout.Days[8].Select(static s => (s.Appointment.Key, s.Lane)));
        Assert.Equal([("early", 0), ("b", 1), ("late", 2)], layout.Days[9].Select(static s => (s.Appointment.Key, s.Lane)));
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
    /// A band in the last line is hidden in its whole week when one of its days needs that line for the number; each of its days then
    /// says so, and the part in the week after shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Bands: a of days 11 and 12, and b of days 12 to 14, in line 1 under a; day 14 starts the next week. Day 12 has also a line.
    ///
    /// Steps:
    /// - Fit it into 2 lines.
    ///
    /// Expected:
    /// - a shows from day 11, with 2 more on day 12; day 13 has 1 more; b shows on day 14, with none more.
    /// </remarks>
    [Fact]
    public void Fit_HidesABandInItsWholeWeek()
    {
        ScheduleMonthFit<string> fit = Create(AllDay("a", 11, 13), AllDay("b", 12, 15), At("line", 12, 9, 10)).Fit(2);

        Assert.Equal((0, 2, 1, 0), (fit.Hidden[11], fit.Hidden[12], fit.Hidden[13], fit.Hidden[14]));
        Assert.Equal(["a", "b"], fit.Starts.SelectMany(static day => day).Select(static s => s.Appointment.Key));
        Assert.Equal(14, Assert.Single(fit.Starts[14]).Day);
    }

    /// <summary>
    /// Whatever the appointments and the room, no two share a line of a day, each day shows or counts all of its appointments, and
    /// the number has a line of its own.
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
    /// - The lines of a day are all different. The appointments of a day that show and its number are together all of the day's. What
    ///   shows lies in the lines there are, and in the last one only on a day without a number.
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
            foreach (ScheduleSegment<string>[] day in layout.Days)
            {
                Assert.Equal(day.Length, day.Select(static s => s.Lane).Distinct().Count());
            }

            for (int lines = 1; lines <= 8; lines++)
            {
                ScheduleMonthFit<string> fit = layout.Fit(lines);
                ScheduleSegment<string>[] shown = [.. fit.Starts.SelectMany(static day => day)];
                for (int day = 0; day < layout.Days.Length; day++)
                {
                    ScheduleSegment<string>[] here = [.. shown.Where(s => day >= s.Day && day < s.Day + s.Days)];
                    Assert.Equal(layout.Days[day].Length, here.Length + fit.Hidden[day]);
                    Assert.All(here, s => Assert.InRange(s.Lane, 0, fit.Hidden[day] > 0 ? lines - 2 : lines - 1));
                }
            }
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

        Assert.Equal(["last"], layout.Days.SelectMany(static day => day).Select(static s => s.Appointment.Key));
        _ = Assert.Throws<ArgumentException>(() => Create(At("a", 1, 9, 10), At("a", 2, 9, 10)));
        _ = Assert.Throws<ArgumentException>(() => Create(At("a", 1, 10, 9)));
    }

    private static ScheduleMonthLayout<string> Create(params Appointment<string>[] appointments) =>
        ScheduleMonthLayout<string>.Create(appointments, [.. Enumerable.Range(0, 42).Select(static day => First.AddDays(day))]);

    private static Appointment<string> At(string key, int day, double from, double to)
    {
        DateTime midnight = First.AddDays(day).ToDateTime(TimeOnly.MinValue);
        return new Appointment<string>(key, key, midnight.AddHours(from), midnight.AddHours(to));
    }

    private static Appointment<string> AllDay(string key, int from, int to) => At(key, from, 0, (to - from) * 24) with { AllDay = true };
}
