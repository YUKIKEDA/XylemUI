namespace XylemUI;

/// <summary>
/// One quad of a drawn path: a cell with the edges in it, or a run of cells of one row that the path covers whole (design §5.0, "How a
/// path is drawn").
/// </summary>
/// <param name="column">The first column.</param>
/// <param name="columns">The number of columns: 1 for a cell with edges.</param>
/// <param name="row">The row.</param>
/// <param name="start">The index of the first edge.</param>
/// <param name="count">The number of edges, or 0 for a run that is covered whole.</param>
/// <param name="backdrop">How often the path turns around the corner that the cell's sums start from.</param>
/// <param name="top">The first unit of the row that the path may cover a part of.</param>
/// <param name="bottom">The unit after the last one.</param>
internal readonly struct PathCell(int column, int columns, int row, int start, int count, int backdrop, int top, int bottom)
{
    /// <summary>The first column.</summary>
    public readonly int Column = column;

    /// <summary>The number of columns.</summary>
    public readonly int Columns = columns;

    /// <summary>The row.</summary>
    public readonly int Row = row;

    /// <summary>The index of the first edge.</summary>
    public readonly int Start = start;

    /// <summary>The number of edges, or 0 for a run that is covered whole.</summary>
    public readonly int Count = count;

    /// <summary>How often the path turns around the corner that the cell's sums start from.</summary>
    public readonly int Backdrop = backdrop;

    /// <summary>The first unit of the row that the path may cover a part of, with its smoothed edges: the same in every cell of a row.</summary>
    public readonly byte Top = (byte)top;

    /// <summary>The unit after the last one.</summary>
    public readonly byte Bottom = (byte)bottom;
}
