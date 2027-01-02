using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// One column of a schedule side by side, or a run of them under one head (design §13.1, "予定表の列の表示").
/// </summary>
/// <typeparam name="TKey">The type of an appointment's key.</typeparam>
/// <param name="At">The columns.</param>
/// <param name="Line">What the first of them is of.</param>
/// <param name="Date">The date of the first.</param>
/// <param name="Day">The index of their day, or -1 when they are of more than one.</param>
internal readonly record struct ScheduleColumnRun<TKey>(ScheduleHeading At, ScheduleLine<TKey> Line, DateOnly Date, int Day)
    where TKey : notnull
{
    /// <summary>
    /// Returns the run of a heading.
    /// </summary>
    /// <param name="layout">The columns it is over.</param>
    /// <param name="at">The heading.</param>
    /// <returns>The run.</returns>
    public static ScheduleColumnRun<TKey> Of(ScheduleColumnLayout<TKey> layout, ScheduleHeading at)
    {
        int day = at.Day;
        for (int i = 1; i < at.Columns && day >= 0; i++)
        {
            day = layout.At(at.Column + i).Day == day ? day : -1;
        }

        return new ScheduleColumnRun<TKey>(at, layout.Lines[at.Line], layout.Dates[at.Day], day);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleColumnRun";
        }

        var text = RecordText.Begin("ScheduleColumnRun");
        return RecordText.End(text, PrintMembers(text));
    }
}
