using System.Numerics;

namespace XylemUI;

/// <summary>
/// The straight lines a path is cut into, for its length, the points along it, and its hits (design §5.0, "The API of paths").
/// </summary>
internal sealed class PathLines
{
    // The most lines one curve becomes. A full circle is 8 curves, so one with a radius of 10,000 still keeps the tolerance.
    private const int CurveLines = 256;

    private PathLine[] _items = [];
    private int _count;
    private Vector2 _low;
    private Vector2 _high;

    /// <summary>
    /// Gets the version of the path these lines were cut from.
    /// </summary>
    internal int Version { get; private set; }

    /// <summary>
    /// Gets the sum of the lengths of the contours.
    /// </summary>
    internal double Length { get; private set; }

    /// <summary>
    /// Gets the lines, in the order of the path.
    /// </summary>
    internal ReadOnlySpan<PathLine> Items => _items.AsSpan(0, _count);

    /// <summary>
    /// Cuts a path into lines, in the arrays of the last call when they are large enough.
    /// </summary>
    /// <param name="verbs">The commands of the path.</param>
    /// <param name="points">The points of the commands.</param>
    /// <param name="version">The version of the path.</param>
    internal void Set(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points, int version)
    {
        Version = version;
        _count = 0;
        Length = 0;
        float tolerance = Tolerance(points);
        int next = 0;
        Vector2 start = default;
        bool isOpen = false;
        foreach (PathVerb verb in verbs)
        {
            int at = next - 1;
            switch (verb)
            {
                case PathVerb.Move:
                    CloseForFill(isOpen, at, points, start);
                    start = points[next++];
                    isOpen = true;
                    break;
                case PathVerb.Line:
                    Add(points[at], points[next], at, 1, 0, 1);
                    next++;
                    break;
                case PathVerb.Quad:
                    AddQuad(points.Slice(at, 3), at, tolerance);
                    next += 2;
                    break;
                case PathVerb.Cubic:
                    AddCubic(points.Slice(at, 4), at, tolerance);
                    next += 3;
                    break;
                default:
                    Add(points[at], start, at, 1, 0, 1);
                    isOpen = false;
                    break;
            }
        }

        CloseForFill(isOpen, next - 1, points, start);
        SetBounds();
    }

    /// <summary>
    /// Returns whether a point is inside the fill of the path. The top and left edges are inside, and the bottom and right ones are
    /// not, so that shapes side by side share no point.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <returns><see langword="true"/> when the point is inside.</returns>
    internal bool FillContains(Vector2 point, FillRule fillRule)
    {
        // Written so that NaN fails.
        if (_count == 0 || !(point.X >= _low.X && point.X <= _high.X && point.Y >= _low.Y && point.Y <= _high.Y))
        {
            return false;
        }

        int winding = 0;
        foreach (ref readonly PathLine line in Items)
        {
            bool isFromAbove = line.From.Y <= point.Y;
            if (isFromAbove == line.To.Y <= point.Y)
            {
                continue;
            }

            // The line crosses the point's height. In double, so that a point near a long line falls on its right side.
            double x = (double)line.To.X - line.From.X;
            double y = (double)line.To.Y - line.From.Y;
            double side = (x * ((double)point.Y - line.From.Y)) - (((double)point.X - line.From.X) * y);
            if (isFromAbove)
            {
                winding += side <= 0 ? 1 : 0;
            }
            else
            {
                winding -= side >= 0 ? 1 : 0;
            }
        }

        return fillRule == FillRule.EvenOdd ? (winding & 1) != 0 : winding != 0;
    }

    /// <summary>
    /// Finds the line at a distance along the path: at the end of a line, the line after it.
    /// </summary>
    /// <param name="distance">The distance, 0 to <see cref="Length"/>.</param>
    /// <param name="line">The line.</param>
    /// <param name="part">How far along the line, 0 to 1.</param>
    /// <returns><see langword="false"/> when the path has no line with a length.</returns>
    internal bool TryFind(double distance, out PathLine line, out double part)
    {
        int low = 0;
        int high = _count;
        while (low < high)
        {
            int middle = (low + high) >>> 1;
            if (_items[middle].End > distance)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        bool isAtEnd = low == _count;
        if (isAtEnd)
        {
            // The end of the path: the last line that has a length.
            low--;
            while (low >= 0 && _items[low].Degree == 0)
            {
                low--;
            }
        }

        if (low < 0)
        {
            line = default;
            part = 0;
            return false;
        }

        line = _items[low];
        double start = low == 0 ? 0 : _items[low - 1].End;
        part = isAtEnd ? 1 : (distance - start) / (line.End - start);
        return true;
    }

    // How far a line may lie from its curve: 0.01 of a pixel, and less for a small shape, such as an icon in a box of 1 by 1 that a
    // transform makes larger.
    private static float Tolerance(ReadOnlySpan<Vector2> points)
    {
        if (points.IsEmpty)
        {
            return 0.01f;
        }

        Vector2 low = points[0];
        Vector2 high = low;
        foreach (Vector2 point in points)
        {
            low = Vector2.Min(low, point);
            high = Vector2.Max(high, point);
        }

        Vector2 size = high - low;
        return MathF.Min(0.01f, MathF.Max(size.X, size.Y) / 10_000);
    }

    // The number of equal steps of t that keep the lines within the tolerance. The bound is the largest second difference of the
    // control points, times degree * (degree - 1) / 8, over the square of the steps.
    private static int Steps(float bend, float tolerance)
    {
        // The comparison is false for NaN: a curve whose points are all one, or one too large for float.
        float steps = MathF.Ceiling(MathF.Sqrt(bend / tolerance));
        return steps >= 1 ? (int)MathF.Min(steps, CurveLines) : 1;
    }

    private void AddQuad(ReadOnlySpan<Vector2> curve, int start, float tolerance)
    {
        int steps = Steps((curve[0] - (2 * curve[1]) + curve[2]).Length() / 4, tolerance);
        Vector2 from = curve[0];
        float fromT = 0;
        for (int step = 1; step <= steps; step++)
        {
            float t = (float)step / steps;
            Vector2 to = step == steps ? curve[2] : PathCurve.QuadAt(curve, t);
            Add(from, to, start, 2, fromT, t);
            from = to;
            fromT = t;
        }
    }

    private void AddCubic(ReadOnlySpan<Vector2> curve, int start, float tolerance)
    {
        float first = (curve[0] - (2 * curve[1]) + curve[2]).Length();
        float second = (curve[1] - (2 * curve[2]) + curve[3]).Length();
        int steps = Steps(MathF.Max(first, second) * 3 / 4, tolerance);
        Vector2 from = curve[0];
        float fromT = 0;
        for (int step = 1; step <= steps; step++)
        {
            float t = (float)step / steps;
            Vector2 to = step == steps ? curve[3] : PathCurve.CubicAt(curve, t);
            Add(from, to, start, 3, fromT, t);
            from = to;
            fromT = t;
        }
    }

    // A fill closes an open contour; its length does not count the line.
    private void CloseForFill(bool isOpen, int at, ReadOnlySpan<Vector2> points, Vector2 start)
    {
        if (isOpen)
        {
            Add(points[at], start, at, 0, 0, 1);
        }
    }

    private void Add(Vector2 from, Vector2 to, int start, int degree, float fromT, float toT)
    {
        if (from == to)
        {
            return;
        }

        if (_count == _items.Length)
        {
            Array.Resize(ref _items, Math.Max(16, _count * 2));
        }

        if (degree != 0)
        {
            double x = (double)to.X - from.X;
            double y = (double)to.Y - from.Y;
            Length += Math.Sqrt((x * x) + (y * y));
        }

        _items[_count++] = new PathLine(from, to, Length, start, degree, fromT, toT);
    }

    // The contours are closed for the fill, so the starts of the lines are all the points.
    private void SetBounds()
    {
        _low = new Vector2(float.PositiveInfinity);
        _high = new Vector2(float.NegativeInfinity);
        foreach (ref readonly PathLine line in Items)
        {
            _low = Vector2.Min(_low, line.From);
            _high = Vector2.Max(_high, line.From);
        }
    }
}
