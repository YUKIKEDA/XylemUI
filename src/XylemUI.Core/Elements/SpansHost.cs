namespace XylemUI;

/// <summary>
/// The items of one strip of spans (<see cref="ElementExtensions.VirtualSpans"/>, design §3.4, "列をまたぐ項目"): the strip's node, the
/// list whose rows it is in, each item's place across, and the items made now. The strip makes the items whose span meets its range,
/// the list's visible part across and its <see cref="VirtualOptions.CacheExtent"/> before and after it, less the frozen columns'
/// part, in the strip's coordinates; and the items outside it that something holds (design §3.4, "2 軸の仮想化の残り"). The strip's
/// layout (<see cref="LayoutAlgorithm.Spans"/>) gives the k-th child the place of the item <see cref="IndexAt"/>(k).
/// </summary>
internal sealed class SpansHost
{
    // Written when an item kept outside the range is no longer held, so that the next window lets it go; and when the strip's place
    // in the list's content changed, so that the window finds its range again.
    private readonly Signal<int> _keptVersion = Signal.Create(0);
    private readonly Signal<int> _placeVersion = Signal.Create(0);

    // Each item's start and length by its index; the indices in the order of the starts, with the starts in that order and the
    // largest end up to each place (design §3.4, "列をまたぐ項目", the internal choice: the masonry's "そこまでの一番下"); and the ends
    // in their own order. Made again when the items change, in the same arrays while their number fits.
    private float[] _starts = [];
    private float[] _lengths = [];
    private int[] _order = [];
    private float[] _sortedStarts = [];
    private float[] _maxEnds = [];
    private float[] _sortedEnds = [];
    private int _itemCount;
    private int _placesVersion;

    // The index of each item of the last window, in the items' order, and the range it was made for.
    private int[] _indices = [];
    private int[] _nextIndices = [];
    private int _count;
    private float _low;
    private float _high;
    private int _kept;

    // The ranges of the range's start and end within which the items made stay the same (the internal choice of design §3.4): a
    // scroll that keeps both in them writes nothing. Empty until the first window.
    private float _lowAbove = float.NaN;
    private float _lowBelow = float.NaN;
    private float _highAbove = float.NaN;
    private float _highBelow = float.NaN;
    private int _windowKept = -1;
    private int _windowPlaces = -1;

    // Where the strip's border box is across in the list's content, and where the content of the table's row it is in starts there
    // (NaN when it is in none): the batch after each layout writes them.
    private float _left;
    private float _rowLeft = float.NaN;

    // The two windows a change takes in turn, as a table's row does (CellsHost).
    private object? _window;
    private object? _otherWindow;

    /// <summary>
    /// Initializes a new instance of the <see cref="SpansHost"/> class.
    /// </summary>
    /// <param name="tree">The tree of the strip.</param>
    /// <param name="node">The strip's node.</param>
    /// <param name="list">The state of the list whose rows the strip is in.</param>
    internal SpansHost(UiTree tree, NodeHandle node, VirtualListState list)
    {
        Tree = tree;
        Node = node;
        List = list;
        _left = list.SpanStripLeft;
    }

    /// <summary>
    /// Gets the tree of the strip.
    /// </summary>
    internal UiTree Tree { get; }

    /// <summary>
    /// Gets the strip's node.
    /// </summary>
    internal NodeHandle Node { get; }

    /// <summary>
    /// Gets the state of the list whose rows the strip is in.
    /// </summary>
    internal VirtualListState List { get; }

    /// <summary>
    /// Gets or sets where the strip's items start in its border box, its left padding and border, which its last layout wrote.
    /// </summary>
    internal float ContentLeft { get; set; }

    /// <summary>
    /// Gets where the last item ends, from the content box's start: the strip's width of content.
    /// </summary>
    internal float ContentEnd => _itemCount == 0 ? 0 : Math.Max(0, _maxEnds[_itemCount - 1]);

    /// <summary>
    /// Returns the index of the item of the strip's k-th child.
    /// </summary>
    /// <param name="child">The child's place among the strip's children.</param>
    /// <returns>The index, or <see cref="int.MaxValue"/> past the last.</returns>
    internal int IndexAt(int child) => child < _count ? _indices[child] : int.MaxValue;

    /// <summary>
    /// Returns where an item starts, from the strip's content box's start.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The position, in logical pixels.</returns>
    internal float StartOf(int index) => _starts[index];

    /// <summary>
    /// Returns how long an item is across.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The length, in logical pixels.</returns>
    internal float LengthOf(int index) => _lengths[index];

    /// <summary>
    /// Returns whether the strip's k-th child is an item kept outside the range, and is neither laid out nor drawn.
    /// </summary>
    /// <param name="child">The child's place among the strip's children.</param>
    /// <returns>Whether the item is kept outside the range.</returns>
    internal bool IsKeptAt(int child) => child < _count && !Meets(_indices[child], _low, _high);

    /// <summary>
    /// Returns how far the draw, the hit test, and the accessibility tree move a child of a strip's item across: one marked to stay
    /// at the visible start of its span (<see cref="ElementExtensions.PinToSpanStart"/>) by min(edge − the item's start, the item's
    /// length − the child's length), and at least 0 (design §3.4, "項目の中の子を、見えている始まりの端に留める"); the edge is the
    /// viewport's start, or the frozen columns' end when columns are frozen. Any other node is not moved.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="child">A live node with the mark.</param>
    /// <returns>The shift, in logical pixels.</returns>
    internal static float PinShiftOf(UiTree tree, NodeHandle child)
    {
        NodeHandle item = tree.Nodes.GetRef(child).Parent;
        NodeHandle strip = item.IsNone ? default : tree.Nodes.GetRef(item).Parent;
        if (strip.IsNone || tree.Nodes.GetRef(strip).Layout.Style.Algorithm is not LayoutAlgorithm.Spans { Host: { } host })
        {
            return 0;
        }

        Rect box = tree.Nodes.GetRef(item).Layout.Rect;
        float edge = host.List.Scroll.OffsetValue.X + host.FrozenEdgeValue() - host._left;
        return Math.Max(0, Math.Min(edge - box.X, box.Width - tree.Nodes.GetRef(child).Layout.Rect.Width));
    }

    /// <summary>
    /// Returns the items to make: those whose span meets the range, and those outside it that the strip holds now (design §3.4, "2
    /// 軸の仮想化の残り"), in the items' order. A scroll that keeps the items made returns the same window, which the strip's
    /// <c>For</c> takes as no change.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items, whose places <see cref="Place"/> read last.</param>
    /// <param name="key">The key of an item.</param>
    /// <param name="places">The number <see cref="Place"/> returned last, read from its computation.</param>
    /// <returns>The items to make.</returns>
    internal IReadOnlyList<T> Window<T, TKey>(IReadOnlyList<T> items, Func<T, TKey> key, int places)
        where TKey : notnull
    {
        int kept = _keptVersion.Get();
        _ = _placeVersion.Get();
        float offset = List.Scroll.Offset.Get().X;
        float viewport = List.Scroll.Viewport.Get().Width;
        float cache = List.CacheExtent.Get();
        float frozen = List.Columns?.FrozenWidth() ?? 0;
        float origin = _left + ContentLeft;
        float low = offset + (frozen > 0 ? FrozenRowLeft() + frozen : 0) - cache - origin;
        float high = offset + viewport + cache - origin;

        // The same items at the same places make the same items while the range's ends stay within their bounds.
        IndexWindow<T>? last = _window as IndexWindow<T>;
        bool sameItems = last is not null && ReferenceEquals(last.Items, items);
        bool samePlaces = sameItems && places == _windowPlaces;
        if (samePlaces && kept == _windowKept && low > _lowAbove && low < _lowBelow && high > _highAbove && high <= _highBelow)
        {
            return last!;
        }

        int count = Made(low, high);

        // The items the strip holds now are the For's children, one for each item of the last window, in its order.
        int held = 0;
        NodeHandle child = last is null ? default : Tree.Nodes.GetRef(Node).FirstChild;
        for (int k = 0; last is not null && k < _count && !child.IsNone; k++, child = Tree.Nodes.GetRef(child).NextSibling)
        {
            // An item that stays in the range of the same items stays without a look at what holds it.
            if (samePlaces && Meets(_indices[k], low, high))
            {
                continue;
            }

            if (Tree.HoldsKept(child) && CellsHost.IndexOf(items, last.ItemAt(k), _indices[k], key) is int index && !Meets(index, low, high))
            {
                Add(ref count, index);
                held++;
            }
        }

        if (held > 0)
        {
            HeapSort(_nextIndices.AsSpan(0, count), []);
        }

        (_low, _high) = (low, high);
        _windowKept = kept;
        _windowPlaces = places;
        if ((held > 0) != (_kept > 0))
        {
            Tree.KeepsSpans(this, held > 0);
        }

        _kept = held;
        if (sameItems && count == _count && _nextIndices.AsSpan(0, count).SequenceEqual(_indices.AsSpan(0, count)))
        {
            return last!;
        }

        (_indices, _nextIndices) = (_nextIndices, _indices);
        _count = count;
        (_window, _otherWindow) = (_otherWindow, _window);
        if (_window is not IndexWindow<T> window)
        {
            window = new IndexWindow<T>();
            _window = window;
        }

        window.Set(items, _indices, count);
        return window;
    }

    /// <summary>
    /// Lets go of the items kept outside the range that nothing holds any longer: the next window leaves them out, and their scopes
    /// end. The tree calls it in the materialization stage of each frame for the strips that keep an item.
    /// </summary>
    internal void LetGoOfItems()
    {
        if (_kept == 0 || !Tree.Nodes.IsAlive(Node))
        {
            return;
        }

        NodeHandle child = Tree.Nodes.GetRef(Node).FirstChild;
        for (int k = 0; k < _count && !child.IsNone; k++, child = Tree.Nodes.GetRef(child).NextSibling)
        {
            if (IsKeptAt(k) && !Tree.HoldsKept(child))
            {
                _keptVersion.Set(_keptVersion.Peek() + 1);
                return;
            }
        }
    }

    /// <summary>
    /// Writes where the strip is across in its list's content, in the batch after the layout pass, when it changed: the sum of the
    /// boxes' positions from the strip up to the list's row, and where the content of the table's row it is in starts.
    /// </summary>
    internal void PublishPlace()
    {
        if (!Tree.Nodes.IsAlive(Node))
        {
            return;
        }

        float left = 0;
        float belowRow = float.NaN;
        CellsHost? row = null;
        NodeHandle node = Node;
        while (true)
        {
            ref UiNode n = ref Tree.Nodes.GetRef(node);
            NodeHandle parent = n.Parent;
            if (parent.IsNone)
            {
                return;
            }

            left += n.Layout.Rect.X;
            LayoutAlgorithm algorithm = Tree.Nodes.GetRef(parent).Layout.Style.Algorithm;
            if (algorithm is LayoutAlgorithm.Virtual && Tree.ScrollStateOf(parent) == List.Scroll)
            {
                break;
            }

            if (row is null && algorithm is LayoutAlgorithm.Cells { Host: { } cells })
            {
                row = cells;
                belowRow = left;
            }

            node = parent;
        }

        float rowLeft = row is null ? float.NaN : left - belowRow + row.ContentLeft;
        List.SpanStripLeft = left;
        if (!left.Equals(_left) || !rowLeft.Equals(_rowLeft))
        {
            (_left, _rowLeft) = (left, rowLeft);
            _placeVersion.Set(_placeVersion.Peek() + 1);
        }
    }

    /// <summary>
    /// Marks the children of the items that stay at the visible start of their span for the accessibility tree, when their shift
    /// changed: their boxes there are where they are drawn (design §3.4, "項目の中の子を、見えている始まりの端に留める"). An effect of
    /// the strip runs it after each scroll and each change of the strip's place.
    /// </summary>
    internal void MarkPins()
    {
        _ = List.Scroll.Offset.Get();
        _ = _placeVersion.Get();
        _ = List.Columns?.FrozenWidth();
        if (Tree.SpanPins == 0 || !Tree.Nodes.IsAlive(Node))
        {
            return;
        }

        for (NodeHandle item = Tree.Nodes.GetRef(Node).FirstChild; !item.IsNone; item = Tree.Nodes.GetRef(item).NextSibling)
        {
            for (NodeHandle child = Tree.Nodes.GetRef(item).FirstChild; !child.IsNone; child = Tree.Nodes.GetRef(child).NextSibling)
            {
                if (Tree.SpanPinOf(child) is { } pin)
                {
                    float shift = PinShiftOf(Tree, child);
                    if (!shift.Equals(pin.Marked))
                    {
                        pin.Marked = shift;
                        Tree.MarkAccessibilitySelf(child);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Reads each item's place and sorts the indices by start, with the largest end up to each place, and the ends. A computation of
    /// the strip runs it when the items change or a signal the places read does, as a time scale's width, and lays the strip out
    /// again.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="place">The place of an item across.</param>
    /// <returns>A number that changes at each call, which the strip's window reads.</returns>
    /// <exception cref="InvalidOperationException">A place's start is not finite, or its length is negative or not finite.</exception>
    internal int Place<T>(IReadOnlyList<T> items, Func<T, SpanPlace> place)
    {
        int n = items.Count;
        if (_starts.Length < n)
        {
            int size = Math.Max(8, n);
            _starts = new float[size];
            _lengths = new float[size];
            _order = new int[size];
            _sortedStarts = new float[size];
            _maxEnds = new float[size];
            _sortedEnds = new float[size];
        }

        for (int i = 0; i < n; i++)
        {
            SpanPlace at = place(items[i]);
            if (!float.IsFinite(at.Start) || !float.IsFinite(at.Length) || at.Length < 0)
            {
                throw new InvalidOperationException(
                    $"The place of the item at {i} starts at {at.Start} for {at.Length}: a span's start is finite, and its length finite and at or above 0."
                );
            }

            _starts[i] = at.Start;
            _lengths[i] = at.Length;
            _order[i] = i;
            _sortedStarts[i] = at.Start;
            _sortedEnds[i] = at.Start + at.Length;
        }

        HeapSort(_sortedStarts.AsSpan(0, n), _order.AsSpan(0, n));
        HeapSort(_sortedEnds.AsSpan(0, n), []);
        float most = float.NegativeInfinity;
        for (int p = 0; p < n; p++)
        {
            int index = _order[p];
            most = Math.Max(most, _starts[index] + _lengths[index]);
            _maxEnds[p] = most;
        }

        _itemCount = n;
        _lowAbove = _lowBelow = _highAbove = _highBelow = float.NaN;

        // The items made may stay the same and move, and the strip's width of content may change.
        if (Tree.Nodes.IsAlive(Node))
        {
            Invalidation.MarkDirty(Tree, Node, DirtyFlags.Layout);
        }

        return ++_placesVersion;
    }

    // Whether an item's span meets the range, which holds its start and not its end: an item of length 0 meets it when its start is
    // in it (derived from the half-open range).
    private bool Meets(int index, float low, float high)
    {
        float start = _starts[index];
        return start < high && (start + _lengths[index] > low || start >= low);
    }

    // Where the content of the table's row the strip is in starts in the list's content, from which the frozen columns run; the
    // list's rows' start when the strip is in no table's row.
    private float FrozenRowLeft() => float.IsNaN(_rowLeft) ? List.Scroll.RowsStartX : _rowLeft;

    // The frozen columns' end, from the viewport's start in the list's content, 0 when nothing is frozen; tracks no signal.
    private float FrozenEdgeValue() => List.Columns is { FrozenWidthValue: > 0 and var frozen } ? FrozenRowLeft() + frozen : 0;

    // Writes the indices of the items whose span meets the range, in the items' order, and the ranges of the range's ends within
    // which they stay the same. The first candidate is the first place whose largest end reaches the range's start, the last the
    // last whose start is before its end.
    private int Made(float low, float high)
    {
        int n = _itemCount;
        int first = LowerBound(_maxEnds, n, low);
        int last = LowerBound(_sortedStarts, n, high);
        int count = 0;
        for (int p = first; p < last; p++)
        {
            int index = _order[p];
            if (Meets(index, low, high))
            {
                Add(ref count, index);
            }
        }

        HeapSort(_nextIndices.AsSpan(0, count), []);

        // The start may move between the ends around it, and the end between the starts around it, with the same items made; an end
        // at the start itself leaves no room.
        int end = LowerBound(_sortedEnds, n, low);
        _lowAbove = end > 0 ? _sortedEnds[end - 1] : float.NegativeInfinity;
        _lowBelow = end < n ? _sortedEnds[end] : float.PositiveInfinity;
        if (_lowBelow == low)
        {
            _lowAbove = low;
        }

        _highAbove = last > 0 ? _sortedStarts[last - 1] : float.NegativeInfinity;
        _highBelow = last < n ? _sortedStarts[last] : float.PositiveInfinity;
        return count;
    }

    private void Add(ref int count, int index)
    {
        if (count == _nextIndices.Length)
        {
            Array.Resize(ref _nextIndices, Math.Max(8, count * 2));
        }

        _nextIndices[count++] = index;
    }

    // Sorts the keys, rising, and the items with them when there are as many, in place in O(n log n) with no allocation: Array.Sort
    // and Span.Sort allocated in NativeAOT at each call, which a zoom of the time scale paid for every strip each frame.
    private static void HeapSort<TKey>(Span<TKey> keys, Span<int> items)
        where TKey : struct, IComparable<TKey>
    {
        bool withItems = items.Length == keys.Length;
        for (int root = (keys.Length / 2) - 1; root >= 0; root--)
        {
            SiftDown(keys, items, withItems, root, keys.Length);
        }

        for (int end = keys.Length - 1; end > 0; end--)
        {
            (keys[0], keys[end]) = (keys[end], keys[0]);
            if (withItems)
            {
                (items[0], items[end]) = (items[end], items[0]);
            }

            SiftDown(keys, items, withItems, 0, end);
        }
    }

    // Moves the key at the root down the heap of the first count keys until neither child is larger.
    private static void SiftDown<TKey>(Span<TKey> keys, Span<int> items, bool withItems, int root, int count)
        where TKey : struct, IComparable<TKey>
    {
        while (true)
        {
            int child = (2 * root) + 1;
            if (child >= count)
            {
                return;
            }

            if (child + 1 < count && keys[child + 1].CompareTo(keys[child]) > 0)
            {
                child++;
            }

            if (keys[child].CompareTo(keys[root]) <= 0)
            {
                return;
            }

            (keys[root], keys[child]) = (keys[child], keys[root]);
            if (withItems)
            {
                (items[root], items[child]) = (items[child], items[root]);
            }

            root = child;
        }
    }

    // The first place from 0 to the count whose value is at or above the bound, in values that do not fall.
    private static int LowerBound(float[] values, int count, float bound)
    {
        int low = 0;
        int high = count;
        while (low < high)
        {
            int middle = (low + high) >>> 1;
            if (values[middle] < bound)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
