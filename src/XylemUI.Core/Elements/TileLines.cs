using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The lines of a virtualized list whose items are tiles (design §3.4, "タイルの格子", <see cref="VirtualOptions.Tiles"/>): the
/// number of tiles in a line, the tiles' lengths and places across, and the cache of the lines that gives an item's position and the
/// item at a position. Without items that take a line of their own, item <c>i</c> is in line <c>i / n</c>, and both are a division.
/// With them, the items are cut into segments, each a run of tiles followed by one such item (the last segment, the run after the
/// last of them, has none), held in a B+ tree whose branches sum their tiles, lines, and measured lengths (the owner's decision of
/// 2026-12-21): a position is found in the logarithm of the number of segments, and so is a splice, one that adds or removes such an
/// item included; a change of the number of tiles in a line sums the segments again in proportion to their number.
/// </summary>
internal sealed class TileLines
{
    // The most segments put into the tree in one call: the scratch stays far below the large object heap.
    private const int Batch = 256;

    private readonly TileLayout _layout;
    private readonly float? _estimated;
    private readonly SummedTree<TileSegment, SegmentSum, SegmentSum> _segments = new();
    private readonly TileSegment[] _scratch = new TileSegment[Batch];

    // The content box's length across the last layout gave (NaN before one has), and what it gives: the tiles in a line, their
    // length across and along, the start of the first column and the distance from one column to the next.
    private float _width = float.NaN;
    private int _columns = 1;
    private float _tileCross;
    private float _tileMain;
    private float _firstColumn;
    private float _columnStep;

    // Where the content box's start is in the box's border box, along and across, from the last layout.
    private float _originMain;
    private float _originCross;

    // The number of items.
    private int _count;

    // The mean that the items not measured take while it is kept (KeepMean), or not a number.
    private float _keptMean = float.NaN;

    /// <summary>
    /// Initializes a new instance of the <see cref="TileLines"/> class, with no items.
    /// </summary>
    /// <param name="layout">The grid's options.</param>
    /// <param name="estimated">The length taken for an item that takes a line and is not measured yet, or <see langword="null"/> for
    /// the mean of those measured (<see cref="VirtualOptions.EstimatedExtent"/>).</param>
    internal TileLines(TileLayout layout, float? estimated)
    {
        _layout = layout;
        _estimated = estimated;
        _segments.Insert(0, [new TileSegment(0, 0, false, float.NaN)]);
    }

    /// <summary>
    /// Gets a value indicating whether a layout gave the content box's length across, which the positions need.
    /// </summary>
    internal bool Known => !float.IsNaN(_width);

    /// <summary>
    /// Gets the number of tiles in a line.
    /// </summary>
    internal int Columns => _columns;

    /// <summary>
    /// Gets a tile's length across the axis that scrolls.
    /// </summary>
    internal float TileCross => _tileCross;

    /// <summary>
    /// Gets a tile's length along the axis that scrolls.
    /// </summary>
    internal float TileMain => _tileMain;

    /// <summary>
    /// Gets the length across the tiles of a full line take, with the space between them.
    /// </summary>
    internal float LineCross => (_columns * _tileCross) + ((_columns - 1) * _layout.CrossSpacing);

    /// <summary>
    /// Gets the number of items that take a line of their own.
    /// </summary>
    internal int FullCount => _segments.Summary.Full;

    /// <summary>
    /// Gets the number of segments (<see cref="FullCount"/> and 1).
    /// </summary>
    internal int SegmentCount => _segments.Count;

    // A line's length along the axis with the space after it.
    private float Stride => _tileMain + _layout.MainSpacing;

    // The length taken for an item that takes a line and is not measured: the option's, the mean of those measured, or 0.
    private float Estimate
    {
        get
        {
            SegmentSum sum = _segments.Summary;
            return _estimated
                ?? (
                    sum.Measured == 0 ? 0
                    : float.IsNaN(_keptMean) ? (float)(sum.Length / sum.Measured)
                    : _keptMean
                );
        }
    }

    /// <summary>
    /// Keeps the mean that the items not measured take as it is now, if it is not kept yet, or lets it follow the items measured again.
    /// </summary>
    /// <param name="keep">Whether the mean is kept.</param>
    internal void KeepMean(bool keep)
    {
        if (float.IsNaN(_keptMean) != keep)
        {
            return;
        }

        float mean = Estimate;
        _keptMean = keep && mean > 0 ? mean : float.NaN;
    }

    /// <summary>
    /// Takes the content box's length across, at the start of a layout of the box, and finds the tiles' number and lengths from it.
    /// A change of the number of tiles in a line counts the segments' lines again.
    /// </summary>
    /// <param name="width">The length; a value that is not a finite length keeps the last one.</param>
    internal void Begin(float width)
    {
        if (!float.IsFinite(width) || width < 0)
        {
            return;
        }

        TileLayout layout = _layout;
        float spacing = layout.CrossSpacing;
        int columns = layout.Columns ?? CountColumns(width, layout.MinTileExtent!.Value, spacing, layout.MaxColumns);
        float cross = layout.Stretch == TileStretch.Fill ? Math.Max(0, (width - (spacing * (columns - 1))) / columns) : layout.MinTileExtent!.Value;
        _tileCross = cross;
        _tileMain = layout.TileExtent ?? (cross / layout.AspectRatio!.Value);
        float free = layout.Stretch == TileStretch.Fill ? 0 : Math.Max(0, width - ((columns * cross) + ((columns - 1) * spacing)));
        (float first, float extra) = layout.Justify switch
        {
            TileJustify.Center => (free / 2, 0f),
            TileJustify.End => (free, 0f),
            TileJustify.SpaceAround => (free / columns / 2, free / columns),
            TileJustify.SpaceBetween => (0f, columns > 1 ? free / (columns - 1) : 0),
            TileJustify.SpaceEvenly => (free / (columns + 1), free / (columns + 1)),
            _ => (0f, 0f),
        };
        _firstColumn = first;
        _columnStep = cross + spacing + extra;
        _width = width;
        if (columns != _columns)
        {
            _columns = columns;
            CountLines();
        }
    }

    /// <summary>
    /// Notes where the content box starts in the box's border box, for <see cref="RectOf"/>.
    /// </summary>
    /// <param name="main">The start along the axis that scrolls.</param>
    /// <param name="cross">The start across.</param>
    internal void SetOrigin(float main, float cross)
    {
        _originMain = main;
        _originCross = cross;
    }

    /// <summary>
    /// The number of tiles of the least length that fit a length across, with the space between them: at least 1, at most the bound.
    /// </summary>
    /// <param name="width">The length across.</param>
    /// <param name="min">The least length of a tile.</param>
    /// <param name="spacing">The space between two tiles.</param>
    /// <param name="max">The most tiles.</param>
    /// <returns>The number.</returns>
    internal static int CountColumns(float width, float min, float spacing, int max)
    {
        double fit = Math.Floor((width + (double)spacing) / (min + (double)spacing));
        return fit >= max ? max : Math.Max(1, (int)fit);
    }

    /// <summary>
    /// Takes new items: finds the items that take a line, with the lengths known for them.
    /// </summary>
    /// <param name="count">The number of items.</param>
    /// <param name="fullLine">The function that names the items that take a line, or <see langword="null"/>.</param>
    /// <param name="lengths">The measured length of each item by index, NaN for none; empty when none is known.</param>
    internal void Reset(int count, Func<int, bool>? fullLine, ReadOnlySpan<float> lengths)
    {
        _count = count;
        _segments.Clear();
        int held = 0;
        int run = fullLine is null ? count : 0;
        if (fullLine is not null)
        {
            for (int i = 0; i < count; i++)
            {
                if (!fullLine(i))
                {
                    run++;
                    continue;
                }

                if (held == Batch)
                {
                    _segments.Insert(_segments.Count, _scratch);
                    held = 0;
                }

                _scratch[held++] = Segment(run, true, i < lengths.Length ? lengths[i] : float.NaN);
                run = 0;
            }
        }

        if (held == Batch)
        {
            _segments.Insert(_segments.Count, _scratch);
            held = 0;
        }

        _scratch[held++] = Segment(run, false, float.NaN);
        _segments.Insert(_segments.Count, _scratch.AsSpan(0, held));
    }

    /// <summary>
    /// Takes the removal of items, before the items after them move down.
    /// </summary>
    /// <param name="start">The first index removed.</param>
    /// <param name="count">The number removed.</param>
    internal void Remove(int start, int count)
    {
        if (count <= 0)
        {
            return;
        }

        Spot from = Locate(start);
        Spot to = Locate(start + count);
        _count -= count;
        if (from.Ordinal == to.Ordinal)
        {
            TileSegment segment = from.Segment;
            Write(from, Segment(segment.Tiles - (to.At - from.At), segment.Full, segment.Length));
            return;
        }

        // The items that take a line from the first segment to the one before the last go; the segments between join the first,
        // which takes the last one's item.
        TileSegment last = to.Segment;
        Write(from, Segment(from.At + last.Tiles - to.At, last.Full, last.Length));
        _segments.Remove(from.Ordinal + 1, to.Ordinal - from.Ordinal);
    }

    /// <summary>
    /// Takes the insertion of items, once the items are in the list.
    /// </summary>
    /// <param name="start">The first index inserted.</param>
    /// <param name="count">The number inserted.</param>
    /// <param name="fullLine">The function that names the items that take a line, or <see langword="null"/>.</param>
    internal void Insert(int start, int count, Func<int, bool>? fullLine)
    {
        if (count <= 0)
        {
            return;
        }

        Spot spot = Locate(start);
        _count += count;
        TileSegment segment = spot.Segment;
        int added = 0;
        if (fullLine is not null)
        {
            for (int i = 0; i < count; i++)
            {
                added += fullLine(start + i) ? 1 : 0;
            }
        }

        if (added == 0)
        {
            Write(spot, Segment(segment.Tiles + count, segment.Full, segment.Length));
            return;
        }

        // The segment splits at the insertion: its tiles before it end at the first new item that takes a line, the new segments
        // follow, and the last takes the segment's tiles after the insertion and its own item.
        int tail = segment.Tiles - spot.At;
        int run = spot.At;
        bool first = true;
        int place = spot.Ordinal + 1;
        int held = 0;
        for (int i = 0; i < count; i++)
        {
            if (!fullLine!(start + i))
            {
                run++;
                continue;
            }

            TileSegment made = Segment(run, true, float.NaN);
            run = 0;
            if (first)
            {
                Write(spot, made);
                first = false;
                continue;
            }

            if (held == Batch)
            {
                _segments.Insert(place, _scratch);
                place += held;
                held = 0;
            }

            _scratch[held++] = made;
        }

        if (held == Batch)
        {
            _segments.Insert(place, _scratch);
            place += held;
            held = 0;
        }

        _scratch[held++] = Segment(run + tail, segment.Full, segment.Length);
        _segments.Insert(place, _scratch.AsSpan(0, held));
    }

    /// <summary>
    /// Returns whether an item takes a line of its own.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>Whether it does.</returns>
    internal bool IsFull(int index) => FullCount > 0 && Locate(index) is { Holds: true };

    /// <summary>
    /// Records the length an item that takes a line took along the axis that scrolls; a tile's is not recorded.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="length">The length, margins included.</param>
    internal void SetLength(int index, float length)
    {
        if (FullCount == 0)
        {
            return;
        }

        Spot spot = Locate(index);
        if (spot.Holds && spot.Segment.Length != length)
        {
            Write(spot, spot.Segment with { Length = length });
        }
    }

    /// <summary>
    /// Returns the position of an item's line along the axis that scrolls, from the content's start; for the number of items, the end
    /// of the last line with the space after it.
    /// </summary>
    /// <param name="index">The index, from 0 to the number of items.</param>
    /// <returns>The position.</returns>
    internal float PositionOf(int index)
    {
        if (FullCount == 0)
        {
            int line = index >= _count ? Lines(_count) : index / _columns;
            return line * Stride;
        }

        Spot spot = Locate(index);
        float start = StartOf(in spot.Before);
        int tiles = spot.Segment.Tiles;
        return spot.At < tiles ? start + (spot.At / _columns * Stride) : start + (spot.Segment.Lines * Stride);
    }

    /// <summary>
    /// Returns the length of the items' lines along the axis that scrolls, with the spaces between them.
    /// </summary>
    /// <returns>The length.</returns>
    internal float ContentLength() => _count == 0 ? 0 : PositionOf(_count) - _layout.MainSpacing;

    /// <summary>
    /// Returns the length of an item's line along the axis that scrolls: a tile's, or the measured or estimated length of an item
    /// that takes a line.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The length.</returns>
    internal float LengthOf(int index)
    {
        if (FullCount == 0)
        {
            return _tileMain;
        }

        Spot spot = Locate(index);
        if (!spot.Holds)
        {
            return _tileMain;
        }

        float length = spot.Segment.Length;
        return float.IsNaN(length) ? Estimate : length;
    }

    /// <summary>
    /// Returns the first item of the line at a position along the axis that scrolls: the last line that starts at or before it,
    /// clamped to the items; 0 with no items.
    /// </summary>
    /// <param name="position">The position, from the content's start.</param>
    /// <returns>The item's index.</returns>
    internal int IndexAt(float position)
    {
        if (_count == 0)
        {
            return 0;
        }

        float stride = Stride;
        if (FullCount == 0)
        {
            int lines = Lines(_count);
            int line = stride > 0 ? (int)Math.Clamp(Math.Floor(position / stride), 0, lines - 1) : 0;
            return Math.Min(line * _columns, _count - 1);
        }

        Spot spot = SegmentAt(position);
        double into = position - StartOf(in spot.Before);
        int first = spot.Before.Tiles + spot.Before.Full;
        TileSegment segment = spot.Segment;
        if (!segment.Full || into < segment.Lines * (double)stride)
        {
            if (segment.Lines == 0)
            {
                return Math.Min(first, _count - 1);
            }

            int line = stride > 0 ? (int)Math.Clamp(Math.Floor(into / stride), 0, segment.Lines - 1) : 0;
            return Math.Min(first + (line * _columns), _count - 1);
        }

        return first + segment.Tiles;
    }

    /// <summary>
    /// Returns the items of an item's line: its tiles, or the item alone when it takes the line.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The range.</returns>
    internal IndexRange LineOf(int index)
    {
        if (FullCount == 0)
        {
            int start = index / _columns * _columns;
            return new IndexRange(start, Math.Min(start + _columns, _count));
        }

        Spot spot = Locate(index);
        int tiles = spot.Segment.Tiles;
        if (spot.At >= tiles)
        {
            return new IndexRange(index, index + 1);
        }

        int runStart = index - spot.At;
        int lineStart = runStart + (spot.At / _columns * _columns);
        return new IndexRange(lineStart, Math.Min(lineStart + _columns, runStart + tiles));
    }

    /// <summary>
    /// Returns an item's place in its line, from 0, or -1 for an item that takes the line.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The place.</returns>
    internal int ColumnOf(int index)
    {
        if (FullCount == 0)
        {
            return index % _columns;
        }

        Spot spot = Locate(index);
        return spot.At < spot.Segment.Tiles ? spot.At % _columns : -1;
    }

    /// <summary>
    /// Returns where an item goes across, from the content box's start, and its length across.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="length">The length across: the tile's, or the content box's for an item that takes the line.</param>
    /// <returns>The position.</returns>
    internal float CrossOf(int index, out float length)
    {
        int column = ColumnOf(index);
        if (column < 0)
        {
            length = Known ? _width : 0;
            return 0;
        }

        length = _tileCross;
        return _firstColumn + (column * _columnStep);
    }

    /// <summary>
    /// Returns where a place in a line starts across, in the coordinates of the box's border box, from the last layout: the places
    /// are the same in every line, a last line with fewer tiles included.
    /// </summary>
    /// <param name="column">The place in the line, from 0.</param>
    /// <returns>The position across.</returns>
    internal float ColumnStart(int column) => _originCross + _firstColumn + (column * _columnStep);

    /// <summary>
    /// Returns the rectangle an item's row takes, made or not, in the coordinates of the box's border box with its content not
    /// scrolled, the coordinates the rows are laid out in, from the last layout; an item that takes a line is as long along as it was
    /// measured or is estimated.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="horizontal">Whether the box scrolls along the horizontal axis.</param>
    /// <returns>The rectangle.</returns>
    internal Rect RectOf(int index, bool horizontal)
    {
        float cross = _originCross + CrossOf(index, out float across);
        float main = _originMain + PositionOf(index);
        float along = LengthOf(index);
        return horizontal ? new Rect(main, cross, along, across) : new Rect(cross, main, across, along);
    }

    /// <summary>
    /// Checks the segments' tree (<see cref="SummedTree{TItem, TSummary, TOps}.Violation"/>) and that its items count the items.
    /// </summary>
    /// <returns>A description of the first broken rule, or <see langword="null"/>.</returns>
    internal string? Violation()
    {
        SegmentSum sum = _segments.Summary;
        return _segments.Violation() ?? (sum.Tiles + sum.Full != _count ? "the segments do not count the items" : null);
    }

    // The lines a run of tiles takes.
    private int Lines(int tiles) => (tiles + _columns - 1) / _columns;

    private TileSegment Segment(int tiles, bool full, float length) => new(tiles, Lines(tiles), full, length);

    // The position of a segment's start from the summary of the segments before it: their lines, the items that take a line, and
    // the spaces after each.
    private float StartOf(in SegmentSum before) =>
        (float)(
            (before.Lines * (double)Stride)
            + before.Length
            + ((before.Full - before.Measured) * (double)Estimate)
            + (before.Full * (double)_layout.MainSpacing)
        );

    // A change of the number of tiles in a line: each segment's lines, and the sums, in proportion to the segments.
    private void CountLines()
    {
        for (
            SummedTree<TileSegment, SegmentSum, SegmentSum>.Leaf? leaf = SummedTree<TileSegment, SegmentSum, SegmentSum>.FirstLeaf(_segments.Root);
            leaf is not null;
            leaf = SummedTree<TileSegment, SegmentSum, SegmentSum>.NextLeaf(leaf)
        )
        {
            TileSegment[] items = leaf.Items;
            for (int j = 0; j < leaf.Count; j++)
            {
                items[j] = items[j] with { Lines = Lines(items[j].Tiles) };
            }
        }

        _segments.SumAll();
    }

    // Writes a segment where a spot found it, and the sums above it.
    private static void Write(in Spot spot, TileSegment segment)
    {
        spot.Leaf.Items[spot.Offset] = segment;
        SummedTree<TileSegment, SegmentSum, SegmentSum>.Refresh(spot.Leaf);
    }

    // The segment an index falls in, and its place there: a tile of the run when below the segment's tiles, else the segment's item
    // that takes a line (or, in the last segment, the end). Each segment weighs its tiles and its item.
    private Spot Locate(int index)
    {
        int rest = index;
        int ordinal = 0;
        SegmentSum before = default;
        SummedTree<TileSegment, SegmentSum, SegmentSum>.Node node = _segments.Root;
        while (node is SummedTree<TileSegment, SegmentSum, SegmentSum>.Branch branch)
        {
            int i = 0;
            for (int last = branch.Size - 1; i < last; i++)
            {
                ref SegmentSum sum = ref branch.Summaries[i];
                int weight = sum.Tiles + sum.Full;
                if (rest < weight)
                {
                    break;
                }

                rest -= weight;
                before = SegmentSum.Add(in before, in sum);
                ordinal += branch.Counts[i];
            }

            node = branch.Children[i];
        }

        var leaf = (SummedTree<TileSegment, SegmentSum, SegmentSum>.Leaf)node;
        int j = 0;
        for (int last = leaf.Count - 1; j < last; j++)
        {
            ref TileSegment segment = ref leaf.Items[j];
            int weight = segment.Tiles + (segment.Full ? 1 : 0);
            if (rest < weight)
            {
                break;
            }

            rest -= weight;
            before = SegmentSum.Add(in before, SegmentSum.Of(segment));
        }

        return new Spot(leaf, j, ordinal + j, rest, before);
    }

    // The segment whose start is the last at or before a position.
    private Spot SegmentAt(float position)
    {
        double stride = Stride;
        double spacing = _layout.MainSpacing;
        double estimate = Estimate;
        double start = 0;
        int ordinal = 0;
        SegmentSum before = default;
        SummedTree<TileSegment, SegmentSum, SegmentSum>.Node node = _segments.Root;
        while (node is SummedTree<TileSegment, SegmentSum, SegmentSum>.Branch branch)
        {
            int i = 0;
            for (int last = branch.Size - 1; i < last; i++)
            {
                ref SegmentSum sum = ref branch.Summaries[i];
                double extent = (sum.Lines * stride) + sum.Length + ((sum.Full - sum.Measured) * estimate) + (sum.Full * spacing);
                if (position < start + extent)
                {
                    break;
                }

                start += extent;
                before = SegmentSum.Add(in before, in sum);
                ordinal += branch.Counts[i];
            }

            node = branch.Children[i];
        }

        var leaf = (SummedTree<TileSegment, SegmentSum, SegmentSum>.Leaf)node;
        int j = 0;
        for (int last = leaf.Count - 1; j < last; j++)
        {
            SegmentSum sum = SegmentSum.Of(leaf.Items[j]);
            double extent = (sum.Lines * stride) + sum.Length + ((sum.Full - sum.Measured) * estimate) + (sum.Full * spacing);
            if (position < start + extent)
            {
                break;
            }

            start += extent;
            before = SegmentSum.Add(in before, in sum);
        }

        return new Spot(leaf, j, ordinal + j, 0, before);
    }

    // Where a walk ended: the leaf and the segment's place in it, the segment's place among all, the place of the index in the
    // segment, and the summary of the segments before it.
    private readonly struct Spot(SummedTree<TileSegment, SegmentSum, SegmentSum>.Leaf leaf, int offset, int ordinal, int at, SegmentSum before)
    {
        public readonly SummedTree<TileSegment, SegmentSum, SegmentSum>.Leaf Leaf = leaf;
        public readonly int Offset = offset;
        public readonly int Ordinal = ordinal;
        public readonly int At = at;
        public readonly SegmentSum Before = before;

        public TileSegment Segment => Leaf.Items[Offset];

        // Whether the index is the segment's item that takes a line.
        public bool Holds => Segment.Full && At == Segment.Tiles;
    }
}

/// <summary>
/// A segment of a grid's items (<see cref="TileLines"/>): a run of tiles and the lines they take, followed by an item that takes a
/// line of its own, except in the last segment, with that item's measured length.
/// </summary>
/// <param name="Tiles">The tiles of the run.</param>
/// <param name="Lines">The lines they take.</param>
/// <param name="Full">Whether an item that takes a line follows the run.</param>
/// <param name="Length">The measured length of that item, or NaN.</param>
internal readonly record struct TileSegment(int Tiles, int Lines, bool Full, float Length)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TileSegment";
        }

        var text = RecordText.Begin("TileSegment");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The summary of a run of a grid's segments (<see cref="TileSegment"/>): their tiles, lines, and items that take a line, and the
/// measured lengths of those items and their number.
/// </summary>
/// <param name="Tiles">The tiles.</param>
/// <param name="Lines">The lines of the tiles.</param>
/// <param name="Full">The items that take a line.</param>
/// <param name="Length">The sum of their measured lengths.</param>
/// <param name="Measured">The number of them measured.</param>
internal readonly record struct SegmentSum(int Tiles, int Lines, int Full, double Length, int Measured) : ITreeSummary<TileSegment, SegmentSum>
{
    /// <inheritdoc/>
    public static TileSegment Empty => new(0, 0, false, float.NaN);

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SegmentSum";
        }

        var text = RecordText.Begin("SegmentSum");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Returns the summary of one segment.
    /// </summary>
    /// <param name="segment">The segment.</param>
    /// <returns>The summary.</returns>
    public static SegmentSum Of(in TileSegment segment)
    {
        bool measured = segment.Full && !float.IsNaN(segment.Length);
        return new SegmentSum(segment.Tiles, segment.Lines, segment.Full ? 1 : 0, measured ? segment.Length : 0, measured ? 1 : 0);
    }

    /// <inheritdoc/>
    public static SegmentSum Of(ReadOnlySpan<TileSegment> items)
    {
        SegmentSum sum = default;
        foreach (ref readonly TileSegment segment in items)
        {
            sum = Add(in sum, Of(in segment));
        }

        return sum;
    }

    /// <inheritdoc/>
    public static SegmentSum Add(in SegmentSum a, in SegmentSum b) =>
        new(a.Tiles + b.Tiles, a.Lines + b.Lines, a.Full + b.Full, a.Length + b.Length, a.Measured + b.Measured);
}
