using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The changes of a series that a change of one occurrence stands for (design §13.1, "予定表の繰り返し", "アプリに渡す物" and "ドラッグで
// ほかの日へ動かした時"). 2027-01-04 is a Monday.
public sealed class AppointmentSeriesMathTests
{
    /// <summary>
    /// An occurrence moved by some days moves all: those of days and weeks by as many days, those of months and years to the same kind of
    /// day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A series from 9:00 to 10:00 with the rule and the first date of each case.
    ///
    /// Steps:
    /// - Move the occurrence by the days, for all.
    ///
    /// Expected:
    /// - The rule and the first date of the case, from 9:00 to 10:00, with no earlier series. The end of a daily or weekly rule moves
    ///   along; that of a monthly one only where its number of dates would change.
    /// </remarks>
    /// <param name="rule">The rule.</param>
    /// <param name="first">The first date.</param>
    /// <param name="occurrence">The occurrence moved.</param>
    /// <param name="days">The days it moves by.</param>
    /// <param name="newRule">The rule after it.</param>
    /// <param name="newFirst">The first date after it.</param>
    [UiTheory]
    [InlineData("FREQ=DAILY;UNTIL=20270110", "2027-01-04", "2027-01-06", 2, "FREQ=DAILY;UNTIL=20270112", "2027-01-06")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE", "2027-01-04", "2027-01-11", 1, "FREQ=WEEKLY;BYDAY=TU,TH", "2027-01-05")]
    [InlineData("FREQ=WEEKLY;BYDAY=SU", "2027-01-10", "2027-01-17", -8, "FREQ=WEEKLY;BYDAY=SA", "2027-01-02")]
    [InlineData("FREQ=WEEKLY", "2027-01-04", "2027-01-11", 1, "FREQ=WEEKLY", "2027-01-05")]
    [InlineData(
        "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,SU;COUNT=6",
        "2027-01-04",
        "2027-01-10",
        1,
        "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,MO;WKST=TU;COUNT=6",
        "2027-01-05"
    )]
    [InlineData("FREQ=MONTHLY;BYDAY=2MO", "2026-01-12", "2026-09-14", 1, "FREQ=MONTHLY;BYDAY=3TU", "2026-01-20")]
    [InlineData("FREQ=MONTHLY;BYDAY=2MO", "2027-01-11", "2027-02-08", 1, "FREQ=MONTHLY;BYDAY=2TU", "2027-01-12")]
    [InlineData("FREQ=MONTHLY;BYDAY=2MO", "2027-01-11", "2027-02-08", 21, "FREQ=MONTHLY;BYDAY=1MO", "2027-02-01")]
    [InlineData("FREQ=MONTHLY;BYDAY=4WE", "2027-01-27", "2027-01-27", 2, "FREQ=MONTHLY;BYDAY=-1FR", "2027-01-29")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "2027-01-29", "2027-02-26", -3, "FREQ=MONTHLY;BYDAY=-1TU", "2027-01-26")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR", "2027-01-29", "2027-01-29", -7, "FREQ=MONTHLY;BYDAY=4FR", "2027-01-22")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=31", "2027-01-31", "2027-03-31", 1, "FREQ=MONTHLY;BYMONTHDAY=1", "2027-02-01")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1", "2027-01-31", "2027-02-28", -1, "FREQ=MONTHLY;BYMONTHDAY=27", "2027-01-27")]
    [InlineData("FREQ=MONTHLY;INTERVAL=2;BYMONTHDAY=30", "2027-04-30", "2027-08-30", 1, "FREQ=MONTHLY;INTERVAL=2;BYMONTHDAY=31", "2027-08-31")]
    [InlineData(
        "FREQ=MONTHLY;BYMONTHDAY=15;UNTIL=20270320",
        "2027-01-15",
        "2027-02-15",
        1,
        "FREQ=MONTHLY;BYMONTHDAY=16;UNTIL=20270320",
        "2027-01-16"
    )]
    [InlineData(
        "FREQ=MONTHLY;BYMONTHDAY=15;UNTIL=20270320",
        "2027-01-15",
        "2027-02-15",
        10,
        "FREQ=MONTHLY;BYMONTHDAY=25;UNTIL=20270325",
        "2027-01-25"
    )]
    [InlineData("FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=31", "2026-12-31", "2027-12-31", 1, "FREQ=YEARLY;BYMONTH=1;BYMONTHDAY=1", "2027-01-01")]
    [InlineData("FREQ=YEARLY;BYMONTH=5;BYDAY=2SU", "2027-05-09", "2027-05-09", 1, "FREQ=YEARLY;BYMONTH=5;BYDAY=2MO", "2027-05-10")]
    public void All_MovedByDays_KeepsTheKindOfTheRule(string rule, string first, string occurrence, int days, string newRule, string newFirst)
    {
        AppointmentSeries series = Series(rule, first, occurrence);
        Appointment<int> before = At(series.Occurrence);
        Appointment<int> after = before with { Start = before.Start.AddDays(days), End = before.End.AddDays(days) };

        AppointmentSeriesChange<int> change = AppointmentSeriesMath.Change(series, RecurrenceScope.All, before, after);

        DateTime start = DateOnly.Parse(newFirst, null).ToDateTime(new TimeOnly(9, 0));
        AppointmentDraft expected = series.First with { Start = start, End = start.AddHours(1), Recurrence = RecurrenceRule.Parse(newRule) };
        Assert.Equal(new AppointmentSeriesChange<int>(before, RecurrenceScope.All, series.First, expected, null), change);
        Assert.Equal(days, AppointmentSeriesMath.DaysMoved(series, before, after));
    }

    /// <summary>
    /// Every date of a rule of days or weeks moves by the days its occurrence did, whichever the rule, for all and for the following ones.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 500 random rules of days and weeks, of 1 to 3 weekdays, an interval of 1 to 4, and each kind of end.
    ///
    /// Steps:
    /// - Move the third date by -10 to 10 days, for all, and for it and the following ones.
    ///
    /// Expected:
    /// - The dates of a year are those of before moved by the days. For the following ones, the earlier series has the first two, and the
    ///   new one the others moved.
    /// </remarks>
    [UiFact]
    public void DaysAndWeeks_EveryDateMovesAlike()
    {
        var random = new Random(2151);
        for (int i = 0; i < 500; i++)
        {
            var monday = new DateOnly(2027, 1, 4);
            var rule = new RecurrenceRule(random.Next(2) == 0 ? RecurrenceFrequency.Daily : RecurrenceFrequency.Weekly)
            {
                Interval = random.Next(1, 5),
            };
            if (rule.Frequency == RecurrenceFrequency.Weekly)
            {
                rule = rule with
                {
                    DaysOfWeek = [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => (DayOfWeek)random.Next(7))],
                    WeekStart = (DayOfWeek)random.Next(7),
                };
            }

            DateOnly first = rule.FirstDate(monday)!.Value;
            rule = rule with
            {
                End = random.Next(3) switch
                {
                    0 => RecurrenceEnd.Never,
                    1 => RecurrenceEnd.After(random.Next(3, 30)),
                    _ => RecurrenceEnd.On(first.AddDays(random.Next(100, 300))),
                },
            };
            int days = random.Next(-10, 11);
            IReadOnlyList<DateOnly> dates = Dates(rule, first);
            var series = new AppointmentSeries(Draft(first, rule), dates[2]);
            Appointment<int> before = At(dates[2]);
            Appointment<int> after = before with { Start = before.Start.AddDays(days), End = before.End.AddDays(days) };

            AppointmentDraft all = AppointmentSeriesMath.Change(series, RecurrenceScope.All, before, after).After!;
            AppointmentSeriesChange<int> following = AppointmentSeriesMath.Change(series, RecurrenceScope.Following, before, after);

            Assert.Equal(Moved(dates), DatesOf(all));
            Assert.Equal(dates.Take(2), DatesOf(following.Earlier!));
            Assert.Equal(Moved(dates.Skip(2)), DatesOf(following.After!));

            IEnumerable<DateOnly> Moved(IEnumerable<DateOnly> of) => of.Select(date => date.AddDays(days)).Where(static date => date < End);
        }

        IReadOnlyList<DateOnly> DatesOf(AppointmentDraft draft) =>
            [.. Dates(draft.Recurrence!, DateOnly.FromDateTime(draft.Start)).Where(static date => date < End)];
    }

    /// <summary>
    /// The following ones are split off at the occurrence, and the earlier series ends before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 Mondays from 2027-01-04, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Move the fourth, 2027-01-25, by half an hour and make it longer by an hour; then delete it; each for it and the following ones.
    ///
    /// Expected:
    /// - The earlier series has 3 times, with its own times. The new one has 7 from 2027-01-25, 9:30 to 11:30; none for the deletion.
    /// </remarks>
    [UiFact]
    public void Following_IsASeriesOfItsOwn()
    {
        AppointmentSeries series = Series("FREQ=WEEKLY;BYDAY=MO;COUNT=10", "2027-01-04", "2027-01-25");
        Appointment<int> before = At(series.Occurrence);
        Appointment<int> after = before with { Start = before.Start.AddMinutes(30), End = before.End.AddMinutes(90) };

        AppointmentSeriesChange<int> moved = AppointmentSeriesMath.Change(series, RecurrenceScope.Following, before, after);
        AppointmentSeriesChange<int> deleted = AppointmentSeriesMath.Change(series, RecurrenceScope.Following, before, null);

        AppointmentDraft earlier = series.First with { Recurrence = RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO;COUNT=3") };
        AppointmentDraft next = series.First with
        {
            Start = after.Start,
            End = after.End,
            Recurrence = RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO;COUNT=7"),
        };
        Assert.Equal(new AppointmentSeriesChange<int>(before, RecurrenceScope.Following, series.First, next, earlier), moved);
        Assert.Equal(moved with { After = null }, deleted);
    }

    /// <summary>
    /// The others move by the differences of the times, not to the times of an occurrence that was changed alone before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Mondays, 9:00 to 10:00; the second was moved alone to its Tuesday, 14:00 to 17:00.
    ///
    /// Steps:
    /// - Move it by an hour; take 30 minutes off its end; take 2 hours off its end; drop it on Thursday's all-day row; each for all.
    ///
    /// Expected:
    /// - 10:00 to 11:00; 9:00 to 9:30; 9:00 to 10:00, as the occurrence is an hour long then; all of Wednesday, two days later as the
    ///   occurrence, with the rule on Wednesdays.
    /// </remarks>
    [UiFact]
    public void All_OfAnOccurrenceChangedAlone_TakesTheDifferences()
    {
        AppointmentSeries series = Series("FREQ=WEEKLY;BYDAY=MO", "2027-01-04", "2027-01-11");
        var tuesday = new DateTime(2027, 1, 12);
        var before = new Appointment<int>(1, "a", tuesday.AddHours(14), tuesday.AddHours(17));
        DateTime monday = series.First.Start.Date;

        Assert.Equal(
            (monday.AddHours(10), monday.AddHours(11)),
            Times(before with { Start = before.Start.AddHours(1), End = before.End.AddHours(1) })
        );
        Assert.Equal((monday.AddHours(9), monday.AddHours(9.5)), Times(before with { End = before.End.AddMinutes(-30) }));
        Assert.Equal((monday.AddHours(9), monday.AddHours(10)), Times(before with { End = before.End.AddHours(-2) }));
        AppointmentDraft allDay = Change(before with { Start = tuesday.AddDays(2), End = tuesday.AddDays(3), AllDay = true });
        Assert.Equal(
            series.First with
            {
                Start = monday.AddDays(2),
                End = monday.AddDays(3),
                AllDay = true,
                Recurrence = RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=WE"),
            },
            allDay
        );

        AppointmentDraft Change(Appointment<int> after) => AppointmentSeriesMath.Change(series, RecurrenceScope.All, before, after).After!;
        (DateTime Start, DateTime End) Times(Appointment<int> after)
        {
            AppointmentDraft draft = Change(after);
            Assert.Equal(series.First.Recurrence, draft.Recurrence);
            return (draft.Start, draft.End);
        }
    }

    /// <summary>
    /// A series is split after its first date alone, and only where its rule has dates.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A series and an occurrence for each case; in the third, the first appointment is a Monday that its rule of Wednesdays skips.
    ///
    /// Steps:
    /// - Ask whether it can be split.
    ///
    /// Expected:
    /// - Not at the first date, nor for a rule of hours; else it can.
    /// </remarks>
    /// <param name="rule">The rule.</param>
    /// <param name="occurrence">The occurrence.</param>
    /// <param name="expected">Whether it can.</param>
    [UiTheory]
    [InlineData("FREQ=WEEKLY;BYDAY=MO", "2027-01-04", false)]
    [InlineData("FREQ=WEEKLY;BYDAY=MO", "2027-01-11", true)]
    [InlineData("FREQ=WEEKLY;BYDAY=WE", "2027-01-06", false)]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=4,15", "2027-01-15", true)]
    [InlineData("FREQ=HOURLY", "2027-01-11", false)]
    public void CanSplit_AfterTheFirst(string rule, string occurrence, bool expected) =>
        Assert.Equal(expected, AppointmentSeriesMath.CanSplit(Series(rule, "2027-01-04", occurrence)));

    // The dates compared are before the end of the year that both lists cover.
    private static DateOnly End => new(2027, 12, 1);

    private static IReadOnlyList<DateOnly> Dates(RecurrenceRule rule, DateOnly first) =>
        rule.GetDates(first, new DateRange(first, new DateOnly(2027, 12, 31)));

    /// <summary>
    /// An occurrence moved to another row of a timeline gives its resources to those it stands for, for all and for the following ones;
    /// one moved in its row keeps the series' own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A weekly series from Monday 2027-01-04, 9:00 to 10:00, of Ann and Bob; its occurrence of 2027-01-11, of the same.
    ///
    /// Steps:
    /// - Move the occurrence an hour later and into Cid's row in place of Ann, for all and for the following ones.
    /// - Move it an hour later in its row, for all.
    ///
    /// Expected:
    /// - The series after the change is of Cid and Bob, at 10:00, in both scopes; the earlier series of the following ones keeps Ann
    ///   and Bob.
    /// - Moved in its row, the series keeps its own list.
    /// </remarks>
    [UiFact]
    public void Resources_OfAnotherRow_GoToTheSeries()
    {
        IReadOnlyList<string> own = ["a", "b"];
        var series = new AppointmentSeries(
            Draft(new DateOnly(2027, 1, 4), RecurrenceRule.Parse("FREQ=WEEKLY")) with
            {
                Resources = own,
            },
            new DateOnly(2027, 1, 11)
        );
        Appointment<int> before = At(series.Occurrence) with { Resources = ["a", "b"] };
        Appointment<int> later = before with { Start = before.Start.AddHours(1), End = before.End.AddHours(1) };
        Appointment<int> moved = later with { Resources = ["c", "b"] };

        AppointmentSeriesChange<int> all = AppointmentSeriesMath.Change(series, RecurrenceScope.All, before, moved);
        AppointmentSeriesChange<int> following = AppointmentSeriesMath.Change(series, RecurrenceScope.Following, before, moved);
        AppointmentSeriesChange<int> inRow = AppointmentSeriesMath.Change(series, RecurrenceScope.All, before, later);

        Assert.Equal(["c", "b"], all.After!.Resources);
        Assert.Equal(new TimeOnly(10, 0), TimeOnly.FromDateTime(all.After.Start));
        Assert.Equal(["c", "b"], following.After!.Resources);
        Assert.Same(own, following.Earlier!.Resources);
        Assert.Same(own, inRow.After!.Resources);
    }

    private static AppointmentSeries Series(string rule, string first, string occurrence) =>
        new(Draft(DateOnly.Parse(first, null), RecurrenceRule.Parse(rule)), DateOnly.Parse(occurrence, null));

    private static AppointmentDraft Draft(DateOnly first, RecurrenceRule rule)
    {
        DateTime start = first.ToDateTime(new TimeOnly(9, 0));
        return new AppointmentDraft("a", start, start.AddHours(1), AllDay: false, null) { Recurrence = rule };
    }

    private static Appointment<int> At(DateOnly date)
    {
        DateTime start = date.ToDateTime(new TimeOnly(9, 0));
        return new Appointment<int>(1, "a", start, start.AddHours(1)) { Repeats = true };
    }
}
