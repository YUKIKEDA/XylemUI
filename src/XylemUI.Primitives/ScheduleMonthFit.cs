namespace XylemUI.Primitives;

/// <summary>
/// What a month shows in the lines its days have room for (<see cref="ScheduleMonthLayout{TKey}.Fit"/>).
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
/// <param name="lines">The lines a day has room for.</param>
/// <param name="starts">What shows, by the first day of each part.</param>
/// <param name="hidden">How many of each day do not show.</param>
internal sealed class ScheduleMonthFit<TKey>(int lines, ScheduleSegment<TKey>[][] starts, int[] hidden)
    where TKey : notnull
{
    /// <summary>
    /// Gets the lines a day has room for; the last one is the button's on a day that hides something.
    /// </summary>
    public int Lines { get; } = lines;

    /// <summary>
    /// Gets what shows, by the first day of each part, in the order of the lines.
    /// </summary>
    public ScheduleSegment<TKey>[][] Starts { get; } = starts;

    /// <summary>
    /// Gets how many of each day do not show.
    /// </summary>
    public int[] Hidden { get; } = hidden;
}
