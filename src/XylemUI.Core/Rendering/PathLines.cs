using System.Numerics;

namespace XylemUI;

/// <summary>
/// The straight lines a path is cut into, for its length, the points along it, and its hits (design §5.0, "The API of paths").
/// </summary>
internal sealed class PathLines
{
    // The most lines one curve becomes. A full circle is 8 curves, so one with a radius of 8,000 still keeps the tolerance of lengths, and
    // one of 3,000 device pixels that of a picture.
    private const int CurveLines = 256;

    /// <summary>
    /// How far a drawn line may lie from its curve, in device pixels. The design allows an edge to be off by 2 of 255, and cells are drawn
    /// at up to twice the scale they were made for.
    /// </summary>
    internal const float DrawnTolerance = 1f / 256;

    /// <summary>
    /// How far a line may lie from its curve while a large path waits for its shaders, in device pixels. An edge is off by up to 8 of 255
    /// for that second (design §5.0, "The first path").
    /// </summary>
    internal const float LightTolerance = 1f / 32;

    private PathLine[] _items = [];
    private PathContour[] _contours = [];
    private int _count;
    private int _contourCount;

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
    /// Gets the contours, in the order of the path.
    /// </summary>
    internal ReadOnlySpan<PathContour> Contours => _contours.AsSpan(0, _contourCount);

    /// <summary>
    /// Gets the top left of the box around the contours; it is right of <see cref="High"/> when there are none.
    /// </summary>
    internal Vector2 Low { get; private set; }

    /// <summary>
    /// Gets the bottom right of the box around the contours.
    /// </summary>
    internal Vector2 High { get; private set; }

    /// <summary>
    /// Gets how far a line may lie from its curve.
    /// </summary>
    internal float Tolerance { get; private set; }

    /// <summary>
    /// Gets a value indicating whether some of the lines are parts of curves, which another scale cuts otherwise.
    /// </summary>
    internal bool HasCurves { get; private set; }

    /// <summary>
    /// Cuts a path into lines, in the arrays of the last call when they are large enough.
    /// </summary>
    /// <param name="verbs">The commands of the path.</param>
    /// <param name="points">The points of the commands.</param>
    /// <param name="version">The version of the path.</param>
    /// <param name="scale">How many device pixels one logical pixel is, to cut as finely as a picture needs; 0 to cut as finely as lengths
    /// and hits need, whatever the scale.</param>
    internal void Set(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points, int version, float scale = 0)
    {
        Version = version;
        _count = 0;
        _contourCount = 0;
        Length = 0;
        HasCurves = false;
        float tolerance = scale > 0 ? DrawnTolerance / scale : ToleranceOf(points);
        Tolerance = tolerance;
        int first = 0;
        int next = 0;
        Vector2 start = default;
        bool isOpen = false;
        foreach (PathVerb verb in verbs)
        {
            int at = next - 1;
            switch (verb)
            {
                case PathVerb.Move:
                    EndOpenContour(isOpen, at, points, start, first);
                    first = _count;
                    start = points[next++];
                    isOpen = true;
                    break;
                case PathVerb.Line:
                    Add(points[at], points[next], at, 1, 0, 1);
                    next++;
                    break;
                case PathVerb.Quad:
                    HasCurves = true;
                    AddQuad(points.Slice(at, 3), at, tolerance);
                    next += 2;
                    break;
                case PathVerb.Cubic:
                    HasCurves = true;
                    AddCubic(points.Slice(at, 4), at, tolerance);
                    next += 3;
                    break;
                default:
                    Add(points[at], start, at, 1, 0, 1);
                    AddContour(start, first, isClosed: true);
                    isOpen = false;
                    break;
            }
        }

        EndOpenContour(isOpen, next - 1, points, start, first);
        SetBounds();
    }

    /// <summary>
    /// Returns whether a point is inside the fill of the path or on one of its edges, as with a rectangle's hit region.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <returns><see langword="true"/> when the point is inside.</returns>
    internal bool FillContains(Vector2 point, FillRule fillRule)
    {
        // Written so that NaN fails.
        if (_count == 0 || !(point.X >= Low.X && point.X <= High.X && point.Y >= Low.Y && point.Y <= High.Y))
        {
            return false;
        }

        var winding = new PathWinding(point);
        foreach (ref readonly PathLine line in Items)
        {
            winding.Add(line.From, line.To);
        }

        return winding.IsInside(fillRule);
    }

    /// <summary>
    /// Returns whether a point is in the box around the contours, grown on each side.
    /// </summary>
    /// <param name="point">The point.</param>
    /// <param name="margin">How far the box is grown.</param>
    /// <returns><see langword="false"/> when no stroke that reaches as far as the margin holds the point.</returns>
    internal bool IsNear(Vector2 point, float margin) =>
        point.X >= Low.X - margin && point.X <= High.X + margin && point.Y >= Low.Y - margin && point.Y <= High.Y + margin;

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
    private static float ToleranceOf(ReadOnlySpan<Vector2> points)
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
    private void EndOpenContour(bool isOpen, int at, ReadOnlySpan<Vector2> points, Vector2 start, int first)
    {
        if (isOpen)
        {
            AddContour(start, first, isClosed: false);
            Add(points[at], start, at, 0, 0, 1);
        }
    }

    private void AddContour(Vector2 start, int first, bool isClosed)
    {
        if (_contourCount == _contours.Length)
        {
            Array.Resize(ref _contours, Math.Max(4, _contourCount * 2));
        }

        _contours[_contourCount++] = new PathContour(start, first, _count - first, isClosed);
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

    // The contours are closed for the fill, so the starts of the lines are all the points, but for a contour of a single point.
    private void SetBounds()
    {
        Low = new Vector2(float.PositiveInfinity);
        High = new Vector2(float.NegativeInfinity);
        foreach (ref readonly PathLine line in Items)
        {
            Low = Vector2.Min(Low, line.From);
            High = Vector2.Max(High, line.From);
        }

        foreach (ref readonly PathContour contour in Contours)
        {
            Low = Vector2.Min(Low, contour.Start);
            High = Vector2.Max(High, contour.Start);
        }
    }
}
