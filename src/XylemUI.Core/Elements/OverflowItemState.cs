namespace XylemUI;

/// <summary>
/// Whether the layout of a box that hides the children that do not fit (<see cref="ElementExtensions.OverflowItems"/>) hid one of
/// its children (design §13.1, "The menu and toolbar group", "CommandBar"): a part shows the child's entry in its "More" menu while
/// it reads <see langword="true"/>, as WinUI's and Avalonia's command bars read an element's <c>IsInOverflow</c>.
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as signals do. It is attached to one node at a time (<see cref="ElementExtensions.OverflowItem"/>),
/// and it can be made before the node. <see cref="IsHidden"/> is written after each layout of the box that hid or showed the node,
/// in the batch that writes the box's <see cref="OverflowState.HiddenCount"/> (design §3.4.1); when the state is attached; and after
/// the node leaves its box, which shows it again.
/// </remarks>
public sealed class OverflowItemState
{
    private readonly Signal<bool> _isHidden = Signal.Create(false);

    /// <summary>
    /// Gets a value indicating whether the last layout of the box above the node hid it because it did not fit. A value equal to
    /// the last one is not written, so an effect that reads it runs only when it changes.
    /// </summary>
    public IReadOnlySignal<bool> IsHidden => _isHidden;

    /// <summary>
    /// Gets the tree of the node it is attached to; <see langword="null"/> while it is not attached.
    /// </summary>
    internal UiTree? Tree { get; private set; }

    /// <summary>
    /// Gets the node it is attached to.
    /// </summary>
    internal NodeHandle Node { get; private set; }

    /// <summary>
    /// Attaches the state to a node.
    /// </summary>
    /// <param name="tree">The node's tree.</param>
    /// <param name="node">The node.</param>
    internal void Attach(UiTree tree, NodeHandle node)
    {
        Tree = tree;
        Node = node;
    }

    /// <summary>
    /// Detaches the state from its node. The value stays the last one written.
    /// </summary>
    internal void Detach()
    {
        Tree = null;
        Node = default;
    }

    /// <summary>
    /// Writes whether the node is hidden; an equal value is not written.
    /// </summary>
    /// <param name="hidden">Whether the node is hidden.</param>
    internal void Publish(bool hidden) => _isHidden.Set(hidden);
}
