namespace XylemUI.Primitives;

/// <summary>
/// The days a schedule shows (design §13.1, "予定表", "表示"): a week, a week without its weekend, a month, or a number of days.
/// The default value is <see cref="Week"/>. Its <see cref="object.ToString"/> is the type's name with its namespace, as of any struct.
/// </summary>
public readonly struct ScheduleView : IEquatable<ScheduleView>
{
    // 0 is the week, -1 the week without its weekend, -2 the month, and a positive number that many days.
    private readonly int _days;

    private ScheduleView(int days) => _days = days;

    /// <summary>
    /// Gets the view of the week of the date shown, from the first day of the week.
    /// </summary>
    public static ScheduleView Week => default;

    /// <summary>
    /// Gets the view of the week without the locale's weekend.
    /// </summary>
    public static ScheduleView WorkWeek => new(-1);

    /// <summary>
    /// Gets the view of the month of the date shown: six weeks, from the one that holds the month's first day.
    /// </summary>
    public static ScheduleView Month => new(-2);

    /// <summary>
    /// Gets a value indicating whether the view is a month.
    /// </summary>
    internal bool IsMonth => _days == -2;

    /// <summary>
    /// Gets a value indicating whether the view is a week, with its weekend or not.
    /// </summary>
    internal bool IsWeek => _days is 0 or -1;

    /// <summary>
    /// Gets a value indicating whether the view leaves the weekend out.
    /// </summary>
    internal bool SkipsWeekend => _days == -1;

    /// <summary>
    /// Gets how many days a step to the period before or after moves; a month, which moves by a month, does not read it.
    /// </summary>
    internal int Step => _days > 0 ? _days : 7;

    /// <summary>
    /// Returns whether two views show the same days.
    /// </summary>
    /// <param name="left">The first view.</param>
    /// <param name="right">The second view.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public static bool operator ==(ScheduleView left, ScheduleView right) => left.Equals(right);

    /// <summary>
    /// Returns whether two views show different days.
    /// </summary>
    /// <param name="left">The first view.</param>
    /// <param name="right">The second view.</param>
    /// <returns><see langword="true"/> when they differ.</returns>
    public static bool operator !=(ScheduleView left, ScheduleView right) => !left.Equals(right);

    /// <summary>
    /// Returns the view of a number of days from the date shown.
    /// </summary>
    /// <param name="count">The number of days, from 1 to 14.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1 or more than 14.</exception>
    public static ScheduleView Days(int count) =>
        count is >= 1 and <= 14
            ? new ScheduleView(count)
            : throw new ArgumentOutOfRangeException(nameof(count), count, "The days of a schedule are from 1 to 14.");

    /// <inheritdoc/>
    public bool Equals(ScheduleView other) => _days == other._days;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ScheduleView other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _days;
}
