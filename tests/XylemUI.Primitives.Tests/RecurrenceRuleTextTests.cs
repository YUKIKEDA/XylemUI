using System.Globalization;
using System.Text;

namespace XylemUI.Primitives.Tests;

/// <summary>
/// The text of a recurrence rule (RFC 5545, section 3.3.10; design §13.1, "予定表の繰り返し").
/// </summary>
public sealed class RecurrenceRuleTextTests
{
    /// <summary>
    /// The 37 examples of RFC 5545, section 3.8.5.3, whose unit is a day or longer fall on the dates the RFC lists.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Each example's start and rule. Its appointment starts at 9:00 in New York, and its end is a UTC time.
    ///
    /// Steps:
    /// - Read the rule with a function that turns UTC into New York's time, and ask for the dates from the start: up to 2010 for a rule
    ///   that ends, and up to the last date the RFC lists for one that does not.
    ///
    /// Expected:
    /// - The dates of the RFC. The first Friday the 13th example leaves out its start, which does not match its rule. The rules only
    ///   the text can say are not editable.
    /// </remarks>
    /// <param name="start">The start.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="editable">Whether the fields can say the rule.</param>
    /// <param name="expected">The dates, as <see cref="RecurrenceRuleTests.Days"/> reads them.</param>
    [Theory]
    [InlineData("1997-09-02", "FREQ=DAILY;COUNT=10", true, "1997-09:2-11")]
    [InlineData("1997-09-02", "FREQ=DAILY;UNTIL=19971224T000000Z", true, "1997-09:2-30 1997-10:1-31 1997-11:1-30 1997-12:1-23")]
    [InlineData("1997-09-02", "FREQ=DAILY;INTERVAL=2", true, "1997-09:2-30/2 1997-10:2-30/2 1997-11:1-29/2 1997-12:1-3/2")]
    [InlineData("1997-09-02", "FREQ=DAILY;INTERVAL=10;COUNT=5", true, "1997-09:2,12,22 1997-10:2,12")]
    [InlineData(
        "1998-01-01",
        "FREQ=YEARLY;UNTIL=20000131T140000Z;BYMONTH=1;BYDAY=SU,MO,TU,WE,TH,FR,SA",
        false,
        "1998-01:1-31 1999-01:1-31 2000-01:1-31"
    )]
    [InlineData("1998-01-01", "FREQ=DAILY;UNTIL=20000131T140000Z;BYMONTH=1", false, "1998-01:1-31 1999-01:1-31 2000-01:1-31")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;COUNT=10", true, "1997-09:2-30/7 1997-10:7-28/7 1997-11:4")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;UNTIL=19971224T000000Z", true, "1997-09:2-30/7 1997-10:7-28/7 1997-11:4-25/7 1997-12:2-23/7")]
    [InlineData(
        "1997-09-02",
        "FREQ=WEEKLY;INTERVAL=2;WKST=SU",
        true,
        "1997-09:2,16,30 1997-10:14,28 1997-11:11,25 1997-12:9,23 1998-01:6,20 1998-02:3,17"
    )]
    [InlineData("1997-09-02", "FREQ=WEEKLY;UNTIL=19971007T000000Z;WKST=SU;BYDAY=TU,TH", true, "1997-09:2,4,9,11,16,18,23,25,30 1997-10:2")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;COUNT=10;WKST=SU;BYDAY=TU,TH", true, "1997-09:2,4,9,11,16,18,23,25,30 1997-10:2")]
    [InlineData(
        "1997-09-01",
        "FREQ=WEEKLY;INTERVAL=2;UNTIL=19971224T000000Z;WKST=SU;BYDAY=MO,WE,FR",
        true,
        "1997-09:1,3,5,15,17,19,29 1997-10:1,3,13,15,17,27,29,31 1997-11:10,12,14,24,26,28 1997-12:8,10,12,22"
    )]
    [InlineData("1997-09-02", "FREQ=WEEKLY;INTERVAL=2;COUNT=8;WKST=SU;BYDAY=TU,TH", true, "1997-09:2,4,16,18,30 1997-10:2,14,16")]
    [InlineData(
        "1997-09-05",
        "FREQ=MONTHLY;COUNT=10;BYDAY=1FR",
        true,
        "1997-09:5 1997-10:3 1997-11:7 1997-12:5 1998-01:2 1998-02:6 1998-03:6 1998-04:3 1998-05:1 1998-06:5"
    )]
    [InlineData("1997-09-05", "FREQ=MONTHLY;UNTIL=19971224T000000Z;BYDAY=1FR", true, "1997-09:5 1997-10:3 1997-11:7 1997-12:5")]
    [InlineData(
        "1997-09-07",
        "FREQ=MONTHLY;INTERVAL=2;COUNT=10;BYDAY=1SU,-1SU",
        false,
        "1997-09:7,28 1997-11:2,30 1998-01:4,25 1998-03:1,29 1998-05:3,31"
    )]
    [InlineData("1997-09-22", "FREQ=MONTHLY;COUNT=6;BYDAY=-2MO", false, "1997-09:22 1997-10:20 1997-11:17 1997-12:22 1998-01:19 1998-02:16")]
    [InlineData("1997-09-28", "FREQ=MONTHLY;BYMONTHDAY=-3", false, "1997-09:28 1997-10:29 1997-11:28 1997-12:29 1998-01:29 1998-02:26")]
    [InlineData("1997-09-02", "FREQ=MONTHLY;COUNT=10;BYMONTHDAY=2,15", false, "1997-09:2,15 1997-10:2,15 1997-11:2,15 1997-12:2,15 1998-01:2,15")]
    [InlineData(
        "1997-09-30",
        "FREQ=MONTHLY;COUNT=10;BYMONTHDAY=1,-1",
        false,
        "1997-09:30 1997-10:1,31 1997-11:1,30 1997-12:1,31 1998-01:1,31 1998-02:1"
    )]
    [InlineData("1997-09-10", "FREQ=MONTHLY;INTERVAL=18;COUNT=10;BYMONTHDAY=10,11,12,13,14,15", false, "1997-09:10-15 1999-03:10-13")]
    [InlineData("1997-09-02", "FREQ=MONTHLY;INTERVAL=2;BYDAY=TU", false, "1997-09:2-30/7 1997-11:4-25/7 1998-01:6-27/7 1998-03:3-31/7")]
    [InlineData(
        "1997-06-10",
        "FREQ=YEARLY;COUNT=10;BYMONTH=6,7",
        false,
        "1997-06:10 1997-07:10 1998-06:10 1998-07:10 1999-06:10 1999-07:10 2000-06:10 2000-07:10 2001-06:10 2001-07:10"
    )]
    [InlineData(
        "1997-03-10",
        "FREQ=YEARLY;INTERVAL=2;COUNT=10;BYMONTH=1,2,3",
        false,
        "1997-03:10 1999-01:10 1999-02:10 1999-03:10 2001-01:10 2001-02:10 2001-03:10 2003-01:10 2003-02:10 2003-03:10"
    )]
    [InlineData(
        "1997-01-01",
        "FREQ=YEARLY;INTERVAL=3;COUNT=10;BYYEARDAY=1,100,200",
        false,
        "1997-01:1 1997-04:10 1997-07:19 2000-01:1 2000-04:9 2000-07:18 2003-01:1 2003-04:10 2003-07:19 2006-01:1"
    )]
    [InlineData("1997-05-19", "FREQ=YEARLY;BYDAY=20MO", false, "1997-05:19 1998-05:18 1999-05:17")]
    [InlineData("1997-05-12", "FREQ=YEARLY;BYWEEKNO=20;BYDAY=MO", false, "1997-05:12 1998-05:11 1999-05:17")]
    [InlineData("1997-03-13", "FREQ=YEARLY;BYMONTH=3;BYDAY=TH", false, "1997-03:13-27/7 1998-03:5-26/7 1999-03:4-25/7")]
    [InlineData(
        "1997-06-05",
        "FREQ=YEARLY;BYDAY=TH;BYMONTH=6,7,8",
        false,
        "1997-06:5-26/7 1997-07:3-31/7 1997-08:7-28/7 1998-06:4-25/7 1998-07:2-30/7 1998-08:6-27/7 1999-06:3-24/7 1999-07:1-29/7 1999-08:5-26/7"
    )]
    [InlineData("1997-09-02", "FREQ=MONTHLY;BYDAY=FR;BYMONTHDAY=13", false, "1998-02:13 1998-03:13 1998-11:13 1999-08:13 2000-10:13")]
    [InlineData(
        "1997-09-13",
        "FREQ=MONTHLY;BYDAY=SA;BYMONTHDAY=7,8,9,10,11,12,13",
        false,
        "1997-09:13 1997-10:11 1997-11:8 1997-12:13 1998-01:10 1998-02:7 1998-03:7 1998-04:11 1998-05:9 1998-06:13"
    )]
    [InlineData("1996-11-05", "FREQ=YEARLY;INTERVAL=4;BYMONTH=11;BYDAY=TU;BYMONTHDAY=2,3,4,5,6,7,8", false, "1996-11:5 2000-11:7 2004-11:2")]
    [InlineData("1997-09-04", "FREQ=MONTHLY;COUNT=3;BYDAY=TU,WE,TH;BYSETPOS=3", false, "1997-09:4 1997-10:7 1997-11:6")]
    [InlineData(
        "1997-09-29",
        "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-2",
        false,
        "1997-09:29 1997-10:30 1997-11:27 1997-12:30 1998-01:29 1998-02:26 1998-03:30"
    )]
    [InlineData("1997-08-05", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=MO", true, "1997-08:5,10,19,24")]
    [InlineData("1997-08-05", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=SU", true, "1997-08:5,17,19,31")]
    [InlineData("2007-01-15", "FREQ=MONTHLY;BYMONTHDAY=15,30;COUNT=5", false, "2007-01:15,30 2007-02:15 2007-03:15,30")]
    public void Parse_ExampleOfTheRfc_FallsOnItsDates(string start, string rule, bool editable, string expected)
    {
        DateOnly first = RecurrenceRuleTests.Day(start);
        DateOnly[] dates = RecurrenceRuleTests.Days(expected);

        RecurrenceRule read = RecurrenceRule.Parse(rule, NewYork, new TimeOnly(9, 0));

        DateOnly last = read.End == RecurrenceEnd.Never ? dates[^1] : new DateOnly(2010, 12, 31);
        Assert.Equal(dates, read.GetDates(first, new DateRange(first, last)));
        Assert.True(read.HasDates);
        Assert.Equal(editable, read.IsEditable);
    }

    /// <summary>
    /// A rule finer than a day is read and written back as it was, and has no dates.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The 5 examples of RFC 5545, section 3.8.5.3, that are finer than a day, and a rule of 2 minutes or 2 seconds of an hour.
    ///
    /// Steps:
    /// - Read each, write it, and ask for its dates.
    /// - Set the end of the first example, and the frequency of a copy.
    ///
    /// Expected:
    /// - The frequency is Other, HasDates and IsEditable are false, the text is the one read, its UTC end included, and the members
    ///   that need dates throw. An end that is set replaces the one read, and a frequency that is set drops the parts read.
    /// </remarks>
    [Fact]
    public void Parse_FinerThanADay_KeepsTheTextAndHasNoDates()
    {
        string[] rules =
        [
            "FREQ=HOURLY;INTERVAL=3;UNTIL=19970902T170000Z",
            "FREQ=MINUTELY;INTERVAL=15;COUNT=6",
            "FREQ=MINUTELY;INTERVAL=90;COUNT=4",
            "FREQ=DAILY;BYHOUR=9,10,11,12,13,14,15,16;BYMINUTE=0,20,40",
            "FREQ=MINUTELY;INTERVAL=20;BYHOUR=9,10,11,12,13,14,15,16",
            "FREQ=WEEKLY;BYDAY=MO;BYMINUTE=0,30",
            "FREQ=MONTHLY;BYMONTHDAY=1;BYSECOND=0,60",
            "FREQ=SECONDLY",
        ];
        var start = new DateOnly(1997, 9, 2);
        foreach (string text in rules)
        {
            RecurrenceRule rule = RecurrenceRule.Parse(text, NewYork, new TimeOnly(23, 0));

            Assert.Equal((RecurrenceFrequency.Other, false, false), (rule.Frequency, rule.HasDates, rule.IsEditable));
            Assert.Equal(text, rule.ToRRule());
            Assert.Throws<InvalidOperationException>(() => rule.GetDates(start, new DateRange(start, start)));
            Assert.Throws<InvalidOperationException>(() => rule.FirstDate(start));
            Assert.Throws<InvalidOperationException>(() => rule.Split(start, start.AddDays(1)));
        }

        RecurrenceRule hourly = RecurrenceRule.Parse(rules[0], NewYork);
        Assert.Equal((3, RecurrenceEnd.On(start)), (hourly.Interval, hourly.End));
        Assert.NotEqual(hourly, RecurrenceRule.Parse("FREQ=HOURLY;INTERVAL=3;UNTIL=19970902T180000Z", NewYork));
        Assert.Equal("FREQ=HOURLY;INTERVAL=3;COUNT=2", (hourly with { End = RecurrenceEnd.After(2) }).ToRRule());
        Assert.Equal("FREQ=DAILY;INTERVAL=3;UNTIL=19970902", (hourly with { Frequency = RecurrenceFrequency.Daily }).ToRRule());
    }

    /// <summary>
    /// One value each of the hour, the minute, and the second is once a day, so the rule has dates and keeps the time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Every Monday at 9:30:00, written with BYHOUR, BYMINUTE, and BYSECOND.
    ///
    /// Steps:
    /// - Read it, ask for its dates in January 2026, and write it.
    ///
    /// Expected:
    /// - The Mondays, and the text it was read from. The fields cannot say the time, so it is not editable.
    /// </remarks>
    [Fact]
    public void Parse_OneTimeOfTheDay_HasDatesAndKeepsTheTime()
    {
        const string Text = "FREQ=WEEKLY;BYDAY=MO;BYHOUR=9;BYMINUTE=30;BYSECOND=0";
        var start = new DateOnly(2026, 1, 5);

        RecurrenceRule rule = RecurrenceRule.Parse(Text);

        Assert.Equal((RecurrenceFrequency.Weekly, true, false), (rule.Frequency, rule.HasDates, rule.IsEditable));
        Assert.Equal(RecurrenceRuleTests.Days("2026-01:5,12,19,26"), rule.GetDates(start, new DateRange(start, new DateOnly(2026, 1, 31))));
        Assert.Equal(Text, rule.ToRRule());
    }

    /// <summary>
    /// A text the fields can say becomes fields, however it is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Texts of each kind of rule: parts in another order, small letters, a plus sign, a value given twice, a weekday chosen by
    ///   BYSETPOS, and every day that is a weekday.
    ///
    /// Steps:
    /// - Read each and compare it with the rule of the fields.
    ///
    /// Expected:
    /// - They are equal, and the rule is editable.
    /// </remarks>
    [Fact]
    public void Parse_TextTheFieldsCanSay_SetsTheFields()
    {
        var weekly = new RecurrenceRule(RecurrenceFrequency.Weekly);
        var monthly = new RecurrenceRule(RecurrenceFrequency.Monthly);
        var yearly = new RecurrenceRule(RecurrenceFrequency.Yearly);
        IReadOnlyList<DayOfWeek> monday = [DayOfWeek.Monday];
        IReadOnlyList<DayOfWeek> weekdays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        (string Text, RecurrenceRule Rule)[] cases =
        [
            ("FREQ=DAILY", new RecurrenceRule(RecurrenceFrequency.Daily)),
            ("INTERVAL=2;COUNT=3;FREQ=DAILY", new RecurrenceRule(RecurrenceFrequency.Daily) { Interval = 2, End = RecurrenceEnd.After(3) }),
            ("freq=weekly;byday=mo", weekly with { DaysOfWeek = monday }),
            ("FREQ=WEEKLY;BYDAY=MO,MO", weekly with { DaysOfWeek = monday }),
            ("FREQ=WEEKLY", weekly),
            ("FREQ=WEEKLY;INTERVAL=2;WKST=SU", weekly with { Interval = 2, WeekStart = DayOfWeek.Sunday }),
            ("FREQ=DAILY;BYDAY=MO,TU,WE,TH,FR", weekly with { DaysOfWeek = weekdays }),
            ("FREQ=MONTHLY", monthly),
            ("FREQ=MONTHLY;BYMONTHDAY=+31", monthly with { DayOfMonth = 31 }),
            ("FREQ=MONTHLY;BYMONTHDAY=-1", monthly with { DayOfMonth = -1 }),
            ("FREQ=MONTHLY;BYDAY=+1MO", monthly with { Week = RecurrenceWeek.First, DaysOfWeek = monday }),
            ("FREQ=MONTHLY;BYDAY=2MO", monthly with { Week = RecurrenceWeek.Second, DaysOfWeek = monday }),
            ("FREQ=MONTHLY;BYDAY=3MO", monthly with { Week = RecurrenceWeek.Third, DaysOfWeek = monday }),
            ("FREQ=MONTHLY;BYDAY=MO;BYSETPOS=4", monthly with { Week = RecurrenceWeek.Fourth, DaysOfWeek = monday }),
            ("FREQ=MONTHLY;BYDAY=MO;BYSETPOS=-1", monthly with { Week = RecurrenceWeek.Last, DaysOfWeek = monday }),
            ("FREQ=YEARLY", yearly),
            ("FREQ=YEARLY;BYMONTH=6", yearly with { Month = 6 }),
            ("FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=25", yearly with { Month = 12, DayOfMonth = 25 }),
            ("FREQ=YEARLY;BYDAY=-1MO;BYMONTH=5", yearly with { Month = 5, Week = RecurrenceWeek.Last, DaysOfWeek = monday }),
            ("FREQ=DAILY;UNTIL=20260131", new RecurrenceRule(RecurrenceFrequency.Daily) { End = RecurrenceEnd.On(new DateOnly(2026, 1, 31)) }),
        ];
        foreach ((string text, RecurrenceRule rule) in cases)
        {
            RecurrenceRule read = RecurrenceRule.Parse(text);

            Assert.Equal(rule, read);
            Assert.True(read.IsEditable, text);
        }
    }

    /// <summary>
    /// A text the fields cannot say is kept, written back, and dropped when a field that chooses the days is set.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Rules next to those the fields can say: a fifth weekday, two dates, a date from the end, every Monday of a month, weekdays of
    ///   every second day, a position with a numbered weekday, and a day of a year without a month.
    ///
    /// Steps:
    /// - Read and write each. Set the interval and the end of a copy, then each field that chooses the days.
    ///
    /// Expected:
    /// - The text is the one read and the rule is not editable. The interval and the end keep the parts; the other fields drop them.
    /// </remarks>
    [Fact]
    public void Parse_TextTheFieldsCannotSay_KeepsItsPartsUntilADayIsSet()
    {
        string[] rules =
        [
            "FREQ=MONTHLY;BYDAY=5MO",
            "FREQ=MONTHLY;BYMONTHDAY=1,15",
            "FREQ=MONTHLY;BYMONTHDAY=-2",
            "FREQ=MONTHLY;BYDAY=MO",
            "FREQ=MONTHLY;BYDAY=2MO;BYSETPOS=1",
            "FREQ=MONTHLY;BYMONTHDAY=1;BYSETPOS=1",
            "FREQ=MONTHLY;BYMONTH=1",
            "FREQ=DAILY;INTERVAL=2;BYDAY=MO,TU",
            "FREQ=DAILY;BYMONTHDAY=1",
            "FREQ=WEEKLY;BYMONTH=1;BYDAY=MO",
            "FREQ=WEEKLY;BYDAY=MO,TU;BYSETPOS=1;WKST=MO",
            "FREQ=YEARLY;BYMONTHDAY=1",
            "FREQ=YEARLY;BYDAY=1MO",
            "FREQ=YEARLY;BYMONTH=1,2",
            "FREQ=YEARLY;BYYEARDAY=1,-1",
            "FREQ=YEARLY;BYWEEKNO=20;WKST=SU",
        ];
        foreach (string text in rules)
        {
            RecurrenceRule rule = RecurrenceRule.Parse(text);
            Assert.False(rule.IsEditable, text);
            Assert.True(rule.HasDates, text);
            Assert.Equal(text, rule.ToRRule());
        }

        RecurrenceRule kept = RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=1,15");
        Assert.Equal(kept, RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=15,1"));
        Assert.Equal(kept.GetHashCode(), RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=15,1").GetHashCode());
        Assert.NotEqual(kept, RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=1,16"));
        Assert.NotEqual(kept, new RecurrenceRule(RecurrenceFrequency.Monthly));
        Assert.NotEqual(new RecurrenceRule(RecurrenceFrequency.Monthly), kept);
        Assert.Equal("FREQ=MONTHLY;INTERVAL=2;BYMONTHDAY=1,15;COUNT=3", (kept with { Interval = 2, End = RecurrenceEnd.After(3) }).ToRRule());
        Assert.Equal("FREQ=MONTHLY;BYMONTHDAY=3", (kept with { DayOfMonth = 3 }).ToRRule());
        Assert.Equal("FREQ=MONTHLY", (kept with { DaysOfWeek = [] }).ToRRule());
        Assert.Equal("FREQ=MONTHLY", (kept with { Week = null }).ToRRule());
        Assert.Equal("FREQ=MONTHLY", (kept with { Month = null }).ToRRule());
        Assert.Equal("FREQ=YEARLY", (kept with { Frequency = RecurrenceFrequency.Yearly }).ToRRule());
    }

    /// <summary>
    /// A text that is not a rule of RFC 5545 is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Texts with the property's name, an unknown part, a part twice, COUNT with UNTIL, a value out of its range, an empty item, and
    ///   a part that does not go with its unit.
    ///
    /// Steps:
    /// - Read each with Parse and with TryParse.
    ///
    /// Expected:
    /// - Parse throws FormatException, and TryParse returns false and no rule.
    /// </remarks>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("RRULE:FREQ=DAILY")]
    [InlineData("INTERVAL=2")]
    [InlineData("FREQ=FORTNIGHTLY")]
    [InlineData("FREQ=")]
    [InlineData("FREQ")]
    [InlineData("FREQ=DAILY;")]
    [InlineData("FREQ=DAILY; COUNT=1")]
    [InlineData("FREQ=DAILY;X-NAME=1")]
    [InlineData("FREQ=DAILY;BYEASTER=1")]
    [InlineData("FREQ=DAILY;FREQ=DAILY")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=1;BYMONTHDAY=2")]
    [InlineData("FREQ=DAILY;COUNT=1;UNTIL=20260101")]
    [InlineData("FREQ=DAILY;INTERVAL=0")]
    [InlineData("FREQ=DAILY;INTERVAL=-1")]
    [InlineData("FREQ=DAILY;INTERVAL=2147483648")]
    [InlineData("FREQ=DAILY;COUNT=0")]
    [InlineData("FREQ=DAILY;BYMONTH=0")]
    [InlineData("FREQ=DAILY;BYMONTH=13")]
    [InlineData("FREQ=DAILY;BYMONTH=-1")]
    [InlineData("FREQ=DAILY;BYMONTH=1,")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=0")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=32")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-32")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=+-1")]
    [InlineData("FREQ=YEARLY;BYYEARDAY=367")]
    [InlineData("FREQ=YEARLY;BYWEEKNO=54")]
    [InlineData("FREQ=MONTHLY;BYDAY=0MO")]
    [InlineData("FREQ=MONTHLY;BYDAY=54MO")]
    [InlineData("FREQ=MONTHLY;BYDAY=1")]
    [InlineData("FREQ=MONTHLY;BYDAY=M")]
    [InlineData("FREQ=DAILY;BYHOUR=24")]
    [InlineData("FREQ=DAILY;BYMINUTE=60")]
    [InlineData("FREQ=DAILY;BYSECOND=61")]
    [InlineData("FREQ=DAILY;WKST=1MO")]
    [InlineData("FREQ=DAILY;BYDAY=MO;BYSETPOS=367")]
    [InlineData("FREQ=DAILY;BYSETPOS=1")]
    [InlineData("FREQ=DAILY;UNTIL=20260230")]
    [InlineData("FREQ=DAILY;UNTIL=00000101")]
    [InlineData("FREQ=DAILY;UNTIL=20261301")]
    [InlineData("FREQ=DAILY;UNTIL=2026010")]
    [InlineData("FREQ=DAILY;UNTIL=20260101T240000")]
    [InlineData("FREQ=DAILY;UNTIL=20260101T006000")]
    [InlineData("FREQ=DAILY;UNTIL=20260101T000061")]
    [InlineData("FREQ=DAILY;UNTIL=20260101 000000")]
    [InlineData("FREQ=DAILY;UNTIL=20260101T000000X")]
    [InlineData("FREQ=DAILY;BYDAY=1MO")]
    [InlineData("FREQ=WEEKLY;BYDAY=1MO")]
    [InlineData("FREQ=HOURLY;BYDAY=1MO")]
    [InlineData("FREQ=YEARLY;BYWEEKNO=1;BYDAY=1MO")]
    [InlineData("FREQ=WEEKLY;BYMONTHDAY=1")]
    [InlineData("FREQ=DAILY;BYYEARDAY=1")]
    [InlineData("FREQ=WEEKLY;BYYEARDAY=1")]
    [InlineData("FREQ=MONTHLY;BYYEARDAY=1")]
    [InlineData("FREQ=MONTHLY;BYWEEKNO=1")]
    [InlineData("FREQ=HOURLY;BYWEEKNO=1")]
    public void Parse_NotARule_IsRefused(string text)
    {
        Assert.Throws<FormatException>(() => RecurrenceRule.Parse(text));
        Assert.False(RecurrenceRule.TryParse(text, out RecurrenceRule? rule));
        Assert.Null(rule);
    }

    /// <summary>
    /// Null is an error of the caller for Parse, and no rule for TryParse.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read null with each.
    ///
    /// Expected:
    /// - ArgumentNullException from Parse, and false from TryParse.
    /// </remarks>
    [Fact]
    public void Parse_Null_ThrowsAndTryParseReturnsFalse()
    {
        Assert.Throws<ArgumentNullException>("rrule", () => RecurrenceRule.Parse(null!));
        Assert.False(RecurrenceRule.TryParse(null, out _));
    }

    /// <summary>
    /// A UTC end is turned into the time shown before its date is taken, and is refused without a function that does so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Daily rules that end at 2026-01-31 02:00 UTC and 20:00 UTC, and zones 9 hours ahead of UTC and 5 behind.
    ///
    /// Steps:
    /// - Read each with each zone, and with no function.
    ///
    /// Expected:
    /// - 02:00 is January 30 in the zone behind, 20:00 is February 1 in the zone ahead, and the function is given a UTC time. No
    ///   function: FormatException, and false from TryParse.
    /// </remarks>
    [Fact]
    public void Parse_UtcEnd_TakesTheDateOfTheTimeShown()
    {
        const string Morning = "FREQ=DAILY;UNTIL=20260131T020000Z";
        const string Evening = "FREQ=DAILY;UNTIL=20260131T200000Z";

        Assert.Equal(new DateOnly(2026, 1, 30), RecurrenceRule.Parse(Morning, time => Shift(time, -5)).End.Date);
        Assert.Equal(new DateOnly(2026, 1, 31), RecurrenceRule.Parse(Morning, time => Shift(time, 9)).End.Date);
        Assert.Equal(new DateOnly(2026, 1, 31), RecurrenceRule.Parse(Evening, time => Shift(time, -5)).End.Date);
        Assert.Equal(new DateOnly(2026, 2, 1), RecurrenceRule.Parse(Evening, time => Shift(time, 9)).End.Date);
        Assert.Throws<FormatException>(() => RecurrenceRule.Parse(Morning));
        Assert.False(RecurrenceRule.TryParse(Morning, out _));
        Assert.True(RecurrenceRule.TryParse(Morning, out _, static time => time));

        static DateTime Shift(DateTime time, int hours)
        {
            Assert.Equal(DateTimeKind.Utc, time.Kind);
            return DateTime.SpecifyKind(time.AddHours(hours), DateTimeKind.Unspecified);
        }
    }

    /// <summary>
    /// A rule that ends on a day before the time the appointment starts does not fall on that day.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Daily rules that end at 9:00 on 2026-01-31, at a time of the wall clock and at a UTC time, and one that ends on the date.
    ///
    /// Steps:
    /// - Read them for appointments that start at 10:00, at 9:00, and at no given time.
    /// - Read an end at the first moment there is.
    ///
    /// Expected:
    /// - 10:00 ends on January 30, and the others on January 31. The date alone ends on January 31 always. The end before the first
    ///   date there is throws FormatException.
    /// </remarks>
    [Fact]
    public void Parse_EndBeforeTheStartTime_LeavesTheLastDayOut()
    {
        const string Local = "FREQ=DAILY;UNTIL=20260131T090000";
        var ten = new TimeOnly(10, 0);
        var last = new DateOnly(2026, 1, 31);

        Assert.Equal(last.AddDays(-1), RecurrenceRule.Parse(Local, startTime: ten).End.Date);
        Assert.Equal(last.AddDays(-1), RecurrenceRule.Parse(Local + "Z", static time => time, ten).End.Date);
        Assert.Equal(last, RecurrenceRule.Parse(Local, startTime: new TimeOnly(9, 0)).End.Date);
        Assert.Equal(last, RecurrenceRule.Parse(Local).End.Date);
        Assert.Equal(last, RecurrenceRule.Parse("FREQ=DAILY;UNTIL=20260131", startTime: ten).End.Date);
        Assert.Equal(last, RecurrenceRule.Parse("FREQ=DAILY;UNTIL=20260131T235960", startTime: ten).End.Date);
        Assert.Throws<FormatException>(() => RecurrenceRule.Parse("FREQ=DAILY;UNTIL=00010101T000000", startTime: ten));
    }

    /// <summary>
    /// The end is written as a date, or as the time a function returns, and the start of the week only where it changes a date.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A weekly rule that ends on 2026-01-31, with weeks that start on Sunday.
    ///
    /// Steps:
    /// - Write it with no function, and with functions that return a wall-clock time and a UTC time. Write it for every second week.
    ///
    /// Expected:
    /// - The date, the time, and the time with Z. WKST is there for every second week alone.
    /// </remarks>
    [Fact]
    public void ToRRule_WritesTheEndAndTheStartOfTheWeek()
    {
        var rule = new RecurrenceRule(RecurrenceFrequency.Weekly)
        {
            DaysOfWeek = [DayOfWeek.Friday, DayOfWeek.Monday, DayOfWeek.Monday],
            WeekStart = DayOfWeek.Sunday,
            End = RecurrenceEnd.On(new DateOnly(2026, 1, 31)),
        };

        Assert.Equal("FREQ=WEEKLY;BYDAY=MO,FR;UNTIL=20260131", rule.ToRRule());
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO,FR;UNTIL=20260131T093005", rule.ToRRule(static date => date.ToDateTime(new TimeOnly(9, 30, 5))));
        Assert.Equal(
            "FREQ=WEEKLY;BYDAY=MO,FR;UNTIL=20260131T003000Z",
            rule.ToRRule(static date => date.ToDateTime(new TimeOnly(0, 30), DateTimeKind.Utc))
        );
        Assert.Equal("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,FR;WKST=SU;UNTIL=20260131", (rule with { Interval = 2 }).ToRRule());
    }

    /// <summary>
    /// A long text costs memory by the values a part can have, not by its length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rule whose BYDAY, BYMONTHDAY, and BYSETPOS each repeat their values 100,000 times, about 1.6 million characters.
    ///
    /// Steps:
    /// - Read it once unmeasured, and once with the thread's allocations counted.
    ///
    /// Expected:
    /// - The rule of the values written once, for less than 16 KB.
    /// </remarks>
    [Fact]
    public void Parse_LongText_AllocatesByTheValuesAPartCanHave()
    {
        var text = new StringBuilder("FREQ=MONTHLY");
        foreach ((string name, string values) in ((string, string)[])[("BYDAY", "MO,-1TU"), ("BYMONTHDAY", "1,-1"), ("BYSETPOS", "1,2")])
        {
            text.Append(CultureInfo.InvariantCulture, $";{name}={values}");
            for (int i = 0; i < 100_000; i++)
            {
                text.Append(',').Append(values);
            }
        }

        string rrule = text.ToString();
        RecurrenceRule first = RecurrenceRule.Parse(rrule);
        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        RecurrenceRule rule = RecurrenceRule.Parse(rrule);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(RecurrenceRule.Parse("FREQ=MONTHLY;BYDAY=MO,-1TU;BYMONTHDAY=1,-1;BYSETPOS=1,2"), rule);
        Assert.Equal(first, rule);
        Assert.InRange(allocated, 1, 16 * 1024);
    }

    // New York's time under the rule of 1987 to 2006, which the examples of the RFC fall in: 4 hours behind UTC from the first Sunday
    // of April, 2:00, to the last Sunday of October, 2:00, and 5 behind in the rest of the year.
    private static DateTime NewYork(DateTime utc)
    {
        var april = new DateTime(utc.Year, 4, 1, 7, 0, 0, DateTimeKind.Utc);
        var october = new DateTime(utc.Year, 10, 31, 6, 0, 0, DateTimeKind.Utc);
        DateTime from = april.AddDays((7 - (int)april.DayOfWeek) % 7);
        DateTime to = october.AddDays(-(int)october.DayOfWeek);
        return DateTime.SpecifyKind(utc.AddHours(utc >= from && utc < to ? -4 : -5), DateTimeKind.Unspecified);
    }
}
