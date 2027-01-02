using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A part of the time a schedule's timeline shows (design §13.1, "予定表のタイムライン").
/// </summary>
/// <param name="Start">The first minute, from the start of the first day shown.</param>
/// <param name="End">The minute it ends at.</param>
/// <param name="ContinuesBefore">Whether the appointment starts before it, on a day that is not shown.</param>
/// <param name="ContinuesAfter">Whether the appointment ends after it, on a day that is not shown.</param>
internal readonly record struct ScheduleTimelineSpan(float Start, float End, bool ContinuesBefore, bool ContinuesAfter)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleTimelineSpan";
        }

        var text = RecordText.Begin("ScheduleTimelineSpan");
        return RecordText.End(text, PrintMembers(text));
    }
}
