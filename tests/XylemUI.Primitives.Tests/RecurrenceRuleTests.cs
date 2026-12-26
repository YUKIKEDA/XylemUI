using System.Globalization;

namespace XylemUI.Primitives.Tests;

/// <summary>
/// The rule of a repeating appointment and its dates (design §13.1, "予定表の繰り返し").
/// </summary>
public sealed class RecurrenceRuleTests
{
    /// <summary>
    /// A rule built from fields falls on the days the fields name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Rules of each frequency from Wednesday, 2026-01-14, with a day given and with the day left out.
    ///
    /// Steps:
    /// - Ask for the dates of a rule up to an end.
    ///
    /// Expected:
    /// - The dates counted by hand on a calendar.
    /// </remarks>
    [Fact]
    public void GetDates_RuleOfFields_ReturnsTheDaysTheFieldsName()
    {
        var start = new DateOnly(2026, 1, 14);
        var daily = new RecurrenceRule(RecurrenceFrequency.Daily);
        var weekly = new RecurrenceRule(RecurrenceFrequency.Weekly);
        var monthly = new RecurrenceRule(RecurrenceFrequency.Monthly);
        var yearly = new RecurrenceRule(RecurrenceFrequency.Yearly);

        AssertDates("2026-01:14-17", daily, start);
        AssertDates("2026-01:14-23/3", daily with { Interval = 3 }, start);
        AssertDates("2026-01:14,21,28", weekly, start);
        AssertDates("2026-01:16,19,23,26", weekly with { DaysOfWeek = [DayOfWeek.Friday, DayOfWeek.Monday] }, start);
        AssertDates("2026-01:14 2026-02:14 2026-03:14", monthly, start);
        AssertDates("2026-01:20 2026-02:20", monthly with { DayOfMonth = 20 }, start);
        AssertDates("2026-01:31 2026-02:28 2026-03:31 2026-04:30", monthly with { DayOfMonth = -1 }, start);
        AssertDates("2026-02:9 2026-03:9", monthly with { Week = RecurrenceWeek.Second, DaysOfWeek = [DayOfWeek.Monday] }, start);
        AssertDates("2026-01:26 2026-02:23 2026-03:30", monthly with { Week = RecurrenceWeek.Last, DaysOfWeek = [DayOfWeek.Monday] }, start);
        AssertDates("2026-01:14 2027-01:14", yearly, start);
        AssertDates("2026-06:14 2027-06:14", yearly with { Month = 6 }, start);
        AssertDates("2026-12:25 2027-12:25", yearly with { Month = 12, DayOfMonth = 25 }, start);
        AssertDates("2026-11:26 2027-11:25", yearly with { Month = 11, Week = RecurrenceWeek.Fourth, DaysOfWeek = [DayOfWeek.Thursday] }, start);
    }

    /// <summary>
    /// A month or a year without the date is skipped and does not count as a time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Monthly rules on the 29th, 30th, and 31st, a rule on the last day of each month, and a yearly rule from February 29.
    ///
    /// Steps:
    /// - Ask for the dates of each with a count.
    ///
    /// Expected:
    /// - The months without the date are left out, and the count is reached by dates that exist. 2028 is a leap year.
    /// </remarks>
    [Fact]
    public void GetDates_DateAMonthDoesNotHave_SkipsTheMonthAndDoesNotCountIt()
    {
        var monthly = new RecurrenceRule(RecurrenceFrequency.Monthly) { End = RecurrenceEnd.After(4) };

        AssertAll("2026-01:31 2026-03:31 2026-05:31 2026-07:31", monthly with { DayOfMonth = 31 }, new DateOnly(2026, 1, 1));
        AssertAll("2026-01:30 2026-03:30 2026-04:30 2026-05:30", monthly, new DateOnly(2026, 1, 30));
        AssertAll("2027-12:29 2028-01:29 2028-02:29 2028-03:29", monthly, new DateOnly(2027, 12, 29));
        AssertAll("2027-01:29 2027-03:29 2027-04:29 2027-05:29", monthly, new DateOnly(2027, 1, 29));
        AssertAll("2028-01:31 2028-02:29 2028-03:31 2028-04:30", monthly with { DayOfMonth = -1 }, new DateOnly(2028, 1, 5));

        var leap = new RecurrenceRule(RecurrenceFrequency.Yearly) { End = RecurrenceEnd.After(3) };
        AssertAll("2028-02:29 2032-02:29 2036-02:29", leap, new DateOnly(2028, 2, 29));
        AssertAll("2096-02:29 2104-02:29 2108-02:29", leap, new DateOnly(2096, 2, 29));
    }

    /// <summary>
    /// The range and the end date include their days, and a count starts at the first date that matches.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rule of every Monday from Wednesday, 2026-01-14, with no end, an end on Monday 2026-02-02, an end the day before it, and
    ///   an end after 2 times.
    ///
    /// Steps:
    /// - Ask for the dates of ranges that start or end on a Monday, that lie before the start, and that start after the last time.
    ///
    /// Expected:
    /// - The Mondays on the ends are in; the start is not, since it is no Monday; nothing comes before the start or after the end.
    /// </remarks>
    [Fact]
    public void GetDates_RangeAndEnd_IncludeTheirDays()
    {
        var start = new DateOnly(2026, 1, 14);
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly) { DaysOfWeek = [DayOfWeek.Monday] };

        Assert.Equal(Days("2026-01:19,26"), rule.GetDates(start, Range("2026-01-01", "2026-01-26")));
        Assert.Equal(Days("2026-01:26"), rule.GetDates(start, Range("2026-01-20", "2026-01-26")));
        Assert.Equal(Days("2026-01:19"), rule.GetDates(start, Range("2026-01-19", "2026-01-25")));
        Assert.Empty(rule.GetDates(start, Range("2025-01-01", "2026-01-18")));
        Assert.Empty(rule.GetDates(start, Range("2025-01-01", "2025-12-31")));

        RecurrenceRule onDate = rule with { End = RecurrenceEnd.On(new DateOnly(2026, 2, 2)) };
        Assert.Equal(Days("2026-01:19,26 2026-02:2"), onDate.GetDates(start, Range("2026-01-01", "2026-12-31")));
        RecurrenceRule dayBefore = rule with { End = RecurrenceEnd.On(new DateOnly(2026, 2, 1)) };
        Assert.Equal(Days("2026-01:19,26"), dayBefore.GetDates(start, Range("2026-01-01", "2026-12-31")));

        RecurrenceRule twice = rule with { End = RecurrenceEnd.After(2) };
        Assert.Equal(Days("2026-01:19,26"), twice.GetDates(start, Range("2026-01-01", "2026-12-31")));
        Assert.Equal(Days("2026-01:26"), twice.GetDates(start, Range("2026-01-20", "2026-12-31")));
        Assert.Empty(twice.GetDates(start, Range("2026-01-27", "2026-12-31")));
    }

    /// <summary>
    /// The dates to leave out still count as times, and a date that is not the rule's leaves nothing out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A daily rule of 10 times from 2026-01-01.
    ///
    /// Steps:
    /// - Leave out January 3 and 5, the first one twice, with January 20, which the rule does not reach.
    ///
    /// Expected:
    /// - 8 dates, the last still January 10.
    /// </remarks>
    [Fact]
    public void GetDates_Except_LeavesOutDatesWithoutMakingTheRuleLonger()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Daily) { End = RecurrenceEnd.After(10) };
        DateOnly[] except = [new(2026, 1, 5), new(2026, 1, 3), new(2026, 1, 20), new(2026, 1, 3)];

        IReadOnlyList<DateOnly> dates = rule.GetDates(new DateOnly(2026, 1, 1), Range("2026-01-01", "2026-12-31"), except);

        Assert.Equal(Days("2026-01:1,2,4,6-10"), dates);
    }

    /// <summary>
    /// The walk reaches both ends of DateOnly's range without an exception, also with the largest interval.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Rules of each unit, with and without BYSETPOS and BYWEEKNO, and each start of the week.
    ///
    /// Steps:
    /// - Ask for the dates of the first days there are, and of the last ones, with an interval of 1 and of the largest number.
    /// - Ask for the first date from the last day.
    ///
    /// Expected:
    /// - No exception. The daily rule falls on DateOnly.MinValue and DateOnly.MaxValue. A rule with the largest interval falls in its
    ///   first period alone.
    /// </remarks>
    [Fact]
    public void GetDates_AtTheEndsOfDateOnly_DoesNotThrow()
    {
        string[] rules =
        [
            "FREQ=DAILY",
            "FREQ=WEEKLY;BYDAY=SU,MO,TU,WE,TH,FR,SA",
            "FREQ=WEEKLY;BYDAY=SU,MO,TU,WE,TH,FR,SA;BYSETPOS=1,-1",
            "FREQ=MONTHLY;BYMONTHDAY=1,-1",
            "FREQ=MONTHLY;BYDAY=MO,FR;BYSETPOS=1,-1",
            "FREQ=YEARLY;BYYEARDAY=1,-1",
            "FREQ=YEARLY;BYWEEKNO=1,53,-1;BYDAY=SU,MO,TU,WE,TH,FR,SA",
            "FREQ=YEARLY;BYDAY=1MO,-1FR;BYSETPOS=1,-1",
        ];
        foreach (string text in rules)
        {
            for (var weekStart = DayOfWeek.Sunday; weekStart <= DayOfWeek.Saturday; weekStart++)
            {
                RecurrenceRule rule = RecurrenceRule.Parse(text) with { WeekStart = weekStart };
                var firstDays = new DateRange(DateOnly.MinValue, new DateOnly(1, 1, 20));
                var lastDays = new DateRange(new DateOnly(9999, 12, 1), DateOnly.MaxValue);

                Assert.Contains(DateOnly.MinValue, rule.GetDates(DateOnly.MinValue, firstDays));
                Assert.Contains(DateOnly.MaxValue, rule.GetDates(DateOnly.MinValue, lastDays));
                Assert.Equal(DateOnly.MaxValue, rule.FirstDate(DateOnly.MaxValue));

                RecurrenceRule sparse = rule with { Interval = int.MaxValue };
                Assert.All(sparse.GetDates(new DateOnly(9998, 1, 1), new DateRange(DateOnly.MinValue, DateOnly.MaxValue)), static date =>
                    Assert.Equal(9998, date.Year)
                );
            }
        }
    }

    /// <summary>
    /// The first date reads neither the interval nor the end, and is null when no day matches.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Rules of every second week and month, an end before the day, February 30, and February 29 when it is a Monday, which
    ///   comes once in 28 years, and in 40 across 2100, which is not a leap year.
    ///
    /// Steps:
    /// - Ask for the first date from Wednesday, 2026-01-14, from days that match, and from the day after a Monday, February 29.
    ///
    /// Expected:
    /// - The next matching day, the day itself when it matches, and null for February 30.
    /// </remarks>
    [Fact]
    public void FirstDate_ReadsNeitherIntervalNorEnd_AndIsNullWhenNoDayMatches()
    {
        var from = new DateOnly(2026, 1, 14);
        RecurrenceRule weekly = new(RecurrenceFrequency.Weekly)
        {
            Interval = 2,
            DaysOfWeek = [DayOfWeek.Monday],
            End = RecurrenceEnd.On(new DateOnly(2020, 1, 1)),
        };
        RecurrenceRule monthly = new(RecurrenceFrequency.Monthly) { Interval = 5, DayOfMonth = 3 };

        Assert.Equal(new DateOnly(2026, 1, 19), weekly.FirstDate(from));
        Assert.Equal(new DateOnly(2026, 1, 19), weekly.FirstDate(new DateOnly(2026, 1, 19)));
        Assert.Equal(new DateOnly(2026, 1, 26), weekly.FirstDate(new DateOnly(2026, 1, 20)));
        Assert.Equal(new DateOnly(2026, 2, 3), monthly.FirstDate(from));
        Assert.Equal(from, new RecurrenceRule(RecurrenceFrequency.Yearly).FirstDate(from));
        Assert.Null(new RecurrenceRule(RecurrenceFrequency.Yearly) { Month = 2, DayOfMonth = 30 }.FirstDate(from));
        Assert.Null(RecurrenceRule.Parse("FREQ=DAILY;BYMONTH=2;BYMONTHDAY=30").FirstDate(from));
        RecurrenceRule leapMonday = RecurrenceRule.Parse("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=29;BYDAY=MO");
        Assert.Equal(new DateOnly(2044, 2, 29), leapMonday.FirstDate(from));
        Assert.Equal(new DateOnly(2112, 2, 29), leapMonday.FirstDate(new DateOnly(2072, 3, 1)));
    }

    /// <summary>
    /// A split shares the count, ends the earlier rule the day before when the end is not a count, and refuses a date that is not
    /// one after the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rule of every second week on Monday and Wednesday from Monday, 2026-01-05, with each end.
    ///
    /// Steps:
    /// - Split it at Monday, 2026-01-19, the third time.
    /// - Split it at the first time, a day it does not fall on, a day before its start, and a day after its end.
    ///
    /// Expected:
    /// - 10 times become 2 and 8. The other ends become 2026-01-18 for the earlier rule and stay for the later one. The other days
    ///   throw.
    /// </remarks>
    [Fact]
    public void Split_AtADate_SharesTheEndAndRefusesOtherDays()
    {
        var start = new DateOnly(2026, 1, 5);
        var at = new DateOnly(2026, 1, 19);
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly) { Interval = 2, DaysOfWeek = [DayOfWeek.Monday, DayOfWeek.Wednesday] };
        RecurrenceRule counted = rule with { End = RecurrenceEnd.After(10) };
        RecurrenceRule dated = rule with { End = RecurrenceEnd.On(new DateOnly(2026, 3, 1)) };
        RecurrenceEnd dayBefore = RecurrenceEnd.On(new DateOnly(2026, 1, 18));

        Assert.Equal((rule with { End = RecurrenceEnd.After(2) }, rule with { End = RecurrenceEnd.After(8) }), counted.Split(start, at));
        Assert.Equal((rule with { End = dayBefore }, rule), rule.Split(start, at));
        Assert.Equal((rule with { End = dayBefore }, dated), dated.Split(start, at));

        foreach (RecurrenceRule each in (RecurrenceRule[])[rule, counted, dated])
        {
            foreach (string day in (string[])["2026-01-05", "2026-01-12", "2026-01-20", "2025-12-22"])
            {
                Assert.Throws<ArgumentException>("at", () => each.Split(start, Day(day)));
            }
        }

        // The 11th time, and the first time after the end date.
        Assert.Throws<ArgumentException>("at", () => counted.Split(start, new DateOnly(2026, 3, 16)));
        Assert.Throws<ArgumentException>("at", () => dated.Split(start, new DateOnly(2026, 3, 2)));
    }

    /// <summary>
    /// Rules are equal by what they say.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rule of every second week on Monday and Friday.
    ///
    /// Steps:
    /// - Compare it with rules whose weekdays are in another order or given twice, and with rules that differ in one field.
    /// - Change the array the weekdays were given in.
    /// - Compare weekly rules of each week that differ in the start of the week alone.
    ///
    /// Expected:
    /// - The order and the second Monday do not count, equal rules have equal hash codes, and each other field counts. The array does
    ///   not reach the rule. The start of the week counts only for every second week.
    /// </remarks>
    [Fact]
    public void Equals_ComparesWhatTheRulesSay()
    {
        DayOfWeek[] days = [DayOfWeek.Monday, DayOfWeek.Friday];
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly) { Interval = 2, DaysOfWeek = days };
        RecurrenceRule same = rule with { DaysOfWeek = [DayOfWeek.Friday, DayOfWeek.Monday, DayOfWeek.Monday] };

        Assert.Equal(rule, same);
        Assert.Equal(rule.GetHashCode(), same.GetHashCode());
        Assert.NotEqual(rule, rule with { Frequency = RecurrenceFrequency.Monthly });
        Assert.NotEqual(rule, rule with { Interval = 3 });
        Assert.NotEqual(rule, rule with { DaysOfWeek = [DayOfWeek.Monday] });
        Assert.NotEqual(rule, rule with { Week = RecurrenceWeek.First });
        Assert.NotEqual(rule, rule with { DayOfMonth = 1 });
        Assert.NotEqual(rule, rule with { Month = 1 });
        Assert.NotEqual(rule, rule with { End = RecurrenceEnd.After(1) });
        Assert.NotEqual(rule, rule with { WeekStart = DayOfWeek.Sunday });

        days[0] = DayOfWeek.Sunday;
        Assert.Equal(same, rule);

        RecurrenceRule everyWeek = rule with { Interval = 1 };
        RecurrenceRule fromSunday = everyWeek with { WeekStart = DayOfWeek.Sunday };
        Assert.Equal(everyWeek, fromSunday);
        Assert.Equal(everyWeek.GetHashCode(), fromSunday.GetHashCode());
    }

    /// <summary>
    /// A value outside its range throws where it is set.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A monthly rule.
    ///
    /// Steps:
    /// - Set each field to the values next to its range.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException, and ArgumentNullException for weekdays of null.
    /// </remarks>
    [Fact]
    public void Fields_OutOfRange_Throw()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Monthly);
        Action[] sets =
        [
            () => _ = rule with { Interval = 0 },
            () => _ = rule with { Interval = -1 },
            () => _ = rule with { DayOfMonth = 0 },
            () => _ = rule with { DayOfMonth = 32 },
            () => _ = rule with { DayOfMonth = -2 },
            () => _ = rule with { Month = 0 },
            () => _ = rule with { Month = 13 },
            () => _ = rule with { Week = (RecurrenceWeek)5 },
            () => _ = rule with { WeekStart = (DayOfWeek)7 },
            () => _ = rule with { DaysOfWeek = [(DayOfWeek)(-1)] },
            () => _ = rule with { Frequency = (RecurrenceFrequency)5 },
            () => _ = new RecurrenceRule((RecurrenceFrequency)5),
            () => RecurrenceEnd.After(0),
            () => RecurrenceEnd.After(-1),
        ];

        Assert.All(sets, static set => Assert.Throws<ArgumentOutOfRangeException>(set));
        Assert.Throws<ArgumentNullException>(() => rule with { DaysOfWeek = null! });
    }

    /// <summary>
    /// A rule whose fields do not name one day throws from each member that needs the day, and can still be built.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Rules with both a week and a date, a week with no weekday or two, a weekday without a week, a day of a year without a month,
    ///   a field the frequency does not use, and the frequency Other.
    ///
    /// Steps:
    /// - Call GetDates, FirstDate, Split, and ToRRule of each.
    ///
    /// Expected:
    /// - InvalidOperationException from each call.
    /// </remarks>
    [Fact]
    public void Members_FieldsThatDoNotNameOneDay_Throw()
    {
        var daily = new RecurrenceRule(RecurrenceFrequency.Daily);
        var weekly = new RecurrenceRule(RecurrenceFrequency.Weekly);
        var monthly = new RecurrenceRule(RecurrenceFrequency.Monthly);
        var yearly = new RecurrenceRule(RecurrenceFrequency.Yearly);
        IReadOnlyList<DayOfWeek> monday = [DayOfWeek.Monday];
        RecurrenceRule[] rules =
        [
            monthly with
            {
                Week = RecurrenceWeek.First,
                DaysOfWeek = monday,
                DayOfMonth = 1,
            },
            monthly with
            {
                Week = RecurrenceWeek.First,
            },
            monthly with
            {
                Week = RecurrenceWeek.First,
                DaysOfWeek = [DayOfWeek.Monday, DayOfWeek.Friday],
            },
            monthly with
            {
                DaysOfWeek = monday,
            },
            monthly with
            {
                Month = 1,
            },
            yearly with
            {
                DayOfMonth = 1,
            },
            yearly with
            {
                Week = RecurrenceWeek.First,
                DaysOfWeek = monday,
            },
            yearly with
            {
                Month = 1,
                DaysOfWeek = monday,
            },
            daily with
            {
                DaysOfWeek = monday,
            },
            daily with
            {
                DayOfMonth = 1,
            },
            daily with
            {
                Month = 1,
            },
            daily with
            {
                Week = RecurrenceWeek.First,
            },
            weekly with
            {
                DayOfMonth = 1,
            },
            weekly with
            {
                Month = 1,
            },
            weekly with
            {
                Week = RecurrenceWeek.First,
                DaysOfWeek = monday,
            },
            new RecurrenceRule(RecurrenceFrequency.Other),
        ];

        var start = new DateOnly(2026, 1, 5);
        foreach (RecurrenceRule rule in rules)
        {
            Assert.Throws<InvalidOperationException>(() => rule.GetDates(start, new DateRange(start, start)));
            Assert.Throws<InvalidOperationException>(() => rule.FirstDate(start));
            Assert.Throws<InvalidOperationException>(() => rule.Split(start, start.AddDays(7)));
            Assert.Throws<InvalidOperationException>(() => rule.ToRRule());
        }
    }

    /// <summary>
    /// An end says one of three things, and its default never ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The default end, ends on the first and the last date there are, and an end after 1 time.
    ///
    /// Steps:
    /// - Read and compare them.
    ///
    /// Expected:
    /// - Each has its date or its count and not the other, and only equal ones are equal.
    /// </remarks>
    [Fact]
    public void End_SaysNeverADateOrACount()
    {
        RecurrenceEnd never = default;
        RecurrenceEnd first = RecurrenceEnd.On(DateOnly.MinValue);
        RecurrenceEnd last = RecurrenceEnd.On(DateOnly.MaxValue);
        RecurrenceEnd once = RecurrenceEnd.After(1);

        Assert.True(never == RecurrenceEnd.Never);
        Assert.Equal((null, null), (never.Date, never.Count));
        Assert.Equal((DateOnly.MinValue, null), (first.Date, first.Count));
        Assert.Equal((DateOnly.MaxValue, null), (last.Date, last.Count));
        Assert.Equal((null, 1), (once.Date, once.Count));
        Assert.True(first != never && first != last && once != never && once != first);
        Assert.Equal(last, RecurrenceEnd.On(DateOnly.MaxValue));
        Assert.Equal(last.GetHashCode(), RecurrenceEnd.On(DateOnly.MaxValue).GetHashCode());
    }

    // The dates of "2026-01:1,4-6,10-20/5 2026-02:3": the days of a month, runs of them, and runs with a step.
    internal static DateOnly[] Days(string text)
    {
        var dates = new List<DateOnly>();
        foreach (string month in text.Split(' '))
        {
            DateOnly first = Day(month[..7] + "-01");
            foreach (string run in month[8..].Split(','))
            {
                string[] step = run.Split('/');
                string[] ends = step[0].Split('-');
                for (int day = Number(ends[0]); day <= Number(ends[^1]); day += step.Length > 1 ? Number(step[1]) : 1)
                {
                    dates.Add(first.AddDays(day - 1));
                }
            }
        }

        return [.. dates];
    }

    internal static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static DateRange Range(string start, string end) => new(Day(start), Day(end));

    // The rule falls on the dates and no other from its start to the last of them.
    private static void AssertDates(string expected, RecurrenceRule rule, DateOnly start)
    {
        DateOnly[] dates = Days(expected);
        Assert.Equal(dates, rule.GetDates(start, new DateRange(start, dates[^1])));
    }

    // The rule falls on the dates and no other.
    private static void AssertAll(string expected, RecurrenceRule rule, DateOnly start) =>
        Assert.Equal(Days(expected), rule.GetDates(start, new DateRange(DateOnly.MinValue, DateOnly.MaxValue)));
}
