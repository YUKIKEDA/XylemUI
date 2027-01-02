using System.Numerics;

namespace XylemUI;

/// <summary>
/// What a <c>VirtualFor</c> whose rows loop keeps (design §3.4, "回る一覧"; §13.1, "DatePicker と TimePicker", spike S2 in
/// Issue #1002): its items repeated <see cref="Cycles"/> times along the axis, and a ring of rows made once that is moved to the
/// window of positions around the viewport's middle. Slot <c>s</c> of the ring always shows item <c>s mod n</c>, and the ring holds
/// whole copies of the items, as many as the viewport needs, so a scroll moves rows and makes none: the scroll frames allocate nothing
/// once the ring is made. Every row is laid out and stays in the accessibility tree. The rows take one length:
/// <see cref="VirtualOptions.FixedExtent"/>, or without it the length the first row laid out takes. With
/// <see cref="VirtualOptions.ViewportRows"/>, the box's length along the axis is that many rows. A list with
/// <see cref="VirtualOptions.ViewportRows"/> whose rows do not loop is made here too: one copy of the items, all made once, with half
/// the viewport's rows of room before the first and after the last, so that either can come to the middle (a picker's year column).
/// With <see cref="VirtualOptions.RowsReused"/> the ring holds only the rows that show and one on either side, which need not be whole
/// copies of the items: a row that leaves the window goes to its other end and takes the item there (row B14, Issue #1662).
/// Near either end the scroll position moves back to the middle by whole rings, as
/// Avalonia's picker panel moves back by 50 cycles (DateTimePickerPanel.cs lines 240 to 241 and 254 to 255 at 12.1.4).
/// The block is not generic: what depends on the items' type (their keys, and each row's signal) is in a <see cref="LoopItems"/>, so
/// that NativeAOT compiles the block once and not once for each pair of types a <c>VirtualFor</c> takes (question P8 of row B12's
/// fourth implementation PR).
/// </summary>
internal sealed class LoopBlock : IVirtualHost
{
    /// <summary>
    /// The number of times the items repeat along the axis, as Avalonia's 100 times their height (DateTimePickerPanel.cs line 442 at
    /// 12.1.4).
    /// </summary>
    internal const int Cycles = 100;

    private readonly UiTree _tree;
    private readonly NodeHandle _box;
    private readonly LoopItems _items;
    private readonly VirtualListState _state;
    private readonly bool _horizontal;
    private readonly int _viewportRows;
    private readonly bool _loop;

    // Runs after the rows took their places and their items, for a list that reuses its rows; null for one that keeps a row for
    // each of its items.
    private readonly Action? _reused;

    // The rows of room before the first row and after the last of a list that does not loop.
    private readonly int _lead;

    // The ring of rows by slot, and the slot of each row's node.
    private readonly List<Row> _ring = [];
    private readonly Dictionary<NodeHandle, int> _slotOf = [];

    // The length of every row: the option's, or NaN until the first row is measured.
    private float _extent;

    // Whether the box was given the length of its rows (ViewportRows); a move by index asked for before the rows' length was known.
    private bool _sized;
    private int _pendingIndex = -1;
    private ScrollAlign _pendingAlign;
    private ScopeRef _rowsOwner;
    private string? _maker;

    // The number of the ring's rows, set before the rows of a ring that grows are made.
    private int _size;

    // The slot of position 0. It is 0 until a list that reuses its rows moves back from an end by copies of its items, which are no
    // whole ring.
    private int _phase;

    private int _count;
    private float _gap;
    private float _paddingStart;
    private float _paddingEnd;

    // The first position of the window the ring is placed in, -1 before the first placing, and whether the items changed.
    private int _window = -1;
    private bool _changed;

    private LoopBlock(UiTree tree, NodeHandle box, LoopItems items, VirtualListState state, VirtualOptions options, bool horizontal)
    {
        _tree = tree;
        _box = box;
        _items = items;
        _state = state;
        _extent = options.FixedExtent ?? float.NaN;
        _viewportRows = options.ViewportRows;
        _loop = options.Loop;
        _reused = options.RowsReused;
        _lead = _loop ? 0 : _viewportRows / 2;
        _horizontal = horizontal;
    }

    /// <inheritdoc/>
    public float? FixedExtent => float.IsNaN(_extent) ? null : _extent;

    /// <inheritdoc/>
    public bool GivesExtents => false;

    /// <inheritdoc/>
    public void InvalidateExtent(int index) => throw VirtualExtents.NoneGiven();

    /// <inheritdoc/>
    public void InvalidateExtents() => throw VirtualExtents.NoneGiven();

    /// <inheritdoc/>
    public void KeepPlace() { }

    /// <inheritdoc/>
    public bool Horizontal => _horizontal;

    /// <inheritdoc/>
    public VirtualColumns? Columns => null;

    /// <inheritdoc/>
    public int Count => _loop ? _count * Cycles : _count;

    /// <inheritdoc/>
    public int StickyCount => 0;

    /// <inheritdoc/>
    public bool HasOutline => false;

    /// <inheritdoc/>
    public NodeHandle Overlay => default;

    // The distance from a row's start to the next one's; 0 until the rows' length is known.
    private float Stride => float.IsNaN(_extent) ? 0 : _extent + _gap;

    /// <summary>
    /// Makes a block in a scope of its own under the current one, as <see cref="VirtualBlock{T, TKey}"/> does.
    /// </summary>
    /// <param name="tree">The tree the box is in.</param>
    /// <param name="box">The box, with no child.</param>
    /// <param name="items">The items of one cycle.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="render">Makes a row from its item's signal.</param>
    /// <param name="state">The list's state.</param>
    /// <param name="options">The rows' length and the box's length in rows.</param>
    /// <param name="horizontal">Whether the box scrolls along the horizontal axis.</param>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    internal static void Create<T, TKey>(
        UiTree tree,
        NodeHandle box,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> render,
        VirtualListState state,
        VirtualOptions options,
        bool horizontal
    )
        where TKey : notnull
    {
        UiTree.RefuseZoomedVirtualHost(tree, box);
        var source = new LoopItems<T, TKey>(key, render);
        var block = new LoopBlock(tree, box, source, state, options, horizontal);
        tree.SetVirtualHost(box, block);
        if (KeptSignals.IsActive && state.Host is { } held)
        {
            VirtualListState.NoteMove(state, held, null);
        }

        state.Host = block;
        block._maker = Scope.NameOf(Scope.CurrentRef);
        _ = Scope.Create(
            () =>
            {
                _ = Scope.Create(() => block._rowsOwner = Scope.CurrentRef, "VirtualFor rows");
                _ = Scope.Create(() => Scope.OnCleanup(block.Teardown), "VirtualFor teardown");
                _ = Effect.Create(() => block.Update(source, items.Get()));
            },
            "VirtualFor"
        );
    }

    /// <inheritdoc/>
    public bool IndexOf(NodeHandle row, out int index)
    {
        if (_slotOf.TryGetValue(row, out int slot))
        {
            index = _window >= 0 ? PlaceOf(slot) : slot;
            return true;
        }

        index = -1;
        return false;
    }

    /// <inheritdoc/>
    public bool LaysOut(NodeHandle row, out int index) => IndexOf(row, out index);

    /// <inheritdoc/>
    public bool InRange(NodeHandle row, out int index) => IndexOf(row, out index);

    /// <inheritdoc/>
    /// <remarks>A list that loops lays out every row it makes, so it keeps none outside its range.</remarks>
    public bool Keeps(NodeHandle row) => false;

    /// <inheritdoc/>
    public void Measured(int index, float extent)
    {
        // The first row laid out gives every row its length.
        if (float.IsNaN(_extent) && extent > 0)
        {
            _extent = extent;
        }
    }

    /// <inheritdoc/>
    public TileLines? Tiles => null;

    /// <inheritdoc/>
    public void BeginLayout(float gap, float start, float end, float content)
    {
        _gap = gap;
        _paddingStart = start;
        _paddingEnd = end;
    }

    /// <inheritdoc/>
    public float PositionOf(int index) => (index + _lead) * Stride;

    /// <inheritdoc/>
    public int IndexAt(float position) => Count == 0 || Stride <= 0 ? 0 : Math.Clamp((int)(position / Stride) - _lead, 0, Count - 1);

    /// <inheritdoc/>
    public float LengthOf(int index) => float.IsNaN(_extent) ? 0 : _extent;

    /// <inheritdoc/>
    public float ContentLength() => Count == 0 ? 0 : PositionOf(Count + _lead) - _gap;

    /// <inheritdoc/>
    public bool SizedByContent { get; set; }

    /// <inheritdoc/>
    public bool LengthChanged { get; set; }

    // A list that loops has no end, so that a box without a limit cannot be as long as its rows.
    bool IVirtualHost.Unlimited => false;

    bool IVirtualHost.IsHolding => false;

    void IVirtualHost.NoteLength(bool asLongAsRows) { }

    HoldKind IVirtualHost.BeginHold(float offset, bool pageAtEnd) => HoldKind.None;

    float IVirtualHost.HeldStart(HoldKind kind) => 0;

    float IVirtualHost.HeldPosition(HoldKind kind) => 0;

    float IVirtualHost.HeldGrowth(HoldKind kind) => 0;

    void IVirtualHost.EndHold() { }

    /// <inheritdoc/>
    public float ScrollableEnd() => _paddingStart + ContentLength() + _paddingEnd;

    /// <inheritdoc/>
    public bool Materialize(int round)
    {
        if (!_tree.Nodes.IsAlive(_box) || !Scope.IsAlive(_rowsOwner))
        {
            return false;
        }

        bool changed = _changed;
        _changed = false;
        if (_count == 0)
        {
            if (_ring.Count > 0)
            {
                DropAll();
                changed = true;
            }

            _window = -1;
            if (changed)
            {
                Relink();
                Invalidation.MarkMaterialized(_tree, _box);
            }

            return changed;
        }

        // Until a row is measured, one copy of the items, laid out to give the rows' length; then the box takes its rows' length. A
        // list that reuses its rows makes those around the position it was asked to show, so that they keep their items.
        if (Stride <= 0)
        {
            if (_ring.Count == 0)
            {
                int first = _count;
                if (_reused is not null)
                {
                    first = Math.Min(Count, _viewportRows + 2);
                    _window = Math.Clamp(Math.Max(_pendingIndex, 0) - (first / 2), 0, Count - first);
                }

                Grow(first);
                Relink();
                _reused?.Invoke();
                Invalidation.MarkMaterialized(_tree, _box);
                return true;
            }

            return changed;
        }

        if (_viewportRows > 0 && !_sized)
        {
            _sized = true;
            float length = (_viewportRows * Stride) - _gap + _paddingStart + _paddingEnd;
            LayoutStyle style = _tree.WrittenStyleOf(_box);
            _tree.SetStyle(_box, _horizontal ? style with { Width = Length.Px(length) } : style with { Height = Length.Px(length) });
            Invalidation.MarkMaterialized(_tree, _box);
            return true;
        }

        if (_pendingIndex >= 0 && _ring.Count > 0 && _tree.Nodes.GetRef(_box).Layout.WasLaidOut)
        {
            int pending = _pendingIndex;
            _pendingIndex = -1;
            ScrollToIndex(pending, _pendingAlign);
        }

        // The ring holds whole copies of the items, enough to fill the viewport and a row on either side; it grows with the viewport
        // and does not shrink. A list that reuses its rows holds those rows alone; the thousandth of a row keeps a viewport of whole
        // rows, whose length is rounded, from asking for one more.
        float viewport = ViewportLength();
        int needed = (int)MathF.Ceiling((viewport / Stride) - 0.001f) + 2;
        int size =
            _reused is not null ? Math.Min(Count, needed)
            : _loop ? _count * Math.Max(1, (needed + _count - 1) / _count)
            : _count;
        size = Math.Max(size, _ring.Count);
        float offset = OffsetOnAxis(_state.Scroll.OffsetValue);
        int middle = IndexAt(offset + (viewport / 2));

        // Near an end the position moves back to the middle by whole rings, which keeps every row where it shows; by copies of the
        // items for a list that reuses its rows, each row keeping its slot, and so its item.
        int margin = Math.Min(size, Count / 4);
        if (_loop && (middle < margin || middle >= Count - margin))
        {
            int shift = (Count / 2) - middle;
            shift -= shift % (_reused is null ? size : _count);
            if (shift != 0)
            {
                if (_reused is not null)
                {
                    _phase = Mod(_phase - shift, size);
                    _window = _window < 0 ? _window : _window + shift;
                }

                offset += shift * Stride;
                middle += shift;
                Vector2 now = _state.Scroll.OffsetValue;

                // The rows stay where they show, so the move tells nothing, as a layout's correction does not (ScrollState.Scrolled).
                _ = _state.Scroll.SetOffset(_horizontal ? now with { X = offset } : now with { Y = offset });
            }
        }

        int window = _loop || _reused is not null ? Math.Clamp(middle - (size / 2), 0, Math.Max(0, Count - size)) : 0;
        bool grows = _ring.Count < size;
        if (window != _window || grows)
        {
            _window = window;
            changed = true;
            if (grows)
            {
                Grow(size);
            }
        }

        if (changed)
        {
            Relink();
            _reused?.Invoke();
            Invalidation.MarkMaterialized(_tree, _box);
        }

        return changed;
    }

    /// <inheritdoc/>
    public void ScrollToEnd() => throw new InvalidOperationException("A list whose rows loop has no end to scroll to.");

    /// <inheritdoc/>
    public void ScrollMoved(Vector2 from, Vector2 to) { }

    /// <inheritdoc/>
    public void Leave() { }

    /// <inheritdoc/>
    public void TakeBack(object? left) { }

    /// <inheritdoc/>
    public bool ReadsNewItems => false;

    /// <inheritdoc/>
    public void ReadNewItems() { }

    /// <inheritdoc/>
    public bool EntersAtEnd => false;

    /// <inheritdoc/>
    public void NoteFocus(NodeHandle row) { }

    /// <inheritdoc/>
    public NodeHandle MakeEntryRow(out bool made)
    {
        made = false;
        return default;
    }

    /// <inheritdoc/>
    public void DropRow(NodeHandle row) { }

    /// <inheritdoc/>
    public void SetContent(float content) { }

    /// <inheritdoc/>
    public void AfterLayout() { }

    /// <inheritdoc/>
    public void NotePosition()
    {
        if (Count == 0)
        {
            _state.SetVisibleRange(default);
            return;
        }

        float offset = OffsetOnAxis(_state.Scroll.OffsetValue);
        float end = offset + ViewportLength();
        int first = IndexAt(offset);
        int last = IndexAt(end);
        if (last > first && PositionOf(last) >= end)
        {
            last--;
        }

        _state.SetVisibleRange(new IndexRange(first, last + 1));
    }

    /// <inheritdoc/>
    public bool Draws(NodeHandle row)
    {
        if (!IndexOf(row, out int index))
        {
            return false;
        }

        float offset = OffsetOnAxis(_state.Scroll.OffsetValue);
        float start = PositionOf(index);
        return start < offset + ViewportLength() && start + _extent > offset;
    }

    /// <inheritdoc/>
    public void ScrollToIndex(int index, ScrollAlign align)
    {
        if ((uint)index >= (uint)Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is an index of the list's positions.");
        }

        _state.Scroll.NoteIndexMove();

        // Before the rows' length and the box's are known, the move waits for them.
        if (Stride <= 0 || (_viewportRows > 0 && !_sized) || !_tree.Nodes.IsAlive(_box) || !_tree.Nodes.GetRef(_box).Layout.WasLaidOut)
        {
            (_pendingIndex, _pendingAlign) = (index, align);
            Invalidation.MarkMaterialized(_tree, _box);
            _tree.WindowOf(_box).NoteWork();
            return;
        }

        float start = PositionOf(index);
        float view = ViewportLength();
        float offset = OffsetOnAxis(_state.Scroll.OffsetValue);
        if (align == ScrollAlign.Nearest)
        {
            if (start >= offset && start + _extent <= offset + view)
            {
                return;
            }

            align = start < offset || _extent > view ? ScrollAlign.Top : ScrollAlign.Bottom;
        }

        float target = align switch
        {
            ScrollAlign.Top => start,
            ScrollAlign.Center => start - ((view - _extent) / 2),
            _ => start + _extent - view,
        };
        target = Math.Max(0, target);
        Vector2 now = _state.Scroll.OffsetValue;
        _ = _state.Scroll.SetOffset(_horizontal ? now with { X = target } : now with { Y = target }, ScrollSource.App);
        _tree.WindowOf(_box).NoteWork();
    }

    /// <inheritdoc/>
    public bool FocusIndex(int index, ScrollAlign align)
    {
        ScrollToIndex(index, align);
        if (_ring.Count == 0)
        {
            return false;
        }

        // A list that reuses its rows has none for a position outside the window until the next frame.
        NodeHandle row = _reused is null ? _ring[Mod(index, _ring.Count)].Node : RowOf(index);
        return _tree.Nodes.IsAlive(row)
            && _tree.WindowOf(row).Focus is var focus
            && (focus.Focus(row) || focus.FocusFirstIn(row) || focus.FocusAnyIn(row));
    }

    /// <inheritdoc/>
    public bool MaterializeBeyond(NodeHandle row, NodeHandle next, bool backward) => false;

    /// <inheritdoc/>
    public NodeHandle StickyRow(int slot, out float shift)
    {
        shift = 0;
        return default;
    }

    /// <inheritdoc/>
    public float StuckShift(NodeHandle row) => 0;

    /// <inheritdoc/>
    public int OutlineParent(int index) => -1;

    /// <inheritdoc/>
    public AccessibilityInfo? OutlineItem(int index) => null;

    /// <inheritdoc/>
    public int OutlinePlace(int index) => 0;

    /// <inheritdoc/>
    public int OutlineCount(int index) => 0;

    /// <inheritdoc/>
    public int RowIndexOf(int index) => index + 1;

    /// <inheritdoc/>
    public int OutlineId(int index) => 0;

    /// <inheritdoc/>
    public void ReleaseOutlineId(int id) { }

    /// <inheritdoc/>
    public NodeHandle RowOf(int index)
    {
        if (_window < 0 || index < _window || index >= _window + _ring.Count)
        {
            return default;
        }

        return _ring[Mod(index + _phase, _ring.Count)].Node;
    }

    /// <inheritdoc/>
    public bool RevealRow(NodeHandle row) => false;

    /// <inheritdoc/>
    /// <remarks>The lists that reuse their rows are the columns of a date and a time picker.</remarks>
    public bool PositionIsValue => _reused is not null;

    /// <inheritdoc/>
    public void SetOverlay(NodeHandle node) => throw new InvalidOperationException("A list whose rows loop holds no node over its rows.");

    /// <inheritdoc/>
    public void PlaceOverlay(Rect? rect) { }

    /// <inheritdoc/>
    public void ScrollEnded()
    {
        // A drag or a fling that ends between rows comes to rest with the row at the middle centered, as Avalonia's picker panel
        // snaps when its scroll gesture ends (DateTimePickerPanel.cs lines 596 to 603 at 12.1.4).
        if (Count == 0 || !_tree.Nodes.IsAlive(_box))
        {
            return;
        }

        float view = ViewportLength();
        float offset = OffsetOnAxis(_state.Scroll.OffsetValue);
        int middle = IndexAt(offset + (view / 2));
        float target = Math.Max(0, PositionOf(middle) - ((view - _extent) / 2));
        if (target != offset)
        {
            Vector2 now = _state.Scroll.OffsetValue;
            _ = _state.Scroll.SetOffset(_horizontal ? now with { X = target } : now with { Y = target }, ScrollSource.App);
            _tree.WindowOf(_box).NoteWork();
        }
    }

    private static int Mod(int value, int by)
    {
        int r = value % by;
        return r < 0 ? r + by : r;
    }

    // The position a slot of the ring takes in the window: the one in the window whose remainder by the ring's size, after the phase,
    // is the slot.
    private int PlaceOf(int slot) => _window + Mod(slot - _phase - _window, _size);

    // The item a slot shows: its position's, or before the ring is placed the slot's own, which is the same for a ring of whole copies.
    private int ItemOf(int slot) => (_window >= 0 ? PlaceOf(slot) : slot) % _count;

    // Gives each row the item of its position; a row that has it already changes nothing.
    private void Retarget()
    {
        for (int slot = 0; slot < _ring.Count; slot++)
        {
            _items.Set(slot, ItemOf(slot));
        }
    }

    // One update of the items: the keys are checked first, which throws before anything changes when a key comes twice. With as
    // many items as before, each row takes its slot's new item; otherwise the ring is made again at the next materialization.
    private void Update<T, TKey>(LoopItems<T, TKey> source, IReadOnlyList<T> items)
        where TKey : notnull
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            source.Take(items);
            Updated(items.Count);
            if (TriedStyles.IsActive)
            {
                _tree.TellItemsChanged(_box, HasKey);
            }
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }

    // The items were taken: the rows show the new ones, or the ring is dropped when their number changed.
    private void Updated(int count)
    {
        bool same = count == _count;
        _count = count;
        if (same)
        {
            Retarget();
        }
        else
        {
            DropAll();
            (_window, _phase) = (-1, 0);
        }

        _changed = true;
        if (_tree.Nodes.IsAlive(_box))
        {
            Invalidation.MarkMaterialized(_tree, _box);
        }
    }

    private bool HasKey(object key)
    {
        for (int i = 0; i < _count; i++)
        {
            if (key.Equals(_items.KeyOf(i)))
            {
                return true;
            }
        }

        return false;
    }

    // A new row for a slot, in a scope of its own under the rows' owner, with the tree as the current one; a render that throws, or
    // that returns a node the box cannot take, is reported, and the row is the error node.
    private void Make(int slot)
    {
        int item = ItemOf(slot);
        Element element = default;
        UiWindow? previousWindow = UiWindow.Current;
        UiWindow.Current = _tree.WindowOf(_box);
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        ScopeHandle scope;

        // A slot is keyed by its item's key and the copy of the items it is in: the ring holds whole copies.
        if (KeptSignals.IsActive)
        {
            HotReloadKeys.NextIsRow("VirtualFor row", _items.KeyOf(item), slot / _count);
        }

        try
        {
            scope = Scope.Create(
                () =>
                {
                    try
                    {
                        element = _items.Render(item);
                        ErrorNode.Verify(_tree, element, "A row of VirtualFor must return a node of the same window with no parent.", _box);
                    }
                    catch (Exception exception) when (exception is not InvariantViolationException)
                    {
                        element = ErrorNode.Create(_tree, exception, _maker);
                    }
                },
                "VirtualFor row"
            );
        }
        finally
        {
            ReactiveRuntime.Current = running;
            UiWindow.Current = previousWindow;
        }

        // The row's node is found by its item's key when a hot reload puts the focus and the scroll back (design §2.13, "フォーカス、キャレット、スクロール").
        if (HotReloadPlaces.KeepsRows)
        {
            HotReloadPlaces.MarkRow(_tree, element.Node, _items.KeyOf(item), slot / _count);
        }

        _items.Keep();
        _slotOf[element.Node] = _ring.Count;
        _ring.Add(new Row(element.Node, scope));
    }

    // Makes rows for the slots up to a size of the ring, in the rows' owner.
    private void Grow(int size)
    {
        if (!Scope.TryEnter(_rowsOwner, out ScopeRef previousScope))
        {
            throw new InvalidOperationException("The scope of VirtualFor was disposed.");
        }

        try
        {
            _size = size;

            // The ring and the signals take their size at once: no array is made and thrown away while they grow.
            _ = _ring.EnsureCapacity(size);
            _items.Reserve(size);
            while (_ring.Count < size)
            {
                Make(_ring.Count);
            }
        }
        finally
        {
            Scope.Exit(previousScope);
        }
    }

    private void DropAll()
    {
        if (_tree.Nodes.IsAlive(_box))
        {
            _tree.DropChildren(_box);
        }

        foreach (Row row in _ring)
        {
            Scope.Dispose(row.Scope);
        }

        _ring.Clear();
        _slotOf.Clear();
        _items.Drop();
    }

    // The box's children become the ring's rows in the order of their positions: from the slot at the window's start around the
    // ring. Every child is taken out in one pass and put back after the one before it, which walks no siblings. The rows of a list
    // that reuses them take the items of their positions.
    private void Relink()
    {
        if (!_tree.Nodes.IsAlive(_box))
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            if (_reused is not null)
            {
                Retarget();
            }

            _tree.DetachChildren(_box);
            NodeHandle previous = default;
            int size = _ring.Count;
            int start = Math.Max(_window, 0);
            for (int i = 0; i < size; i++)
            {
                NodeHandle node = _ring[Mod(start + i + _phase, size)].Node;
                if (_tree.Nodes.IsAlive(node))
                {
                    _tree.InsertAfter(_box, previous, node);
                    previous = node;
                }
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    private float OffsetOnAxis(Vector2 offset) => _horizontal ? offset.X : offset.Y;

    private float ViewportLength()
    {
        if (!_tree.Nodes.IsAlive(_box) || !_tree.Nodes.GetRef(_box).Layout.WasLaidOut)
        {
            return 0;
        }

        Size viewport = _tree.ViewportOf(_box);
        return _horizontal ? viewport.Width : viewport.Height;
    }

    // The block goes away: the focus inside its rows is lost, the rows leave the box in one pass, and the box is no list any more.
    private void Teardown()
    {
        // The state can outlive the list, and can be another list's already (Issue #1168).
        if (ReferenceEquals(_state.Host, this))
        {
            _state.Host = null;
        }

        if (!_tree.Nodes.IsAlive(_box))
        {
            return;
        }

        _tree.DropChildren(_box);
        _tree.SetVirtualHost(_box, null);
    }

    // A row of the ring: its node and its scope.
    private readonly struct Row(NodeHandle node, ScopeHandle scope)
    {
        public NodeHandle Node { get; } = node;

        public ScopeHandle Scope { get; } = scope;
    }
}

/// <summary>
/// What a <see cref="LoopBlock"/> keeps of its items' type: the items, the keys checked at an update, and the signal of each row of
/// the ring, by slot.
/// </summary>
internal abstract class LoopItems
{
    /// <summary>Makes a row for an item, with a new signal of it that <see cref="Keep"/> gives the next slot.</summary>
    /// <param name="item">The index of the item.</param>
    /// <returns>The row that the render returned.</returns>
    internal abstract Element Render(int item);

    /// <summary>Gives the signal of the last <see cref="Render"/> to the next slot of the ring, once the row is made.</summary>
    internal abstract void Keep();

    /// <summary>Sets the signal of a slot to an item.</summary>
    /// <param name="slot">The slot of the ring.</param>
    /// <param name="item">The index of the item.</param>
    internal abstract void Set(int slot, int item);

    /// <summary>Forgets the signals of the ring's slots: the rows were dropped.</summary>
    internal abstract void Drop();

    /// <summary>Makes room for the signals of a number of slots.</summary>
    /// <param name="slots">The number of slots of the ring.</param>
    internal abstract void Reserve(int slots);

    /// <summary>Returns the key of an item, which keys its row for a hot reload (design §2.13).</summary>
    /// <param name="item">The item's index in one cycle.</param>
    /// <returns>The key.</returns>
    internal abstract object KeyOf(int item);
}

/// <summary>
/// The items of a <see cref="LoopBlock"/>, their keys, and the signal of each row.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
/// <param name="key">The key of an item.</param>
/// <param name="render">Makes a row from its item's signal.</param>
internal sealed class LoopItems<T, TKey>(Func<T, TKey> key, Func<IReadOnlySignal<T>, Element> render) : LoopItems
    where TKey : notnull
{
    private readonly HashSet<TKey> _keys = [];
    private readonly List<Signal<T>> _values = [];
    private IReadOnlyList<T> _items = [];
    private Signal<T>? _made;

    /// <summary>Takes the items of an update; throws, and keeps the ones before, when a key comes twice.</summary>
    /// <param name="items">The items of one cycle.</param>
    internal void Take(IReadOnlyList<T> items)
    {
        _keys.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            TKey itemKey = key(items[i]);
            if (!_keys.Add(itemKey))
            {
                _keys.Clear();
                throw new InvalidOperationException($"The items of a virtualized list have a key each; the key '{itemKey}' comes twice.");
            }
        }

        _keys.Clear();
        _items = items;
    }

    /// <inheritdoc/>
    internal override Element Render(int item)
    {
        // The row's item and place are the block's, not state of the row: made with no key, they are never kept by a hot reload.
        _made = new(_items[item], null);
        return render(_made);
    }

    /// <inheritdoc/>
    internal override void Keep()
    {
        _values.Add(_made!);
        _made = null;
    }

    /// <inheritdoc/>
    internal override void Set(int slot, int item) => _values[slot].Set(_items[item]);

    /// <inheritdoc/>
    internal override void Drop() => _values.Clear();

    /// <inheritdoc/>
    internal override void Reserve(int slots) => _ = _values.EnsureCapacity(slots);

    /// <inheritdoc/>
    internal override object KeyOf(int item) => key(_items[item]);
}
