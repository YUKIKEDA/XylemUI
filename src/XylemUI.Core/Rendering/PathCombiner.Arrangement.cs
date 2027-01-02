using System.Runtime.InteropServices;

namespace XylemUI;

// The second step: the chords are cut where they cross and led through the points near them, until they meet at their ends alone.
internal sealed partial class PathCombiner
{
    // Two rounds were the most of 28,000 combinations of random shapes (Issue #1743).
    private const int MostRounds = 20;

    private readonly List<Cut> _cuts = [];
    private Cut[] _through = new Cut[64];

    // Whether an end of a chord is on another chord, between its ends.
    private bool _touches;

    // d * a / b to the nearest whole number, a half up. It is exact: a point off by one rounding would be outside the square that
    // FindPointsOn looks in, and the chords would cross again.
    private static int Share(long d, long a, long b)
    {
        if (b < 0)
        {
            (a, b) = (-a, -b);
        }

        Int128 numerator = ((Int128)d * a * 2) + b;
        Int128 denominator = (Int128)b * 2;
        Int128 quotient = numerator / denominator;
        return (int)(quotient * denominator > numerator ? quotient - 1 : quotient);
    }

    private void Arrange()
    {
        for (int round = 1; ; round++)
        {
            _cuts.Clear();
            _touches = false;
            FindCrossings();
            if (round > 1 && _cuts.Count == 0 && !_touches)
            {
                return;
            }

            if (round > MostRounds)
            {
                Invariant.Fail("The chords of two combined paths still cross after the rounds that settle every arrangement.");
                return;
            }

            _keys.Clear();
            foreach (ref readonly Chord chord in CollectionsMarshal.AsSpan(_chords))
            {
                _keys.Add(chord.From);
                _keys.Add(chord.To);
            }

            foreach (ref readonly Cut cut in CollectionsMarshal.AsSpan(_cuts))
            {
                _keys.Add(Key(cut.X, cut.Y));
            }

            SortKeys(_keys);
            CutAtPoints();
        }
    }

    // Looks at each pair of chords whose boxes meet, by a sweep from left to right.
    private void FindCrossings()
    {
        Span<Chord> chords = CollectionsMarshal.AsSpan(_chords);
        SortByLeftEdge(chords);
        _active.Clear();
        foreach (long key in _keys)
        {
            int i = (int)key;
            ref readonly Chord chord = ref chords[i];
            Span<int> active = CollectionsMarshal.AsSpan(_active);
            int kept = 0;
            foreach (int k in active)
            {
                ref readonly Chord other = ref chords[k];
                if (other.Right < chord.Left)
                {
                    continue;
                }

                active[kept++] = k;
                if (other.Bottom >= chord.Top && other.Top <= chord.Bottom)
                {
                    FindCrossing(i, chord, k, other);
                }
            }

            CollectionsMarshal.SetCount(_active, kept);
            _active.Add(i);
        }
    }

    private void FindCrossing(int i, in Chord chord, int k, in Chord other)
    {
        long a = chord.Side(other.X0, other.Y0);
        long b = chord.Side(other.X1, other.Y1);
        long c = other.Side(chord.X0, chord.Y0);
        long d = other.Side(chord.X1, chord.Y1);
        _touches |=
            (a == 0 && chord.IsBetweenEnds(other.X0, other.Y0))
            || (b == 0 && chord.IsBetweenEnds(other.X1, other.Y1))
            || (c == 0 && other.IsBetweenEnds(chord.X0, chord.Y0))
            || (d == 0 && other.IsBetweenEnds(chord.X1, chord.Y1));

        // An end on the other chord is no crossing: CutAtPoints cuts there, as the end is a point of the grid already.
        if ((a >= 0 && b >= 0) || (a <= 0 && b <= 0) || (c >= 0 && d >= 0) || (c <= 0 && d <= 0))
        {
            return;
        }

        int x = other.X0 + Share((long)other.X1 - other.X0, a, a - b);
        int y = other.Y0 + Share((long)other.Y1 - other.Y0, a, a - b);
        long key = Key(x, y);
        double t = chord.FromT + ((chord.ToT - chord.FromT) * (c / ((double)c - d)));
        double otherT = other.FromT + ((other.ToT - other.FromT) * (a / ((double)a - b)));
        PointD at = PointOf(key);
        CurveD curve = _curves[chord.Curve];
        CurveD otherCurve = _curves[other.Curve];
        if (curve.Degree == 1 && otherCurve.Degree == 1)
        {
            at = curve.At(t);
        }
        else
        {
            FindCurveCrossing(curve, chord, otherCurve, other, ref t, ref otherT, ref at);
        }

        _places.Add(new Place(key, at, isCrossing: true));
        _cuts.Add(new Cut(i, x, y, t));
        _cuts.Add(new Cut(k, x, y, otherT));
    }

    // Goes from the crossing of two chords to that of their curves, by Newton's steps. When they lead out of the chords' parts, or away,
    // the crossing of the chords stays.
    private void FindCurveCrossing(
        in CurveD curve,
        in Chord chord,
        in CurveD otherCurve,
        in Chord other,
        ref double t,
        ref double otherT,
        ref PointD at
    )
    {
        double u = t;
        double v = otherT;
        for (int i = 0; i < 8; i++)
        {
            PointD apart = otherCurve.At(v) - curve.At(u);
            PointD slope = curve.Slope(u);
            PointD otherSlope = otherCurve.Slope(v);
            double determinant = (slope.Y * otherSlope.X) - (slope.X * otherSlope.Y);
            if (Math.Abs(determinant) < 1e-12 * slope.Length * otherSlope.Length)
            {
                break;
            }

            double stepU = ((apart.Y * otherSlope.X) - (apart.X * otherSlope.Y)) / determinant;
            double stepV = ((slope.X * apart.Y) - (slope.Y * apart.X)) / determinant;
            u += stepU;
            v += stepV;
            if (Math.Abs(stepU) < 1e-13 && Math.Abs(stepV) < 1e-13)
            {
                break;
            }
        }

        // Written so that values that are not numbers are refused too.
        if (!(u > chord.FromT && u < chord.ToT && v > other.FromT && v < other.ToT))
        {
            return;
        }

        PointD found = curve.At(u);
        if ((found - at).Length < 4 * _tolerance && (otherCurve.At(v) - found).Length < _unit)
        {
            (t, otherT, at) = (u, v, found);
        }
    }

    // Leads each chord through the points of the keys whose square of the grid it passes through.
    private void CutAtPoints()
    {
        _cuts.Sort(static (a, b) => a.Chord.CompareTo(b.Chord));
        ReadOnlySpan<Cut> cuts = CollectionsMarshal.AsSpan(_cuts);
        _next.Clear();
        int first = 0;
        for (int i = 0; i < _chords.Count; i++)
        {
            int end = first;
            while (end < cuts.Length && cuts[end].Chord == i)
            {
                end++;
            }

            Chord chord = _chords[i];
            int count = FindPointsOn(chord, cuts[first..end]);
            first = end;
            (long from, double fromT) = (chord.From, chord.FromT);
            foreach (ref readonly Cut through in _through.AsSpan(0, count))
            {
                long key = Key(through.X, through.Y);
                double t = Math.Clamp(through.T, fromT, chord.ToT);
                _next.Add(new Chord(from, key, chord.Curve, fromT, t));
                (from, fromT) = (key, t);
            }

            _next.Add(new Chord(from, chord.To, chord.Curve, fromT, chord.ToT));
        }

        _chords.Clear();
        _chords.AddRange(CollectionsMarshal.AsSpan(_next));
    }

    // Fills _through with the points a chord passes, in their order along it, and returns how many there are.
    private int FindPointsOn(in Chord chord, ReadOnlySpan<Cut> cuts)
    {
        ReadOnlySpan<long> keys = CollectionsMarshal.AsSpan(_keys);
        long dx = (long)chord.X1 - chord.X0;
        long dy = (long)chord.Y1 - chord.Y0;
        long reach = Math.Abs(dx) + Math.Abs(dy);
        int at = keys.BinarySearch(Key(chord.Left, chord.Top));
        int count = 0;
        for (int i = at < 0 ? ~at : at; i < keys.Length && KeyX(keys[i]) <= chord.Right; i++)
        {
            (int x, int y) = (KeyX(keys[i]), KeyY(keys[i]));
            if (y < chord.Top || y > chord.Bottom || keys[i] == chord.From || keys[i] == chord.To)
            {
                continue;
            }

            // A square has its left and its lower edge and the corner between them, as the rounding does. Were all its edges in it, two
            // chords that cross in the middle of four points would be led through all four, and cross again.
            long side = chord.Side(x, y) * 2;
            if (Math.Abs(side) > reach || (Math.Abs(side) == reach && side != dx - dy))
            {
                continue;
            }

            double along = (((double)(x - chord.X0) * dx) + ((double)(y - chord.Y0) * dy)) / (((double)dx * dx) + ((double)dy * dy));
            double t = chord.FromT + ((chord.ToT - chord.FromT) * Math.Clamp(along, 0, 1));
            foreach (ref readonly Cut cut in cuts)
            {
                if (cut.X == x && cut.Y == y)
                {
                    t = cut.T;
                    break;
                }
            }

            if (count == _through.Length)
            {
                Array.Resize(ref _through, count * 2);
            }

            int place = count++;
            for (; place > 0 && _through[place - 1].Along > along; place--)
            {
                _through[place] = _through[place - 1];
            }

            _through[place] = new Cut(chord: -1, x, y, t) { Along = along };
        }

        return count;
    }

    // A point a chord is led through: where on its curve, and, among the points of one chord, how far along it.
    private readonly struct Cut(int chord, int x, int y, double t)
    {
        public int Chord { get; } = chord;

        public int X { get; } = x;

        public int Y { get; } = y;

        public double T { get; } = t;

        public double Along { get; init; }
    }
}
