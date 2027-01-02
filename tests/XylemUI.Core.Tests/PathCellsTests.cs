using System.Numerics;

namespace XylemUI.Core.Tests;

/// <summary>
/// <see cref="PathCells"/> (row R5, design §5.0, "How a path is drawn"): the turns around a point, computed from its cell alone, are those
/// of the whole outline.
/// </summary>
public class PathCellsTests
{
    /// <summary>
    /// Random points are inside by the cells when they are inside by all the edges.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Fixed seeds; closed shapes of random corners, some on whole units and some with level and upright edges, at several scales, with both rules.
    ///
    /// Steps:
    /// - Sort the edges, and count the turns around 2,000 random points of the box, in the cells and up to half a unit around them.
    ///
    /// Expected:
    /// - A point is inside when the turns over all the edges say so; one in no cell is not.
    /// </remarks>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1.25f)]
    [InlineData(3, 0.3f)]
    [InlineData(4, 3)]
    public void Set_RandomShapes_KeepsWhatIsInside(int seed, float scale)
    {
        var random = new Random(seed);
        var cells = new PathCells();
        for (int shape = 0; shape < 20; shape++)
        {
            FillRule rule = (FillRule)(shape % 2);
            Vector4[] edges = Shape(random, 3 + random.Next(30));
            cells.Set(edges, rule, scale, new Vector2(-10, -10), new Vector2(110, 70));
            for (int i = 0; i < 2_000; i++)
            {
                var point = new Vector2((random.NextSingle() * 120) - 10, (random.NextSingle() * 80) - 10);
                var shift = new Vector2(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f);
                bool expected = IsInside(Turns(edges, point), rule);
                Assert.Equal(expected, IsInside(cells, (point * scale) - cells.Origin, shift, rule));
            }
        }
    }

    /// <summary>
    /// A large solid shape takes few cells: those along its edges, and one run a row between them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square of 800 units.
    ///
    /// Steps:
    /// - Sort its edges.
    ///
    /// Expected:
    /// - The middle rows have three cells each, of which the one in the middle has no edges and takes every column between.
    /// </remarks>
    [Fact]
    public void Set_LargeSquare_JoinsTheCellsInside()
    {
        var cells = new PathCells();
        cells.Set(
            [new(0, 0, 800, 0), new(800, 0, 800, 800), new(800, 800, 0, 800), new(0, 800, 0, 0)],
            FillRule.NonZero,
            1,
            Vector2.Zero,
            new Vector2(800)
        );
        PathCell[] row = [.. cells.Cells.ToArray().Where(cell => cell.Row == 20)];
        Assert.Equal(3, row.Length);
        Assert.Equal([1, 0, 1], row.Select(cell => cell.Count));
        Assert.Equal(row[0].Column + 1, row[1].Column);
        Assert.Equal(row[2].Column, row[1].Column + row[1].Columns);
    }

    /// <summary>
    /// Edges outside the area, on every side and very far away, leave the cells inside it right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A square a million units wide around the area, and the same with a hole in the area.
    ///
    /// Steps:
    /// - Sort the edges for the area of 100 by 100 units.
    ///
    /// Expected:
    /// - Every point of the area is inside, but for those in the hole.
    /// </remarks>
    [Fact]
    public void Set_ShapeLargerThanTheArea_KeepsWhatIsInside()
    {
        const float Far = 1_000_000;
        Vector4[] around = [new(-Far, -Far, Far, -Far), new(Far, -Far, Far, Far), new(Far, Far, -Far, Far), new(-Far, Far, -Far, -Far)];
        Vector4[] hole = [new(40, 40, 40, 60), new(40, 60, 60, 60), new(60, 60, 60, 40), new(60, 40, 40, 40)];
        var cells = new PathCells();
        cells.Set(around, FillRule.NonZero, 1, Vector2.Zero, new Vector2(100));
        Assert.True(IsInside(cells, new Vector2(1, 1) - cells.Origin, Vector2.Zero, FillRule.NonZero));
        Assert.True(IsInside(cells, new Vector2(99, 99) - cells.Origin, Vector2.Zero, FillRule.NonZero));

        cells.Set([.. around, .. hole], FillRule.NonZero, 1, Vector2.Zero, new Vector2(100));
        Assert.True(IsInside(cells, new Vector2(30, 50) - cells.Origin, Vector2.Zero, FillRule.NonZero));
        Assert.False(IsInside(cells, new Vector2(50, 50) - cells.Origin, Vector2.Zero, FillRule.NonZero));
        Assert.True(IsInside(cells, new Vector2(70, 50) - cells.Origin, Vector2.Zero, FillRule.NonZero));
        Assert.True(IsInside(cells, new Vector2(50, 99) - cells.Origin, Vector2.Zero, FillRule.NonZero));

        // The last row of the area holds the hole's lower side, with the shape under it.
        cells.Set([.. around, .. hole], FillRule.NonZero, 1, Vector2.Zero, new Vector2(100, 61));
        Assert.True(IsInside(cells, new Vector2(50, 62.5f) - cells.Origin, Vector2.Zero, FillRule.NonZero));
    }

    /// <summary>
    /// The cells of a flat shape are only as high as it is, with a unit on each side for its smoothed edges, and those of a shape whose inside
    /// goes on above or below its edges reach there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A band of 200 by 3 units at (0, 5), and a rectangle of 300 by 200 around it with the band cut out.
    ///
    /// Steps:
    /// - Sort the edges of each.
    ///
    /// Expected:
    /// - Each cell of the band starts and ends less than two units from it. Those of the rectangle in the row of the band are as high as a cell.
    /// </remarks>
    [Fact]
    public void Set_FlatShape_TakesTheUnitsItReaches()
    {
        Vector4[] band = [new(0, 5, 200, 5), new(200, 5, 200, 8), new(200, 8, 0, 8), new(0, 8, 0, 5)];
        var cells = new PathCells();
        cells.Set(band, FillRule.NonZero, 1, new Vector2(0, 5), new Vector2(200, 8));
        Assert.All(cells.Cells.ToArray(), cell =>
        {
            Assert.InRange(cells.Origin.Y + (cell.Row * PathCells.Size) + cell.Top, 3, 4);
            Assert.InRange(cells.Origin.Y + (cell.Row * PathCells.Size) + cell.Bottom, 9, 10);
        });

        Vector4[] around = [new(-50, -95, 250, -95), new(250, -95, 250, 105), new(250, 105, -50, 105), new(-50, 105, -50, -95)];
        cells.Set([.. around, .. band], FillRule.EvenOdd, 1, new Vector2(-50, -95), new Vector2(250, 105));
        int row = (int)((6 - cells.Origin.Y) / PathCells.Size);
        Assert.All(cells.Cells.ToArray().Where(cell => cell.Row == row), cell => Assert.Equal((0, PathCells.Size), (cell.Top, cell.Bottom)));
    }

    /// <summary>
    /// Sorting a shape of the same size again allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A random shape, sorted once.
    ///
    /// Steps:
    /// - Sort it 100 times.
    ///
    /// Expected:
    /// - 0 bytes on this thread.
    /// </remarks>
    [Fact]
    public void Set_Again_AllocatesNothing()
    {
        Vector4[] edges = Shape(new Random(5), 40);
        var cells = new PathCells();
        cells.Set(edges, FillRule.NonZero, 1, Vector2.Zero, new Vector2(100, 60));
        _ = PerformanceAssert.DoesNotAllocate(100, _ => cells.Set(edges, FillRule.NonZero, 1, Vector2.Zero, new Vector2(100, 60)));
    }

    private static bool IsInside(int turns, FillRule rule) => rule == FillRule.EvenOdd ? (turns & 1) != 0 : turns != 0;

    private static Vector4[] Shape(Random random, int corners)
    {
        var points = new Vector2[corners];
        for (int i = 0; i < corners; i++)
        {
            var point = new Vector2(random.NextSingle() * 100, random.NextSingle() * 60);
            points[i] = random.Next(3) switch
            {
                0 => Vector2.Round(point),
                1 when i > 0 => random.Next(2) == 0 ? point with { X = points[i - 1].X } : point with { Y = points[i - 1].Y },
                _ => point,
            };
        }

        return [.. points.Select((point, i) => new Vector4(point, points[(i + 1) % corners].X, points[(i + 1) % corners].Y))];
    }

    private static int Turns(ReadOnlySpan<Vector4> edges, Vector2 point)
    {
        int turns = 0;
        foreach (Vector4 edge in edges)
        {
            turns += Crossing(edge, point);
        }

        return turns;
    }

    // From the definition: the turns at the top left of the cell's margin, then what the way down its left side crosses, then what the
    // way right from there crosses. The shift takes the cell of a point beside the one asked for, which the margin covers.
    private static bool IsInside(PathCells cells, Vector2 point, Vector2 shift, FillRule rule)
    {
        Vector2 place = (point + shift) / PathCells.Size;
        int column = (int)MathF.Floor(place.X);
        int row = (int)MathF.Floor(place.Y);
        foreach (ref readonly PathCell cell in cells.Cells)
        {
            if (cell.Row != row || column < cell.Column || column >= cell.Column + cell.Columns)
            {
                continue;
            }

            float unit = (place.Y - row) * PathCells.Size;
            if (unit < cell.Top || unit >= cell.Bottom)
            {
                return false;
            }

            int turns = cell.Backdrop;
            if (cell.Count == 0)
            {
                return true;
            }

            float left = (cell.Column * PathCells.Size) - PathCells.Margin;
            foreach (Vector4 edge in cells.Edges.Slice(cell.Start, cell.Count))
            {
                turns += Crossing(edge, point);
                turns -= edge.X == left && edge.Z > left && point.Y >= edge.Y ? 1 : 0;
                turns += edge.Z == left && edge.X > left && point.Y >= edge.W ? 1 : 0;
            }

            return IsInside(turns, rule);
        }

        return false;
    }

    // What the edge adds for the way from the far left to the point.
    private static int Crossing(Vector4 edge, Vector2 point)
    {
        if (edge.Y <= point.Y == edge.W <= point.Y)
        {
            return 0;
        }

        double x = edge.X + (((double)point.Y - edge.Y) / ((double)edge.W - edge.Y) * ((double)edge.Z - edge.X));
        return x > point.X ? 0
            : edge.W > edge.Y ? 1
            : -1;
    }
}
