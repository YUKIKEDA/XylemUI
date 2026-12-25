using System.Numerics;

namespace XylemUI;

/// <summary>
/// Turns the lines of a path into the outline of its stroke: the width, the ends, the corners, and the dashes (design §5.0, "The API of
/// paths"). Its fill by <see cref="FillRule.NonZero"/> is the stroke.
/// </summary>
/// <typeparam name="TSink">What takes the edges.</typeparam>
/// <remarks>
/// Each line gives two edges, one on each side and in opposite directions, and each corner and end closes the gap between the edges next
/// to it. The edges so close whatever their order, and no list of either side is kept.
/// </remarks>
internal ref struct StrokeOutline<TSink>
    where TSink : struct, IEdgeSink
{
    // More dashes than this in one contour look as one line, and would take the time of a frame.
    private const int MaxDashes = 100_000;

    private readonly PathLines _lines;
    private readonly ReadOnlySpan<Vector2> _points;
    private readonly float _half;
    private readonly LineCap _cap;
    private readonly LineJoin _join;
    private readonly float _miterLimit;

    // The largest angle, in radians, that one edge of a round corner or end spans.
    private readonly float _roundStep;
    private TSink _sink;

    private StrokeOutline(PathLines lines, ReadOnlySpan<Vector2> points, in Stroke stroke, TSink sink, float scale)
    {
        _lines = lines;
        _points = points;
        _half = stroke.Width / 2;
        _cap = stroke.Cap;
        _join = stroke.Join;
        _miterLimit = stroke.MiterLimit;

        // As far from the round edge as a line may be from its curve; for lengths and hits, a path of a single point has no size to take
        // that from. The least step bounds the edges of a very wide stroke.
        float tolerance = scale > 0 ? PathLines.DrawnTolerance / scale : MathF.Max(lines.Tolerance, MathF.Min(0.01f, stroke.Width / 10_000));
        _roundStep = MathF.Max(MathF.Tau / 1024, 2 * MathF.Acos(MathF.Max(0.5f, 1 - (tolerance / _half))));
        _sink = sink;
    }

    /// <summary>
    /// Writes the outline of a stroke.
    /// </summary>
    /// <param name="lines">The lines of the path.</param>
    /// <param name="points">The points of the path.</param>
    /// <param name="stroke">The stroke, whose values <see cref="StrokeValues.Check"/> has accepted.</param>
    /// <param name="sink">What takes the edges.</param>
    /// <param name="scale">How many device pixels one logical pixel is, for a picture; 0 for lengths and hits.</param>
    /// <returns>The sink, with the edges.</returns>
    internal static TSink Write(PathLines lines, ReadOnlySpan<Vector2> points, in Stroke stroke, TSink sink, float scale = 0)
    {
        if (stroke.Width == 0)
        {
            return sink;
        }

        var outline = new StrokeOutline<TSink>(lines, points, stroke, sink, scale);
        Dash dash = stroke.Dash ?? default;
        scoped ReadOnlySpan<float> pair = [dash.On, dash.Off];
        scoped ReadOnlySpan<float> pattern = dash.Pattern is { } lengths ? lengths.Lengths : pair;

        foreach (ref readonly PathContour contour in lines.Contours)
        {
            if (contour.Count == 0)
            {
                outline.AddPoint(contour.Start);
            }
            else if (stroke.Dash is null)
            {
                outline.AddRun(contour, 0, outline.LengthOf(contour), isWhole: contour.IsClosed);
            }
            else
            {
                outline.AddDashes(contour, pattern, dash.Offset);
            }
        }

        return outline._sink;
    }

    // A quarter turn, from the way of a line to the side its first edge is on.
    private static Vector2 Turn(Vector2 direction) => new(-direction.Y, direction.X);

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    private readonly double OriginOf(in PathContour contour) => contour.First == 0 ? 0 : _lines.Items[contour.First - 1].End;

    private readonly double LengthOf(in PathContour contour) => _lines.Items[contour.First + contour.Count - 1].End - OriginOf(contour);

    // The pattern starts again with each contour. On a closed contour, a dash that is cut by its start goes on over it, with a corner.
    private void AddDashes(in PathContour contour, scoped ReadOnlySpan<float> pattern, float offset)
    {
        double length = LengthOf(contour);
        double period = 0;
        foreach (float part in pattern)
        {
            period += part;
        }

        if (length / period * (pattern.Length / 2) > MaxDashes)
        {
            AddRun(contour, 0, length, isWhole: contour.IsClosed);
            return;
        }

        double into = offset % period;
        into = into < 0 ? into + period : into;
        int index = 0;
        while (into > 0 && into >= pattern[index])
        {
            into -= pattern[index];
            index = index + 1 == pattern.Length ? 0 : index + 1;
        }

        double at = 0;
        double end = pattern[index] - into;
        double firstEnd = 0;
        bool isFirstLeft = contour.IsClosed && (index & 1) == 0;
        if (isFirstLeft)
        {
            if (end >= length)
            {
                AddRun(contour, 0, length, isWhole: true);
                return;
            }

            firstEnd = end;
            at = end;
            index++;
            end = at + pattern[index];
        }

        while (at < length)
        {
            if ((index & 1) == 0)
            {
                if (isFirstLeft && end >= length)
                {
                    AddRun(contour, at, length + firstEnd, isWhole: false);
                    return;
                }

                AddRun(contour, at, Math.Min(end, length), isWhole: false);
            }

            at = end;
            index = index + 1 == pattern.Length ? 0 : index + 1;
            end = at + pattern[index];
        }

        if (isFirstLeft)
        {
            AddRun(contour, 0, firstEnd, isWhole: false);
        }
    }

    // A part of a contour between two distances from its start, with an end at each; past the end of a closed contour it goes on at the
    // start. The whole of a closed contour has a corner at its start instead.
    private void AddRun(in PathContour contour, double from, double to, bool isWhole)
    {
        if (from == to && _cap == LineCap.Flat)
        {
            return;
        }

        ReadOnlySpan<PathLine> lines = _lines.Items.Slice(contour.First, contour.Count);
        double origin = OriginOf(contour);
        double length = LengthOf(contour);
        int index = Find(lines, origin + from);
        double lap = -origin;
        Vector2 firstDirection = default;
        Vector2 direction = default;
        for (bool isFirst = true, isLast = false; !isLast; isFirst = false)
        {
            ref readonly PathLine line = ref lines[index];
            double start = lap + (index == 0 ? origin : lines[index - 1].End);
            double end = lap + line.End;
            bool isLastLine = index == lines.Length - 1;
            isLast = isWhole ? isLastLine : to <= end || (isLastLine && !contour.IsClosed);
            float fromPart = isFirst ? (float)Math.Clamp((from - start) / (end - start), 0, 1) : 0;
            float toPart = isLast && !isWhole ? (float)Math.Clamp((to - start) / (end - start), 0, 1) : 1;
            bool isStraight = IsStraight(line, out Vector2 fromDirection, out Vector2 toDirection);
            Vector2 a = At(line, fromPart, isStraight, ref fromDirection);
            Vector2 b = At(line, toPart, isStraight, ref toDirection);
            if (!isFirst)
            {
                AddCorner(a, direction, fromDirection, isRound: line.Degree > 1 && index > 0 && lines[index - 1].Start == line.Start);
            }
            else if (isWhole)
            {
                firstDirection = fromDirection;
            }
            else
            {
                AddEnd(a, -fromDirection);
            }

            Vector2 aside = _half * Turn(fromDirection);
            Vector2 bside = _half * Turn(toDirection);
            _sink.Add(a + aside, b + bside);
            _sink.Add(b - bside, a - aside);
            direction = toDirection;
            if (isLast)
            {
                if (isWhole)
                {
                    AddCorner(b, direction, firstDirection, isRound: false);
                }
                else
                {
                    AddEnd(b, direction);
                }
            }

            index++;
            if (index == lines.Length)
            {
                index = 0;
                lap += length;
            }
        }
    }

    // The first line that ends after a distance, or the last line.
    private static int Find(ReadOnlySpan<PathLine> lines, double distance)
    {
        int low = 0;
        int high = lines.Length - 1;
        while (low < high)
        {
            int middle = (low + high) >>> 1;
            if (lines[middle].End > distance)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    // Whether the sides of a line run along it. Those of a part of a curve go between the curve's own sides at its two ends, so that
    // the sides bend as the curve does; but where the curve bends more tightly than half the width, the inner side would run back, and
    // the line is drawn as one with round corners.
    private readonly bool IsStraight(in PathLine line, out Vector2 fromDirection, out Vector2 toDirection)
    {
        Vector2 way = line.To - line.From;
        Vector2 along = PathCurve.Normalize(way);
        if (line.Degree > 1)
        {
            fromDirection = PathCurve.DirectionAt(_points.Slice(line.Start, line.Degree + 1), line.FromT, along);
            toDirection = PathCurve.DirectionAt(_points.Slice(line.Start, line.Degree + 1), line.ToT, along);
            Vector2 sides = _half * (Turn(toDirection) - Turn(fromDirection));
            if (Vector2.Dot(way + sides, along) > 0 && Vector2.Dot(way - sides, along) > 0)
            {
                return false;
            }
        }

        fromDirection = along;
        toDirection = along;
        return true;
    }

    // A point of a line, with the curve's direction there when the line is a part of one.
    private readonly Vector2 At(in PathLine line, float part, bool isStraight, ref Vector2 direction)
    {
        if (part == 0)
        {
            return line.From;
        }

        if (part == 1)
        {
            return line.To;
        }

        if (isStraight)
        {
            return Vector2.Lerp(line.From, line.To, part);
        }

        ReadOnlySpan<Vector2> curve = _points.Slice(line.Start, line.Degree + 1);
        float t = float.Lerp(line.FromT, line.ToT, part);
        direction = PathCurve.DirectionAt(curve, t, direction);
        return PathCurve.PointAt(curve, t);
    }

    // A contour with no length: its ends alone, to the right, as in SVG.
    private void AddPoint(Vector2 point)
    {
        if (_cap != LineCap.Flat)
        {
            AddEnd(point, Vector2.UnitX);
            AddEnd(point, -Vector2.UnitX);
        }
    }

    // From the first side of a line that comes from behind to its second side, around its end.
    private void AddEnd(Vector2 point, Vector2 direction)
    {
        Vector2 side = _half * Turn(direction);
        switch (_cap)
        {
            case LineCap.Round:
                AddRound(point, side, -side, MathF.PI);
                break;
            case LineCap.Square:
                Vector2 end = point + (_half * direction);
                _sink.Add(point + side, end + side);
                _sink.Add(end + side, end - side);
                _sink.Add(end - side, point - side);
                break;
            default:
                _sink.Add(point + side, point - side);
                break;
        }
    }

    private void AddCorner(Vector2 point, Vector2 before, Vector2 after, bool isRound)
    {
        if (before == after)
        {
            return;
        }

        Vector2 a = _half * Turn(before);
        Vector2 b = _half * Turn(after);
        float turn = Cross(before, after);
        float same = Vector2.Dot(before, after);
        if (same > 0 && MathF.Abs(turn) < 0.001f)
        {
            // Two curves that go on in one direction, but for rounding.
            _sink.Add(point + a, point + b);
            _sink.Add(point - b, point - a);
        }
        else if (turn > 0)
        {
            AddInner(point, a, b);
            AddOuter(point, -b, -a, same, isRound);
        }
        else
        {
            AddOuter(point, a, b, same, isRound);
            AddInner(point, -b, -a);
        }
    }

    // Through the corner itself, so that the edges there turn the same way as the lines' own.
    private void AddInner(Vector2 point, Vector2 from, Vector2 to)
    {
        _sink.Add(point + from, point);
        _sink.Add(point, point + to);
    }

    private void AddOuter(Vector2 point, Vector2 from, Vector2 to, float same, bool isRound)
    {
        if (isRound || _join == LineJoin.Round)
        {
            AddRound(point, from, to, MathF.Acos(Math.Clamp(same, -1, 1)));
        }
        else if (_join == LineJoin.Miter && same > -0.9999f && (1 + same) / 2 * _miterLimit * _miterLimit >= 1)
        {
            // The point is width / 2 / cos(turn / 2) from the corner, and the limit bounds 1 / cos(turn / 2).
            Vector2 tip = point + ((from + to) / (1 + same));
            _sink.Add(point + from, tip);
            _sink.Add(tip, point + to);
        }
        else
        {
            _sink.Add(point + from, point + to);
        }
    }

    // An arc around a point, against the quarter turn of Turn: past the end of a line, and around the outside of a corner.
    private void AddRound(Vector2 point, Vector2 from, Vector2 to, float angle)
    {
        int steps = Math.Max(1, (int)MathF.Ceiling(angle / _roundStep));
        Vector2 at = from;
        for (int step = 1; step <= steps; step++)
        {
            Vector2 next = to;
            if (step < steps)
            {
                (float sin, float cos) = MathF.SinCos(-angle * step / steps);
                next = new Vector2((cos * from.X) - (sin * from.Y), (sin * from.X) + (cos * from.Y));
            }

            _sink.Add(point + at, point + next);
            at = next;
        }
    }
}
