namespace XylemUI.Theme.Fluent;

/// <summary>
/// The look of a Fluent button among Fluent's buttons (design §13.1, "The button group", "見た目の種類"): the colors of Fluent v9's
/// <c>appearance</c> (<c>useButtonStyles.styles.ts</c> at microsoft/fluentui 1f59fc2).
/// </summary>
public enum ButtonAppearance
{
    /// <summary>
    /// The neutral button, Fluent's <c>secondary</c>, the default: the neutral background with a border.
    /// </summary>
    Standard,

    /// <summary>
    /// The button of the main action, Fluent's <c>primary</c>: the brand background, which the accent color makes, with the text on
    /// it.
    /// </summary>
    Primary,

    /// <summary>
    /// Fluent's <c>outline</c>: a transparent background with the neutral border.
    /// </summary>
    Outline,

    /// <summary>
    /// Fluent's <c>subtle</c>: no border, and a background that shows only on hover and press.
    /// </summary>
    Subtle,

    /// <summary>
    /// Fluent's <c>transparent</c>: no border and no background; hover and press color the text with the brand.
    /// </summary>
    Transparent,
}
