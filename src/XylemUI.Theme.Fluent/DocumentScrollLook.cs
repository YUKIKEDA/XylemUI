namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent document tab strip's scroll button in one state (<see cref="DocumentTabLooks"/>).
/// </summary>
/// <param name="background">The background.</param>
/// <param name="foreground">The glyph's color.</param>
/// <param name="border">The border's color.</param>
/// <param name="hovered">The look under the pointer.</param>
/// <param name="pressed">The look while pressed.</param>
internal sealed class DocumentScrollLook(Paint background, Color foreground, Paint border, PaintStyle hovered, PaintStyle pressed)
{
    /// <summary>
    /// Gets the background.
    /// </summary>
    public Paint Background => background;

    /// <summary>
    /// Gets the glyph's color.
    /// </summary>
    public Color Foreground => foreground;

    /// <summary>
    /// Gets the border's color.
    /// </summary>
    public Paint Border => border;

    /// <summary>
    /// Gets the look under the pointer.
    /// </summary>
    public PaintStyle Hovered => hovered;

    /// <summary>
    /// Gets the look while pressed.
    /// </summary>
    public PaintStyle Pressed => pressed;
}
