namespace XylemUI.Theme.Fluent;

/// <summary>
/// Which way a Fluent card lays out its children (design §13.1, "Card"): Fluent v9's <c>orientation</c>.
/// </summary>
public enum CardOrientation
{
    /// <summary>
    /// From top to bottom, the default.
    /// </summary>
    Vertical,

    /// <summary>
    /// From side to side, centered across, the last header or footer taking the room left.
    /// </summary>
    Horizontal,
}
