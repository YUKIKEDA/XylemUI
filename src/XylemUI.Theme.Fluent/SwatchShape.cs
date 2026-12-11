namespace XylemUI.Theme.Fluent;

/// <summary>
/// The shape of a Fluent swatch (design §13.1, "選ぶ組", "テーマ"): Fluent v9's <c>shape</c> of <c>SwatchPicker</c>.
/// </summary>
public enum SwatchShape
{
    /// <summary>
    /// Corners of the theme's <see cref="FluentRadii.BorderRadiusMedium"/>.
    /// </summary>
    Rounded,

    /// <summary>
    /// Square corners, the default.
    /// </summary>
    Square,

    /// <summary>
    /// A circle, the theme's <see cref="FluentRadii.BorderRadiusCircular"/>.
    /// </summary>
    Circular,
}
