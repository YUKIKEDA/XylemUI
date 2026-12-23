using System.Numerics;
using System.Runtime.InteropServices;

namespace PathSpike;

/// <summary>One quad of the frame, drawn by one instanced call as the framework's renderer draws its own.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Quad
{
    /// <summary>The edges in pixels.</summary>
    public Vector4 Edges;

    /// <summary>Mask: the texel at the top left. Cell: the path's point at the top left, path units per pixel, the cell's left limit.</summary>
    public Vector4 Aux;
    public uint Color;
    public uint Kind;
    public uint Start;
    public uint CountAndBackdrop;
}

internal static class Kinds
{
    public const uint Solid = 0;
    public const uint Mask = 1;
    public const uint Cell = 2;
}

/// <summary>A way to draw: what it keeps, what it makes again for a motion, and what it writes each frame.</summary>
internal abstract class Way
{
    public abstract string Name { get; }

    /// <summary>The quads of the frame, for the ways drawn with quads.</summary>
    public Buf<Quad> Quads { get; } = new();

    /// <summary>Makes what the scene's change invalidates.</summary>
    public abstract void Build(Scene scene, bool first);

    /// <summary>Writes the frame's quads from what is kept.</summary>
    public abstract void Emit(Scene scene);

    protected static Quad BoxQuad(Item item) => new() { Edges = item.Box, Color = item.Color, Kind = Kinds.Solid };
}

/// <summary>
/// Way A: the CPU makes the coverage, as the sum of signed areas of each line (exact for a shape that does not overlap itself), into a
/// texture of one byte a pixel. Whole keeps the shape's box; strips keep only the 8 by 8 blocks an edge crosses, and draw the inside
/// as solid quads. A mask holds for one place and one size, so any motion makes it again.
/// </summary>
internal sealed class MaskWay(bool strips) : Way
{
    public const int PageWidth = 4096;
    public const int PageHeight = 4096;
    private const int Block = 8;
    private const int BlocksPerRow = PageWidth / Block;

    private readonly Buf<Seg> _placed = new();
    private readonly Buf<float> _area = new();
    private readonly Buf<byte> _rows = new();
    private readonly Buf<Quad> _kept = new();
    private int _shelfX;
    private int _shelfY;
    private int _shelfHeight;
    private int _blocks;

    public override string Name => strips ? "A strips" : "A mask";

    public byte[] Page { get; } = new byte[PageWidth * PageHeight];

    /// <summary>The parts of the page that changed since the last upload.</summary>
    public Buf<(int X, int Y, int Width, int Height)> Dirty { get; } = new();

    public static void Place(Item item, Buf<Seg> to)
    {
        Span<Seg> placed = to.Sized(item.Segs.Count);
        ReadOnlySpan<Seg> segs = item.Segs.Span;
        for (int i = 0; i < segs.Length; i++)
        {
            Seg s = segs[i];
            placed[i] = new Seg(
                (s.X0 * item.Scale) + item.Position.X,
                (s.Y0 * item.Scale) + item.Position.Y,
                (s.X1 * item.Scale) + item.Position.X,
                (s.Y1 * item.Scale) + item.Position.Y
            );
        }
    }

    public override void Build(Scene scene, bool first)
    {
        if (!first && scene.Motion == Motion.Still)
        {
            return;
        }

        _kept.Count = 0;
        _shelfX = _shelfY = _shelfHeight = _blocks = 0;
        foreach (Item item in scene.Items)
        {
            if (item.IsBox)
            {
                _kept.Add(BoxQuad(item));
                continue;
            }

            Place(item, _placed);
            Vector4 b = (item.Bounds * item.Scale) + new Vector4(item.Position, item.Position.X, item.Position.Y);
            int left = (int)MathF.Floor(b.X);
            int top = (int)MathF.Floor(b.Y);
            int width = (int)MathF.Ceiling(b.Z) - left + 1;
            int height = (int)MathF.Ceiling(b.W) - top + 1;
            Span<float> area = _area.Zeroed((width + 1) * height);
            foreach (ref readonly Seg s in _placed.Span)
            {
                AddArea(area, width + 1, s.X0 - left, s.Y0 - top, s.X1 - left, s.Y1 - top);
            }

            if (strips)
            {
                Strips(area, left, top, width, height, item.Color);
            }
            else
            {
                Whole(area, left, top, width, height, item.Color);
            }
        }

        if (strips && _blocks > 0)
        {
            Dirty.Add((0, 0, PageWidth, ((_blocks - 1) / BlocksPerRow * Block) + Block));
        }
    }

    public override void Emit(Scene scene) => _kept.Span.CopyTo(Quads.Sized(_kept.Count));

    // Adds, to each pixel of the line's rows, the change of coverage from the pixel at its left, so that a running sum over the row is
    // the signed area to the right of the line. H(u) is the integral of clamp(v, 0, 1) from 0 to u.
    private static void AddArea(Span<float> area, int stride, float x0, float y0, float x1, float y1)
    {
        if (y0 == y1)
        {
            return;
        }

        float turn = 1;
        if (y0 > y1)
        {
            (x0, y0, x1, y1) = (x1, y1, x0, y0);
            turn = -1;
        }

        float slope = (x1 - x0) / (y1 - y0);
        int last = (int)MathF.Ceiling(y1);
        float y = y0;
        float x = x0;
        for (int row = (int)y0; row < last; row++)
        {
            float below = Math.Min(row + 1, y1);
            float nextX = below == y1 ? x1 : x0 + ((below - y0) * slope);
            float amount = turn * (below - y);
            float low = Math.Min(x, nextX);
            float high = Math.Max(x, nextX);
            int at = (int)low;
            Span<float> line = area.Slice(row * stride, stride);
            if (high <= at + 1)
            {
                float right = at + 1 - ((low + high) / 2);
                line[at] += amount * right;
                line[at + 1] += amount * (1 - right);
            }
            else
            {
                float scale = amount / (high - low);
                float before = 0;
                int end = (int)MathF.Ceiling(high);
                for (int i = at; i < end; i++)
                {
                    float covered = scale * (H(i + 1 - low) - H(i + 1 - high));
                    line[i] += covered - before;
                    before = covered;
                }

                line[end] += amount - before;
            }

            y = below;
            x = nextX;
        }

        static float H(float u) =>
            u <= 0 ? 0
            : u < 1 ? u * u / 2
            : u - 0.5f;
    }

    // The nonzero rule of a sum: where a shape covers a pixel twice in part, the sum is more than the true coverage.
    private static byte Coverage(float sum) => (byte)((Math.Min(Math.Abs(sum), 1) * 255) + 0.5f);

    private void Whole(ReadOnlySpan<float> area, int left, int top, int width, int height, uint color)
    {
        if (_shelfX + width > PageWidth)
        {
            _shelfX = 0;
            _shelfY += _shelfHeight;
            _shelfHeight = 0;
        }

        if (_shelfY + height > PageHeight)
        {
            throw new InvalidOperationException("The page is full.");
        }

        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<float> line = area.Slice(y * (width + 1), width);
            Span<byte> to = Page.AsSpan(((_shelfY + y) * PageWidth) + _shelfX, width);
            float sum = 0;
            for (int x = 0; x < width; x++)
            {
                sum += line[x];
                to[x] = Coverage(sum);
            }
        }

        _kept.Add(Mask(left, top, width, height, _shelfX, _shelfY, color));
        Dirty.Add((_shelfX, _shelfY, width, height));
        _shelfX += width;
        _shelfHeight = Math.Max(_shelfHeight, height);
    }

    private void Strips(ReadOnlySpan<float> area, int left, int top, int width, int height, uint color)
    {
        int columns = (width + Block - 1) / Block;
        int stride = columns * Block;
        for (int y = 0; y < height; y += Block)
        {
            Span<byte> rows = _rows.Zeroed(stride * Block);
            int lines = Math.Min(Block, height - y);
            for (int i = 0; i < lines; i++)
            {
                ReadOnlySpan<float> line = area.Slice((y + i) * (width + 1), width);
                Span<byte> to = rows.Slice(i * stride, width);
                float sum = 0;
                for (int x = 0; x < width; x++)
                {
                    sum += line[x];
                    to[x] = Coverage(sum);
                }
            }

            // Runs of blocks of one kind: 0 empty, 1 full, 2 crossed by an edge.
            int from = 0;
            int kind = Kind(rows, stride, 0);
            for (int c = 1; c <= columns; c++)
            {
                int next = c < columns ? Kind(rows, stride, c) : -1;
                if (next == kind)
                {
                    continue;
                }

                if (kind == 1)
                {
                    _kept.Add(
                        new Quad
                        {
                            Edges = new Vector4(left + (from * Block), top + y, left + (c * Block), top + y + Block),
                            Color = color,
                            Kind = Kinds.Solid,
                        }
                    );
                }
                else if (kind == 2)
                {
                    Store(rows, stride, from, c, left, top + y, color);
                }

                from = c;
                kind = next;
            }
        }
    }

    private static int Kind(ReadOnlySpan<byte> rows, int stride, int column)
    {
        ulong first = MemoryMarshal.Read<ulong>(rows[(column * Block)..]);
        if (first is not (0 or ulong.MaxValue))
        {
            return 2;
        }

        for (int i = 1; i < Block; i++)
        {
            if (MemoryMarshal.Read<ulong>(rows[((i * stride) + (column * Block))..]) != first)
            {
                return 2;
            }
        }

        return first == 0 ? 0 : 1;
    }

    private void Store(ReadOnlySpan<byte> rows, int stride, int from, int to, int left, int top, uint color)
    {
        while (from < to)
        {
            int column = _blocks % BlocksPerRow;
            int count = Math.Min(to - from, BlocksPerRow - column);
            int pageX = column * Block;
            int pageY = _blocks / BlocksPerRow * Block;
            if (pageY + Block > PageHeight)
            {
                throw new InvalidOperationException("The page is full.");
            }

            for (int i = 0; i < Block; i++)
            {
                rows.Slice((i * stride) + (from * Block), count * Block).CopyTo(Page.AsSpan(((pageY + i) * PageWidth) + pageX));
            }

            _kept.Add(Mask(left + (from * Block), top, count * Block, Block, pageX, pageY, color));
            _blocks += count;
            from += count;
        }
    }

    private static Quad Mask(int left, int top, int width, int height, int pageX, int pageY, uint color) =>
        new()
        {
            Edges = new Vector4(left, top, left + width, top + height),
            Aux = new Vector4(pageX, pageY, 0, 0),
            Color = color,
            Kind = Kinds.Mask,
        };
}

/// <summary>
/// Way C: the CPU sorts the lines into cells of 16 by 16 units of the path's space, and the pixel shader sums the exact signed areas of
/// the lines of its cell. A cell also takes the lines within a margin around it, so its lists hold while the path moves by any part
/// of a pixel or its scale stays within a range; only a change of the points makes them again.
/// </summary>
/// <remarks>
/// Written from the definition of the winding number, not from another program. The winding at a point p of a cell is that at the
/// cell's top left corner (the backdrop), plus what the way down its left side crosses, plus what the way right from there to p crosses.
/// </remarks>
internal sealed class CellWay : Way
{
    private const float Cell = 16;

    // Half a pixel at a scale of 0.75 is 0.67 units.
    private const float Margin = 1;

    private readonly Buf<Piece> _pieces = new();
    private readonly Buf<int> _backdrop = new();
    private readonly Buf<int> _counts = new();
    private readonly Buf<Kept> _kept = new();
    private int[] _ends = [];

    public override string Name => "C cells";

    /// <summary>The lines of every cell, one cell after the other.</summary>
    public Buf<Seg> Lines { get; } = new();

    public bool LinesChanged { get; set; }

    /// <summary>The most lines a cell holds, which bounds the shader's loop.</summary>
    public int Longest { get; private set; }

    public override void Build(Scene scene, bool first)
    {
        if (!first && scene.Motion != Motion.Morph)
        {
            return;
        }

        if (_ends.Length != scene.Items.Length)
        {
            _ends = new int[scene.Items.Length];
        }

        Lines.Count = 0;
        _kept.Count = 0;
        Longest = 0;
        for (int i = 0; i < scene.Items.Length; i++)
        {
            if (!scene.Items[i].IsBox)
            {
                Sort(scene.Items[i]);
            }

            _ends[i] = _kept.Count;
        }

        LinesChanged = true;
    }

    public override void Emit(Scene scene)
    {
        Quads.Count = 0;
        ReadOnlySpan<Kept> kept = _kept.Span;
        int at = 0;
        for (int i = 0; i < scene.Items.Length; i++)
        {
            Item item = scene.Items[i];
            if (item.IsBox)
            {
                Quads.Add(BoxQuad(item));
                continue;
            }

            float scale = item.Scale;
            var move = new Vector4(item.Position, item.Position.X, item.Position.Y);
            for (; at < _ends[i]; at++)
            {
                ref readonly Kept k = ref kept[at];
                Quads.Add(
                    new Quad
                    {
                        Edges = (k.Edges * scale) + move,
                        Aux = new Vector4(k.Edges.X, k.Edges.Y, 1 / scale, k.Edges.X - Margin),
                        Color = item.Color,
                        Kind = k.Count == 0 ? Kinds.Solid : Kinds.Cell,
                        Start = (uint)k.Start,
                        CountAndBackdrop = (uint)k.Count | ((uint)(k.Backdrop + 0x8000) << 16),
                    }
                );
            }
        }
    }

    private void Sort(Item item)
    {
        ReadOnlySpan<Seg> segs = item.Segs.Span;
        if (segs.IsEmpty)
        {
            return;
        }

        // The odd fractions keep the points of a path, which are often whole or half, off the cells' limits: a point on a left limit would
        // count its crossing twice or not at all.
        Vector4 b = item.Bounds;
        float originX = MathF.Floor(b.X) - Margin - 0.37109375f;
        float originY = MathF.Floor(b.Y) - Margin - 0.29296875f;
        int columns = (int)((b.Z + Margin - originX) / Cell) + 1;
        int rows = (int)((b.W + Margin - originY) / Cell) + 1;
        Span<int> backdrop = _backdrop.Zeroed(columns * rows);
        Span<int> counts = _counts.Zeroed(columns * rows);
        _pieces.Count = 0;
        foreach (ref readonly Seg s in segs)
        {
            float yMin = Math.Min(s.Y0, s.Y1);
            float yMax = Math.Max(s.Y0, s.Y1);
            int firstRow = Math.Clamp((int)MathF.Floor((yMin - Margin - originY) / Cell), 0, rows - 1);
            int lastRow = Math.Clamp((int)MathF.Floor((yMax + Margin - originY) / Cell), 0, rows - 1);
            for (int row = firstRow; row <= lastRow; row++)
            {
                float top = originY + (row * Cell) - Margin;
                float bottom = top + Cell + (2 * Margin);
                if ((s.Y0 <= top) != (s.Y1 <= top))
                {
                    // Every corner to the right of the crossing sees it.
                    float x = s.X0 + ((top - s.Y0) / (s.Y1 - s.Y0) * (s.X1 - s.X0));
                    int column = Math.Max((int)MathF.Floor((x + Margin - originX) / Cell) + 1, 0);
                    if (column < columns)
                    {
                        backdrop[(row * columns) + column] += s.Y1 > s.Y0 ? 1 : -1;
                    }
                }

                Seg part = s;
                if (ClipY(ref part, top, bottom))
                {
                    AddRow(part, row * columns, columns, originX, counts);
                }
            }
        }

        // Counts to starts, then the pieces to their places.
        int start = Lines.Count;
        int total = start;
        foreach (int count in counts)
        {
            total += count;
        }

        Lines.Sized(total);
        for (int row = 0; row < rows; row++)
        {
            int winding = 0;
            int solid = -1;
            for (int column = 0; column <= columns; column++)
            {
                int cell = (row * columns) + column;
                int count = 0;
                if (column < columns)
                {
                    winding += backdrop[cell];
                    count = counts[cell];
                }

                bool full = column < columns && count == 0 && winding != 0;
                if (full && solid < 0)
                {
                    solid = column;
                }
                else if (!full && solid >= 0)
                {
                    _kept.Add(new Kept(Edges(originX, originY, solid, column, row), 0, 0, 0));
                    solid = -1;
                }

                if (count > 0)
                {
                    _kept.Add(new Kept(Edges(originX, originY, column, column + 1, row), start, count, winding));
                    Longest = Math.Max(Longest, count);
                    counts[cell] = start;
                    start += count;
                }
            }
        }

        Span<Seg> lines = Lines.Span;
        foreach (ref readonly Piece piece in _pieces.Span)
        {
            lines[counts[piece.Cell]++] = piece.Line;
        }
    }

    // The part of a line in one row of cells, cut at the limits of each cell it reaches. A cut at a left limit is exactly on it, which
    // is how the shader knows a crossing from a point inside.
    private void AddRow(in Seg s, int rowStart, int columns, float originX, Span<int> counts)
    {
        float xMin = Math.Min(s.X0, s.X1);
        float xMax = Math.Max(s.X0, s.X1);
        int first = Math.Clamp((int)MathF.Floor((xMin - Margin - originX) / Cell), 0, columns - 1);
        int last = Math.Clamp((int)MathF.Floor((xMax + Margin - originX) / Cell), 0, columns - 1);
        for (int column = first; column <= last; column++)
        {
            // As Edges and Emit compute it, to the bit.
            float left = originX + (column * Cell) - Margin;
            float right = left + Cell + (2 * Margin);
            if (xMax <= left || xMin >= right)
            {
                continue;
            }

            Seg part = s;
            float slope = (s.Y1 - s.Y0) / (s.X1 - s.X0);
            if (part.X0 < left)
            {
                part = part with { X0 = left, Y0 = s.Y0 + ((left - s.X0) * slope) };
            }
            else if (part.X0 > right)
            {
                part = part with { X0 = right, Y0 = s.Y0 + ((right - s.X0) * slope) };
            }

            if (part.X1 < left)
            {
                part = part with { X1 = left, Y1 = s.Y0 + ((left - s.X0) * slope) };
            }
            else if (part.X1 > right)
            {
                part = part with { X1 = right, Y1 = s.Y0 + ((right - s.X0) * slope) };
            }

            _pieces.Add(new Piece(rowStart + column, part));
            counts[rowStart + column]++;
        }
    }

    private static bool ClipY(ref Seg s, float top, float bottom)
    {
        if (Math.Max(s.Y0, s.Y1) <= top || Math.Min(s.Y0, s.Y1) >= bottom)
        {
            return false;
        }

        Seg whole = s;
        float slope = whole.Y1 == whole.Y0 ? 0 : (whole.X1 - whole.X0) / (whole.Y1 - whole.Y0);
        float At(float y) => whole.X0 + ((y - whole.Y0) * slope);
        if (s.Y0 < top)
        {
            s = s with { X0 = At(top), Y0 = top };
        }
        else if (s.Y0 > bottom)
        {
            s = s with { X0 = At(bottom), Y0 = bottom };
        }

        if (s.Y1 < top)
        {
            s = s with { X1 = At(top), Y1 = top };
        }
        else if (s.Y1 > bottom)
        {
            s = s with { X1 = At(bottom), Y1 = bottom };
        }

        return true;
    }

    private static Vector4 Edges(float originX, float originY, int from, int to, int row) =>
        new(originX + (from * Cell), originY + (row * Cell), originX + (to * Cell), originY + ((row + 1) * Cell));

    private record struct Piece(int Cell, Seg Line);

    private record struct Kept(Vector4 Edges, int Start, int Count, int Backdrop);
}

/// <summary>
/// Way B, the reference run: triangles from one point to every line into the stencil, then the box over where the winding is not zero,
/// all on a target of 4 samples. The triangles hold for every motion but a change of the points.
/// </summary>
internal sealed class FanWay : Way
{
    private int[] _starts = [];

    public override string Name => "B stencil 4x";

    /// <summary>For each item, three corners for each line, then the six corners of its box.</summary>
    public Buf<Vector3> Corners { get; } = new();

    /// <summary>For each item: its position, its scale, and its color's bits.</summary>
    public Buf<Vector4> Places { get; } = new();

    public bool CornersChanged { get; set; }

    public int Start(int item) => _starts[item];

    /// <summary>The corners of the triangles of an item, without the six of its box.</summary>
    public int FanCount(int item) => _starts[item + 1] - _starts[item] - 6;

    public override void Build(Scene scene, bool first)
    {
        if (!first && scene.Motion != Motion.Morph)
        {
            return;
        }

        if (_starts.Length != scene.Items.Length + 1)
        {
            _starts = new int[scene.Items.Length + 1];
        }

        Corners.Count = 0;
        for (int i = 0; i < scene.Items.Length; i++)
        {
            Item item = scene.Items[i];
            _starts[i] = Corners.Count;
            Vector4 b = item.IsBox ? item.Box : item.Bounds;
            foreach (ref readonly Seg s in item.Segs.Span)
            {
                Corners.Add(new Vector3(b.X, b.Y, i));
                Corners.Add(new Vector3(s.X0, s.Y0, i));
                Corners.Add(new Vector3(s.X1, s.Y1, i));
            }

            Corners.Add(new Vector3(b.X, b.Y, i));
            Corners.Add(new Vector3(b.Z, b.Y, i));
            Corners.Add(new Vector3(b.X, b.W, i));
            Corners.Add(new Vector3(b.X, b.W, i));
            Corners.Add(new Vector3(b.Z, b.Y, i));
            Corners.Add(new Vector3(b.Z, b.W, i));
        }

        _starts[^1] = Corners.Count;
        CornersChanged = true;
    }

    public override void Emit(Scene scene)
    {
        Places.Count = 0;
        foreach (Item item in scene.Items)
        {
            Vector2 at = item.IsBox ? Vector2.Zero : item.Position;
            Places.Add(new Vector4(at, item.IsBox ? 1 : item.Scale, BitConverter.UInt32BitsToSingle(item.Color)));
        }
    }
}
