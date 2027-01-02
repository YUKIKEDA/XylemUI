using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace XylemUI;

/// <summary>
/// A shape of lines and curves, in logical pixels (design §5.0, "The API of paths"). <see cref="PathBuilder.Build"/>,
/// <see cref="Parse"/>, <see cref="Combine"/>, and <see cref="Transform"/> make one that does not change, which a style makes once and
/// keeps, and which any thread may read. The constructor makes one that <see cref="PathBuilder.BuildInto"/>, <see cref="CombineInto"/>,
/// and <see cref="TransformInto"/> write again, for a shape that changes each frame.
/// </summary>
/// <remarks>
/// A shape made with the constructor is used by one thread at a time. Writing it again changes it everywhere it is used, so two
/// things that move apart have a shape each.
/// </remarks>
public sealed class PathGeometry
{
    private PathVerb[] _verbs;
    private Vector2[] _points;
    private int _verbCount;
    private int _pointCount;
    private PathLines? _lines;

    /// <summary>
    /// Initializes a new instance of the <see cref="PathGeometry"/> class: an empty shape that
    /// <see cref="PathBuilder.BuildInto"/>, <see cref="CombineInto"/>, or <see cref="TransformInto"/> gives its contents, as often as they
    /// change.
    /// </summary>
    public PathGeometry()
    {
        IsRewritable = true;
        _verbs = [];
        _points = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PathGeometry"/> class that does not change.
    /// </summary>
    /// <param name="verbs">The commands, copied.</param>
    /// <param name="points">The points of the commands, copied.</param>
    /// <param name="fillRule">The fill rule.</param>
    internal PathGeometry(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points, FillRule fillRule)
    {
        _verbs = verbs.ToArray();
        _points = points.ToArray();
        _verbCount = verbs.Length;
        _pointCount = points.Length;
        FillRule = fillRule;
    }

    /// <summary>
    /// Gets which points are inside where the shape overlaps itself.
    /// </summary>
    public FillRule FillRule { get; private set; }

    /// <summary>
    /// Gets the sum of the lengths of all the contours. A closed contour counts the line that closes it.
    /// </summary>
    public float Length => (float)Lines().Length;

    /// <summary>
    /// Gets the number that each <see cref="PathBuilder.BuildInto"/>, <see cref="CombineInto"/>, and <see cref="TransformInto"/> raises,
    /// so that what is computed from the shape is computed again only then.
    /// </summary>
    internal int Version { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the methods whose names end in <c>Into</c> may write the shape again.
    /// </summary>
    internal bool IsRewritable { get; }

    /// <summary>
    /// Gets the cells the shape is drawn with. Only a renderer, on the UI thread, uses them.
    /// </summary>
    internal PathCellSet CellSet => field ??= new PathCellSet();

    /// <summary>
    /// Gets the commands. Each contour starts with <see cref="PathVerb.Move"/>.
    /// </summary>
    internal ReadOnlySpan<PathVerb> Verbs => _verbs.AsSpan(0, _verbCount);

    /// <summary>
    /// Gets the points of the commands.
    /// </summary>
    internal ReadOnlySpan<Vector2> Points => _points.AsSpan(0, _pointCount);

    /// <summary>
    /// Makes a shape from SVG path data, the text of the <c>d</c> attribute of SVG's <c>path</c>.
    /// </summary>
    /// <param name="svgPathData">
    /// The commands <c>M L H V C S Q T A Z</c>, in capitals for absolute points and in small letters for relative ones, with numbers
    /// written with <c>.</c> in every culture. An empty text is an empty shape.
    /// </param>
    /// <param name="fillRule">Which points are inside where the shape overlaps itself.</param>
    /// <returns>The shape, which does not change.</returns>
    /// <exception cref="FormatException">The text is not path data; the message gives the position of the error.</exception>
    public static PathGeometry Parse(ReadOnlySpan<char> svgPathData, FillRule fillRule = FillRule.NonZero)
    {
        var builder = new PathBuilder();
        int error = SvgPathReader.Read(svgPathData, builder);
        if (error >= 0)
        {
            ThrowHelper.ThrowNotPathData(error);
        }

        return builder.Build(fillRule);
    }

    /// <summary>
    /// Makes a shape from SVG path data, as <see cref="Parse"/> does, and returns <see langword="false"/> where that throws.
    /// </summary>
    /// <param name="svgPathData">The path data.</param>
    /// <param name="fillRule">Which points are inside where the shape overlaps itself.</param>
    /// <param name="path">The shape, which does not change, or <see langword="null"/> when the text is not path data.</param>
    /// <returns>Whether the text is path data.</returns>
    public static bool TryParse(ReadOnlySpan<char> svgPathData, FillRule fillRule, [NotNullWhen(true)] out PathGeometry? path)
    {
        var builder = new PathBuilder();
        path = SvgPathReader.Read(svgPathData, builder) < 0 ? builder.Build(fillRule) : null;
        return path is not null;
    }

    /// <summary>
    /// Returns whether a point is inside the shape, by its <see cref="FillRule"/>, or on one of its edges. An open contour counts as
    /// closed by a straight line to its start.
    /// </summary>
    /// <param name="point">The point, in the coordinates of the shape.</param>
    /// <returns><see langword="true"/> when the point is inside; <see langword="false"/> for every point of an empty shape.</returns>
    public bool FillContains(Vector2 point) => Lines().FillContains(point, FillRule);

    /// <summary>
    /// Returns whether a point is inside a stroke along the shape: its width, its ends, its corners, and its dashes, but not the spaces
    /// between them. The paint does not matter.
    /// </summary>
    /// <param name="point">The point, in the coordinates of the shape.</param>
    /// <param name="stroke">The stroke. For a thin line that is easy to press, pass a wider one than is drawn.</param>
    /// <returns><see langword="true"/> when the point is inside.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width is negative or not a finite number, or the miter limit is less than 1 or not a finite number.
    /// </exception>
    /// <exception cref="ArgumentException">A length of the dashes is negative or not a finite number, or all are 0.</exception>
    public bool StrokeContains(Vector2 point, in Stroke stroke)
    {
        StrokeValues.Check(stroke, nameof(stroke));
        PathLines lines = Lines();
        return lines.IsNear(point, StrokeValues.Reach(stroke))
            && StrokeOutline<PathWinding>.Write(lines, Points, stroke, new PathWinding(point)).IsInside(FillRule.NonZero);
    }

    /// <summary>
    /// Finds the point at a distance along the shape, and the way the shape goes there. After the end of a contour comes the start of
    /// the next.
    /// </summary>
    /// <param name="distance">The distance from the start of the first contour, 0 to <see cref="Length"/>.</param>
    /// <param name="point">The point.</param>
    /// <param name="direction">
    /// The way the shape goes, of length 1; at a corner, the way of the line after it. For a shape of a single point, to the right.
    /// </param>
    /// <returns>
    /// <see langword="false"/> when the shape is empty, or the distance is less than 0, more than <see cref="Length"/>, or not a number.
    /// </returns>
    public bool TryGetPoint(float distance, out Vector2 point, out Vector2 direction)
    {
        PathLines lines = Lines();

        // Compared with the rounded length, so that Length itself is in the range.
        if (_pointCount == 0 || !(distance >= 0 && distance <= (float)lines.Length))
        {
            point = default;
            direction = default;
            return false;
        }

        if (!lines.TryFind(distance, out PathLine line, out double part))
        {
            point = _points[0];
            direction = Vector2.UnitX;
            return true;
        }

        direction = PathCurve.Normalize(line.To - line.From);
        if (line.Degree == 1)
        {
            point = Vector2.Lerp(line.From, line.To, (float)part);
            return true;
        }

        float t = float.Lerp(line.FromT, line.ToT, (float)part);
        ReadOnlySpan<Vector2> curve = _points.AsSpan(line.Start, line.Degree + 1);
        point = PathCurve.PointAt(curve, t);
        direction = PathCurve.DirectionAt(curve, t, direction);
        return true;
    }

    /// <summary>
    /// Makes one shape of the insides of this one and another one, each read by its own <see cref="FillRule"/>; a contour that is not
    /// closed counts as closed. The curves of the two stay curves. The contours of the result are closed and do not overlap, and holes go
    /// the other way around, so a stroke along the result draws its outline alone. Its rule is <see cref="FillRule.NonZero"/>.
    /// </summary>
    /// <param name="other">The other shape.</param>
    /// <param name="operation">What is kept: <see cref="PathOperation.Difference"/> keeps this shape without the other.</param>
    /// <returns>The shape, which does not change.</returns>
    /// <remarks>
    /// Which contour is the first, where one starts, and which way it goes are not promised. Shapes that do not change can be combined on
    /// several threads at once.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation"/> is not one of the operations.</exception>
    public PathGeometry Combine(PathGeometry other, PathOperation operation)
    {
        PathCombiner combiner = Combined(other, operation);
        return new PathGeometry(combiner.Verbs, combiner.Points, FillRule.NonZero);
    }

    /// <summary>
    /// Replaces the contents of a shape made with <see cref="PathGeometry()"/> with what <see cref="Combine"/> makes of this one and
    /// another. Once the arrays have grown, it allocates nothing.
    /// </summary>
    /// <param name="other">The other shape.</param>
    /// <param name="operation">What is kept: <see cref="PathOperation.Difference"/> keeps this shape without the other.</param>
    /// <param name="result">The shape to write, which may be one of the two. When an exception is thrown, it stays as it was.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operation"/> is not one of the operations.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="result"/> does not change: it was not made with the constructor.
    /// </exception>
    public void CombineInto(PathGeometry other, PathOperation operation, PathGeometry result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.IsRewritable)
        {
            ThrowHelper.ThrowPathDoesNotChange();
        }

        PathCombiner combiner = Combined(other, operation);
        result.Set(combiner.Verbs, combiner.Points, FillRule.NonZero);
    }

    /// <summary>
    /// Makes a shape of this one moved, turned, scaled, or skewed: its contours, its curves, and its <see cref="FillRule"/> stay, and its
    /// points move. A matrix that flattens the plane gives a flat shape.
    /// </summary>
    /// <param name="matrix">The transform. Turns and scales are about the origin of the shape's coordinates.</param>
    /// <returns>The shape, which does not change.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An element of <paramref name="matrix"/> is not a finite number, or it moves a point out of the range of <see cref="float"/>.
    /// </exception>
    public PathGeometry Transform(Matrix3x2 matrix)
    {
        CheckMoved(matrix);
        var result = new PathGeometry(Verbs, Points, FillRule);
        Move(result._points, matrix);
        return result;
    }

    /// <summary>
    /// Replaces the contents of a shape made with <see cref="PathGeometry()"/> with what <see cref="Transform"/> makes of this one. Once
    /// the arrays of <paramref name="result"/> have grown, it allocates nothing.
    /// </summary>
    /// <param name="matrix">The transform. Turns and scales are about the origin of the shape's coordinates.</param>
    /// <param name="result">The shape to write, which may be this one. When an exception is thrown, it stays as it was.</param>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="result"/> does not change: it was not made with the constructor.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An element of <paramref name="matrix"/> is not a finite number, or it moves a point out of the range of <see cref="float"/>.
    /// </exception>
    public void TransformInto(Matrix3x2 matrix, PathGeometry result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.IsRewritable)
        {
            ThrowHelper.ThrowPathDoesNotChange();
        }

        CheckMoved(matrix);
        result.Set(Verbs, Points, FillRule);
        Move(result._points.AsSpan(0, result._pointCount), matrix);
    }

    /// <summary>
    /// Returns the box around the shape's lines and curves.
    /// </summary>
    /// <param name="low">The top left.</param>
    /// <param name="high">The bottom right.</param>
    /// <returns><see langword="false"/> when the shape is empty.</returns>
    internal bool TryGetBounds(out Vector2 low, out Vector2 high)
    {
        PathLines lines = Lines();
        low = lines.Low;
        high = lines.High;
        return low.X <= high.X;
    }

    /// <summary>
    /// Replaces the contents of a shape made with the constructor, in the arrays of the last call when they are large enough.
    /// </summary>
    /// <param name="verbs">The commands, copied.</param>
    /// <param name="points">The points of the commands, copied.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <exception cref="InvalidOperationException">The shape does not change.</exception>
    internal void Set(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points, FillRule fillRule)
    {
        if (!IsRewritable)
        {
            ThrowHelper.ThrowPathDoesNotChange();
        }

        Copy(verbs, ref _verbs);
        Copy(points, ref _points);
        _verbCount = verbs.Length;
        _pointCount = points.Length;
        FillRule = fillRule;
        Version++;
    }

    /// <summary>
    /// Returns the lines the shape is cut into, cut again when the shape was written.
    /// </summary>
    /// <returns>The lines, valid until the shape is written again.</returns>
    /// <remarks>
    /// Two threads that both read a shape for the first time each cut it, and one result stays: the lines of a shape that does not
    /// change are not written after another thread can see them.
    /// </remarks>
    internal PathLines Lines()
    {
        PathLines? lines = Volatile.Read(ref _lines);
        if (lines is not null && lines.Version == Version)
        {
            return lines;
        }

        lines ??= new PathLines();
        lines.Set(Verbs, Points, Version);
        Volatile.Write(ref _lines, lines);
        return lines;
    }

    private PathCombiner Combined(PathGeometry other, PathOperation operation)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (operation > PathOperation.Xor)
        {
            ThrowHelper.ThrowNotAPathOperation(nameof(operation));
        }

        PathCombiner combiner = PathCombiner.Current;
        combiner.Combine(this, other, operation);
        return combiner;
    }

    private static void Move(Span<Vector2> points, in Matrix3x2 matrix)
    {
        foreach (ref Vector2 point in points)
        {
            point = Vector2.Transform(point, matrix);
        }
    }

    private void CheckMoved(in Matrix3x2 matrix)
    {
        // A shape without points is checked too: whether the call throws does not depend on the contents.
        bool isFinite = IsFinite(matrix.X) && IsFinite(matrix.Y) && IsFinite(matrix.Z);
        foreach (Vector2 point in Points)
        {
            isFinite &= IsFinite(Vector2.Transform(point, matrix));
        }

        if (!isFinite)
        {
            ThrowHelper.ThrowTransformNotFinite(nameof(matrix));
        }

        static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);
    }

    private static void Copy<T>(ReadOnlySpan<T> from, ref T[] to)
    {
        if (to.Length < from.Length)
        {
            to = new T[Math.Max(from.Length, to.Length * 2)];
        }

        from.CopyTo(to);
    }
}
