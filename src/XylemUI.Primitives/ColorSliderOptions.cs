using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The orientation and the look of a color slider (design §13.1, "選ぶ組の残り", "色の選択").
/// </summary>
public sealed record ColorSliderOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColorSliderOptions";
        }

        var text = RecordText.Begin("ColorSliderOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets which way the slider runs; <see cref="SemanticsOrientation.Horizontal"/> by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is <see cref="SemanticsOrientation.None"/>, or no orientation.</exception>
    public SemanticsOrientation Orientation
    {
        get;
        init =>
            field = value is SemanticsOrientation.Horizontal or SemanticsOrientation.Vertical
                ? value
                : throw new ArgumentOutOfRangeException(nameof(Orientation), value, "The Orientation of a color slider is horizontal or vertical.");
    } = SemanticsOrientation.Horizontal;

    /// <summary>
    /// Gets what makes the track, as <see cref="SliderOptions.Track"/>; <see langword="null"/> puts an empty box.
    /// </summary>
    public Func<ColorSliderLook, Element>? Track { get; init; }

    /// <summary>
    /// Gets what makes the thumb, as <see cref="SliderOptions.Thumb"/>; <see langword="null"/> puts an empty box.
    /// </summary>
    public Func<Element>? Thumb { get; init; }
}
