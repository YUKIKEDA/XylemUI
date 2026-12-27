using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A column of a timeline after the names of its resources, such as how many a room holds (design §13.1, "予定表のタイムライン").
/// </summary>
/// <param name="Header">The head of the column, which assistive technology reads before a row's text.</param>
/// <param name="Text">Returns the text of a resource, shown and read; an empty one is not read.</param>
public sealed record ScheduleResourceColumn(string Header, Func<ScheduleResource, string> Text)
{
    /// <summary>
    /// Gets the width of the column, in logical pixels; 80 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number above 0.</exception>
    public float Width
    {
        get;
        init =>
            field =
                float.IsFinite(value) && value > 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(Width), value, "The width of a column is a finite number above 0.");
    } = 80;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScheduleResourceColumn";
        }

        var text = RecordText.Begin("ScheduleResourceColumn");
        return RecordText.End(text, PrintMembers(text));
    }
}
