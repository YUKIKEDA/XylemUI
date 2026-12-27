namespace XylemUI.Primitives;

/// <summary>
/// Where a dock's layout puts a panel (design §13.1, "ドッキング", answer 2-9 of Issue #2060): the documents' area, the tabs or a
/// side of the group that holds a named panel, or an edge. A group is named by a panel in it, since groups come and go as tabs move.
/// The default value is <see cref="Documents"/>.
/// </summary>
public readonly struct DockTarget : IEquatable<DockTarget>
{
    private DockTarget(DockTargetKind kind, string? panel, DockSide side) => (Kind, Panel, Side) = (kind, panel, side);

    /// <summary>
    /// Gets the group of the documents' area that was used last, the same as <c>default(DockTarget)</c>; a panel goes directly
    /// right of its selected tab.
    /// </summary>
    public static DockTarget Documents => default;

    /// <summary>Gets the kind of place.</summary>
    internal DockTargetKind Kind { get; }

    /// <summary>Gets the panel whose group is meant, for <see cref="Tabs"/> and <see cref="Split"/>.</summary>
    internal string? Panel { get; }

    /// <summary>Gets the side to split, or the edge.</summary>
    internal DockSide Side { get; }

    /// <summary>Compares two places.</summary>
    /// <param name="left">The first place.</param>
    /// <param name="right">The second place.</param>
    /// <returns>Whether they are the same place.</returns>
    public static bool operator ==(DockTarget left, DockTarget right) => left.Equals(right);

    /// <summary>Compares two places.</summary>
    /// <param name="left">The first place.</param>
    /// <param name="right">The second place.</param>
    /// <returns>Whether they are different places.</returns>
    public static bool operator !=(DockTarget left, DockTarget right) => !left.Equals(right);

    /// <summary>
    /// Makes the place directly right of a panel's tab, in its group.
    /// </summary>
    /// <param name="id">The panel whose group the panel joins.</param>
    /// <returns>The place.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is empty.</exception>
    public static DockTarget Tabs(string id) => new(DockTargetKind.Tabs, Checked(id), DockSide.Left);

    /// <summary>
    /// Makes a new group beside the group of a panel.
    /// </summary>
    /// <param name="id">The panel whose group is split.</param>
    /// <param name="side">The side of that group the new group takes.</param>
    /// <returns>The place.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is empty.</exception>
    public static DockTarget Split(string id, DockSide side) => new(DockTargetKind.Split, Checked(id), side);

    /// <summary>
    /// Makes the place of an edge of the window: its group, directly right of the selected tab, or a new group when the edge is empty.
    /// </summary>
    /// <param name="side">The edge.</param>
    /// <returns>The place.</returns>
    public static DockTarget Edge(DockSide side) => new(DockTargetKind.Edge, null, side);

    /// <inheritdoc/>
    public bool Equals(DockTarget other) => Kind == other.Kind && string.Equals(Panel, other.Panel, StringComparison.Ordinal) && Side == other.Side;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is DockTarget other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Kind, Panel is null ? 0 : StringComparer.Ordinal.GetHashCode(Panel), Side);

    /// <inheritdoc/>
    public override string ToString() =>
        Kind switch
        {
            DockTargetKind.Documents => "Documents",
            DockTargetKind.Tabs => $"Tabs({Panel})",
            DockTargetKind.Split => $"Split({Panel}, {Side})",
            _ => $"Edge({Side})",
        };

    /// <summary>
    /// Makes a place of a kind, for reading saved layouts.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="panel">The panel, for tabs and splits.</param>
    /// <param name="side">The side.</param>
    /// <returns>The place.</returns>
    internal static DockTarget Of(DockTargetKind kind, string? panel, DockSide side) =>
        kind switch
        {
            DockTargetKind.Documents => Documents,
            DockTargetKind.Edge => Edge(side),
            _ => new(kind, Checked(panel), kind == DockTargetKind.Split ? side : DockSide.Left),
        };

    private static string Checked(string? id) =>
        string.IsNullOrEmpty(id) ? throw new ArgumentException("A panel's ID is not empty.", nameof(id)) : id;
}
