namespace XylemUI.Primitives;

/// <summary>
/// How a <see cref="RecurrenceRule"/> ends (design §13.1, "予定表の繰り返し"): never, on a date, or after a number of times. The default
/// value is <see cref="Never"/>. Its <see cref="object.ToString"/> is the type's name with its namespace, as of any struct.
/// </summary>
public readonly struct RecurrenceEnd : IEquatable<RecurrenceEnd>
{
    // 0 never ends, a positive number is the count, and a negative one is the last date: -1 is DateOnly.MinValue.
    private readonly int _value;

    private RecurrenceEnd(int value) => _value = value;

    /// <summary>
    /// Gets the end of a rule that never ends.
    /// </summary>
    public static RecurrenceEnd Never => default;

    /// <summary>
    /// Gets the last date the rule may fall on; <see langword="null"/> when the rule does not end on a date.
    /// </summary>
    public DateOnly? Date => _value < 0 ? DateOnly.FromDayNumber(-_value - 1) : null;

    /// <summary>
    /// Gets the number of times; <see langword="null"/> when the rule does not end after a number of times.
    /// </summary>
    public int? Count => _value > 0 ? _value : null;

    /// <summary>
    /// Returns whether two ends are the same.
    /// </summary>
    /// <param name="left">The first end.</param>
    /// <param name="right">The second end.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public static bool operator ==(RecurrenceEnd left, RecurrenceEnd right) => left.Equals(right);

    /// <summary>
    /// Returns whether two ends differ.
    /// </summary>
    /// <param name="left">The first end.</param>
    /// <param name="right">The second end.</param>
    /// <returns><see langword="true"/> when they differ.</returns>
    public static bool operator !=(RecurrenceEnd left, RecurrenceEnd right) => !left.Equals(right);

    /// <summary>
    /// Returns the end on a date.
    /// </summary>
    /// <param name="date">The last date the rule may fall on.</param>
    /// <returns>The end.</returns>
    public static RecurrenceEnd On(DateOnly date) => new(-date.DayNumber - 1);

    /// <summary>
    /// Returns the end after a number of times.
    /// </summary>
    /// <param name="count">The number of times, 1 or more.</param>
    /// <returns>The end.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
    public static RecurrenceEnd After(int count) =>
        count >= 1
            ? new RecurrenceEnd(count)
            : throw new ArgumentOutOfRangeException(nameof(count), count, "The count of a recurrence is 1 or more.");

    /// <inheritdoc/>
    public bool Equals(RecurrenceEnd other) => _value == other._value;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is RecurrenceEnd other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _value;
}
