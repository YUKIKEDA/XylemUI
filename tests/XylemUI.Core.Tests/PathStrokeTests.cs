using System.Numerics;
using XylemUI.Testing;

namespace XylemUI.Tests;

// The strokes of design §5.0, "The API of paths": the width, the ends, the corners, and the dashes, read with
// PathGeometry.StrokeContains, which fills the same outline as the drawing.
public sealed class PathStrokeTests
{
    private static readonly Paint Black = new(Color.FromRgb(0));

    /// <summary>
    /// A stroke with round corners and ends holds the points within half its width of the line, and no others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 300 shapes from a fixed seed: one or two contours of 1 to 6 random lines and curves in a box of 100, closed or not, with a
    ///   width of 0.5 to 60, so that many curves bend more tightly than half the width.
    ///
    /// Steps:
    /// - For 60 random points of each, find the distance to the shape from 400 short lines along each line and curve, and compare it with the
    ///   hit. A point whose distance is within 0.05 of half the width is left out.
    ///
    /// Expected:
    /// - A point hits exactly when it is nearer than half the width.
    /// </remarks>
    [Fact]
    public void Round_RandomShapes_HoldWhatIsWithinHalfTheWidth()
    {
        var random = new Random(1736);
        float Any() => random.NextSingle() * 100;
        int inside = 0;
        for (int shape = 0; shape < 300; shape++)
        {
            var builder = new PathBuilder();
            for (int contour = random.Next(1, 3); contour > 0; contour--)
            {
                builder.MoveTo(Any(), Any());
                for (int command = random.Next(1, 7); command > 0; command--)
                {
                    _ = random.Next(3) switch
                    {
                        0 => builder.LineTo(Any(), Any()),
                        1 => builder.QuadTo(Any(), Any(), Any(), Any()),
                        _ => builder.CubicTo(Any(), Any(), Any(), Any(), Any(), Any()),
                    };
                }

                if (random.Next(2) == 0)
                {
                    builder.Close();
                }
            }

            PathGeometry path = builder.Build();
            List<(Vector2 From, Vector2 To)> along = LinesAlong(path);
            float width = 0.5f + (random.NextSingle() * random.NextSingle() * 60);
            var stroke = new Stroke(Black, width, LineCap.Round, null, LineJoin.Round);
            for (int i = 0; i < 60; i++)
            {
                var at = new Vector2((Any() * 1.4f) - 20, (Any() * 1.4f) - 20);
                float distance = along.Min(line => Distance(line.From, line.To, at));
                if (MathF.Abs(distance - (width / 2)) > 0.05f)
                {
                    bool isInside = distance < width / 2;
                    inside += isInside ? 1 : 0;
                    Assert.True(
                        isInside == path.StrokeContains(at, stroke),
                        $"Shape {shape}, width {width}, point {at}: the distance is {distance}."
                    );
                }
            }
        }

        Assert.InRange(inside, 1000, 17_000);
    }

    /// <summary>
    /// Each end reaches as far as its kind does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line from (10, 10) to (30, 10) with a width of 10. Cases: the kind of end, whether a point 4 past the end and in the middle
    ///   hits, and whether one 4 past it and 4 aside does.
    ///
    /// Steps:
    /// - Read those points at both ends, and one 6 past the end.
    ///
    /// Expected:
    /// - Flat holds neither, round holds the first, square both; none holds the last.
    /// </remarks>
    [Theory]
    [InlineData(LineCap.Flat, false, false)]
    [InlineData(LineCap.Round, true, false)]
    [InlineData(LineCap.Square, true, true)]
    public void Cap_PastTheEnds_ReachesAsItsKind(LineCap cap, bool holdsMiddle, bool holdsCorner)
    {
        PathGeometry line = PathGeometry.Parse("M10 10H30");
        var stroke = new Stroke(Black, 10, cap);
        Assert.True(line.StrokeContains(new Vector2(20, 14), stroke));
        Assert.False(line.StrokeContains(new Vector2(20, 16), stroke));
        foreach (float x in new[] { 6f, 34f })
        {
            Assert.Equal(holdsMiddle, line.StrokeContains(new Vector2(x, 10), stroke));
            Assert.Equal(holdsCorner, line.StrokeContains(new Vector2(x, 14), stroke));
            Assert.Equal(holdsCorner, line.StrokeContains(new Vector2(x, 6), stroke));
        }

        Assert.False(line.StrokeContains(new Vector2(36, 10), stroke));
    }

    /// <summary>
    /// A shape of a single point is drawn as its two ends, to the right, as in SVG.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line from (10, 10) to itself, and a closed contour of that point alone, with a width of 10.
    ///
    /// Steps:
    /// - Read a point 4 above it, and one 4 aside and 4 above.
    ///
    /// Expected:
    /// - Flat holds neither; round holds the first; square both.
    /// </remarks>
    [Theory]
    [InlineData("M10 10H10")]
    [InlineData("M10 10Z")]
    public void Cap_OfAPoint_IsADot(string text)
    {
        PathGeometry point = PathGeometry.Parse(text);
        var above = new Vector2(10, 6);
        var aside = new Vector2(14, 6);
        Assert.False(point.StrokeContains(above, new Stroke(Black, 10)));
        Assert.True(point.StrokeContains(above, new Stroke(Black, 10, LineCap.Round)));
        Assert.False(point.StrokeContains(aside, new Stroke(Black, 10, LineCap.Round)));
        Assert.True(point.StrokeContains(above, new Stroke(Black, 10, LineCap.Square)));
        Assert.True(point.StrokeContains(aside, new Stroke(Black, 10, LineCap.Square)));
    }

    /// <summary>
    /// A round end of a very wide stroke, and one of a very small shape, stay round.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases: a line and a width: 1 with 2,000,000, 0.001 with 0.002, and a point with 10.
    ///
    /// Steps:
    /// - Read points past the end at 45 degrees, 0.1 % inside and outside half the width.
    ///
    /// Expected:
    /// - The one inside hits, and the one outside does not.
    /// </remarks>
    [Theory]
    [InlineData(1, 2_000_000)]
    [InlineData(0.001f, 0.002f)]
    [InlineData(0, 10)]
    public void Cap_Round_IsRoundAtEverySize(float length, float width)
    {
        PathGeometry line = new PathBuilder().MoveTo(-length, 0).LineTo(0, 0).Build();
        var stroke = new Stroke(Black, width, LineCap.Round);
        Vector2 edge = Vector2.Normalize(Vector2.One) * width / 2;
        Assert.True(line.StrokeContains(edge * 0.999f, stroke));
        Assert.False(line.StrokeContains(edge * 1.001f, stroke));
    }

    /// <summary>
    /// Each corner has the outer edge of its kind.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A right angle at (50, 50), drawn in both directions, with a width of 20. Its outer corner is (60, 40): the point of the miter
    ///   is 14.1 from the corner of the line, the round edge 10, and the bevel 7.1. Cases: the kind, and how far it reaches.
    ///
    /// Steps:
    /// - Read points toward the outer corner, 0.1 inside and outside that distance.
    ///
    /// Expected:
    /// - The one inside hits, and the one outside does not.
    /// </remarks>
    [Theory]
    [InlineData(LineJoin.Miter, 14.142f)]
    [InlineData(LineJoin.Round, 10)]
    [InlineData(LineJoin.Bevel, 7.071f)]
    public void Join_AtARightAngle_ReachesAsItsKind(LineJoin join, float reach)
    {
        Vector2 outward = Vector2.Normalize(new Vector2(1, -1));
        foreach (string text in new[] { "M10 50H50V90", "M50 90V50H10" })
        {
            PathGeometry path = PathGeometry.Parse(text);
            var stroke = new Stroke(Black, 20, Join: join);
            Assert.True(path.StrokeContains(new Vector2(50, 50) + (outward * (reach - 0.1f)), stroke));
            Assert.False(path.StrokeContains(new Vector2(50, 50) + (outward * (reach + 0.1f)), stroke));
        }
    }

    /// <summary>
    /// A miter longer than the limit is cut off, and a line that turns back has no point at all.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A corner of 60 degrees, whose miter is twice the width, and a line that goes 40 and comes back; a width of 10.
    ///
    /// Steps:
    /// - Read a point 9 past the corner with limits of 2.01 and 1.99, and one 1 past the turning back with a limit of 1,000.
    ///
    /// Expected:
    /// - Only the first of the three hits.
    /// </remarks>
    [Fact]
    public void Join_PastTheMiterLimit_IsCut()
    {
        float height = 40 * MathF.Sin(MathF.PI / 3);
        PathGeometry corner = new PathBuilder().MoveTo(30, height + 20).LineTo(50, 20).LineTo(70, height + 20).Build();
        var tip = new Vector2(50, 11);
        Assert.True(corner.StrokeContains(tip, new Stroke(Black, 10, MiterLimit: 2.01f)));
        Assert.False(corner.StrokeContains(tip, new Stroke(Black, 10, MiterLimit: 1.99f)));

        PathGeometry back = PathGeometry.Parse("M10 10H50H20");
        Assert.False(back.StrokeContains(new Vector2(51, 10), new Stroke(Black, 10, MiterLimit: 1000)));
        Assert.True(back.StrokeContains(new Vector2(49, 14), new Stroke(Black, 10, MiterLimit: 1000)));
    }

    /// <summary>
    /// A closed contour has a corner at its start, and an open one that comes back to its start has two ends there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square of 40 from (10, 10), closed with <c>Z</c> or with a line, and a width of 10.
    ///
    /// Steps:
    /// - Read the point (6, 6), in the point of the corner at the start.
    ///
    /// Expected:
    /// - Only the closed one holds it. Neither holds the middle of the square.
    /// </remarks>
    [Fact]
    public void Close_JoinsTheStart()
    {
        var stroke = new Stroke(Black, 10);
        Assert.True(PathGeometry.Parse("M10 10H50V50H10Z").StrokeContains(new Vector2(6, 6), stroke));
        Assert.False(PathGeometry.Parse("M10 10H50V50H10V10").StrokeContains(new Vector2(6, 6), stroke));
        Assert.False(PathGeometry.Parse("M10 10H50V50H10Z").StrokeContains(new Vector2(30, 30), stroke));
    }

    /// <summary>
    /// The dashes lie where the pattern puts them, from the start of each contour.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two lines of 40 from x = 0, at y = 0 and y = 50, with a width of 2 and flat ends. Cases: the lengths, the offset, and for each
    ///   unit of the way whether it is drawn: an even pattern, one with an odd number of lengths, offsets above and below 0 and past
    ///   the period, and an offset that starts in a space.
    ///
    /// Steps:
    /// - Read the middle of each unit on both lines.
    ///
    /// Expected:
    /// - It is as the case says, on both lines.
    /// </remarks>
    [Theory]
    [InlineData(new float[] { 4, 4 }, 0, "1111000011110000111100001111000011110000")]
    [InlineData(new float[] { 5 }, 0, "1111100000111110000011111000001111100000")]
    [InlineData(new float[] { 6, 2, 1, 3 }, 0, "1111110010001111110010001111110010001111")]
    [InlineData(new float[] { 3, 2, 1 }, 0, "1110010001101110010001101110010001101110")]
    [InlineData(new float[] { 4, 4 }, 6, "0011110000111100001111000011110000111100")]
    [InlineData(new float[] { 4, 4 }, -2, "0011110000111100001111000011110000111100")]
    [InlineData(new float[] { 4, 4 }, 26, "1100001111000011110000111100001111000011")]
    [InlineData(new float[] { 100, 1 }, 0, "1111111111111111111111111111111111111111")]
    [InlineData(new float[] { 0, 5 }, 0, "0000000000000000000000000000000000000000")]
    public void Dash_Pattern_StartsWithEachContour(float[] lengths, float offset, string expected)
    {
        PathGeometry lines = PathGeometry.Parse("M0 0H40M0 50H40");
        var stroke = new Stroke(Black, 2, Dash: new Dash(new DashPattern(lengths), offset));
        foreach (float y in new[] { 0f, 50f })
        {
            string read = string.Concat(Enumerable.Range(0, 40).Select(x => lines.StrokeContains(new Vector2(x + 0.5f, y), stroke) ? '1' : '0'));
            Assert.Equal(expected, read);
        }
    }

    /// <summary>
    /// A dash has the stroke's ends, and a corner where it goes around one, also over the start of a closed contour.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square of 40 from (0, 0), closed, with a width of 10 and dashes of 20 with spaces of 20, moved by 10: they lie 10 to each side
    ///   of every corner. Also dashes of 0 with round ends every 20.
    ///
    /// Steps:
    /// - Read the points of the miters at the four corners, and points in the spaces; with round ends, a point 3 past a dash. For the
    ///   dashes of 0, read the middle of a side and a point between two dots.
    ///
    /// Expected:
    /// - The four corners are held and the spaces are not; the round end is held. The dots are discs of radius 5.
    /// </remarks>
    [Fact]
    public void Dash_AroundCorners_IsJoined()
    {
        PathGeometry square = PathGeometry.Parse("M0 0H40V40H0Z");
        var dashes = new Stroke(Black, 10, Dash: new Dash(20, 20, 10));
        foreach (Vector2 tip in new Vector2[] { new(-4, -4), new(44, -4), new(44, 44), new(-4, 44) })
        {
            Assert.True(square.StrokeContains(tip, dashes), $"The corner at {tip}.");
        }

        Assert.True(square.StrokeContains(new Vector2(9, 0), dashes));
        Assert.False(square.StrokeContains(new Vector2(12, 0), dashes));
        Assert.False(square.StrokeContains(new Vector2(0, 20), dashes));
        Assert.True(square.StrokeContains(new Vector2(13, 0), dashes with { Cap = LineCap.Round }));

        var dots = new Stroke(Black, 10, LineCap.Round, new Dash(0, 20));
        Assert.True(square.StrokeContains(new Vector2(20, 4), dots));
        Assert.True(square.StrokeContains(new Vector2(-3, -3), dots));
        Assert.False(square.StrokeContains(new Vector2(-4, -4), dots));
        Assert.False(square.StrokeContains(new Vector2(10, 0), dots));
    }

    /// <summary>
    /// The ends of a dash on a curve are square to the curve.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A circle of radius 50 around (0, 0) from its top, with a width of 40 and one dash of 60 degrees.
    ///
    /// Steps:
    /// - At radii of 32 and 68, read points 0.2 degrees inside and outside each end of the dash.
    ///
    /// Expected:
    /// - Those inside hit, and those outside do not.
    /// </remarks>
    [Fact]
    public void Dash_OnACurve_EndsSquareToIt()
    {
        PathGeometry circle = new PathBuilder().ArcAround(0, 0, 50, 50, 0, 360).Build();
        float length = 50 * MathF.PI / 3;
        var stroke = new Stroke(Black, 40, Dash: new Dash(length, 1000));
        foreach (float radius in new[] { 32f, 68f })
        {
            Vector2 At(float angle) => radius * new Vector2(float.SinPi(angle / 180), -float.CosPi(angle / 180));
            Assert.False(circle.StrokeContains(At(-0.2f), stroke));
            Assert.True(circle.StrokeContains(At(0.2f), stroke));
            Assert.True(circle.StrokeContains(At(59.8f), stroke));
            Assert.False(circle.StrokeContains(At(60.2f), stroke));
        }
    }

    /// <summary>
    /// Values that cannot be drawn are refused, and a width of 0 holds nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 10.
    ///
    /// Steps:
    /// - Pass a width that is negative or not a number, a miter limit below 1 or not a number, dashes that are negative, both 0, or not a
    ///   number, and an offset that is not a number; make patterns of nothing, of zeros, and with a negative length.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> for the first two and <see cref="ArgumentException"/> for the others.
    /// </remarks>
    [Fact]
    public void StrokeContains_WrongValues_Throws()
    {
        PathGeometry line = PathGeometry.Parse("M0 0H10");
        void Refuses<T>(Stroke stroke)
            where T : Exception => Assert.Throws<T>(() => line.StrokeContains(Vector2.Zero, stroke));
        foreach (float bad in new[] { -1, float.NaN, float.PositiveInfinity })
        {
            Refuses<ArgumentOutOfRangeException>(new Stroke(Black, bad));
            Refuses<ArgumentOutOfRangeException>(new Stroke(Black, 1, MiterLimit: bad));
            Refuses<ArgumentException>(new Stroke(Black, 1, Dash: new Dash(bad, 1)));
            Refuses<ArgumentException>(new Stroke(Black, 1, Dash: new Dash(1, bad)));
            Assert.Throws<ArgumentException>(() => new DashPattern(1, bad));
        }

        Refuses<ArgumentOutOfRangeException>(new Stroke(Black, 1, MiterLimit: 0.99f));
        Refuses<ArgumentException>(new Stroke(Black, 1, Dash: new Dash(0, 0)));
        Refuses<ArgumentException>(new Stroke(Black, 1, Dash: new Dash(1, 1, float.NaN)));
        Assert.Throws<ArgumentException>(() => new DashPattern());
        Assert.Throws<ArgumentException>(() => new DashPattern(0, 0));
        Assert.False(line.StrokeContains(new Vector2(5, 0), new Stroke(Black, 0, LineCap.Round)));
    }

    /// <summary>
    /// Patterns are equal by their lengths, and one of two lengths is the same as those two.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Compare patterns, and dashes made from them.
    ///
    /// Expected:
    /// - Equal lengths are equal, with an odd number repeated; other lengths are not.
    /// </remarks>
    [Fact]
    public void DashPattern_Equals_ByItsLengths()
    {
        Assert.Equal(new DashPattern(1, 2, 3), new DashPattern(1, 2, 3, 1, 2, 3));
        Assert.Equal(new DashPattern(1, 2, 3).GetHashCode(), new DashPattern(1, 2, 3).GetHashCode());
        Assert.NotEqual(new DashPattern(1, 2, 3, 4), new DashPattern(1, 2, 3, 5));
        Assert.Equal(new Dash(5, 5, 1), new Dash(new DashPattern(5), 1));
        Assert.NotEqual(new Dash(new DashPattern(1, 2, 3, 4)), new Dash(new DashPattern(1, 2, 3, 5)));
    }

    /// <summary>
    /// Reading a hit on a stroke allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed shape of lines and curves, with round corners and three dashes.
    ///
    /// Steps:
    /// - Read hits at 100 points.
    ///
    /// Expected:
    /// - No run allocates.
    /// </remarks>
    [Fact]
    public void StrokeContains_AllocatesNothing()
    {
        PathGeometry path = PathGeometry.Parse("M0 0Q50 80 100 0T200 0V100L0 100Z");
        var stroke = new Stroke(Black, 8, LineCap.Round, new Dash(new DashPattern(10, 4, 2)), LineJoin.Round);
        PerformanceAssert.DoesNotAllocate(100, run => path.StrokeContains(new Vector2(run * 2, 50), stroke));
    }

    private static float Distance(Vector2 from, Vector2 to, Vector2 point)
    {
        Vector2 way = to - from;
        float square = way.LengthSquared();
        float t = square == 0 ? 0 : Math.Clamp(Vector2.Dot(point - from, way) / square, 0, 1);
        return Vector2.Distance(from + (t * way), point);
    }

    // 400 short lines along each line and curve of a shape, by its own commands and not by the lines it is cut into.
    private static List<(Vector2 From, Vector2 To)> LinesAlong(PathGeometry path)
    {
        var along = new List<(Vector2 From, Vector2 To)>();
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        Vector2 start = default;
        foreach (PathVerb verb in path.Verbs)
        {
            Vector2 from = next == 0 ? default : points[next - 1];
            int count = verb switch
            {
                PathVerb.Close => 0,
                PathVerb.Quad => 2,
                PathVerb.Cubic => 3,
                _ => 1,
            };
            if (verb == PathVerb.Move)
            {
                start = points[next];
            }
            else
            {
                Vector2[] curve = [from, .. verb == PathVerb.Close ? [start] : points.Slice(next, count)];
                Vector2 before = from;
                for (int i = 1; i <= 400; i++)
                {
                    Vector2 at = On(curve, i / 400f);
                    along.Add((before, at));
                    before = at;
                }
            }

            next += count;
        }

        return along;
    }

    // De Casteljau's construction, for a curve of any number of points.
    private static Vector2 On(Vector2[] curve, float t)
    {
        Vector2[] left = [.. curve];
        for (int count = left.Length - 1; count > 0; count--)
        {
            for (int i = 0; i < count; i++)
            {
                left[i] = Vector2.Lerp(left[i], left[i + 1], t);
            }
        }

        return left[0];
    }
}
