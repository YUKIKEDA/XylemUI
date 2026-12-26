namespace XylemUI.Primitives;

/// <summary>
/// The unit and the <c>BY</c> parts of an <c>RRULE</c> (RFC 5545, section 3.3.10): what a day has to match. Each list has no value
/// twice and is in one order, 0 and up and then -1 and down, so that two equal sets are equal lists. An empty list is a part that
/// is not written.
/// </summary>
internal sealed class RecurrenceParts : IEquatable<RecurrenceParts>
{
    /// <summary>
    /// Gets the unit.
    /// </summary>
    public required RecurrenceUnit Unit { get; init; }

    /// <summary>
    /// Gets <c>BYMONTH</c>.
    /// </summary>
    public int[] Months { get; init; } = [];

    /// <summary>
    /// Gets <c>BYWEEKNO</c>.
    /// </summary>
    public int[] WeekNumbers { get; init; } = [];

    /// <summary>
    /// Gets <c>BYYEARDAY</c>.
    /// </summary>
    public int[] YearDays { get; init; } = [];

    /// <summary>
    /// Gets <c>BYMONTHDAY</c>.
    /// </summary>
    public int[] MonthDays { get; init; } = [];

    /// <summary>
    /// Gets <c>BYDAY</c>, each value from <see cref="Day"/>.
    /// </summary>
    public int[] Days { get; init; } = [];

    /// <summary>
    /// Gets <c>BYHOUR</c>.
    /// </summary>
    public int[] Hours { get; init; } = [];

    /// <summary>
    /// Gets <c>BYMINUTE</c>.
    /// </summary>
    public int[] Minutes { get; init; } = [];

    /// <summary>
    /// Gets <c>BYSECOND</c>.
    /// </summary>
    public int[] Seconds { get; init; } = [];

    /// <summary>
    /// Gets <c>BYSETPOS</c>.
    /// </summary>
    public int[] Positions { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the parts give one time a day or fewer, so that dates tell all of them.
    /// </summary>
    public bool IsByDay => Unit <= RecurrenceUnit.Yearly && Hours.Length <= 1 && Minutes.Length <= 1 && Seconds.Length <= 1;

    /// <summary>
    /// Gets a value indicating whether a time of the day is written.
    /// </summary>
    public bool HasTime => Hours.Length + Minutes.Length + Seconds.Length > 0;

    /// <summary>
    /// Returns the value of <see cref="Days"/> for a weekday.
    /// </summary>
    /// <param name="ordinal">Which of the month's or the year's days of the weekday, from its end when negative; 0 for each.</param>
    /// <param name="day">The weekday.</param>
    /// <returns>The value.</returns>
    public static int Day(int ordinal, DayOfWeek day) => (ordinal * 8) + (int)day;

    /// <summary>
    /// Returns the ordinal of a value of <see cref="Days"/>.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The ordinal, 0 when there is none.</returns>
    public static int OrdinalOf(int value) => value >> 3;

    /// <summary>
    /// Returns the weekday of a value of <see cref="Days"/>.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The weekday.</returns>
    public static DayOfWeek WeekdayOf(int value) => (DayOfWeek)(value & 7);

    /// <summary>
    /// Returns whether the start of the week changes the dates of these parts.
    /// </summary>
    /// <param name="interval">The number of units from one time to the next.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool ReadsWeekStart(int interval) =>
        Unit switch
        {
            RecurrenceUnit.Weekly => interval > 1 || Positions.Length > 0,
            RecurrenceUnit.Yearly => WeekNumbers.Length > 0,
            _ => false,
        };

    /// <summary>
    /// Returns the parts with the day they leave out taken from the first day of the appointment.
    /// </summary>
    /// <param name="start">The first day of the appointment.</param>
    /// <returns>These parts, or new ones when a day is left out.</returns>
    public RecurrenceParts Complete(DateOnly start)
    {
        if (Unit == RecurrenceUnit.Daily || Days.Length + MonthDays.Length + YearDays.Length > 0)
        {
            return this;
        }

        bool byWeekday = Unit == RecurrenceUnit.Weekly || WeekNumbers.Length > 0;
        return new RecurrenceParts
        {
            Unit = Unit,
            Months = Unit == RecurrenceUnit.Yearly && !byWeekday && Months.Length == 0 ? [start.Month] : Months,
            WeekNumbers = WeekNumbers,
            MonthDays = byWeekday ? [] : [start.Day],
            Days = byWeekday ? [Day(0, start.DayOfWeek)] : [],
            Positions = Positions,
        };
    }

    /// <inheritdoc/>
    public bool Equals(RecurrenceParts? other) =>
        other is not null
        && Unit == other.Unit
        && Months.AsSpan().SequenceEqual(other.Months)
        && WeekNumbers.AsSpan().SequenceEqual(other.WeekNumbers)
        && YearDays.AsSpan().SequenceEqual(other.YearDays)
        && MonthDays.AsSpan().SequenceEqual(other.MonthDays)
        && Days.AsSpan().SequenceEqual(other.Days)
        && Hours.AsSpan().SequenceEqual(other.Hours)
        && Minutes.AsSpan().SequenceEqual(other.Minutes)
        && Seconds.AsSpan().SequenceEqual(other.Seconds)
        && Positions.AsSpan().SequenceEqual(other.Positions);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as RecurrenceParts);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Unit);
        foreach (int[] part in (ReadOnlySpan<int[]>)[Months, WeekNumbers, YearDays, MonthDays, Days, Hours, Minutes, Seconds, Positions])
        {
            hash.Add(part.Length);
            foreach (int value in part)
            {
                hash.Add(value);
            }
        }

        return hash.ToHashCode();
    }
}
