using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a Fluent scroll bar's look (design §13.1, "The scroll group"). A value that is set wins over the theme's in
/// every state but disabled, also after the theme changes; <see langword="null"/> takes the theme's. A disabled bar takes the
/// theme's disabled colors, as WinUI's Disabled visual state puts its own brushes over the ones an app gives. The bar's states still
/// fade the colors.
/// </summary>
public sealed record ScrollBarStyle
{
    /// <summary>
    /// Gets the color of the thumb; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Thumb { get; init; }

    /// <summary>
    /// Gets the color the track is filled with while the bar is expanded; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Track { get; init; }

    /// <summary>
    /// Gets the color of the arrows' glyphs; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Arrow { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScrollBarStyle";
        }

        var text = RecordText.Begin("ScrollBarStyle");
        return RecordText.End(text, PrintMembers(text));
    }
}
