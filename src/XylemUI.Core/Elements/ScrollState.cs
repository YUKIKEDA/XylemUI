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
    private readonly Signal<float> _zoom = Signal.Create(1f);
    private bool _hasRange;

    // A ZoomTo before the box's first layout, which has no viewport and no range yet: the factor is set, and the position is found
    // at the first range, from the factor before and the center (the middle of the viewport when null).
    private bool _zoomOwed;
    private float _zoomOwedFrom = 1;
    private Vector2? _zoomOwedCenter;

    // The largest position the last layout gave at a factor of 1, and the content's size at 1 (that plus the viewport): the range
    // of another factor is found from them with no layout (design §7, "Gestures", the box's zoom).
    private Vector2 _layoutMax;
    private Vector2 _extent;

    // Whether a position was given since the state has no range (MoveTo), also one it had already.
    private bool _placed;

    // Whether the content of the last range starts at its right end (StartLeaf).
    private bool _startsAtRight;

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
    /// Gets the zoom factor of the content: 1 in a box without <see cref="ElementExtensions.Zoom"/>, otherwise from its minimum to
    /// its maximum (design §7, "Gestures"). The position and the range are in logical pixels of the zoomed content.
    /// </summary>
    public IReadOnlySignal<float> ZoomFactor => _zoom;

    /// <summary>
    /// Gets the zoom factor (<see cref="ZoomFactor"/>) without reading the signal.
    /// </summary>
    internal float ZoomValue => _zoom.Peek();

    /// <summary>
    /// Gets how far the zoomed content is moved right and down from the start of the viewport on each axis: half the room left when
    /// the zoomed content is smaller than the viewport (the middle, decision 18), else 0. The room is the viewport, or the content
    /// at a factor of 1 when that is smaller.
    /// </summary>
    internal Vector2 ZoomShift
    {
        get
        {
            float zoom = _zoom.Peek();
            if (zoom >= 1)
            {
                return Vector2.Zero;
            }

            // A content smaller than the viewport at 1 shrinks toward the middle of its own room, so that the factor 1 puts it where
            // the layout did.
            Size viewport = _viewport.Peek();
            Vector2 room = Vector2.Min(new Vector2(viewport.Width, viewport.Height), _extent);
            return Vector2.Max(Vector2.Zero, (room - (_extent * zoom)) * 0.5f);
        }
    }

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
    /// Gets or sets the text leaf whose text the container shows on one line, or none. While that line is read from right to left, a
    /// layout keeps how far the position is from the right end, where the text starts, as it keeps the position from the left end for
    /// any other content (design §4.9, "The start of a line longer than the field").
    /// </summary>
    internal NodeHandle StartLeaf { get; set; }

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
    /// Zooms the content to a factor at once, with no animation (decision 19), kept from the box's minimum to its maximum, so that
    /// the point of the content under <paramref name="center"/> stays under it; the position is kept in the new range.
    /// <see cref="Scrolled"/> tells <see cref="ScrollSource.App"/> when the position changed. Before the box's first layout, the
    /// factor changes at once, and the position is found when the layout gives the viewport. A box without
    /// <see cref="ElementExtensions.Zoom"/>, or a state not attached, keeps the factor 1.
    /// </summary>
    /// <param name="factor">The factor, a finite number above 0.</param>
    /// <param name="center">The point that stays, in logical pixels from the start of the viewport; <see langword="null"/> for the
    /// middle of the viewport.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not a finite number above 0, or a coordinate of
    /// <paramref name="center"/> is not a number.</exception>
    [UiThreadOnly]
    public void ZoomTo(float factor, Vector2? center = null)
    {
        if (!(float.IsFinite(factor) && factor > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "The factor is a finite number above 0.");
        }

        if (center is { } point && (float.IsNaN(point.X) || float.IsNaN(point.Y)))
        {
            throw new ArgumentOutOfRangeException(nameof(center), point, "The center's coordinates are numbers.");
        }

        if (!_hasRange && Tree is { } tree && tree.ZoomRangeOf(Node) is { } range)
        {
            if (!_zoomOwed)
            {
                _zoomOwed = true;
                _zoomOwedFrom = _zoom.Peek();
            }

            _zoomOwedCenter = center;
            _zoom.Set(Math.Clamp(factor, range.Minimum, range.Maximum));
            Invalidation.Invalidate(tree, Node, ChangeKind.TransformProp);
            return;
        }

        Size viewport = _viewport.Peek();
        ZoomAt(factor, center ?? new Vector2(viewport.Width * 0.5f, viewport.Height * 0.5f), ScrollSource.App);
    }

    /// <summary>
    /// Zooms the content to a factor kept in the box's range, so that the content's point under <paramref name="center"/> stays
    /// under it, the input's way to <see cref="ZoomTo"/>.
    /// </summary>
    /// <param name="factor">The factor.</param>
    /// <param name="center">The point that stays, in logical pixels from the start of the viewport.</param>
    /// <param name="source">What moved it.</param>
    /// <returns><see langword="true"/> when the factor or the position changed.</returns>
    internal bool ZoomAt(float factor, Vector2 center, ScrollSource source) => ZoomKeeping(factor, ContentPointAt(center), center, source);

    /// <summary>
    /// Returns the point of the content, at a factor of 1 from the start of the content, that the viewport shows at a point.
    /// </summary>
    /// <param name="center">The point, in logical pixels from the start of the viewport.</param>
    /// <returns>The point of the content.</returns>
    internal Vector2 ContentPointAt(Vector2 center) => (center + _offset.Peek() - ZoomShift) / _zoom.Peek();

    /// <summary>
    /// Zooms the content to a factor kept in the box's range, and puts a point of the content under a point of the viewport, as far
    /// as the new range lets it: a pinch's step, whose center moves (decision 12).
    /// </summary>
    /// <param name="factor">The factor.</param>
    /// <param name="point">The point of the content (<see cref="ContentPointAt"/>).</param>
    /// <param name="center">Where it goes, in logical pixels from the start of the viewport.</param>
    /// <param name="source">What moved it.</param>
    /// <returns><see langword="true"/> when the factor or the position changed.</returns>
    internal bool ZoomKeeping(float factor, Vector2 point, Vector2 center, ScrollSource source)
    {
        if (Tree is not { } tree || tree.ZoomRangeOf(Node) is not { } range)
        {
            return false;
        }

        float before = _zoom.Peek();
        float after = Math.Clamp(factor, range.Minimum, range.Maximum);
        if (after != before)
        {
            _zoom.Set(after);
            PublishZoomedRange(_offset.Peek());
            Invalidation.Invalidate(tree, Node, ChangeKind.TransformProp);
            tree.MarkAccessibilitySelf(Node);
        }

        Vector2 offset = Vector2.Clamp((point * after) + ZoomShift - center, Vector2.Zero, _maxOffset.Peek());
        bool moved = SetOffset(offset, source);
        if (moved)
        {
            YieldReveal();
        }

        return moved || after != before;
    }

    /// <summary>
    /// Keeps the factor in a range the box was given (<see cref="ElementExtensions.Zoom"/>), with the position kept in the new
    /// range: the factor 1 kept in the range, for a new range.
    /// </summary>
    /// <param name="minimum">The smallest factor.</param>
    /// <param name="maximum">The largest factor.</param>
    internal void KeepZoomIn(float minimum, float maximum)
    {
        float zoom = Math.Clamp(_zoom.Peek(), minimum, maximum);
        if (zoom != _zoom.Peek())
        {
            _zoom.Set(zoom);
            if (_hasRange)
            {
                PublishZoomedRange(_offset.Peek());
            }
        }
    }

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

        target = snap.Step(_offset.Peek(), delta, _maxOffset.Peek(), _viewport.Peek(), SnapPoints.SlackFor(Tree.WindowOfPart(Node).Scale));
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
        _zoomOwed = false;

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
    /// Gets how far layouts moved the position to keep what shows in place (<see cref="Correct"/>), added up: a fling that runs goes on
    /// from there.
    /// </summary>
    internal Vector2 Corrected { get; private set; }

    /// <summary>
    /// Writes the position as <see cref="SetOffset(Vector2)"/> does, for a layout that keeps what shows in place while the lengths of
    /// the rows before it change.
    /// </summary>
    /// <param name="offset">The position.</param>
    /// <returns><see langword="true"/> when the position changed.</returns>
    internal bool Correct(Vector2 offset)
    {
        Corrected += offset - _offset.Peek();
        return SetOffset(offset);
    }

    /// <summary>
    /// Writes the range a layout gave the node, and keeps the position in it (a content that shrank brings the position back).
    /// </summary>
    /// <param name="maxOffset">The largest position.</param>
    /// <param name="viewport">The viewport.</param>
    /// <param name="extent">The size of the content at a factor of 1, from the start of the viewport to the end of its overflow;
    /// for a box that zooms only, the largest position plus the viewport for another.</param>
    /// <param name="startsAtRight">Whether the content starts at its right end (<see cref="StartLeaf"/>).</param>
    internal void Publish(Vector2 maxOffset, Size viewport, Vector2 extent, bool startsAtRight = false)
    {
        Vector2 offset = _offset.Peek();
        float before = _maxOffset.Peek().X;
        if (startsAtRight != _startsAtRight || (startsAtRight && maxOffset.X != before))
        {
            // The distance from the start stays: 0 before the first range, so that the start shows first.
            float read = _startsAtRight ? before - offset.X : offset.X;
            offset.X = startsAtRight ? maxOffset.X - read : read;
            _startsAtRight = startsAtRight;
        }

        _hasRange = true;
        _layoutMax = maxOffset;
        _extent = extent;
        _placed = false;
        _viewport.Set(viewport);
        if (!_zoomOwed)
        {
            PublishZoomedRange(offset);
            return;
        }

        // The point of the content under the center at the factor before, with the position the app set before the layout, which
        // the factor now keeps there.
        _zoomOwed = false;
        Vector2 center = _zoomOwedCenter ?? new Vector2(viewport.Width * 0.5f, viewport.Height * 0.5f);
        Vector2 point = (center + _offset.Peek()) / _zoomOwedFrom;
        PublishZoomedRange(offset);
        _ = ZoomKeeping(_zoom.Peek(), point, center, ScrollSource.App);
    }

    // Writes the range of the zoomed content, the content's size times the factor less the viewport and at least 0 (at 1, the
    // layout's range), and keeps a position in it.
    private void PublishZoomedRange(Vector2 offset)
    {
        Size viewport = _viewport.Peek();
        float zoom = _zoom.Peek();
        Vector2 maxOffset = zoom == 1 ? _layoutMax : Vector2.Max(Vector2.Zero, (_extent * zoom) - new Vector2(viewport.Width, viewport.Height));
        _maxOffset.Set(maxOffset);
        _ = SetOffset(Vector2.Clamp(offset, Vector2.Zero, maxOffset));
    }
}
