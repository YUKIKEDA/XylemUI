using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a Fluent slider's, range slider's, or dial's look (design §13.1, "選ぶ組", "テーマ"). A value that is set
/// wins over the theme's, also after the theme changes; <see langword="null"/> takes the theme's.
/// </summary>
public sealed record SliderStyle
{
    /// <summary>
    /// Gets the paint of the rail, the part beyond the value (a dial's arc); <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Rail { get; init; }

    /// <summary>
    /// Gets the paint of the part up to the value (between a range's two values); <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Progress { get; init; }

    /// <summary>
    /// Gets the paint of the thumb's middle (a dial's mark); <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Thumb { get; init; }

    /// <summary>
    /// Gets what the hovered state lays over the thumb; its background is also the progress's while the pointer is over the rail;
    /// <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Hovered { get; init; }

    /// <summary>
    /// Gets what the pressed state lays over the thumb, as <see cref="Hovered"/> does; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Pressed { get; init; }

    /// <summary>
    /// Gets what the disabled state lays over the thumb; its background is also the progress's and its border paint the rail's;
    /// <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Disabled { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SliderStyle";
        }

        var text = RecordText.Begin("SliderStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
