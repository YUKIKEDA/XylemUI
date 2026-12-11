namespace XylemUI.Theme.Fluent;

/// <summary>
/// The color of a Fluent rating's stars (design §13.1, "選ぶ組", "テーマ"): Fluent v9's <c>color</c> of <c>Rating</c>.
/// </summary>
public enum RatingColor
{
    /// <summary>
    /// The text's color, <see cref="FluentColors.ColorNeutralForeground1"/>, the default.
    /// </summary>
    Neutral,

    /// <summary>
    /// The brand's, <see cref="FluentColors.ColorBrandForeground1"/>.
    /// </summary>
    Brand,

    /// <summary>
    /// Marigold, <see cref="FluentColors.ColorPaletteMarigoldBorderActive"/>.
    /// </summary>
    Marigold,
}
