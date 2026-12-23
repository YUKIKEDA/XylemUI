using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a color area's look sees of it (design §13.1, "選ぶ組の残り", "色の選択").
/// </summary>
/// <param name="Color">The color, whose hue the area shows.</param>
public readonly record struct ColorAreaLook(IReadOnlySignal<HsvColor> Color)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColorAreaLook";
        }

        var text = RecordText.Begin("ColorAreaLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
