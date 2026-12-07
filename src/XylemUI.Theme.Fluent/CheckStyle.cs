using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a Fluent check box's or radio's look (design §13.1, "選ぶ組", "テーマ"): the values of the box or the ring
/// that holds the mark. A value that is set wins over the theme's, also after the theme changes; <see langword="null"/> takes the
/// theme's.
/// </summary>
public sealed record CheckStyle
{
    /// <summary>
    /// Gets the paint inside the box while it is not checked; <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Background { get; init; }

    /// <summary>
    /// Gets the paint of the box's border while it is not checked; <see langword="null"/> for the theme's. The width is the theme's.
    /// </summary>
    public Paint? Border { get; init; }

    /// <summary>
    /// Gets the color of the mark: the check, the dash of mixed, and the radio's dot; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Mark { get; init; }

    /// <summary>
    /// Gets what the hovered state lays over the box; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Hovered { get; init; }

    /// <summary>
    /// Gets what the pressed state lays over the box; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Pressed { get; init; }

    /// <summary>
    /// Gets the box's look while it is checked (and mixed): its background, border, and the mark's color in
    /// <see cref="PaintStyle.Foreground"/>; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Checked { get; init; }

    /// <summary>
    /// Gets what the disabled state lays over the box; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Disabled { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CheckStyle";
        }

        var text = RecordText.Begin("CheckStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
