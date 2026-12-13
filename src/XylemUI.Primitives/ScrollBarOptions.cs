using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// When a scroll bar shows, its sizes, and the look of its pieces (design §13.1, "The scroll group").
/// </summary>
public sealed record ScrollBarOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScrollBarOptions";
        }

        var text = RecordText.Begin("ScrollBarOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets when the bar shows; <see cref="ScrollBarVisibility.System"/>, the OS's setting, by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a value of <see cref="ScrollBarVisibility"/>.</exception>
    public ScrollBarVisibility Visibility
    {
        get;
        init =>
            field =
                (uint)value <= (uint)ScrollBarVisibility.Never
                    ? value
                    : throw new ArgumentOutOfRangeException(
                        nameof(Visibility),
                        value,
                        "The Visibility of a scroll bar is a value of ScrollBarVisibility."
                    );
    }

    /// <summary>
    /// Gets the bar's size across its axis, in logical pixels, which is also the room a bar that always shows keeps in its scroll
    /// container; 12 by default (WinUI's <c>ScrollBarSize</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0 or less, or not a finite number.</exception>
    public float Thickness
    {
        get;
        init =>
            field =
                float.IsFinite(value) && value > 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(Thickness), value, "The Thickness of a scroll bar is a finite number above 0.");
    } = 12;

    /// <summary>
    /// Gets the thumb's smallest length along the axis, in logical pixels; 30 by default (WinUI's
    /// <c>ScrollBarVerticalThumbMinHeight</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float MinThumbLength
    {
        get;
        init =>
            field =
                float.IsFinite(value) && value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(
                        nameof(MinThumbLength),
                        value,
                        "The MinThumbLength of a scroll bar is 0 or a finite number above 0."
                    );
    } = 30;

    /// <summary>
    /// Gets what makes the track: the element laid over the whole room the thumb moves in, under the thumb. <see langword="null"/>
    /// puts an empty box.
    /// </summary>
    public Func<ScrollBarLook, Element>? Track { get; init; }

    /// <summary>
    /// Gets what makes the thumb: the element the bar sizes to the share of the content the viewport shows and moves to the position
    /// with a transform. <see langword="null"/> puts an empty box.
    /// </summary>
    public Func<ScrollBarLook, Element>? Thumb { get; init; }

    /// <summary>
    /// Gets what makes each arrow at the ends of the bar, whose length along the axis is the element's own; <see langword="null"/>
    /// puts no arrows.
    /// </summary>
    public Func<ScrollBarArrow, ScrollBarLook, Element>? Arrow { get; init; }
}
