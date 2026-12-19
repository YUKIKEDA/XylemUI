namespace XylemUI;

/// <summary>
/// The cells of one row of a table (<see cref="ElementExtensions.VirtualCells"/>, design §13.1, "列の仮想化"): the row's node, the
/// table's columns, the first column of the cells its <c>For</c> holds now, and what the last layout measured of the cells. The
/// row's layout (<see cref="LayoutAlgorithm.Cells"/>) gives the k-th cell the column <see cref="Start"/> + k.
/// </summary>
internal sealed class CellsHost
{
    private float[] _measured = [];
    private int _measuredCount;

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
    /// Gets the column of the row's first cell.
    /// </summary>
    internal int Start { get; private set; }

    /// <summary>
    /// Returns the columns' items of the range, from the columns that are both in the range and among the items, and notes where they
    /// start. A new start always changes the cells, so the row's <c>For</c> lays the row out again; what the cells measured now
    /// belongs to other columns.
    /// </summary>
    /// <typeparam name="T">The type of a column's item.</typeparam>
    /// <param name="items">The columns' items.</param>
    /// <param name="range">The columns whose cells the rows make.</param>
    /// <returns>The items of the cells.</returns>
    internal IReadOnlyList<T> Window<T>(IReadOnlyList<T> items, IndexRange range)
    {
        int end = Math.Min(range.End, items.Count);
        int start = Math.Min(range.Start, end);
        if (start != Start)
        {
            Start = start;
            Columns.Measured();
        }

        (_window, _otherWindow) = (_otherWindow, _window);
        if (_window is not CellWindow<T> window)
        {
            window = new CellWindow<T>();
            _window = window;
        }

        window.Set(items, start, end - start);
        return window;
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

        for (int k = 0; k < _measuredCount; k++)
        {
            int column = Start + k;
            if (column < count && !float.IsNaN(_measured[k]) && !(widest[column] >= _measured[k]))
            {
                widest[column] = _measured[k];
            }
        }
    }

    // The items of a range of columns, as a For reads them: by index and count. The host writes it again for a later range.
    private sealed class CellWindow<T> : IReadOnlyList<T>
    {
        private IReadOnlyList<T> _items = [];
        private int _start;
        private int _count;

        public int Count => _count;

        public T this[int index] => (uint)index < (uint)_count ? _items[_start + index] : throw new ArgumentOutOfRangeException(nameof(index));

        public void Set(IReadOnlyList<T> items, int start, int count)
        {
            _items = items;
            _start = start;
            _count = count;
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < _count; i++)
            {
                yield return _items[_start + i];
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
