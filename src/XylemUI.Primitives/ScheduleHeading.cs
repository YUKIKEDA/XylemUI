using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A heading over the columns of a schedule that has one for each resource.
/// </summary>
/// <param name="Column">The first column it is over.</param>
/// <param name="Columns">How many columns it is over.</param>
/// <param name="Line">The index of the line of its first column.</param>
/// <param name="Day">The index of the day of its first column.</param>
internal readonly record struct ScheduleHeading(int Column, int Columns, int Line, int Day)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleHeading";
        }

        var text = RecordText.Begin("ScheduleHeading");
        return RecordText.End(text, PrintMembers(text));
    }
}
