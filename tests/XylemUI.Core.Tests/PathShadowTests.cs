using System.Numerics;

namespace XylemUI.Tests;

// The shadow of a path in the display list (row R5, design §5.0, "How the shadow of a path is drawn"): what is written for the renderer, and
// how the blur is split.
public sealed class PathShadowTests
{
    private static readonly Color Gray = new(0, 0, 0, 0x40);

    /// <summary>
    /// A shadow is one command with the shape twice: where it is, to be cut out, and moved by the offset, at the scale of the blurred picture.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.5.
    ///
    /// Steps:
    /// - Draw a shadow of the triangle (10, 10), (50, 10), (10, 30), moved by (2, 4) with a blur of 16, between two fills of the triangle;
    ///   read the commands.
    ///
    /// Expected:
    /// - A path, a shadow, and a path, and the list ends. The shadow has its color; both of its shapes are the triangle, the second 3 right
    ///   and 6 down of the first, and only the first is cut out.
    /// - The standard deviation is 12 physical pixels, so the picture's pixels are 4 wide, and the second shape's span is a quarter.
    /// - The shadow reaches from (15 + 3 - 37, 15 + 6 - 37) to (75 + 3 + 37, 45 + 6 + 37).
    /// </remarks>
    [Fact]
    public void DrawShadow_Path_IsWrittenWithTheShapeTwice()
    {
        var list = new DisplayList();
        list.Reset(1.5f);
        PathGeometry triangle = Triangle();

        list.FillPath(triangle, Gray);
        list.DrawShadow(triangle, new PathShadow(Gray, new Vector2(2, 4), 16));
        list.FillPath(triangle, Gray);

        DisplayListReader reader = list.GetReader();
        Assert.True(reader.TryNext(out CommandTag tag) && tag == CommandTag.Path);
        _ = reader.ReadPath();
        Assert.True(reader.TryNext(out tag) && tag == CommandTag.PathShadow);
        PathShadowCommand shadow = reader.ReadPathShadow();
        Assert.Equal(Gray, shadow.Color);
        Assert.Same(triangle, shadow.Shape.Path);
        Assert.Same(triangle, shadow.Cast.Path);
        Assert.Equal(new Vector2(3, 6), shadow.Cast.Offset - shadow.Shape.Offset);
        Assert.Equal((true, false), (shadow.Shape.IsCutOut, shadow.Cast.IsCutOut));
        Assert.Equal((4, 1f, 0.25f), (shadow.Shadow.Blur.Step, shadow.Shape.Span, shadow.Cast.Span));
        Assert.Equal((new Vector2(-19, -16), new Vector2(115, 88)), (shadow.Shadow.Low, shadow.Shadow.High));
        Assert.True(reader.TryNext(out tag) && tag == CommandTag.Path);
        _ = reader.ReadPath();
        Assert.False(reader.TryNext(out _));
    }

    /// <summary>
    /// An empty path, one without an inside, and a transparent color write nothing, and a list written again has no shadow of before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1 with one shadow, which is then reset.
    ///
    /// Steps:
    /// - Draw the shadows of a path with no contour, of a level line, and of a triangle in a transparent color.
    ///
    /// Expected:
    /// - No command, no path, and no shadow.
    /// </remarks>
    [Fact]
    public void DrawShadow_NothingToShow_WritesNothing()
    {
        var list = new DisplayList();
        list.DrawShadow(Triangle(), new PathShadow(Gray, default, 4));
        Assert.Equal((1, 2, 1), (list.CommandCount, list.Paths.Length, list.PathShadows.Length));
        list.Reset(1);

        list.DrawShadow(new PathBuilder().Build(), new PathShadow(Gray, default, 4));
        list.DrawShadow(new PathBuilder().MoveTo(0, 5).LineTo(9, 5).Build(), new PathShadow(Gray, default, 4));
        list.DrawShadow(Triangle(), new PathShadow(new Color(9, 9, 9, 0), default, 4));

        Assert.Equal((0, 0, 0), (list.CommandCount, list.Paths.Length, list.PathShadows.Length));
    }

    /// <summary>
    /// A blur that is negative or not a number, and an offset that is not finite, are refused, and write nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list.
    ///
    /// Steps:
    /// - Draw the shadow of a triangle with the blur and the offset.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for the shadow, and no command.
    /// </remarks>
    /// <param name="blur">The blur radius.</param>
    /// <param name="offset">The offset to the right.</param>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(float.NaN, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    [InlineData(4, float.NaN)]
    [InlineData(4, float.NegativeInfinity)]
    public void DrawShadow_ValueThatIsNoLength_Throws(float blur, float offset)
    {
        var list = new DisplayList();

        Assert.Throws<ArgumentOutOfRangeException>("shadow", () => list.DrawShadow(Triangle(), new PathShadow(Gray, new Vector2(offset, 0), blur)));
        Assert.Equal(0, list.CommandCount);
    }

    /// <summary>
    /// An opacity group's bounds hold what the shadow reaches, and a shadow over a shape makes the group a layer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list at scale 1.
    ///
    /// Steps:
    /// - In a group of opacity 0.5, draw a shadow of the triangle, moved by (2, 4) with a blur of 8, and fill the triangle.
    ///
    /// Expected:
    /// - The group is a layer from (10 + 2 - 13, 10 + 4 - 13) to (50 + 2 + 13, 30 + 4 + 13).
    /// </remarks>
    [Fact]
    public void DrawShadow_InAGroup_GrowsItsBounds()
    {
        var list = new DisplayList();
        list.PushOpacity(0.5f);
        list.DrawShadow(Triangle(), new PathShadow(Gray, new Vector2(2, 4), 8));
        list.FillPath(Triangle(), Gray);
        list.Pop();

        DisplayListReader reader = list.GetReader();
        Assert.True(reader.TryNext(out CommandTag tag) && tag == CommandTag.PushOpacity);
        GroupCommand group = reader.ReadGroup();
        Assert.True(group.Layer);
        Assert.Equal((-1f, 1f, 66f, 46f), (group.X, group.Y, group.Width, group.Height));
    }

    /// <summary>
    /// The two passes of a blur, the mean over the picture's pixels, and the stretching of them together have the Gaussian's covariance.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Split blurs of standard deviations from 0.25 to 300 under transforms that turn and stretch by up to 4 to 1.
    ///
    /// Expected:
    /// - With a picture whose pixels are k wide: k² times the passes' variances, and (k² - 1) / 12 + k² / 6 where k is more than 1, sum to
    ///   the covariance of the transformed Gaussian, within 0.1 %.
    /// - The standard deviation in the picture is at most 16 of its pixels in each direction; and at least 1.99 in the narrow one when k is
    ///   more than 1.
    /// </remarks>
    /// <param name="sigma">The standard deviation.</param>
    /// <param name="turn">The angle, in radians.</param>
    /// <param name="across">The scale across, before the turn.</param>
    [Theory]
    [InlineData(0.25f, 0, 1)]
    [InlineData(3.99f, 0, 1)]
    [InlineData(4, 0, 1)]
    [InlineData(300, 0, 1)]
    [InlineData(6, 0.7f, 1)]
    [InlineData(6, 0, 4)]
    [InlineData(20, 0.7f, 4)]
    [InlineData(20, 1.5f, 0.25f)]
    public void PathBlur_ItsParts_SumToTheCovariance(float sigma, float turn, float across)
    {
        Matrix3x2 m = Matrix3x2.CreateScale(across, 1) * Matrix3x2.CreateRotation(turn);
        double square = sigma * sigma;
        double a = square * ((m.M11 * m.M11) + (m.M21 * m.M21));
        double b = square * ((m.M11 * m.M12) + (m.M21 * m.M22));
        double c = square * ((m.M12 * m.M12) + (m.M22 * m.M22));

        var blur = PathBlur.Of(sigma, m);

        double k = blur.Step;
        double own = k > 1 ? (((k * k) - 1) / 12) + (k * k / 6) : 0;
        Assert.Equal(1, ((k * k * blur.Down) + own) / c, 0.001);
        Assert.Equal(1, ((k * k * (blur.Across + (blur.Shear * blur.Shear * blur.Down))) + own) / a, 0.001);
        Assert.Equal(b / square, k * k * blur.Shear * blur.Down / square, 0.001);
        Assert.InRange(Math.Sqrt(Math.Max(a, c)) / k, 0, 16);
        Assert.True(k == 1 || Math.Min(across, 1) * sigma / k >= 1.99);
    }

    /// <summary>
    /// A shadow's text has its values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Record text is on, as in a debug build.
    ///
    /// Steps:
    /// - Take the text of a shadow.
    ///
    /// Expected:
    /// - The color, the offset, and the blur, as the compiler writes a record's.
    /// </remarks>
    [Fact]
    public void PathShadow_ToString_HasItsValues() =>
        Assert.Equal(
            "PathShadow { Color = Color { R = 0, G = 0, B = 0, A = 64, Packed = 1073741824 }, Offset = <0, 2>, BlurRadius = 4 }",
            new PathShadow(Gray, new Vector2(0, 2), 4).ToString()
        );

    private static PathGeometry Triangle() => new PathBuilder().MoveTo(10, 10).LineTo(50, 10).LineTo(10, 30).Close().Build();
}
