using System.Numerics;

namespace XylemUI.Core.Tests;

// The bounds of what a display list draws, which size the picture of a popup over a native view (design §5.0.6, "ポップアップの層の持ち方";
// row NV1). Text is in PopupOverNativeViewTests, as it needs a font.
public sealed class InkListTests
{
    private static readonly Color Red = Color.FromRgb(0xCC3333);

    /// <summary>
    /// The ink is the union of what the commands draw: a shadow with its blur, a clipped child as far as its clip, and a moved one
    /// where it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 2 that gathers its ink.
    ///
    /// Steps:
    /// - Draw the shadow of (50, 50, 20, 20) with a blur of 10, whose reach is 15; fill (60, 60, 500, 10) inside a clip of
    ///   (60, 60, 40, 10); fill (0, 0, 10, 10) moved by (55, 90).
    ///
    /// Expected:
    /// - (70, 70) to (200, 200): the shadow's left and top, the clip's right, and the moved rectangle's bottom, in physical pixels.
    /// </remarks>
    [Fact]
    public void Ink_IsTheUnionOfWhatIsDrawn()
    {
        DisplayList list = Gathering(2);

        list.DrawShadow(50, 50, 20, 20, default, new BoxShadow(Red, default, 10));
        list.PushClip(60, 60, 40, 10, default);
        list.FillRect(60, 60, 500, 10, Red);
        list.Pop();
        list.PushTransform(Matrix3x2.CreateTranslation(55, 90));
        list.FillRect(0, 0, 10, 10, Red);
        list.Pop();

        Assert.Equal(new Vector4(70, 70, 200, 200), list.Ink(1000, 1000, out bool hasBackdrop));
        Assert.False(hasBackdrop);
    }

    /// <summary>
    /// A path is ink as far as it reaches, with half a line's width and the pixel its edge is smoothed over.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 2 that gathers its ink, and a path from (20, 30) to (60, 30) and (60, 50).
    ///
    /// Steps:
    /// - Fill the path; in another list, draw a line of 4 along it, moved by (100, 0).
    ///
    /// Expected:
    /// - The fill's ink is (39, 59) to (121, 101). The line's holds (236, 56) to (324, 104), and is within the window of 1,000 by 1,000.
    /// </remarks>
    [Fact]
    public void Ink_HoldsAPath()
    {
        PathGeometry path = new PathBuilder().MoveTo(20, 30).LineTo(60, 30).LineTo(60, 50).Build();
        DisplayList filled = Gathering(2);
        filled.FillPath(path, Red);
        DisplayList drawn = Gathering(2);
        drawn.PushTransform(Matrix3x2.CreateTranslation(100, 0));
        drawn.DrawPath(path, new Stroke(Red, 4));
        drawn.Pop();

        Assert.Equal(new Vector4(39, 59, 121, 101), filled.Ink(1000, 1000, out _));
        Vector4 line = drawn.Ink(1000, 1000, out _);
        Assert.True(line.X is > 0 and <= 236 && line.Y is > 0 and <= 56 && line.Z is >= 324 and < 1000 && line.W is >= 104 and < 1000, $"{line}");
    }

    /// <summary>
    /// The shadow of a path is ink as far as its blur reaches, where its offset puts it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 2 that gathers its ink, and a path from (20, 30) to (60, 30) and (60, 50).
    ///
    /// Steps:
    /// - Write the path's shadow with an offset of (10, 5) and a blur of 8.
    ///
    /// Expected:
    /// - The path's box is (40, 60) to (120, 100) physical pixels, moved by (20, 10). The blur's standard deviation is 8 pixels and reaches
    ///   three of them, and one more for the smoothed edge: (35, 45) to (165, 135).
    /// </remarks>
    [Fact]
    public void Ink_HoldsThePathsShadow()
    {
        PathGeometry path = new PathBuilder().MoveTo(20, 30).LineTo(60, 30).LineTo(60, 50).Build();
        DisplayList list = Gathering(2);

        list.DrawShadow(path, new PathShadow(Red, new Vector2(10, 5), 8));

        Assert.Equal(new Vector4(35, 45, 165, 135), list.Ink(1000, 1000, out _));
    }

    /// <summary>
    /// A rectangle under everything else that covers the window is a backdrop and no ink, also in the group of its fade; one that does
    /// not cover the window, or that lies over something, is ink.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1 that gathers its ink, for a window of 200 by 100.
    ///
    /// Steps:
    /// - In a group of the case's opacity, fill a dot at (40, 40, 5, 5) when the case has one under the rectangle; then (0, 0) by the
    ///   case's size; then (50, 50, 10, 10).
    ///
    /// Expected:
    /// - With a backdrop, the ink is (50, 50) to (60, 60); without, (0, 0) to the case's size.
    /// </remarks>
    /// <param name="opacity">The group's opacity.</param>
    /// <param name="dot">Whether something is under the rectangle.</param>
    /// <param name="width">The rectangle's width.</param>
    /// <param name="expected">Whether it is a backdrop.</param>
    [Theory]
    [InlineData(1, false, 200, true)]
    [InlineData(0.25f, false, 200, true)]
    [InlineData(0.25f, true, 200, false)]
    [InlineData(1, false, 199, false)]
    public void Ink_LeavesABackdropOut(float opacity, bool dot, float width, bool expected)
    {
        DisplayList list = Gathering(1);

        list.PushOpacity(opacity);
        if (dot)
        {
            list.FillRect(40, 40, 5, 5, Red);
        }

        list.FillRect(0, 0, width, 100, new Color(0, 0, 0, 77));
        list.FillRect(50, 50, 10, 10, Red);
        list.Pop();

        Vector4 ink = list.Ink(200, 100, out bool hasBackdrop);
        Assert.Equal((expected, expected ? new Vector4(50, 50, 60, 60) : new Vector4(0, 0, width, 100)), (hasBackdrop, ink));
    }

    /// <summary>
    /// Gathering the ink changes nothing of what is drawn, and ends with the next reset, after which the ink is the whole window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two display lists, one that gathers its ink.
    ///
    /// Steps:
    /// - Write a rectangle, and a group of 0.5 with two rectangles apart, into both; compare them. Reset the first and write a
    ///   rectangle of (10, 10, 10, 10).
    ///
    /// Expected:
    /// - The same commands, rectangles, and groups, the group no layer; after the reset, the ink is the window's (0, 0, 200, 100).
    /// </remarks>
    [Fact]
    public void GatheringInk_ChangesNothingDrawn_UntilTheReset()
    {
        DisplayList list = Gathering(1);
        var plain = new DisplayList();
        foreach (DisplayList written in (DisplayList[])[list, plain])
        {
            written.FillRect(0, 0, 50, 50, Red);
            written.PushOpacity(0.5f);
            written.FillRect(0, 0, 20, 20, Red);
            written.FillRect(30, 0, 20, 20, Red);
            written.Pop();
        }

        Assert.Equal(plain.Commands.ToArray(), list.Commands.ToArray());
        Assert.Equal(plain.Rects.ToArray(), list.Rects.ToArray());
        Assert.Equal((plain.Groups[0].Layer, plain.Groups[0].Right), (list.Groups[0].Layer, list.Groups[0].Right));
        Assert.False(list.Groups[0].Layer);

        list.Reset();
        list.FillRect(10, 10, 10, 10, Red);

        Assert.Equal(new Vector4(0, 0, 200, 100), list.Ink(200, 100, out _));
    }

    private static DisplayList Gathering(float scale)
    {
        var list = new DisplayList();
        list.Reset(scale);
        list.GatherInk();
        return list;
    }
}
