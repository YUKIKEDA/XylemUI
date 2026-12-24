using System.Numerics;

namespace XylemUI;

/// <content>
/// A list that keeps to its end (design §3.4, "下にそろえる一覧"): it follows its last row while it is at the end, counts the items that
/// came below while it does not, and starts at its end.
/// </content>
internal sealed partial class VirtualBlock<T, TKey>
{
    // How near the end a move toward it makes the list follow again, in logical pixels (GPUI's list.rs lines 1209 to 1217).
    private const float EndSlack = 1;

    // The keys of the items that came below while the list did not follow, and are still in it; made with the first of them, so that
    // a list without the options has none of these sets.
    private HashSet<TKey>? _below;

    // For a list signal's splices: the keys that came and the keys that went in the batch, and how many items it began with.
    private HashSet<TKey>? _batchCame;
    private HashSet<TKey>? _batchWent;
    private int _countBeforeBatch;

    // Whether the list is at its end and stays there, whatever comes or grows (VirtualOptions.FollowEnd); and whether the next layout
    // puts it there once (ScrollToEnd, and the first layout of a list with BottomAligned).
    private bool _following;
    private bool _toEnd;

    // The item whose row had the focus last, where Tab enters a list with BottomAligned again.
    private TKey? _focusedKey;
    private bool _hasFocusedKey;

    // The content box's length at the last layout.
    private float _content;

    // Whether ScrollToIndex moves the position, which can go to rows no layout has counted in the scroll range yet.
    private bool _movingByIndex;

    // Whether the list needs to know which items came below the last one that stays.
    private bool KnowsEnd => _options.FollowEnd || _options.BottomAligned;

    /// <inheritdoc/>
    public bool EntersAtEnd => _options.BottomAligned;

    /// <inheritdoc/>
    public void NoteFocus(NodeHandle row)
    {
        if (_rowOf.TryGetValue(row, out Row? r))
        {
            (_focusedKey, _hasFocusedKey) = (r.Key, true);
        }
    }

    /// <inheritdoc/>
    public NodeHandle MakeEntryRow(out bool made)
    {
        made = false;
        if (_count == 0 || !Scope.IsAlive(_rowsOwner))
        {
            return default;
        }

        int index = _hasFocusedKey ? IndexOfKey(_focusedKey!) : -1;
        if (index < 0)
        {
            index = _count - 1;
        }

        TKey key = KeyAt(index);
        if (!_rows.TryGetValue(key, out Row? row))
        {
            Make(index);
            made = true;
            row = _rows[key];

            // Not laid out yet, so that a reveal scrolls to it by its index.
            row.Live = false;
            Relink();
            Invalidation.MarkMaterialized(_tree, _box);
        }

        return row.Node;
    }

    private int IndexOfKey(TKey key) =>
        _list is not null ? _list.IndexOf(key)
        : _indexOf.TryGetValue(key, out int index) ? index
        : -1;

    /// <inheritdoc/>
    public void DropRow(NodeHandle row)
    {
        if (_rowOf.TryGetValue(row, out Row? r))
        {
            Drop(_order.IndexOf(r));
            Relink();
        }
    }

    // The space before the first row. The block's own positions leave it out: with any space every row shows, at the offset 0.
    private float Space => _options.BottomAligned ? Math.Max(0, _content - ContentLength()) : 0;

    /// <inheritdoc/>
    public void SetContent(float content) => _content = content;

    /// <inheritdoc/>
    float IVirtualHost.PositionOf(int index) => PositionOf(index) + Space;

    /// <inheritdoc/>
    int IVirtualHost.IndexAt(float position) => IndexAt(Math.Max(0, position - Space));

    /// <inheritdoc/>
    public void ScrollToEnd()
    {
        if (_count == 0)
        {
            return;
        }

        _state.Scroll.NoteIndexMove();
        _hasPending = false;
        PlaceEnd();
        float offset = Math.Max(0, AnchorOffset());
        _ = _state.Scroll.SetOffset(OnAxis(offset), ScrollSource.App);
        _lastOffset = offset;
        SetFollowing(_options.FollowEnd);
        _toEnd = true;
        _changed = true;
        Invalidation.MarkMaterialized(_tree, _box);
    }

    /// <inheritdoc/>
    public void ScrollMoved(Vector2 from, Vector2 to)
    {
        float before = OffsetOnAxis(from);
        float after = OffsetOnAxis(to);
        if (before == after)
        {
            return;
        }

        _toEnd = false;
        if (!_options.FollowEnd)
        {
            return;
        }

        // The least move away from the end stops the list, also by less than the slack: a touchpad's small steps would otherwise never
        // leave the end of a list that grows. A move toward the end follows again within the slack.
        ScrollState scroll = _state.Scroll;
        float end = _movingByIndex || !scroll.HasRange ? EndOffset() : OffsetOnAxis(scroll.MaxOffsetValue);
        SetFollowing(after > before && _tree.Nodes.IsAlive(_box) && _tree.Nodes.GetRef(_box).Layout.WasLaidOut && after >= end - EndSlack);
    }

    // A new list starts at its end, unless the app gave the state a position before (ScrollState.ScrollTo).
    private void Start()
    {
        StartAtEnd();
        if (OffsetOnAxis(_state.Scroll.OffsetValue) != 0)
        {
            _toEnd = false;
            SetFollowing(false);
        }
    }

    // The state of a new list, and of one whose items all changed: at its end.
    private void StartAtEnd()
    {
        _toEnd = _options.BottomAligned;
        _below?.Clear();
        SetFollowing(_options.FollowEnd);
    }

    private void SetFollowing(bool following)
    {
        _following = following;
        if (following)
        {
            _below?.Clear();
        }

        _state.SetEnd(following, _below?.Count ?? 0);
    }

    // The scroll position that shows the end of the last row, with the padding after it: what the range's largest position is after a
    // layout with these lengths.
    private float EndOffset() => Math.Max(0, ScrollableEnd() - ViewportLength());

    private Vector2 OnAxis(float offset)
    {
        Vector2 now = _state.Scroll.OffsetValue;
        return _horizontal ? now with { X = offset } : now with { Y = offset };
    }

    // Puts the anchor where the end shows; the last row itself while no length is known, which is then the row measured first.
    private void PlaceEnd()
    {
        if (_count == 0)
        {
            return;
        }

        float offset = EndOffset();
        _anchor = EstimateKnown ? IndexAt(offset) : _count - 1;
        _shift = EstimateKnown ? offset - PositionOf(_anchor) : 0;
        SetAnchorKey();
    }

    // After a layout, for a list that is to be at its end: the anchor with the lengths measured. The move ends when the last row is
    // laid out.
    private bool KeepEnd()
    {
        if (!(_following || _toEnd) || _count == 0)
        {
            return false;
        }

        PlaceEnd();
        _hasPending = false;
        if (_rows.TryGetValue(KeyAt(_count - 1), out Row? last) && last.Live)
        {
            _toEnd = false;
        }

        return true;
    }

    // After the ranges are written: a list whose end came to where it is (rows went, or the viewport grew) is at its end again.
    private void FollowAtEnd()
    {
        ScrollState scroll = _state.Scroll;
        if (_options.FollowEnd && !_following && scroll.HasRange && OffsetOnAxis(scroll.OffsetValue) >= OffsetOnAxis(scroll.MaxOffsetValue))
        {
            SetFollowing(true);
        }
    }

    // The items that came below in a whole new list of items (Reconcile), whose keys are the current ones: those after the last item
    // that was there before. A list with none of the items before starts again.
    private void NoteItems(int countBefore, Dictionary<TKey, int> indexBefore)
    {
        if (countBefore == 0)
        {
            return;
        }

        int stays = _count - 1;
        while (stays >= 0 && !indexBefore.ContainsKey(KeyAt(stays)))
        {
            stays--;
        }

        if (stays < 0)
        {
            StartAtEnd();
        }
        else if (_options.FollowEnd && !_following)
        {
            if (_below is not null)
            {
                // A set gives up an item while it is walked.
                foreach (TKey key in _below)
                {
                    if (!_indexOf.ContainsKey(key))
                    {
                        _ = _below.Remove(key);
                    }
                }
            }

            CountAfter(stays);
        }
    }

    private void CountAfter(int stays)
    {
        for (int i = stays + 1; i < _count; i++)
        {
            _ = (_below ??= []).Add(KeyAt(i));
        }

        _state.SetEnd(false, _below?.Count ?? 0);
    }

    // A splice of a batch takes items out, their keys still in the list signal. A batch that began with no item is the first fill.
    private void NoteRemoving(int start, int count)
    {
        if (!KnowsEnd || _countBeforeBatch == 0)
        {
            return;
        }

        ListSignal<T, TKey>.Reader keys = _list!.From(start);
        for (int i = 0; i < count; i++)
        {
            TKey key = keys.Next(out _);
            if (_batchCame?.Remove(key) != true)
            {
                _ = (_batchWent ??= []).Add(key);
            }
        }
    }

    // A splice of a batch puts items in, their keys in the list signal already. A key that went and comes back is no new item.
    private void NoteInserted(int start, int count)
    {
        if (!KnowsEnd || _countBeforeBatch == 0)
        {
            return;
        }

        ListSignal<T, TKey>.Reader keys = _list!.From(start);
        for (int i = 0; i < count; i++)
        {
            TKey key = keys.Next(out _);
            if (_batchWent?.Remove(key) != true)
            {
                _ = (_batchCame ??= []).Add(key);
            }
        }
    }

    // The end of a batch of splices: what NoteItems does for a whole new list, from the keys the splices noted.
    private void NoteBatch()
    {
        if (!KnowsEnd || !_batchOpen || _countBeforeBatch == 0)
        {
            return;
        }

        if (_count == (_batchCame?.Count ?? 0))
        {
            StartAtEnd();
        }
        else if (_options.FollowEnd && !_following)
        {
            if (_batchWent is not null)
            {
                foreach (TKey key in _batchWent)
                {
                    _ = _below?.Remove(key);
                }
            }

            int stays = _count - 1;
            while (_batchCame?.Contains(KeyAt(stays)) == true)
            {
                stays--;
            }

            CountAfter(stays);
        }

        _batchCame?.Clear();
        _batchWent?.Clear();
    }
}
