using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace XylemUI.Primitives;

/// <summary>
/// Reads and writes the parts of an <c>RRULE</c> (RFC 5545, section 3.3.10). The text can come from outside the app, so each part
/// keeps at most as many values as it can have different ones, however long the text is.
/// </summary>
internal static class RecurrenceRuleText
{
    // The order of the names is that of RecurrenceUnit and of DayOfWeek.
    private static readonly string[] Units = ["DAILY", "WEEKLY", "MONTHLY", "YEARLY", "HOURLY", "MINUTELY", "SECONDLY"];
    private static readonly string[] Weekdays = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    // The names of the parts, in the order of Part.
    private static readonly string[] Names =
    [
        "FREQ",
        "INTERVAL",
        "BYMONTH",
        "BYWEEKNO",
        "BYYEARDAY",
        "BYMONTHDAY",
        "BYDAY",
        "BYHOUR",
        "BYMINUTE",
        "BYSECOND",
        "BYSETPOS",
        "WKST",
        "COUNT",
        "UNTIL",
    ];

    private enum Part
    {
        Frequency,
        Interval,
        Months,
        WeekNumbers,
        YearDays,
        MonthDays,
        Days,
        Hours,
        Minutes,
        Seconds,
        Positions,
        WeekStart,
        Count,
        Until,
    }

    /// <summary>
    /// Reads a rule.
    /// </summary>
    /// <param name="text">The text, without <c>RRULE:</c>.</param>
    /// <param name="read">The parts read.</param>
    /// <param name="error">The sentence that says why the text is not a rule; <see langword="null"/> when it is one.</param>
    /// <returns>Whether the text is a rule.</returns>
    public static bool TryRead(ReadOnlySpan<char> text, out Reading read, [NotNullWhen(false)] out string? error)
    {
        read = default;
        var lists = new int[Names.Length][];
        Array.Fill(lists, []);
        var unit = RecurrenceUnit.Daily;
        int interval = 1;
        int? count = null;
        var weekStart = DayOfWeek.Monday;
        ReadOnlySpan<char> until = default;
        int seen = 0;
        foreach (Range range in text.Split(';'))
        {
            ReadOnlySpan<char> item = text[range];
            int equals = item.IndexOf('=');
            int name = equals < 0 ? -1 : IndexOf(Names, item[..equals]);
            if (name < 0)
            {
                error = "A part of the recurrence rule is not a name of RFC 5545 with a value.";
                return false;
            }

            if ((seen & (1 << name)) != 0)
            {
                error = $"The recurrence rule has {Names[name]} twice.";
                return false;
            }

            seen |= 1 << name;
            ReadOnlySpan<char> value = item[(equals + 1)..];
            bool valid;
            switch ((Part)name)
            {
                case Part.Frequency:
                    int unitIndex = IndexOf(Units, value);
                    unit = (RecurrenceUnit)Math.Max(unitIndex, 0);
                    valid = unitIndex >= 0;
                    break;
                case Part.Interval:
                    valid = TryNumber(value, 1, int.MaxValue, out interval);
                    break;
                case Part.WeekStart:
                    int weekday = IndexOf(Weekdays, value);
                    weekStart = (DayOfWeek)Math.Max(weekday, 0);
                    valid = weekday >= 0;
                    break;
                case Part.Count:
                    valid = TryNumber(value, 1, int.MaxValue, out int times);
                    count = times;
                    break;
                case Part.Until:
                    until = value;
                    valid = TryDateTime(value, out _, out _);
                    break;
                default:
                    valid = TryList(value, (Part)name, out lists[name]);
                    break;
            }

            if (!valid)
            {
                error = $"The value of {Names[name]} in the recurrence rule is not one RFC 5545 allows.";
                return false;
            }
        }

        var parts = new RecurrenceParts
        {
            Unit = unit,
            Months = lists[(int)Part.Months],
            WeekNumbers = lists[(int)Part.WeekNumbers],
            YearDays = lists[(int)Part.YearDays],
            MonthDays = lists[(int)Part.MonthDays],
            Days = lists[(int)Part.Days],
            Hours = lists[(int)Part.Hours],
            Minutes = lists[(int)Part.Minutes],
            Seconds = lists[(int)Part.Seconds],
            Positions = lists[(int)Part.Positions],
        };
        error = Refuse(parts, seen);
        if (error is not null)
        {
            return false;
        }

        read = new Reading(parts, interval, weekStart, count, until.ToString());
        return true;
    }

    /// <summary>
    /// Reads a date, a time of the wall clock, or a UTC time of RFC 5545, such as <c>19971224T000000Z</c>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The time, whose <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/> for a UTC one.</param>
    /// <param name="hasTime">Whether the text has a time.</param>
    /// <returns>Whether the text is one of them.</returns>
    public static bool TryDateTime(ReadOnlySpan<char> text, out DateTime value, out bool hasTime)
    {
        value = default;
        hasTime = text.Length > 8;
        bool utc = text.Length == 16 && text[15] is 'Z' or 'z';
        if (!(text.Length is 8 or 15 || utc) || !TryDigits(text[..8], out int day))
        {
            return false;
        }

        int year = day / 10_000;
        int month = (day / 100) % 100;
        day %= 100;
        int time = 0;
        if (hasTime && !(text[8] is 'T' or 't' && TryDigits(text[9..15], out time)))
        {
            return false;
        }

        int hour = time / 10_000;
        int minute = (time / 100) % 100;
        int second = time % 100;
        if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return false;
        }

        // RFC 5545 allows second 60, a leap second, which DateTime does not have.
        if (hour > 23 || minute > 59 || second > 60)
        {
            return false;
        }

        value = new DateTime(year, month, day, hour, minute, Math.Min(second, 59), utc ? DateTimeKind.Utc : DateTimeKind.Unspecified);
        return true;
    }

    /// <summary>
    /// Writes a rule.
    /// </summary>
    /// <param name="parts">The parts.</param>
    /// <param name="interval">The number of units from one time to the next.</param>
    /// <param name="weekStart">The first day of the week, written when it changes the dates.</param>
    /// <param name="count">The number of times, or <see langword="null"/>.</param>
    /// <param name="until">The value of <c>UNTIL</c>, or <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    public static string Write(RecurrenceParts parts, int interval, DayOfWeek weekStart, int? count, string? until)
    {
        var text = new StringBuilder("FREQ=").Append(Units[(int)parts.Unit]);
        if (interval != 1)
        {
            text.Append(CultureInfo.InvariantCulture, $";INTERVAL={interval}");
        }

        Append(text, Part.Months, parts.Months);
        Append(text, Part.WeekNumbers, parts.WeekNumbers);
        Append(text, Part.YearDays, parts.YearDays);
        Append(text, Part.MonthDays, parts.MonthDays);
        Append(text, Part.Days, parts.Days);
        Append(text, Part.Hours, parts.Hours);
        Append(text, Part.Minutes, parts.Minutes);
        Append(text, Part.Seconds, parts.Seconds);
        Append(text, Part.Positions, parts.Positions);
        if (parts.ReadsWeekStart(interval))
        {
            text.Append(";WKST=").Append(Weekdays[(int)weekStart]);
        }

        if (count is int times)
        {
            text.Append(CultureInfo.InvariantCulture, $";COUNT={times}");
        }

        return until is null ? text.ToString() : text.Append(";UNTIL=").Append(until).ToString();
    }

    private static void Append(StringBuilder text, Part part, int[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (i == 0)
            {
                text.Append(';').Append(Names[(int)part]).Append('=');
            }
            else
            {
                text.Append(',');
            }

            int number = part == Part.Days ? RecurrenceParts.OrdinalOf(values[i]) : values[i];
            if (part != Part.Days || number != 0)
            {
                text.Append(CultureInfo.InvariantCulture, $"{number}");
            }

            if (part == Part.Days)
            {
                text.Append(Weekdays[(int)RecurrenceParts.WeekdayOf(values[i])]);
            }
        }
    }

    // The rules of RFC 5545 on which parts go together; null when the parts keep them.
    private static string? Refuse(RecurrenceParts parts, int seen)
    {
        if (!Has(seen, Part.Frequency))
        {
            return "The recurrence rule has no FREQ.";
        }

        if (Has(seen, Part.Count) && Has(seen, Part.Until))
        {
            return "The recurrence rule has both COUNT and UNTIL.";
        }

        if (parts.WeekNumbers.Length > 0 && parts.Unit != RecurrenceUnit.Yearly)
        {
            return "The recurrence rule has BYWEEKNO, which goes with FREQ=YEARLY only.";
        }

        if (parts.YearDays.Length > 0 && parts.Unit is RecurrenceUnit.Daily or RecurrenceUnit.Weekly or RecurrenceUnit.Monthly)
        {
            return "The recurrence rule has BYYEARDAY, which does not go with its FREQ.";
        }

        if (parts.MonthDays.Length > 0 && parts.Unit == RecurrenceUnit.Weekly)
        {
            return "The recurrence rule has BYMONTHDAY, which does not go with FREQ=WEEKLY.";
        }

        bool takesOrdinals = parts.Unit == RecurrenceUnit.Monthly || (parts.Unit == RecurrenceUnit.Yearly && parts.WeekNumbers.Length == 0);
        if (!takesOrdinals && Array.Exists(parts.Days, static day => RecurrenceParts.OrdinalOf(day) != 0))
        {
            return "The recurrence rule has a number in BYDAY, which goes with FREQ=MONTHLY and with FREQ=YEARLY without BYWEEKNO.";
        }

        const int Others =
            (1 << (int)Part.Months)
            | (1 << (int)Part.WeekNumbers)
            | (1 << (int)Part.YearDays)
            | (1 << (int)Part.MonthDays)
            | (1 << (int)Part.Days)
            | (1 << (int)Part.Hours)
            | (1 << (int)Part.Minutes)
            | (1 << (int)Part.Seconds);
        return Has(seen, Part.Positions) && (seen & Others) == 0 ? "The recurrence rule has BYSETPOS without another BY part." : null;
    }

    private static bool Has(int seen, Part part) => (seen & (1 << (int)part)) != 0;

    // RFC 5545, section 2: the names and the enumerated values are not case-sensitive.
    private static int IndexOf(string[] names, ReadOnlySpan<char> text)
    {
        for (int i = 0; i < names.Length; i++)
        {
            if (text.Equals(names[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool TryNumber(ReadOnlySpan<char> text, int least, int most, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= least && value <= most;

    private static bool TryDigits(ReadOnlySpan<char> text, out int value) => TryNumber(text, 0, int.MaxValue, out value);

    // Reads a number that may count from the end, as -1.
    private static bool TrySigned(ReadOnlySpan<char> text, int most, out int value)
    {
        bool negative = text.StartsWith('-');
        if (!TryNumber(negative || text.StartsWith('+') ? text[1..] : text, 1, most, out value))
        {
            return false;
        }

        value = negative ? -value : value;
        return true;
    }

    private static bool TryDay(ReadOnlySpan<char> text, out int value)
    {
        value = 0;
        int ordinal = 0;
        int weekday = text.Length < 2 ? -1 : IndexOf(Weekdays, text[^2..]);
        if (weekday < 0 || (text.Length > 2 && !TrySigned(text[..^2], 53, out ordinal)))
        {
            return false;
        }

        value = RecurrenceParts.Day(ordinal, (DayOfWeek)weekday);
        return true;
    }

    private static bool TryList(ReadOnlySpan<char> text, Part part, out int[] values)
    {
        values = [];
        int most = part switch
        {
            Part.Months => 12,
            Part.WeekNumbers => 53,
            Part.YearDays or Part.Positions => 366,
            Part.MonthDays => 31,
            Part.Hours => 23,
            Part.Minutes => 59,
            Part.Seconds => 60,
            _ => RecurrenceParts.Day(53, DayOfWeek.Saturday),
        };
        var seen = new bool[(2 * most) + 1];
        int count = 0;
        foreach (Range range in text.Split(','))
        {
            ReadOnlySpan<char> item = text[range];
            int value;
            bool valid = part switch
            {
                Part.Days => TryDay(item, out value),
                Part.Months => TryNumber(item, 1, most, out value),
                Part.Hours or Part.Minutes or Part.Seconds => TryNumber(item, 0, most, out value),
                _ => TrySigned(item, most, out value),
            };
            if (!valid)
            {
                return false;
            }

            count += seen[value + most] ? 0 : 1;
            seen[value + most] = true;
        }

        values = new int[count];
        int next = 0;
        for (int value = 0; value <= most; value++)
        {
            if (seen[value + most])
            {
                values[next++] = value;
            }
        }

        for (int value = -1; value >= -most; value--)
        {
            if (seen[value + most])
            {
                values[next++] = value;
            }
        }

        return true;
    }

    /// <summary>
    /// What a text says.
    /// </summary>
    /// <param name="parts">The unit and the <c>BY</c> parts.</param>
    /// <param name="interval">The number of units from one time to the next.</param>
    /// <param name="weekStart">The first day of the week.</param>
    /// <param name="count">The number of times, or <see langword="null"/>.</param>
    /// <param name="until">The value of <c>UNTIL</c>, empty when it is not written.</param>
    internal readonly struct Reading(RecurrenceParts parts, int interval, DayOfWeek weekStart, int? count, string until)
    {
        /// <summary>
        /// Gets the unit and the <c>BY</c> parts.
        /// </summary>
        public RecurrenceParts Parts { get; } = parts;

        /// <summary>
        /// Gets the number of units from one time to the next.
        /// </summary>
        public int Interval { get; } = interval;

        /// <summary>
        /// Gets the first day of the week.
        /// </summary>
        public DayOfWeek WeekStart { get; } = weekStart;

        /// <summary>
        /// Gets the number of times, or <see langword="null"/>.
        /// </summary>
        public int? Count { get; } = count;

        /// <summary>
        /// Gets the value of <c>UNTIL</c>, empty when it is not written.
        /// </summary>
        public string Until { get; } = until;
    }
}
