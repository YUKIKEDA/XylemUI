using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The rule of a repeating appointment, such as every Monday (design §13.1, "予定表の繰り返し"). The app keeps the rule, and gives a
/// schedule the appointments of the dates <see cref="GetDates"/> returns. Two rules are equal when they say the same: the order of
/// <see cref="DaysOfWeek"/> and a day given twice do not count, and neither does a <see cref="WeekStart"/> that changes no date.
/// A rule does not change, and any thread may call its members.
/// </summary>
/// <remarks>
/// A day that a rule leaves out comes from the first day of the appointment: the weekday of a weekly rule, the date of a monthly
/// one, and the month and the date of a yearly one. A rule whose fields do not name one day cannot be used: <see cref="GetDates"/>,
/// <see cref="FirstDate"/>, <see cref="Split"/>, and <see cref="ToRRule"/> throw <see cref="InvalidOperationException"/> for it. That
/// is a field its frequency does not use, <see cref="Week"/> with <see cref="DayOfMonth"/>, <see cref="Week"/> without exactly one
/// weekday, a monthly or yearly weekday without <see cref="Week"/>, and a day of a yearly rule without <see cref="Month"/>.
/// </remarks>
/// <param name="Frequency">The unit the rule repeats in.</param>
public sealed record RecurrenceRule(RecurrenceFrequency Frequency)
{
    // The parts of a text that the fields cannot say; null when the fields say all. Writing a field that chooses the days drops them.
    private RecurrenceParts? _kept;

    // The UNTIL of a rule finer than a day, whose time End cannot hold.
    private string? _keptUntil;

    /// <summary>
    /// Gets the unit the rule repeats in.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of the enumeration.</exception>
    public RecurrenceFrequency Frequency
    {
        get;
        init => (field, _kept, _keptUntil) = (Defined(value), null, null);
    } = Defined(Frequency);

    /// <summary>
    /// Gets the number of units from one time to the next; 1 by default, and 2 for every second week.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int Interval
    {
        get;
        init =>
            field = value >= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The interval of a recurrence is 1 or more.");
    } = 1;

    /// <summary>
    /// Gets the weekdays of a weekly rule, or the one weekday that goes with <see cref="Week"/>; empty by default.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A day is not one of the enumeration.</exception>
    public IReadOnlyList<DayOfWeek> DaysOfWeek
    {
        get;
        init => (field, _kept) = (Copy(value), null);
    } = [];

    /// <summary>
    /// Gets which of the month's days of the weekday in <see cref="DaysOfWeek"/> the rule falls on; <see langword="null"/>, the
    /// default, for a rule that chooses by date.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of the enumeration.</exception>
    public RecurrenceWeek? Week
    {
        get;
        init =>
            (field, _kept) = (
                value is null or <= RecurrenceWeek.Last
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(value), value, "The week of a recurrence is one of RecurrenceWeek."),
                null
            );
    }

    /// <summary>
    /// Gets the date in the month, from 1 to 31, or -1 for the last day of the month; <see langword="null"/>, the default, for none.
    /// A month without the date is skipped and does not count as a time.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 31 and is not -1.</exception>
    public int? DayOfMonth
    {
        get;
        init =>
            (field, _kept) = (
                value is null or -1 or (>= 1 and <= 31)
                    ? value
                    : throw new ArgumentOutOfRangeException(
                        nameof(value),
                        value,
                        "The day of the month of a recurrence is from 1 to 31, or -1 for the last day."
                    ),
                null
            );
    }

    /// <summary>
    /// Gets the month of a yearly rule, from 1 to 12; <see langword="null"/>, the default, for none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 12.</exception>
    public int? Month
    {
        get;
        init =>
            (field, _kept) = (
                value is null or (>= 1 and <= 12)
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(value), value, "The month of a recurrence is from 1 to 12."),
                null
            );
    }

    /// <summary>
    /// Gets the day that starts a week when the weeks are counted; Monday by default. It changes the dates of a rule of every second
    /// week or more, and does not change how a schedule is laid out.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of the enumeration.</exception>
    public DayOfWeek WeekStart
    {
        get;
        init => field = Defined(value);
    } = DayOfWeek.Monday;

    /// <summary>
    /// Gets how the rule ends; <see cref="RecurrenceEnd.Never"/> by default.
    /// </summary>
    public RecurrenceEnd End
    {
        get;
        init => (field, _keptUntil) = (value, null);
    }

    /// <summary>
    /// Gets a value indicating whether the fields of the rule say all of it, so that the recurrence field can show it.
    /// <see langword="false"/> for a rule read from a text that says more, such as the 1st and the 15th of each month: it keeps the
    /// text's parts, and drops them when <see cref="Frequency"/>, <see cref="DaysOfWeek"/>, <see cref="Week"/>,
    /// <see cref="DayOfMonth"/>, or <see cref="Month"/> is set in a copy.
    /// </summary>
    public bool IsEditable => _kept is null && Frequency != RecurrenceFrequency.Other;

    /// <summary>
    /// Gets a value indicating whether the rule has dates. <see langword="false"/> for a rule finer than a day
    /// (<see cref="RecurrenceFrequency.Other"/>).
    /// </summary>
    public bool HasDates => Frequency != RecurrenceFrequency.Other;

    /// <summary>
    /// Reads the value of an <c>RRULE</c>, such as <c>FREQ=WEEKLY;BYDAY=MO</c> (RFC 5545, section 3.3.10).
    /// </summary>
    /// <param name="rrule">The value, without the name <c>RRULE:</c>.</param>
    /// <param name="toLocal">Turns a UTC time into the wall-clock time the schedule shows, for a rule that ends at a UTC time. An
    /// exception it throws is not caught.</param>
    /// <param name="startTime">The time the appointment starts. A rule that ends on a day before this time does not fall on that day;
    /// <see langword="null"/> lets it fall on the day whatever the time.</param>
    /// <returns>The rule.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rrule"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="rrule"/> is not a rule of RFC 5545, or it ends at a UTC time and
    /// <paramref name="toLocal"/> is <see langword="null"/>.</exception>
    public static RecurrenceRule Parse(string rrule, Func<DateTime, DateTime>? toLocal = null, TimeOnly? startTime = null)
    {
        ArgumentNullException.ThrowIfNull(rrule);
        return Read(rrule, toLocal, startTime, out string? error) ?? throw new FormatException(error);
    }

    /// <summary>
    /// Reads the value of an <c>RRULE</c> as <see cref="Parse"/> does, and returns whether it is one.
    /// </summary>
    /// <param name="rrule">The value, without the name <c>RRULE:</c>.</param>
    /// <param name="rule">The rule, or <see langword="null"/>.</param>
    /// <param name="toLocal">Turns a UTC time into the wall-clock time the schedule shows, for a rule that ends at a UTC time. An
    /// exception it throws is not caught.</param>
    /// <param name="startTime">The time the appointment starts, as <see cref="Parse"/> takes it.</param>
    /// <returns><see langword="false"/> where <see cref="Parse"/> throws, and for <see langword="null"/>.</returns>
    public static bool TryParse(
        string? rrule,
        [NotNullWhen(true)] out RecurrenceRule? rule,
        Func<DateTime, DateTime>? toLocal = null,
        TimeOnly? startTime = null
    )
    {
        rule = rrule is null ? null : Read(rrule, toLocal, startTime, out _);
        return rule is not null;
    }

    /// <summary>
    /// Returns the dates the rule falls on in a range, oldest first. An appointment that lasts over midnight and started before the
    /// range shows in it too, so the app gives a range that starts earlier by the length of the appointment.
    /// </summary>
    /// <param name="start">The first day of the appointment. The rule falls on it only when it matches the rule.</param>
    /// <param name="range">The range, both its ends included.</param>
    /// <param name="except">The dates to leave out: those the user deleted or changed alone. They still count as times of a rule that
    /// ends after a number of times, and a date the rule does not fall on changes nothing.</param>
    /// <returns>The dates.</returns>
    /// <exception cref="InvalidOperationException"><see cref="HasDates"/> is <see langword="false"/>, or the fields do not name one
    /// day.</exception>
    public IReadOnlyList<DateOnly> GetDates(DateOnly start, DateRange range, IReadOnlyCollection<DateOnly>? except = null)
    {
        RecurrenceParts parts = PartsWithDates();
        var dates = new List<DateOnly>();

        // A count is known only from the first time on. Every other rule starts near the range.
        int left = End.Count ?? int.MaxValue;
        RecurrenceWalk walk = Walk(parts, start, End.Count is null ? range.Start : start, range.End);
        while (left > 0 && walk.MoveNext(out DateOnly date))
        {
            left--;
            if (date >= range.Start)
            {
                dates.Add(date);
            }
        }

        if (except is not null && dates.Count > 0)
        {
            foreach (DateOnly date in except)
            {
                int index = dates.BinarySearch(date);
                if (index >= 0)
                {
                    dates.RemoveAt(index);
                }
            }
        }

        return dates;
    }

    /// <summary>
    /// Returns the first day that matches the rule, at or after a day. It reads neither <see cref="Interval"/> nor <see cref="End"/>:
    /// the interval counts from the day returned, which is where an appointment given this rule starts.
    /// </summary>
    /// <param name="from">The first day to look at.</param>
    /// <returns>The day, or <see langword="null"/> when no day matches, as for February 30.</returns>
    /// <exception cref="InvalidOperationException"><see cref="HasDates"/> is <see langword="false"/>, or the fields do not name one
    /// day.</exception>
    public DateOnly? FirstDate(DateOnly from)
    {
        // The calendar repeats after 400 years, weekdays included, so a rule that matches no day in them matches none.
        const int CalendarDays = 146_097;
        var last = DateOnly.FromDayNumber(Math.Min(from.DayNumber + CalendarDays, DateOnly.MaxValue.DayNumber));
        var walk = new RecurrenceWalk(PartsWithDates().Complete(from), 1, WeekStart, from, from, last);
        return walk.MoveNext(out DateOnly date) ? date : null;
    }

    /// <summary>
    /// Splits the rule in two at one of its dates: together they fall on the dates of this one. The count of a rule that ends after a
    /// number of times is shared between them, where a time the user deleted counts too. Otherwise the earlier rule ends on the day
    /// before, and the later one ends as this one does.
    /// </summary>
    /// <param name="start">The first day of the appointment.</param>
    /// <param name="at">The date the later rule starts on: a date of the rule, and not its first one.</param>
    /// <returns>The rule from <paramref name="start"/>, and the rule from <paramref name="at"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="at"/> is the first date of the rule, or the rule does not fall on
    /// it.</exception>
    /// <exception cref="InvalidOperationException"><see cref="HasDates"/> is <see langword="false"/>, or the fields do not name one
    /// day.</exception>
    public (RecurrenceRule Earlier, RecurrenceRule Later) Split(DateOnly start, DateOnly at)
    {
        RecurrenceParts parts = PartsWithDates();
        int before = 0;
        bool found = false;
        int count = End.Count ?? int.MaxValue;
        RecurrenceWalk walk = Walk(parts, start, start, at);
        while (!found && before < count && walk.MoveNext(out DateOnly date))
        {
            if (date == at)
            {
                found = true;
            }
            else
            {
                before++;
                if (End.Count is null)
                {
                    // Only that there is an earlier time matters, so the walk goes on at the date itself.
                    walk = Walk(parts, start, at, at);
                }
            }
        }

        if (!found || before == 0)
        {
            throw new ArgumentException("A recurrence is split at one of its dates after the first.", nameof(at));
        }

        return End.Count is int times
            ? (this with { End = RecurrenceEnd.After(before) }, this with { End = RecurrenceEnd.After(times - before) })
            : (this with { End = RecurrenceEnd.On(at.AddDays(-1)) }, this);
    }

    /// <summary>
    /// Returns the value of an <c>RRULE</c> that says the rule, such as <c>FREQ=WEEKLY;BYDAY=MO</c> (RFC 5545, section 3.3.10).
    /// </summary>
    /// <param name="until">Returns the time to write for the last date of a rule that ends on a date, in UTC when its
    /// <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>. <see langword="null"/> writes the date alone, which RFC 5545 has
    /// for all-day appointments. The end of a rule finer than a day is written as it was read.</param>
    /// <returns>The value, without the name <c>RRULE:</c>.</returns>
    /// <exception cref="InvalidOperationException">The fields do not name one day, or the rule is of
    /// <see cref="RecurrenceFrequency.Other"/> and was not read from a text.</exception>
    public string ToRRule(Func<DateOnly, DateTime>? until = null)
    {
        string? last = _keptUntil;
        if (last is null && End.Date is DateOnly date)
        {
            last = until is null ? date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : TimeText(until(date));
        }

        return RecurrenceRuleText.Write(Parts(), Interval, WeekStart, End.Count, last);
    }

    /// <inheritdoc/>
    public bool Equals(RecurrenceRule? other) =>
        other is not null
        && Frequency == other.Frequency
        && Interval == other.Interval
        && DaySet() == other.DaySet()
        && Week == other.Week
        && DayOfMonth == other.DayOfMonth
        && Month == other.Month
        && End == other.End
        && CountedWeekStart() == other.CountedWeekStart()
        && _keptUntil == other._keptUntil
        && (_kept is null ? other._kept is null : _kept.Equals(other._kept));

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(Frequency, Interval, DaySet(), Week, DayOfMonth, Month, End, HashCode.Combine(CountedWeekStart(), _keptUntil, _kept));

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "RecurrenceRule";
        }

        var text = RecordText.Begin("RecurrenceRule");
        return RecordText.End(text, PrintMembers(text));
    }

    private static RecurrenceFrequency Defined(RecurrenceFrequency value) =>
        value <= RecurrenceFrequency.Other
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The frequency of a recurrence is one of RecurrenceFrequency.");

    private static DayOfWeek Defined(DayOfWeek value) =>
        value is >= DayOfWeek.Sunday and <= DayOfWeek.Saturday
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "A weekday of a recurrence is one of DayOfWeek.");

    private static ReadOnlyCollection<DayOfWeek> Copy(IReadOnlyList<DayOfWeek> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var days = new DayOfWeek[value.Count];
        for (int i = 0; i < days.Length; i++)
        {
            days[i] = Defined(value[i]);
        }

        return Array.AsReadOnly(days);
    }

    private static string TimeText(DateTime time) =>
        time.ToString(time.Kind == DateTimeKind.Utc ? "yyyyMMdd'T'HHmmss'Z'" : "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

    private static RecurrenceRule? Read(string text, Func<DateTime, DateTime>? toLocal, TimeOnly? startTime, out string? error)
    {
        if (!RecurrenceRuleText.TryRead(text, out RecurrenceRuleText.Reading read, out error))
        {
            return null;
        }

        RecurrenceEnd end = read.Count is int count ? RecurrenceEnd.After(count) : default;
        bool finer = !read.Parts.IsByDay;
        if (read.Until.Length > 0)
        {
            RecurrenceRuleText.TryDateTime(read.Until, out DateTime until, out bool hasTime);
            if (until.Kind == DateTimeKind.Utc)
            {
                if (toLocal is null)
                {
                    error = "The recurrence rule ends at a UTC time, and no function turns it into the time shown.";
                    return null;
                }

                until = toLocal(until);
            }

            var last = DateOnly.FromDateTime(until);
            if (!finer && hasTime && startTime is TimeOnly time && TimeOnly.FromDateTime(until) < time)
            {
                if (last == DateOnly.MinValue)
                {
                    error = "The recurrence rule ends before the first date there is.";
                    return null;
                }

                last = last.AddDays(-1);
            }

            end = RecurrenceEnd.On(last);
        }

        RecurrenceRule rule = finer ? new RecurrenceRule(RecurrenceFrequency.Other) { _kept = read.Parts } : FromParts(read);
        return rule with
        {
            Interval = read.Interval,
            WeekStart = read.WeekStart,
            End = end,
            _keptUntil = finer && read.Until.Length > 0 ? read.Until : null,
        };
    }

    /// <summary>
    /// Throws when the rule's fields do not name one day.
    /// </summary>
    /// <exception cref="InvalidOperationException">They do not.</exception>
    internal void CheckFields() => _ = Parts();

    // Writes the parts into the fields when the fields can say them, and keeps them otherwise.
    private static RecurrenceRule FromParts(in RecurrenceRuleText.Reading read)
    {
        RecurrenceParts parts = read.Parts;
        var rule = new RecurrenceRule((RecurrenceFrequency)parts.Unit);
        var kept = new RecurrenceRule(rule.Frequency) { _kept = parts };
        if (parts.HasTime || parts.WeekNumbers.Length + parts.YearDays.Length > 0)
        {
            return kept;
        }

        bool noDate = parts.Months.Length + parts.MonthDays.Length + parts.Positions.Length == 0;
        if (parts.Unit is RecurrenceUnit.Daily or RecurrenceUnit.Weekly)
        {
            if (!noDate)
            {
                return kept;
            }

            if (parts.Days.Length == 0)
            {
                return rule;
            }

            // Every day that is a weekday, as other calendars write it, is every week on the weekdays.
            return parts.Unit == RecurrenceUnit.Weekly || read.Interval == 1
                ? new RecurrenceRule(RecurrenceFrequency.Weekly) { DaysOfWeek = Array.ConvertAll(parts.Days, RecurrenceParts.WeekdayOf) }
                : kept;
        }

        if (parts.Months.Length > 0)
        {
            if (parts.Unit == RecurrenceUnit.Monthly || parts.Months.Length > 1)
            {
                return kept;
            }

            rule = rule with { Month = parts.Months[0] };
        }

        if (parts.Days.Length + parts.MonthDays.Length + parts.Positions.Length == 0)
        {
            return rule;
        }

        if (parts.Unit == RecurrenceUnit.Yearly && parts.Months.Length == 0)
        {
            return kept;
        }

        if (parts.MonthDays.Length == 1 && parts.Days.Length + parts.Positions.Length == 0 && parts.MonthDays[0] >= -1)
        {
            return rule with { DayOfMonth = parts.MonthDays[0] };
        }

        if (parts.Days.Length != 1 || parts.MonthDays.Length > 0 || parts.Positions.Length > 1)
        {
            return kept;
        }

        // The second Monday is written as BYDAY=2MO, or as BYDAY=MO;BYSETPOS=2.
        int ordinal = RecurrenceParts.OrdinalOf(parts.Days[0]);
        if (parts.Positions.Length == 1)
        {
            ordinal = ordinal == 0 ? parts.Positions[0] : 0;
        }

        return ordinal is -1 or (>= 1 and <= 4)
            ? rule with
            {
                Week = ordinal == -1 ? RecurrenceWeek.Last : (RecurrenceWeek)(ordinal - 1),
                DaysOfWeek = [RecurrenceParts.WeekdayOf(parts.Days[0])],
            }
            : kept;
    }

    private RecurrenceWalk Walk(RecurrenceParts parts, DateOnly start, DateOnly first, DateOnly last) =>
        new(parts.Complete(start), Interval, WeekStart, start, first, End.Date is DateOnly end && end < last ? end : last);

    // One bit for each weekday.
    private int DaySet()
    {
        int set = 0;
        foreach (DayOfWeek day in DaysOfWeek)
        {
            set |= 1 << (int)day;
        }

        return set;
    }

    // The start of the week, when it changes a date.
    private DayOfWeek? CountedWeekStart()
    {
        bool counts = _kept?.ReadsWeekStart(Interval) ?? (Frequency == RecurrenceFrequency.Weekly && Interval > 1);
        return counts ? WeekStart : null;
    }

    private RecurrenceParts PartsWithDates() =>
        HasDates ? Parts() : throw new InvalidOperationException("A recurrence rule finer than a day has no dates.");

    // The parts the fields say. The fields are checked here and not where they are set, since they are set one after the other.
    private RecurrenceParts Parts()
    {
        if (_kept is not null)
        {
            return _kept;
        }

        bool byWeek = Frequency is RecurrenceFrequency.Monthly or RecurrenceFrequency.Yearly;
        int weekdays = DaySet();
        if (Frequency == RecurrenceFrequency.Other)
        {
            throw new InvalidOperationException("A recurrence rule finer than a day comes only from a text.");
        }

        if (
            (!byWeek && (Week is not null || DayOfMonth is not null))
            || (Frequency != RecurrenceFrequency.Yearly && Month is not null)
            || (Frequency == RecurrenceFrequency.Daily && weekdays != 0)
        )
        {
            throw new InvalidOperationException("The recurrence rule has a field its frequency does not use.");
        }

        if (byWeek)
        {
            if (Week is not null && DayOfMonth is not null)
            {
                throw new InvalidOperationException("The recurrence rule has both a week and a day of the month.");
            }

            if (int.PopCount(weekdays) != (Week is null ? 0 : 1))
            {
                throw new InvalidOperationException("The week of a monthly or yearly recurrence rule goes with exactly one weekday.");
            }

            if (Frequency == RecurrenceFrequency.Yearly && Month is null && (Week is not null || DayOfMonth is not null))
            {
                throw new InvalidOperationException("The yearly recurrence rule has a day and no month.");
            }
        }

        int ordinal = Week switch
        {
            null => 0,
            RecurrenceWeek.Last => -1,
            RecurrenceWeek week => (int)week + 1,
        };
        int[] days = new int[int.PopCount(weekdays)];
        int next = 0;
        for (var day = DayOfWeek.Sunday; day <= DayOfWeek.Saturday; day++)
        {
            if ((weekdays & (1 << (int)day)) != 0)
            {
                days[next++] = RecurrenceParts.Day(ordinal, day);
            }
        }

        return new RecurrenceParts
        {
            Unit = (RecurrenceUnit)Frequency,
            Months = Month is int month ? [month] : [],
            MonthDays = DayOfMonth is int date ? [date] : [],
            Days = days,
        };
    }
}
