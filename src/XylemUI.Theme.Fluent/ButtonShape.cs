namespace XylemUI.Theme.Fluent;

/// <summary>
/// The shape of a Fluent button's corners (design §13.1, "The button group", "大きさと形"): Fluent v9's <c>shape</c>.
/// </summary>
public enum ButtonShape
{
    /// <summary>
    /// Rounded corners, the theme's <see cref="FluentRadii.BorderRadiusMedium"/>, the default.
    /// </summary>
    Rounded,

    /// <summary>
    /// Ends rounded into half circles, the theme's <see cref="FluentRadii.BorderRadiusCircular"/>.
    /// </summary>
    Circular,

    /// <summary>
    /// Square corners.
    /// </summary>
    Square,
}
