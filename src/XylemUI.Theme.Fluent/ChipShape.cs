namespace XylemUI.Theme.Fluent;

/// <summary>
/// The shape of a Fluent chip's corners (design §13.1, "Chip"): the <c>shape</c> of Fluent v9's tag.
/// </summary>
public enum ChipShape
{
    /// <summary>
    /// The default: the corners <c>borderRadiusMedium</c>.
    /// </summary>
    Rounded,

    /// <summary>
    /// Round ends: the corners <c>borderRadiusCircular</c>.
    /// </summary>
    Circular,
}
