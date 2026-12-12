namespace XylemUI;

/// <summary>
/// The end of a box from which its layout hides the children that do not fit (<see cref="ElementExtensions.OverflowItems"/>, design
/// §13.1, "The overflow"; Fluent v9's <c>overflowDirection</c>). The ends are those of the children's order, not of the screen: a
/// reversed row draws its last children at its start.
/// </summary>
public enum OverflowFrom : byte
{
    /// <summary>
    /// The last children are hidden first, and the first ones stay: a command bar, or the top form of a navigation view. The default.
    /// </summary>
    End,

    /// <summary>
    /// The first children are hidden first, and the last ones stay: a breadcrumb bar.
    /// </summary>
    Start,
}
