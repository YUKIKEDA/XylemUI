using System.Numerics;
using System.Runtime.InteropServices;

namespace XylemUI;

// The last step: the edges that stay, with the inside on one hand, are joined into contours, and runs of them into parts of curves.
internal sealed partial class PathCombiner
{
    private readonly List<Side> _sides = [];
    private readonly List<int> _ring = [];
    private readonly List<int> _placeInRing = [];
    private readonly List<PathVerb> _verbs = [];
    private readonly List<Vector2> _points = [];

    private static Vector2 Single(PointD point) => new((float)point.X, (float)point.Y);

    private void WriteContours()
    {
        _sides.Clear();
        foreach (ref readonly Edge edge in CollectionsMarshal.AsSpan(_edges))
        {
            if (edge.IsInsideBefore == edge.IsInsideAfter)
            {
                continue;
            }

            _sides.Add(
                edge.IsInsideAfter
                    ? new Side(edge.Low, edge.High, edge.Curve, edge.LowT, edge.HighT)
                    : new Side(edge.High, edge.Low, edge.Curve, edge.HighT, edge.LowT)
            );
        }

        _sides.Sort(static (a, b) => a.From.CompareTo(b.From));
        _places.Sort(static (a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.IsCrossing.CompareTo(b.IsCrossing));
        CollectionsMarshal.SetCount(_placeInRing, _keys.Count);
        CollectionsMarshal.AsSpan(_placeInRing).Fill(-1);
        Span<Side> sides = CollectionsMarshal.AsSpan(_sides);
        for (int i = 0; i < sides.Length; i++)
        {
            if (!sides[i].IsUsed)
            {
                WriteFrom(sides, i);
            }
        }
    }

    // Goes along the sides from one that is not used yet, until it is back.
    private void WriteFrom(Span<Side> sides, int at)
    {
        _ring.Clear();
        while (true)
        {
            sides[at].IsUsed = true;
            _placeInRing[sides[at].From] = _ring.Count;
            _ring.Add(at);
            int first = _placeInRing[sides[at].To];
            if (first >= 0)
            {
                // Back at a point of the ring: what lies between is a contour of its own. So no contour touches itself, and the area of
                // one is not taken away by another.
                ReadOnlySpan<int> ring = CollectionsMarshal.AsSpan(_ring)[first..];
                foreach (int side in ring)
                {
                    _placeInRing[sides[side].From] = -1;
                }

                WriteContour(sides, ring);
                CollectionsMarshal.SetCount(_ring, first);
                if (first == 0)
                {
                    return;
                }
            }

            at = FindNext(sides, at);
        }
    }

    // The first unused side out of the end of another one, clockwise from the way back. There is one: as many sides come to a point as
    // leave it.
    private int FindNext(ReadOnlySpan<Side> sides, int at)
    {
        int point = sides[at].To;
        int low = 0;
        int high = sides.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (sides[middle].From < point)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        int best = -1;
        for (int i = low; i < sides.Length && sides[i].From == point; i++)
        {
            if (!sides[i].IsUsed && (best < 0 || IsBefore(point, sides[at].From, sides[i].To, sides[best].To)))
            {
                best = i;
            }
        }

        return best;
    }

    // Whether the way from a point to a comes before the way to b, when one turns clockwise from the way back.
    private bool IsBefore(int point, int back, int a, int b)
    {
        (long x, long y) = (KeyX(_keys[point]), KeyY(_keys[point]));
        (long X, long Y) wayBack = Way(back);
        (long X, long Y) wayA = Way(a);
        (long X, long Y) wayB = Way(b);
        int partA = Part(wayA);
        int partB = Part(wayB);
        return partA != partB ? partA < partB : Cross(wayA.X, wayA.Y, wayB.X, wayB.Y) < 0;

        (long X, long Y) Way(int to) => (KeyX(_keys[to]) - x, KeyY(_keys[to]) - y);

        // The half turn before the opposite way, that way, the half turn after it, and the way back itself.
        int Part((long X, long Y) way)
        {
            long side = Cross(wayBack.X, wayBack.Y, way.X, way.Y);
            return side < 0 ? 0
                : side > 0 ? 2
                : (wayBack.X * way.X) + (wayBack.Y * way.Y) < 0 ? 1
                : 3;
        }
    }

    private void WriteContour(ReadOnlySpan<Side> sides, ReadOnlySpan<int> ring)
    {
        if (IsSliver(sides, ring))
        {
            return;
        }

        // Starts where a run starts, so that none is cut in two.
        int first = 0;
        while (first < ring.Length && GoesOn(sides[ring[(first + ring.Length - 1) % ring.Length]], sides[ring[first]]))
        {
            first++;
        }

        int i = 0;
        Vector2 start = default;
        Vector2 at = default;
        while (i < ring.Length)
        {
            Side run = sides[ring[(first + i++) % ring.Length]];
            while (i < ring.Length && GoesOn(run, sides[ring[(first + i) % ring.Length]]))
            {
                Side more = sides[ring[(first + i++) % ring.Length]];
                run = new Side(run.From, more.To, more.Curve, more.Curve == run.Curve ? run.FromT : more.FromT, more.ToT);
            }

            (PointD from, PointD to) = (FindPlace(run.From), FindPlace(run.To));
            if (_verbs.Count == 0 || _verbs[^1] == PathVerb.Close)
            {
                start = at = Single(from);
                _verbs.Add(PathVerb.Move);
                _points.Add(start);
            }

            CurveD curve = _curves[run.Curve];
            if (curve.Degree > 1)
            {
                curve = curve.Part(run.FromT, run.ToT).WithEnds(from, to);
                _points.Add(Single(curve.B));
                _points.Add(Single(curve.C));
                if (curve.Degree == 3)
                {
                    _points.Add(Single(curve.D));
                }

                _verbs.Add(curve.Degree == 2 ? PathVerb.Quad : PathVerb.Cubic);
            }
            else if (i < ring.Length && Single(to) != at)
            {
                // The line of the last run is the one that closes the contour.
                _verbs.Add(PathVerb.Line);
                _points.Add(Single(to));
            }

            at = Single(to);
        }

        _verbs.Add(PathVerb.Close);
    }

    // Whether a contour is thinner than the chords' error, which made it: no part of the shapes is that thin. Lines have no such error, so
    // of contours made of lines alone only those as thin as the grid go. Thin on the whole is not enough: a long contour may widen at one
    // end, and what is left out there would be seen.
    private bool IsSliver(ReadOnlySpan<Side> sides, ReadOnlySpan<int> ring)
    {
        double area = 0;
        double length = 0;
        double thin = 2 * _unit;
        foreach (int i in ring)
        {
            (long from, long to) = (_keys[sides[i].From], _keys[sides[i].To]);
            if (_curves[sides[i].Curve].Degree > 1)
            {
                thin = _tolerance;
            }

            double dx = (double)KeyX(to) - KeyX(from);
            double dy = (double)KeyY(to) - KeyY(from);
            area += (KeyX(from) * dy) - (KeyY(from) * dx);
            length += Math.Sqrt((dx * dx) + (dy * dy));
        }

        double twice = Math.Abs(area) * _unit;
        return twice <= length * thin && twice * _unit <= thin * _extent / 64;
    }

    // Whether a side goes on where a run ends: along the same curve, or along the same line to within two steps of the grid, as each point
    // is off by less than one. The run as a whole is looked at, not its last side, which may be a single step that a crossing bent.
    private bool GoesOn(in Side run, in Side next)
    {
        if (_curves[run.Curve].Degree > 1 || _curves[next.Curve].Degree > 1)
        {
            return run.Curve == next.Curve && run.ToT == next.FromT && (run.ToT > run.FromT) == (next.ToT > next.FromT);
        }

        (long from, long middle, long to) = (_keys[run.From], _keys[run.To], _keys[next.To]);
        long dx = (long)KeyX(middle) - KeyX(from);
        long dy = (long)KeyY(middle) - KeyY(from);
        long wholeX = (long)KeyX(to) - KeyX(from);
        long wholeY = (long)KeyY(to) - KeyY(from);
        double whole = Math.Sqrt(((double)wholeX * wholeX) + ((double)wholeY * wholeY));
        double along = (((double)dx * wholeX) + ((double)dy * wholeY)) / whole;
        return Math.Abs(Cross(dx, dy, wholeX, wholeY)) <= 2 * whole && along >= -2 && along <= whole + 2;
    }

    // The exact point of a grid point: the start of a curve when one is there, else a crossing.
    private PointD FindPlace(int point)
    {
        long key = _keys[point];
        ReadOnlySpan<Place> places = CollectionsMarshal.AsSpan(_places);
        int low = 0;
        int high = places.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (places[middle].Key < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low < places.Length && places[low].Key == key ? places[low].Point : PointOf(key);
    }

    // An edge of the result, with the inside always on the same hand, or a run of them on one curve.
    private struct Side(int from, int to, int curve, double fromT, double toT)
    {
        public readonly int From = from;
        public readonly int To = to;
        public readonly int Curve = curve;
        public readonly double FromT = fromT;
        public readonly double ToT = toT;
        public bool IsUsed;
    }
}
