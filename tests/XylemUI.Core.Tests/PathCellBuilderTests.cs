using System.Numerics;
using System.Runtime.CompilerServices;

namespace XylemUI.Core.Tests;

/// <summary>
/// When the cells of paths are made, kept, and dropped (row R5, design §5.0, "How a path is drawn").
/// </summary>
public class PathCellBuilderTests
{
    private const string Star = "M120 10L162 140L52 60H188L78 140Z";

    /// <summary>
    /// A frame whose paths did not change computes and allocates nothing, also after a path moved and its scale changed a little.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A builder that has prepared a list with a filled and a stroked star.
    ///
    /// Steps:
    /// - Write the same list again and prepare it; then with the star moved by (0.4, 7.3) at 1.2 times the scale; then at 3 times.
    ///
    /// Expected:
    /// - The first two make no cells and allocate 0 bytes; the third makes both again.
    /// </remarks>
    [Fact]
    public void Prepare_NothingChanged_ComputesAndAllocatesNothing()
    {
        PathGeometry path = PathGeometry.Parse(Star);
        var builder = new PathCellBuilder();
        var list = new DisplayList();
        Frame(Matrix3x2.Identity);
        Frame(Matrix3x2.CreateScale(1.2f) * Matrix3x2.CreateTranslation(0.4f, 7.3f));
        Assert.Equal(2, builder.BuildCount);

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Frame(Matrix3x2.Identity);
        Frame(Matrix3x2.CreateScale(1.2f) * Matrix3x2.CreateTranslation(0.4f, 7.3f));
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(2, builder.BuildCount);

        Frame(Matrix3x2.CreateScale(3));
        Assert.Equal(4, builder.BuildCount);

        void Frame(Matrix3x2 transform)
        {
            list.Reset(1);
            list.PushTransform(transform);
            list.FillPath(path, Color.FromRgb(0));
            list.DrawPath(path, new Stroke(Color.FromRgb(0), 3));
            list.Pop();
            builder.BeginFrame();
            builder.Prepare(list);
            Assert.True(builder.CellCount > 0 && builder.EdgeCount > 0);
        }
    }

    /// <summary>
    /// A list keeps alive only the paths of its last frames: one that draws no path any more lets an app's paths, the shapes of dashed
    /// curves, and the paths of hit regions go.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A frame with 100 paths, filled and as hit regions, and 100 ellipses with dashes of different sizes. The test holds the paths and
    ///   the shapes only weakly.
    ///
    /// Steps:
    /// - Reset the list three times, as frames without paths do, prepare each, and collect the garbage.
    ///
    /// Expected:
    /// - None of the paths and shapes is alive.
    /// </remarks>
    [Fact]
    public void Reset_WithoutPaths_FreesThoseOfTheFramesBefore()
    {
        var builder = new PathCellBuilder();
        var list = new DisplayList();
        List<WeakReference> paths = Draw(list, builder);
        for (int i = 0; i < 3; i++)
        {
            list.Reset(1);
            builder.BeginFrame();
            builder.Prepare(list);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.Equal(300, paths.Count);
        Assert.DoesNotContain(paths, static path => path.IsAlive);
        GC.KeepAlive(list);
        GC.KeepAlive(builder);

        // Not inlined, so that no local of the test holds a path.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static List<WeakReference> Draw(DisplayList list, PathCellBuilder builder)
        {
            var paths = new List<WeakReference>();
            list.Reset(1);
            for (int i = 0; i < 100; i++)
            {
                PathGeometry hit = PathGeometry.Parse("M0 0L20 0L0 20Z");
                paths.Add(new WeakReference(hit));
                list.HitRegion(new NodeHandle(3, 1), hit);
                list.FillPath(PathGeometry.Parse("M0 0L10 0L0 10Z"), Color.FromRgb(0));
                list.DrawEllipse(50, 50, 20 + i, 200, new Stroke(Color.FromRgb(0), 2, Dash: new Dash(5, 3)));
            }

            builder.BeginFrame();
            builder.Prepare(list);
            foreach (ref readonly PathRecord record in list.Paths)
            {
                paths.Add(new WeakReference(record.Path));
            }

            return paths;
        }
    }

    /// <summary>
    /// Dashed lines, ellipses, and arcs that are drawn as paths keep their cells while they do not change, also when they move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Draw a line with a pattern of four lengths, ten ellipses of different sizes with dashes, and an arc with the pattern; prepare the
    ///   frame. Do it again twice, the second time 7.3 to the right.
    /// - Then make every ellipse half a pixel larger and as large as before by turns in 30 frames, and measure the last ten.
    ///
    /// Expected:
    /// - The first frame computes 12 shapes; the next two compute none and allocate nothing.
    /// - A frame whose ellipses change computes those ten, and allocates nothing once it has run a few times.
    /// </remarks>
    [Fact]
    public void Prepare_DashedCurves_AreKeptWhileTheyDoNotChange()
    {
        var pattern = new Dash(new DashPattern(6, 2, 1, 2));
        var builder = new PathCellBuilder();
        var list = new DisplayList();

        // The first comparison of two strokes in the process makes the comparers of their values, 88 bytes once.
        Assert.Equal(new Stroke(default, 3, Dash: pattern), new Stroke(default, 3, Dash: pattern));
        Frame(0, 0);
        Assert.Equal(12, builder.BuildCount);

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Frame(0, 0);
        Frame(7.3f, 0);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(12, builder.BuildCount);

        for (int i = 1; i <= 10; i++)
        {
            Frame(0, 0.5f);
            Frame(0, 0);
        }

        int made = builder.BuildCount;
        PerformanceAssert.EndBackgroundGc();
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i <= 5; i++)
        {
            Frame(0, 0.5f);
            Frame(0, 0);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(100, builder.BuildCount - made);

        void Frame(float x, float larger)
        {
            list.Reset(1);
            list.PushTransform(Matrix3x2.CreateTranslation(x, 0));
            list.DrawLine(0, 0, 100, 30, new Stroke(Color.FromRgb(0), 3, Dash: pattern));
            for (int i = 0; i < 10; i++)
            {
                list.DrawEllipse(50, 50, 20 + i + larger, 40, new Stroke(Color.FromRgb(0), 2, Dash: new Dash(5, 3)));
            }

            list.DrawArc(50, 50, 30, 20, 200, new Stroke(Color.FromRgb(0), 2, Dash: pattern));
            list.Pop();
            builder.BeginFrame();
            builder.Prepare(list);
        }
    }

    /// <summary>
    /// A shape written again in each frame writes over its own cells: once they have grown, a frame allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape written with <see cref="PathBuilder.BuildInto"/> and drawn as a line in 40 frames, with a point that moves.
    ///
    /// Steps:
    /// - Write and draw it in 40 more frames, with the same places of the point.
    ///
    /// Expected:
    /// - Each frame makes the cells once, 0 bytes are allocated, and the bytes kept do not grow.
    /// </remarks>
    [Fact]
    public void Prepare_ShapeWrittenEachFrame_WritesOverItsCells()
    {
        var path = new PathGeometry();
        var shape = new PathBuilder();
        var builder = new PathCellBuilder();
        var list = new DisplayList();
        Run();
        Run();
        long kept = builder.Bytes;
        int made = builder.BuildCount;

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Run();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(40, builder.BuildCount - made);
        Assert.Equal(kept, builder.Bytes);

        void Run()
        {
            for (int i = 0; i < 40; i++)
            {
                shape.Reset();
                shape.MoveTo(0, 0).LineTo(100, 5 * i).LineTo(200, 0).BuildInto(path);
                list.Reset(1);
                list.DrawPath(path, new Stroke(Color.FromRgb(0), 3));
                builder.BeginFrame();
                builder.Prepare(list);
            }
        }
    }

    /// <summary>
    /// A shape that does not change but whose line's width does keeps the cells of four widths, and a shape drawn at two scales by turns
    /// keeps both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A builder and a star.
    ///
    /// Steps:
    /// - Draw it in 20 frames, each with a wider line, and note the bytes after 8.
    /// - Fill it at scale 1 and at scale 3 by turns, 10 times each.
    ///
    /// Expected:
    /// - The bytes after 20 frames are at most twice those after 8, for wider lines have larger arrays.
    /// - The fills make 2 cells in all.
    /// </remarks>
    [Fact]
    public void Prepare_WidthsAndScales_KeepAFewCells()
    {
        PathGeometry path = PathGeometry.Parse(Star);
        var builder = new PathCellBuilder();
        var list = new DisplayList();
        long early = 0;
        for (int i = 0; i < 20; i++)
        {
            list.Reset(1);
            list.DrawPath(path, new Stroke(Color.FromRgb(0), 1 + (i * 0.1f)));
            builder.BeginFrame();
            builder.Prepare(list);
            early = i == 7 ? builder.Bytes : early;
        }

        Assert.InRange(builder.Bytes, early, early * 2);
        int made = builder.BuildCount;
        for (int i = 0; i < 20; i++)
        {
            list.Reset(1 + ((i % 2) * 2));
            list.FillPath(path, Color.FromRgb(0));
            builder.BeginFrame();
            builder.Prepare(list);
        }

        Assert.Equal(2, builder.BuildCount - made);
    }

    /// <summary>
    /// Past the limit, the cells not drawn for longest are dropped first, and those of a shape drawn again are made again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A builder that has drawn ten stars, one in each draw; the limit is then set to the bytes they take less 1.
    ///
    /// Steps:
    /// - Start a draw; prepare the last star, then the first.
    ///
    /// Expected:
    /// - At most three quarters of the limit are kept.
    /// - The last star's cells are the ones made before, and the first star's are made again.
    /// </remarks>
    [Fact]
    public void BeginFrame_PastTheLimit_DropsTheOldest()
    {
        PathGeometry[] paths = [.. Enumerable.Range(0, 10).Select(_ => PathGeometry.Parse(Star))];
        var builder = new PathCellBuilder();
        var list = new DisplayList();
        foreach (PathGeometry path in paths)
        {
            builder.BeginFrame();
            Draw(path);
        }

        long limit = builder.Bytes - 1;
        builder.BeginFrame(limit);
        Assert.InRange(builder.Bytes, 1, limit * 3 / 4);
        Draw(paths[9]);
        Assert.Equal(10, builder.BuildCount);
        Draw(paths[0]);
        Assert.Equal(11, builder.BuildCount);

        void Draw(PathGeometry path)
        {
            list.Reset(1);
            list.FillPath(path, Color.FromRgb(0));
            builder.Prepare(list);
        }
    }

    /// <summary>
    /// A shape written again between two commands of one list keeps the cells of both, and a very large shape has a bounded number of cells.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape that is written again; a triangle of 3 million by 3 million logical pixels.
    ///
    /// Steps:
    /// - Fill the shape small, write it again larger, and fill it in the same list; then fill the triangle in a list of its own.
    ///
    /// Expected:
    /// - The two records have different cells, the second with more of them.
    /// - The triangle has cells, at most 513 by 513.
    /// </remarks>
    [Fact]
    public void Prepare_WrittenAgainAndVeryLarge_HaveTheirCells()
    {
        var path = new PathGeometry();
        var builder = new PathCellBuilder();
        var list = new DisplayList();
        new PathBuilder().MoveTo(0, 0).LineTo(20, 0).LineTo(0, 20).BuildInto(path);
        list.FillPath(path, Color.FromRgb(0));
        new PathBuilder().MoveTo(0, 0).LineTo(200, 0).LineTo(0, 200).BuildInto(path);
        list.FillPath(path, Color.FromRgb(0));
        builder.BeginFrame();
        builder.Prepare(list);
        PathCells first = list.PathsToPrepare[0].Cells!;
        PathCells second = list.PathsToPrepare[1].Cells!;
        Assert.NotSame(first, second);
        Assert.True(first.Cells.Length < second.Cells.Length);

        list.Reset(1);
        list.FillPath(PathGeometry.Parse("M0 0H3000000L0 3000000Z"), Color.FromRgb(0));
        builder.BeginFrame();
        builder.Prepare(list);
        Assert.InRange(builder.CellCount, 1, 513 * 513);
    }
}
