using System.Numerics;

namespace XylemUI;

/// <summary>
/// Paints how much of each pixel a path covers on the CPU, into bytes that are drawn as a glyph's image is (design §5.0, "Small paths
/// painted once"). <see cref="PathPaint.Exact"/> computes what the paths' pixel shader does (<c>PathCoverage</c> in
/// <c>QuadShaders.hlsl</c>), so that a path that goes from one form to the other keeps its edges.
/// </summary>
/// <remarks>
/// Each edge adds the area to its right to the pixel it is in and to the next, so that the sum along a row is the mean of the turns
/// around the points of a pixel. The parts of edges left of the picture count on its left side; those above, below, and right of it
/// count nowhere.
/// </remarks>
internal sealed class PathPainter
{
    // The points of a pixel counted where the turns are not enough: the shader's (PathColumns).
    private const int Points = 32;

    // How many pixels one whose points are counted is worth: the time of one on the PC with a Core i7-1065G7 (design, "Small paths").
    private const int CountedCost = 10;

    private static readonly float[] Columns =
    [
        6,
        0,
        10,
        4,
        13,
        15.5f,
        9,
        3,
        6.5f,
        12.5f,
        1.5f,
        10.5f,
        13.5f,
        8,
        2.5f,
        5.5f,
        11.5f,
        1,
        15,
        7,
        3.5f,
        9.5f,
        12,
        5,
        14.5f,
        0.5f,
        7.5f,
        2,
        11,
        4.5f,
        14,
        8.5f,
    ];

    private float[] _areas = [];
    private int[] _turns = [];
    private uint[] _once = [];
    private uint[] _twice = [];
    private int[] _heads = [];
    private Piece[] _pieces = [];
    private int _pieceCount;
    private int _width;
    private int _height;
    private int _stride;

    /// <summary>
    /// Paints a path.
    /// </summary>
    /// <param name="edges">The edges of its outline, which close: the start of each in X and Y, and its end in Z and W.</param>
    /// <param name="place">From the edges' coordinates to the pixels of the picture.</param>
    /// <param name="fillRule">Which turns are inside.</param>
    /// <param name="paint">How the pixels are computed.</param>
    /// <param name="width">The width of the picture.</param>
    /// <param name="height">The height of the picture.</param>
    /// <param name="target">The picture's bytes, row by row, all of them written.</param>
    /// <param name="mostCost">The most the painting may cost: a pixel or an edge is 1, and a pixel whose points are counted 10.</param>
    /// <param name="cost">What it cost.</param>
    /// <returns><see langword="false"/> when it costs more and was given up; the bytes are then of no use.</returns>
    public bool TryPaint(
        ReadOnlySpan<Vector4> edges,
        in Matrix3x2 place,
        FillRule fillRule,
        PathPaint paint,
        int width,
        int height,
        Span<byte> target,
        int mostCost,
        out int cost
    )
    {
        cost = (width * height) + edges.Length;
        if (cost > mostCost)
        {
            return false;
        }

        // A column more on each side than the corners need: an edge on the right side counts past it.
        _width = width;
        _height = height;
        _stride = width + 2;
        if (paint != PathPaint.Aliased)
        {
            Clear(ref _areas, _stride * height);
        }

        if (paint != PathPaint.Light)
        {
            Clear(ref _turns, _stride * (height + 1));
        }

        if (paint == PathPaint.Exact)
        {
            Clear(ref _once, _stride * height);
            Clear(ref _twice, _stride * height);
            Clear(ref _heads, _stride * height);
            _pieceCount = 1;
        }

        foreach (ref readonly Vector4 edge in edges)
        {
            Vector2 from = Vector2.Transform(new Vector2(edge.X, edge.Y), place);
            Vector2 to = Vector2.Transform(new Vector2(edge.Z, edge.W), place);
            if (from.Y < to.Y)
            {
                AddEdge(from, to, 1, paint);
            }
            else if (from.Y > to.Y)
            {
                AddEdge(to, from, -1, paint);
            }
        }

        if (paint == PathPaint.Exact)
        {
            return TryWriteExact(fillRule, target, mostCost, ref cost);
        }

        if (paint == PathPaint.Aliased)
        {
            WriteAliased(fillRule, target);
        }
        else
        {
            WriteLight(fillRule, target);
        }

        return true;
    }

    // No more than asked for: a path as large as the window takes the most memory of all (design §5.0, "The first path").
    private static void Clear<T>(ref T[] items, int count)
    {
        if (items.Length < count)
        {
            items = new T[count];
        }
        else
        {
            items.AsSpan(0, count).Clear();
        }
    }

    // How many of a pixel's rows of points are above a height in it.
    private static int RowsAbove(float y) => Math.Clamp((int)MathF.Ceiling((y * Points) - 0.5f), 0, Points);

    private static uint Below(int rows) => rows >= Points ? uint.MaxValue : (1u << rows) - 1;

    private static bool IsInside(FillRule fillRule, int turns) => fillRule == FillRule.EvenOdd ? (turns & 1) != 0 : turns != 0;

    private static byte ByteOf(float share) => (byte)((share * 255) + 0.5f);

    // An edge that goes down, cut to the rows of the picture and then at its left and right sides.
    private void AddEdge(Vector2 from, Vector2 to, int sign, PathPaint paint)
    {
        if (to.Y <= 0 || from.Y >= _height)
        {
            return;
        }

        // In double: an edge may start far outside.
        double slope = ((double)to.X - from.X) / ((double)to.Y - from.Y);
        double top = Math.Max(from.Y, 0);
        double bottom = Math.Min(to.Y, _height);
        double x0 = top == from.Y ? from.X : from.X + ((top - from.Y) * slope);
        double x1 = bottom == to.Y ? to.X : from.X + ((bottom - from.Y) * slope);
        if (paint == PathPaint.Aliased)
        {
            AddCenters(top, bottom, x0, slope, sign);
            return;
        }

        if (paint == PathPaint.Exact && to.Y > _height && x1 <= _width)
        {
            // The corners along the picture's lower side, which no row below them counts.
            _turns[(_height * _stride) + (x1 < 0 ? 0 : (int)x1 + 1)] += sign;
        }

        if (x0 < 0 || x1 < 0)
        {
            double at = x0 < 0 && x1 < 0 ? (slope >= 0 ? bottom : top) : top - (x0 / slope);
            at = Math.Clamp(at, top, bottom);
            bool isUpper = x0 < 0;
            AddLeft((float)(isUpper ? top : at), (float)(isUpper ? (x1 < 0 ? bottom : at) : bottom), sign, paint);
            if (x0 < 0 && x1 < 0)
            {
                return;
            }

            (top, x0) = isUpper ? (at, 0) : (top, x0);
            (bottom, x1) = isUpper ? (bottom, x1) : (at, 0);
        }

        if (x0 > _width || x1 > _width)
        {
            if (x0 >= _width && x1 >= _width)
            {
                return;
            }

            double at = Math.Clamp(top + ((_width - x0) / slope), top, bottom);
            (top, x0) = x0 > _width ? (at, _width) : (top, x0);
            (bottom, x1) = x1 > _width ? (at, _width) : (bottom, x1);
        }

        if (top < bottom)
        {
            AddInside((float)top, (float)bottom, (float)x0, (float)x1, (float)slope, sign, paint);
        }
    }

    // The part of an edge left of the picture: all of it is left of the first pixel of its rows.
    private void AddLeft(float top, float bottom, int sign, PathPaint paint)
    {
        int last = (int)MathF.Ceiling(bottom) - 1;
        for (int row = (int)top; row <= last; row++)
        {
            float y0 = Math.Max(top, row);
            float y1 = Math.Min(bottom, row + 1);
            int at = row * _stride;
            _areas[at] += (y1 - y0) * sign;
            if (paint == PathPaint.Exact)
            {
                _turns[at] += top <= row ? sign : 0;
                AddPiece(at, RowsAbove(y0 - row), RowsAbove(y1 - row), -1, 0, sign);
            }
        }
    }

    private void AddInside(float top, float bottom, float x0, float x1, float slope, int sign, PathPaint paint)
    {
        int last = (int)MathF.Ceiling(bottom) - 1;
        for (int row = (int)top; row <= last; row++)
        {
            float y0 = Math.Max(top, row);
            float y1 = Math.Min(bottom, row + 1);
            float from = y0 == top ? x0 : Math.Clamp(x0 + ((y0 - top) * slope), 0, _width);
            float to = y1 == bottom ? x1 : Math.Clamp(x0 + ((y1 - top) * slope), 0, _width);
            if (paint == PathPaint.Exact && top <= row)
            {
                // The edge crosses the row's upper side: a point on the side belongs to it when the edge starts there.
                _turns[(row * _stride) + (int)from + 1] += sign;
            }

            AddRow(row, y0, y1, from, to, slope, sign, paint);
        }
    }

    // The part of an edge in one row, in each pixel it goes through.
    private void AddRow(int row, float y0, float y1, float x0, float x1, float slope, int sign, PathPaint paint)
    {
        int first = (int)Math.Min(x0, x1);
        int last = (int)Math.Max(x0, x1);
        for (int column = first; column <= last; column++)
        {
            (float top, float bottom, float from, float to) = (y0, y1, x0, x1);
            if (first != last)
            {
                float low = Math.Max(Math.Min(x0, x1), column);
                float high = Math.Min(Math.Max(x0, x1), column + 1);
                if (high <= low)
                {
                    continue;
                }

                (from, to) = slope > 0 ? (low, high) : (high, low);
                top = from == x0 ? y0 : Math.Clamp(y0 + ((from - x0) / slope), y0, y1);
                bottom = to == x1 ? y1 : Math.Clamp(y0 + ((to - x0) / slope), y0, y1);
            }

            float tall = (bottom - top) * sign;
            float share = column + 1 - ((from + to) * 0.5f);
            int at = (row * _stride) + column;
            _areas[at] += tall * share;
            _areas[at + 1] += tall * (1 - share);
            if (paint == PathPaint.Exact)
            {
                int fromRow = RowsAbove(top - row);
                int toRow = RowsAbove(bottom - row);
                uint rows = Below(toRow) & ~Below(fromRow);
                _twice[at] |= _once[at] & rows;
                _once[at] |= rows;
                AddPiece(at, fromRow, toRow, x0 - ((y0 - row) * slope), slope, sign);
            }
        }
    }

    private void AddPiece(int at, int fromRow, int toRow, float x, float slope, int sign)
    {
        if (_pieceCount >= _pieces.Length)
        {
            Array.Resize(ref _pieces, Math.Max(256, _pieces.Length * 2));
        }

        _pieces[_pieceCount] = new Piece
        {
            Next = _heads[at],
            Sign = sign,
            From = fromRow,
            To = toRow,
            X = x,
            Slope = slope,
        };
        _heads[at] = _pieceCount++;
    }

    // What an edge adds to the turns around the middles of the pixels right of it.
    private void AddCenters(double top, double bottom, double x0, double slope, int sign)
    {
        for (int row = (int)Math.Ceiling(top - 0.5); row + 0.5 < bottom; row++)
        {
            double x = x0 + ((row + 0.5 - top) * slope);
            if (x < _width)
            {
                _turns[(row * _stride) + (x < 0.5 ? 0 : (int)(x - 0.5) + 1)] += sign;
            }
        }
    }

    private void WriteAliased(FillRule fillRule, Span<byte> target)
    {
        for (int y = 0; y < _height; y++)
        {
            int turns = 0;
            Span<byte> line = target.Slice(y * _width, _width);
            for (int x = 0; x < line.Length; x++)
            {
                turns += _turns[(y * _stride) + x];
                line[x] = IsInside(fillRule, turns) ? byte.MaxValue : (byte)0;
            }
        }
    }

    // The areas alone: right for a pixel that one side of the shape goes through, and too dark where sides lie over each other.
    private void WriteLight(FillRule fillRule, Span<byte> target)
    {
        for (int y = 0; y < _height; y++)
        {
            float sum = 0;
            Span<byte> line = target.Slice(y * _width, _width);
            ReadOnlySpan<float> areas = _areas.AsSpan(y * _stride, _width);
            for (int x = 0; x < line.Length; x++)
            {
                sum += areas[x];
                float share = MathF.Abs(sum);
                if (share > 1)
                {
                    // The second time around is outside with EvenOdd: 1.25 turns are 0.75 inside.
                    float past = share % 2;
                    share = fillRule != FillRule.EvenOdd ? 1 : (past > 1 ? 2 - past : past);
                }

                line[x] = ByteOf(share);
            }
        }
    }

    private bool TryWriteExact(FillRule fillRule, Span<byte> target, int mostCost, ref int cost)
    {
        Span<int> running = stackalloc int[Points];
        for (int y = 0; y < _height; y++)
        {
            int row = y * _stride;
            float sum = 0;
            int topLeft = 0;
            int lowLeft = 0;
            bool isCounted = Overlaps(row);
            running.Clear();
            Span<byte> line = target.Slice(y * _width, _width);
            for (int x = 0; x < line.Length; x++)
            {
                int at = row + x;
                sum += _areas[at];
                topLeft += _turns[at];
                lowLeft += _turns[at + _stride];
                int head = _heads[at];
                if (head == 0 && topLeft == lowLeft && MathF.Abs(sum - lowLeft) < 1 / 1024f)
                {
                    line[x] = IsInside(fillRule, lowLeft) ? byte.MaxValue : (byte)0;
                    continue;
                }

                float share = Math.Min(MathF.Abs(sum), 1);
                if (isCounted)
                {
                    int topRight = topLeft + _turns[at + 1];
                    int lowRight = lowLeft + _turns[at + _stride + 1];
                    int least = Math.Min(Math.Min(topLeft, topRight), Math.Min(lowLeft, lowRight));
                    int most = Math.Max(Math.Max(topLeft, topRight), Math.Max(lowLeft, lowRight));
                    if (_twice[at] != 0 || least < -1 || most > 1 || most - least > 1)
                    {
                        cost += CountedCost - 1;
                        share = Count(head, running, x, sum, fillRule, share);
                    }

                    for (int p = head; p != 0; p = _pieces[p].Next)
                    {
                        ref Piece piece = ref _pieces[p];
                        foreach (ref int turns in running[piece.From..Math.Max(piece.From, piece.To)])
                        {
                            turns += piece.Sign;
                        }
                    }
                }

                line[x] = ByteOf(share);
            }

            if (cost > mostCost)
            {
                return false;
            }
        }

        return true;
    }

    // Whether a pixel of the row may need its points counted: two edges cross one row of a pixel's points, or the turns around its corners
    // are not all 0 and 1, or 0 and -1.
    private bool Overlaps(int row)
    {
        int top = 0;
        int low = 0;
        int most = 0;
        int least = 0;
        for (int at = row; at < row + _width + 1; at++)
        {
            top += _turns[at];
            low += _turns[at + _stride];
            most = Math.Max(most, Math.Max(top, low));
            least = Math.Min(least, Math.Min(top, low));
            if (most - least > 1 || (at < row + _width && _twice[at] != 0))
            {
                return true;
            }
        }

        return false;
    }

    // The share of a pixel by its 32 points, corrected by the sum of the areas, as the shader does it: `running` holds the turns around the
    // left side at each row of points.
    private float Count(int head, ReadOnlySpan<int> running, int x, float sum, FillRule fillRule, float share)
    {
        Span<int> around = stackalloc int[Points];
        running.CopyTo(around);
        for (int p = head; p != 0; p = _pieces[p].Next)
        {
            ref Piece piece = ref _pieces[p];
            for (int row = piece.From; row < piece.To; row++)
            {
                if (piece.X + ((row + 0.5f) / Points * piece.Slope) - x < (Columns[row] + 0.25f) / 16)
                {
                    around[row] += piece.Sign;
                }
            }
        }

        int least = 0;
        int most = 0;
        int inside = 0;
        int all = 0;
        int squares = 0;
        int both = 0;
        foreach (int turns in around)
        {
            least = Math.Min(least, turns);
            most = Math.Max(most, turns);
            int within = IsInside(fillRule, turns) ? 1 : 0;
            inside += within;
            all += turns;
            squares += turns * turns;
            both += turns * within;
        }

        if (most - least <= 1)
        {
            return share;
        }

        float mean = all / (float)Points;
        float part = inside / (float)Points;
        float spread = (squares / (float)Points) - (mean * mean);
        float slope = spread > 0.001f ? ((both / (float)Points) - (mean * part)) / spread : 0;
        return Math.Clamp(part + (slope * (sum - mean)), 0, 1);
    }

    // The part of an edge in one pixel: the pixel's rows of points it crosses, and where it crosses them, in columns of the picture.
    private struct Piece
    {
        public int Next;
        public int Sign;
        public int From;
        public int To;
        public float X;
        public float Slope;
    }
}
