namespace XylemUI.Theme.Fluent;

/// <summary>
/// The named color of a kind of mark on a Fluent annotated scroll bar (design §13.1, "Theme.Fluent's look of the annotated scroll
/// bar"): the text colors of Fluent v9's ghost badge, which read on a neutral ground. In high contrast every kind is CanvasText.
/// </summary>
public enum ScrollMarkColor : byte
{
    /// <summary>
    /// The brand's, <see cref="FluentColors.ColorBrandForeground1"/>.
    /// </summary>
    Brand,

    /// <summary>
    /// Red, <see cref="FluentColors.ColorPaletteRedForeground3"/>.
    /// </summary>
    Danger,

    /// <summary>
    /// Yellow, <see cref="FluentColors.ColorPaletteYellowForeground2"/>.
    /// </summary>
    Warning,

    /// <summary>
    /// Green, <see cref="FluentColors.ColorPaletteGreenForeground3"/>.
    /// </summary>
    Success,

    /// <summary>
    /// Gray, <see cref="FluentColors.ColorNeutralForeground3"/>.
    /// </summary>
    Informative,

    /// <summary>
    /// The text's color, <see cref="FluentColors.ColorNeutralForeground1"/>.
    /// </summary>
    Neutral,
}
