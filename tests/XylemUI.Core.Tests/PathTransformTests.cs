using System.Numerics;
using XylemUI.Testing;

namespace XylemUI.Tests;

// A shape moved, turned, scaled, or skewed (roadmap row R15, design §5.0, "Combining and transforming paths").
public sealed class PathTransformTests
{
    // Lines, curves of both degrees, and arcs, in a closed contour and an open one.
    private const string Mixed = "M0 0L60 10Q90 40 60 70C40 90 20 60 0 80Z M100 0A30 20 30 1 1 140 30L120 50";

    // A star drawn in one line: the middle is turned around twice.
    private const string Star = "M50 0 L79.4 90.5 L2.4 34.5 L97.6 34.5 L20.6 90.5 Z";

    /// <summary>
    /// A shape that was moved, turned, mirrored, and scaled alike in both directions has the points, the ways, and the length of the first
    /// one, moved.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape with lines, curves, and arcs, in a closed contour and an open one. The case's transform: turned, mirrored when asked, scaled,
    ///   and moved.
    ///
    /// Steps:
    /// - Transform the shape. Read the length, and 41 points and ways along both shapes, at the same shares of their lengths.
    ///
    /// Expected:
    /// - The length is the scale times the first one. Each point is the first shape's, moved, to 0.05 times the scale. At the middles of
    ///   lines the way is the first one's, turned.
    /// - The first shape stays as it was.
    /// </remarks>
    /// <param name="degrees">The turn.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="isMirrored">Whether it is mirrored too.</param>
    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(90, 1, false)]
    [InlineData(37, 2.5f, false)]
    [InlineData(-110, 0.4f, true)]
    public void Transform_AlikeInBothDirections_MovesPointsWaysAndLength(float degrees, float scale, bool isMirrored)
    {
        var path = PathGeometry.Parse(Mixed);
        Vector2[] before = path.Points.ToArray();
        Matrix3x2 matrix =
            Matrix3x2.CreateScale(isMirrored ? -scale : scale, scale)
            * Matrix3x2.CreateRotation(float.DegreesToRadians(degrees))
            * Matrix3x2.CreateTranslation(13, -7);

        PathGeometry moved = path.Transform(matrix);

        Assert.Equal(1, moved.Length / (path.Length * scale), 0.001f);
        for (int i = 0; i <= 40; i++)
        {
            Assert.True(path.TryGetPoint(path.Length * i / 40, out Vector2 point, out _));
            Assert.True(moved.TryGetPoint(moved.Length * i / 40, out Vector2 movedPoint, out _));
            float apart = Vector2.Distance(Vector2.Transform(point, matrix), movedPoint);
            Assert.True(apart <= 0.05f * scale, $"Share {i} of 40: {apart} apart.");
        }

        Assert.True(path.TryGetPoint(30, out _, out Vector2 way));
        Assert.True(moved.TryGetPoint(30 * scale, out _, out Vector2 movedWay));
        Assert.True(Vector2.Distance(Vector2.TransformNormal(way, matrix) / scale, movedWay) <= 0.0001f);
        Assert.Equal(before, path.Points.ToArray());
    }

    /// <summary>
    /// A transform keeps the number and the kinds of a shape's contours and commands, and moves only its points.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape with lines, curves, and arcs, in a closed contour and an open one.
    ///
    /// Steps:
    /// - Transform it with a move, a turn, a mirror with unequal scales, a skew, and a scale that flattens it.
    ///
    /// Expected:
    /// - Each time the commands are the first shape's, in the same order, and each point is the first shape's, moved.
    /// </remarks>
    [Fact]
    public void Transform_Any_KeepsTheCommandsAndMovesThePoints()
    {
        var path = PathGeometry.Parse(Mixed);
        Matrix3x2[] matrices =
        [
            Matrix3x2.CreateTranslation(13, -7),
            Matrix3x2.CreateRotation(1),
            Matrix3x2.CreateScale(-3, 0.5f),
            new Matrix3x2(1, 0.4f, -0.8f, 1, 20, 5),
            Matrix3x2.CreateScale(1, 0),
        ];
        foreach (Matrix3x2 matrix in matrices)
        {
            PathGeometry moved = path.Transform(matrix);

            Assert.Equal(path.Verbs.ToArray(), moved.Verbs.ToArray());
            Assert.Equal(path.Points.ToArray().Select(point => Vector2.Transform(point, matrix)), moved.Points.ToArray());
        }
    }

    /// <summary>
    /// A point is inside a transformed shape when the point it came from is inside the first one, by the same fill rule.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape with curves, and a star whose middle is turned around twice, with each fill rule; transforms that scale apart, skew, and
    ///   turn over.
    ///
    /// Steps:
    /// - Test a grid of 41 x 31 points over each shape, but for those within 0.05 of an edge, and the same points moved in the transformed
    ///   shape.
    ///
    /// Expected:
    /// - The answers and the fill rules are the same. Both answers occur.
    /// </remarks>
    /// <param name="text">The shape.</param>
    /// <param name="fillRule">Its fill rule.</param>
    [Theory]
    [InlineData(Mixed, FillRule.NonZero)]
    [InlineData(Star, FillRule.NonZero)]
    [InlineData(Star, FillRule.EvenOdd)]
    public void Transform_Any_MovesWhatIsInside(string text, FillRule fillRule)
    {
        var path = PathGeometry.Parse(text, fillRule);
        Matrix3x2[] matrices = [Matrix3x2.CreateScale(3, 0.5f), new Matrix3x2(1, 0.4f, -0.8f, 1, 20, 5), new Matrix3x2(0, 2, 1, 0, -50, 0)];
        var edge = new Stroke(Color.FromRgb(0), 0.1f);
        foreach (Matrix3x2 matrix in matrices)
        {
            PathGeometry moved = path.Transform(matrix);
            int inside = 0;
            int outside = 0;
            for (int i = 0; i < 41 * 31; i++)
            {
                var point = new Vector2(-5 + ((i % 41) * 4), -5 + ((i / 41) * 3.2f));
                if (path.StrokeContains(point, edge))
                {
                    continue;
                }

                bool isInside = path.FillContains(point);
                Assert.True(isInside == moved.FillContains(Vector2.Transform(point, matrix)), $"{point} in {matrix}");
                _ = isInside ? inside++ : outside++;
            }

            Assert.Equal(fillRule, moved.FillRule);
            Assert.True(inside > 50 && outside > 50, $"{inside} inside, {outside} outside.");
        }
    }

    /// <summary>
    /// A transform that flattens the plane gives a flat shape, and an empty shape stays empty.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square of 10 at (0, 0), and an empty shape.
    ///
    /// Steps:
    /// - Scale the square by 1 across and 0 down; scale both by 0; move the empty shape.
    ///
    /// Expected:
    /// - The square goes to (10, 0) and back: its length is 20, and the point at 10 is (10, 0). Scaled by 0, its length is 0. The empty shape
    ///   has no point.
    /// </remarks>
    [Fact]
    public void Transform_ThatFlattens_GivesAFlatShape()
    {
        var square = PathGeometry.Parse("M0 0H10V10H0Z");

        PathGeometry flat = square.Transform(Matrix3x2.CreateScale(1, 0));
        PathGeometry none = square.Transform(Matrix3x2.CreateScale(0));
        PathGeometry empty = new PathGeometry().Transform(Matrix3x2.CreateTranslation(1, 1));

        Assert.Equal((20f, 0f), (flat.Length, none.Length));
        Assert.True(flat.TryGetPoint(10, out Vector2 point, out _));
        Assert.Equal(new Vector2(10, 0), point);
        Assert.False(empty.TryGetPoint(0, out _, out _));
    }

    /// <summary>
    /// <c>TransformInto</c> writes what <c>Transform</c> makes, also into the shape it reads, and what was computed from the shape is
    /// computed again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape with the EvenOdd rule, and a shape from the constructor that holds a longer one, whose length was read.
    ///
    /// Steps:
    /// - Write the first, moved, into the second. Then move the second into itself.
    ///
    /// Expected:
    /// - Each time the commands, the points, the fill rule, and the length are those of <c>Transform</c>, and the version is higher.
    /// </remarks>
    [Fact]
    public void TransformInto_AnotherOrItself_WritesWhatTransformMakes()
    {
        var path = PathGeometry.Parse(Star, FillRule.EvenOdd);
        var result = new PathGeometry();
        PathGeometry.Parse(Mixed).TransformInto(Matrix3x2.Identity, result);
        _ = result.Length;
        int version = result.Version;
        var matrix = new Matrix3x2(1, 0.4f, -0.8f, 2, 20, 5);

        PathGeometry once = path.Transform(matrix);
        path.TransformInto(matrix, result);
        AssertSame(once, result);
        Assert.True(result.Version > version);
        version = result.Version;

        result.TransformInto(matrix, result);
        AssertSame(once.Transform(matrix), result);
        Assert.True(result.Version > version);

        static void AssertSame(PathGeometry expected, PathGeometry actual)
        {
            Assert.Equal(expected.Verbs.ToArray(), actual.Verbs.ToArray());
            Assert.Equal(expected.Points.ToArray(), actual.Points.ToArray());
            Assert.Equal((expected.FillRule, expected.Length), (actual.FillRule, actual.Length));
        }
    }

    /// <summary>
    /// A shape that does not change, a matrix that is not finite, and a point moved out of range are refused, and nothing is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square of 10, a shape from the constructor that holds a triangle, and one from each of <c>Build</c> and <c>Transform</c>. An empty
    ///   shape.
    ///
    /// Steps:
    /// - Write the square into the two that do not change. Transform the square, and the empty shape, by a matrix with each of its elements
    ///   in turn not a number, and infinite. Transform the square by the largest scale. Do each into the triangle too.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/> for the first two, and <see cref="ArgumentOutOfRangeException"/> for the others. The triangle
    ///   keeps its points and its version.
    /// </remarks>
    [Fact]
    public void Transform_Refused_WritesNothing()
    {
        var square = PathGeometry.Parse("M0 0H10V10H0Z");
        var empty = new PathGeometry();
        var triangle = new PathGeometry();
        new PathBuilder().MoveTo(0, 0).LineTo(5, 0).LineTo(0, 5).Close().BuildInto(triangle);
        (Vector2[] points, int version) = (triangle.Points.ToArray(), triangle.Version);

        Assert.Throws<InvalidOperationException>(() => square.TransformInto(Matrix3x2.Identity, PathGeometry.Parse("M0 0H1")));
        Assert.Throws<InvalidOperationException>(() => square.TransformInto(Matrix3x2.Identity, square.Transform(Matrix3x2.Identity)));
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            for (int i = 0; i < 6; i++)
            {
                Matrix3x2 matrix = Matrix3x2.Identity;
                matrix[i / 2, i % 2] = bad;
                AssertRefused(square, matrix);
                AssertRefused(empty, matrix);
            }
        }

        AssertRefused(square, Matrix3x2.CreateScale(float.MaxValue));
        Assert.Equal(points, triangle.Points.ToArray());
        Assert.Equal(version, triangle.Version);

        void AssertRefused(PathGeometry path, Matrix3x2 matrix)
        {
            Assert.Throws<ArgumentOutOfRangeException>(nameof(matrix), () => path.Transform(matrix));
            Assert.Throws<ArgumentOutOfRangeException>(nameof(matrix), () => path.TransformInto(matrix, triangle));
        }
    }

    /// <summary>
    /// A shape moved into another one each frame allocates nothing once the arrays have grown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape with curves, and a shape from the constructor.
    ///
    /// Steps:
    /// - In each run, write the first, moved by the run's number, into the second, and read its length and a hit.
    ///
    /// Expected:
    /// - No run allocates, and the last run's shape is hit where it was moved to.
    /// </remarks>
    [Fact]
    public void TransformInto_EachFrame_AllocatesNothing()
    {
        var path = PathGeometry.Parse(Mixed);
        var moved = new PathGeometry();
        bool isHit = false;

        PerformanceAssert.DoesNotAllocate(100, run =>
        {
            path.TransformInto(Matrix3x2.CreateTranslation(run, 0), moved);
            _ = moved.Length;
            isHit = moved.FillContains(new Vector2(run + 30, 40)) && !moved.FillContains(new Vector2(run - 10, 40));
        });

        Assert.True(isHit);
    }
}
