using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The value of a range slider (design §13.1, "The selection group", "The range slider"): its start and its end, which the user
/// cannot move past each other.
/// </summary>
/// <param name="Start">The start.</param>
/// <param name="End">The end.</param>
public readonly record struct SliderRange(double Start, double End)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SliderRange";
        }

        var text = RecordText.Begin("SliderRange");
        return RecordText.End(text, PrintMembers(text));
    }
}
