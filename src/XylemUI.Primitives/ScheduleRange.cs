using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The times that a user traced in a schedule (design §13.1, "予定表", "ドラッグ").
/// </summary>
/// <param name="Start">The start.</param>
/// <param name="End">The end, which is not part of them.</param>
/// <param name="AllDay">Whether they are whole days.</param>
internal readonly record struct ScheduleRange(DateTime Start, DateTime End, bool AllDay)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleRange";
        }

        var text = RecordText.Begin("ScheduleRange");
        return RecordText.End(text, PrintMembers(text));
    }
}
