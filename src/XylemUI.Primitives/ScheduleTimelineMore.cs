using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The appointments of a row over its limit that overlap in a chain, which "他 N 件" stands for (design §13.1, "予定表のタイムライン",
/// "上限").
/// </summary>
/// <typeparam name="TKey">The type of the appointments' keys.</typeparam>
/// <param name="Start">The first minute one of them covers.</param>
/// <param name="End">The minute the last of them ends at.</param>
/// <param name="Appointments">The appointments, by their start.</param>
internal readonly record struct ScheduleTimelineMore<TKey>(float Start, float End, IReadOnlyList<Appointment<TKey>> Appointments)
    where TKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleTimelineMore";
        }

        var text = RecordText.Begin("ScheduleTimelineMore");
        return RecordText.End(text, PrintMembers(text));
    }
}
