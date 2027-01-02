using System.Numerics;
using System.Runtime.InteropServices;

namespace XylemUI;

/// <summary>
/// Makes one shape of two (design §5.0, "Combining and transforming paths"). The curves are cut into chords on a grid of integers. Snap
/// rounding (Hobby, "Practical segment intersection with finite precision output", 1999) leads each chord through the points near it, so
/// that which edge lies on which side is exact. Of the edges, those with an inside on one side alone stay, and they are written as
/// parts of the curves they came from.
/// </summary>
/// <remarks>
/// Each thread has one, and its arrays are used again: once they have grown, a combination allocates nothing.
/// </remarks>
internal sealed partial class PathCombiner
{
    // The grid is less than 2^26 steps wide, so a product of two differences, doubled, is within 64 bits.
    private const int GridBits = 26;

    // How far a chord may be from its curve where another curve is near, in logical pixels, and as a share of the shapes' box. It is at
    // least four steps of the grid.
    private const double FinestChord = 0.01;
    private const double ChordShare = 1.0 / (1 << 15);

    [ThreadStatic]
    private static PathCombiner? _current;

    private readonly List<CurveD> _curves = [];
    private readonly List<double> _bends = [];
    private readonly List<Chord> _chords = [];
    private readonly List<Place> _places = [];
    private readonly List<long> _keys = [];
    private readonly List<int> _active = [];
    private readonly List<bool> _meets = [];
    private List<Chord> _pieces = [];
    private List<Chord> _next = [];

    // The first curve of the second shape.
    private int _second;

    // The size of a step of the grid, the point at its middle, how far a chord may be from its curve, and the longer side of the box
    // around the shapes.
    private double _unit;
    private double _centerX;
    private double _centerY;
    private double _tolerance;
    private double _extent;

    /// <summary>
    /// Gets the thread's combiner.
    /// </summary>
    public static PathCombiner Current => _current ??= new PathCombiner();

    /// <summary>
    /// Gets the commands of the last combination.
    /// </summary>
    public ReadOnlySpan<PathVerb> Verbs => CollectionsMarshal.AsSpan(_verbs);

    /// <summary>
    /// Gets the points of the commands of the last combination. Its fill rule is <see cref="FillRule.NonZero"/>.
    /// </summary>
    public ReadOnlySpan<Vector2> Points => CollectionsMarshal.AsSpan(_points);

    /// <summary>
    /// Combines two shapes into <see cref="Verbs"/> and <see cref="Points"/>.
    /// </summary>
    /// <param name="a">The first shape.</param>
    /// <param name="b">The second shape, which may be the same one.</param>
    /// <param name="operation">What is kept.</param>
    public void Combine(PathGeometry a, PathGeometry b, PathOperation operation)
    {
        _curves.Clear();
        _bends.Clear();
        _chords.Clear();
        _places.Clear();
        _verbs.Clear();
        _points.Clear();
        Read(a);
        _second = _curves.Count;
        Read(b);
        if (_curves.Count == 0)
        {
            return;
        }

        ChooseGrid();
        CutIntoChords();
        Arrange();
        MakeEdges();
        CountWindings();
        ChooseEdges(a.FillRule, b.FillRule, operation);
        WriteContours();
    }

    // A grid point as one number, which orders the points by x and then by y.
    private static long Key(int x, int y) => ((long)x << 32) | (uint)(y ^ int.MinValue);

    private static int KeyX(long key) => (int)(key >> 32);

    private static int KeyY(long key) => (int)(uint)key ^ int.MinValue;

    private static long Cross(long ax, long ay, long bx, long by) => (ax * by) - (ay * bx);

    // The comparison is given, since under NativeAOT a Sort without one makes a delegate at each call (Issue #2152).
    private static void Sort(List<long> keys) => keys.Sort(static (a, b) => a.CompareTo(b));

    // Sorts the keys and leaves one of each.
    private static void SortKeys(List<long> keys)
    {
        Sort(keys);
        Span<long> all = CollectionsMarshal.AsSpan(keys);
        int count = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (count == 0 || all[i] != all[count - 1])
            {
                all[count++] = all[i];
            }
        }

        CollectionsMarshal.SetCount(keys, count);
    }

    // Adds the curves of a shape. A contour that is not closed is closed by a line, as a fill closes it.
    private void Read(PathGeometry path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        PointD start = default;
        PointD at = default;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    AddLine(at, start);
                    at = start = Point(points[next++]);
                    break;
                case PathVerb.Line:
                    PointD to = Point(points[next++]);
                    AddLine(at, to);
                    at = to;
                    break;
                case PathVerb.Quad:
                    _curves.Add(new CurveD(2, at, Point(points[next]), at = Point(points[next + 1])));
                    next += 2;
                    break;
                case PathVerb.Cubic:
                    _curves.Add(new CurveD(3, at, Point(points[next]), Point(points[next + 1]), at = Point(points[next + 2])));
                    next += 3;
                    break;
                default:
                    AddLine(at, start);
                    at = start;
                    break;
            }
        }

        AddLine(at, start);

        static PointD Point(Vector2 point) => new(point.X, point.Y);
    }

    private void AddLine(PointD from, PointD to)
    {
        if (from.X != to.X || from.Y != to.Y)
        {
            _curves.Add(new CurveD(1, from, to));
        }
    }

    private void ChooseGrid()
    {
        double left = double.MaxValue;
        double top = double.MaxValue;
        double right = double.MinValue;
        double bottom = double.MinValue;
        foreach (ref readonly CurveD curve in CollectionsMarshal.AsSpan(_curves))
        {
            Add(curve.A);
            Add(curve.B);
            if (curve.Degree > 1)
            {
                Add(curve.C);
            }

            if (curve.Degree > 2)
            {
                Add(curve.D);
            }
        }

        // Curves with all their points at one place have no size; any grid does for them.
        _extent = Math.Max(Math.Max(right - left, bottom - top), 1e-30);

        // A power of two, and a middle that is a multiple of it, so that points whose coordinates are short numbers are on the grid.
        _unit = Math.ScaleB(1, Math.ILogB(_extent) + 1 - GridBits);
        _centerX = Math.Floor((left + right) / 2 / _unit) * _unit;
        _centerY = Math.Floor((top + bottom) / 2 / _unit) * _unit;
        _tolerance = Math.Max(4 * _unit, Math.Min(FinestChord, _extent * ChordShare));

        void Add(PointD point)
        {
            left = Math.Min(left, point.X);
            right = Math.Max(right, point.X);
            top = Math.Min(top, point.Y);
            bottom = Math.Max(bottom, point.Y);
        }
    }

    private long KeyOf(PointD point) =>
        Key((int)Math.Floor(((point.X - _centerX) / _unit) + 0.5), (int)Math.Floor(((point.Y - _centerY) / _unit) + 0.5));

    private PointD PointOf(long key) => new((KeyX(key) * _unit) + _centerX, (KeyY(key) * _unit) + _centerY);

    // A curve is cut where it turns back in x or in y. Between those places it stays in the box of its ends, and so does its chord. While
    // the box has no point inside another piece's box, curve and chord lie on the same side of everything else, and one chord is enough,
    // however much the piece is bent. A piece whose box meets another's is halved until it does not, or its chord is near enough.
    private void CutIntoChords()
    {
        _pieces.Clear();
        Span<double> turns = stackalloc double[4];
        for (int i = 0; i < _curves.Count; i++)
        {
            CurveD curve = _curves[i];
            _bends.Add(curve.Bend());
            int count = curve.Turns(turns);
            double from = 0;
            long start = KeyOf(curve.A);
            _places.Add(new Place(start, curve.A, isCrossing: false));
            for (int k = 0; k <= count; k++)
            {
                double to = k == count ? 1 : turns[k];
                long end = KeyOf(k == count ? curve.End : curve.At(to));
                _pieces.Add(new Chord(start, end, i, from, to));
                (start, from) = (end, to);
            }
        }

        while (FindMeetingPieces())
        {
            HalveMeetingPieces();
        }

        foreach (ref readonly Chord piece in CollectionsMarshal.AsSpan(_pieces))
        {
            bool goesOn = _chords.Count > 0 && _chords[^1].Curve == piece.Curve;
            if (piece.IsPoint)
            {
                // Shorter than a step of the grid: the chord before it takes it in.
                if (goesOn)
                {
                    CollectionsMarshal.AsSpan(_chords)[^1].ToT = piece.ToT;
                }

                continue;
            }

            _chords.Add(piece);
            if (goesOn)
            {
                CollectionsMarshal.AsSpan(_chords)[^1].FromT = _chords[^2].ToT;
            }
        }
    }

    private void HalveMeetingPieces()
    {
        _next.Clear();
        Span<Chord> pieces = CollectionsMarshal.AsSpan(_pieces);
        for (int i = 0; i < pieces.Length; i++)
        {
            Chord piece = pieces[i];
            if (!_meets[i])
            {
                _next.Add(piece);
                continue;
            }

            double middle = (piece.FromT + piece.ToT) / 2;
            long key = KeyOf(_curves[piece.Curve].At(middle));
            _next.Add(new Chord(piece.From, key, piece.Curve, piece.FromT, middle));
            _next.Add(new Chord(key, piece.To, piece.Curve, middle, piece.ToT));
        }

        (_pieces, _next) = (_next, _pieces);
    }

    private bool IsNearItsCurve(in Chord piece)
    {
        double part = piece.ToT - piece.FromT;
        return piece.IsPoint || _bends[piece.Curve] * part * part <= _tolerance;
    }

    // Shapes of lines alone need none of the work of FindMeetingPieces.
    private bool AreAllNearTheirCurves(ReadOnlySpan<Chord> pieces)
    {
        foreach (ref readonly Chord piece in pieces)
        {
            if (!IsNearItsCurve(piece))
            {
                return false;
            }
        }

        return true;
    }

    // Marks the pieces to halve: those not near their chords whose box has a point inside another's. Returns whether there are any.
    private bool FindMeetingPieces()
    {
        Span<Chord> pieces = CollectionsMarshal.AsSpan(_pieces);
        if (AreAllNearTheirCurves(pieces))
        {
            return false;
        }

        CollectionsMarshal.SetCount(_meets, pieces.Length);
        Span<bool> meets = CollectionsMarshal.AsSpan(_meets);
        meets.Clear();
        SortByLeftEdge(pieces);
        _active.Clear();
        bool any = false;
        foreach (long key in _keys)
        {
            int i = (int)key;
            ref readonly Chord piece = ref pieces[i];
            bool isNear = IsNearItsCurve(piece);
            Span<int> active = CollectionsMarshal.AsSpan(_active);
            int kept = 0;
            foreach (int k in active)
            {
                ref readonly Chord other = ref pieces[k];

                // The boxes come from left to right: one that ends left of this one meets none of the later ones. A box without a width
                // is inside one that starts at it.
                if (other.Right <= piece.Left && !(other.Left == other.Right && other.Left == piece.Left))
                {
                    continue;
                }

                active[kept++] = k;
                bool isOtherNear = IsNearItsCurve(other);
                if ((isNear && isOtherNear) || other.Bottom <= piece.Top || other.Top >= piece.Bottom || other.Left >= piece.Right)
                {
                    continue;
                }

                any = true;
                meets[i] |= !isNear;
                meets[k] |= !isOtherNear;
            }

            CollectionsMarshal.SetCount(_active, kept);
            _active.Add(i);
        }

        return any;
    }

    // Puts the chords' numbers into the lower halves of the keys, in the order of their left edges.
    private void SortByLeftEdge(ReadOnlySpan<Chord> chords)
    {
        _keys.Clear();
        for (int i = 0; i < chords.Length; i++)
        {
            _keys.Add(((long)chords[i].Left << 32) | (uint)i);
        }

        Sort(_keys);
    }

    // A straight piece between two grid points, and the part of a curve it stands for.
    private struct Chord(long from, long to, int curve, double fromT, double toT)
    {
        public int X0 = KeyX(from);
        public int Y0 = KeyY(from);
        public int X1 = KeyX(to);
        public int Y1 = KeyY(to);
        public int Curve = curve;
        public double FromT = fromT;
        public double ToT = toT;

        public readonly long From => Key(X0, Y0);

        public readonly long To => Key(X1, Y1);

        public readonly int Left => Math.Min(X0, X1);

        public readonly int Right => Math.Max(X0, X1);

        public readonly int Top => Math.Min(Y0, Y1);

        public readonly int Bottom => Math.Max(Y0, Y1);

        public readonly bool IsPoint => X0 == X1 && Y0 == Y1;

        // Above 0 on one side of the chord's line, below 0 on the other, and 0 on it: twice the area of the triangle with the point.
        public readonly long Side(int x, int y) => Cross((long)X1 - X0, (long)Y1 - Y0, (long)x - X0, (long)y - Y0);

        // Whether a point on the chord's line is between its ends.
        public readonly bool IsBetweenEnds(int x, int y) =>
            x >= Left && x <= Right && y >= Top && y <= Bottom && !(x == X0 && y == Y0) && !(x == X1 && y == Y1);
    }

    // The exact point a grid point stands for: where a curve starts, or where two cross.
    private readonly struct Place(long key, PointD point, bool isCrossing)
    {
        public long Key { get; } = key;

        public PointD Point { get; } = point;

        public bool IsCrossing { get; } = isCrossing;
    }
}
