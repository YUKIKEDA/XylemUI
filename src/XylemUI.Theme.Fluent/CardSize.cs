namespace XylemUI.Theme.Fluent;

/// <summary>
/// The size of a Fluent card (design §13.1, "Card"): Fluent v9's <c>size</c>, which sets the padding, the gap between the children, and the corners.
/// </summary>
public enum CardSize
{
    /// <summary>
    /// The default: a padding and a gap of 12 and the corners <c>borderRadiusMedium</c>.
    /// </summary>
    Medium,

    /// <summary>
    /// A padding and a gap of 8 and the corners <c>borderRadiusSmall</c>.
    /// </summary>
    Small,

    /// <summary>
    /// A padding and a gap of 16 and the corners <c>borderRadiusLarge</c>.
    /// </summary>
    Large,
}
