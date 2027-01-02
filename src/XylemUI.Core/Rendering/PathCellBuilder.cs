using System.Numerics;

namespace XylemUI;

/// <summary>
/// Gives each path of a display list its cells before the list is drawn (design §5.0, "How a path is drawn"), and keeps them for the draws
/// after it: a frame whose paths did not change computes nothing. The renderers of all windows share one, on the UI thread, because
/// windows draw the same shapes.
/// </summary>
internal sealed class PathCellBuilder
{
    // The most units a grid is wide or high. A larger path has larger cells on the screen, which hold more edges each: its coverage is
    // computed from the same edges, and the number of cells stays below 512 by 512.
    private const float MostUnits = 512 * PathCells.Size;

    /// <summary>
    /// How many bytes of cells are kept. Those the running draw uses are kept past it.
    /// </summary>
    internal const long KeptBytes = 32 * 1024 * 1024;

    private readonly List<PathCellSet.Entry> _kept = [];
    private readonly PathEdges _edges = new();
    private readonly PathLines _drawnLines = new();
    private long _frame;

    /// <summary>
    /// Gets the builder of the UI thread.
    /// </summary>
    internal static PathCellBuilder Shared { get; } = new();

    /// <summary>
    /// Gets the number of bytes of the cells kept.
    /// </summary>
    internal long Bytes { get; private set; }

    /// <summary>
    /// Gets the number of the cells of the list given last, and for a shadow also the most quads around the shape.
    /// </summary>
    internal int CellCount { get; private set; }

    /// <summary>
    /// Gets the number of the edges of those cells, a path's counted each time it is drawn.
    /// </summary>
    internal int EdgeCount { get; private set; }

    /// <summary>
    /// Gets how many times cells were made, for the tests of what a frame computes again.
    /// </summary>
    internal int BuildCount { get; private set; }

    /// <summary>
    /// Starts the draw of a picture: cells that earlier draws used may be written over, and when more than <see cref="KeptBytes"/> are kept,
    /// the ones not drawn for longest are dropped, down to three quarters, so that this is not done at each draw.
    /// </summary>
    /// <param name="keptBytes">The limit, for tests.</param>
    internal void BeginFrame(long keptBytes = KeptBytes)
    {
        _frame++;
        if (Bytes > keptBytes)
        {
            Drop(keptBytes / 4 * 3);
        }
    }

    /// <summary>
    /// Finds or makes the cells of every path of a list, and counts them.
    /// </summary>
    /// <param name="list">The list.</param>
    internal void Prepare(DisplayList list)
    {
        CellCount = 0;
        EdgeCount = 0;
        foreach (ref PathRecord record in list.PathsToPrepare)
        {
            if (record.Form != PathForm.Cells)
            {
                record.Cells = null;
                continue;
            }

            Vector2 size = record.High - record.Low;
            float scale = MathF.Min(list.Scale * record.Span, MostUnits / MathF.Max(size.X, size.Y));
            if (!(scale > 0))
            {
                // A transform that flattens the plane shows nothing.
                record.Cells = null;
                continue;
            }

            PathCellSet.Entry entry = record.Path.CellSet.Take(record, scale, list.Scale * record.LongSpan, _frame, out bool isMade);
            PathCells cells = entry.Cells;
            if (isMade)
            {
                Fill(list, record, scale, cells);
                Count(entry);
            }

            record.Cells = cells;
            CellCount += record.MostQuads;
            EdgeCount += cells.Edges.Length;
        }
    }

    /// <summary>
    /// Returns the edges of a drawn path's outline: those of its lines and its curves cut into lines, or those around its stroke.
    /// </summary>
    /// <param name="list">The list the path is in.</param>
    /// <param name="record">The drawn path.</param>
    /// <param name="isLight">Whether the curves are cut as coarsely as <see cref="PathPaint.Light"/> allows.</param>
    /// <returns>The edges, in the path's logical pixels, valid until the next call.</returns>
    internal ReadOnlySpan<Vector4> Outline(DisplayList list, in PathRecord record, bool isLight = false)
    {
        // The pixels the curves are cut for: fewer of them allow a larger error in each.
        float scale = list.Scale * record.LongSpan * (isLight ? PathLines.DrawnTolerance / PathLines.LightTolerance : 1);
        PathLines lines = _drawnLines;
        list.GetPath(record, out ReadOnlySpan<PathVerb> verbs, out ReadOnlySpan<Vector2> points);
        if (record.Path.Version == record.Version && !record.Path.Lines().HasCurves)
        {
            lines = record.Path.Lines();
        }
        else
        {
            lines.Set(verbs, points, record.Version, scale);
        }

        _edges.Clear();
        if (record.IsStroke)
        {
            _ = StrokeOutline<PathEdges.Sink>.Write(lines, points, record.Stroke, new PathEdges.Sink(_edges), scale);
        }
        else
        {
            foreach (ref readonly PathLine line in lines.Items)
            {
                _edges.Add(line.From, line.To);
            }
        }

        return _edges.Items;
    }

    private void Count(PathCellSet.Entry entry)
    {
        if (entry.Bytes == 0)
        {
            _kept.Add(entry);
        }

        long bytes = entry.Cells.Bytes;
        Bytes += bytes - entry.Bytes;
        entry.Bytes = bytes;
    }

    private void Drop(long bytes)
    {
        _kept.Sort(static (a, b) => b.Frame.CompareTo(a.Frame));
        while (Bytes > bytes && _kept.Count > 0)
        {
            PathCellSet.Entry oldest = _kept[^1];
            _kept.RemoveAt(_kept.Count - 1);
            Bytes -= oldest.Bytes;
            oldest.Drop();
        }
    }

    private void Fill(DisplayList list, in PathRecord record, float scale, PathCells cells)
    {
        BuildCount++;
        cells.Set(Outline(list, record), record.IsStroke ? FillRule.NonZero : record.FillRule, scale, record.Low, record.High);
    }
}
