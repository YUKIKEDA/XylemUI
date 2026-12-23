using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a color slider's track sees of it (design §13.1, "選ぶ組の残り", "色の選択"): the color, whose other
/// channels the track's gradient shows, the channel it moves, and which way it runs.
/// </summary>
/// <param name="Color">The color.</param>
/// <param name="Channel">The channel the slider moves.</param>
/// <param name="Orientation">Which way the slider runs.</param>
public readonly record struct ColorSliderLook(IReadOnlySignal<HsvColor> Color, ColorChannel Channel, SemanticsOrientation Orientation)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColorSliderLook";
        }

        var text = RecordText.Begin("ColorSliderLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
