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
    public const uint Stroke = 3;

    /// <summary>Added to a kind: the quad is cut by the scene's clip.</summary>
    public const uint Cut = 16;

    /// <summary>Added to a kind: the quad's color is the layer's.</summary>
    public const uint Layer = 32;
}

/// <summary>A way to draw: what it keeps, what it makes again for a motion, and what it writes each frame.</summary>
internal abstract class Way
{
    public abstract string Name { get; }

    /// <summary>The quads of the frame, for the ways drawn with quads.</summary>
    public Buf<Quad> Quads { get; } = new();

    /// <summary>With a clip: whether the content goes to a layer that is then drawn through the path, or each quad is cut by itself.</summary>
    public bool ClipsByLayer { get; init; }

    /// <summary>How many of the first quads go to the layer.</summary>
    public int LayerQuads { get; protected set; }

    /// <summary>The two rows the shader finds the clip with.</summary>
    public (Vector4 Place, Vector4 Grid) Clip { get; protected set; }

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
internal sealed class MaskWay(bool strips, int scanLines = 0) : Way
{
    public const int PageWidth = 4096;
    public const int PageHeight = 4096;
    private const int Block = 8;
    private const int BlocksPerRow = PageWidth / Block;

    private readonly Buf<Seg> _placed = new();
    private readonly Buf<float> _area = new();
    private readonly Buf<byte> _rows = new();
    private readonly Buf<Quad> _kept = new();
    private readonly Buf<int> _starts = new();
    private readonly Buf<(float X, int Turn)> _crossings = new();
    private int _shelfX;
    private int _shelfY;
    private int _shelfHeight;
    private int _blocks;
    private int _path;

    public override string Name => (strips ? "A strips" : "A mask") + (scanLines > 0 ? $" scan{scanLines}" : "") + (ClipsByLayer ? " layer" : "");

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
                Quad box = BoxQuad(item);
                box.Kind |= scene.Items[0].IsClip && !ClipsByLayer ? Kinds.Cut : 0;
                _kept.Add(box);
                continue;
            }

            Place(item, _placed);
            Vector4 b = (item.Bounds * item.Scale) + new Vector4(item.Position, item.Position.X, item.Position.Y);
            int left = (int)MathF.Floor(b.X);
            int top = (int)MathF.Floor(b.Y);
            int width = (int)MathF.Ceiling(b.Z) - left + 1;
            int height = (int)MathF.Ceiling(b.W) - top + 1;
            Span<float> area = _area.Zeroed((width + 1) * height);
            if (scanLines > 0)
            {
                Scan(area, width + 1, height, left, top);
            }
            else
            {
                foreach (ref readonly Seg s in _placed.Span)
                {
                    AddArea(area, width + 1, s.X0 - left, s.Y0 - top, s.X1 - left, s.Y1 - top);
                }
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

        if (scene.Items[0].IsClip)
        {
            _path = _kept.Count - (scene.Items.Length - 1);
            Quad whole = _kept.Items[0];
            Clip = (
                new Vector4(whole.Edges.X, whole.Edges.Y, whole.Aux.X, whole.Aux.Y),
                new Vector4(whole.Edges.Z - whole.Edges.X, whole.Edges.W - whole.Edges.Y, 0, 0)
            );
        }

        if (strips && _blocks > 0)
        {
            Dirty.Add((0, 0, PageWidth, ((_blocks - 1) / BlocksPerRow * Block) + Block));
        }
    }

    public override void Emit(Scene scene)
    {
        LayerQuads = 0;
        if (!scene.Items[0].IsClip)
        {
            _kept.Span.CopyTo(Quads.Sized(_kept.Count));
            return;
        }

        // The content first, then, for a layer, the path's quads that draw it.
        Quads.Count = 0;
        ReadOnlySpan<Quad> kept = _kept.Span;
        kept[_path..].CopyTo(Quads.Sized(kept.Length - _path));
        if (ClipsByLayer)
        {
            LayerQuads = Quads.Count;
            foreach (ref readonly Quad quad in kept[.._path])
            {
                Quads.Add(quad with { Kind = quad.Kind | Kinds.Layer });
            }
        }
    }

    // The nonzero spans of some lines in each row of pixels, with their exact ends in x: right for a shape that overlaps itself.
    private void Scan(Span<float> area, int stride, int height, int left, int top)
    {
        int rows = height * scanLines;
        Span<int> starts = _starts.Zeroed(rows + 2);
        ReadOnlySpan<Seg> segs = _placed.Span;
        foreach (ref readonly Seg s in segs)
        {
            (int from, int to) = Rows(s, top, rows);
            for (int r = from; r < to; r++)
            {
                starts[r + 2]++;
            }
        }

        for (int r = 2; r < starts.Length; r++)
        {
            starts[r] += starts[r - 1];
        }

        Span<(float X, int Turn)> crossings = _crossings.Sized(starts[^1]);
        foreach (ref readonly Seg s in segs)
        {
            (int from, int to) = Rows(s, top, rows);
            float slope = (s.X1 - s.X0) / (s.Y1 - s.Y0);
            float x = s.X0 - left + ((((from + 0.5f) / scanLines) + top - s.Y0) * slope);
            for (int r = from; r < to; r++, x += slope / scanLines)
            {
                crossings[starts[r + 1]++] = (Math.Clamp(x, 0, stride - 1), s.Y1 > s.Y0 ? 1 : -1);
            }
        }

        float amount = 1f / scanLines;
        for (int r = 0; r < rows; r++)
        {
            Span<(float X, int Turn)> line = crossings[starts[r]..starts[r + 1]];
            line.Sort(static (a, b) => a.X.CompareTo(b.X));
            Span<float> row = area.Slice(r / scanLines * stride, stride);
            int winding = 0;
            foreach ((float x, int turn) in line)
            {
                int before = winding;
                winding += turn;
                if (before == 0)
                {
                    Step(row, x, amount);
                }
                else if (winding == 0)
                {
                    Step(row, x, -amount);
                }
            }
        }

        static void Step(Span<float> row, float x, float amount)
        {
            int at = Math.Min((int)x, row.Length - 2);
            float right = at + 1 - x;
            row[at] += amount * right;
            row[at + 1] += amount * (1 - right);
        }
    }

    private (int From, int To) Rows(in Seg s, int top, int rows)
    {
        float from = ((Math.Min(s.Y0, s.Y1) - top) * scanLines) - 0.5f;
        float to = ((Math.Max(s.Y0, s.Y1) - top) * scanLines) - 0.5f;
        return (Math.Clamp((int)MathF.Ceiling(from), 0, rows), Math.Clamp((int)MathF.Ceiling(to), 0, rows));
    }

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
internal sealed class CellWay(int samples = 0, bool strokes = false) : Way
{
    private const float Cell = 16;

    // Half a pixel at a scale of 0.75 is 0.67 units.
    private const float Margin = 1;

    private readonly Buf<Piece> _pieces = new();
    private readonly Buf<int> _backdrop = new();
    private readonly Buf<int> _counts = new();
    private readonly Buf<Kept> _kept = new();
    private int[] _ends = [];
    private Vector4 _gridPlace;

    public override string Name => (strokes ? "D strokes" : "C cells") + (samples > 0 ? $" +{samples}" : "") + (ClipsByLayer ? " layer" : "");

    /// <summary>The points tested in a pixel whose winding leaves 0 and 1; 0 trusts the sum of areas.</summary>
    public int Samples => samples;

    /// <summary>Whether a stroked item is drawn by the distance to its middle line, as today's straight lines are.</summary>
    public bool Strokes => strokes;

    /// <summary>For the clip: the start, count, and backdrop of each cell.</summary>
    public Buf<Vector4> Grid { get; } = new();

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
                if (strokes && scene.Items[i].Width > 0)
                {
                    SortStroke(scene.Items[i]);
                }
                else
                {
                    Sort(scene.Items[i]);
                }
            }

            _ends[i] = _kept.Count;
        }

        LinesChanged = true;
    }

    public override void Emit(Scene scene)
    {
        Quads.Count = 0;
        LayerQuads = 0;
        ReadOnlySpan<Kept> kept = _kept.Span;
        int at = 0;
        Item clip = scene.Items[0];
        if (clip.IsClip)
        {
            foreach (Item item in scene.Items.AsSpan(1))
            {
                Quad box = BoxQuad(item);
                box.Kind |= ClipsByLayer ? 0 : Kinds.Cut;
                Quads.Add(box);
            }

            if (!ClipsByLayer)
            {
                Clip = (new Vector4(clip.Position, 1 / clip.Scale, 0), _gridPlace);
                return;
            }

            LayerQuads = Quads.Count;
        }

        for (int i = 0; i < (clip.IsClip ? 1 : scene.Items.Length); i++)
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
                        Kind = (k.Count == 0 ? Kinds.Solid : strokes && item.Width > 0 ? Kinds.Stroke : Kinds.Cell) | (clip.IsClip ? Kinds.Layer : 0),
                        Start = (uint)k.Start,
                        CountAndBackdrop = (uint)k.Count | ((uint)(k.Backdrop + 0x8000) << 16),
                    }
                );
            }
        }
    }

    // Every piece of the middle line goes whole to each cell its thick shape reaches, with the point after it: two rows a piece.
    private void SortStroke(Item item)
    {
        ReadOnlySpan<Vector2> points = item.Middle.Span;
        float half = item.Width / 2;
        float reach = Math.Max(half, 0.7f) + Margin;
        Vector4 b = item.Bounds;
        float originX = MathF.Floor(b.X) - Margin - 1;
        float originY = MathF.Floor(b.Y) - Margin - 1;
        int columns = (int)((b.Z + reach - originX) / Cell) + 1;
        int rows = (int)((b.W + reach - originY) / Cell) + 1;
        Span<int> counts = _counts.Zeroed(columns * rows);
        _pieces.Count = 0;
        for (int i = 0; i + 1 < points.Length; i++)
        {
            Vector2 from = points[i];
            Vector2 to = points[i + 1];
            Reach(from, to, i, counts);
            if (i + 2 < points.Length)
            {
                Vector2 way = Vector2.Normalize(to - from);
                Vector2 next = Vector2.Normalize(points[i + 2] - to);
                float cos = Vector2.Dot(way, next);
                if ((1 + cos) / 2 * 16 >= 1 && cos < 0.9f)
                {
                    // The tip of the miter, on the outer side.
                    Reach(to, to + ((way - next) * (half / MathF.Sqrt(Math.Max(1 - (cos * cos), 1e-6f)))), i, counts);
                }
            }
        }

        int start = Lines.Count / 2;
        int total = start;
        foreach (int count in counts)
        {
            total += count;
        }

        Lines.Sized(total * 2);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                int cell = (row * columns) + column;
                int count = counts[cell];
                if (count > 0)
                {
                    _kept.Add(new Kept(Edges(originX, originY, column, column + 1, row), start, count, 0));
                    Longest = Math.Max(Longest, count);
                    counts[cell] = start;
                    start += count;
                }
            }
        }

        Span<Seg> lines = Lines.Span;
        foreach (ref readonly Piece piece in _pieces.Span)
        {
            int at = counts[piece.Cell]++ * 2;
            int i = (int)piece.Line.X0;
            bool last = i + 2 == points.Length;
            Vector2 next = last ? points[i + 1] : points[i + 2];
            lines[at] = new Seg(points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y);
            lines[at + 1] = new Seg(next.X, next.Y, half, (i == 0 ? 1 : 0) + (last ? 2 : 0));
        }

        void Reach(Vector2 p, Vector2 q, int index, Span<int> counts)
        {
            float slope = q.Y == p.Y ? 0 : (q.X - p.X) / (q.Y - p.Y);
            int firstRow = Math.Clamp((int)MathF.Floor((Math.Min(p.Y, q.Y) - reach - originY) / Cell), 0, rows - 1);
            int lastRow = Math.Clamp((int)MathF.Floor((Math.Max(p.Y, q.Y) + reach - originY) / Cell), 0, rows - 1);
            for (int row = firstRow; row <= lastRow; row++)
            {
                float x0 = Math.Min(p.X, q.X);
                float x1 = Math.Max(p.X, q.X);
                if (firstRow != lastRow && q.Y != p.Y)
                {
                    float top = originY + (row * Cell) - reach;
                    float y0 = Math.Clamp(top, Math.Min(p.Y, q.Y), Math.Max(p.Y, q.Y));
                    float y1 = Math.Clamp(top + Cell + (2 * reach), Math.Min(p.Y, q.Y), Math.Max(p.Y, q.Y));
                    float a = p.X + ((y0 - p.Y) * slope);
                    float c = p.X + ((y1 - p.Y) * slope);
                    x0 = Math.Min(a, c);
                    x1 = Math.Max(a, c);
                }

                int first = Math.Clamp((int)MathF.Floor((x0 - reach - originX) / Cell), 0, columns - 1);
                int last = Math.Clamp((int)MathF.Floor((x1 + reach - originX) / Cell), 0, columns - 1);
                for (int column = first; column <= last; column++)
                {
                    _pieces.Add(new Piece((row * columns) + column, new Seg(index, 0, 0, 0)));
                    counts[(row * columns) + column]++;
                }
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

        bool keepsGrid = item.IsClip && !ClipsByLayer;
        if (keepsGrid)
        {
            _gridPlace = new Vector4(originX, originY, columns, rows);
            Grid.Count = 0;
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

                if (keepsGrid && column < columns)
                {
                    Grid.Add(new Vector4(start, count, winding, 0));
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
