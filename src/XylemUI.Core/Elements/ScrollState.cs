using System.Numerics;

namespace XylemUI;

/// <summary>
/// The scroll position of a scroll container, which the app and the wheel both write (design §3.4.1, "The scroll container"), and
/// the range the last layout gave it. Flutter's <c>ScrollController</c> and GPUI's <c>ScrollHandle</c> hold the same.
/// </summary>
/// <remarks>
/// It belongs to the UI thread, as signals do. It is attached to one node at a time (<see cref="ElementExtensions.ScrollState"/>);
/// <see cref="MaxOffset"/> and <see cref="Viewport"/> are written after each layout of the node, before it is drawn, and when the
/// state is attached to a node already laid out.
/// </remarks>
public sealed class ScrollState : IScrollable
{
    private readonly Signal<Vector2> _offset = Signal.Create(Vector2.Zero);
    private readonly Signal<Vector2> _maxOffset = Signal.Create(Vector2.Zero);
    private readonly Signal<Size> _viewport = Signal.Create(default(Size));
    private bool _hasRange;

    // Whether a position was given since the state has no range (MoveTo), also one it had already.
    private bool _placed;

    /// <summary>
    /// Gets the scroll position, in logical pixels: how far the content is moved up and to the left, from 0 to
    /// <see cref="MaxOffset"/>.
    /// </summary>
    public IReadOnlySignal<Vector2> Offset => _offset;

    /// <summary>
    /// Gets the largest scroll position on each axis: the reachable end of the content less the viewport, and at least 0.
    /// </summary>
    public IReadOnlySignal<Vector2> MaxOffset => _maxOffset;

    /// <summary>
    /// Gets the size of the part that shows the content: the padding box less the scrollbars' room, in logical pixels.
    /// </summary>
    public IReadOnlySignal<Size> Viewport => _viewport;

    /// <summary>
    /// Gets or sets where a virtualized list's last layout put its rows across, from the start of the viewport: the box's left
    /// padding. The layout writes it; the columns of the rows publish it after the layout pass (<see cref="VirtualColumns"/>).
    /// </summary>
    internal float RowsStartX { get; set; }

    /// <summary>
    /// Gets how many moves by index a virtualized list in the container made (<see cref="VirtualListState.ScrollToIndex"/>): a
    /// fling or a snapping spring that started before the last of them stops at its next frame, as Flutter's <c>jumpTo</c> ends the
    /// running activity (<c>scroll_position_with_single_context.dart</c> lines 197 to 206), so that a key or a button that moves by
    /// index is not pulled back.
    /// </summary>
    internal uint IndexMoves { get; private set; }

    /// <summary>
    /// Counts a move by index (<see cref="IndexMoves"/>).
    /// </summary>
    internal void NoteIndexMove() => IndexMoves++;

    /// <summary>
    /// Occurs after an input or the app moved the position, with what moved it (design §13.1, "The scroll group"); a scroll bar that
    /// hides shows itself on it. It is not raised when the position did not change, nor when a layout kept the position in a range
    /// that shrank. Raising it allocates nothing.
    /// </summary>
    public event Action<ScrollSource>? Scrolled;

    /// <summary>
    /// Gets the tree of the node it is attached to; <see langword="null"/> while it is not attached.
    /// </summary>
    internal UiTree? Tree { get; private set; }

    /// <summary>
    /// Gets the node it is attached to.
    /// </summary>
    internal NodeHandle Node { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a layout wrote the state's range since it was attached.
    /// </summary>
    internal bool HasRange => _hasRange;

    /// <summary>
    /// Gets the scroll position without reading it as a signal, for the layout and the draw stage.
    /// </summary>
    internal Vector2 OffsetValue => _offset.Peek();

    /// <summary>
    /// Gets the largest scroll position without reading it as a signal.
    /// </summary>
    internal Vector2 MaxOffsetValue => _maxOffset.Peek();

    /// <summary>
    /// Gets the viewport without reading it as a signal.
    /// </summary>
    internal Size ViewportValue => _viewport.Peek();

    /// <summary>
    /// Scrolls to a position, kept between 0 and <see cref="MaxOffset"/>. The node is drawn again at the next frame, with no
    /// layout (<see cref="ChangeKind.TransformProp"/>). Before the state has a range (it is not attached, or its node was not laid
    /// out yet), the position is only kept at 0 or more, and the first range keeps it in itself: an app can set where a list
    /// starts in its root function (GPUI's <c>ScrollHandle</c> keeps the offset until the next prepaint). A position that changes
    /// drops a pending reveal of a focused node inside the container: the later scroll wins (design §7, "Bring into view").
    /// </summary>
    /// <param name="offset">The position, in logical pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a number.</exception>
    [UiThreadOnly]
    public void ScrollTo(Vector2 offset) => MoveTo(offset, ScrollSource.App);

    /// <inheritdoc/>
    [UiThreadOnly]
    void IScrollable.ScrollTo(Vector2 offset, ScrollSource source) => MoveTo(offset, source);

    /// <summary>
    /// Scrolls to a position as <see cref="ScrollTo"/> does, telling <see cref="Scrolled"/> what moved it: a scroll bar
    /// of the Primitives writes <see cref="ScrollSource.ScrollBar"/> through <see cref="IScrollable.ScrollTo"/>.
    /// </summary>
    /// <param name="offset">The position, in logical pixels.</param>
    /// <param name="source">What moved it.</param>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a number.</exception>
    [UiThreadOnly]
    internal void MoveTo(Vector2 offset, ScrollSource source)
    {
        if (float.IsNaN(offset.X) || float.IsNaN(offset.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "The scroll position's coordinates are numbers.");
        }

        _placed = !_hasRange;
        Vector2 max = _hasRange ? _maxOffset.Peek() : new Vector2(float.PositiveInfinity);
        if (SetOffset(Vector2.Clamp(offset, Vector2.Zero, max), source))
        {
            YieldReveal();
        }
    }

    /// <summary>
    /// Finds where a scroll bar's arrow or track step takes a snapping container: the next border in the step's direction on each
    /// axis it moves on (design §3.4.1, "スナップ", question 56). The bar writes the position itself, so that an annotated bar can
    /// still refuse it.
    /// </summary>
    /// <param name="delta">The step.</param>
    /// <param name="target">The position, when the container snaps.</param>
    /// <returns><see langword="true"/> when the container snaps; <see langword="false"/> for one that does not, which the caller
    /// moves by the step itself.</returns>
    [UiThreadOnly]
    internal bool TrySnapStep(Vector2 delta, out Vector2 target)
    {
        if (Tree?.SnapOf(Node) is not { } snap)
        {
            target = default;
            return false;
        }

        target = snap.Step(_offset.Peek(), delta, _maxOffset.Peek(), _viewport.Peek(), SnapPoints.SlackFor(Tree.Scale));
        return true;
    }

    /// <summary>
    /// Finds the nearer border on an axis of a snapping container, where a scroll bar goes when its thumb is released (design
    /// §3.4.1, "スナップ", question 56). The bar writes the position itself, so that an annotated bar can still refuse it.
    /// </summary>
    /// <param name="vertical">Whether the axis is the vertical one.</param>
    /// <param name="target">The position, when the container snaps.</param>
    /// <returns><see langword="true"/> when the container snaps; otherwise <see langword="false"/>.</returns>
    [UiThreadOnly]
    internal bool TrySnapNearest(bool vertical, out Vector2 target)
    {
        if (Tree?.SnapOf(Node) is not { } snap)
        {
            target = default;
            return false;
        }

        target = snap.NearestOf(_offset.Peek(), !vertical, vertical, _maxOffset.Peek(), _viewport.Peek());
        return true;
    }

    /// <summary>
    /// Drops a pending reveal of a node inside the container, which an explicit scroll that moved it overrides (design §7, "Bring into
    /// view").
    /// </summary>
    internal void YieldReveal()
    {
        if (Tree is { } tree && tree.Nodes.IsAlive(Node))
        {
            tree.WindowOf(Node).Focus.YieldReveal(Node);
        }
    }

    /// <summary>
    /// Returns whether a position was given before the state's range, also the one it had, and forgets it: a list that starts at its
    /// end starts there instead (design §3.4, "下にそろえる一覧").
    /// </summary>
    /// <returns><see langword="true"/> when one was given since the last call.</returns>
    internal bool TakePlaced()
    {
        bool placed = _placed;
        _placed = false;
        return placed;
    }

    /// <summary>
    /// Attaches the state to a node; a state attached to another node is moved to this one.
    /// </summary>
    /// <param name="tree">The node's tree.</param>
    /// <param name="node">The node.</param>
    internal void Attach(UiTree tree, NodeHandle node)
    {
        Tree = tree;
        Node = node;
        _hasRange = false;
    }

    /// <summary>
    /// Detaches the state from its node.
    /// </summary>
    internal void Detach()
    {
        Tree = null;
        Node = default;

        // Not attached, it has no range: a position is only kept at 0 or more until the next node's range (ScrollTo).
        _hasRange = false;
    }

    /// <summary>
    /// Writes the position an input or the app moved it to, marks the node to be drawn again when it changed, and then raises
    /// <see cref="Scrolled"/>.
    /// </summary>
    /// <param name="offset">The position, already kept in the range.</param>
    /// <param name="source">What moved it.</param>
    /// <returns><see langword="true"/> when the position changed.</returns>
    internal bool SetOffset(Vector2 offset, ScrollSource source)
    {
        Vector2 before = _offset.Peek();
        if (!SetOffset(offset))
        {
            return false;
        }

        Tree?.VirtualHostOf(Node)?.ScrollMoved(before, offset);
        Scrolled?.Invoke(source);
        return true;
    }

    /// <summary>
    /// Writes the position, and marks the node to be drawn again when it changed; a layout's correction, which raises nothing.
    /// </summary>
    /// <param name="offset">The position, already kept in the range.</param>
    /// <returns><see langword="true"/> when the position changed.</returns>
    internal bool SetOffset(Vector2 offset)
    {
        if (offset == _offset.Peek())
        {
            return false;
        }

        ChangeLog? log = DevToolsSupport.IsSupported ? ChangeLog.Current : null;
        ChangeSource before = log?.Enter(ChangeSource.Scroll) ?? ChangeSource.None;
        try
        {
            _offset.Set(offset);
        }
        finally
        {
            log?.Leave(before);
        }

        if (Tree is { } tree && tree.Nodes.IsAlive(Node))
        {
            before = log?.Enter(ChangeSource.Scroll) ?? ChangeSource.None;
            Invalidation.Invalidate(tree, Node, ChangeKind.TransformProp);
            log?.Leave(before);

            // The position is the offset the container's node of the accessibility tree gives its children (design §4.4.1).
            tree.MarkAccessibilitySelf(Node);
        }

        return true;
    }

    /// <summary>
    /// Writes the range a layout gave the node, and keeps the position in it (a content that shrank brings the position back).
    /// </summary>
    /// <param name="maxOffset">The largest position.</param>
    /// <param name="viewport">The viewport.</param>
    internal void Publish(Vector2 maxOffset, Size viewport)
    {
        _hasRange = true;
        _placed = false;
        _maxOffset.Set(maxOffset);
        _viewport.Set(viewport);
        _ = SetOffset(Vector2.Clamp(_offset.Peek(), Vector2.Zero, maxOffset));
    }
}
