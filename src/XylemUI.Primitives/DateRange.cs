namespace XylemUI.Primitives;

/// <summary>
/// A range of dates that holds both its ends (design §13.1, "The date and time group"): the value of a calendar and a calendar date
/// picker that choose a range. Its <see cref="object.ToString"/> is the type's name with its namespace, as of any struct.
/// </summary>
public readonly struct DateRange : IEquatable<DateRange>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DateRange"/> struct.
    /// </summary>
    /// <param name="start">The first date of the range.</param>
    /// <param name="end">The last date of the range, the same as <paramref name="start"/> for a range of one day.</param>
    /// <exception cref="ArgumentException"><paramref name="start"/> is after <paramref name="end"/>.</exception>
    public DateRange(DateOnly start, DateOnly end)
    {
        if (start > end)
        {
            throw new ArgumentException("The start of a date range is not after its end.", nameof(start));
        }

        Start = start;
        End = end;
    }

    /// <summary>
    /// Gets the first date of the range.
    /// </summary>
    public DateOnly Start { get; }

    /// <summary>
    /// Gets the last date of the range.
    /// </summary>
    public DateOnly End { get; }

    /// <summary>
    /// Returns whether two ranges have the same ends.
    /// </summary>
    /// <param name="left">The first range.</param>
    /// <param name="right">The second range.</param>
    /// <returns><see langword="true"/> when the starts and the ends are equal.</returns>
    public static bool operator ==(DateRange left, DateRange right) => left.Equals(right);

    /// <summary>
    /// Returns whether two ranges differ in an end.
    /// </summary>
    /// <param name="left">The first range.</param>
    /// <param name="right">The second range.</param>
    /// <returns><see langword="true"/> when the starts or the ends differ.</returns>
    public static bool operator !=(DateRange left, DateRange right) => !left.Equals(right);

    /// <summary>
    /// Returns whether the range holds a date, its ends included.
    /// </summary>
    /// <param name="date">The date.</param>
    /// <returns><see langword="true"/> when <paramref name="date"/> is at or after <see cref="Start"/> and at or before
    /// <see cref="End"/>.</returns>
    public bool Contains(DateOnly date) => date >= Start && date <= End;

    /// <inheritdoc/>
    public bool Equals(DateRange other) => Start == other.Start && End == other.End;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is DateRange other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Start, End);
}
