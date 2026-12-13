namespace XylemUI;

/// <summary>
/// The size the last layout gave a node, as a signal (design §3.4.1, "layout が出す値を Signal に書く時"): a part reads it to change
/// the shape of its tree when its own size crosses a threshold, as WinUI's NavigationView reads its <c>SizeChanged</c>. It is not
/// for what the layout can decide in its own pass (how many children fit, where a line wraps): the value is written after the layout,
/// and a tree that an effect changes from it is laid out again in the same frame.
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as signals do. It is attached to one node at a time (<see cref="ElementExtensions.LayoutSize"/>), and
/// it can be made before the node. <see cref="Size"/> is written after each layout pass that laid the node out, before the frame is
/// drawn, in the batch that writes the scroll ranges; and when the state is attached to a node already laid out. A node that is not
/// laid out (a node in a hidden subtree) writes nothing, so the state keeps the size of its last layout, as a
/// <see cref="ScrollState"/> keeps its range.
/// </remarks>
public sealed class LayoutSizeState
{
    private readonly Signal<Size> _size = Signal.Create(default(Size));

    /// <summary>
    /// Gets the size of the node's border box, in logical pixels: 0 by 0 until the node it is attached to is first laid out. A size
    /// equal to the last one is not written, so an effect that reads it runs only when it changes.
    /// </summary>
    public IReadOnlySignal<Size> Size => _size;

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
    /// Detaches the state from its node. The size stays the last one written.
    /// </summary>
    internal void Detach()
    {
        Tree = null;
        Node = default;
    }

    /// <summary>
    /// Writes the size a layout gave the node; an equal size is not written.
    /// </summary>
    /// <param name="size">The size of the border box.</param>
    internal void Publish(Size size) => _size.Set(size);
}
