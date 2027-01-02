using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// An appointment in a row of a schedule's timeline (design §13.1, "予定表のタイムライン", "予定を積む").
/// </summary>
/// <typeparam name="TKey">The type of the appointment's key.</typeparam>
/// <param name="Appointment">The appointment.</param>
/// <param name="Span">Where it is on the axis.</param>
/// <param name="Lane">Its line in the row, from the top.</param>
internal readonly record struct ScheduleTimelineItem<TKey>(Appointment<TKey> Appointment, ScheduleTimelineSpan Span, int Lane)
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleTimelineItem";
        }

        var text = RecordText.Begin("ScheduleTimelineItem");
        return RecordText.End(text, PrintMembers(text));
    }
}
