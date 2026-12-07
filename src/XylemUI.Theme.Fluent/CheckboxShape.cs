namespace XylemUI.Theme.Fluent;

/// <summary>
/// The shape of a Fluent check box's box (design §13.1, "選ぶ組", "テーマ"): Fluent v9's <c>shape</c> of <c>Checkbox</c>.
/// </summary>
public enum CheckboxShape
{
    /// <summary>
    /// Corners of the theme's <see cref="FluentRadii.BorderRadiusSmall"/>, the default.
    /// </summary>
    Square,

    /// <summary>
    /// A circle, the theme's <see cref="FluentRadii.BorderRadiusCircular"/>, whose checked mark is a filled circle.
    /// </summary>
    Circular,
}
