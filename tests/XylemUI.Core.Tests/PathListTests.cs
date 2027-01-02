using System.Numerics;

namespace XylemUI.Core.Tests;

/// <summary>
/// What the display list writes for a path (row R5, design §5.0, "The API of paths"), and which points a path's hit region holds.
/// </summary>
public class PathListTests
{
    private static readonly Color Red = Color.FromRgb(0xFF0000);
    private static readonly NodeHandle Node = new(3, 1);

    /// <summary>
    /// A filled and a stroked path keep the shape as it is given, and their gradients' boxes are around the shape and around its line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 2, moved by (5, 7); a triangle in the box (10, 20) to (40, 30).
    ///
    /// Steps:
    /// - Fill it, and stroke it with a width of 4.
    ///
    /// Expected:
    /// - Two commands of the shape itself, without a copy, at the move times the scale.
    /// - The box of the fill is the triangle's, and that of the stroke is 2 logical pixels larger on each side.
    /// - The shape count is 2.
    /// </remarks>
    [Fact]
    public void FillAndDrawPath_WriteTheShapeAndItsBox()
    {
        PathGeometry path = PathGeometry.Parse("M10 20H40L25 30Z", FillRule.EvenOdd);
        var list = new DisplayList();
        list.Reset(2);
        list.PushTransform(Matrix3x2.CreateTranslation(5, 7));
        list.FillPath(path, Red);
        list.DrawPath(path, new Stroke(Red, 4));
        list.Pop();

        Assert.Equal(2, list.ShapeCount);
        List<PathRecord> paths = Read(list);
        Assert.Equal(2, paths.Count);
        Assert.All(paths, record => Assert.Same(path, record.Path));
        Assert.All(paths, record => Assert.Equal(-1, record.VerbStart));
        Assert.All(paths, record => Assert.Equal(new Vector2(10, 14), record.Offset));
        Assert.Equal(FillRule.EvenOdd, paths[0].FillRule);
        Assert.False(paths[0].IsStroke);
        Assert.Equal(new Vector4(30, 54, 60, 20), paths[0].Box);
        Assert.True(paths[1].IsStroke);
        Assert.Equal(new Vector4(26, 50, 68, 28), paths[1].Box);
    }

    /// <summary>
    /// A path without anything to draw writes no command.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty shape, a level line, and a triangle.
    ///
    /// Steps:
    /// - Fill the empty shape and the line; stroke the empty shape, and the triangle with a width of 0.
    ///
    /// Expected:
    /// - No command.
    /// </remarks>
    [Fact]
    public void FillAndDrawPath_NothingToDraw_WriteNothing()
    {
        var list = new DisplayList();
        list.FillPath(new PathGeometry(), Red);
        list.FillPath(PathGeometry.Parse("M0 5H10"), Red);
        list.DrawPath(new PathGeometry(), new Stroke(Red, 2));
        list.DrawPath(PathGeometry.Parse("M0 0H9L4 9Z"), new Stroke(Red, 0));
        Assert.Equal(0, list.CommandCount);
    }

    /// <summary>
    /// A stroke that cannot be drawn throws and writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A shape, and strokes with a negative width, a miter limit below 1, and dashes of length 0.
    ///
    /// Steps:
    /// - Stroke the shape and write its hit region with each.
    ///
    /// Expected:
    /// - Each throws, and no command or region is written.
    /// </remarks>
    [Fact]
    public void DrawPath_BadStroke_Throws()
    {
        PathGeometry path = PathGeometry.Parse("M0 0H9");
        var list = new DisplayList();
        Stroke[] bad = [new(Red, -1), new(Red, 1, MiterLimit: 0.5f), new(Red, 1, Dash: new Dash(0, 0))];
        foreach (Stroke stroke in bad)
        {
            _ = Assert.ThrowsAny<ArgumentException>(() => list.DrawPath(path, stroke));
            _ = Assert.ThrowsAny<ArgumentException>(() => list.HitRegion(Node, path, stroke));
        }

        Assert.Equal(0, list.CommandCount);
        Assert.Equal(0, list.HitEntries.Length);
    }

    /// <summary>
    /// A shape that is written again between two commands is drawn and hit as it was at each.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One shape made with the constructor.
    ///
    /// Steps:
    /// - Make it a square at 0, fill it and write its region; make it a square at 100, and do the same; then empty it.
    ///
    /// Expected:
    /// - The commands read the points of the first and of the second square.
    /// - A point in each square hits its own node, and a point between them hits none.
    /// </remarks>
    [Fact]
    public void RewritablePath_WrittenAgain_KeepsWhatWasDrawn()
    {
        var path = new PathGeometry();
        var builder = new PathBuilder();
        var list = new DisplayList();
        var second = new NodeHandle(4, 1);
        Square(0);
        list.FillPath(path, Red);
        list.HitRegion(Node, path);
        Square(100);
        list.FillPath(path, Red);
        list.HitRegion(second, path);
        builder.Reset();
        builder.BuildInto(path);

        DisplayListReader reader = list.GetReader();
        Assert.True(reader.TryNext(out _));
        Assert.Equal(new Vector2(0, 0), reader.ReadPath().Points[0]);
        Assert.True(reader.TryNext(out _));
        Assert.Equal(new Vector2(100, 0), reader.ReadPath().Points[0]);
        Assert.Equal(Node, list.HitTestAt(new Vector2(5, 5)));
        Assert.Equal(second, list.HitTestAt(new Vector2(105, 5)));
        Assert.Equal(default, list.HitTestAt(new Vector2(50, 5)));

        void Square(float x)
        {
            builder.Reset();
            _ = builder.MoveTo(x, 0).LineTo(x + 10, 0).LineTo(x + 10, 10).LineTo(x, 10).Close();
            builder.BuildInto(path);
        }
    }

    /// <summary>
    /// A path's region holds the points that are drawn: not those in a hole, between dashes, or outside a clip, and in the coordinates of
    /// the transform it was written in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 2, with a rotation of 90 degrees around the origin and a move; in it, a square with a hole.
    /// - A dashed line in a clip that ends in its third dash.
    ///
    /// Steps:
    /// - Hit points in the square, in its hole, in the first dash, in the first space, and in the third dash on both sides of the clip.
    ///
    /// Expected:
    /// - Those that are drawn hit.
    /// </remarks>
    [Fact]
    public void HitRegion_Path_HoldsWhatIsDrawn()
    {
        var list = new DisplayList();
        list.Reset(2);
        list.PushTransform(Matrix3x2.CreateRotation(MathF.PI / 2) * Matrix3x2.CreateTranslation(100, 0));
        list.HitRegion(Node, PathGeometry.Parse("M0 0H30V30H0ZM10 10H20V20H10Z", FillRule.EvenOdd));
        list.Pop();
        list.PushClip(0, 100, 45, 50, default);
        list.HitRegion(Node, PathGeometry.Parse("M0 110H100"), new Stroke(Red, 6, Dash: new Dash(10, 10)));
        list.Pop();

        // (x, y) of the square is at (100 - y, x).
        Assert.True(Hits(100 - 25, 5));
        Assert.False(Hits(100 - 15, 15));
        Assert.False(Hits(100 - 35, 5));
        Assert.True(Hits(5, 112));
        Assert.False(Hits(15, 112));
        Assert.False(Hits(5, 114));
        Assert.True(Hits(43, 112));
        Assert.False(Hits(47, 112));

        bool Hits(float x, float y) => list.HitTestAt(new Vector2(x, y) * 2) == Node;
    }

    /// <summary>
    /// A line, an ellipse, and an arc with more than two dash lengths, and an ellipse with any, are drawn as paths, whose gradients keep
    /// the box they have without dashes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Dashes of three lengths, and of two.
    ///
    /// Steps:
    /// - Draw a line, a circle, and an arc of a quarter with three lengths, an ellipse with two, and a circle with two.
    ///
    /// Expected:
    /// - The first four are paths and the last is an arc.
    /// - The box of the quarter's gradient is the whole circle's grown by half the width.
    /// </remarks>
    [Fact]
    public void Curves_DashesOfThePath_AreDrawnAsPaths()
    {
        var three = new Stroke(Red, 2, Dash: new Dash(new DashPattern(5, 3, 1)));
        var two = new Stroke(Red, 2, Dash: new Dash(5, 3));
        var list = new DisplayList();
        list.DrawLine(0, 0, 50, 10, three);
        list.DrawEllipse(50, 50, 20, 20, three);
        list.DrawArc(50, 50, 20, 0, 90, three);
        list.DrawEllipse(50, 50, 20, 10, two);
        list.DrawEllipse(50, 50, 20, 20, two);
        Assert.Equal([CommandTag.Path, CommandTag.Path, CommandTag.Path, CommandTag.Path, CommandTag.Arc], list.Commands.ToArray());
        Assert.Equal(new Vector4(-1, -1, 52, 12), list.Paths[0].Box);
        Assert.Equal(new Vector4(29, 29, 42, 42), list.Paths[2].Box);
        Assert.Equal(new Vector4(29, 39, 42, 22), list.Paths[3].Box);
    }

    /// <summary>
    /// A path in an opacity group counts for its overlap and its bounds.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two groups at half opacity.
    ///
    /// Steps:
    /// - Draw two paths that overlap in the first, and two apart in the second.
    ///
    /// Expected:
    /// - The first is a layer and the second is not.
    /// </remarks>
    [Fact]
    public void FillPath_InGroups_CountsForTheOverlap()
    {
        PathGeometry path = PathGeometry.Parse("M0 0H20V20Z");
        PathGeometry near = PathGeometry.Parse("M10 0H30V20Z");
        PathGeometry far = PathGeometry.Parse("M50 0H70V20Z");
        var list = new DisplayList();
        list.PushOpacity(0.5f);
        list.FillPath(path, Red);
        list.FillPath(near, Red);
        list.Pop();
        list.PushOpacity(0.5f);
        list.FillPath(path, Red);
        list.FillPath(far, Red);
        list.Pop();
        Assert.Equal([true, false], list.Groups.ToArray().Select(group => group.Layer));
    }

    /// <summary>
    /// A frame like the last one allocates nothing, with a shape that is written again in each.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One frame written.
    ///
    /// Steps:
    /// - Write 100 frames of a shape that moves, its stroke, its region, a dashed ellipse, and a hit test.
    ///
    /// Expected:
    /// - 0 bytes on this thread, after two frames that let the arrays grow.
    /// </remarks>
    [Fact]
    public void Paths_AFrameLikeTheLast_AllocatesNothing()
    {
        var list = new DisplayList();
        var path = new PathGeometry();
        var builder = new PathBuilder();
        var stroke = new Stroke(Red, 3, LineCap.Round, new Dash(5, 3), LineJoin.Round);
        Frame(0);
        Frame(1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            Frame(i % 2);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        void Frame(float shift)
        {
            list.Reset();
            builder.Reset();
            _ = builder.MoveTo(0, shift).CubicTo(10, 30, 20, -30 + shift, 30, 0).LineTo(30, 40).Close();
            builder.BuildInto(path);
            list.FillPath(path, Red);
            list.DrawPath(path, stroke);
            list.HitRegion(Node, path, stroke);
            list.DrawEllipse(50, 50, 20, 10, stroke);
            _ = list.HitTestAt(new Vector2(30, 20));
        }
    }

    private static List<PathRecord> Read(DisplayList list)
    {
        var paths = new List<PathRecord>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.Path:
                    paths.Add(reader.ReadPath().Record);
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                default:
                    reader.ReadPop();
                    break;
            }
        }

        return paths;
    }
}
