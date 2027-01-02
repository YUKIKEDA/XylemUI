using System.Numerics;

namespace XylemUI;

/// <content>
/// A list whose box is as long as its rows (design §3.4, "長さの限りが無い場所の一覧", Issue #2400): it makes the rows that show through the
/// boxes around it, and the container around it scrolls in place of its own box.
/// </content>
internal sealed partial class VirtualBlock<T, TKey>
{
    // The part of the list that shows, in the positions of its rows: both can be outside the list.
    private float _shownStart;
    private float _shownEnd;

    // The length of the box when this pass's hold began, and the container's position after the last frame.
    private float _lengthAtHold;
    private float _offsetBefore;
    private bool _hasOffsetBefore;

    // The length the rows not measured take: the option's, or the mean of the measured ones as it was when the list's start went out of
    // view; null for the mean as it is now. A mean that went on changing would move every row not measured before those that show, by
    // hundreds of pixels in a list next to the one that holds.
    private float? _estimated;

    /// <inheritdoc/>
    public bool Unlimited { get; private set; }

    /// <inheritdoc/>
    public bool IsHolding { get; private set; }

    /// <inheritdoc/>
    public void NoteLength(bool asLongAsRows)
    {
        // Rows that fill the viewport have no length of their own to show a part of.
        asLongAsRows &= !_options.FillsViewport;
        if (asLongAsRows == Unlimited)
        {
            return;
        }

        Unlimited = asLongAsRows;
        _tree.HasUnlimitedLists |= asLongAsRows;
        IsHolding = false;
        _hasOffsetBefore = false;
        KeepMean(false);

        // The position counts from the other viewport now.
        _lastOffset = float.NaN;
    }

    /// <inheritdoc/>
    public HoldKind BeginHold(float offset, bool pageAtEnd)
    {
        IsHolding = true;
        _lengthAtHold = BoxLength;
        ReadShown();
        float rows = RowsLength;
        bool above = _shownStart >= rows && rows > 0;
        float at = Math.Clamp(_shownStart, 0, rows);
        KeepMean(EstimateKnown && at > 0);
        if (!EstimateKnown)
        {
            _anchor = 0;
            _shift = 0;
            SetAnchorKey();
        }
        else if (at == 0 || float.IsNaN(_lastOffset) || Math.Abs(at - _lastOffset) > 0.05f)
        {
            PlaceAt(at);
            _lastOffset = at;
        }

        if (float.IsNaN(_lastOffset))
        {
            _lastOffset = at;
        }

        _toEnd = false;
        if (_options.FollowEnd)
        {
            FollowShown(offset, pageAtEnd);
        }

        if (!_following && PendingShown() is { } target)
        {
            (_anchor, _shift, _lastOffset) = (target, 0, PositionOf(target));
            SetAnchorKey();
            return HoldKind.Target;
        }

        return _following ? HoldKind.FollowedEnd
            : above ? HoldKind.End
            : _shownEnd > 0 ? HoldKind.Row
            : HoldKind.None;
    }

    // The row of a move by index, when the lengths known now put it where it shows: the rows made before it can be so much longer that
    // it would leave the range before it is laid out.
    private int? PendingShown()
    {
        if (!_hasPending || !EstimateKnown)
        {
            return null;
        }

        int index = IndexOfKey(_pendingKey!);
        if (index < 0)
        {
            return null;
        }

        float start = PositionOf(index);
        return start <= _shownEnd && start + LengthOf(index) >= _shownStart ? index : null;
    }

    // Keeps the mean as it is now, if it is not kept yet, or lets it follow the rows measured again.
    private void KeepMean(bool keep)
    {
        if (_tiles is not null)
        {
            _tiles.KeepMean(keep);
        }
        else if (_options.EstimatedExtent is null && _estimated.HasValue != keep)
        {
            _estimated = keep ? Estimate : null;
        }
    }

    // The list follows while its end shows: the least scroll up stops it, and one down that shows the end makes it follow again.
    private void FollowShown(float offset, bool pageAtEnd)
    {
        bool endShows = _shownEnd >= RowsLength + _paddingEnd - EndSlack && _shownStart < Math.Max(RowsLength, EndSlack);
        bool follows =
            !_hasOffsetBefore ? endShows
            : offset < _offsetBefore ? false
            : offset > _offsetBefore ? endShows || (_following && _hasPending)
            : _following || (endShows && pageAtEnd);
        _offsetBefore = offset;
        _hasOffsetBefore = true;
        if (follows != _following)
        {
            SetFollowing(follows);
        }
    }

    /// <inheritdoc/>
    public float HeldStart(HoldKind kind) => kind is HoldKind.Row or HoldKind.Target ? RowsStart + _lastOffset : BoxLength;

    /// <inheritdoc/>
    public float HeldPosition(HoldKind kind) =>
        kind is HoldKind.End or HoldKind.FollowedEnd ? BoxLength : RowsStart + (EstimateKnown ? AnchorOffset() : 0);

    /// <inheritdoc/>
    public float HeldGrowth(HoldKind kind) => kind is HoldKind.Row or HoldKind.Target ? AnchorOffset() - _lastOffset : BoxLength - _lengthAtHold;

    /// <inheritdoc/>
    public void EndHold()
    {
        if (!Unlimited || !_tree.Nodes.IsAlive(_box))
        {
            return;
        }

        IsHolding = false;
        if (!_hasPending || !EstimateKnown)
        {
            return;
        }

        if (_rows.TryGetValue(_pendingKey!, out Row? target) && target.Live)
        {
            _hasPending = false;
            _ = ScrollAround(target.Index, _pendingAlign, byLayout: true);
            return;
        }

        // The range did not let the row show when the move was made: the move again in the range of this layout, whose row the next
        // frame makes.
        ReadShown();
        if (PendingShown() is null)
        {
            int index = IndexOfKey(_pendingKey!);
            _hasPending = index >= 0 && ScrollAround(index, _pendingAlign, byLayout: true);
        }
    }

    // Reads the part of the list that shows now.
    private void ReadShown()
    {
        (float start, float end) = _tree.ShownOf(_box, _horizontal);
        _shownStart = start - RowsStart;
        _shownEnd = Math.Max(start, end) - RowsStart;
    }

    private float BoxLength
    {
        get
        {
            Rect rect = _tree.Nodes.GetRef(_box).Layout.Rect;
            return _horizontal ? rect.Width : rect.Height;
        }
    }

    // Where the first row starts, from the start of the box's border box.
    private float RowsStart
    {
        get
        {
            Edges border = _tree.Nodes.GetRef(_box).Layout.Border;
            return (_horizontal ? border.Left : border.Top) + _paddingStart;
        }
    }

    // Whether a part of the rows shows.
    private bool Shows => _shownEnd > 0 && _shownStart < RowsLength;

    // The length the last layout gave the rows.
    private float RowsLength => Math.Max(0, ViewportLength() - _paddingStart - _paddingEnd);

    // After the ranges are written, and after a scroll with no layout: the rows that show, and the rows that stay at the start.
    private void NoteShown()
    {
        ReadShown();
        float at = Math.Clamp(_shownStart, 0, RowsLength);
        if (EstimateKnown && Math.Abs(at - AnchorOffset()) <= 0.05f)
        {
            // Where the anchor row shows, so that a change of the items before the next frame keeps that row.
            _lastOffset = AnchorOffset();
        }

        if (!Shows)
        {
            _state.SetVisibleRange(default);
        }
        else
        {
            WriteVisibleRange(at, Math.Min(_shownEnd, RowsLength));
        }

        if (_options.StickyParent is not null)
        {
            PlaceSticky(at);
        }

        // A move of this frame that the layout did not know, as the one to a row by its index, can show rows not made.
        IndexRange shown = _state.ShownRange;
        if (_count > 0 && shown.Count > 0 && (shown.Start < _first || shown.End - 1 > _last))
        {
            _changed = true;
            Invalidation.MarkMaterialized(_tree, _box);
        }

        NodeHandle scroller = _options.FollowEnd ? _tree.ScrollerOf(_box, _horizontal) : default;
        if (!scroller.IsNone)
        {
            _offsetBefore = OffsetOnAxis(_tree.ScrollStateOf(scroller)?.OffsetValue ?? default);
            _hasOffsetBefore = true;
        }
    }

    // Scrolls the container around the list so that a row shows as an alignment says; the container's own range keeps the position.
    // Returns whether the container moved.
    private bool ScrollAround(int index, ScrollAlign align, bool byLayout)
    {
        NodeHandle scroller = _tree.ScrollerOf(_box, _horizontal);
        if (scroller.IsNone || !EstimateKnown)
        {
            return false;
        }

        (float start, float view) = _tree.ViewFrom(scroller, _box, _horizontal);
        start -= RowsStart;
        if (TargetOf(index, align, start, view) is not { } target)
        {
            return false;
        }

        ScrollState state = _tree.ScrollStateFor(scroller);

        // The rows added since the last layout make the container's range longer.
        float range = OffsetOnAxis(_tree.ScrollRangeOf(scroller)) + Math.Max(0, ScrollableEnd() - ViewportLength());
        float offset = Math.Clamp(OffsetOnAxis(state.OffsetValue) + target - start, 0, range);
        Vector2 next = _horizontal ? state.OffsetValue with { X = offset } : state.OffsetValue with { Y = offset };
        return byLayout ? state.Correct(next) : state.SetOffset(next, ScrollSource.App);
    }

    // A move of the container by index, the app's or a key's: it ends a fling of the container and drops a reveal inside it, as a
    // move of the list's own position does.
    private void MoveAround(int index, ScrollAlign align)
    {
        NodeHandle scroller = _tree.ScrollerOf(_box, _horizontal);
        if (scroller.IsNone)
        {
            _hasPending = false;
            return;
        }

        ScrollState state = _tree.ScrollStateFor(scroller);
        state.NoteIndexMove();
        if (ScrollAround(index, align, byLayout: false))
        {
            state.YieldReveal();
        }
    }
}
