namespace XylemUI.Primitives;

/// <summary>
/// What a month shows in the lines its days have room for (<see cref="ScheduleMonthLayout{TKey}.Fit"/>).
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
/// <param name="starts">What shows, by the first day of each part.</param>
/// <param name="days">What covers each day.</param>
/// <param name="hidden">How many of each day do not show.</param>
internal sealed class ScheduleMonthFit<TKey>(ScheduleSegment<TKey>[][] starts, ScheduleSegment<TKey>[][] days, int[] hidden)
    where TKey : notnull
{
    /// <summary>
    /// Gets what shows, by the first day of each part, in the order of the lines.
    /// </summary>
    public ScheduleSegment<TKey>[][] Starts { get; } = starts;

    /// <summary>
    /// Gets what covers each day: what shows, by its line, then what does not. A band is in each of its days, as long as in its whole
    /// week; its <see cref="ScheduleSegment{TKey}.End"/> is 0, and a line's is above 0.
    /// </summary>
    public ScheduleSegment<TKey>[][] Days { get; } = days;

    /// <summary>
    /// Gets how many of each day do not show.
    /// </summary>
    public int[] Hidden { get; } = hidden;
}
