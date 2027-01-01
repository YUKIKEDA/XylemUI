namespace XylemUI;

/// <summary>
/// The cells of one row of a table (<see cref="ElementExtensions.VirtualCells"/>, design §13.1, "列の仮想化"): the row's node, the
/// table's columns, the column of each cell its <c>For</c> holds now, and what the last layout measured of the cells. The cells are
/// those of the columns' range, and those of the columns outside it whose cell something holds (design §3.4, "2 軸の仮想化の残り"): a
/// cell with the focus, the pointer's capture, or a drag's source, or whose KeepAlive signal is true. The row's layout (<see
/// cref="LayoutAlgorithm.Cells"/>) gives the k-th cell the column <see cref="ColumnAt"/>(k), and lays out no cell kept outside the
/// range.
/// </summary>
internal sealed class CellsHost
{
    // Written when a cell kept outside the range is no longer held, so that the next window lets it go.
    private readonly Signal<int> _keptVersion = Signal.Create(0);

    private float[] _measured = [];
    private int _measuredCount;

    // The column of each cell of the last window, in the columns' order, and the columns' range it was made for.
    private int[] _columns = [];
    private int[] _nextColumns = [];
    private int _count;
    private IndexRange _range;
    private int _frozen;
    private int _kept;

    // The two windows a range's change takes in turn, so that a change makes no window: the For's computation sees another object
    // each time and compares by reference (Computed.cs line 170), and neither it (it keeps the last value only, line 173) nor the For
    // (ForBlock.cs lines 108 to 115 copy the keys, and the rows keep their items, not the window) keeps the window of the change
    // before the last, which the next change writes again.
    private object? _window;
    private object? _otherWindow;

    /// <summary>
    /// Initializes a new instance of the <see cref="CellsHost"/> class.
    /// </summary>
    /// <param name="tree">The tree of the row.</param>
    /// <param name="node">The row's node.</param>
    /// <param name="columns">The table's columns.</param>
    internal CellsHost(UiTree tree, NodeHandle node, VirtualColumns columns)
    {
        Tree = tree;
        Node = node;
        Columns = columns;
    }

    /// <summary>
    /// Gets the tree of the row.
    /// </summary>
    internal UiTree Tree { get; }

    /// <summary>
    /// Gets the row's node.
    /// </summary>
    internal NodeHandle Node { get; }

    /// <summary>
    /// Gets the table's columns.
    /// </summary>
    internal VirtualColumns Columns { get; }

    /// <summary>
    /// Gets a value indicating whether the row keeps a cell outside the columns' range.
    /// </summary>
    internal bool KeepsCells => _kept > 0;

    /// <summary>
    /// Returns the column of the row's k-th cell.
    /// </summary>
    /// <param name="cell">The cell's place among the row's cells.</param>
    /// <returns>The column.</returns>
    internal int ColumnAt(int cell) => cell < _count ? _columns[cell] : int.MaxValue;

    /// <summary>
    /// Returns whether the row's k-th cell is kept outside the columns' range, and is neither laid out nor drawn.
    /// </summary>
    /// <param name="cell">The cell's place among the row's cells.</param>
    /// <returns>Whether the cell is kept outside the range.</returns>
    internal bool IsKeptAt(int cell) => cell < _count && !InWindow(_columns[cell]);

    /// <summary>
    /// Gets or sets where the row's columns start in its border box, its left padding and border, which its last layout wrote.
    /// </summary>
    internal float ContentLeft { get; set; }

    /// <summary>
    /// Gets the number of the row's cells that are frozen now, its first ones (design §3.4, "先頭の列の固定").
    /// </summary>
    internal int FrozenCells => _frozen;

    /// <summary>
    /// Gets where the visible part starts across in the row's border box, where a child of a cell marked to stay at the visible start
    /// of its column stays (<see cref="SpanPin.ShiftOf"/>): the viewport's start, or the frozen columns' end when columns are frozen.
    /// The row's box starts where the list's rows do, also a header row's outside the list's box, whose columns stand over theirs.
    /// </summary>
    internal float PinEdge => Columns.FrozenValue > 0 ? ContentLeft + Columns.FrozenWidthValue + Columns.FrozenShift : Columns.VisibleStart;

    /// <summary>
    /// Returns how far the draw moves a child of the row across: the frozen columns' shift for one of its frozen cells, else 0.
    /// </summary>
    /// <param name="child">The child.</param>
    /// <returns>The shift, in logical pixels.</returns>
    internal float ShiftOf(NodeHandle child) => IsFrozen(child) ? Columns.FrozenShift : 0;

    /// <summary>
    /// Returns whether a child of the row is one of its frozen cells.
    /// </summary>
    /// <param name="child">The child.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsFrozen(NodeHandle child)
    {
        if (_frozen == 0 || !Tree.Nodes.IsAlive(Node))
        {
            return false;
        }

        NodeHandle cell = Tree.Nodes.GetRef(Node).FirstChild;
        for (int k = 0; k < _frozen && !cell.IsNone; k++, cell = Tree.Nodes.GetRef(cell).NextSibling)
        {
            if (cell == child)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the columns' items of the cells to make: those of the frozen columns and of the range that are among the items, and
    /// those of the columns outside the range whose cell the row holds now (design §3.4, "2 軸の仮想化の残り"), in the columns' order. A
    /// change of the cells' columns changes what the cells measure, which the columns are told of.
    /// </summary>
    /// <typeparam name="T">The type of a column's item.</typeparam>
    /// <typeparam name="TKey">The type of a column's key.</typeparam>
    /// <param name="items">The columns' items.</param>
    /// <param name="range">The columns' range.</param>
    /// <param name="key">The key of a column's item.</param>
    /// <returns>The items of the cells.</returns>
    internal IReadOnlyList<T> Window<T, TKey>(IReadOnlyList<T> items, IndexRange range, Func<T, TKey> key)
        where TKey : notnull
    {
        _ = _keptVersion.Get();
        int end = Math.Min(range.End, items.Count);
        int start = Math.Min(range.Start, end);
        var made = new IndexRange(start, end);
        int frozen = Math.Min(Columns.Frozen.Get(), items.Count);

        // The cells the row holds now are the For's children, one for each item of the last window, in its order.
        IndexWindow<T>? last = _window as IndexWindow<T>;
        int count = 0;
        int kept = 0;
        NodeHandle child = last is null ? default : Tree.Nodes.GetRef(Node).FirstChild;

        // The columns made go from the frozen ones to the range's.
        int column = frozen > 0 ? 0 : start;
        for (int k = 0; last is not null && k < _count && !child.IsNone; k++, child = Tree.Nodes.GetRef(child).NextSibling)
        {
            // A cell whose column stays in the range of the same items stays without a look at what holds it.
            if (ReferenceEquals(last.Items, items) && (_columns[k] < frozen || In(made, _columns[k])))
            {
                continue;
            }

            if (Tree.HoldsKept(child) && IndexOf(items, last.ItemAt(k), _columns[k], key) is int index && index >= frozen && !In(made, index))
            {
                // A held cell outside the range takes its place among the range's columns, in the columns' order.
                AddUpTo(ref count, ref column, index, frozen, start, end);
                Add(ref count, index);
                kept++;
            }
        }

        AddUpTo(ref count, ref column, int.MaxValue, frozen, start, end);
        if (count != _count || made != _range || frozen != _frozen || !_nextColumns.AsSpan(0, count).SequenceEqual(_columns.AsSpan(0, count)))
        {
            Columns.Measured();
        }

        (_columns, _nextColumns) = (_nextColumns, _columns);
        _count = count;
        _range = made;
        _frozen = frozen;
        if ((kept > 0) != (_kept > 0))
        {
            Columns.Keeps(this, kept > 0);
        }

        _kept = kept;
        (_window, _otherWindow) = (_otherWindow, _window);
        if (_window is not IndexWindow<T> window)
        {
            window = new IndexWindow<T>();
            _window = window;
        }

        window.Set(items, _columns, count);
        return window;
    }

    /// <summary>
    /// Lets go of the cells kept outside the range that nothing holds any longer: the next window leaves them out, and their scopes
    /// end. The columns call it in the materialization stage of each frame for the rows that keep a cell.
    /// </summary>
    internal void LetGoOfCells()
    {
        if (_kept == 0 || !Tree.Nodes.IsAlive(Node))
        {
            return;
        }

        NodeHandle child = Tree.Nodes.GetRef(Node).FirstChild;
        for (int k = 0; k < _count && !child.IsNone; k++, child = Tree.Nodes.GetRef(child).NextSibling)
        {
            if (!InWindow(_columns[k]) && !Tree.HoldsKept(child))
            {
                _keptVersion.Set(_keptVersion.Peek() + 1);
                return;
            }
        }
    }

    /// <summary>
    /// Marks the row's first cells for the accessibility tree, which takes their boxes again: the frozen cells moved.
    /// </summary>
    /// <param name="count">The number of cells.</param>
    internal void MarkFirstCells(int count)
    {
        if (!Tree.Nodes.IsAlive(Node))
        {
            return;
        }

        NodeHandle cell = Tree.Nodes.GetRef(Node).FirstChild;
        for (int k = 0; k < count && !cell.IsNone; k++, cell = Tree.Nodes.GetRef(cell).NextSibling)
        {
            Tree.MarkAccessibilityMoved(cell);
        }
    }

    /// <summary>
    /// Marks the children of the cells that stay at the visible start of their column for the accessibility tree, when their shift
    /// changed.
    /// </summary>
    internal void MarkPins()
    {
        if (Tree.Nodes.IsAlive(Node))
        {
            SpanPin.MarkIn(Tree, Node);
        }
    }

    /// <summary>
    /// Lays the row out again with the columns' new widths.
    /// </summary>
    internal void WidthsChanged()
    {
        if (Tree.Nodes.IsAlive(Node))
        {
            Invalidation.MarkDirty(Tree, Node, DirtyFlags.Layout);
        }
    }

    /// <summary>
    /// Notes what the k-th cell's content measured in the row's layout, and tells the columns when it changed.
    /// </summary>
    /// <param name="cell">The cell's place among the row's cells.</param>
    /// <param name="width">Its content's width, margins included.</param>
    internal void Measured(int cell, float width)
    {
        if (_measured.Length <= cell)
        {
            Array.Resize(ref _measured, Math.Max(8, (cell + 1) * 2));
        }

        if (cell >= _measuredCount || !_measured[cell].Equals(width))
        {
            _measured[cell] = width;
            Columns.Measured();
        }
    }

    /// <summary>
    /// Notes the number of cells the row's layout measured, and tells the columns when it changed.
    /// </summary>
    /// <param name="count">The number of cells.</param>
    internal void MeasuredCount(int count)
    {
        if (count != _measuredCount)
        {
            _measuredCount = count;
            Columns.Measured();
        }
    }

    /// <summary>
    /// Raises each column's widest content to what this row's cells measured.
    /// </summary>
    /// <param name="widest">The widest content of each column so far, not a number for none.</param>
    /// <param name="count">The number of columns.</param>
    internal void AddMeasured(float[] widest, int count)
    {
        if (!Tree.Nodes.IsAlive(Node))
        {
            return;
        }

        for (int k = 0; k < _measuredCount && k < _count; k++)
        {
            int column = _columns[k];
            if (column < count && !float.IsNaN(_measured[k]) && !(widest[column] >= _measured[k]))
            {
                widest[column] = _measured[k];
            }
        }
    }

    /// <summary>
    /// Returns where an item a row made a node for is among the items now: at its last index when the item there has the same key,
    /// as after a scroll; else found by its key, as after a change of the items.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <param name="items">The items now.</param>
    /// <param name="item">The item the node was made for.</param>
    /// <param name="column">Its index when the node was made.</param>
    /// <param name="key">The key of an item.</param>
    /// <returns>The index, or <see langword="null"/> when the item left the items.</returns>
    internal static int? IndexOf<T, TKey>(IReadOnlyList<T> items, T item, int column, Func<T, TKey> key)
        where TKey : notnull
    {
        TKey wanted = key(item);
        if (column < items.Count && EqualityComparer<TKey>.Default.Equals(key(items[column]), wanted))
        {
            return column;
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<TKey>.Default.Equals(key(items[i]), wanted))
            {
                return i;
            }
        }

        return null;
    }

    private static bool In(IndexRange range, int column) => column >= range.Start && column < range.End;

    private bool InWindow(int column) => column < _frozen || In(_range, column);

    // Adds the columns made before a limit: the frozen ones, then the range's from its start.
    private void AddUpTo(ref int count, ref int column, int limit, int frozen, int start, int end)
    {
        while ((column < frozen || column < end) && column < limit)
        {
            Add(ref count, column++);
            if (column == frozen && column < start)
            {
                column = start;
            }
        }
    }

    private void Add(ref int count, int column)
    {
        if (count == _nextColumns.Length)
        {
            Array.Resize(ref _nextColumns, Math.Max(8, count * 2));
        }

        _nextColumns[count++] = column;
    }
}
