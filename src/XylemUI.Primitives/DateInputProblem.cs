namespace XylemUI.Primitives;

/// <summary>
/// What a date field found wrong when it read its text (design §13.1, "The date and time group", "誤り", PR #1003's question 27):
/// the kind, and the date read for <see cref="DateInputError.OutOfRange"/> and <see cref="DateInputError.DisabledDay"/>. A field
/// writes it to its options' <c>Problem</c>; it is a value that can be read on any thread.
/// </summary>
public readonly struct DateInputProblem : IEquatable<DateInputProblem>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DateInputProblem"/> struct.
    /// </summary>
    /// <param name="kind">What is wrong.</param>
    /// <param name="date">The date read, for a date out of the range or a disabled day; <see langword="null"/> for the others.</param>
    internal DateInputProblem(DateInputError kind, DateOnly? date = null) => (Kind, Date) = (kind, date);

    /// <summary>
    /// Gets what is wrong.
    /// </summary>
    public DateInputError Kind { get; }

    /// <summary>
    /// Gets the date read: the date out of the range, or the disabled day (the first one of a range read); <see langword="null"/>
    /// for the other kinds.
    /// </summary>
    public DateOnly? Date { get; }

    /// <summary>
    /// Returns whether two problems are the same.
    /// </summary>
    /// <param name="left">The first problem.</param>
    /// <param name="right">The second problem.</param>
    /// <returns><see langword="true"/> when the kinds and the dates are equal.</returns>
    public static bool operator ==(DateInputProblem left, DateInputProblem right) => left.Equals(right);

    /// <summary>
    /// Returns whether two problems differ.
    /// </summary>
    /// <param name="left">The first problem.</param>
    /// <param name="right">The second problem.</param>
    /// <returns><see langword="true"/> when the kinds or the dates differ.</returns>
    public static bool operator !=(DateInputProblem left, DateInputProblem right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(DateInputProblem other) => Kind == other.Kind && Date == other.Date;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is DateInputProblem other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Kind, Date);
}
