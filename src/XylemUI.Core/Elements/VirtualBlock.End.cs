using System.Numerics;

namespace XylemUI;

/// <content>
/// A list that keeps to its end (design §3.4, "下にそろえる一覧"): it follows its last row while it is at the end, counts the items that
/// came below while it does not, starts at its end, and has assistive technology read the items that come after its last one.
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

    // What reads the items that come below the last one that stays (VirtualOptions.FollowEnd), null outside a window; the keys of those to
    // read after the next layout; and of those still being written (VirtualOptions.Growing), which an effect reads again when the count
    // of changes goes up. The sets are made with the first item in them.
    private IAnnouncer? _announcer;
    private HashSet<TKey>? _unread;
    private HashSet<TKey>? _growing;
    private Signal<int>? _growingChanges;
    private List<int>? _reading;

    // Whether the list is at its end and stays there, whatever comes or grows (VirtualOptions.FollowEnd); and whether the next layout
    // puts it there once (ScrollToEnd, and the first layout of a list with BottomAligned).
    private bool _following;
    private bool _toEnd;

    // The keys of the list before this one of the same state, which stopped (Leave), until this one has its first items.
    private Dictionary<TKey, int>? _before;

    // Whether the app gave the position the list starts at.
    private bool _startPlaced;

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
    public bool ReadsNewItems => _options.FollowEnd;

    // Whether a message would be read: names are not put together for nobody. An announcer of the app's own takes every message.
    private bool IsHeard => _announcer is not (null or WindowAnnouncer { IsHeard: false });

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
        : TryIndexOf(key, out int index) ? index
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

        if (Unlimited)
        {
            SetFollowing(_options.FollowEnd);
            (_hasPending, _pendingKey, _pendingAlign) = (true, KeyAt(_count - 1), ScrollAlign.Bottom);
            MoveAround(_count - 1, ScrollAlign.Bottom);
            _changed = true;
            Invalidation.MarkMaterialized(_tree, _box);
            return;
        }

        _state.Scroll.NoteIndexMove();
        _ = _state.Scroll.TakePlaced();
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

    /// <inheritdoc/>
    public void Leave()
    {
        if (!KnowsEnd)
        {
            _state.Left = null;
            return;
        }

        // Only a list that stopped has to know which items were there: one at its end starts at the end of any items.
        bool atEnd = _following || _toEnd;
        _state.Left = new EndLeft(atEnd, atEnd ? null : _below, atEnd ? null : KeysNow(), _focusedKey, _hasFocusedKey, _growing);
        _below = null;
        _growing = null;
    }

    /// <inheritdoc/>
    public void TakeBack(object? left)
    {
        if (KnowsEnd)
        {
            if (left is EndLeft end)
            {
                (_below, _growing) = (end.Below, end.Growing);
            }

            _state.SetEnd(_following, _below?.Count ?? 0);
        }
    }

    private Dictionary<TKey, int> KeysNow()
    {
        if (_list is null && _keyed is null)
        {
            return _indexOf;
        }

        var keys = new Dictionary<TKey, int>(_count);
        for (int i = 0; i < _count; i++)
        {
            keys[KeyAt(i)] = i;
        }

        return keys;
    }

    // A new list starts at its end, unless the app gave the state a position before (ScrollState.ScrollTo). One made with the state of
    // a list before it goes on as that one was: at its end, or where it stopped, with the items that came below.
    private void Start()
    {
        var left = _state.Left as EndLeft;
        _state.Left = null;
        if (!KnowsEnd)
        {
            _state.SetEnd(false, 0);
            return;
        }

        if (_options.FollowEnd)
        {
            _ = Announcer.Current.TryUse(out _announcer);
        }

        if (left is not null)
        {
            (_focusedKey, _hasFocusedKey) = (left.FocusedKey, left.HasFocusedKey);
            _growing = left.Growing;
        }

        bool atEnd = left?.AtEnd ?? (OffsetOnAxis(_state.Scroll.OffsetValue) == 0);
        _startPlaced = _state.Scroll.TakePlaced();
        if (_startPlaced || !atEnd)
        {
            _below = left?.Below;
            _before = left?.Keys;
            StopAtEnd();
        }
        else
        {
            StartAtEnd();
        }
    }

    // Before the first layout, a position the app gave is where the list starts, also the one the state had (ScrollState.TakePlaced).
    private void StartWherePlaced()
    {
        if (_state.Scroll.TakePlaced())
        {
            StopAtEnd();
        }
    }

    // The list does not go to its end, nor follow it.
    private void StopAtEnd()
    {
        _toEnd = false;
        SetFollowing(false);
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
    // that was there before. A list with none of the items before starts again. The first items of a list are compared with those of the
    // list before it with the same state, if that one stopped; they are not read, as no first items are.
    private void NoteItems(int countBefore, IKeyedItems<TKey>? keyedBefore, Dictionary<TKey, int> indexBefore, bool first = false)
    {
        if (countBefore == 0)
        {
            if (_before is { Count: > 0 } before)
            {
                _before = null;
                NoteItems(before.Count, null, before, first: true);
            }

            return;
        }

        int stays = _count - 1;
        while (stays >= 0 && !(keyedBefore?.TryIndexOf(KeyAt(stays), out _) ?? indexBefore.ContainsKey(KeyAt(stays))))
        {
            stays--;
        }

        if (stays < 0)
        {
            if (_startPlaced)
            {
                _startPlaced = false;
                ForgetGone();
                return;
            }

            StartAtEnd();
        }
        else if (_options.FollowEnd)
        {
            if (!_following)
            {
                ForgetGone();
                CountAfter(stays);
            }

            if (!first)
            {
                ReadAfter(stays);
            }
        }
    }

    // The items after the last one that stays are to be read, those still being written once they are not. One that comes while the
    // window is hidden or minimized is never read: the window would read all of them when it is back (the owner's decision, Issue #1864).
    private void ReadAfter(int stays)
    {
        if (stays == _count - 1 || !_tree.WindowOf(_box).IsVisible || !IsHeard)
        {
            return;
        }

        HashSet<TKey> to = _growingChanges is null ? _unread ??= [] : _growing ??= [];
        for (int i = stays + 1; i < _count; i++)
        {
            _ = to.Add(KeyAt(i));
        }

        if (_growingChanges is null)
        {
            _tree.WindowOf(_box).NoteUnread(this);
        }
    }

    // Reads whether the items that wait are still being written, each time the items change or one of those the app's function read does.
    private void WatchGrowing(IReadOnlySignal<IReadOnlyList<T>>? items)
    {
        if (!_options.FollowEnd || _options.Growing is not { } growing)
        {
            return;
        }

        Signal<int> changes = _growingChanges = new Signal<int>(0, null);
        _ = Effect.Create(() =>
        {
            _ = changes.Get();

            // Before the list took a new list of items, its indices are not those of the app's: the change that takes it counts up.
            if (_growing is { Count: > 0 } && (items is null || ReferenceEquals(items.Get(), _items)))
            {
                ReadGrowing(growing);
            }
        });
    }

    // Takes the items that are written, and those that went, out of those that wait: a set gives up an item while it is walked. One
    // that ends while the window is hidden or minimized is not read, as one that comes then is not.
    private void ReadGrowing(Func<int, bool> growing)
    {
        bool written = false;
        foreach (TKey key in _growing!)
        {
            int index = IndexOfKey(key);
            if (index >= 0 && growing(index))
            {
                continue;
            }

            _ = _growing.Remove(key);
            if (index >= 0 && _tree.WindowOf(_box).IsVisible)
            {
                written |= (_unread ??= []).Add(key);
            }
        }

        if (written)
        {
            _tree.WindowOf(_box).NoteUnread(this);
        }
    }

    private void NoteGrowing()
    {
        if (_growing is { Count: > 0 })
        {
            _growingChanges?.Set(_growingChanges.Peek() + 1);
        }
    }

    /// <inheritdoc/>
    public void ReadNewItems()
    {
        if (_unread is not { Count: > 0 })
        {
            return;
        }

        List<int> reading = _reading ??= [];
        reading.Clear();
        if (_tree.Nodes.IsAlive(_box) && Scope.IsAlive(_rowsOwner) && IsHeard)
        {
            foreach (TKey key in _unread)
            {
                if (IndexOfKey(key) is >= 0 and int index)
                {
                    reading.Add(index);
                }
            }
        }

        _unread.Clear();
        reading.Sort();
        foreach (int index in reading)
        {
            NodeHandle row = RowOf(index);
            string? name = row.IsNone ? null : _tree.WindowOf(row).AccessibleNameOf(row);
            if (string.IsNullOrEmpty(name))
            {
                name = OutlineItem(index)?.Name;
            }

            if (!string.IsNullOrEmpty(name))
            {
                _announcer!.Announce(name);
            }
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
        else if (_options.FollowEnd)
        {
            if (!_following && _batchWent is not null)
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

            if (!_following)
            {
                CountAfter(stays);
            }

            ReadAfter(stays);
        }

        _batchCame?.Clear();
        _batchWent?.Clear();
    }

    // Takes the items that are no longer in the list out of those that came below: a set gives up an item while it is walked.
    private void ForgetGone()
    {
        if (_below is not { Count: > 0 })
        {
            return;
        }

        foreach (TKey key in _below)
        {
            if (IndexOfKey(key) < 0)
            {
                _ = _below.Remove(key);
            }
        }

        _state.SetEnd(_following, _below.Count);
    }

    // What a list leaves in its state for the next one of the same keys (Leave).
    private sealed class EndLeft(
        bool atEnd,
        HashSet<TKey>? below,
        Dictionary<TKey, int>? keys,
        TKey? focusedKey,
        bool hasFocusedKey,
        HashSet<TKey>? growing
    )
    {
        public bool AtEnd => atEnd;

        public HashSet<TKey>? Below => below;

        public Dictionary<TKey, int>? Keys => keys;

        public TKey? FocusedKey => focusedKey;

        public bool HasFocusedKey => hasFocusedKey;

        public HashSet<TKey>? Growing => growing;
    }
}
