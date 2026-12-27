namespace XylemUI;

/// <summary>
/// What a tree tells the developer tools while they try values on its parts, so that a part that is made again takes its values (design
/// §12.6, "部品が作り直された時"). The tree calls it while <see cref="TriedStyles.IsActive"/>.
/// </summary>
internal interface IPartWatcher
{
    /// <summary>
    /// Nodes hang from a root of the tree now, where they did not before or were elsewhere.
    /// </summary>
    /// <param name="top">The node over them all.</param>
    void Attached(NodeHandle top);

    /// <summary>
    /// Nodes are about to be taken out from where they are; they may come back, or be freed.
    /// </summary>
    /// <param name="top">The node over them all.</param>
    void Leaving(NodeHandle top);

    /// <summary>
    /// The items of a list have changed.
    /// </summary>
    /// <param name="list">The node that has the rows.</param>
    /// <param name="has">Returns whether an item has a key.</param>
    void ItemsChanged(NodeHandle list, Func<object, bool> has);

    /// <summary>
    /// A hot reload is about to put a new root in the place of the window's.
    /// </summary>
    void Rebuilding();

    /// <summary>
    /// The new root was laid out, with the rows of its lists.
    /// </summary>
    void Rebuilt();
}
