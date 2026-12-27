using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a Fluent schedule's bar (design §13.1, "予定表"): the row over the days with the buttons that move them, their
/// heading, and the choice of the view.
/// </summary>
public sealed record ScheduleStyle
{
    // The views of the bar's choice. The array is never written.
    private static readonly ScheduleView[] DefaultViews = [ScheduleView.Days(1), ScheduleView.WorkWeek, ScheduleView.Week, ScheduleView.Month];

    /// <summary>
    /// Gets a value indicating whether the bar shows. Without it, an app moves the days by <see cref="ScheduleOptions{TKey}.Date"/> and
    /// <see cref="ScheduleOptions{TKey}.View"/>.
    /// </summary>
    public bool ShowBar { get; init; } = true;

    /// <summary>
    /// Gets the views the bar's choice has, in order: a day, the week without its weekend, the week, and the month. With fewer than two, the
    /// choice does not show.
    /// </summary>
    public IReadOnlyList<ScheduleView> Views { get; init; } = DefaultViews;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleStyle";
        }

        var text = RecordText.Begin("ScheduleStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
