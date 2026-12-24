namespace XylemUI.Primitives;

/// <summary>
/// An action of a tree (design §13.1, "The list and data group", "Keys"; §7, "The default keys and actions"): the base type of the
/// part's actions, so that the part has one handler for them all. The tree whose row has the focus handles them; the list's actions
/// (<see cref="ListActions"/>) move and select among its rows.
/// </summary>
public abstract class TreeAction : IAction
{
    /// <inheritdoc/>
    static void IAction.RegisterGroup() => PrimitiveGroups.Tree();

    /// <summary>
    /// Initializes a new instance of the <see cref="TreeAction"/> class.
    /// </summary>
    private protected TreeAction() { }

    /// <summary>
    /// Gets what the part does.
    /// </summary>
    internal abstract TreeStep Step { get; }
}

/// <summary>
/// What a <see cref="TreeAction"/> does.
/// </summary>
internal enum TreeStep
{
    /// <summary>Opens the focused node, or moves to its first child when it is open.</summary>
    Expand,

    /// <summary>Closes the focused node, or moves to its parent when it is closed.</summary>
    Collapse,

    /// <summary>Opens the focused node's siblings.</summary>
    ExpandSiblings,

    /// <summary>Opens the focused node and every node below it.</summary>
    ExpandSubtree,

    /// <summary>Closes every node.</summary>
    CollapseAll,
}

/// <summary>
/// The actions of a tree (design §13.1, "The list and data group", "Keys"; §7, "The default keys and actions"), from the focused row.
/// </summary>
public static class TreeActions
{
    /// <summary>
    /// Opens the focused node when it is closed and has children, and moves to its first child, as the down arrow does, when it is
    /// open; the default of the right arrow.
    /// </summary>
    [Action("tree::Expand")]
    public sealed class Expand : TreeAction
    {
        /// <inheritdoc/>
        internal override TreeStep Step => TreeStep.Expand;
    }

    /// <summary>
    /// Closes the focused node when it is open, and else moves to its parent, as the up arrow does; the default of the left arrow.
    /// </summary>
    [Action("tree::Collapse")]
    public sealed class Collapse : TreeAction
    {
        /// <inheritdoc/>
        internal override TreeStep Step => TreeStep.Collapse;
    }

    /// <summary>
    /// Opens every node at the focused node's level under the same parent that has children; the default of <c>*</c>, typed with or
    /// without Shift, the number pad's included.
    /// </summary>
    [Action("tree::ExpandSiblings")]
    public sealed class ExpandSiblings : TreeAction
    {
        /// <inheritdoc/>
        internal override TreeStep Step => TreeStep.ExpandSiblings;
    }

    /// <summary>
    /// Opens the focused node and every node below it that the tree reads on the way, each node's children as they are when it is
    /// opened; no key has it by default.
    /// </summary>
    [Action("tree::ExpandSubtree")]
    public sealed class ExpandSubtree : TreeAction
    {
        /// <inheritdoc/>
        internal override TreeStep Step => TreeStep.ExpandSubtree;
    }

    /// <summary>
    /// Closes every node of the tree; no key has it by default.
    /// </summary>
    [Action("tree::CollapseAll")]
    public sealed class CollapseAll : TreeAction
    {
        /// <inheritdoc/>
        internal override TreeStep Step => TreeStep.CollapseAll;
    }
}
