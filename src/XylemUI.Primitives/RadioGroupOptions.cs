using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a radio group tells assistive technology beyond its role (design §13.1, "The selection group", "RadioGroup").
/// </summary>
public sealed record RadioGroupOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "RadioGroupOptions";
        }

        var text = RecordText.Begin("RadioGroupOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the orientation the group writes to assistive technology; <see cref="SemanticsOrientation.None"/>, the default, writes
    /// none. The four arrows move between the radios in every orientation.
    /// </summary>
    public SemanticsOrientation Orientation { get; init; }
}
