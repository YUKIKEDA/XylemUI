using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a Fluent button's look (design §13.2, "アプリが重ねた見た目"; §13.1, "`ButtonStyle` に足す欄"): a value that is
/// set wins over the theme's, also after the theme changes; <see langword="null"/> takes the theme's. A look set with the method
/// chain after the button is made does not stay: the button's effect writes the theme's again at the next change of the theme.
/// The parts of the button group share it: on a <see cref="Fluent.Switch"/>, the background, the border, and the checked look are
/// the track's, and the icon's color is the thumb's.
/// </summary>
public sealed record ButtonStyle
{
    /// <summary>
    /// Gets the background; <see langword="null"/> for the theme's.
    /// </summary>
    public Paint? Background { get; init; }

    /// <summary>
    /// Gets the paint of the border; <see langword="null"/> for the theme's. The width is the theme's.
    /// </summary>
    public Paint? Border { get; init; }

    /// <summary>
    /// Gets the color of the text; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Foreground { get; init; }

    /// <summary>
    /// Gets the radius of the corners; <see langword="null"/> for the theme's.
    /// </summary>
    public float? Radius { get; init; }

    /// <summary>
    /// Gets what the hovered state lays over the look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Hovered { get; init; }

    /// <summary>
    /// Gets what the pressed state lays over the look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Pressed { get; init; }

    /// <summary>
    /// Gets what the disabled state lays over the look; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Disabled { get; init; }

    /// <summary>
    /// Gets what the checked state lays over the look of a toggle button, a toggle split button's parts, and a segmented button's
    /// chosen segments; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? Checked { get; init; }

    /// <summary>
    /// Gets the color of the button's icon; <see langword="null"/> for the color of the text, which the icon takes.
    /// </summary>
    public Color? IconColor { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ButtonStyle";
        }

        var text = RecordText.Begin("ButtonStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
