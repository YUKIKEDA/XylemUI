using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// What an app sets of a Fluent scroll bar's look (design §13.1, "The scroll group"). A value that is set wins over the theme's,
/// also after the theme changes; <see langword="null"/> takes the theme's. A disabled bar reads only the disabled values
/// (<see cref="ThumbDisabled"/>, <see cref="TrackDisabled"/>, <see cref="ArrowDisabled"/>) and takes the theme's disabled colors for
/// those not set: the other values have no effect on it, as WinUI's Disabled visual state puts the brushes of its own keys over the
/// ones an app gives. The bar's states still fade the colors.
/// </summary>
public sealed record ScrollBarStyle
{
    /// <summary>
    /// Gets the color of the thumb while the bar is enabled; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Thumb { get; init; }

    /// <summary>
    /// Gets the color of the thumb while the bar is disabled; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? ThumbDisabled { get; init; }

    /// <summary>
    /// Gets the color the track is filled with while the bar is expanded and enabled; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Track { get; init; }

    /// <summary>
    /// Gets the color the track is filled with while the bar is expanded and disabled; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? TrackDisabled { get; init; }

    /// <summary>
    /// Gets the color of the arrows' glyphs while the bar is enabled; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? Arrow { get; init; }

    /// <summary>
    /// Gets the color of the arrows' glyphs while the bar is disabled; <see langword="null"/> for the theme's.
    /// </summary>
    public Color? ArrowDisabled { get; init; }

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
