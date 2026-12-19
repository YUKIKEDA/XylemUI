namespace XylemUI;

/// <summary>
/// What the layout of a box that hides the children that do not fit (<see cref="ElementExtensions.OverflowItems"/>) tells the app:
/// how many children it hid (design §13.1, "The overflow").
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as signals do. It is attached to one box at a time; <see cref="HiddenCount"/> is written after each
/// layout of the box that changed it, before the box is drawn, in the batch that writes the other values the layout gives (design
/// §3.4.1).
/// </remarks>
public sealed class OverflowState
{
    private readonly Signal<int> _hiddenCount = Signal.Create(0);

    /// <summary>
    /// Gets the number of children the last layout hid, the button and the separators not counted: 0 while every item fits. With no
    /// <see cref="ElementExtensions.OverflowPriority"/> set, the hidden children are the last ones of the box for
    /// <see cref="OverflowFrom.End"/> and the first ones for <see cref="OverflowFrom.Start"/>, in their order, leaving out the children
    /// kept with <see cref="ElementExtensions.OverflowKeep"/>; with priorities, they need not follow each other, and an
    /// <see cref="OverflowItemState"/> on each item tells which it is.
    /// </summary>
    public IReadOnlySignal<int> HiddenCount => _hiddenCount;

    /// <summary>
    /// Gets the tree of the box it is attached to; <see langword="null"/> while it is not attached.
    /// </summary>
    internal UiTree? Tree { get; private set; }

    /// <summary>
    /// Gets the box it is attached to.
    /// </summary>
    internal NodeHandle Node { get; private set; }

    /// <summary>
    /// Gets the end the box hides its children from.
    /// </summary>
    internal OverflowFrom From { get; private set; }

    /// <summary>
    /// Gets the number of hidden children last written, without reading it as a signal.
    /// </summary>
    internal int HiddenCountValue => _hiddenCount.Peek();

    /// <summary>
    /// Gets or sets the number of children the last layout hid, which <see cref="Publish"/> writes to <see cref="HiddenCount"/>.
    /// </summary>
    internal int LaidOutCount { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the last layout hid or showed a child: the focus and the order of Tab are looked at
    /// again when the count is written.
    /// </summary>
    internal bool ChildrenChanged { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the box is in the tree's list of boxes to write after the layout pass.
    /// </summary>
    internal bool Queued { get; set; }

    /// <summary>
    /// Attaches the state to a box.
    /// </summary>
    /// <param name="tree">The box's tree.</param>
    /// <param name="node">The box.</param>
    /// <param name="from">The end the box hides its children from.</param>
    internal void Attach(UiTree tree, NodeHandle node, OverflowFrom from)
    {
        Tree = tree;
        Node = node;
        From = from;
    }

    /// <summary>
    /// Detaches the state from its box.
    /// </summary>
    internal void Detach()
    {
        Tree = null;
        Node = default;
        Queued = false;
        ChildrenChanged = false;
    }

    /// <summary>
    /// Writes the count the last layout gave the box; an equal count changes nothing.
    /// </summary>
    internal void Publish() => _hiddenCount.Set(LaidOutCount);
}
