using System.Numerics;

namespace XylemUI;

// Prototype: the coverage of a path computed once on the CPU, as the paths' pixel shader computes it (PathCoverage).
internal sealed class PathMask
{
    private static readonly float[] Columns =
    [
        6, 0, 10, 4, 13, 15.5f, 9, 3, 6.5f, 12.5f, 1.5f, 10.5f, 13.5f, 8, 2.5f, 5.5f,
        11.5f, 1, 15, 7, 3.5f, 9.5f, 12, 5, 14.5f, 0.5f, 7.5f, 2, 11, 4.5f, 14, 8.5f,
    ];

    private float[] _areas = [];
    private int[] _tops = [];
    private uint[] _once = [];
    private uint[] _twice = [];
    private int[] _heads = [];
    private Piece[] _pieces = [];
    private int _pieceCount;

    public int Counted { get; private set; }

    // The sum of the areas alone, never the 32 points: where edges overlap in a pixel its share is wrong.
    public bool Plain { get; set; }

    // The edges are in pixels of the mask, and all inside it with a pixel to spare on each side.
    public void Rasterize(ReadOnlySpan<Vector4> edges, FillRule rule, int width, int height, Span<byte> target, int stride)
    {
        int cells = width * height;
        Clear(ref _areas, cells + width);
        Clear(ref _tops, cells + width);
        Clear(ref _once, cells);
        Clear(ref _twice, cells);
        Clear(ref _heads, cells);
        _pieceCount = 1;
        Counted = 0;
        foreach (ref readonly Vector4 edge in edges)
        {
            Add(edge.X, edge.Y, edge.Z, edge.W, width);
        }

        Span<int> running = stackalloc int[32];
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            float sum = 0;
            int topLeft = 0;
            int lowLeft = 0;
            bool isRunning = !Plain && Overlaps(row, width);
            if (isRunning)
            {
                running.Clear();
            }

            Span<byte> line = target.Slice(y * stride, width);
            for (int x = 0; x < width; x++)
            {
                int at = row + x;
                sum += _areas[at];
                float area = sum;
                topLeft += _tops[at];
                lowLeft += _tops[at + width];
                int head = _heads[at];
                if (head == 0)
                {
                    int turns = lowLeft;
                    line[x] = (byte)((rule == FillRule.EvenOdd ? (turns & 1) != 0 : turns != 0) ? 255 : 0);
                    continue;
                }

                int topRight = topLeft + (x + 1 < width ? _tops[at + 1] : 0);
                int lowRight = lowLeft + (x + 1 < width ? _tops[at + width + 1] : 0);
                int least = Math.Min(Math.Min(topLeft, topRight), Math.Min(lowLeft, lowRight));
                int most = Math.Max(Math.Max(topLeft, topRight), Math.Max(lowLeft, lowRight));
                float share = Math.Min(Math.Abs(area), 1);
                if (isRunning)
                {
                    if (_twice[at] != 0 || least < -1 || most > 1 || most - least > 1)
                    {
                        Counted++;
                        share = Count(head, running, x, area, rule, share);
                    }

                    for (int p = head; p != 0; p = _pieces[p].Next)
                    {
                        ref Piece piece = ref _pieces[p];
                        for (int r = piece.From; r < piece.To; r++)
                        {
                            running[r] += piece.Sign;
                        }
                    }
                }

                line[x] = (byte)((share * 255) + 0.5f);
            }
        }
    }

    private static void Clear<T>(ref T[] items, int count)
    {
        if (items.Length < count)
        {
            items = new T[Math.Max(count, items.Length * 2)];
        }
        else
        {
            items.AsSpan(0, count).Clear();
        }
    }

    private bool Overlaps(int row, int width)
    {
        int topTurns = 0;
        for (int at = row; at < row + width; at++)
        {
            topTurns += _tops[at];
            if (_twice[at] != 0 || topTurns is > 1 or < -1)
            {
                return true;
            }
        }

        int lowTurns = 0;
        int most = 0;
        int least = 0;
        topTurns = 0;
        for (int at = row; at < row + width; at++)
        {
            topTurns += _tops[at];
            lowTurns += _tops[at + width];
            most = Math.Max(most, Math.Max(topTurns, lowTurns));
            least = Math.Min(least, Math.Min(topTurns, lowTurns));
        }

        return most > 1 || least < -1 || most - least > 1;
    }

    private float Count(int head, ReadOnlySpan<int> running, int x, float sum, FillRule rule, float share)
    {
        Span<int> around = stackalloc int[32];
        running.CopyTo(around);
        for (int p = head; p != 0; p = _pieces[p].Next)
        {
            ref Piece piece = ref _pieces[p];
            for (int r = piece.From; r < piece.To; r++)
            {
                float at = piece.X + ((r + 0.5f) / 32 * piece.Slope) - x;
                if (at < (Columns[r] + 0.25f) / 16)
                {
                    around[r] += piece.Sign;
                }
            }
        }

        int least = 0;
        int most = 0;
        int inside = 0;
        int turnsSum = 0;
        int squares = 0;
        int both = 0;
        foreach (int turns in around)
        {
            least = Math.Min(least, turns);
            most = Math.Max(most, turns);
            int within = (rule == FillRule.EvenOdd ? (turns & 1) != 0 : turns != 0) ? 1 : 0;
            inside += within;
            turnsSum += turns;
            squares += turns * turns;
            both += turns * within;
        }

        if (most - least <= 1)
        {
            return share;
        }

        float mean = turnsSum / 32f;
        float part = inside / 32f;
        float spread = (squares / 32f) - (mean * mean);
        float slope = spread > 0.001f ? ((both / 32f) - (mean * part)) / spread : 0;
        return Math.Clamp(part + (slope * (sum - mean)), 0, 1);
    }

    private void Add(float ax, float ay, float bx, float by, int width)
    {
        if (ay == by)
        {
            return;
        }

        int sign = by > ay ? 1 : -1;
        if (sign < 0)
        {
            (ax, ay, bx, by) = (bx, by, ax, ay);
        }

        float slope = (bx - ax) / (by - ay);
        int last = (int)MathF.Ceiling(by) - 1;
        for (int row = (int)ay; row <= last; row++)
        {
            float top = Math.Max(ay, row);
            float bottom = Math.Min(by, row + 1);
            float x0 = top == ay ? ax : ax + ((top - ay) * slope);
            float x1 = bottom == by ? bx : ax + ((bottom - ay) * slope);

            // The edge crosses the row's upper line: a point on the line belongs to the edge above it (a.y <= y < b.y).
            if (ay <= row)
            {
                _tops[(row * width) + (int)x0 + 1] += sign;
            }

            AddRow(row, (row * width), top, bottom, x0, x1, slope, sign);
        }
    }

    private void AddRow(int row, int start, float top, float bottom, float x0, float x1, float slope, int sign)
    {
        int first = (int)Math.Min(x0, x1);
        int last = (int)Math.Max(x0, x1);
        float lineAt = x0 - ((top - row) * slope);
        for (int column = first; column <= last; column++)
        {
            float from = x0;
            float to = x1;
            float y0 = top;
            float y1 = bottom;
            if (first != last)
            {
                float low = Math.Max(Math.Min(x0, x1), column);
                float high = Math.Min(Math.Max(x0, x1), column + 1);
                if (high <= low)
                {
                    continue;
                }

                (from, to) = slope > 0 ? (low, high) : (high, low);
                y0 = from == x0 ? top : top + ((from - x0) / slope);
                y1 = to == x1 ? bottom : top + ((to - x0) / slope);
            }

            float tall = (y1 - y0) * sign;
            float share = column + 1 - ((from + to) * 0.5f);
            int at = start + column;
            _areas[at] += tall * share;
            _areas[at + 1] += tall * (1 - share);
            if (Plain)
            {
                _heads[at] = 1;
                continue;
            }

            int fromRow = Rows(y0 - row);
            int toRow = Rows(y1 - row);
            uint rows = Below(toRow) & ~Below(fromRow);
            _twice[at] |= _once[at] & rows;
            _once[at] |= rows;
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
                X = lineAt,
                Slope = slope,
            };
            _heads[at] = _pieceCount++;
        }
    }

    private static int Rows(float y) => Math.Clamp((int)MathF.Ceiling((y * 32) - 0.5f), 0, 32);

    private static uint Below(int rows) => rows >= 32 ? uint.MaxValue : (1u << rows) - 1;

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
