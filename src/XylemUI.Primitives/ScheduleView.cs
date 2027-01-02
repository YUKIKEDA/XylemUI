namespace XylemUI.Primitives;

/// <summary>
/// The days a schedule shows (design §13.1, "予定表", "表示"): a week, a week without its weekend, a month, or a number of days;
/// or a timeline of a day, a week, or a month, whose time goes from left to right with a row for each resource;
/// or the days with a column for each resource, side by side.
/// The default value is <see cref="Week"/>. Its <see cref="object.ToString"/> is the type's name with its namespace, as of any struct.
/// </summary>
public readonly struct ScheduleView : IEquatable<ScheduleView>
{
    // 0 is the week, -1 the week without its weekend, -2 the month, a positive number that many days, and
    // -3 to -6 the timelines of the day, the week, the week without its weekend, and the month. -7 and -8 are the week and the week
    // without its weekend with a column for each resource, and ResourceBase less n is n days so.
    private const int ResourceBase = -100;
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
    /// Gets the view of a timeline of the date shown, from left to right, with a row for each of
    /// <see cref="ScheduleOptions{TKey}.Resources"/>.
    /// </summary>
    public static ScheduleView TimelineDay => new(-3);

    /// <summary>
    /// Gets the view of a timeline of the week of the date shown, from the first day of the week.
    /// </summary>
    public static ScheduleView TimelineWeek => new(-4);

    /// <summary>
    /// Gets the view of a timeline of the week without the locale's weekend.
    /// </summary>
    public static ScheduleView TimelineWorkWeek => new(-5);

    /// <summary>
    /// Gets the view of a timeline of the month of the date shown, from its first day to its last, where an appointment covers its
    /// days whole.
    /// </summary>
    public static ScheduleView TimelineMonth => new(-6);

    /// <summary>
    /// Gets the view of the week of the date shown, from the first day of the week, with a column for each of
    /// <see cref="ScheduleOptions{TKey}.Resources"/> in each day.
    /// </summary>
    public static ScheduleView ResourceWeek => new(-7);

    /// <summary>
    /// Gets the view of the week without the locale's weekend, with a column for each of
    /// <see cref="ScheduleOptions{TKey}.Resources"/> in each day.
    /// </summary>
    public static ScheduleView ResourceWorkWeek => new(-8);

    /// <summary>
    /// Gets a value indicating whether the view is a timeline.
    /// </summary>
    internal bool IsTimeline => _days is <= -3 and >= -6;

    /// <summary>
    /// Gets a value indicating whether the view has a column for each resource.
    /// </summary>
    internal bool HasResourceColumns => _days <= -7;

    /// <summary>
    /// Gets a value indicating whether the view is the timeline of a month.
    /// </summary>
    internal bool IsTimelineMonth => _days == -6;

    /// <summary>
    /// Gets a value indicating whether a step to the period before or after is one of a month.
    /// </summary>
    internal bool StepsByMonth => IsMonth || IsTimelineMonth;

    /// <summary>
    /// Gets a value indicating whether the view is the six weeks of a month.
    /// </summary>
    internal bool IsMonth => _days == -2;

    /// <summary>
    /// Gets a value indicating whether the view is a week, with its weekend or not.
    /// </summary>
    internal bool IsWeek => _days is 0 or -1 or -4 or -5 or -7 or -8;

    /// <summary>
    /// Gets a value indicating whether the view leaves the weekend out.
    /// </summary>
    internal bool SkipsWeekend => _days is -1 or -5 or -8;

    /// <summary>
    /// Gets how many days a step to the period before or after moves; a month, which moves by a month, does not read it.
    /// </summary>
    internal int Step =>
        _days > 0 ? _days
        : _days == -3 ? 1
        : _days < ResourceBase ? ResourceBase - _days
        : 7;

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
    public static ScheduleView Days(int count) => new(Checked(count));

    /// <summary>
    /// Returns the view of a number of days from the date shown, with a column for each of
    /// <see cref="ScheduleOptions{TKey}.Resources"/> in each day.
    /// </summary>
    /// <param name="count">The number of days, from 1 to 14.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1 or more than 14.</exception>
    public static ScheduleView ResourceDays(int count) => new(ResourceBase - Checked(count));

    /// <inheritdoc/>
    public bool Equals(ScheduleView other) => _days == other._days;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ScheduleView other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _days;

    private static int Checked(int count) =>
        count is >= 1 and <= 14 ? count : throw new ArgumentOutOfRangeException(nameof(count), count, "The days of a schedule are from 1 to 14.");
}
