using System.Runtime.InteropServices;

namespace XylemUI;

// The third step: how often each shape winds around the space on both sides of an edge, and with that which edges stay.
internal sealed partial class PathCombiner
{
    private readonly List<Edge> _edges = [];
    private readonly List<int> _order = [];

    // Makes one edge of the chords that lie on each other, from its lower key to its higher one. Afterwards _keys holds the edges' ends.
    private void MakeEdges()
    {
        _keys.Clear();
        _edges.Clear();
        foreach (ref readonly Chord chord in CollectionsMarshal.AsSpan(_chords))
        {
            _keys.Add(chord.From);
            _keys.Add(chord.To);
        }

        SortKeys(_keys);
        ReadOnlySpan<long> keys = CollectionsMarshal.AsSpan(_keys);
        foreach (ref readonly Chord chord in CollectionsMarshal.AsSpan(_chords))
        {
            int from = keys.BinarySearch(chord.From);
            int to = keys.BinarySearch(chord.To);
            if (from == to)
            {
                continue;
            }

            bool isForward = from < to;
            int winding = isForward ? 1 : -1;
            bool isSecond = chord.Curve >= _second;
            _edges.Add(
                new Edge
                {
                    Low = Math.Min(from, to),
                    High = Math.Max(from, to),
                    Curve = chord.Curve,
                    LowT = isForward ? chord.FromT : chord.ToT,
                    HighT = isForward ? chord.ToT : chord.FromT,
                    WindingA = isSecond ? 0 : winding,
                    WindingB = isSecond ? winding : 0,
                }
            );
        }

        _edges.Sort(
            static (a, b) =>
                a.Low != b.Low ? a.Low.CompareTo(b.Low)
                : a.High != b.High ? a.High.CompareTo(b.High)
                : a.Curve.CompareTo(b.Curve)
        );
        Span<Edge> edges = CollectionsMarshal.AsSpan(_edges);
        int count = 0;
        foreach (ref readonly Edge edge in edges)
        {
            if (count > 0 && edges[count - 1].Low == edge.Low && edges[count - 1].High == edge.High)
            {
                edges[count - 1].WindingA += edge.WindingA;
                edges[count - 1].WindingB += edge.WindingB;
            }
            else
            {
                edges[count++] = edge;
            }
        }

        CollectionsMarshal.SetCount(_edges, count);
    }

    // Above 0 when a point is on the far side of an edge, where y is larger.
    private long SideOf(in Edge edge, int point)
    {
        (long low, long high, long at) = (_keys[edge.Low], _keys[edge.High], _keys[point]);
        return Cross((long)KeyX(high) - KeyX(low), (long)KeyY(high) - KeyY(low), (long)KeyX(at) - KeyX(low), (long)KeyY(at) - KeyY(low));
    }

    // A sweep over the points from left to right, with the edges over the sweep's line in the order of y. An edge takes its windings from
    // the one before it, when it comes in.
    private void CountWindings()
    {
        Span<Edge> edges = CollectionsMarshal.AsSpan(_edges);
        _active.Clear();
        int next = 0;
        for (int point = 0; point < _keys.Count; point++)
        {
            int low = 0;
            int high = _active.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (SideOf(edges[_active[middle]], point) > 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            int end = low;
            while (end < _active.Count && edges[_active[end]].High == point)
            {
                end++;
            }

            _active.RemoveRange(low, end - low);
            (int a, int b) = low == 0 ? (0, 0) : edges[_active[low - 1]].After;
            _order.Clear();
            for (; next < edges.Length && edges[next].Low == point; next++)
            {
                int place = _order.Count;
                while (place > 0 && SideOf(edges[_order[place - 1]], edges[next].High) < 0)
                {
                    place--;
                }

                _order.Insert(place, next);
            }

            foreach (int i in _order)
            {
                (edges[i].BeforeA, edges[i].BeforeB) = (a, b);
                (a, b) = edges[i].After;
            }

            _active.InsertRange(low, _order);
        }
    }

    private void ChooseEdges(FillRule ruleA, FillRule ruleB, PathOperation operation)
    {
        foreach (ref Edge edge in CollectionsMarshal.AsSpan(_edges))
        {
            (int a, int b) = edge.After;
            edge.IsInsideBefore = IsInside(edge.BeforeA, edge.BeforeB);
            edge.IsInsideAfter = IsInside(a, b);
        }

        bool IsInside(int a, int b)
        {
            bool isInA = ruleA == FillRule.EvenOdd ? (a & 1) != 0 : a != 0;
            bool isInB = ruleB == FillRule.EvenOdd ? (b & 1) != 0 : b != 0;
            return operation switch
            {
                PathOperation.Union => isInA || isInB,
                PathOperation.Intersect => isInA && isInB,
                PathOperation.Difference => isInA && !isInB,
                _ => isInA != isInB,
            };
        }
    }

    // A line between two of the points, which meets the others at its ends alone, and the part of a curve it stands for.
    private struct Edge
    {
        public int Low;
        public int High;
        public int Curve;
        public double LowT;
        public double HighT;

        // How much more often each shape winds around the space after the edge, where y is larger, than around that before it.
        public int WindingA;
        public int WindingB;
        public int BeforeA;
        public int BeforeB;
        public bool IsInsideBefore;
        public bool IsInsideAfter;

        public readonly (int A, int B) After => (BeforeA + WindingA, BeforeB + WindingB);
    }
}
