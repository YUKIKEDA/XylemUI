using System.Globalization;
using System.Numerics;
using XylemUI.Testing;

namespace XylemUI.Tests;

// The shapes of design §5.0, "The API of paths": building, contours, arcs, SVG path data, fills, lengths, and points along a shape.
// Drawing them is the renderer's tests.
public sealed class PathGeometryTests
{
    // A star drawn in one line: the middle is turned around twice.
    private const string Star = "M50 0 L79.4 90.5 L2.4 34.5 L97.6 34.5 L20.6 90.5 Z";

    /// <summary>
    /// A shape that <c>Build</c> made stays the same when its builder goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A builder with a closed square of 10.
    ///
    /// Steps:
    /// - Build a shape, add a square further right to the builder, and build another; then reset the builder and add a line.
    ///
    /// Expected:
    /// - The first shape keeps its length of 40 and holds no point of the second square; the second has both squares.
    /// </remarks>
    [Fact]
    public void Build_ThenMoreCommands_LeavesTheShape()
    {
        PathBuilder builder = AddSquare(new PathBuilder(), 0, 0, 10);
        PathGeometry first = builder.Build();
        PathGeometry second = AddSquare(builder, 20, 0, 10).Build();
        builder.Reset();
        builder.MoveTo(0, 0).LineTo(1, 0);

        Assert.Equal(40, first.Length);
        Assert.True(first.FillContains(new Vector2(5, 5)));
        Assert.False(first.FillContains(new Vector2(25, 5)));
        Assert.Equal(80, second.Length);
        Assert.True(second.FillContains(new Vector2(25, 5)));
    }

    /// <summary>
    /// A shape made with the constructor takes new contents, and all that was computed from the old ones is computed again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A new shape, which is empty.
    ///
    /// Steps:
    /// - Give it a square of 10 and read its length, a hit, and a point; then give it a square of 4 elsewhere, with the other fill
    ///   rule, and read them again; then give it nothing.
    ///
    /// Expected:
    /// - Each time the values are those of the latest contents, and the version is higher.
    /// </remarks>
    [Fact]
    public void BuildInto_Again_ReplacesTheContents()
    {
        var path = new PathGeometry();
        var builder = new PathBuilder();
        Assert.Equal(0, path.Length);
        int version = path.Version;

        AddSquare(builder, 0, 0, 10).BuildInto(path);
        Assert.Equal(40, path.Length);
        Assert.True(path.FillContains(new Vector2(5, 5)));
        Assert.True(path.TryGetPoint(10, out Vector2 point, out _));
        Assert.Equal(new Vector2(10, 0), point);
        Assert.True(path.Version > version);
        version = path.Version;

        builder.Reset();
        AddSquare(builder, 100, 0, 4).BuildInto(path, FillRule.EvenOdd);
        Assert.Equal(16, path.Length);
        Assert.Equal(FillRule.EvenOdd, path.FillRule);
        Assert.False(path.FillContains(new Vector2(5, 5)));
        Assert.True(path.FillContains(new Vector2(102, 2)));
        Assert.True(path.TryGetPoint(4, out point, out _));
        Assert.Equal(new Vector2(104, 0), point);
        Assert.True(path.Version > version);

        builder.Reset();
        builder.BuildInto(path);
        Assert.Equal(0, path.Length);
        Assert.False(path.FillContains(new Vector2(102, 2)));
    }

    /// <summary>
    /// A shape that does not change refuses to be written, and stays as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases: a square from <c>Build</c>, and the same from <c>Parse</c>.
    ///
    /// Steps:
    /// - Write a smaller square into it.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>; the length, the fill rule, and the version are the old ones.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BuildInto_AShapeThatDoesNotChange_Throws(bool isParsed)
    {
        PathGeometry path = isParsed ? PathGeometry.Parse("M0 0H10V10H0Z") : AddSquare(new PathBuilder(), 0, 0, 10).Build();
        PathBuilder builder = AddSquare(new PathBuilder(), 0, 0, 4);

        Assert.Throws<InvalidOperationException>(() => builder.BuildInto(path, FillRule.EvenOdd));

        Assert.Equal(40, path.Length);
        Assert.Equal(FillRule.NonZero, path.FillRule);
        Assert.Equal(0, path.Version);
    }

    /// <summary>
    /// A shape written again each frame allocates nothing once the arrays have grown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A builder, a shape made with the constructor, and a wave of 100 curves and an arc whose height changes from run to run.
    ///
    /// Steps:
    /// - In each run, reset the builder, add the wave, build it into the shape, and read its length, a hit, and a point.
    ///
    /// Expected:
    /// - No run allocates, and the length changes with the wave.
    /// </remarks>
    [Fact]
    public void BuildInto_EachFrame_AllocatesNothing()
    {
        var builder = new PathBuilder();
        var path = new PathGeometry();
        var lengths = new float[2];

        PerformanceAssert.DoesNotAllocate(100, run =>
        {
            float height = 10 + (run & 1);
            builder.Reset();
            builder.MoveTo(0, 0);
            for (int i = 0; i < 100; i++)
            {
                builder.QuadTo((i * 10) + 5, (i & 1) == 0 ? height : -height, (i + 1) * 10, 0);
            }

            builder.ArcAround(1000, 50, 50, 50, 0, 180).Close();
            builder.BuildInto(path);
            lengths[run & 1] = path.Length;
            path.FillContains(new Vector2(500, 20));
            path.TryGetPoint(500, out _, out _);
        });

        Assert.True(lengths[1] > lengths[0]);
    }

    /// <summary>
    /// A fill closes an open contour, and the length does not; <c>Close</c> adds its line to the length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two sides of a triangle, of 30 and 40, with and without <c>Close</c>.
    ///
    /// Steps:
    /// - Read whether a point inside the triangle hits, and the length.
    ///
    /// Expected:
    /// - The point is inside both; the lengths are 70 and 120.
    /// </remarks>
    [Fact]
    public void OpenContour_IsClosedForTheFillOnly()
    {
        PathGeometry open = new PathBuilder().MoveTo(0, 0).LineTo(30, 0).LineTo(30, 40).Build();
        PathGeometry closed = new PathBuilder().MoveTo(0, 0).LineTo(30, 0).LineTo(30, 40).Close().Build();

        Assert.True(open.FillContains(new Vector2(25, 10)));
        Assert.False(open.FillContains(new Vector2(5, 30)));
        Assert.Equal(70, open.Length);
        Assert.True(closed.FillContains(new Vector2(25, 10)));
        Assert.Equal(120, closed.Length);
    }

    /// <summary>
    /// A line after <c>Close</c> starts a contour at the start of the closed one, as in SVG.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed square from (10, 10), then a line to (10, 0).
    ///
    /// Steps:
    /// - Read the commands and the end of the shape.
    ///
    /// Expected:
    /// - A second contour starts at (10, 10), and the shape ends at (10, 0) after the square's 40 and the line's 10.
    /// </remarks>
    [Fact]
    public void LineTo_AfterClose_StartsWhereTheContourStarted()
    {
        PathGeometry path = AddSquare(new PathBuilder(), 10, 10, 10).LineTo(10, 0).Build();

        Assert.Equal(
            [PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close, PathVerb.Move, PathVerb.Line],
            path.Verbs.ToArray()
        );
        Assert.Equal(50, path.Length);
        Assert.True(path.TryGetPoint(50, out Vector2 end, out Vector2 direction));
        Assert.Equal(new Vector2(10, 0), end);
        Assert.Equal(-Vector2.UnitY, direction);
    }

    /// <summary>
    /// A command that continues a contour throws when there is none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases: a new builder, and one that was reset after a contour. Each command but <c>MoveTo</c> and <c>ArcAround</c>.
    ///
    /// Steps:
    /// - Call the command.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/>, and the builder makes an empty shape.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Command_BeforeMoveTo_Throws(bool isReset)
    {
        var builder = new PathBuilder();
        if (isReset)
        {
            AddSquare(builder, 0, 0, 10);
            builder.Reset();
        }

        Assert.Throws<InvalidOperationException>(() => builder.LineTo(1, 1));
        Assert.Throws<InvalidOperationException>(() => builder.QuadTo(1, 1, 2, 2));
        Assert.Throws<InvalidOperationException>(() => builder.CubicTo(1, 1, 2, 2, 3, 3));
        Assert.Throws<InvalidOperationException>(() => builder.ArcTo(1, 1, 0, false, true, 3, 3));
        Assert.Throws<InvalidOperationException>(builder.Close);
        Assert.True(builder.Build().Verbs.IsEmpty);
    }

    /// <summary>
    /// A number that is NaN or infinite, and a negative radius of an arc around a center, are refused where they are given.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A builder with one line. Cases: NaN and both infinities.
    ///
    /// Steps:
    /// - Pass the value as each argument of each command in turn.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/>, and the builder still makes the one line.
    /// </remarks>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Command_NotAFiniteNumber_ThrowsAndChangesNothing(float bad)
    {
        PathBuilder builder = new PathBuilder().MoveTo(0, 0).LineTo(10, 0);
        for (int i = 0; i < 6; i++)
        {
            float At(int index) => index == i ? bad : index + 1;
            if (i < 2)
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => builder.MoveTo(At(0), At(1)));
                Assert.Throws<ArgumentOutOfRangeException>(() => builder.LineTo(At(0), At(1)));
            }

            if (i < 4)
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => builder.QuadTo(At(0), At(1), At(2), At(3)));
            }

            if (i < 5)
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcTo(At(0), At(1), At(2), false, true, At(3), At(4)));
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => builder.CubicTo(At(0), At(1), At(2), At(3), At(4), At(5)));
            Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcAround(At(0), At(1), At(2), At(3), At(4), At(5)));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcAround(0, 0, -1, 1, 0, 90));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcAround(0, 0, 1, -1, 0, 90));

        PathGeometry path = builder.Build();
        Assert.Equal([PathVerb.Move, PathVerb.Line], path.Verbs.ToArray());
        Assert.Equal(10, path.Length);
    }

    /// <summary>
    /// An empty shape has no length, no point, and hits nothing; so has one of <c>MoveTo</c> alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases: a new shape, one built from nothing, one from an empty text, and one from a <c>MoveTo</c>.
    ///
    /// Steps:
    /// - Read its length, whether its only point hits, and the point at 0.
    ///
    /// Expected:
    /// - 0, <see langword="false"/>, and <see langword="false"/>.
    /// </remarks>
    [Fact]
    public void EmptyShape_HasNothing()
    {
        PathGeometry[] paths = [new(), new PathBuilder().Build(), PathGeometry.Parse(" "), new PathBuilder().MoveTo(0, 0).Build()];
        foreach (PathGeometry path in paths)
        {
            Assert.Equal(0, path.Length);
            Assert.False(path.FillContains(Vector2.Zero));
            Assert.False(path.TryGetPoint(0, out _, out _));
        }
    }

    /// <summary>
    /// The four arcs between two points are the ones SVG's flags name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An arc of radius 10 from (0, 0) to (10, 10); the two circles through them have their centers at (10, 0) and (0, 10). Cases:
    ///   each pair of flags, the center, and the sweep in quarters of the circle.
    ///
    /// Steps:
    /// - Read the length and 21 points along the arc.
    ///
    /// Expected:
    /// - The length is that of the quarters, every point is 10 from the center, and the end is exactly (10, 10).
    /// </remarks>
    [Theory]
    [InlineData(false, true, 0, 10, 1)]
    [InlineData(false, false, 10, 0, 1)]
    [InlineData(true, true, 10, 0, 3)]
    [InlineData(true, false, 0, 10, 3)]
    public void ArcTo_Flags_ChooseTheArc(bool isLarge, bool isClockwise, float centerX, float centerY, int quarters)
    {
        PathGeometry path = new PathBuilder().MoveTo(0, 0).ArcTo(10, 10, 0, isLarge, isClockwise, 10, 10).Build();

        Assert.Equal(quarters * 5 * MathF.PI, path.Length, 0.01f);
        AssertOnEllipse(path, new Vector2(centerX, centerY), 10, 10, 0);
        Assert.Equal(new Vector2(10, 10), path.Points[^1]);
    }

    /// <summary>
    /// An arc of a turned ellipse lies on that ellipse.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An ellipse of 40 by 20 around (100, 50), turned by 30 degrees clockwise, and two of its points: at its own angles −60 and 70
    ///   degrees. Cases: the short way, clockwise, and the long way back.
    ///
    /// Steps:
    /// - Draw the arc between the points with <c>ArcTo</c>, and read 21 points along it.
    ///
    /// Expected:
    /// - Every point is on the ellipse, to 0.001 of its radii.
    /// </remarks>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ArcTo_TurnedEllipse_LiesOnIt(bool isLarge, bool isClockwise)
    {
        var center = new Vector2(100, 50);
        Vector2 from = OnEllipse(center, 40, 20, 30, -60);
        Vector2 to = OnEllipse(center, 40, 20, 30, 70);

        PathGeometry path = new PathBuilder().MoveTo(from.X, from.Y).ArcTo(40, 20, 30, isLarge, isClockwise, to.X, to.Y).Build();

        AssertOnEllipse(path, center, 40, 20, 30);
    }

    /// <summary>
    /// The edges of SVG's arc: no radius is a line, radii that do not reach are made larger, and an arc to its start is nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A start at (0, 0) and an end at (20, 0).
    ///
    /// Steps:
    /// - Draw an arc with a radius of 0; one with radii of 5, which reach only 10; one with radii of −10; and one whose end is its start.
    ///
    /// Expected:
    /// - The first is a line of 20. The second and the third are a half circle of radius 10 over the top: its middle is (10, −10). The
    ///   last adds no command.
    /// </remarks>
    [Fact]
    public void ArcTo_RadiusTooSmallOrZero_FollowsSvg()
    {
        PathGeometry line = new PathBuilder().MoveTo(0, 0).ArcTo(0, 5, 0, false, true, 20, 0).Build();
        PathGeometry small = new PathBuilder().MoveTo(0, 0).ArcTo(5, 5, 0, false, true, 20, 0).Build();
        PathGeometry negative = new PathBuilder().MoveTo(0, 0).ArcTo(-10, -10, 0, false, true, 20, 0).Build();
        PathGeometry nothing = new PathBuilder().MoveTo(3, 4).ArcTo(5, 5, 0, true, true, 3, 4).LineTo(3, 5).Build();

        Assert.Equal([PathVerb.Move, PathVerb.Line], line.Verbs.ToArray());
        Assert.Equal(20, line.Length);
        foreach (PathGeometry half in new[] { small, negative })
        {
            AssertOnEllipse(half, new Vector2(10, 0), 10, 10, 0);
            Assert.True(half.TryGetPoint(half.Length / 2, out Vector2 middle, out Vector2 direction));
            AssertNear(new Vector2(10, -10), middle, 0.001f);
            AssertNear(Vector2.UnitX, direction, 0.001f);
        }

        Assert.Equal([PathVerb.Move, PathVerb.Line], nothing.Verbs.ToArray());
    }

    /// <summary>
    /// An arc around a center starts at its angle, 0 being the top, and goes clockwise for a sweep above 0, for at most one turn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A radius of 10 by 20 around (50, 50), with no contour open. Cases: a start angle, a sweep, and the start, the end, and the
    ///   direction at the start they give.
    ///
    /// Steps:
    /// - Draw the arc and read its ends and its direction.
    ///
    /// Expected:
    /// - They are those of the case, every point is on the ellipse, and an arc of a full turn or more ends exactly at its start.
    ///   A shorter one has the length and the points of the same arc drawn with <c>ArcTo</c>.
    /// </remarks>
    [Theory]
    [InlineData(0, 90, 50, 30, 60, 50, 1, 0)]
    [InlineData(0, -90, 50, 30, 40, 50, -1, 0)]
    [InlineData(90, 180, 60, 50, 40, 50, 0, 1)]
    [InlineData(-90, 90, 40, 50, 50, 30, 0, -1)]
    [InlineData(450, 90, 60, 50, 50, 70, 0, 1)]
    [InlineData(0, 360, 50, 30, 50, 30, 1, 0)]
    [InlineData(0, 1000, 50, 30, 50, 30, 1, 0)]
    [InlineData(180, -400, 50, 70, 50, 70, 1, 0)]
    public void ArcAround_AnglesAndSweep_ChooseTheArc(
        float startAngle,
        float sweepAngle,
        float fromX,
        float fromY,
        float toX,
        float toY,
        float directionX,
        float directionY
    )
    {
        PathGeometry path = new PathBuilder().ArcAround(50, 50, 10, 20, startAngle, sweepAngle).Build();

        AssertNear(new Vector2(fromX, fromY), path.Points[0], 0.00001f);
        AssertNear(new Vector2(toX, toY), path.Points[^1], 0.00001f);
        Assert.True(path.TryGetPoint(0, out _, out Vector2 direction));
        AssertNear(new Vector2(directionX, directionY), direction, 0.00001f);
        AssertOnEllipse(path, new Vector2(50, 50), 10, 20, 0);
        if (MathF.Abs(sweepAngle) >= 360)
        {
            Assert.Equal(path.Points[0], path.Points[^1]);
            Assert.Equal(96.88f, path.Length, 0.05f);
            return;
        }

        PathGeometry same = new PathBuilder().MoveTo(fromX, fromY).ArcTo(10, 20, 0, largeArc: false, clockwise: sweepAngle > 0, toX, toY).Build();
        Assert.Equal(same.Length, path.Length, 0.001f);
        for (int i = 1; i < 10; i++)
        {
            Assert.True(same.TryGetPoint(same.Length * i / 10, out Vector2 expected, out _));
            Assert.True(path.TryGetPoint(path.Length * i / 10, out Vector2 actual, out _));
            AssertNear(expected, actual, 0.001f);
        }
    }

    /// <summary>
    /// An arc around a center joins an open contour with a line, and starts a contour when none is open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A quarter of radius 10 around (0, 0) from its top, (0, −10), to its right, (10, 0).
    ///
    /// Steps:
    /// - Draw it after a move to the center and close it; after a line that ends at its start; after one that ends a rounding error
    ///   from it; and after a closed contour.
    ///
    /// Expected:
    /// - The first is a sector: a line, the arc's two curves, and the close. The second and the third have no line between. The last
    ///   starts a second contour at the arc.
    /// </remarks>
    [Fact]
    public void ArcAround_AfterOtherCommands_JoinsAnOpenContour()
    {
        PathGeometry sector = new PathBuilder().MoveTo(0, 0).ArcAround(0, 0, 10, 10, 0, 90).Close().Build();
        PathGeometry joined = new PathBuilder().MoveTo(-10, -10).LineTo(0, -10).ArcAround(0, 0, 10, 10, 0, 90).Build();
        PathGeometry rounded = new PathBuilder().MoveTo(-10, -10).LineTo(0.000001f, -10.000001f).ArcAround(0, 0, 10, 10, 0, 90).Build();
        PathGeometry apart = AddSquare(new PathBuilder(), 20, 20, 5).ArcAround(0, 0, 10, 10, 0, 90).Build();

        Assert.Equal([PathVerb.Move, PathVerb.Line, PathVerb.Cubic, PathVerb.Cubic, PathVerb.Close], sector.Verbs.ToArray());
        Assert.True(sector.FillContains(new Vector2(6, -6)));
        Assert.False(sector.FillContains(new Vector2(8, -8)));
        Assert.False(sector.FillContains(new Vector2(-1, -1)));
        Assert.Equal([PathVerb.Move, PathVerb.Line, PathVerb.Cubic, PathVerb.Cubic], joined.Verbs.ToArray());
        Assert.Equal([PathVerb.Move, PathVerb.Line, PathVerb.Cubic, PathVerb.Cubic], rounded.Verbs.ToArray());
        Assert.Equal([PathVerb.Close, PathVerb.Move, PathVerb.Cubic, PathVerb.Cubic], apart.Verbs[^4..].ToArray());
        Assert.Equal(new Vector2(0, -10), apart.Points[^7]);
    }

    /// <summary>
    /// An arc around a center with a radius of 0 is flat, and one that sweeps nothing is a point.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Arcs around (5, 5).
    ///
    /// Steps:
    /// - Draw a half turn with radii of 0 by 10, a full turn with both radii 0, and a sweep of 0 with radii of 10.
    ///
    /// Expected:
    /// - The first runs the 20 from the top to the bottom. The others have no length, and are still a shape with a point: the center,
    ///   and the top of the circle; the direction there is to the right.
    /// </remarks>
    [Fact]
    public void ArcAround_NoRadiusOrNoSweep_IsALineOrAPoint()
    {
        PathGeometry flat = new PathBuilder().ArcAround(5, 5, 0, 10, 0, 180).Build();
        PathGeometry center = new PathBuilder().ArcAround(5, 5, 0, 0, 0, 360).Build();
        PathGeometry top = new PathBuilder().ArcAround(5, 5, 10, 10, 0, 0).Build();

        Assert.Equal(20, flat.Length, 0.001f);
        Assert.True(center.TryGetPoint(0, out Vector2 point, out Vector2 direction));
        Assert.Equal((new Vector2(5, 5), Vector2.UnitX, 0f), (point, direction, center.Length));
        Assert.True(top.TryGetPoint(0, out point, out direction));
        Assert.Equal((new Vector2(5, -5), Vector2.UnitX, 0f), (point, direction, top.Length));
    }

    /// <summary>
    /// Path data gives the same commands as the builder.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases: a text for each letter in both cases, for the points a command repeats, for S and T after a curve of their kind and
    ///   after another command, for a move whose later points are lines, for a line after a close, and for the ways of writing numbers:
    ///   no space before a sign or a second point, exponents, flags written together, commas, and line breaks. For each, the same shape
    ///   in capitals and spaces.
    ///
    /// Steps:
    /// - Parse both, in a culture that writes numbers with a comma.
    ///
    /// Expected:
    /// - The commands and the points are equal.
    /// </remarks>
    [Theory]
    [InlineData("m1 2l3 4", "M 1 2 L 4 6")]
    [InlineData("M1 2h3v4H5V6", "M 1 2 L 4 2 L 4 6 L 5 6 L 5 6")]
    [InlineData("M1 2 3 4 5 6", "M 1 2 L 3 4 L 5 6")]
    [InlineData("m1 2 3 4 5 6", "M 1 2 L 4 6 L 9 12")]
    [InlineData("M1 1l1 0zl0 1", "M 1 1 L 2 1 Z M 1 1 L 1 2")]
    [InlineData("M1 1l1 0zm2 2l1 0", "M 1 1 L 2 1 Z M 3 3 L 4 3")]
    [InlineData("M1 1c1 2 3 4 5 6", "M 1 1 C 2 3 4 5 6 7")]
    [InlineData("M0 0C1 2 3 4 5 6S7 8 9 9", "M 0 0 C 1 2 3 4 5 6 C 7 8 7 8 9 9")]
    [InlineData("M1 0c1 2 3 4 5 6s7 8 9 9", "M 1 0 C 2 2 4 4 6 6 C 8 8 13 14 15 15")]
    [InlineData("M1 2S3 4 5 6", "M 1 2 C 1 2 3 4 5 6")]
    [InlineData("M0 0Q1 2 3 4T5 6 7 8", "M 0 0 Q 1 2 3 4 Q 5 6 5 6 Q 5 6 7 8")]
    [InlineData("M1 1q1 2 3 4t5 6", "M 1 1 Q 2 3 4 5 Q 6 7 9 11")]
    [InlineData("M0 0C1 2 3 4 5 6T7 8", "M 0 0 C 1 2 3 4 5 6 Q 5 6 7 8")]
    [InlineData("M0 0a5 5 0 0110 0", "M 0 0 A 5 5 0 0 1 10 0")]
    [InlineData("M1 1A5 5 0 1 0 11 1", "M 1 1 A 5 5 0 1 0 11 1")]
    [InlineData("M1 1a5,5,0,1,0,10,0", "M 1 1 A 5 5 0 1 0 11 1")]
    [InlineData("M.5.25-1-2", "M 0.5 0.25 L -1 -2")]
    [InlineData("M1e1,2E+1L-1.5e-1 +3.", "M 10 20 L -0.15 3")]
    [InlineData("\r\n M\t1 , 2\n L 3\f4 ", "M 1 2 L 3 4")]
    [InlineData("M1 2ZZ", "M 1 2 Z")]
    public void Parse_PathData_IsTheSameShape(string text, string expected)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        CultureInfo.CurrentCulture = comma;
        try
        {
            PathGeometry path = PathGeometry.Parse(text, FillRule.EvenOdd);
            PathGeometry same = Build(expected);

            Assert.Equal(same.Verbs.ToArray(), path.Verbs.ToArray());
            Assert.Equal(same.Points.ToArray(), path.Points.ToArray());
            Assert.Equal(FillRule.EvenOdd, path.FillRule);
            Assert.True(PathGeometry.TryParse(text, FillRule.NonZero, out PathGeometry? tried));
            Assert.Equal(same.Points.ToArray(), tried.Points.ToArray());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>
    /// A text that is not path data is refused, with the position of the error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases: a text and the index where it stops being path data: a start other than a move, an unknown letter, a missing number, a
    ///   number after a close, commas where none may stand, a flag other than 0 and 1, an exponent without digits, a number too large
    ///   for <see cref="float"/>, a point that becomes so by adding, and a letter of another alphabet.
    ///
    /// Steps:
    /// - Parse it with both methods.
    ///
    /// Expected:
    /// - <c>Parse</c> throws <see cref="FormatException"/> with the index in its message; <c>TryParse</c> returns
    ///   <see langword="false"/> and no shape.
    /// </remarks>
    [Theory]
    [InlineData("L1 1", 0)]
    [InlineData("5 5", 0)]
    [InlineData("M1 1X", 4)]
    [InlineData("M1 1L2", 6)]
    [InlineData("M1 1L2 L", 7)]
    [InlineData("M", 1)]
    [InlineData("M1 1Z5 5", 5)]
    [InlineData("M,1 1", 1)]
    [InlineData("M1,,1", 3)]
    [InlineData("M1 1,", 5)]
    [InlineData("M1 1,L2 2", 5)]
    [InlineData("M1 1A5 5 0 2 0 9 9", 11)]
    [InlineData("M1 1e", 4)]
    [InlineData("M1 1e+", 4)]
    [InlineData("M1 -", 4)]
    [InlineData("M1 .", 4)]
    [InlineData("M1 1e99", 7)]
    [InlineData("M3e38 0l3e38 0", 12)]
    [InlineData("M1 1\uFF2C2 2", 4)]
    public void Parse_NotPathData_Throws(string text, int position)
    {
        FormatException exception = Assert.Throws<FormatException>(() => PathGeometry.Parse(text));

        Assert.EndsWith($" at position {position}.", exception.Message, StringComparison.Ordinal);
        Assert.False(PathGeometry.TryParse(text, FillRule.NonZero, out PathGeometry? path));
        Assert.Null(path);
    }

    /// <summary>
    /// The fill rule decides the middle of a star, and a contour that runs the other way is a hole in both rules.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A star drawn in one line, and a square of 30 with a square of 10 in its middle that runs the same way or the other way.
    ///
    /// Steps:
    /// - Read hits in the middle, in an arm of the star, and outside, with both rules.
    ///
    /// Expected:
    /// - The star's middle is inside with <c>NonZero</c> only, its arm with both. The inner square is a hole when it runs the other way,
    ///   and with <c>EvenOdd</c> also when it runs the same way.
    /// </remarks>
    [Fact]
    public void FillContains_FillRule_DecidesTheOverlaps()
    {
        var middle = new Vector2(50, 50);
        var arm = new Vector2(50, 15);
        var outside = new Vector2(50, 85);
        PathGeometry nonZero = PathGeometry.Parse(Star);
        PathGeometry evenOdd = PathGeometry.Parse(Star, FillRule.EvenOdd);
        Assert.True(nonZero.FillContains(middle) && nonZero.FillContains(arm) && evenOdd.FillContains(arm));
        Assert.False(evenOdd.FillContains(middle) || evenOdd.FillContains(outside) || nonZero.FillContains(outside));

        const string Outer = "M0 0H30V30H0Z";
        const string Same = Outer + "M10 10H20V20H10Z";
        const string Reversed = Outer + "M10 10V20H20V10Z";
        var hole = new Vector2(15, 15);
        Assert.True(PathGeometry.Parse(Same).FillContains(hole));
        Assert.False(PathGeometry.Parse(Same, FillRule.EvenOdd).FillContains(hole));
        Assert.False(PathGeometry.Parse(Reversed).FillContains(hole));
        Assert.False(PathGeometry.Parse(Reversed, FillRule.EvenOdd).FillContains(hole));
        Assert.True(PathGeometry.Parse(Reversed).FillContains(new Vector2(5, 15)));
    }

    /// <summary>
    /// An arc that reaches past the largest finite coordinate throws and adds nothing; path data with one is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Finite arguments: the longer way around a radius of 3e38, and arcs around a center and with a radius near the largest float.
    ///
    /// Steps:
    /// - Add each after a line, build the shape, and read the first as path data; add the first after a close, then a small arc.
    ///
    /// Expected:
    /// - Each throws, and the shape is the line alone; the small arc starts a contour of its own.
    /// - <c>TryParse</c> returns false.
    /// </remarks>
    [Fact]
    public void Arcs_PastTheLargestCoordinate_ThrowAndAddNothing()
    {
        PathBuilder builder = new PathBuilder().MoveTo(0, 0).LineTo(10, 0);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcTo(3e38f, 3e38f, 0, true, true, 20, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcAround(3e38f, 0, 1e38f, 1, 0, 180));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcAround(3e38f, 3e38f, 3e38f, 3e38f, 0, 0.001f + 90));
        Assert.Equal([new Vector2(0, 0), new Vector2(10, 0)], builder.Build().Points.ToArray());

        // After a close, the refused arc has not started the next contour, so ArcAround has nothing to join to.
        _ = builder.Close();
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => builder.ArcTo(3e38f, 3e38f, 0, true, true, 20, 0));
        Assert.DoesNotContain(PathVerb.Line, builder.ArcAround(50, 50, 5, 5, 0, 90).Build().Verbs[3..].ToArray());
        Assert.False(PathGeometry.TryParse("M10 0A3e38 3e38 0 1 1 20 0", FillRule.NonZero, out _));
    }

    /// <summary>
    /// The shorter way of an arc with a very large radius stays between its ends, down to a straight line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Radii from 1e4 to the largest float, in both directions, with a rotation, over a chord of 10.
    ///
    /// Steps:
    /// - Add the arc, and read its points and its length.
    ///
    /// Expected:
    /// - Every point lies between the ends, and by the chord to 100 over the radius, which is more than the height of the arc.
    /// - The length is that of the chord.
    /// </remarks>
    [Theory]
    [InlineData(1e4f)]
    [InlineData(1e7f)]
    [InlineData(4e8f)]
    [InlineData(6e8f)]
    [InlineData(1e15f)]
    [InlineData(1e30f)]
    [InlineData(float.MaxValue)]
    public void ArcTo_VeryLargeRadius_StaysByItsChord(float radius)
    {
        foreach (bool clockwise in new[] { true, false })
        {
            PathGeometry path = new PathBuilder().MoveTo(3, 4).ArcTo(radius, radius / 2, 30, false, clockwise, 13, 4).Build();
            Assert.All(path.Points.ToArray(), point =>
            {
                Assert.InRange(point.X, 3 - 1e-4f, 13 + 1e-4f);
                Assert.InRange(MathF.Abs(point.Y - 4), 0, (100 / radius) + 1e-4f);
            });
            Assert.InRange(path.Length, 10 - 1e-4f, 10 + 1e-3f);
        }
    }

    /// <summary>
    /// A point on an edge or a corner hits, as on the edges of a rectangle's hit region.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square from (10, 10) to (20, 20), in both directions, and a diamond around (15, 15).
    ///
    /// Steps:
    /// - Read hits at the middle of each edge and at each corner, at points beside them, and at a point that is not a number.
    ///
    /// Expected:
    /// - Those on the edges and the corners hit with both rules; those beside them, on the lines the edges lie on among them, do not.
    /// </remarks>
    [Theory]
    [InlineData("M10 10H20V20H10Z", 0)]
    [InlineData("M10 10V20H20V10Z", 0)]
    [InlineData("M15 10L20 15L15 20L10 15Z", 1)]
    [InlineData("M15 10L10 15L15 20L20 15", 1)]
    public void FillContains_OnAnEdge_Hits(string text, int isDiamond)
    {
        foreach (FillRule rule in new[] { FillRule.NonZero, FillRule.EvenOdd })
        {
            PathGeometry path = PathGeometry.Parse(text, rule);
            float corner = isDiamond == 1 ? 2.5f : 5;
            foreach (Vector2 way in new Vector2[] { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) })
            {
                var center = new Vector2(15, 15);
                Vector2 middle = center + (5 * way);
                Vector2 end = center + (corner * (way + new Vector2(-way.Y, way.X)));
                Assert.True(path.FillContains(middle), $"{middle}");
                Assert.True(path.FillContains(end), $"{end}");
                Assert.False(path.FillContains(middle + (0.001f * way)));
                Assert.False(path.FillContains(end + (0.001f * way)));
                Assert.False(path.FillContains(end + (6 * way)));
            }

            Assert.False(path.FillContains(new Vector2(float.NaN, 15)));
            Assert.False(path.FillContains(new Vector2(15, float.NaN)));
        }
    }

    /// <summary>
    /// The hits of random shapes are those of the angle the shape turns around the point.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 shapes of 1 to 3 contours of 3 to 12 random points, from a fixed seed. The shapes are 1 to 10,000 wide and up to 10,000
    ///   from the origin.
    ///
    /// Steps:
    /// - For 50 random points of each, add up the angles between the ends of its lines as seen from the point, which is the number of
    ///   turns times 2π, and compare the turns with the hits by both rules.
    ///
    /// Expected:
    /// - They agree at every point.
    /// </remarks>
    [Fact]
    public void FillContains_RandomShapes_MatchTheTurns()
    {
        var random = new Random(1736);
        for (int shape = 0; shape < 200; shape++)
        {
            float size = MathF.Pow(10, random.NextSingle() * 4);
            var corner = new Vector2(random.NextSingle() * 10_000, random.NextSingle() * 10_000);
            Vector2 Any() => corner + (size * new Vector2(random.NextSingle(), random.NextSingle()));
            var builder = new PathBuilder();
            var contours = new List<Vector2[]>();
            for (int contour = random.Next(1, 4); contour > 0; contour--)
            {
                Vector2[] points = [.. Enumerable.Range(0, random.Next(3, 13)).Select(_ => Any())];
                contours.Add(points);
                builder.MoveTo(points[0].X, points[0].Y);
                foreach (Vector2 point in points.AsSpan(1))
                {
                    builder.LineTo(point.X, point.Y);
                }
            }

            PathGeometry nonZero = builder.Build();
            PathGeometry evenOdd = builder.Build(FillRule.EvenOdd);
            for (int i = 0; i < 50; i++)
            {
                Vector2 at = Any();
                double angle = 0;
                foreach (Vector2[] points in contours)
                {
                    for (int from = 0; from < points.Length; from++)
                    {
                        Vector2 to = points[(from + 1) % points.Length];
                        double ax = (double)points[from].X - at.X;
                        double ay = (double)points[from].Y - at.Y;
                        double bx = (double)to.X - at.X;
                        double by = (double)to.Y - at.Y;
                        angle += Math.Atan2((ax * by) - (ay * bx), (ax * bx) + (ay * by));
                    }
                }

                int turns = (int)Math.Round(angle / Math.Tau);
                Assert.Equal(turns != 0, nonZero.FillContains(at));
                Assert.Equal((turns & 1) != 0, evenOdd.FillContains(at));
            }
        }
    }

    /// <summary>
    /// A curved edge is hit to a hundredth of a pixel, or a ten thousandth of a small shape.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Circles of radius 1,000, 10, and 0.5, the last as an icon drawn in a box of 1 by 1. A margin of 0.01, and of 0.0001 of the
    ///   width where that is less, with 0.004 more for the largest: the curves an arc becomes are that far off.
    ///
    /// Steps:
    /// - At 360 angles, read hits a margin inside and a margin outside the circle.
    ///
    /// Expected:
    /// - Those inside hit, and those outside do not.
    /// </remarks>
    [Theory]
    [InlineData(1000, 0.015f)]
    [InlineData(10, 0.0025f)]
    [InlineData(0.5f, 0.00012f)]
    public void FillContains_Circle_IsHitToTheMargin(float radius, float margin)
    {
        PathGeometry circle = new PathBuilder().ArcAround(radius, radius, radius, radius, 0, 360).Close().Build();
        for (int angle = 0; angle < 360; angle++)
        {
            (float sin, float cos) = float.SinCosPi((angle + 0.5f) / 180);
            var direction = new Vector2(cos, sin);
            var center = new Vector2(radius);
            Assert.True(circle.FillContains(center + ((radius - margin) * direction)), $"inside at {angle}");
            Assert.False(circle.FillContains(center + ((radius + margin) * direction)), $"outside at {angle}");
        }
    }

    /// <summary>
    /// The points along a shape go through its contours one after another, and a distance outside the shape has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open contour: 10 to the right and 10 down. After it a closed triangle of 3, 4, and 5 from (100, 0), whose close is 5.
    ///
    /// Steps:
    /// - Read the length, the points at chosen distances, and the results outside.
    ///
    /// Expected:
    /// - The length is 32. At the corner the direction is the later line's; at 20 the point is the start of the second contour; the
    ///   closing line is a part of the way; at 32 the point is the end. A distance below 0, above 32, or not a number gives
    ///   <see langword="false"/>.
    /// </remarks>
    [Fact]
    public void TryGetPoint_SeveralContours_RunsThroughThem()
    {
        PathGeometry path = PathGeometry.Parse("M0 0H10V10M100 0H103V4Z");
        Assert.Equal(32, path.Length);

        AssertPoint(path, 0, 0, 0, 1, 0);
        AssertPoint(path, 4, 4, 0, 1, 0);
        AssertPoint(path, 10, 10, 0, 0, 1);
        AssertPoint(path, 19, 10, 9, 0, 1);
        AssertPoint(path, 20, 100, 0, 1, 0);
        AssertPoint(path, 24, 103, 1, 0, 1);
        AssertPoint(path, 29.5f, 101.5f, 2, -0.6f, -0.8f);
        AssertPoint(path, 32, 100, 0, -0.6f, -0.8f);
        Assert.False(path.TryGetPoint(-0.001f, out _, out _));
        Assert.False(path.TryGetPoint(32.001f, out _, out _));
        Assert.False(path.TryGetPoint(float.NaN, out _, out _));

        // An open contour at the end: the line that only the fill adds is not on the way.
        PathGeometry open = PathGeometry.Parse("M0 0H10V10");
        AssertPoint(open, 20, 10, 10, 0, 1);
    }

    /// <summary>
    /// Points along curves are on the curves, in even steps, and their directions are the curves'.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The quadratic curve from (0, 0) by (50, 100) to (100, 0), and a cubic one whose control points lie on its ends.
    ///
    /// Steps:
    /// - Read 101 points of the first in even steps; read the ends of the second.
    ///
    /// Expected:
    /// - Each point (x, y) has y = 2x(1 − x / 100), and the slope 2 − x / 25. The steps are equal to 1 %. The second, which stops at
    ///   both ends, has the direction from one end to the other there.
    /// </remarks>
    [Fact]
    public void TryGetPoint_OnCurves_FollowsThem()
    {
        PathGeometry quad = new PathBuilder().MoveTo(0, 0).QuadTo(50, 100, 100, 0).Build();
        Vector2 before = default;
        for (int i = 0; i <= 100; i++)
        {
            Assert.True(quad.TryGetPoint(Math.Min(quad.Length * i / 100, quad.Length), out Vector2 point, out Vector2 direction));
            Assert.Equal(2 * point.X * (1 - (point.X / 100)), point.Y, 0.001f);
            Assert.Equal(1, direction.Length(), 0.00001f);
            Assert.Equal(2 - (point.X / 25), direction.Y / direction.X, 0.001f);
            if (i > 0)
            {
                Assert.InRange(Vector2.Distance(before, point) / (quad.Length / 100), 0.99f, 1.01f);
            }

            before = point;
        }

        PathGeometry stops = new PathBuilder().MoveTo(0, 0).CubicTo(0, 0, 30, 40, 30, 40).Build();
        AssertPoint(stops, 0, 0, 0, 0.6f, 0.8f);
        AssertPoint(stops, stops.Length, 30, 40, 0.6f, 0.8f);
    }

    private static PathBuilder AddSquare(PathBuilder builder, float x, float y, float size) =>
        builder.MoveTo(x, y).LineTo(x + size, y).LineTo(x + size, y + size).LineTo(x, y + size).Close();

    // Builds a shape from capitals and numbers with one space between each two.
    private static PathGeometry Build(string text)
    {
        var builder = new PathBuilder();
        string[] parts = text.Split(' ');
        int at = 0;
        float Number() => float.Parse(parts[at++], CultureInfo.InvariantCulture);
        while (at < parts.Length)
        {
            _ = parts[at++] switch
            {
                "M" => builder.MoveTo(Number(), Number()),
                "L" => builder.LineTo(Number(), Number()),
                "Q" => builder.QuadTo(Number(), Number(), Number(), Number()),
                "C" => builder.CubicTo(Number(), Number(), Number(), Number(), Number(), Number()),
                "A" => builder.ArcTo(Number(), Number(), Number(), Number() != 0, Number() != 0, Number(), Number()),
                "Z" => builder.Close(),
                string other => throw new ArgumentException(other, nameof(text)),
            };
        }

        return builder.Build();
    }

    private static Vector2 OnEllipse(Vector2 center, float radiusX, float radiusY, float rotation, float angle)
    {
        (float sin, float cos) = float.SinCosPi(angle / 180);
        return center + Vector2.Transform(new Vector2(cos * radiusX, sin * radiusY), Matrix3x2.CreateRotation(rotation * MathF.PI / 180));
    }

    // Checks 21 points along the shape, both ends among them.
    private static void AssertOnEllipse(PathGeometry path, Vector2 center, float radiusX, float radiusY, float rotation)
    {
        for (int i = 0; i <= 20; i++)
        {
            Assert.True(path.TryGetPoint(Math.Min(path.Length * i / 20, path.Length), out Vector2 point, out _));
            Vector2 own = Vector2.Transform(point - center, Matrix3x2.CreateRotation(-rotation * MathF.PI / 180));
            Assert.Equal(1, (own / new Vector2(radiusX, radiusY)).Length(), 0.001f);
        }
    }

    private static void AssertPoint(PathGeometry path, float distance, float x, float y, float directionX, float directionY)
    {
        Assert.True(path.TryGetPoint(distance, out Vector2 point, out Vector2 direction));
        AssertNear(new Vector2(x, y), point, 0.0001f);
        AssertNear(new Vector2(directionX, directionY), direction, 0.0001f);
    }

    private static void AssertNear(Vector2 expected, Vector2 actual, float tolerance) =>
        Assert.True(Vector2.Distance(expected, actual) <= tolerance, $"Expected {expected}, but was {actual}.");
}
