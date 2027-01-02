using System.Numerics;

namespace XylemUI;

/// <summary>
/// What a <c>VirtualFor</c> keeps (design §3.4, "The shape of P02e"): its box, its items and their keys, the lengths of the rows
/// measured, the rows it made, and the anchor of the scroll. Each row is a scope of its own under the block's rows' owner, as a row
/// of <c>For</c> is. The rows are the box's children, in the order of their indices.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
internal sealed partial class VirtualBlock<T, TKey> : IVirtualHost, IListSpliceListener
    where TKey : notnull
{
    private readonly UiTree _tree;
    private readonly NodeHandle _box;
    private readonly Func<T, TKey> _key;
    private readonly Func<IReadOnlySignal<T>, Element> _render;
    private readonly VirtualOptions _options;
    private readonly VirtualListState _state;
    private readonly bool _horizontal;

    // A list signal's items (design §3.4, "並びの一部の差し替え"): the list holds the keys and their indices, the tree the lengths by
    // index, and the splices of one batch keep the lengths of the rows they removed by key until the batch ends (question 17). Null
    // for items given as a signal of a list, which the arrays and the Fenwick trees below hold.
    private readonly ListSignal<T, TKey>? _list;
    private readonly LengthTree _spliceLengths = new();

    // The lines of a grid of tiles (VirtualOptions.Tiles, design §3.4, "タイルの格子"), which give the positions in place of the
    // lengths below; null for a list of rows. The lengths below still keep those of the items that take a line, by key.
    private readonly TileLines? _tiles;

    // The length each key's row took when it was laid out; the keys gone, a list kept to remove them.
    private readonly Dictionary<TKey, float> _lengths = [];
    private readonly List<TKey> _gone = [];

    // A number for each key whose node the accessibility tree holds (OutlineId), and the key of each number (ReleaseOutlineId).
    private readonly Dictionary<TKey, int> _outlineIds = [];
    private readonly Dictionary<int, TKey> _outlineKeys = [];

    // The rows made: by key, by node, and in the order of their indices; the rows dropped, disposed when the box is without them.
    private readonly Dictionary<TKey, Row> _rows = [];
    private readonly Dictionary<NodeHandle, Row> _rowOf = [];
    private readonly List<Row> _order = [];
    private readonly List<Row> _dropped = [];

    // The box's pinned children (LayoutStyle.Pinned), such as its scroll bars, which Relink puts back after the rows; kept here
    // between its detach and its links, so that a relink allocates nothing.
    private readonly List<NodeHandle> _pinned = [];
    private ScopeRef _rowsOwner;

    // The lengths a list signal's splices removed in the batch, by key (question 17).
    private SegmentedHashMap<TKey, float> _removedLengths = new();

    // Whether a splice ran since the last batch ended, the anchor's index before the first splice of the batch, and whether the
    // anchor's row was removed in it, with how far into that row the viewport started (question 18). The rows removed in the batch
    // stay with the index -1, their scopes kept, until it ends (question 4).
    private bool _batchOpen;
    private int _anchorBeforeBatch;
    private bool _anchorLost;
    private float _lostShift;
    private int _goneRows;

    // Whether the next change of the items keeps the place (KeepPlace), and the index of the row that held the focus then, or -1.
    private bool _keepsPlace;
    private int _focusIndexKept = -1;

    // The name of the scope that made the block, which the report of a row that failed carries.
    private string? _maker;

    // The items, their keys by index, and the index of each key; the last two are empty while the items know their keys (_keyed).
    private IReadOnlyList<T> _items = [];
    private IKeyedItems<TKey>? _keyed;
    private TKey[] _keys = [];
    private TKey[] _nextKeys = [];
    private int _count;
    private Dictionary<TKey, int> _indexOf = [];
    private Dictionary<TKey, int> _nextIndexOf = [];

    // The lengths by index (NaN for none), and two Fenwick trees of the measured lengths and of the rows measured, which give the
    // position of an index with the estimate for the rest.
    private float[] _extents = [];
    private double[] _lengthTree = [];
    private int[] _countTree = [];
    private double _measuredTotal;
    private int _measuredRows;

    // The lengths the app gave (VirtualOptions.ExtentOf) while they are read: they take the place of the others once every one is
    // good.
    private float[] _given = [];
    private float _gap;

    // The content box's length along the axis the last layout that knew it gave, the rows' length in a list whose rows fill the
    // viewport (VirtualOptions.FillsViewport); NaN before one has.
    private float _fill = float.NaN;
    private float _paddingStart;
    private float _paddingEnd;

    // The range laid out, and whether the items changed since the last materialization.
    private int _first = -1;
    private int _last = -1;
    private bool _changed;

    // The anchor (design §3.4, "The anchor of the scroll"): the row at the viewport's start, its key, and how far into it the
    // viewport starts. The position the scroll state held when the anchor was last found or written.
    private int _anchor;
    private TKey? _anchorKey;
    private bool _hasAnchorKey;
    private float _shift;

    // Whether the anchor is the first row and the shift a position given before any length was known (SyncAnchor).
    private bool _anchorUnmeasured;
    private float _lastOffset;

    // A move by index waiting for its row to be measured: its item's key, kept by key as the anchor is, so that a change of the
    // items before the row is laid out keeps the same row (PR #615's review); and the alignment.
    private TKey? _pendingKey;
    private bool _hasPending;
    private ScrollAlign _pendingAlign;

    // The rows that stay at the viewport's start (design §13.1, "The list and data group", VirtualOptions.StickyParent): their
    // indices and their places along the axis, in the scroll offset's coordinates, from the last placing; a chain of indices, root
    // first, as scratch. The arrays grow with the deepest chain and are kept.
    private int[] _stickyIndex = new int[4];
    private float[] _stickyAt = new float[4];
    private int _stickyCount;
    private int[] _chain = new int[8];

    // The parents one FindSticky has asked StickyParent for, by index: the walks up the chains ask for the same rows again, and the
    // app's function can walk a tree for each. Up to the arrays' length; a row asked for after that is asked again.
    private int[] _askedIndex = new int[32];
    private int[] _askedParent = new int[32];
    private int _askedCount;

    // The next number OutlineId gives a key.
    private int _nextOutlineId = 1;

    // The node the box holds over its rows (SetOverlay), or none.
    private NodeHandle _overlay;

    private VirtualBlock(
        UiTree tree,
        NodeHandle box,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> render,
        VirtualListState state,
        VirtualOptions options,
        bool horizontal,
        ListSignal<T, TKey>? list
    )
    {
        _tree = tree;
        _box = box;
        _list = list;
        _key = key;
        _render = render;
        _state = state;
        _options = options;
        _estimated = options.EstimatedExtent;
        _horizontal = horizontal;
        _tiles = options.Tiles is { } tiles ? new TileLines(tiles, options.EstimatedExtent) : null;
    }

    /// <inheritdoc/>
    public float? FixedExtent => Extent;

    /// <inheritdoc/>
    public bool GivesExtents => _options.ExtentOf is not null;

    /// <inheritdoc/>
    public bool Horizontal => _horizontal;

    /// <inheritdoc/>
    public VirtualColumns? Columns => _state.Columns;

    /// <inheritdoc/>
    public TileLines? Tiles => _tiles;

    /// <summary>
    /// Gets how many rows are made and how many of them hold a signal of their index, which only a row whose render asked for it
    /// holds (design §13.1, "The table's looks").
    /// </summary>
    internal (int Made, int WithIndex) IndexSignals
    {
        get
        {
            int with = 0;
            foreach (Row row in _rows.Values)
            {
                if (row.IndexSignal is not null)
                {
                    with++;
                }
            }

            return (_rows.Count, with);
        }
    }

    // The length a row not measured yet takes: the option's, the mean of the rows measured (as it was when it was kept, KeepMean), or
    // 0 when neither is known yet.
    private float Estimate => _estimated ?? (MeasuredRows > 0 ? (float)(MeasuredTotal / MeasuredRows) : 0);

    // The length every row takes, when they all take one: the option's, or in a list whose rows fill the viewport the content box's
    // length, 1 until a layout gave it, so that a move by index keeps its index (the next layout places the anchor again).
    private float? Extent => _options.FillsViewport ? (_fill > 0 ? _fill : 1) : _options.FixedExtent;

    // Whether a position can be found for an index other than the anchor's: a length is known for the rows not measured. A list whose
    // rows fill the viewport knows it once a layout gave the content box's length; before, it makes the anchor's row alone.
    private bool EstimateKnown =>
        _tiles is not null ? _tiles.Known
        : _options.FillsViewport ? _fill > 0
        : _options.FixedExtent is not null || _options.EstimatedExtent is not null || MeasuredRows > 0;

    // The sum of the measured lengths, and the number of measured rows.
    private double MeasuredTotal => _list is null ? _measuredTotal : _spliceLengths.MeasuredLength;

    private int MeasuredRows => _list is null ? _measuredRows : _spliceLengths.MeasuredRows;

    /// <summary>
    /// Makes a block in a scope of its own under the current one, as <c>For</c> does: the owner of the rows, a scope whose cleanup
    /// takes every row out of the box, and the effect that reads the items. The block is the box's virtual host until its scope goes.
    /// </summary>
    /// <param name="tree">The tree the box is in.</param>
    /// <param name="box">The box, with no child.</param>
    /// <param name="items">The items.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="render">Makes a row from its item's signal.</param>
    /// <param name="state">The list's state.</param>
    /// <param name="options">How the rows are made.</param>
    /// <param name="horizontal">Whether the box scrolls along the horizontal axis.</param>
    internal static void Create(
        UiTree tree,
        NodeHandle box,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<IReadOnlySignal<T>, Element> render,
        VirtualListState state,
        VirtualOptions options,
        bool horizontal
    )
    {
        UiTree.RefuseZoomedVirtualHost(tree, box);
        var block = new VirtualBlock<T, TKey>(tree, box, key, render, state, options, horizontal, null);
        tree.SetVirtualHost(box, block);
        block.Bind();
        _ = Scope.Create(
            () =>
            {
                _ = Scope.Create(() => block._rowsOwner = Scope.CurrentRef, "VirtualFor rows");
                _ = Scope.Create(() => Scope.OnCleanup(block.Teardown), "VirtualFor teardown");
                _ = Effect.Create(() => block.Update(items.Get()));
                block.WatchGrowing(items);
            },
            "VirtualFor"
        );
    }

    /// <summary>
    /// Makes a block for a list signal's items, as the other <c>Create</c> does: the block takes the list's splices where they happen,
    /// and an effect that reads the list ends each batch's splices (design §3.4, "並びの一部の差し替え").
    /// </summary>
    /// <param name="tree">The tree the box is in.</param>
    /// <param name="box">The box, with no child.</param>
    /// <param name="items">The items.</param>
    /// <param name="render">Makes a row from its item's signal.</param>
    /// <param name="state">The list's state.</param>
    /// <param name="options">How the rows are made.</param>
    /// <param name="horizontal">Whether the box scrolls along the horizontal axis.</param>
    internal static void Create(
        UiTree tree,
        NodeHandle box,
        ListSignal<T, TKey> items,
        Func<IReadOnlySignal<T>, Element> render,
        VirtualListState state,
        VirtualOptions options,
        bool horizontal
    )
    {
        var block = new VirtualBlock<T, TKey>(tree, box, items.Key, render, state, options, horizontal, items);
        tree.SetVirtualHost(box, block);
        block.Bind();
        _ = Scope.Create(
            () =>
            {
                _ = Scope.Create(() => block._rowsOwner = Scope.CurrentRef, "VirtualFor rows");
                _ = Scope.Create(() => Scope.OnCleanup(block.Teardown), "VirtualFor teardown");
                block._count = items.Count;
                block.NoteItems(0, null, []);
                block._spliceLengths.Reset(block._count);
                block._tiles?.Reset(block._count, options.Tiles!.FullLine, default);
                items.AddListener(block);
                _ = Effect.Create(() => block.Settle(items.Get()));
                block.WatchGrowing(null);
            },
            "VirtualFor"
        );
    }

    // Takes the state, whose end the last list may have written.
    private void Bind()
    {
        if (_state.Host is { } held)
        {
            held.Leave();
            if (KeptSignals.IsActive)
            {
                VirtualListState.NoteMove(_state, held, _state.Left);
            }
        }

        _state.Host = this;
        _maker = Scope.NameOf(Scope.CurrentRef);
        Start();
    }

    /// <inheritdoc/>
    public int Count => _count;

    /// <inheritdoc/>
    public bool IndexOf(NodeHandle row, out int index)
    {
        if (_rowOf.TryGetValue(row, out Row? r) && r.Index >= 0)
        {
            index = r.Index;
            return true;
        }

        index = -1;
        return false;
    }

    /// <inheritdoc/>
    public bool LaysOut(NodeHandle row, out int index)
    {
        if (_rowOf.TryGetValue(row, out Row? r) && (r.Live || r.Sticky))
        {
            index = r.Index;
            return true;
        }

        index = -1;
        return false;
    }

    /// <inheritdoc/>
    public bool InRange(NodeHandle row, out int index)
    {
        if (_rowOf.TryGetValue(row, out Row? r) && r.Live)
        {
            index = r.Index;
            return true;
        }

        index = -1;
        return false;
    }

    /// <inheritdoc/>
    public bool Keeps(NodeHandle row) => _options.KeptIndex is { } kept && _rowOf.TryGetValue(row, out Row? r) && r.Index >= 0 && r.Index == kept();

    /// <inheritdoc/>
    public int StickyCount => _stickyCount;

    /// <inheritdoc/>
    public NodeHandle StickyRow(int slot, out float shift)
    {
        int index = _stickyIndex[slot];
        shift = _stickyAt[slot] - PositionOf(index);
        return _rows.TryGetValue(KeyAt(index), out Row? row) ? row.Node : default;
    }

    /// <inheritdoc/>
    public float StuckShift(NodeHandle row)
    {
        if (_rowOf.TryGetValue(row, out Row? r) && r.Stuck)
        {
            for (int slot = 0; slot < _stickyCount; slot++)
            {
                if (_stickyIndex[slot] == r.Index)
                {
                    return _stickyAt[slot] - PositionOf(r.Index);
                }
            }
        }

        return 0;
    }

    /// <inheritdoc/>
    public bool HasOutline => _options.AccessibleParent is not null;

    /// <inheritdoc/>
    public int OutlineParent(int index) => ParentIn(_options.AccessibleParent!, index);

    /// <inheritdoc/>
    public AccessibilityInfo? OutlineItem(int index) => _options.AccessibleItem?.Invoke(index);

    /// <inheritdoc/>
    public int OutlinePlace(int index) => Math.Max(_options.AccessiblePlace?.Invoke(index) ?? 0, 0);

    /// <inheritdoc/>
    public int OutlineCount(int index) => Math.Max(_options.AccessibleCount?.Invoke(index) ?? 0, 0);

    /// <inheritdoc/>
    public int RowIndexOf(int index) => _options.AccessibleRowIndex?.Invoke(index) is > 0 and int given ? given : index + 1;

    /// <inheritdoc/>
    public int OutlineId(int index)
    {
        TKey key = KeyAt(index);
        if (!_outlineIds.TryGetValue(key, out int id))
        {
            id = _nextOutlineId++;
            _outlineIds[key] = id;
            _outlineKeys[id] = key;
        }

        return id;
    }

    /// <inheritdoc/>
    public void ReleaseOutlineId(int id)
    {
        if (_outlineKeys.Remove(id, out TKey? key))
        {
            _ = _outlineIds.Remove(key);
        }
    }

    /// <inheritdoc/>
    public NodeHandle RowOf(int index) => _rows.TryGetValue(KeyAt(index), out Row? row) ? row.Node : default;

    /// <inheritdoc/>
    public void Measured(int index, float extent)
    {
        if (Extent is not null || GivesExtents || (uint)index >= (uint)_count)
        {
            return;
        }

        // A tile is not measured; an item that takes a line of the grid is, as a row of a list.
        if (_tiles is not null)
        {
            if (!_tiles.IsFull(index))
            {
                return;
            }

            _tiles.SetLength(index, extent);
        }

        if (_list is not null)
        {
            if (_spliceLengths.Get(index) != extent)
            {
                _spliceLengths.Set(index, extent);
            }

            return;
        }

        if (_extents[index] == extent)
        {
            return;
        }

        _lengths[KeyAt(index)] = extent;
        SetLength(index, extent);
    }

    // The length of a row of a list with no list signal, in the array and the trees.
    private void SetLength(int index, float extent)
    {
        float old = _extents[index];
        _extents[index] = extent;
        if (float.IsNaN(old))
        {
            AddToTrees(index, extent, 1);
            _measuredTotal += extent;
            _measuredRows++;
        }
        else
        {
            AddToTrees(index, extent - old, 0);
            _measuredTotal += extent - old;
        }
    }

    /// <inheritdoc/>
    public void InvalidateExtent(int index)
    {
        Func<int, float> extentOf = _options.ExtentOf ?? throw VirtualExtents.NoneGiven();
        if ((uint)index >= (uint)_count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is an index of the list's items.");
        }

        float extent = ReadExtent(extentOf, index);
        if (extent == (_list is null ? _extents[index] : _spliceLengths.Get(index)))
        {
            return;
        }

        // The anchor of a position the scroll state holds is found with the lengths before.
        SyncAnchor();
        if (_list is null)
        {
            SetLength(index, extent);
        }
        else
        {
            _spliceLengths.Set(index, extent);
        }

        ExtentsChanged();
    }

    /// <inheritdoc/>
    public void InvalidateExtents()
    {
        Func<int, float> extentOf = _options.ExtentOf ?? throw VirtualExtents.NoneGiven();
        ReadExtents(extentOf, _count);
        SyncAnchor();
        if (_list is null)
        {
            RebuildLengths();
        }
        else
        {
            _spliceLengths.SetAll(_given.AsSpan(0, _count));
        }

        ExtentsChanged();
    }

    private void ExtentsChanged()
    {
        _changed = true;
        if (_tree.Nodes.IsAlive(_box))
        {
            Invalidation.MarkMaterialized(_tree, _box);
        }
    }

    // The length the app gives for a row, with no computation reading what its function reads.
    private static float ReadExtent(Func<int, float> extentOf, int index)
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            return VirtualExtents.Read(extentOf, index);
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }

    // The lengths the app gives for every row, into _given.
    private void ReadExtents(Func<int, float> extentOf, int count)
    {
        if (_given.Length < count)
        {
            _given = new float[Math.Max(count, _given.Length * 2)];
        }

        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            for (int i = 0; i < count; i++)
            {
                _given[i] = VirtualExtents.Read(extentOf, i);
            }
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }

    // The lengths the app gives for the rows a list signal's splices put in.
    private void ReadInserted(Func<int, float> extentOf)
    {
        if (_spliceLengths.MeasuredRows == 0)
        {
            ReadExtents(extentOf, _count);
            _spliceLengths.SetAll(_given.AsSpan(0, _count));
            return;
        }

        for (int index = _spliceLengths.FirstUnmeasured(); index >= 0; index = _spliceLengths.FirstUnmeasured())
        {
            _spliceLengths.Set(index, ReadExtent(extentOf, index));
        }
    }

    /// <inheritdoc/>
    public void BeginLayout(float gap, float start, float end, float content)
    {
        _gap = gap;
        _paddingStart = start;
        _paddingEnd = end;
        if (_options.FillsViewport && float.IsFinite(content) && content > 0)
        {
            _fill = content;
        }
    }

    // The position of a row without the space a list that keeps to its bottom leaves before the first one.
    private float PositionOf(int index)
    {
        if (_tiles is not null)
        {
            return _tiles.PositionOf(index);
        }

        if (Extent is { } fixedExtent)
        {
            return index * (fixedExtent + _gap);
        }

        (double measured, int rows) = SumBefore(index);
        return PositionFrom(index, measured, rows, Estimate);
    }

    // The position of a row from the measured lengths before it and their number.
    private float PositionFrom(int index, double measured, int rows, float estimate) =>
        (float)(measured + ((index - rows) * (double)estimate) + (index * (double)_gap));

    /// <inheritdoc/>
    public float ContentLength() => _tiles?.ContentLength() ?? (_count == 0 ? 0 : PositionOf(_count) - _gap);

    /// <inheritdoc/>
    public bool SizedByContent { get; set; }

    /// <inheritdoc/>
    public bool LengthChanged { get; set; }

    /// <inheritdoc/>
    public float ScrollableEnd() => _paddingStart + ContentLength() + _paddingEnd;

    /// <inheritdoc/>
    public bool Materialize(int round)
    {
        if (!_tree.Nodes.IsAlive(_box) || !Scope.IsAlive(_rowsOwner))
        {
            return false;
        }

        if (Unlimited)
        {
            // The pass's hold gave the anchor (BeginHold); the layouts since may have moved the box.
            ReadShown();
        }
        else
        {
            SyncAnchor();
            if (_following || _toEnd)
            {
                StartWherePlaced();
            }

            if (_following || _toEnd)
            {
                PlaceEnd();
            }
        }

        if (_anchorUnmeasured && EstimateKnown)
        {
            // The position given before any length was known has its row now, which the anchor keeps in place from here on.
            _anchorUnmeasured = false;
            PlaceAt(AnchorOffset());
        }

        bool changed = _changed;
        _changed = false;
        int first = -1;
        int last = -1;
        if (_count > 0)
        {
            (first, last) = Wanted(round);
        }

        // The rows that stay at the viewport's start are made, in or out of the range, and laid out (design §13.1, "The list and data
        // group").
        if (_options.StickyParent is not null)
        {
            changed |= MakeSticky(first, last);
        }

        // The row the list keeps for the accessibility tree (VirtualOptions.KeptIndex), made in or out of the range.
        int kept = _options.KeptIndex?.Invoke() ?? -1;
        if (kept >= _count)
        {
            kept = -1;
        }

        // The rows outside the range go, unless something holds them (design §3.4, "The rows that leave the range"): they are taken
        // out of the box first, and their scopes disposed after, so that a cleanup sees the box without them.
        for (int i = _order.Count - 1; i >= 0; i--)
        {
            Row row = _order[i];
            if (row.Index < 0)
            {
                // A row removed by a splice of a batch that has not ended stays until it ends (design §3.4, "当てる時").
                continue;
            }

            bool wanted = row.Index >= first && row.Index <= last;
            if (wanted || row.Sticky || row.Index == kept || Held(row))
            {
                changed |= row.Live != wanted;
                row.Live = wanted;
                continue;
            }

            Drop(i);
            changed = true;
        }

        for (int index = first; index >= 0 && index <= last; index++)
        {
            if (!_rows.ContainsKey(KeyAt(index)))
            {
                Make(index);
                changed = true;
            }
        }

        if (kept >= 0 && !_rows.ContainsKey(KeyAt(kept)))
        {
            Make(kept);
            _rows[KeyAt(kept)].Live = false;
            changed = true;
        }

        _first = first;
        _last = last;
        if (changed)
        {
            Relink();
            Invalidation.MarkMaterialized(_tree, _box);
        }

        return changed;
    }

    /// <inheritdoc/>
    public void AfterLayout()
    {
        if (!_tree.Nodes.IsAlive(_box) || !_tree.Nodes.GetRef(_box).Layout.WasLaidOut)
        {
            return;
        }

        // The container around a list as long as its rows moves in place of its box (UiTree.MoveToHeldPlaces).
        if (Unlimited)
        {
            return;
        }

        // A move by index whose row is laid out now: the position again, with the row's measured length.
        if (!KeepEnd() && _hasPending && _rows.TryGetValue(_pendingKey!, out Row? target) && target.Live)
        {
            PlaceIndex(target.Index, _pendingAlign);
            _hasPending = false;
        }

        float offset = Math.Max(0, AnchorOffset());
        Vector2 now = _state.Scroll.OffsetValue;
        Vector2 next = OnAxis(offset);
        if (next != now)
        {
            _ = _state.Scroll.Correct(next);
        }

        _lastOffset = offset;
    }

    /// <inheritdoc/>
    public void NotePosition()
    {
        if (Unlimited && _tree.Nodes.IsAlive(_box))
        {
            NoteShown();
            return;
        }

        SyncAnchor();
        FollowAtEnd();
        WriteVisibleRange(_lastOffset, _lastOffset + ViewportLength());
        if (_options.StickyParent is not null)
        {
            PlaceSticky(_lastOffset);
        }

        // An item change can leave the offset past the new scroll range: the clamp writes the same offset, so no frame comes, and
        // the anchor moves onto rows not made. The next frame makes them.
        IndexRange shown = _state.ShownRange;
        if (_count > 0 && shown.Count > 0 && (shown.Start < _first || shown.End - 1 > _last) && _tree.Nodes.IsAlive(_box))
        {
            _changed = true;
            Invalidation.MarkMaterialized(_tree, _box);
        }
    }

    /// <inheritdoc/>
    public NodeHandle Overlay => _overlay;

    /// <inheritdoc/>
    public void SetOverlay(NodeHandle node)
    {
        _overlay = node;
        ref UiNode n = ref _tree.Nodes.GetRef(node);
        _tree.SetStyle(node, _tree.WrittenStyleOf(node) with { Position = Position.Absolute, Hidden = true });

        // Before the box's pinned children, where Relink puts it, so that the order of drawing and of hits is the same before the
        // first relink and after it: the bars over the overlay.
        NodeHandle previous = default;
        for (
            NodeHandle child = _tree.Nodes.GetRef(_box).FirstChild;
            !child.IsNone && !IsPinnedChild(child);
            child = _tree.Nodes.GetRef(child).NextSibling
        )
        {
            previous = child;
        }

        _tree.InsertAfter(_box, previous, node);
    }

    /// <inheritdoc/>
    public void PlaceOverlay(Rect? rect)
    {
        if (_overlay.IsNone || !_tree.Nodes.IsAlive(_overlay))
        {
            return;
        }

        LayoutStyle style = _tree.WrittenStyleOf(_overlay);
        LayoutStyle placed;
        if (rect is not { } r)
        {
            if (style.Hidden)
            {
                return;
            }

            placed = style with { Hidden = true };
        }
        else
        {
            // The rectangle is in the box's border box; an absolute position starts at its padding box, inside the border
            // the layout gave whole pixels (row W3).
            ref UiNode box = ref _tree.Nodes.GetRef(_box);
            float left = r.X - box.Layout.Border.Left - box.Layout.Style.ScrollbarGutterLeft;
            float top = r.Y - box.Layout.Border.Top;
            placed = style with
            {
                Hidden = false,
                Inset = new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(left),
                    LengthPercentageAuto.Px(top),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                Width = Length.Px(r.Width),
                Height = Length.Px(r.Height),
            };
        }

        _tree.SetStyle(_overlay, placed);
    }

    /// <inheritdoc/>
    public void ScrollEnded() { }

    /// <inheritdoc/>
    public bool Draws(NodeHandle row)
    {
        // A row that stays at the start is drawn after the others, at its place there (WindowFrames.DrawSticky).
        if (!_rowOf.TryGetValue(row, out Row? r) || !r.Live || r.Stuck)
        {
            return false;
        }

        // The container around the list can have moved since the rows that show were read: the clip of the boxes cuts the others.
        if (Unlimited)
        {
            return true;
        }

        float offset = OffsetOnAxis(_state.Scroll.OffsetValue);
        float start = PositionOf(r.Index);
        return start < offset + ViewportLength() && start + LengthOf(r.Index) > offset;
    }

    /// <inheritdoc/>
    public void ScrollToIndex(int index, ScrollAlign align)
    {
        if ((uint)index >= (uint)_count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is an index of the list's items.");
        }

        bool measured = _rows.TryGetValue(KeyAt(index), out Row? row) && row.Live;
        if (Unlimited)
        {
            _hasPending = !measured;
            _pendingKey = KeyAt(index);
            _pendingAlign = align;
            MoveAround(index, align);
            _tree.WindowOf(_box).NoteWork();
            return;
        }

        _state.Scroll.NoteIndexMove();
        SyncAnchor();
        PlaceIndex(index, align);
        _hasPending = !measured;
        _pendingKey = KeyAt(index);
        _pendingAlign = align;
        if (_hasPending)
        {
            // A row that is not laid out is where the app wants the list, also when the position does not move for it: before the first
            // layout, whose lengths are not known. Shown at the end, it makes the list follow again (FollowAtEnd).
            StopAtEnd();
        }

        float offset = AnchorOffset();
        _movingByIndex = true;
        try
        {
            _ = _state.Scroll.SetOffset(OnAxis(offset), ScrollSource.App);
        }
        finally
        {
            _movingByIndex = false;
        }

        _lastOffset = offset;
        _tree.WindowOf(_box).NoteWork();
    }

    /// <inheritdoc/>
    public bool PositionIsValue => false;

    /// <inheritdoc/>
    public bool RevealRow(NodeHandle row)
    {
        if (!_rowOf.TryGetValue(row, out Row? r))
        {
            return false;
        }

        // A row laid out in a list whose rows stay at the start comes out from under them first; the node is then brought into
        // view as any node is.
        if (r.Live)
        {
            if (_options.StickyParent is not null)
            {
                ScrollToIndex(r.Index, ScrollAlign.Nearest);
            }

            return false;
        }

        ScrollToIndex(r.Index, ScrollAlign.Nearest);
        return true;
    }

    /// <inheritdoc/>
    public void KeepPlace()
    {
        _keepsPlace = true;
        _focusIndexKept = -1;
        for (NodeHandle at = _tree.WindowOf(_box).Focus.Focused; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (_rowOf.TryGetValue(at, out Row? row))
            {
                _focusIndexKept = row.Index;
                break;
            }
        }
    }

    // The change of the items that KeepPlace told of ended: the anchor comes from the scroll offset, which did not move, and the
    // focus goes to the row at its index, without a scroll. Returns false when the change does not keep the place.
    private bool PlaceKept()
    {
        if (!_keepsPlace)
        {
            return false;
        }

        _keepsPlace = false;
        _lastOffset = float.NaN;
        SyncAnchor();
        if (_count > 0)
        {
            SetAnchorKey();
        }

        return true;
    }

    // After PlaceKept, once the rows are linked: the focus that was in a row goes to the row now at its index.
    private void FocusKept()
    {
        int index = _focusIndexKept;
        _focusIndexKept = -1;
        if (index < 0 || _count == 0 || !Scope.IsAlive(_rowsOwner))
        {
            return;
        }

        index = Math.Min(index, _count - 1);
        bool made = !_rows.TryGetValue(KeyAt(index), out Row? row);
        if (made)
        {
            Make(index);
            row = _rows[KeyAt(index)];
            Relink();
        }

        if (_tree.Nodes.IsAlive(row!.Node) && _tree.WindowOf(row.Node).Focus is var focus && !Within(focus.Focused, row.Node))
        {
            if (focus.Focus(row.Node) || focus.FocusFirstIn(row.Node) || focus.FocusAnyIn(row.Node))
            {
                focus.ForgetReveal();
            }
        }
    }

    // Whether a node is a node or below it.
    private bool Within(NodeHandle node, NodeHandle root)
    {
        for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
        {
            if (at == root)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public bool FocusIndex(int index, ScrollAlign align)
    {
        // In a batch: an effect that reads the offset, or a handler of the focus, can change the items, which waits until the row is
        // made and has the focus (Issue #1168).
        ReactiveRuntime.EnterBatch();
        try
        {
            return FocusRow(index, align);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    private bool FocusRow(int index, ScrollAlign align)
    {
        ScrollToIndex(index, align);
        if (!Scope.IsAlive(_rowsOwner))
        {
            return false;
        }

        bool made = !_rows.TryGetValue(KeyAt(index), out Row? row);
        if (made)
        {
            Make(index);
            row = _rows[KeyAt(index)];
            Relink();
            Invalidation.MarkMaterialized(_tree, _box);
        }

        // A row whose own node takes the focus takes it also when it is no stop of Tab: a list box's rows but one are none, as Tab
        // stops once in the list (design §13.1, "Focus and Tab"). So does a part of a row whose parts are all none.
        if (
            _tree.Nodes.IsAlive(row!.Node)
            && _tree.WindowOf(row.Node).Focus is var focus
            && (focus.Focus(row.Node) || focus.FocusFirstIn(row.Node) || focus.FocusAnyIn(row.Node))
        )
        {
            return true;
        }

        // A row made for the focus that takes none goes at once: until the next Materialize it is outside the range, unlaid out, and
        // the accessibility tree would read it there. The scroll above makes it again in the range.
        if (made)
        {
            Drop(_order.IndexOf(row));
            Relink();
        }

        return false;
    }

    /// <inheritdoc/>
    public bool MaterializeBeyond(NodeHandle row, NodeHandle next, bool backward)
    {
        if (!_rowOf.TryGetValue(row, out Row? from) || !Scope.IsAlive(_rowsOwner))
        {
            return false;
        }

        int step = backward ? -1 : 1;
        int stop = next.IsNone || !_rowOf.TryGetValue(next, out Row? to) ? (backward ? -1 : _count) : to.Index;
        float length = 0;
        bool made = false;
        for (int index = from.Index + step; index != stop && index >= 0 && index < _count; index += step)
        {
            // A grid makes whole lines, up to the line one cache extent past the row's.
            if (_tiles is not null && Math.Abs(PositionOf(index) - PositionOf(from.Index)) > _options.CacheExtent)
            {
                break;
            }

            if (_rows.ContainsKey(KeyAt(index)))
            {
                continue;
            }

            Make(index);
            made = true;
            length += LengthOf(index) + _gap;
            if (_tiles is null && length >= _options.CacheExtent)
            {
                break;
            }
        }

        if (made)
        {
            Relink();
            Invalidation.MarkMaterialized(_tree, _box);
        }

        return made;
    }

    // Puts the anchor where an alignment puts a row: the row at the position the alignment gives, and how far into it.
    private void PlaceIndex(int index, ScrollAlign align)
    {
        if (!EstimateKnown)
        {
            // No row has a length yet: the row itself, which is measured first and placed again (AfterLayout).
            _anchor = index;
            _shift = 0;
            _anchorUnmeasured = false;
            SetAnchorKey();
            return;
        }

        if (TargetOf(index, align, AnchorOffset(), ViewportLength()) is { } target)
        {
            PlaceAt(target);
        }
    }

    // The position that shows a row as an alignment says, in a viewport of a length at a position; null when the nearest shows it
    // already.
    private float? TargetOf(int index, ScrollAlign align, float offset, float view)
    {
        float start = PositionOf(index);
        float length = LengthOf(index);

        // The rows that would stay at the start over the row take that much of the viewport's start.
        float stack = _options.StickyParent is { } parentOf ? StackOver(parentOf, index) : 0;
        if (align == ScrollAlign.Nearest)
        {
            if (start >= offset + stack && start + length <= offset + view)
            {
                return null;
            }

            align = start < offset + stack || length > view - stack ? ScrollAlign.Top : ScrollAlign.Bottom;
        }

        float target = align switch
        {
            ScrollAlign.Top => start - stack,
            ScrollAlign.Center => start - ((view - length) / 2),
            _ => start + length - view,
        };

        // Parts of the page before a list as long as its rows can show over its first row.
        return Unlimited ? target : Math.Max(0, target);
    }

    // Puts the anchor on the row at a position, and how far into it.
    private void PlaceAt(float offset)
    {
        _anchor = IndexAt(offset);
        _shift = offset - PositionOf(_anchor);
        SetAnchorKey();
    }

    // One update of the items, with no computation reading what the rows read: their own effects follow their signals.
    private void Update(IReadOnlyList<T> items)
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        FocusManager focus = _tree.WindowOf(_box).Focus;
        focus.HoldMoves();
        try
        {
            Reconcile(items);
            if (TriedStyles.IsActive)
            {
                _tree.TellItemsChanged(_box, key => key is TKey wanted && TryIndexOf(wanted, out _));
            }
        }
        finally
        {
            focus.ReleaseMoves();
            ReactiveRuntime.Current = running;
        }
    }

    // The new items: their keys and indices first, which throws before anything changes when a key comes twice; then the rows whose
    // keys stay take their items and indices, the others go, the lengths of the keys gone are dropped, and the anchor follows its key
    // or takes the row at its index (design §3.4, "When the anchor row goes").
    private void Reconcile(IReadOnlyList<T> items)
    {
        if (items is IKeyedItems<TKey> keyed)
        {
            TakeKeyed(items, keyed);
            return;
        }

        // The keys go to the array of the next order, which changes places with this one, as For's do: an update allocates nothing.
        int count = items.Count;
        if (_nextKeys.Length < count)
        {
            _nextKeys = new TKey[Math.Max(count, _nextKeys.Length * 2)];
        }

        TKey[] keys = _nextKeys;
        _nextIndexOf.Clear();
        for (int j = 0; j < count; j++)
        {
            TKey key = _key(items[j]);
            if (!_nextIndexOf.TryAdd(key, j))
            {
                _nextIndexOf.Clear();
                throw new InvalidOperationException($"The items of a virtualized list have a key each; the key '{key}' comes twice.");
            }

            keys[j] = key;
        }

        if (_options.ExtentOf is { } extentOf)
        {
            ReadExtents(extentOf, count);
        }

        (_indexOf, _nextIndexOf) = (_nextIndexOf, _indexOf);
        int oldCount = _count;
        (_keys, _nextKeys) = (keys, _keys);
        Array.Clear(_nextKeys, 0, Math.Min(oldCount, _nextKeys.Length));
        IKeyedItems<TKey>? before = _keyed;
        _keyed = null;
        TakeItems(items, oldCount, before, _nextIndexOf);
    }

    // The items know their keys, so nothing is read from each of them; the index of the items before is let go.
    private void TakeKeyed(IReadOnlyList<T> items, IKeyedItems<TKey> keyed)
    {
        if (_options.ExtentOf is { } extentOf)
        {
            ReadExtents(extentOf, items.Count);
        }

        (IKeyedItems<TKey>? before, Dictionary<TKey, int> indexBefore, int oldCount) = (_keyed, _indexOf, _count);
        _keyed = keyed;
        if (before is null)
        {
            (_keys, _nextKeys, _indexOf, _nextIndexOf) = ([], [], [], []);
        }

        TakeItems(items, oldCount, before, indexBefore);
    }

    // The items whose keys and indices are known by now (Reconcile): the rows, the lengths, and the anchor follow them.
    private void TakeItems(IReadOnlyList<T> items, int oldCount, IKeyedItems<TKey>? before, Dictionary<TKey, int> indexBefore)
    {
        int count = items.Count;
        _items = items;
        _count = count;
        if (KnowsEnd)
        {
            NoteItems(oldCount, before, indexBefore);
            NoteGrowing();
        }

        // The places of the rows that stay at the start name indices of the items before: none until the next placing.
        _stickyCount = 0;
        foreach (Row row in _order)
        {
            row.Stuck = false;
        }

        for (int i = _order.Count - 1; i >= 0; i--)
        {
            Row row = _order[i];
            if (TryIndexOf(row.Key, out int index))
            {
                row.Index = index;
                T item = items[index];
                if (default(T) is not null || !ReferenceEquals(row.Item, item))
                {
                    row.Item = item;
                    row.Value.Set(item);
                }
            }
            else
            {
                _tree.WindowOf(row.Node).Focus.Lose(row.Node);
                Drop(i);
            }
        }

        _gone.Clear();
        foreach (TKey key in _lengths.Keys)
        {
            if (!TryIndexOf(key, out _))
            {
                _gone.Add(key);
            }
        }

        foreach (TKey key in _gone)
        {
            _ = _lengths.Remove(key);
        }

        _gone.Clear();
        RebuildLengths();
        _tiles?.Reset(count, _options.Tiles!.FullLine, _extents.AsSpan(0, count));

        // A move by index whose item went has no row to place.
        if (_hasPending && !TryIndexOf(_pendingKey!, out _))
        {
            _hasPending = false;
        }

        // A change that keeps the place takes it from the offset (KeepPlace), not from the anchor's key.
        bool kept = PlaceKept();
        if (!kept && _hasAnchorKey && TryIndexOf(_anchorKey!, out int anchor))
        {
            _anchor = anchor;
        }
        else if (!kept)
        {
            _anchor = Math.Clamp(_anchor, 0, Math.Max(0, count - 1));
            _shift = 0;
            SetAnchorKey();
        }

        Relink();
        _changed = true;
        if (_tree.Nodes.IsAlive(_box))
        {
            Invalidation.MarkMaterialized(_tree, _box);
        }

        FocusKept();
    }

    // The key and the item at an index.
    private TKey KeyAt(int index) =>
        _list is not null ? _list.KeyAt(index)
        : _keyed is not null ? _keyed.KeyAt(index)
        : _keys[index];

    // The index of a key among items that are no list signal's.
    private bool TryIndexOf(TKey key, out int index) => _keyed is not null ? _keyed.TryIndexOf(key, out index) : _indexOf.TryGetValue(key, out index);

    private T ItemAt(int index) => _list is null ? _items[index] : _list[index];

    /// <inheritdoc/>
    void IListSpliceListener.Removing(int start, int count)
    {
        BeginSplice();
        NoteRemoving(start, count);
        ListSignal<T, TKey> list = _list!;

        // The measured lengths of the rows removed, kept by key until the batch ends (question 17).
        if (Extent is null && !GivesExtents && _spliceLengths.MeasuredRows > 0)
        {
            LengthTree.Reader lengths = _spliceLengths.From(start);
            ListSignal<T, TKey>.Reader keys = list.From(start);
            for (int j = 0; j < count; j++)
            {
                float length = lengths.Next();
                TKey key = keys.Next(out _);
                if (!float.IsNaN(length))
                {
                    _ = _removedLengths.TryAdd(key, length);
                }
            }
        }

        _tiles?.Remove(start, count);
        _spliceLengths.Remove(start, count);
        _count -= count;
        int end = start + count;
        foreach (Row row in _order)
        {
            if (row.Index >= end)
            {
                row.Index -= count;
            }
            else if (row.Index >= start)
            {
                row.Index = -1;
                row.Live = false;
                row.Sticky = false;
                _goneRows++;
            }
        }

        if (_anchor >= end)
        {
            _anchor -= count;
        }
        else if (_anchor >= start)
        {
            if (!_anchorLost)
            {
                _anchorLost = true;
                _lostShift = _shift;
            }

            _anchor = start;
            _shift = 0;
        }

        Spliced();
    }

    /// <inheritdoc/>
    void IListSpliceListener.Inserted(int start, int count)
    {
        BeginSplice();
        NoteInserted(start, count);
        _spliceLengths.Insert(start, count);
        _tiles?.Insert(start, count, _options.Tiles!.FullLine);
        _count += count;
        foreach (Row row in _order)
        {
            if (row.Index >= start)
            {
                row.Index += count;
            }
        }

        if (_anchor > start || (!_anchorLost && _anchor == start && _count > count))
        {
            _anchor += count;
        }

        // A key removed earlier in the batch and put back takes its row, its scope kept, and its measured length again.
        if (_goneRows > 0 || _removedLengths.Count > 0)
        {
            ListSignal<T, TKey>.Reader keys = _list!.From(start);
            for (int j = 0; j < count; j++)
            {
                TKey key = keys.Next(out T item);
                if (_removedLengths.Count > 0 && _removedLengths.TryGetValue(key, out float length))
                {
                    _spliceLengths.Set(start + j, length);
                    _tiles?.SetLength(start + j, length);
                    _ = _removedLengths.Remove(key);
                }

                if (_goneRows > 0 && _rows.TryGetValue(key, out Row? row) && row.Index < 0)
                {
                    row.Index = start + j;
                    _goneRows--;
                    if (default(T) is not null || !ReferenceEquals(row.Item, item))
                    {
                        row.Item = item;
                        row.Value.Set(item);
                    }
                }
            }
        }

        Spliced();
    }

    // The first splice of a batch notes the anchor before it, at the position the scroll state holds.
    private void BeginSplice()
    {
        if (_batchOpen)
        {
            return;
        }

        SyncAnchor();
        _batchOpen = true;
        _anchorBeforeBatch = _anchor;
        _countBeforeBatch = _count;
    }

    // After a splice: the places of the rows that stay at the start name indices from before it, and the rows are laid out again.
    private void Spliced()
    {
        _stickyCount = 0;
        foreach (Row row in _order)
        {
            row.Stuck = false;
        }

        _changed = true;
        if (_tree.Nodes.IsAlive(_box))
        {
            Invalidation.MarkMaterialized(_tree, _box);
        }
    }

    // The end of a batch of splices, in the effect that reads the list: the rows whose keys did not come back go, the lengths kept
    // for them are dropped, and the anchor follows its key or takes the index it had before the batch (questions 4, 17, and 18).
    private void Settle(IReadOnlyList<T> items)
    {
        _ = items;
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        FocusManager focus = _tree.WindowOf(_box).Focus;
        focus.HoldMoves();
        try
        {
            if (_goneRows > 0)
            {
                for (int i = _order.Count - 1; i >= 0; i--)
                {
                    Row row = _order[i];
                    if (row.Index < 0)
                    {
                        _tree.WindowOf(row.Node).Focus.Lose(row.Node);
                        Drop(i);
                    }
                }

                _goneRows = 0;
            }

            if (_removedLengths.Count > 0)
            {
                _removedLengths = new SegmentedHashMap<TKey, float>();
            }

            if (PlaceKept())
            {
                _anchorLost = false;
            }
            else if (_anchorLost)
            {
                int at = _hasAnchorKey ? _list!.IndexOf(_anchorKey!) : -1;
                if (at >= 0)
                {
                    _anchor = at;
                    _shift = _lostShift;
                }
                else
                {
                    _anchor = Math.Clamp(_anchorBeforeBatch, 0, Math.Max(0, _count - 1));
                    _shift = 0;
                    SetAnchorKey();
                }

                _anchorLost = false;
            }
            else if (!_hasAnchorKey || _count == 0)
            {
                _anchor = Math.Clamp(_anchor, 0, Math.Max(0, _count - 1));
                SetAnchorKey();
            }

            // A move by index whose item went has no row to place.
            if (_hasPending && _list!.IndexOf(_pendingKey!) < 0)
            {
                _hasPending = false;
            }

            NoteBatch();
            NoteGrowing();
            _batchOpen = false;
            Relink();
            _changed = true;
            if (_tree.Nodes.IsAlive(_box))
            {
                Invalidation.MarkMaterialized(_tree, _box);
            }

            if (TriedStyles.IsActive)
            {
                _tree.TellItemsChanged(_box, key => key is TKey wanted && _list!.IndexOf(wanted) >= 0);
            }

            // Last, so that a length that throws leaves the list whole: a row whose length was not read takes the others' mean until
            // the next batch.
            if (_options.ExtentOf is { } extentOf && _count > 0)
            {
                ReadInserted(extentOf);
            }

            FocusKept();
        }
        finally
        {
            focus.ReleaseMoves();
            ReactiveRuntime.Current = running;
        }
    }

    // The range of indices to lay out: those whose rows meet the viewport with the cache extent before and after it, at the anchor's
    // position. With no length known for a row not measured, the anchor's row alone, which the next round measures. A later round
    // makes at least twice as many rows more than the one before on a side that grows, so that rows much shorter than their estimate
    // fill the range in a number of rounds that grows with the logarithm of the shortfall.
    private (int First, int Last) Wanted(int round)
    {
        if (!EstimateKnown)
        {
            return (_anchor, _anchor);
        }

        float cache = _options.CacheExtent;
        float from = Unlimited ? _shownStart : AnchorOffset();
        float to = Unlimited ? _shownEnd : from + ViewportLength();
        int first = IndexAt(Math.Max(0, from - cache));
        int last = IndexAt(Math.Max(0, to + cache));
        if (round > 0 && _last >= 0)
        {
            int more = 1 << Math.Min(round - 1, 20);
            if (last > _last)
            {
                last = Math.Min(_count - 1, Math.Max(last, _last + more));
            }

            if (first < _first)
            {
                first = Math.Max(0, Math.Min(first, _first - more));
            }
        }

        // A grid makes whole lines: from the start of the first one to the end of the last.
        if (_tiles is not null)
        {
            first = _tiles.LineOf(first).Start;
            last = _tiles.LineOf(last).End - 1;
        }

        return (first, last);
    }

    // The row at such a position.
    private int IndexAt(float position)
    {
        if (_count == 0)
        {
            return 0;
        }

        if (_tiles is not null)
        {
            return _tiles.IndexAt(position);
        }

        if (Extent is { } fixedExtent)
        {
            return Math.Clamp((int)(position / (fixedExtent + _gap)), 0, _count - 1);
        }

        if (_list is not null)
        {
            // The tree finds the row in the logarithm of the count; the steps after it make the answer the binary search's below,
            // which compares the positions in float. One walk gives the row's position and the next row's.
            float estimate = Estimate;
            int at = _spliceLengths.IndexAt(position, estimate, _gap);
            while (true)
            {
                if (at + 1 >= _count)
                {
                    while (at > 0 && PositionOf(at) > position)
                    {
                        at--;
                    }

                    return at;
                }

                (double measured, int rows) = _spliceLengths.SumBeforeTwo(at, out (double Length, int Rows) next);
                if (at > 0 && PositionFrom(at, measured, rows, estimate) > position)
                {
                    at--;
                    while (at > 0 && PositionOf(at) > position)
                    {
                        at--;
                    }

                    return at;
                }

                if (PositionFrom(at + 1, next.Length, next.Rows, estimate) > position)
                {
                    return at;
                }

                at++;
            }
        }

        int low = 0;
        int high = _count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) >> 1;
            if (PositionOf(middle) <= position)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <inheritdoc/>
    public float LengthOf(int index)
    {
        if (_tiles is not null)
        {
            return _tiles.LengthOf(index);
        }

        if (Extent is { } fixedExtent)
        {
            return fixedExtent;
        }

        float measured = _list is null ? _extents[index] : _spliceLengths.Get(index);
        return float.IsNaN(measured) ? Estimate : measured;
    }

    // The scroll position the anchor gives.
    private float AnchorOffset() => _count == 0 ? 0 : PositionOf(_anchor) + _shift;

    // A position the scroll state holds that the block did not write (the wheel, ScrollTo) gives a new anchor: the row at it, and how
    // far into that row it is.
    private void SyncAnchor()
    {
        float offset = OffsetOnAxis(_state.Scroll.OffsetValue);
        if (offset == _lastOffset)
        {
            return;
        }

        _lastOffset = offset;
        if (_count == 0)
        {
            _anchor = 0;
            _shift = 0;
            _hasAnchorKey = false;
            return;
        }

        if (!EstimateKnown)
        {
            // The first row is measured first, and the position kept until a row is at it (Materialize).
            _anchor = 0;
            _shift = offset;
            _anchorUnmeasured = true;
            SetAnchorKey();
            return;
        }

        PlaceAt(offset);
    }

    private void SetAnchorKey()
    {
        _hasAnchorKey = _count > 0;
        _anchorKey = _hasAnchorKey ? KeyAt(_anchor) : default;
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

    // The rows that show from a position to another: from the row at the first to the last that starts before the second.
    private void WriteVisibleRange(float offset, float end)
    {
        if (_count == 0)
        {
            _state.SetVisibleRange(default);
            return;
        }

        int first = IndexAt(offset);
        int last = IndexAt(end);
        if (last > first && PositionOf(last) >= end)
        {
            last--;
        }
        else if (_tiles is not null)
        {
            // A grid's line at the end shows whole: up to its last item (the line before it ends with the item before its first).
            last = _tiles.LineOf(last).End - 1;
        }

        _state.SetVisibleRange(new IndexRange(first, last + 1));
    }

    // A row outside the range stays while it holds the focus, the pointer's capture, or a drag's source, or while its KeepAlive
    // signal is true (design §3.4, "The rows that leave the range").
    private bool Held(Row row)
    {
        UiWindow window = _tree.WindowOf(row.Node);
        NodeHandle focused = window.Focus.Focused;
        return (_tree.Nodes.IsAlive(focused) && _tree.IsInSubtree(focused, row.Node))
            || window.HoldsPointer?.Invoke(row.Node) == true
            || _tree.KeepsAlive(row.Node);
    }

    // A new row for an index, in a scope of its own under the rows' owner, with the tree as the current one. A render that throws, or
    // that returns a node the box cannot take, is reported, and the row is the error node.
    private void Make(int index)
    {
        T item = ItemAt(index);

        // The row's item and place are the block's, not state of the row: made with no key, they are never kept by a hot reload.
        Signal<T> value = new(item, null);
        Element element = default;
        UiTree? previousTree = UiTree.Current;
        if (!Scope.TryEnter(_rowsOwner, out ScopeRef previousScope))
        {
            throw new InvalidOperationException("The scope of VirtualFor was disposed.");
        }

        UiTree.Current = _tree;
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        ScopeHandle scope;
        Signal<int>? asked = null;
        VirtualRowIndex.Making outer = VirtualRowIndex.Begin(index);
        if (KeptSignals.IsActive)
        {
            HotReloadKeys.NextIsRow("VirtualFor row", _key(item), 0);
        }

        try
        {
            scope = Scope.Create(
                () =>
                {
                    try
                    {
                        element = _render(value);
                        ErrorNode.Verify(_tree, element, "A row of VirtualFor must return a node of the same tree with no parent.", _box);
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
            asked = VirtualRowIndex.End(outer);
            ReactiveRuntime.Current = running;
            UiTree.Current = previousTree;
            Scope.Exit(previousScope);
        }

        // The row's node is found by its item's key when a hot reload puts the focus and the scroll back (design §2.13, "フォーカス、キャレット、スクロール").
        if (HotReloadPlaces.KeepsRows)
        {
            HotReloadPlaces.MarkRow(_tree, element.Node, _key(item), 0);
        }

        var row = new Row(KeyAt(index), element.Node, scope, value, item)
        {
            Index = index,
            Live = true,
            IndexSignal = asked,
        };
        _rows[row.Key] = row;
        _rowOf[row.Node] = row;
        _order.Add(row);
    }

    // Takes a row out of the block; Relink takes it out of the box, and its scope is disposed then.
    private void Drop(int at)
    {
        Row row = _order[at];
        _order.RemoveAt(at);
        _ = _rows.Remove(row.Key);
        _ = _rowOf.Remove(row.Node);
        _dropped.Add(row);
    }

    // The box's children become the rows in the order of their indices: every child is taken out in one pass and put back after
    // the one before it, which walks no siblings. The rows dropped are disposed with the box already without them.
    private void Relink()
    {
        if (!_tree.Nodes.IsAlive(_box))
        {
            return;
        }

        _order.Sort(static (a, b) => a.Index.CompareTo(b.Index));

        // One exchange of rows is one change for the readers of what an action can do: with the focus in a row, each link taken
        // and made is on a reader's route (design §7, "The notices that make a reader read again").
        ReactiveRuntime.EnterBatch();
        try
        {
            for (NodeHandle child = _tree.Nodes.GetRef(_box).FirstChild; !child.IsNone; child = _tree.Nodes.GetRef(child).NextSibling)
            {
                if (IsPinnedChild(child))
                {
                    _pinned.Add(child);
                }
            }

            _tree.DetachChildren(_box);
            foreach (Row row in _dropped)
            {
                Scope.Dispose(row.Scope);
            }

            _dropped.Clear();
            NodeHandle previous = default;
            foreach (Row row in _order)
            {
                if (_tree.Nodes.IsAlive(row.Node))
                {
                    _tree.InsertAfter(_box, previous, row.Node);
                    previous = row.Node;
                }
            }

            if (!_overlay.IsNone && _tree.Nodes.IsAlive(_overlay))
            {
                _tree.InsertAfter(_box, previous, _overlay);
                previous = _overlay;
            }

            // The pinned children last, in their order, so that they draw and hit over the rows (design §13.1, "The scroll group").
            foreach (NodeHandle pinned in _pinned)
            {
                _tree.InsertAfter(_box, previous, pinned);
                previous = pinned;
            }
        }
        finally
        {
            _pinned.Clear();
            ReactiveRuntime.ExitBatch();
        }
    }

    // Whether a child of the box is one of its pinned children (LayoutStyle.Pinned), such as its scroll bars: not a row, made or
    // dropped, whose template may pin it too, and not the overlay.
    private bool IsPinnedChild(NodeHandle child)
    {
        if (child == _overlay || !_tree.Nodes.GetRef(child).Layout.Style.Pinned || _rowOf.ContainsKey(child))
        {
            return false;
        }

        foreach (Row row in _dropped)
        {
            if (row.Node == child)
            {
                return false;
            }
        }

        return true;
    }

    // The lengths by index from the lengths kept by key, and the trees over them.
    private void RebuildLengths()
    {
        if (_lengthTree.Length <= _count)
        {
            _extents = new float[_count];
            _lengthTree = new double[_count + 1];
            _countTree = new int[_count + 1];
        }

        Array.Fill(_extents, float.NaN, 0, _count);
        Array.Clear(_lengthTree, 0, _count + 1);
        Array.Clear(_countTree, 0, _count + 1);
        _measuredTotal = 0;
        _measuredRows = 0;
        if (Extent is not null)
        {
            return;
        }

        if (GivesExtents)
        {
            for (int i = 0; i < _count; i++)
            {
                float length = _given[i];
                _extents[i] = length;
                _lengthTree[i + 1] = length;
                _countTree[i + 1] = 1;
                _measuredTotal += length;
            }

            _measuredRows = _count;
        }
        else
        {
            // The measured rows alone, so that a new order reads no key of each item.
            foreach ((TKey key, float length) in _lengths)
            {
                if (TryIndexOf(key, out int i))
                {
                    _extents[i] = length;
                    _lengthTree[i + 1] += length;
                    _countTree[i + 1]++;
                    _measuredTotal += length;
                    _measuredRows++;
                }
            }
        }

        // Each node takes its sum to the node above it: the trees in O(n).
        for (int i = 1; i <= _count; i++)
        {
            int parent = i + (i & -i);
            if (parent <= _count)
            {
                _lengthTree[parent] += _lengthTree[i];
                _countTree[parent] += _countTree[i];
            }
        }
    }

    private void AddToTrees(int index, double length, int rows)
    {
        for (int i = index + 1; i <= _count; i += i & -i)
        {
            _lengthTree[i] += length;
            _countTree[i] += rows;
        }
    }

    // The measured lengths of the rows before an index, and their number.
    private (double Length, int Rows) SumBefore(int index)
    {
        if (_list is not null)
        {
            return _spliceLengths.SumBefore(index);
        }

        double length = 0;
        int rows = 0;
        for (int i = Math.Min(index, _count); i > 0; i -= i & -i)
        {
            length += _lengthTree[i];
            rows += _countTree[i];
        }

        return (length, rows);
    }

    // An index the app's function gives for an item: one before the item's, or -1. Another value counts as -1, so that a function
    // that gives one cannot make a walk up the chain go round.
    private static int ParentIn(Func<int, int> parentOf, int index)
    {
        int parent = parentOf(index);
        return parent >= 0 && parent < index ? parent : -1;
    }

    // ParentIn for FindSticky, which keeps the answers of one pass.
    private int AskedParent(Func<int, int> parentOf, int index)
    {
        for (int i = 0; i < _askedCount; i++)
        {
            if (_askedIndex[i] == index)
            {
                return _askedParent[i];
            }
        }

        int parent = ParentIn(parentOf, index);
        if (_askedCount < _askedIndex.Length)
        {
            _askedIndex[_askedCount] = index;
            _askedParent[_askedCount] = parent;
            _askedCount++;
        }

        return parent;
    }

    // Whether an item is below another in the chain of StickyParent.
    private bool Descends(Func<int, int> parentOf, int index, int ancestor)
    {
        int at = AskedParent(parentOf, index);
        while (at > ancestor)
        {
            at = AskedParent(parentOf, at);
        }

        return at == ancestor;
    }

    // The chain of rows that stays at the start when an item's row is at the start: the item's parents, root first, and the item
    // itself when the next item is below it (a header or a parent that is scrolled into). Written into _chain; returns its length.
    private int Chain(Func<int, int> parentOf, int index)
    {
        int length = 0;
        if (index + 1 < _count && Descends(parentOf, index + 1, index))
        {
            AddToChain(index, ref length);
        }

        for (int at = AskedParent(parentOf, index); at >= 0; at = AskedParent(parentOf, at))
        {
            AddToChain(at, ref length);
        }

        Array.Reverse(_chain, 0, length);
        return length;
    }

    private void AddToChain(int index, ref int length)
    {
        if (length == _chain.Length)
        {
            Array.Resize(ref _chain, length * 2);
        }

        _chain[length++] = index;
    }

    // The length of the rows that stay at the start over an item's row when the row is at the start: its parents' lengths.
    private float StackOver(Func<int, int> parentOf, int index)
    {
        float stack = 0;
        for (int at = ParentIn(parentOf, index); at >= 0; at = ParentIn(parentOf, at))
        {
            stack += LengthOf(at);
        }

        return stack;
    }

    // Finds the rows that stay at the start at a position, and their places (design §13.1, "The list and data group"): from the row at
    // the start, the chain of its parents, each placed after the one before it (a row of the chain starts at or before that place,
    // as the row there is the row itself or below it). The first row after a stacked row's subtree that starts before that row's
    // end pushes it up, and ends the stack. Writes the indices and places; reads the lengths the list knows now.
    private void FindSticky(Func<int, int> parentOf, float offset)
    {
        _stickyCount = 0;
        _askedCount = 0;
        if (_count == 0 || (Unlimited && !Shows))
        {
            return;
        }

        float y = offset;
        for (int depth = 0; ; depth++)
        {
            int index = IndexAt(y);
            int length = Chain(parentOf, index);
            if (depth >= length)
            {
                return;
            }

            int stuck = _chain[depth];
            float extent = LengthOf(stuck);
            float at = y;
            bool pushed = false;
            for (int next = index + 1; next < _count; next++)
            {
                float start = PositionOf(next);
                if (start >= y + extent + _gap)
                {
                    break;
                }

                if (!Descends(parentOf, next, stuck))
                {
                    at = Math.Min(y, start - _gap - extent);
                    pushed = true;
                    break;
                }
            }

            // The end of a list as long as its rows can show under the viewport's start: it pushes the rows out as the next one does.
            if (Unlimited && !pushed && ContentLength() - extent < y)
            {
                at = ContentLength() - extent;
                pushed = true;
            }

            if (_stickyCount == _stickyIndex.Length)
            {
                Array.Resize(ref _stickyIndex, _stickyCount * 2);
                Array.Resize(ref _stickyAt, _stickyCount * 2);
            }

            _stickyIndex[_stickyCount] = stuck;
            _stickyAt[_stickyCount] = at;
            _stickyCount++;
            if (pushed)
            {
                return;
            }

            y += extent;
        }
    }

    // Before the layout pass: makes the rows that stay at the start at the anchor's position, and marks them to be laid out and kept.
    // Returns whether a row was made or changed its mark.
    private bool MakeSticky(int first, int last)
    {
        bool changed = false;
        foreach (Row row in _order)
        {
            row.Sticky = false;
        }

        FindSticky(_options.StickyParent!, Unlimited ? Math.Clamp(_shownStart, 0, RowsLength) : AnchorOffset());
        for (int slot = 0; slot < _stickyCount; slot++)
        {
            int index = _stickyIndex[slot];
            if (!_rows.TryGetValue(KeyAt(index), out Row? row))
            {
                Make(index);
                row = _rows[KeyAt(index)];
                row.Live = index >= first && index <= last;
                changed = true;
            }

            row.Sticky = true;
        }

        foreach (Row row in _order)
        {
            changed |= row.Sticky != row.WasSticky;
            row.WasSticky = row.Sticky;
        }

        return changed;
    }

    // After the layout pass, and after a scroll with none: the rows that stay at the start at the position, with the lengths
    // measured. A row that is not laid out, which the next materialization makes, is left out until then.
    private void PlaceSticky(float offset)
    {
        for (int slot = 0; slot < _stickyCount; slot++)
        {
            if (_rows.TryGetValue(KeyAt(_stickyIndex[slot]), out Row? before))
            {
                before.Stuck = false;
            }
        }

        FindSticky(_options.StickyParent!, offset);
        int kept = 0;
        for (int slot = 0; slot < _stickyCount; slot++)
        {
            int index = _stickyIndex[slot];
            if (_rows.TryGetValue(KeyAt(index), out Row? row) && (row.Live || row.Sticky))
            {
                row.Stuck = true;
                _stickyIndex[kept] = index;
                _stickyAt[kept] = _stickyAt[slot];
                kept++;
            }
        }

        _stickyCount = kept;

        // The accessibility tree needs no mark here for the rows' boxes (UiTree.StuckShiftOf). A shift changes with a scroll, which
        // marks the box's node, or with a change in the rows, whose mark makes the box's node again (Invalidation.MarkDirty): both
        // write all the rows' boxes again.
    }

    // The block goes away: the focus inside its rows is lost, the rows leave the box in one pass, and the box is no list any more.
    private void Teardown()
    {
        _list?.RemoveListener(this);

        // The state can outlive the list, and can be another list's already (Issue #1168).
        if (ReferenceEquals(_state.Host, this))
        {
            Leave();
            _state.Host = null;
            _state.SetEnd(false, 0);
        }

        if (!_tree.Nodes.IsAlive(_box))
        {
            return;
        }

        _tree.DropChildren(_box);
        _tree.SetVirtualHost(_box, null);
    }

    // A row made: its key, node, scope, and item's signal; its index now, and whether it is laid out or only kept.
    private sealed class Row(TKey key, NodeHandle node, ScopeHandle scope, Signal<T> value, T item)
    {
        public TKey Key { get; } = key;

        public NodeHandle Node { get; } = node;

        public ScopeHandle Scope { get; } = scope;

        public Signal<T> Value { get; } = value;

        public T Item { get; set; } = item;

        // The index now, -1 for a row whose item left; a row whose render asked for its index (VirtualRowIndex.Ask) has it in a signal
        // too, which each write of an index of 0 or more sets (an equal one notifies nobody).
        public int Index
        {
            get;
            set
            {
                field = value;
                if (value >= 0)
                {
                    IndexSignal?.Set(value);
                }
            }
        }

        public Signal<int>? IndexSignal { get; init; }

        public bool Live { get; set; }

        // Whether the row is made and laid out to stay at the viewport's start (MakeSticky), and whether it is placed there now
        // (PlaceSticky), drawn after the others.
        public bool Sticky { get; set; }

        public bool Stuck { get; set; }

        public bool WasSticky { get; set; }
    }
}
