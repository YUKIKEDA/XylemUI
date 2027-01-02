using System.Numerics;
using System.Runtime.CompilerServices;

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
    /// The same piece of a wave is the same shape, also a whole number of waves later and in the next frame, however many there are; what
    /// a frame does not draw is let go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Get a piece at 3, and at 3 + 16 with the same length.
    /// - In each of three frames get 1,000 pieces of other lengths; then in one frame only one of them, and start another frame.
    /// - Then get pieces of a new length in each of 40 frames, and measure the last 20.
    ///
    /// Expected:
    /// - One shape for the first two.
    /// - The other two frames get the 1,000 shapes of the first, and the last of them allocates nothing.
    /// - One shape is kept at the end, and frames with a new shape each allocate nothing, as they write over one let go.
    /// </remarks>
    [Fact]
    public void Get_TheSamePiece_IsKeptWhileItIsDrawn()
    {
        var waves = new WaveShapes();
        Assert.Same(waves.Get(2, 3, 5), waves.Get(2, 19, 5));

        waves.BeginFrame();
        var shapes = new PathGeometry[1000];
        for (int i = 0; i < shapes.Length; i++)
        {
            shapes[i] = waves.Get(2, 0, i + 1);
        }

        // The first of these frames also lets the shape of the first two pieces go.
        long before = 0;
        int same = 0;
        for (int frame = 0; frame < 2; frame++)
        {
            PerformanceAssert.EndBackgroundGc();
            before = GC.GetAllocatedBytesForCurrentThread();
            waves.BeginFrame();
            for (int i = 0; i < shapes.Length; i++)
            {
                same += ReferenceEquals(shapes[i], waves.Get(2, 0, i + 1)) ? 1 : 0;
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(2 * shapes.Length, same);

        waves.BeginFrame();
        Assert.Same(shapes[6], waves.Get(2, 0, 7));
        waves.BeginFrame();
        Assert.Equal(1, waves.Count);

        for (int i = 0; i < 40; i++)
        {
            if (i == 20)
            {
                PerformanceAssert.EndBackgroundGc();
                before = GC.GetAllocatedBytesForCurrentThread();
            }

            waves.BeginFrame();
            _ = waves.Get(2, 0, 100 - i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>
    /// Only the shapes of the last frames are kept: when two frames draw no wavy line, the next one lets the memory go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A frame with 1,000 pieces of different lengths, held only weakly by the test.
    ///
    /// Steps:
    /// - Start three frames, of which the first two draw none, and collect the garbage.
    ///
    /// Expected:
    /// - No shape is kept, and none of the 1,000 is alive.
    /// </remarks>
    [Fact]
    public void BeginFrame_WithoutWaves_FreesTheShapes()
    {
        var waves = new WaveShapes();
        WeakReference[] shapes = Draw(waves);
        waves.BeginFrame();
        waves.BeginFrame();
        waves.BeginFrame();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.Equal(0, waves.Count);
        Assert.DoesNotContain(shapes, static shape => shape.IsAlive);
        GC.KeepAlive(waves);

        // Not inlined, so that no local of the test holds a shape.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] Draw(WaveShapes waves)
        {
            waves.BeginFrame();
            var shapes = new WeakReference[1000];
            for (int i = 0; i < shapes.Length; i++)
            {
                shapes[i] = new WeakReference(waves.Get(2, 0, i + 1));
            }

            return shapes;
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
