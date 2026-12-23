using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The look of a color area (design §13.1, "選ぶ組の残り", "色の選択").
/// </summary>
public sealed record ColorAreaOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColorAreaOptions";
        }

        var text = RecordText.Begin("ColorAreaOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets what makes the area: the element the area lays out, whose size is the area's. <see langword="null"/>, the default, makes
    /// three layers that fill the area: the pure hue, white that fades out from left to right, and black that fades in from top to
    /// bottom, which blend to the saturation along the width and the value up the height.
    /// </summary>
    public Func<ColorAreaLook, Element>? Look { get; init; }

    /// <summary>
    /// Gets what makes the thumb: the element the area centers on the color's saturation and value with a transform.
    /// <see langword="null"/> puts an empty box.
    /// </summary>
    public Func<Element>? Thumb { get; init; }
}
