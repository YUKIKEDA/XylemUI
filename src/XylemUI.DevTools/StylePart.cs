namespace XylemUI;

/// <summary>
/// One setter of the tree, for the values the developer tools try (<see cref="PartValue{T}"/>).
/// </summary>
/// <typeparam name="T">The type of what it takes.</typeparam>
/// <param name="slot">Its place in the tree's store of tried values.</param>
/// <param name="read">Reads what the node has.</param>
/// <param name="write">Calls the setter.</param>
internal sealed class StylePart<T>(StyleSlot slot, Func<UiTree, NodeHandle, T> read, Action<UiTree, NodeHandle, T> write)
{
    /// <summary>
    /// Gets its place in the tree's store.
    /// </summary>
    public StyleSlot Slot => slot;

    /// <summary>
    /// Returns what the app wrote last.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <returns>The value.</returns>
    public T AppValueOf(UiTree tree, NodeHandle node) => tree.Tried.Find<T>(node, slot) is { } kept ? kept.App : read(tree, node);

    /// <summary>
    /// Writes a value as the app does: the tried ones are laid over it.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <param name="value">The value.</param>
    public void Write(UiTree tree, NodeHandle node, T value) => write(tree, node, value);
}
