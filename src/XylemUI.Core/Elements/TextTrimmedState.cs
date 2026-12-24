namespace XylemUI;

/// <summary>
/// Whether a text node of a node's subtree was trimmed by the last layout (design §4.13, "Whether it was trimmed"), as a signal: a
/// part reads it to show the whole text in a tooltip, which is not shown on its own. It is not for what the layout can decide in its
/// own pass: the value is written after the layout, and a tree that an effect changes from it is laid out again in the same frame.
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as signals do. It is attached to one node at a time (<see cref="ElementExtensions.TextTrimmed"/>),
/// and it can be made before the node. <see cref="IsTrimmed"/> is written after a layout pass that changed what it reads, in the
/// batch that writes the scroll ranges, and when the state is attached to a node already laid out. A node that is not laid out (a
/// node in a hidden subtree) writes nothing, and a state detached from its node keeps its last value, as a
/// <see cref="LayoutSizeState"/> does.
/// </remarks>
public sealed class TextTrimmedState
{
    private readonly Signal<bool> _trimmed = Signal.Create(false);

    /// <summary>
    /// Gets a value indicating whether a text node of the subtree of the node the state is attached to was trimmed: a node hidden by
    /// <c>Hidden</c> and the nodes below it do not count. It is <see langword="false"/> until the node is first laid out, and a value
    /// equal to the last one is not written.
    /// </summary>
    public IReadOnlySignal<bool> IsTrimmed => _trimmed;

    /// <summary>
    /// Gets the tree of the node it is attached to; <see langword="null"/> while it is not attached.
    /// </summary>
    internal UiTree? Tree { get; private set; }

    /// <summary>
    /// Gets the node it is attached to.
    /// </summary>
    internal NodeHandle Node { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the state is still to be written: its node was not laid out when it had to be.
    /// </summary>
    internal bool Pending { get; set; }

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
    /// Writes whether a text node of the subtree was trimmed; an equal value is not written.
    /// </summary>
    /// <param name="trimmed">The value.</param>
    internal void Publish(bool trimmed) => _trimmed.Set(trimmed);
}
