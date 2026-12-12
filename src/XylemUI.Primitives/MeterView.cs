using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a meter gives its look (design §13.1, "The status and notification group", "Meter"): the look reads the signals to draw
/// itself, so that a change makes no element.
/// </summary>
/// <param name="Fraction">Where the value is between the minimum and the maximum, from 0 to 1.</param>
/// <param name="Region">The region the value is in.</param>
public readonly record struct MeterView(IReadOnlySignal<double> Fraction, IReadOnlySignal<MeterRegion> Region)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MeterView";
        }

        var text = RecordText.Begin("MeterView");
        return RecordText.End(text, PrintMembers(text));
    }
}
