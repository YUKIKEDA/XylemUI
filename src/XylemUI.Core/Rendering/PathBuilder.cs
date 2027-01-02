using System.Numerics;

namespace XylemUI;

/// <summary>
/// Puts a <see cref="PathGeometry"/> together from lines and curves, in logical pixels (design §5.0, "The API of paths"). It can go on
/// after <see cref="Build"/>, and the shapes it made do not change. A builder that is reset and filled again each frame, with
/// <see cref="BuildInto"/>, allocates nothing once its arrays have grown.
/// </summary>
/// <remarks>
/// <see cref="MoveTo"/> starts a contour. After <see cref="Close"/>, a line or a curve starts a new contour at the point the closed one
/// started at. A command whose arguments are refused leaves the builder as it was.
/// </remarks>
public sealed class PathBuilder
{
    private PathVerb[] _verbs = [];
    private Vector2[] _points = [];
    private int _verbCount;
    private int _pointCount;
    private Vector2 _start;

    /// <summary>
    /// Gets the point the next line starts at.
    /// </summary>
    internal Vector2 Current { get; private set; }

    private bool IsContourOpen => _verbCount > 0 && _verbs[_verbCount - 1] != PathVerb.Close;

    /// <summary>
    /// Starts a contour at a point.
    /// </summary>
    /// <param name="x">The horizontal position.</param>
    /// <param name="y">The vertical position.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is not a finite number.</exception>
    public PathBuilder MoveTo(float x, float y)
    {
        ThrowIfNotFinite(x, nameof(x));
        ThrowIfNotFinite(y, nameof(y));
        Move(new Vector2(x, y));
        return this;
    }

    /// <summary>
    /// Adds a straight line from the current point.
    /// </summary>
    /// <param name="x">The horizontal position of the end.</param>
    /// <param name="y">The vertical position of the end.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is not a finite number.</exception>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public PathBuilder LineTo(float x, float y)
    {
        ThrowIfNotFinite(x, nameof(x));
        ThrowIfNotFinite(y, nameof(y));
        StartIfClosed();
        Line(new Vector2(x, y));
        return this;
    }

    /// <summary>
    /// Adds a quadratic curve from the current point.
    /// </summary>
    /// <param name="controlX">The horizontal position of the control point.</param>
    /// <param name="controlY">The vertical position of the control point.</param>
    /// <param name="x">The horizontal position of the end.</param>
    /// <param name="y">The vertical position of the end.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is not a finite number.</exception>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public PathBuilder QuadTo(float controlX, float controlY, float x, float y)
    {
        ThrowIfNotFinite(controlX, nameof(controlX));
        ThrowIfNotFinite(controlY, nameof(controlY));
        ThrowIfNotFinite(x, nameof(x));
        ThrowIfNotFinite(y, nameof(y));
        StartIfClosed();
        Span<Vector2> points = Add(PathVerb.Quad, 2);
        points[0] = new Vector2(controlX, controlY);
        points[1] = new Vector2(x, y);
        Current = points[1];
        return this;
    }

    /// <summary>
    /// Adds a cubic curve from the current point.
    /// </summary>
    /// <param name="control1X">The horizontal position of the first control point.</param>
    /// <param name="control1Y">The vertical position of the first control point.</param>
    /// <param name="control2X">The horizontal position of the second control point.</param>
    /// <param name="control2Y">The vertical position of the second control point.</param>
    /// <param name="x">The horizontal position of the end.</param>
    /// <param name="y">The vertical position of the end.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is not a finite number.</exception>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public PathBuilder CubicTo(float control1X, float control1Y, float control2X, float control2Y, float x, float y)
    {
        ThrowIfNotFinite(control1X, nameof(control1X));
        ThrowIfNotFinite(control1Y, nameof(control1Y));
        ThrowIfNotFinite(control2X, nameof(control2X));
        ThrowIfNotFinite(control2Y, nameof(control2Y));
        ThrowIfNotFinite(x, nameof(x));
        ThrowIfNotFinite(y, nameof(y));
        StartIfClosed();
        Cubic(new Vector2(control1X, control1Y), new Vector2(control2X, control2Y), new Vector2(x, y));
        return this;
    }

    /// <summary>
    /// Adds an arc of an ellipse from the current point to another, as SVG's <c>A</c>. Of the four arcs that fit, the two flags choose
    /// one.
    /// </summary>
    /// <param name="radiusX">
    /// The horizontal radius, before the rotation. With a radius of 0 the arc is a straight line; radii too small to reach the end are
    /// made larger, by the same factor, until they do. The sign does not matter. Radii so large that the shorter way does not differ
    /// from a straight line give that line.
    /// </param>
    /// <param name="radiusY">The vertical radius, before the rotation.</param>
    /// <param name="rotation">How far the ellipse is turned, in degrees clockwise.</param>
    /// <param name="largeArc">Whether the arc is the longer way, more than half the ellipse.</param>
    /// <param name="clockwise">Whether the arc runs clockwise.</param>
    /// <param name="x">The horizontal position of the end. An arc that ends where it starts adds nothing.</param>
    /// <param name="y">The vertical position of the end.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An argument is not a finite number, or the arc reaches past the largest finite coordinate. The builder is as it was.
    /// </exception>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public PathBuilder ArcTo(float radiusX, float radiusY, float rotation, bool largeArc, bool clockwise, float x, float y)
    {
        ThrowIfNotFinite(radiusX, nameof(radiusX));
        ThrowIfNotFinite(radiusY, nameof(radiusY));
        ThrowIfNotFinite(rotation, nameof(rotation));
        ThrowIfNotFinite(x, nameof(x));
        ThrowIfNotFinite(y, nameof(y));
        if (!TryArcTo(radiusX, radiusY, rotation, largeArc, clockwise, x, y))
        {
            ThrowHelper.ThrowArcTooLarge(nameof(radiusX));
        }

        return this;
    }

    /// <summary>
    /// Adds an arc as <see cref="ArcTo"/> does, of arguments that are finite numbers.
    /// </summary>
    /// <param name="radiusX">The horizontal radius.</param>
    /// <param name="radiusY">The vertical radius.</param>
    /// <param name="rotation">How far the ellipse is turned, in degrees clockwise.</param>
    /// <param name="largeArc">Whether the arc is the longer way.</param>
    /// <param name="clockwise">Whether the arc runs clockwise.</param>
    /// <param name="x">The horizontal position of the end.</param>
    /// <param name="y">The vertical position of the end.</param>
    /// <returns><see langword="false"/>, with nothing added, when the arc reaches past the largest finite coordinate.</returns>
    internal bool TryArcTo(float radiusX, float radiusY, float rotation, bool largeArc, bool clockwise, float x, float y)
    {
        if (_verbCount == 0)
        {
            ThrowHelper.ThrowNoContour();
        }

        // After a close, the current point is the start of the next contour, which begins only when the arc fits.
        var end = new Vector2(x, y);
        if (end == Current)
        {
            StartIfClosed();
            return true;
        }

        double rx = Math.Abs((double)radiusX);
        double ry = Math.Abs((double)radiusY);
        if (rx == 0 || ry == 0)
        {
            StartIfClosed();
            Line(end);
            return true;
        }

        // SVG 2, "Conversion from endpoint to center parameterization" (B.2.4) and "Correction of out-of-range radii" (B.2.5). The
        // halves are of the way from the end to the start, in the axes of the ellipse and in its radii.
        (double sin, double cos) = double.SinCosPi(rotation / 180.0);
        double halfX = ((double)Current.X - x) / 2;
        double halfY = ((double)Current.Y - y) / 2;
        double unitX = ((cos * halfX) + (sin * halfY)) / rx;
        double unitY = ((cos * halfY) - (sin * halfX)) / ry;
        double square = (unitX * unitX) + (unitY * unitY);
        double toCenter = 0;
        if (square < 1e-16 && !largeArc)
        {
            // The arc leaves the line by less than a hundred-millionth of its length, which a float does not hold, and the center is
            // too far away for the angles to tell the two ends apart.
            StartIfClosed();
            Line(end);
            return true;
        }

        if (square > 1)
        {
            double scale = Math.Sqrt(square);
            rx *= scale;
            ry *= scale;
            unitX /= scale;
            unitY /= scale;
        }
        else
        {
            toCenter = Math.Sqrt((1 - square) / square) * (largeArc == clockwise ? -1 : 1);
        }

        double centerX = toCenter * unitY;
        double centerY = -toCenter * unitX;
        double start = Math.Atan2(unitY - centerY, unitX - centerX);
        double sweep = Math.Atan2(-unitY - centerY, -unitX - centerX) - start;
        if (largeArc && Math.Abs(sweep) < 1e-7)
        {
            // The ends are too near each other for the radius to be told apart: the longer way is the whole ellipse.
            sweep = clockwise ? Math.Tau : -Math.Tau;
        }

        if (clockwise && sweep < 0)
        {
            sweep += Math.Tau;
        }
        else if (!clockwise && sweep > 0)
        {
            sweep -= Math.Tau;
        }

        double middleX = ((double)Current.X + x) / 2;
        double middleY = ((double)Current.Y + y) / 2;
        var ellipse = new ArcEllipse(
            middleX + (cos * centerX * rx) - (sin * centerY * ry),
            middleY + (sin * centerX * rx) + (cos * centerY * ry),
            cos * rx,
            sin * rx,
            -sin * ry,
            cos * ry
        );
        start /= Math.PI;
        sweep /= Math.PI;
        if (!ellipse.Fits(start, sweep))
        {
            return false;
        }

        StartIfClosed();
        Arc(ellipse, start, sweep, end);
        return true;
    }

    /// <summary>
    /// Adds an arc of an ellipse around a center. When a contour is open, a straight line joins its current point to the start of the
    /// arc; to leave them apart, call <see cref="MoveTo"/> first. Otherwise the arc starts a contour.
    /// </summary>
    /// <param name="centerX">The horizontal position of the center.</param>
    /// <param name="centerY">The vertical position of the center.</param>
    /// <param name="radiusX">The horizontal radius, 0 or more.</param>
    /// <param name="radiusY">The vertical radius, 0 or more.</param>
    /// <param name="startAngle">
    /// Where the arc starts, in degrees clockwise from the top. The angles are those of a circle, which the radii then stretch.
    /// </param>
    /// <param name="sweepAngle">
    /// How far the arc goes, in degrees: clockwise when more than 0, the other way when less. 360 or more either way is one full turn.
    /// </param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// An argument is not a finite number, a radius is less than 0, or the arc reaches past the largest finite coordinate. The builder is
    /// as it was.
    /// </exception>
    public PathBuilder ArcAround(float centerX, float centerY, float radiusX, float radiusY, float startAngle, float sweepAngle)
    {
        ThrowIfNotFinite(centerX, nameof(centerX));
        ThrowIfNotFinite(centerY, nameof(centerY));
        ThrowIfNotFinite(radiusX, nameof(radiusX));
        ThrowIfNotFinite(radiusY, nameof(radiusY));
        ArgumentOutOfRangeException.ThrowIfNegative(radiusX);
        ArgumentOutOfRangeException.ThrowIfNegative(radiusY);
        ThrowIfNotFinite(startAngle, nameof(startAngle));
        ThrowIfNotFinite(sweepAngle, nameof(sweepAngle));

        // 0 degrees is up; the ellipse's own angle 0 is to the right.
        var ellipse = new ArcEllipse(centerX, centerY, radiusX, 0, 0, radiusY);
        double start = (startAngle / 180.0) - 0.5;
        double sweep = Math.Clamp((double)sweepAngle, -360, 360) / 180;
        if (!ellipse.Fits(start, sweep))
        {
            ThrowHelper.ThrowArcTooLarge(nameof(radiusX));
        }

        Vector2 from = ellipse.At(start);
        if (!IsContourOpen)
        {
            Move(from);
            if (sweep == 0)
            {
                Line(from);
            }
        }
        else if (sweep == 0 || !IsSamePoint(Current, from, MathF.Max(radiusX, radiusY)))
        {
            Line(from);
        }

        if (sweep != 0)
        {
            Arc(ellipse, start, sweep, Math.Abs(sweep) == 2 ? from : ellipse.At(start + sweep));
        }

        return this;
    }

    /// <summary>
    /// Closes the contour with a straight line to its start. A stroke joins the two there instead of ending them. After a close,
    /// another does nothing.
    /// </summary>
    /// <returns>This builder.</returns>
    /// <exception cref="InvalidOperationException">No contour has been started.</exception>
    public PathBuilder Close()
    {
        if (_verbCount == 0)
        {
            ThrowHelper.ThrowNoContour();
        }

        if (IsContourOpen)
        {
            Add(PathVerb.Close, 0);
            Current = _start;
        }

        return this;
    }

    /// <summary>
    /// Makes a shape of the contours so far, which does not change.
    /// </summary>
    /// <param name="fillRule">Which points are inside where the shape overlaps itself.</param>
    /// <returns>The shape.</returns>
    public PathGeometry Build(FillRule fillRule = FillRule.NonZero)
    {
        (int verbs, int points) = Counts();
        return new PathGeometry(_verbs.AsSpan(0, verbs), _points.AsSpan(0, points), fillRule);
    }

    /// <summary>
    /// Replaces the contents of a shape made with <see cref="PathGeometry()"/> with the contours so far.
    /// </summary>
    /// <param name="path">The shape.</param>
    /// <param name="fillRule">Which points are inside where the shape overlaps itself.</param>
    /// <exception cref="InvalidOperationException">
    /// The shape does not change: <see cref="Build"/>, <see cref="PathGeometry.Parse"/>, <see cref="PathGeometry.Combine"/>, or
    /// <see cref="PathGeometry.Transform"/> made it.
    /// </exception>
    public void BuildInto(PathGeometry path, FillRule fillRule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        (int verbs, int points) = Counts();
        path.Set(_verbs.AsSpan(0, verbs), _points.AsSpan(0, points), fillRule);
    }

    /// <summary>
    /// Takes out all the contours, and keeps the arrays for the next ones.
    /// </summary>
    public void Reset()
    {
        _verbCount = 0;
        _pointCount = 0;
        _start = default;
        Current = default;
    }

    private static void ThrowIfNotFinite(float value, string parameterName)
    {
        if (!float.IsFinite(value))
        {
            ThrowHelper.ThrowNotFinite(parameterName);
        }
    }

    // An app that computed the start of an arc itself is off by rounding. A line that short has no direction of its own, and a
    // pointed join would draw a spike there.
    private static bool IsSamePoint(Vector2 a, Vector2 b, float radius)
    {
        Vector2 size = Vector2.Max(Vector2.Abs(a), Vector2.Abs(b));
        Vector2 apart = Vector2.Abs(a - b);
        return MathF.Max(apart.X, apart.Y) <= MathF.Max(radius, MathF.Max(size.X, size.Y)) * 1e-6f;
    }

    // SVG draws nothing for a point that no line follows, so a last MoveTo is not part of the shape.
    private (int Verbs, int Points) Counts() =>
        _verbCount > 0 && _verbs[_verbCount - 1] == PathVerb.Move ? (_verbCount - 1, _pointCount - 1) : (_verbCount, _pointCount);

    private void StartIfClosed()
    {
        if (_verbCount == 0)
        {
            ThrowHelper.ThrowNoContour();
        }

        if (!IsContourOpen)
        {
            Move(_start);
        }
    }

    private void Move(Vector2 point)
    {
        if (_verbCount > 0 && _verbs[_verbCount - 1] == PathVerb.Move)
        {
            _points[_pointCount - 1] = point;
        }
        else
        {
            Add(PathVerb.Move, 1)[0] = point;
        }

        _start = point;
        Current = point;
    }

    private void Line(Vector2 end)
    {
        Add(PathVerb.Line, 1)[0] = end;
        Current = end;
    }

    private void Cubic(Vector2 control1, Vector2 control2, Vector2 end)
    {
        Span<Vector2> points = Add(PathVerb.Cubic, 3);
        points[0] = control1;
        points[1] = control2;
        points[2] = end;
        Current = end;
    }

    // Cuts the arc into curves of 45 degrees or less, which stay within 4.3 millionths of the radius of it: 0.004 of a pixel for a
    // radius of 1,000. Curves of 90 degrees would be 0.27 of a pixel off.
    private void Arc(in ArcEllipse ellipse, double start, double sweep, Vector2 end)
    {
        int count = CurvesOf(sweep, out double step, out double handle);
        for (int i = 0; i < count; i++)
        {
            double from = start + (step * i);
            double to = start + (step * (i + 1));
            Cubic(ellipse.At(from, handle), ellipse.At(to, -handle), i == count - 1 ? end : ellipse.At(to));
        }
    }

    // The number of curves of an arc, the angle of each, and how far along the direction at its ends its control points are.
    private static int CurvesOf(double sweep, out double step, out double handle)
    {
        int count = Math.Max(1, (int)Math.Ceiling((Math.Abs(sweep) * 4) - 1e-9));
        step = sweep / count;
        handle = 4.0 / 3 * Math.Tan(step * Math.PI / 4);
        return count;
    }

    private Span<Vector2> Add(PathVerb verb, int points)
    {
        if (_verbCount == _verbs.Length)
        {
            Array.Resize(ref _verbs, Math.Max(16, _verbCount * 2));
        }

        if (_pointCount + points > _points.Length)
        {
            Array.Resize(ref _points, Math.Max(16, _points.Length * 2));
        }

        _verbs[_verbCount++] = verb;
        _pointCount += points;
        return _points.AsSpan(_pointCount - points, points);
    }

    // The center of an ellipse and its two radii as vectors. Angles are in half turns, from the first radius toward the second.
    private readonly struct ArcEllipse(double centerX, double centerY, double aX, double aY, double bX, double bY)
    {
        // The point at an angle, moved along the ellipse's direction there by a part of its derivative.
        public Vector2 At(double angle, double handle = 0)
        {
            (double sin, double cos) = double.SinCosPi(angle);
            double a = cos - (handle * sin);
            double b = sin + (handle * cos);
            return new Vector2((float)(centerX + (a * aX) + (b * bX)), (float)(centerY + (a * aY) + (b * bY)));
        }

        // Whether every point of an arc's curves is a finite float. The points are computed only for an ellipse near the limit.
        public bool Fits(double start, double sweep)
        {
            double size = 1.5 * (Math.Abs(aX) + Math.Abs(aY) + Math.Abs(bX) + Math.Abs(bY));
            if (size + Math.Max(Math.Abs(centerX), Math.Abs(centerY)) < float.MaxValue)
            {
                return true;
            }

            int count = CurvesOf(sweep, out double step, out double handle);
            for (int i = 0; i <= count; i++)
            {
                double angle = start + (step * i);
                bool isFinite = IsFinite(At(angle)) && (i == count || IsFinite(At(angle, handle))) && (i == 0 || IsFinite(At(angle, -handle)));
                if (!isFinite)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsFinite(Vector2 point) => float.IsFinite(point.X) && float.IsFinite(point.Y);
    }
}
