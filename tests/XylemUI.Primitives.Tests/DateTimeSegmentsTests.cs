using System.Globalization;

namespace XylemUI.Primitives.Tests;

// The segments of a segmented date and time field apart from its nodes (row B12, design §13.1, "The date and time group", "区切られた
// 欄", "キーと文字"): which segments the locale's pattern makes, typing digits and moving on, stepping and wrapping, emptying, reading,
// and the am and pm a character chooses.
public sealed class DateTimeSegmentsTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 14, 30, 45);

    /// <summary>
    /// A segment is made for each field of the joined pattern, in its order; the text between them is the pattern's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The formats of yMd joined with jm of en (M/d/y, h:mm a), ja (y/M/d H:mm), and ko (y. M. d. a h:mm), and en's with jms in 24
    ///   hours.
    ///
    /// Steps:
    /// - Make the segments of each; read their kinds in order.
    ///
    /// Expected:
    /// - en: month, day, year, hour of 12, minute, day period. ja: year, month, day, hour of 24, minute. ko: year, month, day, day
    ///   period, hour of 12, minute. en with seconds in 24 hours: month, day, year, hour of 24, minute, second.
    /// </remarks>
    [Fact]
    public void Segments_FollowThePattern()
    {
        Assert.Equal(
            [SegmentKind.Month, SegmentKind.Day, SegmentKind.Year, SegmentKind.Hour12, SegmentKind.Minute, SegmentKind.DayPeriod],
            Kinds(Make("en"))
        );
        Assert.Equal([SegmentKind.Year, SegmentKind.Month, SegmentKind.Day, SegmentKind.Hour24, SegmentKind.Minute], Kinds(Make("ja")));
        Assert.Equal(
            [SegmentKind.Year, SegmentKind.Month, SegmentKind.Day, SegmentKind.DayPeriod, SegmentKind.Hour12, SegmentKind.Minute],
            Kinds(Make("ko"))
        );
        Assert.Equal(
            [SegmentKind.Month, SegmentKind.Day, SegmentKind.Year, SegmentKind.Hour24, SegmentKind.Minute, SegmentKind.Second],
            Kinds(Make("en", seconds: true, use24HourFormat: true))
        );
    }

    /// <summary>
    /// A digit goes into the segment, and the typing moves on when the segment's digits are full or no digit after it could stay;
    /// a digit that would pass the greatest starts the number again (design §13.1, "キーと文字").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - en's segments, empty.
    ///
    /// Steps:
    /// - Type each row's digits into the row's segment, from a fresh start, and read the number and whether the last digit moved on.
    ///
    /// Expected:
    /// - Month 1: 1, stays (10 to 12 could follow); month 1 2: 12, moves on (two digits); month 3: 3, moves on (30 is past 12); month
    ///   0 5: 5, moves on; month 1 5: 5, moves on (15 is past 12, so 5 starts again and 50 is past 12); day 3: 3, stays; day 3 1:
    ///   31, moves on; day 4: 4, moves on; year 2 0 2: 202, stays; year 2 0 2 6: 2026, moves on; hour of 12 1: 1, stays; hour of 12
    ///   2: 2, moves on; minute 5: 5, stays; minute 6: 6, moves on.
    /// </remarks>
    /// <param name="kind">The segment's kind, by its name.</param>
    /// <param name="digits">The digits typed.</param>
    /// <param name="number">The number the segment holds after them.</param>
    /// <param name="movesOn">Whether the last digit moved on.</param>
    [Theory]
    [InlineData("Month", "1", 1, false)]
    [InlineData("Month", "12", 12, true)]
    [InlineData("Month", "3", 3, true)]
    [InlineData("Month", "05", 5, true)]
    [InlineData("Month", "15", 5, true)]
    [InlineData("Day", "3", 3, false)]
    [InlineData("Day", "31", 31, true)]
    [InlineData("Day", "4", 4, true)]
    [InlineData("Year", "202", 202, false)]
    [InlineData("Year", "2026", 2026, true)]
    [InlineData("Hour12", "1", 1, false)]
    [InlineData("Hour12", "2", 2, true)]
    [InlineData("Minute", "5", 5, false)]
    [InlineData("Minute", "6", 6, true)]
    public void TypeDigit_MovesOnWhenFull(string kind, string digits, int number, bool movesOn)
    {
        DateTimeSegments segments = Make("en");
        int segment = IndexOf(segments, Enum.Parse<SegmentKind>(kind));
        bool moved = false;
        foreach (char digit in digits)
        {
            moved = segments.TypeDigit(segment, digit - '0');
        }

        Assert.Equal((number, movesOn), (segments.ValueOf(segment), moved));
    }

    /// <summary>
    /// The 24-hour hour takes 0 to 23: 2 stays, 24 starts again from 4 and moves on; a day period takes no digit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - ja's segments (H), and en's (a), empty.
    ///
    /// Steps:
    /// - Type 2 into ja's hour; type 2 and 4 into it from a fresh start; type 1 into en's day period.
    ///
    /// Expected:
    /// - 2, staying; 4, moving on; the day period still empty and not moving on.
    /// </remarks>
    [Fact]
    public void TypeDigit_HourOf24AndDayPeriod()
    {
        DateTimeSegments ja = Make("ja");
        int hour = IndexOf(ja, SegmentKind.Hour24);
        bool two = ja.TypeDigit(hour, 2);
        (int? afterTwo, bool stays) = (ja.ValueOf(hour), !two);
        ja.ResetTyping();
        _ = ja.TypeDigit(hour, 2);
        bool four = ja.TypeDigit(hour, 4);
        DateTimeSegments en = Make("en");
        int period = IndexOf(en, SegmentKind.DayPeriod);

        bool periodMoves = en.TypeDigit(period, 1);

        Assert.Equal((2, true), (afterTwo, stays));
        Assert.Equal((4, true), (ja.ValueOf(hour), four));
        Assert.Equal((null, false), (en.ValueOf(period), periodMoves));
    }

    /// <summary>
    /// Up and down step a segment by one; the month, the day, the hours, the minutes, the seconds, and the day period wrap at their
    /// ends, and the year stops at 1 and 9999; the day wraps at the days of the month the segments hold, 31 while the month is
    /// empty and 29 for February while the year is empty; an empty segment starts from the moment given (design §13.1, "キーと文字";
    /// Issue #1002, PR 3's questions 8 and 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - en's segments with seconds in 24 hours, loaded with each row's value; the moment 2026-12-12 14:30:45.
    ///
    /// Steps:
    /// - Step the row's segment up or down once.
    ///
    /// Expected:
    /// - The row's number.
    /// </remarks>
    /// <param name="kind">The segment's kind, by its name.</param>
    /// <param name="load">The value loaded, yyyy-MM-ddTHH:mm:ss, or empty for none.</param>
    /// <param name="up">Whether the step is up.</param>
    /// <param name="number">The number after the step.</param>
    [Theory]
    [InlineData("Month", "2026-12-01T00:00:00", true, 1)]
    [InlineData("Month", "2026-01-01T00:00:00", false, 12)]
    [InlineData("Year", "9999-01-01T00:00:00", true, 9999)]
    [InlineData("Year", "0001-01-01T00:00:00", false, 1)]
    [InlineData("Year", "2026-01-01T00:00:00", true, 2027)]
    [InlineData("Day", "2024-02-29T00:00:00", true, 1)]
    [InlineData("Day", "2026-02-01T00:00:00", false, 28)]
    [InlineData("Day", "2026-04-30T00:00:00", true, 1)]
    [InlineData("Hour24", "2026-01-01T23:00:00", true, 0)]
    [InlineData("Hour24", "2026-01-01T00:00:00", false, 23)]
    [InlineData("Minute", "2026-01-01T00:59:00", true, 0)]
    [InlineData("Second", "2026-01-01T00:00:00", false, 59)]
    [InlineData("Year", "", true, 2026)]
    [InlineData("Month", "", false, 12)]
    [InlineData("Day", "", true, 12)]
    [InlineData("Hour24", "", true, 14)]
    [InlineData("Minute", "", true, 30)]
    [InlineData("Second", "", false, 45)]
    public void Step_WrapsAndStartsFromNow(string kind, string load, bool up, int number)
    {
        DateTimeSegments segments = Make("en", seconds: true, use24HourFormat: true);
        segments.Load(load.Length == 0 ? null : DateTime.Parse(load, CultureInfo.InvariantCulture));
        int segment = IndexOf(segments, Enum.Parse<SegmentKind>(kind));

        segments.Step(segment, up, Now);

        Assert.Equal(number, segments.ValueOf(segment));
    }

    /// <summary>
    /// The day wraps at 31 while the month is empty and at 29 in February while the year is empty; a day typed past the month's
    /// days steps down to its last day, and up to the first; the 12-hour hour and the day period wrap.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - en's segments, empty.
    ///
    /// Steps:
    /// - Type 31 into the day and step up. Type 2 into the month and 30 into the day, and step down; then up. Type 12 into the hour
    ///   and step up; step the day period down from empty (the moment is 14:30, pm), then up.
    ///
    /// Expected:
    /// - 1 (31 days with no month); 29, then 1 (February with no year); 1; pm then am, then pm.
    /// </remarks>
    [Fact]
    public void Step_DayOfAMonthNotWhole_And12Hours()
    {
        DateTimeSegments segments = Make("en");
        int month = IndexOf(segments, SegmentKind.Month);
        int day = IndexOf(segments, SegmentKind.Day);
        int hour = IndexOf(segments, SegmentKind.Hour12);
        int period = IndexOf(segments, SegmentKind.DayPeriod);
        _ = segments.TypeDigit(day, 3);
        _ = segments.TypeDigit(day, 1);
        segments.Step(day, up: true, Now);
        int? noMonth = segments.ValueOf(day);
        _ = segments.TypeDigit(month, 2);
        segments.ResetTyping();
        _ = segments.TypeDigit(day, 3);
        _ = segments.TypeDigit(day, 0);
        segments.Step(day, up: false, Now);
        int? down = segments.ValueOf(day);
        segments.Step(day, up: true, Now);
        int? up = segments.ValueOf(day);
        _ = segments.TypeDigit(hour, 1);
        _ = segments.TypeDigit(hour, 2);
        segments.Step(hour, up: true, Now);
        segments.Step(period, up: false, Now);
        int? first = segments.ValueOf(period);
        segments.Step(period, up: false, Now);
        int? second = segments.ValueOf(period);
        segments.Step(period, up: true, Now);

        Assert.Equal((1, 29, 1), (noMonth, down, up));
        Assert.Equal(1, segments.ValueOf(hour));
        Assert.Equal((1, 0, 1), (first, second, segments.ValueOf(period)));
    }

    /// <summary>
    /// Reading the segments: all empty is empty; one empty, or numbers that make no date and time, are unreadable; the others make
    /// a date and time with the Kind Unspecified, 12 am the hour 0 and 12 pm the hour 12; clearing a segment empties it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - en's segments.
    ///
    /// Steps:
    /// - Read them empty. Load 2026-02-03 00:05 and read; step the day period up and read; clear the minute and read. Load
    ///   2026-02-28 12:00, type 30 into the day, and read. Load 2026-02-03 13:05 with a month of 0 typed, and read.
    ///
    /// Expected:
    /// - Empty; 2026-02-03 00:05, Unspecified; 12:05; unreadable; unreadable (February 30th); unreadable (month 0).
    /// </remarks>
    [Fact]
    public void Read_EmptyUnreadableAndValues()
    {
        DateTimeSegments segments = Make("en");
        SegmentsRead empty = segments.Read(out DateTime _);
        segments.Load(new DateTime(2026, 2, 3, 0, 5, 0));
        SegmentsRead read = segments.Read(out DateTime midnight);
        segments.Step(IndexOf(segments, SegmentKind.DayPeriod), up: true, Now);
        _ = segments.Read(out DateTime noon);
        segments.Clear(IndexOf(segments, SegmentKind.Minute));
        SegmentsRead cleared = segments.Read(out DateTime _);
        segments.Load(new DateTime(2026, 2, 28, 12, 0, 0));
        _ = segments.TypeDigit(IndexOf(segments, SegmentKind.Day), 3);
        _ = segments.TypeDigit(IndexOf(segments, SegmentKind.Day), 0);
        SegmentsRead thirtieth = segments.Read(out DateTime _);
        segments.Load(new DateTime(2026, 2, 3, 13, 5, 0));
        _ = segments.TypeDigit(IndexOf(segments, SegmentKind.Month), 0);
        SegmentsRead zero = segments.Read(out DateTime _);

        Assert.Equal(SegmentsRead.Empty, empty);
        Assert.Equal((SegmentsRead.Value, new DateTime(2026, 2, 3, 0, 5, 0), DateTimeKind.Unspecified), (read, midnight, midnight.Kind));
        Assert.Equal(new DateTime(2026, 2, 3, 12, 5, 0), noon);
        Assert.Equal((SegmentsRead.Unreadable, SegmentsRead.Unreadable, SegmentsRead.Unreadable), (cleared, thirtieth, zero));
    }

    /// <summary>
    /// A character chooses am or pm by the first place where the two names differ, ignoring case; where one name starts with the
    /// other, the first character chooses the shorter (Issue #1002, PR 3's question 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The segments of en (AM, PM), ko (오전, 오후), ms (PG, PTG), and ak (AN, ANW).
    ///
    /// Steps:
    /// - Type each row's character into the day period.
    ///
    /// Expected:
    /// - The row's choice: en a and P; ko 전 and 후, and 오 chooses nothing; ms G and T, and P chooses nothing; ak A (AN) and W
    ///   (ANW); x chooses nothing.
    /// </remarks>
    /// <param name="tag">The locale.</param>
    /// <param name="character">The character typed.</param>
    /// <param name="chosen">0 for am, 1 for pm, -1 for none.</param>
    [Theory]
    [InlineData("en", 'a', 0)]
    [InlineData("en", 'P', 1)]
    [InlineData("en", 'x', -1)]
    [InlineData("ko", '전', 0)]
    [InlineData("ko", '후', 1)]
    [InlineData("ko", '오', -1)]
    [InlineData("ms", 'g', 0)]
    [InlineData("ms", 'T', 1)]
    [InlineData("ms", 'P', -1)]
    [InlineData("ak", 'A', 0)]
    [InlineData("ak", 'w', 1)]
    public void TypeDayPeriod_ChoosesByTheFirstDifference(string tag, char character, int chosen)
    {
        DateTimeSegments segments = Make(tag);

        bool took = segments.TypeDayPeriod(character);

        Assert.Equal((chosen >= 0, chosen >= 0 ? chosen : null), (took, segments.ValueOf(IndexOf(segments, SegmentKind.DayPeriod))));
    }

    /// <summary>
    /// A segment's text is its number in the locale's digits with at least as many digits as its field's letters, or the locale's
    /// am or pm; an empty segment has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - en's segments (M/d/y, h:mm a) and ar-EG's (Arabic-Indic digits), loaded with 2026-02-03 13:05.
    ///
    /// Steps:
    /// - Read each segment's text in order; clear en's minute and read its text.
    ///
    /// Expected:
    /// - en: 2, 3, 2026, 1, 05, PM; ar-EG's year ٢٠٢٦; en's cleared minute none.
    /// </remarks>
    [Fact]
    public void TextOf_LocaleDigitsAndNames()
    {
        DateTimeSegments en = Make("en");
        DateTimeSegments ar = Make("ar-EG");
        var value = new DateTime(2026, 2, 3, 13, 5, 0);
        en.Load(value);
        ar.Load(value);

        string?[] texts = [.. Enumerable.Range(0, en.Count).Select(en.TextOf)];
        string? arYear = ar.TextOf(IndexOf(ar, SegmentKind.Year));
        en.Clear(IndexOf(en, SegmentKind.Minute));

        Assert.Equal(["2", "3", "2026", "1", "05", "PM"], texts);
        Assert.Equal("٢٠٢٦", arYear);
        Assert.Null(en.TextOf(IndexOf(en, SegmentKind.Minute)));
    }

    private static DateTimeSegments Make(string tag, bool seconds = false, bool use24HourFormat = false)
    {
        LocaleData locale = CldrLocales.All.First(data => data.Locale.ToLanguageTag() == tag);
        DateFormatter format = DateFormatter.FromSkeletons(locale, "yMd", seconds ? "jms" : "jm", use24HourFormat);
        return new DateTimeSegments(format, locale.Names);
    }

    private static SegmentKind[] Kinds(DateTimeSegments segments) => [.. Enumerable.Range(0, segments.Count).Select(segments.KindOf)];

    private static int IndexOf(DateTimeSegments segments, SegmentKind kind) => Array.IndexOf(Kinds(segments), kind);
}
