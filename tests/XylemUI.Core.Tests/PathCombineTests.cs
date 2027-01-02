using System.Numerics;
using XylemUI.Testing;

namespace XylemUI.Tests;

// Two shapes combined into one (roadmap row R15, design §5.0, "Combining and transforming paths").
public sealed class PathCombineTests
{
    private static readonly PathOperation[] All = Enum.GetValues<PathOperation>();

    /// <summary>
    /// Each operation keeps of two random shapes what counting the windings finds, in closed contours that do not overlap, and holes the
    /// other way around; into a new shape, or into one of the two.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pairs of random shapes of about 100 across, with each fill rule: polygons with corners on a coarse grid, polygons, circles, closed
    ///   lines and curves, rectangles that touch, the same shape twice, also backwards, and shapes moved by 0.1 to 0.000001. They are
    ///   scaled by 1, 0.013, 170, or 1,700,000 before they are combined, and the result is scaled back.
    ///
    /// Steps:
    /// - For each operation, combine the pair, and write it into one of the two as well. Compare the shares of 64 x 64 squares of side 2
    ///   with those of <see cref="PathCoverage"/>, cut into 60 lines a curve, or into 1,000 when 60 are too coarse.
    ///
    /// Expected:
    /// - No share is off by more than 0.004 of a square. The result's rule is NonZero, each contour is closed, and both ways of writing give
    ///   the same commands and points.
    /// </remarks>
    [Fact]
    public void Combine_RandomShapes_KeepsWhatTheWindingsSay()
    {
        for (int seed = 0; seed < 84; seed++)
        {
            (PathGeometry a, PathGeometry b) = RandomPair(seed);
            float scale = ((seed / 7) % 4) switch
            {
                0 => 1,
                1 => 0.013f,
                2 => 170,
                _ => 1.7e6f,
            };
            AssertKeeps(a, b, scale, $"Seed {seed}");
        }
    }

    /// <summary>
    /// A contour that is thin on the whole but widens at one end is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Pairs of shapes whose combinations have such contours, found with 28,000 random combinations in a prototype that left them out.
    ///
    /// Steps:
    /// - Combine them, scaled, by each operation, and compare the result with <see cref="PathCoverage"/> as for random shapes.
    ///
    /// Expected:
    /// - No share of a square is off by more than 0.004.
    /// </remarks>
    /// <param name="a">The first shape.</param>
    /// <param name="ruleA">Its fill rule.</param>
    /// <param name="b">The second shape.</param>
    /// <param name="ruleB">Its fill rule.</param>
    /// <param name="scale">How much larger they are combined.</param>
    [Theory]
    [InlineData(
        "M39.045784 10.536115Q53.71346 66.1795 71.59048 96.05304Q36.684673 56.7015 65.29303 49.16862Q24.1049 63.081852 2.2609196 1.5549891L39.045784 10.536115ZM91.659775 98.07083Q3.67026 14.940728 42.701584 55.87438L36.456974 80.47496Q7.8816533 68.2321 63.98658 47.653923L91.659775 98.07083ZM43.551144 52.554794L18.519714 93.38816Q57.90513 37.623825 43.551144 52.554794Z",
        FillRule.NonZero,
        "M39.045784 10.536115L2.2609205 1.5549895Q24.104902 63.081852 65.29303 49.16862Q36.684673 56.7015 71.59048 96.05304Q53.71346 66.1795 39.045784 10.536115ZM91.659775 98.07083L63.98658 47.653923Q7.8816543 68.2321 36.456974 80.47496L42.701584 55.87438Q3.670261 14.940728 91.659775 98.07083ZM43.551144 52.554794Q57.90513 37.623825 18.519716 93.38816L43.551144 52.554794Z",
        FillRule.EvenOdd,
        1
    )]
    [InlineData(
        "M90 20C90 42.09139 72.09139 60 50 60C27.90861 60 10 42.09139 10 20C10 -2.09139 27.90861 -20 50 -20C72.09139 -20 90 -2.09139 90 20ZM48.660095 38.865604C53.556435 23.037073 44.694138 6.236244 28.865606 1.3399054C13.037073 -3.5564337 -3.7637556 5.3058605 -8.660094 21.134394C-13.556434 36.96293 -4.6941395 53.763756 11.134394 58.660095C26.962927 63.556435 43.763756 54.694138 48.660095 38.865604Z",
        FillRule.NonZero,
        "M38.253357 75.64642C41.37179 71.08822 40.204628 64.86508 35.646423 61.746643C31.088223 58.62821 24.865078 59.795372 21.746643 64.35358C18.62821 68.91178 19.795372 75.13492 24.353575 78.25336C28.911777 81.37179 35.134922 80.20463 38.253357 75.64642ZM98.660095 88.86561C103.556435 73.03707 94.69414 56.236244 78.86561 51.339905C63.03707 46.443565 46.236244 55.305862 41.339905 71.13439C36.443565 86.96293 45.305862 103.763756 61.134396 108.660095C76.96293 113.556435 93.763756 104.69414 98.660095 88.86561ZM94.76007 96.93928C104.11537 83.26466 100.613884 64.59524 86.93928 55.239933C73.26466 45.88463 54.595234 49.386116 45.239933 63.060726C35.88463 76.73534 39.386116 95.40476 53.060726 104.76007C66.73534 114.11537 85.40476 110.613884 94.76007 96.93928Z",
        FillRule.EvenOdd,
        0.013f
    )]
    [InlineData(
        "M4.8682528 54.866417Q85.4353 67.38098 45.307423 91.94701Q41.40177 17.945036 1.8036968 41.590145Q27.593824 48.62605 98.4373 21.68409Q40.037476 21.638317 4.8682528 54.866417ZM10.849048 27.185314L47.14552 16.998442C90.10726 39.532364 16.384533 92.34132 39.563065 62.81878Q80.489105 78.33251 10.849048 27.185314ZM20.394 38.706093Q33.619946 99.84084 4.50408 13.719555C52.542114 90.957436 56.329247 98.597046 20.394 38.706093Z",
        FillRule.EvenOdd,
        "M4.8682528 54.866417Q40.037476 21.638317 98.4373 21.68409Q27.593824 48.62605 1.8036968 41.590145Q41.40177 17.945036 45.307423 91.94701Q85.4353 67.38098 4.8682528 54.866417ZM10.849048 27.185314Q80.489105 78.33251 39.563065 62.81878C16.384533 92.34132 90.10726 39.532364 47.14552 16.998442L10.849048 27.185314ZM20.394 38.706093C56.329247 98.597046 52.542114 90.957436 4.50408 13.719555Q33.619946 99.84084 20.394 38.706093Z",
        FillRule.EvenOdd,
        0.013f
    )]
    public void Combine_ThinContourThatWidens_KeepsIt(string a, FillRule ruleA, string b, FillRule ruleB, float scale) =>
        AssertKeeps(PathGeometry.Parse(a, ruleA), PathGeometry.Parse(b, ruleB), scale, "The pair");

    /// <summary>
    /// Two rectangles that share a side become one of four lines, and the corners in the middle of its sides are gone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The squares of side 10 at (0, 0) and (10, 0), the second drawn the other way around in one case.
    ///
    /// Steps:
    /// - Unite them; intersect them.
    ///
    /// Expected:
    /// - The union is a move, three lines, and a close, with the corners (0, 0), (20, 0), (20, 10), and (0, 10). The intersection is empty.
    /// </remarks>
    /// <param name="second">The second square.</param>
    [Theory]
    [InlineData("M10 0H20V10H10Z")]
    [InlineData("M10 0V10H20V0Z")]
    public void Combine_RectanglesSideBySide_AreOneOfFourLines(string second)
    {
        var a = PathGeometry.Parse("M0 0H10V10H0Z");
        var b = PathGeometry.Parse(second);

        PathGeometry union = a.Combine(b, PathOperation.Union);

        Assert.Equal([PathVerb.Move, PathVerb.Line, PathVerb.Line, PathVerb.Line, PathVerb.Close], union.Verbs.ToArray());
        Vector2[] corners = [new(0, 0), new(0, 10), new(20, 0), new(20, 10)];
        Assert.Equal(corners, union.Points.ToArray().OrderBy(static p => p.X).ThenBy(static p => p.Y));
        Assert.Equal(0, a.Combine(b, PathOperation.Intersect).Verbs.Length);
    }

    /// <summary>
    /// Circles that cross stay curves of the same kind, and the outline of their union is the arcs that are outside the other circle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two circles of radius 50 whose centers are 50 apart: each has a third of its outline inside the other.
    ///
    /// Steps:
    /// - Unite and intersect them.
    ///
    /// Expected:
    /// - Each result is one contour of cubic curves alone. The lengths are two thirds and one third of both outlines, to 0.05.
    /// </remarks>
    [Fact]
    public void Combine_Circles_KeepsTheirArcs()
    {
        PathGeometry a = new PathBuilder().ArcAround(50, 50, 50, 50, 0, 360).Close().Build();
        PathGeometry b = a.Transform(Matrix3x2.CreateTranslation(50, 0));

        PathGeometry union = a.Combine(b, PathOperation.Union);
        PathGeometry both = a.Combine(b, PathOperation.Intersect);

        foreach (PathGeometry result in new[] { union, both })
        {
            PathVerb[] verbs = result.Verbs.ToArray();
            Assert.Equal((PathVerb.Move, PathVerb.Close), (verbs[0], verbs[^1]));
            Assert.All(verbs[1..^1], static verb => Assert.Equal(PathVerb.Cubic, verb));
        }

        Assert.Equal(4 * MathF.PI * 50 * 2 / 3, union.Length, 0.05f);
        Assert.Equal(4 * MathF.PI * 50 / 3, both.Length, 0.05f);
    }

    /// <summary>
    /// A contour that is not closed is read as closed, as a fill reads it; an empty shape adds nothing and takes nothing away.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square of 10 whose last side is not drawn, the same square closed, and an empty shape.
    ///
    /// Steps:
    /// - Combine the open square with a closed one of 4 in its middle by Difference, and do the same with the closed square. Combine the
    ///   square and the empty shape by each operation, either way around, and the empty shape with itself.
    ///
    /// Expected:
    /// - The first two are the same. With the empty shape, the union, the xor, and the square without it are the square; the others are
    ///   empty.
    /// </remarks>
    [Fact]
    public void Combine_OpenOrEmptyShapes_AreReadAsTheirFills()
    {
        var open = PathGeometry.Parse("M0 0H10V10H0");
        var closed = PathGeometry.Parse("M0 0H10V10H0Z");
        var hole = PathGeometry.Parse("M3 3H7V7H3Z");
        var empty = new PathGeometry();

        AssertSame(closed.Combine(hole, PathOperation.Difference), open.Combine(hole, PathOperation.Difference));
        foreach (PathOperation operation in All)
        {
            bool keepsFirst = operation != PathOperation.Intersect;
            Assert.Equal(keepsFirst ? 40 : 0, closed.Combine(empty, operation).Length);
            bool keepsSecond = operation is PathOperation.Union or PathOperation.Xor;
            Assert.Equal(keepsSecond ? 40 : 0, empty.Combine(closed, operation).Length);
            Assert.Equal(0, empty.Combine(empty, operation).Verbs.Length);
        }
    }

    /// <summary>
    /// A band of half a pixel that runs through a much larger circle is kept: it is made of lines, and is no sliver of the curves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A band 20,000 long and 0.5 high, slightly turned, inside a circle of radius 30,000.
    ///
    /// Steps:
    /// - Intersect them.
    ///
    /// Expected:
    /// - The four corners of the band.
    /// </remarks>
    [Fact]
    public void Combine_ThinBandInALargeCircle_KeepsTheBand()
    {
        var band = PathGeometry.Parse("M0 0L20000 3000V3000.5L0 0.5Z");
        PathGeometry circle = new PathBuilder().ArcAround(10000, 1500, 30000, 30000, 0, 360).Close().Build();

        PathGeometry both = band.Combine(circle, PathOperation.Intersect);

        Assert.Equal(band.Points.ToArray().Order(PointOrder.Instance), both.Points.ToArray().Order(PointOrder.Instance));
    }

    /// <summary>
    /// A contour that is thinner than the errors of the combination and small is left out, and one just above either limit is kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square, and a shape as large that reaches into it by a strip of <paramref name="width"/> by <paramref name="height"/>. Both are
    ///   made of lines, or one side of the strip is a curve.
    /// - For lines in a box of 128, a contour goes when it is at most two steps of the grid thick, which are 2^-18 each. With a curve in a
    ///   box of 512 the limit is 0.01, and the area is at most 0.04.
    ///
    /// Steps:
    /// - Intersect them.
    ///
    /// Expected:
    /// - Nothing below both limits. Above one of them, one contour with the strip's box, to 0.001 across and 0.00001 down.
    /// </remarks>
    /// <param name="size">The side of the box around both shapes.</param>
    /// <param name="width">The width of the strip.</param>
    /// <param name="height">The height of the strip.</param>
    /// <param name="isCurved">Whether a side of the strip is a curve.</param>
    /// <param name="isKept">Whether the strip is in the result.</param>
    [Theory]
    [InlineData(128, 0.75f, 2f / (1 << 18), false, false)]
    [InlineData(128, 0.75f, 3f / (1 << 18), false, true)]
    [InlineData(512, 2, 0.0095f, true, false)]
    [InlineData(512, 2, 0.0105f, true, true)]
    [InlineData(512, 4, 0.0095f, true, false)]
    [InlineData(512, 4.5f, 0.0095f, true, true)]
    public void Combine_ThinContour_IsLeftOutBelowTheLimitsOnly(float size, float width, float height, bool isCurved, bool isKept)
    {
        float half = size / 2;
        PathGeometry square = new PathBuilder().MoveTo(0, -half).LineTo(size, -half).LineTo(size, height).LineTo(0, height).Close().Build();
        PathBuilder strip = new PathBuilder().MoveTo(half, half).LineTo(half, 0).LineTo(half + width, 0);
        strip = isCurved ? strip.QuadTo(half + width + 8, half / 2, half + width, half) : strip.LineTo(half + width, half);

        PathGeometry both = square.Combine(strip.Close().Build(), PathOperation.Intersect);

        if (!isKept)
        {
            Assert.Equal(0, both.Verbs.Length);
            return;
        }

        Assert.Equal(1, both.Verbs.ToArray().Count(static verb => verb == PathVerb.Move));
        Vector2[] points = both.Points.ToArray();
        Assert.Equal(half, points.Min(static p => p.X), 0.001f);
        Assert.Equal(half + width, points.Max(static p => p.X), 0.001f);
        Assert.Equal(0, points.Min(static p => p.Y), 0.00001f);
        Assert.Equal(height, points.Max(static p => p.Y), 0.00001f);
    }

    /// <summary>
    /// A shape that does not change, and an operation that is none of the four, are refused, and nothing is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two squares from <c>Parse</c>, and a shape from the constructor that holds a triangle.
    ///
    /// Steps:
    /// - Write the union into each of the squares and into a shape <c>Combine</c> made. Combine by the operation 4, and write it into the
    ///   triangle.
    ///
    /// Expected:
    /// - Three times <see cref="InvalidOperationException"/>, and twice <see cref="ArgumentOutOfRangeException"/>. The triangle keeps its
    ///   points and its version.
    /// </remarks>
    [Fact]
    public void Combine_Refused_WritesNothing()
    {
        var a = PathGeometry.Parse("M0 0H10V10H0Z");
        var b = PathGeometry.Parse("M5 5H15V15H5Z");
        var triangle = new PathGeometry();
        new PathBuilder().MoveTo(0, 0).LineTo(5, 0).LineTo(0, 5).Close().BuildInto(triangle);
        (Vector2[] points, int version) = (triangle.Points.ToArray(), triangle.Version);

        foreach (PathGeometry fixedShape in new[] { a, b, a.Combine(b, PathOperation.Union) })
        {
            Assert.Throws<InvalidOperationException>(() => a.CombineInto(b, PathOperation.Union, fixedShape));
        }

        Assert.Throws<ArgumentOutOfRangeException>("operation", () => a.Combine(b, (PathOperation)4));
        Assert.Throws<ArgumentOutOfRangeException>("operation", () => a.CombineInto(b, (PathOperation)4, triangle));
        Assert.Equal(points, triangle.Points.ToArray());
        Assert.Equal(version, triangle.Version);
    }

    /// <summary>
    /// A shape that is moved and combined again each frame allocates nothing once the arrays have grown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A rounded rectangle, a circle, and two shapes from the constructor.
    ///
    /// Steps:
    /// - In each run, move the circle by one of eight steps and cut it out of the rectangle, and read a hit.
    ///
    /// Expected:
    /// - No run allocates, and the middle of the circle is not hit.
    /// </remarks>
    [Fact]
    public void CombineInto_EachFrame_AllocatesNothing()
    {
        var card = PathGeometry.Parse("M10 0H190Q200 0 200 10V90Q200 100 190 100H10Q0 100 0 90V10Q0 0 10 0Z");
        PathGeometry circle = new PathBuilder().ArcAround(0, 50, 20, 20, 0, 360).Close().Build();
        var moved = new PathGeometry();
        var cut = new PathGeometry();
        bool isCut = false;

        PerformanceAssert.DoesNotAllocate(100, run =>
        {
            float x = 20 + ((run & 7) * 21.3f);
            circle.TransformInto(Matrix3x2.CreateTranslation(x, 0), moved);
            card.CombineInto(moved, PathOperation.Difference, cut);
            isCut = !cut.FillContains(new Vector2(x, 50)) && cut.FillContains(new Vector2(x, 5));
        });

        Assert.True(isCut);
    }

    /// <summary>
    /// Shapes that do not change can be combined on several threads at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Seven pairs of random shapes, and their unions, computed on this thread.
    ///
    /// Steps:
    /// - Compute each union 50 times on the threads of the pool.
    ///
    /// Expected:
    /// - Each is the one computed before.
    /// </remarks>
    [Fact]
    public void Combine_OnSeveralThreads_GivesTheSame()
    {
        (PathGeometry A, PathGeometry B)[] pairs = [.. Enumerable.Range(0, 7).Select(RandomPair)];
        PathGeometry[] unions = [.. pairs.Select(static pair => pair.A.Combine(pair.B, PathOperation.Union))];

        Parallel.For(0, 50 * pairs.Length, i =>
            AssertSame(unions[i % pairs.Length], pairs[i % pairs.Length].A.Combine(pairs[i % pairs.Length].B, PathOperation.Union))
        );
    }

    private static void AssertKeeps(PathGeometry a, PathGeometry b, float scale, string name)
    {
        var coverage = new PathCoverage(new Vector2(-10), 2, 64);
        var large = Matrix3x2.CreateScale(scale);
        foreach (PathOperation operation in All)
        {
            PathGeometry result = a.Transform(large).Combine(b.Transform(large), operation);
            AssertSame(result, CombineIntoAnInput(a, b, operation, large, isFirst: operation is PathOperation.Union or PathOperation.Xor));
            AssertClosed(result);
            PathGeometry small = result.Transform(Matrix3x2.CreateScale(1 / scale));
            double off = Off(60);
            off = off > 0.004 ? Off(1000) : off;
            Assert.True(off <= 0.004, $"{name}, {operation}: a share is off by {off}.");

            double Off(int lines) => coverage.Of(a, b, operation, lines).Zip(coverage.Windings(small, lines), static (p, q) => Math.Abs(p - q)).Max();
        }
    }

    private static PathGeometry CombineIntoAnInput(PathGeometry a, PathGeometry b, PathOperation operation, Matrix3x2 scale, bool isFirst)
    {
        var first = new PathGeometry();
        var second = new PathGeometry();
        a.TransformInto(scale, first);
        b.TransformInto(scale, second);
        PathGeometry result = isFirst ? first : second;
        first.CombineInto(second, operation, result);
        return result;
    }

    private static void AssertSame(PathGeometry expected, PathGeometry actual)
    {
        Assert.Equal(expected.Verbs.ToArray(), actual.Verbs.ToArray());
        Assert.Equal(expected.Points.ToArray(), actual.Points.ToArray());
        Assert.Equal(expected.FillRule, actual.FillRule);
    }

    private static void AssertClosed(PathGeometry path)
    {
        Assert.Equal(FillRule.NonZero, path.FillRule);
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        for (int i = 0; i < verbs.Length; i++)
        {
            bool isLast = i == verbs.Length - 1 || verbs[i + 1] == PathVerb.Move;
            Assert.Equal(isLast, verbs[i] == PathVerb.Close);
        }
    }

    private static (PathGeometry A, PathGeometry B) RandomPair(int seed)
    {
        var random = new Random(seed);
        int kind = seed % 7;
        PathGeometry a = RandomShape(random, kind);
        PathGeometry b = RandomShape(random, kind);
        if (kind >= 5)
        {
            float moved = kind == 5 ? 0 : MathF.Pow(10, -random.Next(1, 7));
            b = Copy(a, new Vector2(moved, moved / 3), isBackwards: random.Next(2) != 0);
        }

        return (WithRule(a, random.Next(2) == 0), WithRule(b, random.Next(2) == 0));

        static PathGeometry WithRule(PathGeometry path, bool isEvenOdd) =>
            new(path.Verbs, path.Points, isEvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
    }

    // A copy whose contours go the other way when asked: every contour here is closed by its own last line or curve.
    private static PathGeometry Copy(PathGeometry path, Vector2 by, bool isBackwards)
    {
        PathGeometry moved = path.Transform(Matrix3x2.CreateTranslation(by));
        return isBackwards ? new PathGeometry([.. Backwards(moved.Verbs.ToArray())], [.. moved.Points.ToArray().Reverse()], FillRule.NonZero) : moved;

        static IEnumerable<PathVerb> Backwards(PathVerb[] verbs)
        {
            int end = verbs.Length;
            while (end > 0)
            {
                int start = Array.LastIndexOf(verbs, PathVerb.Move, end - 1);
                yield return PathVerb.Move;
                for (int i = end - 2; i > start; i--)
                {
                    yield return verbs[i];
                }

                yield return PathVerb.Close;
                end = start;
            }
        }
    }

    private static PathGeometry RandomShape(Random random, int kind)
    {
        kind = kind >= 5 ? random.Next(4) : kind;
        var builder = new PathBuilder();
        int contours = random.Next(1, 4);
        for (int i = 0; i < contours; i++)
        {
            switch (kind)
            {
                case 0:
                    AddPolygon(
                        builder,
                        [.. Enumerable.Range(0, random.Next(3, 9)).Select(_ => new Vector2(random.Next(7) * 15, random.Next(7) * 15))]
                    );
                    break;
                case 1:
                    AddPolygon(builder, [.. Enumerable.Range(0, random.Next(3, 13)).Select(_ => Point(random))]);
                    break;
                case 2:
                    (int x, int y, int radius) = (random.Next(2, 9) * 10, random.Next(2, 9) * 10, random.Next(1, 5) * 10);
                    int start = random.Next(3) * 17;
                    _ = builder.ArcAround(x, y, radius, radius, start, random.Next(2) == 0 ? 360 : -360).Close();
                    break;
                case 3:
                    AddCurves(builder, random);
                    break;
                default:
                    (int left, int top) = (random.Next(5) * 20, random.Next(5) * 20);
                    (int right, int bottom) = (left + (random.Next(1, 3) * 20), top + (random.Next(1, 3) * 20));
                    Vector2[] corners = [new(left, top), new(right, top), new(right, bottom), new(left, bottom)];
                    AddPolygon(builder, random.Next(2) == 0 ? corners : [.. corners.Reverse()]);
                    break;
            }
        }

        return builder.Build();
    }

    private static void AddPolygon(PathBuilder builder, Vector2[] corners)
    {
        _ = builder.MoveTo(corners[0].X, corners[0].Y);
        foreach (Vector2 corner in corners.Skip(1).Append(corners[0]))
        {
            _ = builder.LineTo(corner.X, corner.Y);
        }

        _ = builder.Close();
    }

    private static void AddCurves(PathBuilder builder, Random random)
    {
        int count = random.Next(1, 5);
        Vector2 start = Point(random);
        _ = builder.MoveTo(start.X, start.Y);
        for (int i = 0; i < count; i++)
        {
            Vector2 to = i == count - 1 ? start : Point(random);
            int degree = random.Next(1, 4);
            (Vector2 first, Vector2 second) = (Point(random), Point(random));
            _ = degree switch
            {
                1 => builder.LineTo(to.X, to.Y),
                2 => builder.QuadTo(first.X, first.Y, to.X, to.Y),
                _ => builder.CubicTo(first.X, first.Y, second.X, second.Y, to.X, to.Y),
            };
        }

        _ = builder.Close();
    }

    private static Vector2 Point(Random random) => new(random.NextSingle() * 100, random.NextSingle() * 100);

    private sealed class PointOrder : IComparer<Vector2>
    {
        public static readonly PointOrder Instance = new();

        public int Compare(Vector2 x, Vector2 y) => x.X != y.X ? x.X.CompareTo(y.X) : x.Y.CompareTo(y.Y);
    }
}
