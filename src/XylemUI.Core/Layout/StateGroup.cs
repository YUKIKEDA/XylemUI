namespace XylemUI;

/// <summary>
/// The key of a mark that lets a node's descendants follow its pseudo-states (design §2.13, "親の状態に従う子の見た目"): a node marked
/// with <see cref="ElementExtensions.StateGroup"/> passes its states to the descendants that hold a look of the same key, such as
/// <see cref="ElementExtensions.GroupHovered"/>. Keys are compared by reference, so that two parts never share one by a name. A theme
/// keeps one key for each kind of part, in a <see langword="static"/> <see langword="readonly"/> field that all its instances share.
/// </summary>
/// <remarks>
/// A descendant reads the nearest ancestor marked with its key, at any depth, and never its own mark; the walk ends at a popup's root.
/// </remarks>
public sealed class StateGroup;
