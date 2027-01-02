namespace XylemUI;

/// <summary>
/// The columns of a table whose rows a vertical virtualized list makes (design §13.1, "The list and data group", decided in the
/// owner's answers to the questions of PR #1393): the table writes each column's width in logical pixels, and the columns find
/// once, from the list's position across and its viewport, the range of columns each row makes cells for, the visible ones and
/// those within the list's <see cref="VirtualOptions.CacheExtent"/> before and after them. Each row's cells (<see
/// cref="ElementExtensions.VirtualCells"/>), and a header row outside the list's box, read that range, as the cells of Avalonia's
/// TreeDataGrid read the table's columns. After each layout the columns also give, for each column, the widest content of the cells
/// made in it, for a width that fits its content.
/// </summary>
public sealed class VirtualColumns
{
    private readonly VirtualListState _list;
    private readonly Signal<IndexRange> _range = Signal.Create(default(IndexRange));

    // The number of columns frozen now: FrozenCount while the frozen columns are narrower than the viewport, else 0 (design §3.4,
    // "先頭の列の固定"). The rows' windows read it, as they read the range.
    private readonly Signal<int> _frozenNow = Signal.Create(0);
    private readonly Signal<float> _rowsStart = Signal.Create(0f);

    // Written when a width changes, so that the readers of the positions run again; and when the widest content of a column changes.
    private readonly Signal<int> _widthVersion = Signal.Create(0);
    private readonly Signal<int> _measureVersion = Signal.Create(0);
    private readonly List<CellsHost> _hosts = [];

    // The rows that keep a cell outside the range, which look in each frame for one that nothing holds any longer.
    private readonly List<CellsHost> _keeping = [];
    private float[] _widths = [];

    // The widths' cumulative sums, a Fenwick tree from index 1, in doubles so that the changes of one width add up with no drift that
    // shows.
    private double[] _sums = [0];
    private float[] _measured = [];
    private float[] _measuring = [];
    private int _count;
    private int _frozenCount;

    // The number of cells of each row the last scroll moved for the accessibility tree.
    private int _frozenMarked;
    private bool _measureStale;
    private UiTree? _tree;

    /// <summary>
    /// Initializes a new instance of the <see cref="VirtualColumns"/> class with no column, for the rows of a list. The range follows
    /// the list's scroll state in an effect of the current scope; the columns stop with the scope.
    /// </summary>
    /// <param name="list">The state of the vertical list whose box scrolls across the rows (<see cref="VirtualOptions.Axis"/>).</param>
    /// <exception cref="ArgumentException">The list lays its items out as tiles (<see cref="VirtualOptions.Tiles"/>).</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    [UiThreadOnly]
    public VirtualColumns(VirtualListState list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (Scope.CurrentRef.IsNone)
        {
            throw new InvalidOperationException("Columns are made inside a scope, which owns them; there is no current scope.");
        }

        if (list.Host?.Tiles is not null)
        {
            throw new ArgumentException("The rows of a grid of tiles take no columns (VirtualOptions.Tiles).", nameof(list));
        }

        _list = list;
        list.Columns = this;
        _ = Effect.Create(FindRange);
        _ = Effect.Create(MarkMoved);
        Scope.OnCleanup(Detach);
    }

    /// <summary>
    /// Gets the number of columns.
    /// </summary>
    public int Count
    {
        get
        {
            _ = _widthVersion.Get();
            return _count;
        }
    }

    /// <summary>
    /// Gets the columns whose cells the rows make: those that show in the list's viewport across, and those within the list's
    /// <see cref="VirtualOptions.CacheExtent"/> before and after it. The position counts from the list's content box, where its rows
    /// start (its left padding is taken off). A position across that keeps the same columns writes nothing. While columns are frozen
    /// (<see cref="Frozen"/>), the range holds none of them: it starts past them and at the first column that shows after their width
    /// at the viewport's start, and the rows make the frozen columns' cells besides.
    /// </summary>
    public IReadOnlySignal<IndexRange> Range => _range;

    /// <summary>
    /// Gets or sets the number of columns from the first that stay at the start of the viewport while the rows scroll across (design
    /// §3.4, "先頭の列の固定", the owner's answer of Issue #2021, comment 8087951431): their cells are made whatever the range, and the
    /// draw and the hit test move them by the scroll across, with no layout. While their widths add up to the viewport's width or more,
    /// nothing is frozen and the whole row scrolls; the position across stays the same when that changes. 0, the default, freezes
    /// nothing; a number past the columns freezes them all.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int FrozenCount
    {
        get => _frozenCount;
        [UiThreadOnly]
        set => SetFrozenCount(value);
    }

    /// <summary>
    /// Gets the number of columns frozen now, from the first: <see cref="FrozenCount"/>, at most the number of columns, while their
    /// widths add up to less than the viewport's width, else 0. A reader runs again when it changes.
    /// </summary>
    public IReadOnlySignal<int> Frozen => _frozenNow;

    /// <summary>
    /// Gets the sum of the widths: the width a row of cells asks for.
    /// </summary>
    public float TotalWidth
    {
        get
        {
            _ = _widthVersion.Get();
            return TotalValue;
        }
    }

    /// <summary>
    /// Gets the number of columns, read by the layout, which tracks no signal.
    /// </summary>
    internal int CountValue => _count;

    /// <summary>
    /// Gets the sum of the widths, read by the layout, which tracks no signal.
    /// </summary>
    internal float TotalValue => _count == 0 ? 0 : (float)Prefix(_count);

    /// <summary>
    /// Replaces every column with one of each width given.
    /// </summary>
    /// <param name="widths">The widths, in logical pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">A width is negative or not a finite number.</exception>
    [UiThreadOnly]
    public void SetWidths(ReadOnlySpan<float> widths)
    {
        foreach (float width in widths)
        {
            CheckWidth(width);
        }

        if (_widths.Length < widths.Length)
        {
            _widths = new float[widths.Length];
            _sums = new double[widths.Length + 1];
            _measured = new float[widths.Length];
            _measuring = new float[widths.Length];
        }

        _count = widths.Length;
        widths.CopyTo(_widths);
        Array.Clear(_sums);
        for (int i = 1; i <= _count; i++)
        {
            _sums[i] += _widths[i - 1];
            int parent = i + (i & -i);
            if (parent <= _count)
            {
                _sums[parent] += _sums[i];
            }
        }

        Array.Fill(_measured, float.NaN, 0, _count);
        _measureStale = true;
        WidthsChanged();
    }

    /// <summary>
    /// Sets the width of one column: a drag of its header's edge, one call a frame.
    /// </summary>
    /// <param name="index">The column's index.</param>
    /// <param name="width">The width, in logical pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a column's index, or the width is negative or not a
    /// finite number.</exception>
    [UiThreadOnly]
    public void SetWidth(int index, float width)
    {
        CheckIndex(index, _count - 1);
        CheckWidth(width);
        double delta = (double)width - _widths[index];
        if (delta == 0)
        {
            return;
        }

        _widths[index] = width;
        for (int i = index + 1; i <= _count; i += i & -i)
        {
            _sums[i] += delta;
        }

        WidthsChanged();
    }

    /// <summary>
    /// Returns the width of a column.
    /// </summary>
    /// <param name="index">The column's index.</param>
    /// <returns>The width, in logical pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a column's index.</exception>
    public float WidthOf(int index)
    {
        _ = _widthVersion.Get();
        CheckIndex(index, _count - 1);
        return _widths[index];
    }

    /// <summary>
    /// Returns where a column starts in a row: the sum of the widths of the columns before it.
    /// </summary>
    /// <param name="index">The column's index, from 0 to the number of columns; the number gives the end of the last column.</param>
    /// <returns>The position, in logical pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of that range.</exception>
    public float PositionOf(int index)
    {
        _ = _widthVersion.Get();
        CheckIndex(index, _count);
        return (float)Prefix(index);
    }

    /// <summary>
    /// Returns the widest content of the cells made in a column, margins included, as the last layout measured them with their
    /// content's width: a column whose width fits its content measures only the cells made, which a virtualized table has (design
    /// §13.1, "列の仮想化"). A hidden cell measures 0. A reader runs again when the value changes.
    /// </summary>
    /// <param name="index">The column's index.</param>
    /// <returns>The width, in logical pixels; not a number (<see cref="float.NaN"/>) when no cell of the column is made.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a column's index.</exception>
    public float MeasuredWidth(int index)
    {
        _ = _measureVersion.Get();
        _ = _widthVersion.Get();
        CheckIndex(index, _count - 1);
        return _measured[index];
    }

    /// <summary>
    /// Returns the width of a column, read by the layout.
    /// </summary>
    /// <param name="index">The column's index.</param>
    /// <returns>The width.</returns>
    internal float WidthValue(int index) => _widths[index];

    /// <summary>
    /// Returns where a column starts, read by the layout.
    /// </summary>
    /// <param name="index">The column's index, from 0 to the number of columns.</param>
    /// <returns>The position.</returns>
    internal float PositionValue(int index) => (float)Prefix(index);

    /// <summary>
    /// Gets the number of columns frozen now, read by the layout and the draw, which track no signal.
    /// </summary>
    internal int FrozenValue => _frozenNow.Peek();

    /// <summary>
    /// Gets the width of the columns frozen now, 0 for none, read by the draw, which tracks no signal.
    /// </summary>
    internal float FrozenWidthValue => _frozenNow.Peek() is int frozen and > 0 ? (float)Prefix(frozen) : 0;

    /// <summary>
    /// Returns the width of the columns frozen now, 0 for none, and tracks it: a strip of spans in the rows (<see cref="SpansHost"/>)
    /// leaves it out of its range.
    /// </summary>
    /// <returns>The width.</returns>
    internal float FrozenWidth()
    {
        _ = _widthVersion.Get();
        _ = _frozenNow.Get();
        return FrozenWidthValue;
    }

    /// <summary>
    /// Gets how far the draw and the hit test move the frozen columns' cells across: the list's position across while a column is
    /// frozen, which keeps them where they are at the position 0; else 0.
    /// </summary>
    internal float FrozenShift => _frozenNow.Peek() > 0 ? _list.Scroll.OffsetValue.X : 0;

    /// <summary>
    /// Gets where the viewport starts across, from where the list's rows start, read by the draw, which tracks no signal.
    /// </summary>
    internal float VisibleStart => _list.Scroll.OffsetValue.X - _list.Scroll.RowsStartX;

    /// <summary>
    /// Takes in the cells of a row, whose layout reads the widths and whose cells' content the columns measure.
    /// </summary>
    /// <param name="host">The row's cells.</param>
    /// <exception cref="InvalidOperationException">The columns' cells are in another window.</exception>
    internal void Add(CellsHost host)
    {
        if (_tree is null)
        {
            _tree = host.Tree;
            Rows = _tree.MarkRows(host.Node);
            Rows.Columns.Add(this);
        }
        else if (_tree != host.Tree || Rows != _tree.WindowOf(host.Node).Rows)
        {
            throw new InvalidOperationException("The cells of the columns are in the tree of their first row.");
        }

        // Marked, for a table that moves to another window to take the columns with it.
        _ = _tree.MarkRows(host.Node);
        _hosts.Add(host);
    }

    /// <summary>
    /// Gets or sets the rows of the window the cells are in, whose frames write the columns' widths; <see langword="null"/> before the first
    /// row and after the columns end.
    /// </summary>
    internal WindowRows? Rows { get; set; }

    /// <summary>
    /// Returns whether a node is a row whose cells are the columns'.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether it is.</returns>
    internal bool HasCellsIn(NodeHandle node)
    {
        foreach (CellsHost host in _hosts)
        {
            if (host.Node == node)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Lets go of the cells of a row whose scope ended.
    /// </summary>
    /// <param name="host">The row's cells.</param>
    internal void Remove(CellsHost host)
    {
        _ = _hosts.Remove(host);
        _ = _keeping.Remove(host);
        _measureStale = true;
    }

    /// <summary>
    /// Gets a value indicating whether a row keeps a cell outside the range.
    /// </summary>
    internal bool KeepsCells => _keeping.Count > 0;

    /// <summary>
    /// Notes whether a row keeps a cell outside the range.
    /// </summary>
    /// <param name="host">The row's cells.</param>
    /// <param name="keeps">Whether it keeps one.</param>
    internal void Keeps(CellsHost host, bool keeps)
    {
        if (keeps)
        {
            _keeping.Add(host);
        }
        else
        {
            _ = _keeping.Remove(host);
        }
    }

    /// <summary>
    /// Lets the rows go of the cells kept outside the range that nothing holds any longer, in the materialization stage of the frame (design
    /// §3.4, "2 軸の仮想化の残り").
    /// </summary>
    internal void LetGoOfCells()
    {
        for (int i = _keeping.Count - 1; i >= 0; i--)
        {
            _keeping[i].LetGoOfCells();
        }
    }

    /// <summary>
    /// Notes that a row measured its cells again.
    /// </summary>
    internal void Measured() => _measureStale = true;

    /// <summary>
    /// Writes where the list's last layout put its rows across, in the batch after the layout pass, when it changed.
    /// </summary>
    internal void PublishRowsStart()
    {
        float start = _list.Scroll.RowsStartX;
        if (start != _rowsStart.Peek())
        {
            _rowsStart.Set(start);
        }
    }

    /// <summary>
    /// Writes the widest content of each column, in the batch after the layout pass (design §3.4.1, "layout が出す値を Signal に書く時"),
    /// when a row measured its cells or left.
    /// </summary>
    internal void PublishMeasured()
    {
        if (!_measureStale)
        {
            return;
        }

        _measureStale = false;
        Array.Fill(_measuring, float.NaN, 0, _count);
        foreach (CellsHost host in _hosts)
        {
            host.AddMeasured(_measuring, _count);
        }

        if (!_measuring.AsSpan(0, _count).SequenceEqual(_measured.AsSpan(0, _count)))
        {
            (_measured, _measuring) = (_measuring, _measured);
            _measureVersion.Set(_measureVersion.Peek() + 1);
        }
    }

    // The columns from the list's position across, less the cache, to the end of its viewport, plus the cache; the position counted
    // from the content box's start, where the rows start (the owner's decision of Issue #1095). Before the list's first layout the
    // start is 0, and the batch after that layout writes the padding and finds the range again; the cache extent covers the shift.
    private void FindRange()
    {
        _ = _widthVersion.Get();
        float offset = _list.Scroll.Offset.Get().X - _rowsStart.Get();
        float viewport = _list.Scroll.Viewport.Get().Width;
        float cache = _list.CacheExtent.Get();

        // The frozen columns cover the viewport's start: the range is the other columns', from the end of the frozen ones in the
        // viewport. Frozen columns as wide as the viewport or wider freeze nothing (question 5 of Issue #2021, comment 8087840075).
        int frozen = Math.Min(_frozenCount, _count);
        float frozenWidth = frozen == 0 ? 0 : (float)Prefix(frozen);
        if (frozen > 0 && !(frozenWidth < viewport))
        {
            frozen = 0;
            frozenWidth = 0;
        }

        IndexRange range = default;
        if (_count > frozen)
        {
            int start = Math.Max(frozen, IndexAt(offset + frozenWidth - cache));
            range = new IndexRange(start, Math.Max(start, IndexAt(offset + viewport + cache) + 1));
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            if (frozen != _frozenNow.Peek())
            {
                _frozenNow.Set(frozen);
            }

            if (range != _range.Peek())
            {
                _range.Set(range);
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    private void SetFrozenCount(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (value != _frozenCount)
        {
            _frozenCount = value;
            WidthsChanged();
        }
    }

    // The frozen cells move with each scroll across, and their nodes of the accessibility tree take their boxes again where they are
    // drawn (design §3.4, "先頭の列の固定"); so do the cells that were frozen, when the columns stop freezing. The children of cells
    // that stay at the visible start of their column move with the scroll too, and with the frozen columns' end ("項目の中の子を、見え
    // ている始まりの端に留める").
    private void MarkMoved()
    {
        _ = _list.Scroll.Offset.Get();
        _ = _rowsStart.Get();
        _ = FrozenWidth();
        if (_tree is { SpanPins: > 0 } tree)
        {
            foreach (CellsHost host in _hosts)
            {
                if (!tree.Nodes.IsAlive(host.Node))
                {
                    continue;
                }

                // The rows are all in one window: while nobody reads it, none is looked at.
                if (!tree.IsAccessibilityRead(host.Node))
                {
                    break;
                }

                SpanPin.MarkIn(tree, host.Node);
            }
        }

        int frozen = _frozenNow.Get();
        int marked = Math.Max(frozen, _frozenMarked);
        _frozenMarked = frozen;
        if (marked == 0 || _tree is null)
        {
            return;
        }

        foreach (CellsHost host in _hosts)
        {
            host.MarkFirstCells(marked);
        }
    }

    // The last column that starts at or before the position, from 0 to the last; the Fenwick tree's descent.
    private int IndexAt(float position)
    {
        int index = 0;
        double left = position;
        for (int step = HighestBit(_count); step > 0; step >>= 1)
        {
            int next = index + step;
            if (next <= _count && _sums[next] <= left)
            {
                index = next;
                left -= _sums[next];
            }
        }

        return Math.Clamp(index, 0, _count - 1);
    }

    private double Prefix(int index)
    {
        double sum = 0;
        for (int i = index; i > 0; i -= i & -i)
        {
            sum += _sums[i];
        }

        return sum;
    }

    // The rows lay their cells out again with the new widths, and the range follows them.
    private void WidthsChanged()
    {
        ReactiveRuntime.EnterBatch();
        try
        {
            _widthVersion.Set(_widthVersion.Peek() + 1);
            foreach (CellsHost host in _hosts)
            {
                host.WidthsChanged();
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    private void Detach()
    {
        _ = Rows?.Columns.Remove(this);
        Rows = null;
        _tree = null;
    }

    private static int HighestBit(int value) => value == 0 ? 0 : 1 << System.Numerics.BitOperations.Log2((uint)value);

    private static void CheckIndex(int index, int last)
    {
        if ((uint)index > (uint)last)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"The index is from 0 to {last}.");
        }
    }

    private static void CheckWidth(float width)
    {
        if (!float.IsFinite(width) || width < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "A width is a finite number at or above 0.");
        }
    }
}
