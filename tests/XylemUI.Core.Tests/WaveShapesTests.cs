using System.Numerics;

namespace XylemUI.Core.Tests;

/// <summary>
/// The shapes of wavy lines (row R5, design §5.0, "Paths — wavy lines").
/// </summary>
public class WaveShapesTests
{
    /// <summary>
    /// A wave is four times as long as the line is thick, and goes half the thickness up and then down.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Get a wave of thickness 2 from the start, 24 long, and one that starts 3 after the start, 5 long.
    ///
    /// Expected:
    /// - The first is three curves up and three down by turns, from (0, 0) to (24, 0), in the box from -1 to 1 up and down.
    /// - The second starts at the height of the first at 3, -0.75, ends 5 to the right at 0, and its length is that of the first
    ///   between 3 and 8.
    /// </remarks>
    [Fact]
    public void Get_AWaveAndAPiece_FollowTheLine()
    {
        var waves = new WaveShapes();
        PathGeometry whole = waves.Get(2, 0, 24);
        Assert.Equal([PathVerb.Move, .. Enumerable.Repeat(PathVerb.Quad, 6)], whole.Verbs.ToArray());
        Assert.True(whole.TryGetPoint(whole.Length, out Vector2 end, out _));
        Assert.Equal(24, end.X, 4);
        Assert.Equal(0, end.Y, 4);
        Assert.Equal(-1, At(whole, 2), 2);
        Assert.Equal(1, At(whole, 6), 2);

        PathGeometry piece = waves.Get(2, 3, 5);
        Assert.True(piece.TryGetPoint(0, out Vector2 from, out _));
        Assert.True(piece.TryGetPoint(piece.Length, out Vector2 to, out _));
        Assert.Equal(0, from.X, 4);
        Assert.Equal(-0.75f, from.Y, 4);
        Assert.Equal(5, to.X, 4);
        Assert.Equal(0, to.Y, 4);
        for (float x = 0.25f; x < 5; x += 0.25f)
        {
            Assert.Equal(At(whole, 3 + x), At(piece, x), 2);
        }
    }

    /// <summary>
    /// The same piece of a wave is the same shape, also a whole number of waves later, and the shapes kept are bounded.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Get a piece at 3, and at 3 + 16 with the same length; then 1,000 pieces of other lengths.
    ///
    /// Expected:
    /// - One shape for the first two; never more than <see cref="WaveShapes.Most"/> kept.
    /// </remarks>
    [Fact]
    public void Get_TheSamePiece_IsKept()
    {
        var waves = new WaveShapes();
        Assert.Same(waves.Get(2, 3, 5), waves.Get(2, 19, 5));
        for (int i = 1; i <= 1000; i++)
        {
            _ = waves.Get(2, 0, i);
            Assert.InRange(waves.Count, 1, WaveShapes.Most);
        }
    }

    // The height of a shape at a place from its left.
    private static float At(PathGeometry path, float x)
    {
        float low = 0;
        float high = path.Length;
        Vector2 point = default;
        for (int i = 0; i < 40; i++)
        {
            float middle = (low + high) / 2;
            Assert.True(path.TryGetPoint(middle, out point, out _));
            (low, high) = point.X < x ? (middle, high) : (low, middle);
        }

        return point.Y;
    }
}
