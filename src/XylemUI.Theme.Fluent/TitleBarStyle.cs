using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a <see cref="Fluent.TitleBar"/>'s look (design §13.2, "タイトルバーの見た目"): a value that is set wins over
/// the theme's, also after the theme changes; <see langword="null"/> takes the theme's.
/// </summary>
public sealed record TitleBarStyle
{
    /// <summary>
    /// Gets the bar's height; <see langword="null"/> for <see cref="TitleBarHeight.Compact"/>, 32 high. The buttons stay 46 wide and
    /// take the bar's height.
    /// </summary>
    public TitleBarHeight? Height { get; init; }

    /// <summary>
    /// Gets the bar's background; <see langword="null"/> for none, which shows the root box or Mica behind the bar.
    /// </summary>
    public Color? Background { get; init; }

    /// <summary>
    /// Gets the color of the title and of the buttons' glyphs while the window is active; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Foreground { get; init; }

    /// <summary>
    /// Gets the color of the title and of the buttons' glyphs while the window is inactive; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? InactiveForeground { get; init; }

    /// <summary>
    /// Gets what the hovered state lays over the minimize and maximize buttons; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? ButtonHovered { get; init; }

    /// <summary>
    /// Gets what the pressed state lays over the minimize and maximize buttons; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? ButtonPressed { get; init; }

    /// <summary>
    /// Gets what the hovered state lays over the close button; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? CloseHovered { get; init; }

    /// <summary>
    /// Gets what the pressed state lays over the close button; <see langword="null"/> for the theme's.
    /// </summary>
    public PaintStyle? ClosePressed { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TitleBarStyle";
        }

        var text = RecordText.Begin("TitleBarStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
