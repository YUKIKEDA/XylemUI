using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// The edges of an outline sorted into cells of 8 by 8 units, from which the renderer computes how much of each pixel is covered
/// (design §5.0, "How a path is drawn"). A cell also takes the edges within a margin around it, so the cells hold while the path moves by
/// parts of a pixel and while its scale stays near the one they were made for.
/// </summary>
/// <remarks>
/// From the definition of the winding number: the turns around a point of a cell are those around the corner at the top left of its
/// margin, which the cell keeps, plus what the way down the margin's left side crosses, plus what the way right from there crosses. An
/// edge that crosses the left side is cut exactly on it, which is how the renderer knows the crossing.
/// </remarks>
internal sealed class PathCells
{
    /// <summary>
    /// The width and height of a cell. Each pixel goes through all the edges of its cell, so a larger one costs the GPU more, and a smaller
    /// one gives more cells and edges to sort (Issue #2560).
    /// </summary>
    internal const int Size = 8;

    /// <summary>
    /// How far around a cell its edges reach. Half a pixel is 0.67 units at 0.75 of the scale the cells were made for.
    /// </summary>
    internal const int Margin = 1;

    // The points of a path are often on whole or half units; these keep them off the sides of the cells, where an edge that ends on a
    // side would count its crossing twice or not at all.
    private static readonly Vector2 Aside = new(Margin + 0.37109375f, Margin + 0.29296875f);

    private Vector4[] _edges = [];
    private PathCell[] _cells = [];
    private Piece[] _pieces = [];
    private int[] _counts = [];
    private int[] _turns = [];
    private Vector2[] _heights = [];
    private int _edgeCount;
    private int _cellCount;
    private int _pieceCount;
    private int _columns;
    private int _rows;

    /// <summary>
    /// Gets the cells with something in them, row by row.
    /// </summary>
    internal ReadOnlySpan<PathCell> Cells => _cells.AsSpan(0, _cellCount);

    /// <summary>
    /// Gets the edges of all the cells, from the origin and in units, one cell after another.
    /// </summary>
    internal ReadOnlySpan<Vector4> Edges => _edges.AsSpan(0, _edgeCount);

    /// <summary>
    /// Gets the top left of the first cell, in units.
    /// </summary>
    internal Vector2 Origin { get; private set; }

    /// <summary>
    /// Gets the number of columns of cells, empty ones too.
    /// </summary>
    internal int Columns => _columns;

    /// <summary>
    /// Gets the number of rows of cells.
    /// </summary>
    internal int Rows => _rows;

    /// <summary>
    /// Gets how many units one logical pixel of the path is.
    /// </summary>
    internal float Scale { get; private set; }

    /// <summary>
    /// Gets the number of bytes of the arrays, whether full or not.
    /// </summary>
    internal long Bytes =>
        ((long)_edges.Length * Unsafe.SizeOf<Vector4>())
        + ((long)_cells.Length * Unsafe.SizeOf<PathCell>())
        + ((long)_pieces.Length * Unsafe.SizeOf<Piece>())
        + ((long)_heights.Length * Unsafe.SizeOf<Vector2>())
        + (((long)_counts.Length + _turns.Length) * sizeof(int));

    /// <summary>
    /// Gets or sets the number of the upload that these edges were last part of, so that a path drawn many times in a list is uploaded
    /// once.
    /// </summary>
    internal long Upload { get; set; }

    /// <summary>
    /// Gets or sets the row of the first edge in the renderer's buffer.
    /// </summary>
    internal int UploadStart { get; set; }

    /// <summary>
    /// Sorts the edges of an outline.
    /// </summary>
    /// <param name="edges">The edges, in the path's logical pixels. They close.</param>
    /// <param name="fillRule">Which turns are inside: a cell without edges is kept when it is.</param>
    /// <param name="scale">How many units one logical pixel is.</param>
    /// <param name="low">The top left of the area to make cells for, in logical pixels.</param>
    /// <param name="high">The bottom right of that area. The caller bounds its size.</param>
    internal void Set(ReadOnlySpan<Vector4> edges, FillRule fillRule, float scale, Vector2 low, Vector2 high)
    {
        _cellCount = 0;
        _edgeCount = 0;
        _pieceCount = 0;
        Scale = scale;
        Vector2 origin = new Vector2(MathF.Floor(low.X * scale), MathF.Floor(low.Y * scale)) - Aside;
        Origin = origin;
        Vector2 size = (high * scale) - origin;
        _columns = (int)((size.X + Margin) / Size) + 1;
        _rows = (int)((size.Y + Margin) / Size) + 1;
        Clear(ref _counts, _columns * _rows);
        Clear(ref _turns, _columns * (_rows + 1));
        Reserve(ref _heights, _rows);
        _heights.AsSpan(0, _rows).Fill(new Vector2(float.PositiveInfinity, float.NegativeInfinity));
        foreach (ref readonly Vector4 edge in edges)
        {
            // In double, so that a path far from its origin keeps its shape.
            AddEdge(
                new Vector4(
                    (float)(((double)edge.X * scale) - origin.X),
                    (float)(((double)edge.Y * scale) - origin.Y),
                    (float)(((double)edge.Z * scale) - origin.X),
                    (float)(((double)edge.W * scale) - origin.Y)
                )
            );
        }

        Finish(fillRule);
    }

    private static void Clear(ref int[] items, int count)
    {
        if (items.Length < count)
        {
            items = new int[Math.Max(count, items.Length * 2)];
        }
        else
        {
            items.AsSpan(0, count).Clear();
        }
    }

    private static void Reserve<T>(ref T[] items, int count)
    {
        if (items.Length < count)
        {
            Array.Resize(ref items, Math.Max(count, items.Length * 2));
        }
    }

    // The part of an edge between two heights.
    private static bool TryCutRow(ref Vector4 edge, float top, float bottom)
    {
        if (MathF.Max(edge.Y, edge.W) <= top || MathF.Min(edge.Y, edge.W) >= bottom)
        {
            return false;
        }

        Vector4 whole = edge;
        float slope = whole.W == whole.Y ? 0 : (whole.Z - whole.X) / (whole.W - whole.Y);
        float from = Math.Clamp(whole.Y, top, bottom);
        float to = Math.Clamp(whole.W, top, bottom);
        edge = new Vector4(
            from == whole.Y ? whole.X : whole.X + ((from - whole.Y) * slope),
            from,
            to == whole.W ? whole.Z : whole.X + ((to - whole.Y) * slope),
            to
        );
        return true;
    }

    private void AddEdge(Vector4 edge)
    {
        int firstRow = Math.Max(RowOf(MathF.Min(edge.Y, edge.W) - Margin, _rows), 0);
        int lastRow = RowOf(MathF.Max(edge.Y, edge.W) + Margin, _rows);
        for (int row = firstRow; row <= lastRow; row++)
        {
            float top = (row * Size) - Margin;
            if (edge.Y <= top != edge.W <= top)
            {
                // Every corner to the right of the crossing has it on its left.
                float x = edge.X + ((top - edge.Y) / (edge.W - edge.Y) * (edge.Z - edge.X));
                int column = Math.Max(RowOf(x + Margin, _columns) + 1, 0);
                if (column < _columns)
                {
                    _turns[(row * _columns) + column] += edge.W > edge.Y ? 1 : -1;
                }
            }

            if (row == _rows)
            {
                // Only the corners under the last row, which say whether what is below its edges is inside.
                break;
            }

            Vector4 part = edge;
            if (TryCutRow(ref part, top, top + Size + (2 * Margin)))
            {
                ref Vector2 heights = ref _heights[row];
                heights.X = MathF.Min(heights.X, MathF.Min(part.Y, part.W));
                heights.Y = MathF.Max(heights.Y, MathF.Max(part.Y, part.W));
                AddToRow(part, row * _columns);
            }
        }
    }

    // The row or column of a place, kept near the grid: a place far outside does not fit in an int.
    private static int RowOf(float place, int count) => (int)MathF.Floor(Math.Clamp(place / Size, -1, count));

    // Cuts the part of an edge in one row at the sides of each cell it reaches.
    private void AddToRow(Vector4 edge, int rowStart)
    {
        float low = MathF.Min(edge.X, edge.Z);
        float high = MathF.Max(edge.X, edge.Z);
        int first = Math.Max(RowOf(low - Margin, _columns), 0);
        int last = Math.Min(RowOf(high + Margin, _columns), _columns - 1);
        float slope = high == low ? 0 : (edge.W - edge.Y) / (edge.Z - edge.X);
        for (int column = first; column <= last; column++)
        {
            float left = (column * Size) - Margin;
            float right = left + Size + (2 * Margin);
            if (high <= left || low >= right)
            {
                continue;
            }

            float from = Math.Clamp(edge.X, left, right);
            float to = Math.Clamp(edge.Z, left, right);
            var part = new Vector4(
                from,
                from == edge.X ? edge.Y : edge.Y + ((from - edge.X) * slope),
                to,
                to == edge.Z ? edge.W : edge.Y + ((to - edge.X) * slope)
            );
            Reserve(ref _pieces, _pieceCount + 1);
            _pieces[_pieceCount++] = new Piece(rowStart + column, part);
            _counts[rowStart + column]++;
        }
    }

    // Gives each cell its place among the edges, joins the cells of a row that are covered whole, and puts the edges in their places.
    private void Finish(FillRule fillRule)
    {
        int start = 0;
        bool isOutside = IsOutside(0, fillRule);
        for (int row = 0; row < _rows; row++)
        {
            // Above the first edge and below the last one nothing of a row is inside when no corner there is, and the quads leave it out: a
            // flat line is a few pixels high. The cells of a row are as high as each other, so that they still share their corners.
            bool isOutsideBelow = IsOutside(row + 1, fillRule);
            Vector2 heights = _heights[row] - new Vector2(row * Size);
            int top = isOutside ? (int)Math.Clamp(MathF.Floor(heights.X) - Margin, 0, Size) : 0;
            int bottom = isOutsideBelow ? (int)Math.Clamp(MathF.Ceiling(heights.Y) + Margin, 0, Size) : Size;
            isOutside = isOutsideBelow;
            int turns = 0;
            int whole = -1;
            for (int column = 0; column < _columns; column++)
            {
                int cell = (row * _columns) + column;
                turns += _turns[cell];
                int count = _counts[cell];
                if (count > 0 || !IsInside(fillRule, turns))
                {
                    AddWhole(row, ref whole, column);
                }
                else if (whole < 0)
                {
                    whole = column;
                }

                if (count > 0)
                {
                    AddCell(new PathCell(column, 1, row, start, count, turns, top, bottom));
                    _counts[cell] = start;
                    start += count;
                }
            }

            AddWhole(row, ref whole, _columns);
        }

        Reserve(ref _edges, start);
        _edgeCount = start;
        foreach (ref readonly Piece piece in _pieces.AsSpan(0, _pieceCount))
        {
            _edges[_counts[piece.Cell]++] = piece.Edge;
        }
    }

    // Whether the path turns around none of the corners that the sums of a row's cells start from.
    private bool IsOutside(int row, FillRule fillRule)
    {
        int turns = 0;
        foreach (int turn in _turns.AsSpan(row * _columns, _columns))
        {
            turns += turn;
            if (IsInside(fillRule, turns))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsInside(FillRule fillRule, int turns) => fillRule == FillRule.EvenOdd ? (turns & 1) != 0 : turns != 0;

    private void AddWhole(int row, ref int whole, int end)
    {
        if (whole >= 0)
        {
            AddCell(new PathCell(whole, end - whole, row, 0, 0, 0, 0, Size));
            whole = -1;
        }
    }

    private void AddCell(in PathCell cell)
    {
        Reserve(ref _cells, _cellCount + 1);
        _cells[_cellCount++] = cell;
    }

    private readonly struct Piece(int cell, Vector4 edge)
    {
        public readonly int Cell = cell;
        public readonly Vector4 Edge = edge;
    }
}
