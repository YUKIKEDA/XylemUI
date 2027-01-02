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
    /// Gets the signal of the column's width, in logical pixels; one of 80 by default. The timeline follows it; a width that is
    /// negative or not a finite number is a mistake it reports, and the column stays as it was.
    /// </summary>
    public Signal<float> Width { get; init; } = Signal.Create(80f);

    /// <summary>
    /// Gets a value indicating whether the user can change the column's width, by a drag of its head's end or the keys; <see
    /// langword="true"/> by default.
    /// </summary>
    public bool IsResizable { get; init; } = true;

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
