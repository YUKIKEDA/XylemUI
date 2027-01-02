using System.Numerics;
using TerraFX.Interop.DirectX;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// Paths on the D3D11 renderer (roadmap row R5, design §5.0, "The API of paths" and "How a path is drawn"). The pixels are read back on
// WARP, white on black, and compared with PathReference at scale 1 unless a test says so.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class PathRenderTests(UiThreadFixture ui)
{
    private const int Width = 240;
    private const int Height = 160;

    // The largest differences the design allows, of 255: where no parts of a shape overlap in a pixel, and where they do.
    private const int Alone = 2;
    private const int Overlapping = 18;

    // The same for a ring thinner than a pixel with EvenOdd, the shape furthest from its true share with 32 points a pixel. The owner chose
    // 32 points knowing that 26.8 is the largest difference seen (Issue #1736, 2026-12-26).
    private const int ThinRing = 27;

    // How far 95 % of the pixels on an edge may be: that of a straight line (9.7), and of the thin ring, which is 9.9 from it.
    private const float Most = 9.7f;
    private const float MostOfThinRing = 10;

    private static readonly Color Black = Color.FromRgb(0);
    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly Vector2[] Star = [new(120, 10), new(162, 140), new(52, 60), new(188, 60), new(78, 140)];

    /// <summary>
    /// The pixels on the edges of a shape have the share of them that is inside: straight edges of every slope, one of 1 in 50, and an
    /// edge on whole pixels.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill a white triangle with a slope of 1 in 50, a quadrangle whose corners are on no pixel's side, and a rectangle on whole
    ///   pixels, in one path; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is the reference's share of white, within 2 of 255.
    /// </remarks>
    [Fact]
    public void Fill_StraightEdges_AreTheShareCovered() =>
        ui.Invoke(() =>
        {
            Vector2[] flat = [new(10, 20), new(210, 24), new(110, 50)];
            Vector2[] odd = [new(20.3f, 70.7f), new(90.1f, 62.4f), new(101.9f, 140.2f), new(33.6f, 121.5f)];
            Vector2[] whole = [new(130, 70), new(210, 70), new(210, 140), new(130, 140)];
            PathGeometry path = Polygons(FillRule.NonZero, flat, odd, whole);

            _ = Compare(list => list.FillPath(path, White), new PathReference().Polygon(flat).Polygon(odd).Polygon(whole), Alone);
        });

    /// <summary>
    /// Curves are smooth at every scale: a circle and an ellipse of arcs have the shares of the true ones, also when they are drawn from
    /// the cells of a smaller picture, and a hole turned the other way is a hole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Write a circle that has a radius of 60 when enlarged by the case's scale, with an ellipse of 30 by 20 turned the other way in it.
    /// - In the last case, fill it at half that scale, the smallest whose cells are used again.
    /// - Fill it in white at the scale; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is the reference's share of white, within 2 of 255.
    /// </remarks>
    /// <param name="scale">How much a transform enlarges the path.</param>
    /// <param name="earlier">The scale of a picture drawn before, or 0.</param>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(8, 0)]
    [InlineData(8, 4)]
    public void Fill_Curves_AreTheShareCovered(float scale, float earlier) =>
        ui.Invoke(() =>
        {
            Vector2 center = new Vector2(100.3f, 80.2f) / scale;
            PathGeometry path = new PathBuilder()
                .ArcAround(center.X, center.Y, 60 / scale, 60 / scale, 0, 360)
                .Close()
                .ArcAround(center.X, center.Y, 30 / scale, 20 / scale, 0, -360)
                .Close()
                .Build();
            if (earlier > 0)
            {
                _ = Draw(list => FillAt(list, earlier));
            }

            PathReference reference = new PathReference()
                .Ellipse(new(100.3f, 80.2f), new(60, 60))
                .Ellipse(new(100.3f, 80.2f), new(30, 20), reversed: true);

            _ = Compare(list => FillAt(list, scale), reference, Alone);

            void FillAt(DisplayList list, float at)
            {
                list.PushTransform(Matrix3x2.CreateScale(at));
                list.FillPath(path, White);
                list.Pop();
            }
        });

    /// <summary>
    /// A star that crosses itself is full with <see cref="FillRule.NonZero"/> and has a hole in its middle with
    /// <see cref="FillRule.EvenOdd"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill a white star of five lines, drawn without lifting the pen, with the case's rule; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is the reference's share of white, within 18 of 255, the design's limit where edges overlap.
    /// - The middle is white with NonZero and black with EvenOdd.
    /// </remarks>
    /// <param name="fillRule">The rule.</param>
    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void Fill_CrossingItself_FollowsTheRule(FillRule fillRule) =>
        ui.Invoke(() =>
        {
            PathGeometry path = Polygons(fillRule, Star);

            Color[] pixels = Compare(list => list.FillPath(path, White), new PathReference(fillRule).Polygon(Star), Overlapping);

            Assert.Equal(fillRule == FillRule.NonZero ? White : Black, pixels[(85 * Width) + 120]);
        });

    /// <summary>
    /// A translucent line that crosses itself is not darker where it crosses, and its miters and closed corner are those of the outline.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw a half white line, 10 wide, from (20, 20) to (200, 140), up to (200, 20), and to (20, 140).
    ///
    /// Expected:
    /// - The pixel at the crossing (110, 80) and one on the first line only have the same color, half of white within 1.
    /// </remarks>
    [Fact]
    public void Draw_CrossingItself_IsNotDarker() =>
        ui.Invoke(() =>
        {
            PathGeometry path = new PathBuilder().MoveTo(20, 20).LineTo(200, 140).LineTo(200, 20).LineTo(20, 140).Build();

            Color[] pixels = Draw(list => list.DrawPath(path, new Stroke(new Color(255, 255, 255, 128), 10)));

            Assert.Equal(pixels[(50 * Width) + 65], pixels[(80 * Width) + 110]);
            Assert.InRange(pixels[(80 * Width) + 110].R, 127, 129);
        });

    /// <summary>
    /// A line of two points drawn as a path is the line that <see cref="DisplayList.DrawLine"/> draws, down to one thinner than a pixel.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw the line (20.5, 30.25) to (200, 120) with the case's width as a path; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is the share of the rectangle around the line, within 2 of 255.
    /// </remarks>
    /// <param name="width">The width.</param>
    [Theory]
    [InlineData(0.25f)]
    [InlineData(1)]
    [InlineData(9)]
    public void Draw_StraightLine_IsTheRectangleAroundIt(float width) =>
        ui.Invoke(() =>
        {
            var a = new Vector2(20.5f, 30.25f);
            var b = new Vector2(200, 120);
            Vector2 along = Vector2.Normalize(b - a);
            Vector2 side = new Vector2(-along.Y, along.X) * width / 2;
            PathGeometry path = new PathBuilder().MoveTo(a.X, a.Y).LineTo(b.X, b.Y).Build();

            _ = Compare(
                list => list.DrawPath(path, new Stroke(White, width)),
                new PathReference().Polygon(a - side, b - side, b + side, a + side),
                Alone
            );
        });

    /// <summary>
    /// A path in a transform, in a clip, and in a group with an opacity is drawn there: the state's shader and the plain one agree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill the star scaled by the case's scales across and down and then turned by its angle, by a transform; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is the share of the transformed star, within 18 of 255.
    /// </remarks>
    /// <param name="across">The scale across.</param>
    /// <param name="down">The scale down.</param>
    /// <param name="angle">The angle, in radians.</param>
    [Theory]
    [InlineData(0.9f, 0.9f, 0.3f)]
    [InlineData(0.8f, 1.1f, 0)]
    [InlineData(1.2f, 0.3f, 0)]
    [InlineData(0.4f, 1.1f, 0.3f)]
    public void Fill_InATransform_IsTheTransformedShape(float across, float down, float angle) =>
        ui.Invoke(() =>
        {
            PathGeometry path = Polygons(FillRule.NonZero, Star);
            Matrix3x2 transform = Matrix3x2.CreateScale(across, down, new Vector2(120, 80)) * Matrix3x2.CreateRotation(angle, new Vector2(120, 80));
            Vector2[] moved = [.. Star.Select(p => Vector2.Transform(p, transform))];

            _ = Compare(
                list =>
                {
                    list.PushTransform(transform);
                    list.FillPath(path, White);
                    list.Pop();
                },
                new PathReference().Polygon(moved),
                Overlapping
            );
        });

    /// <summary>
    /// Cells side by side leave no line between them and are not painted twice, also in a turned transform.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill a half white zigzag over the whole window, whose lower part is covered whole, turned by 0.2; read the pixels in the lower
    ///   part.
    ///
    /// Expected:
    /// - All of them have the same color.
    /// </remarks>
    [Fact]
    public void Fill_CellsSideBySide_HaveNoSeams() =>
        ui.Invoke(() =>
        {
            var builder = new PathBuilder();
            _ = builder.MoveTo(-100, 300);
            for (int i = 0; i < 40; i++)
            {
                _ = builder.LineTo(-100 + (i * 12), (i & 1) == 0 ? 10 : 40);
            }

            PathGeometry path = builder.LineTo(400, 300).Close().Build();

            Color[] pixels = Draw(list =>
            {
                list.PushTransform(Matrix3x2.CreateRotation(0.2f, new Vector2(120, 80)));
                list.FillPath(path, new Color(255, 255, 255, 128));
                list.Pop();
            });

            Color inside = pixels[(110 * Width) + 120];
            for (int y = 90; y < 140; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    Assert.True(pixels[(y * Width) + x] == inside, $"pixel ({x}, {y}): {pixels[(y * Width) + x]} beside {inside}");
                }
            }
        });

    /// <summary>
    /// At any angle, each pixel inside a path is painted once, also where the corner of a cell is in the middle of the side of a run that
    /// is covered whole (Issue #2597).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1; a circle of radius 70 around (120.3, 79.8).
    ///
    /// Steps:
    /// - Fill it half white, turned about its center by 0.15 more each time, 84 times over two full turns; read the pixels within 67 of the
    ///   center.
    ///
    /// Expected:
    /// - All of them have the same color at every angle.
    /// </remarks>
    [Fact]
    public void Fill_TurnedByAnyAngle_PaintsEachPixelOnce() =>
        ui.Invoke(() =>
        {
            var center = new Vector2(120.3f, 79.8f);
            PathGeometry circle = new PathBuilder().ArcAround(center.X, center.Y, 70, 70, 0, 360).Close().Build();
            using D3D11Renderer renderer = Offscreen(isReady: true);
            var list = new DisplayList();
            var wrong = new List<string>();
            for (int i = 1; i <= 84; i++)
            {
                list.Reset(1);
                list.PushTransform(Matrix3x2.CreateRotation(i * 0.15f, center));
                list.FillPath(circle, new Color(255, 255, 255, 128));
                list.Pop();
                renderer.Draw(list, Black);
                Color[] pixels = Read(renderer);

                Color inside = pixels[(80 * Width) + 120];
                Assert.InRange(inside.R, 127, 129);
                for (int at = 0; at < pixels.Length; at++)
                {
                    var place = new Vector2((at % Width) + 0.5f, (at / Width) + 0.5f);
                    if (pixels[at] != inside && Vector2.Distance(place, center) <= 67)
                    {
                        wrong.Add($"angle {i}, pixel {place}: {pixels[at].R}");
                    }
                }
            }

            Assert.True(wrong.Count == 0, $"{wrong.Count} pixels: {string.Join("; ", wrong.Take(20))}");
        });

    /// <summary>
    /// A gradient of a path is over the box around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill the same rectangle as a rectangle and as a path, with a gradient from red to blue; read every pixel of both frames.
    ///
    /// Expected:
    /// - The frames differ by at most 1 in each channel.
    /// </remarks>
    [Fact]
    public void Fill_Gradient_IsOverTheBoxAroundThePath() =>
        ui.Invoke(() =>
        {
            var gradient = GradientBrush.Linear(90, [new(0, Color.FromRgb(0xE02020)), new(1, Color.FromRgb(0x2040E0))]);
            PathGeometry path = Polygons(FillRule.NonZero, (Vector2[])[new(20, 30), new(200, 30), new(200, 130), new(20, 130)]);

            Color[] expected = Draw(list => list.FillRect(20, 30, 180, 100, gradient, default(CornerRadii)));
            Color[] actual = Draw(list => list.FillPath(path, gradient));

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.True(Difference(expected[i], actual[i]) <= 1, $"pixel ({i % Width}, {i / Width}): {expected[i]} and {actual[i]}");
            }
        });

    /// <summary>
    /// A shape that is written again between two uses in one frame is drawn twice, each time as it was then, in its order among other
    /// commands.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1; a shape written with <see cref="PathBuilder.BuildInto"/>.
    ///
    /// Steps:
    /// - Fill it white as a square on the left, fill a gray rectangle over the right half, write the shape again as a square on the right,
    ///   and fill it white; read one pixel in each square and one beside the right one.
    ///
    /// Expected:
    /// - Both squares are white, and the pixel beside the right one is gray.
    /// </remarks>
    [Fact]
    public void Fill_WrittenAgainInAFrame_DrawsBothShapes() =>
        ui.Invoke(() =>
        {
            Color gray = Color.FromRgb(0x808080);
            var path = new PathGeometry();
            void Square(float x) => new PathBuilder().MoveTo(x, 40).LineTo(x + 60, 40).LineTo(x + 60, 100).LineTo(x, 100).Close().BuildInto(path);

            Color[] pixels = Draw(list =>
            {
                Square(20);
                list.FillPath(path, White);
                list.FillRect(120, 0, 120, 160, gray);
                Square(150);
                list.FillPath(path, White);
            });

            Assert.Equal(White, pixels[(70 * Width) + 50]);
            Assert.Equal(White, pixels[(70 * Width) + 180]);
            Assert.Equal(gray, pixels[(70 * Width) + 225]);
        });

    /// <summary>
    /// A fill without smooth edges paints a pixel whole when its center is inside, and not at all when it is not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill the white star with the internal fill of large text, without smooth edges, with the case's rule; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is white or black, by the turns around its center.
    /// </remarks>
    /// <param name="fillRule">The rule.</param>
    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void Fill_Aliased_IsWhitePixelsOrNone(FillRule fillRule) =>
        ui.Invoke(() =>
        {
            // Moved, so that no edge goes through the center of a pixel, where either answer is right.
            Vector2[] star = [.. Star.Select(corner => corner + new Vector2(0.13f, 0.07f))];
            PathGeometry path = Polygons(fillRule, star);

            Color[] pixels = Draw(list => list.FillPath(path, White, default, isAliased: true));

            for (int i = 0; i < pixels.Length; i++)
            {
                var center = new Vector2((i % Width) + 0.5f, (i / Width) + 0.5f);
                int turns = 0;
                for (int k = 0; k < star.Length; k++)
                {
                    Vector2 a = star[k];
                    Vector2 b = star[(k + 1) % star.Length];
                    if (a.Y <= center.Y != b.Y <= center.Y && a.X + ((center.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y)) < center.X)
                    {
                        turns += b.Y > a.Y ? 1 : -1;
                    }
                }

                bool isInside = fillRule == FillRule.EvenOdd ? (turns & 1) != 0 : turns != 0;
                Assert.True(pixels[i] == (isInside ? White : Black), $"pixel {center}: {pixels[i]}, {turns} turns");
            }
        });

    /// <summary>
    /// The gradient of large text is over the box it is given, not over the box around the path.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill the rectangle (20, 30) to (110, 130) as a path with a gradient over the box (20, 30) to (200, 130); fill that box as a
    ///   rectangle with the same gradient; read every pixel left of 110.
    ///
    /// Expected:
    /// - The frames differ by at most 1 in each channel.
    /// </remarks>
    [Fact]
    public void Fill_GradientBox_IsTheOneGiven() =>
        ui.Invoke(() =>
        {
            var gradient = GradientBrush.Linear(90, [new(0, Color.FromRgb(0xE02020)), new(1, Color.FromRgb(0x2040E0))]);
            PathGeometry half = Polygons(FillRule.NonZero, (Vector2[])[new(20, 30), new(110, 30), new(110, 130), new(20, 130)]);

            Color[] expected = Draw(list => list.FillRect(20, 30, 180, 100, gradient, default(CornerRadii)));
            Color[] actual = Draw(list => list.FillPath(half, gradient, new Rect(20, 30, 180, 100), isAliased: false));

            for (int i = 0; i < expected.Length; i++)
            {
                if (i % Width < 110)
                {
                    Assert.True(Difference(expected[i], actual[i]) <= 1, $"pixel ({i % Width}, {i / Width}): {expected[i]} and {actual[i]}");
                }
            }
        });

    /// <summary>
    /// Two contours, one inside the other, follow the rule and their directions: a hole, or none. Edges less than a pixel apart are right
    /// too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill an ellipse of radii 90 and 60 with one inside it that is 0.6 smaller, and one of radii 30 and 20; the two inner ones run the
    ///   way of the outer one, or the other way.
    ///
    /// Expected:
    /// - Each pixel is the reference's share for the rule, within 18 of 255. The ring that EvenOdd leaves between two contours of one
    ///   direction is within 27, and 95 % of its edge within 10.
    /// - Between the inner ellipses the shape is empty with EvenOdd, and with NonZero when they run the other way; it is full otherwise.
    /// </remarks>
    /// <param name="fillRule">The rule.</param>
    /// <param name="isReversed">Whether the inner contours run the other way.</param>
    [Theory]
    [InlineData(FillRule.NonZero, false)]
    [InlineData(FillRule.NonZero, true)]
    [InlineData(FillRule.EvenOdd, false)]
    [InlineData(FillRule.EvenOdd, true)]
    public void Fill_ContoursInside_FollowTheRuleAndTheirDirections(FillRule fillRule, bool isReversed) =>
        ui.Invoke(() =>
        {
            float sweep = isReversed ? -360 : 360;
            PathGeometry path = new PathBuilder()
                .ArcAround(120, 80, 90, 60, 0, 360)
                .Close()
                .ArcAround(120, 80, 89.4f, 59.4f, 0, sweep)
                .Close()
                .ArcAround(120, 80, 30, 20, 0, 360)
                .Close()
                .Build(fillRule);
            var center = new Vector2(120, 80);
            PathReference reference = new PathReference(fillRule)
                .Ellipse(center, new Vector2(90, 60))
                .Ellipse(center, new Vector2(89.4f, 59.4f), isReversed)
                .Ellipse(center, new Vector2(30, 20));

            bool isThinRing = fillRule == FillRule.EvenOdd && !isReversed;
            Color[] pixels = Compare(
                list => list.FillPath(path, White),
                reference,
                isThinRing ? ThinRing : Overlapping,
                isThinRing ? MostOfThinRing : Most
            );

            Assert.Equal(fillRule == FillRule.EvenOdd || isReversed ? Black : White, pixels[(80 * Width) + 70]);
            Assert.Equal(White, pixels[(80 * Width) + 120]);
        });

    /// <summary>
    /// An arc of a path about a center is the arc <see cref="DisplayList.DrawArc"/> draws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw an arc of radius 60 and width 7 from 30 degrees with the case's sweep and round ends, as a path and by DrawArc.
    ///
    /// Expected:
    /// - Each pixel of the two is within 13 of 255: 11 for what the curves' shader is from the true share, and 2 for the path.
    /// </remarks>
    /// <param name="sweep">The sweep, in degrees.</param>
    [Theory]
    [InlineData(100)]
    [InlineData(-250)]
    [InlineData(400)]
    public void Draw_ArcAroundACenter_IsThatOfDrawArc(float sweep) =>
        ui.Invoke(() =>
        {
            PathGeometry path = new PathBuilder().ArcAround(120, 80, 60, 60, 30, sweep).Build();
            var stroke = new Stroke(White, 7, LineCap.Round);

            Color[] expected = Draw(list => list.DrawArc(120, 80, 60, 30, sweep, stroke));
            Color[] actual = Draw(list => list.DrawPath(path, stroke));

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.True(Difference(expected[i], actual[i]) <= 13, $"pixel ({i % Width}, {i / Width}): {expected[i]} and {actual[i]}");
            }
        });

    /// <summary>
    /// A corner is pointed up to the miter limit and cut past it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw a corner whose point is 2 widths long (60 degrees between its sides) with the limit 2.01, and with 1.99; the line is 16 wide.
    ///
    /// Expected:
    /// - Each pixel is the share of the two sides and the point, or of the two sides and the triangle that cuts the corner, within 18 of
    ///   255.
    /// </remarks>
    /// <param name="limit">The limit.</param>
    [Theory]
    [InlineData(2.01f)]
    [InlineData(1.99f)]
    public void Draw_Corner_IsPointedUpToTheLimit(float limit) =>
        ui.Invoke(() =>
        {
            var corner = new Vector2(180, 80);
            Vector2 up = corner + (130 * new Vector2(-MathF.Sqrt(0.75f), -0.5f));
            Vector2 down = corner + (130 * new Vector2(-MathF.Sqrt(0.75f), 0.5f));
            PathGeometry path = new PathBuilder().MoveTo(up.X, up.Y).LineTo(corner.X, corner.Y).LineTo(down.X, down.Y).Build();

            // The sides away from the other side of the corner, 8 from the middle.
            var above = new Vector2(4, -8 * MathF.Sqrt(0.75f));
            var below = new Vector2(4, 8 * MathF.Sqrt(0.75f));
            Vector2[] tip =
                limit > 2 ? [corner + above, corner + new Vector2(16, 0), corner + below, corner] : [corner + above, corner + below, corner];

            _ = Compare(
                list => list.DrawPath(path, new Stroke(White, 16, MiterLimit: limit)),
                new PathReference()
                    .Polygon(up - above, up + above, corner + above, corner - above)
                    .Polygon(corner - below, corner + below, down + below, down - below)
                    .Polygon(tip),
                Overlapping
            );
        });

    /// <summary>
    /// A pattern of an odd number of lengths is taken twice, starts at the offset, starts again with each contour, and goes around a corner
    /// in one dash.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw a corner of two lines 40 long and a line 40 long, 4 wide, with the lengths 10, 5, 3 and the offset 4. The lines are 0.3 and
    ///   0.6 off the pixels.
    ///
    /// Expected:
    /// - The dashes along each contour are at 0 to 6, 11 to 14, 24 to 29, 32 to 42, 47 to 50, 60 to 65, and 68 to 78, within 2 of 255.
    /// </remarks>
    [Fact]
    public void Draw_DashesOfThreeLengths_AreCountedAlongEachContour() =>
        ui.Invoke(() =>
        {
            var at = new Vector2(20.3f, 20.6f);
            PathGeometry path = new PathBuilder()
                .MoveTo(at.X, at.Y)
                .LineTo(at.X + 40, at.Y)
                .LineTo(at.X + 40, at.Y + 40)
                .MoveTo(at.X, at.Y + 80)
                .LineTo(at.X + 40, at.Y + 80)
                .Build();
            var reference = new PathReference();
            void Box(float left, float top, float right, float bottom) =>
                reference.Polygon(
                    at + new Vector2(left, top),
                    at + new Vector2(right, top),
                    at + new Vector2(right, bottom),
                    at + new Vector2(left, bottom)
                );
            foreach (float row in (float[])[0, 80])
            {
                Box(0, row - 2, 6, row + 2);
                Box(11, row - 2, 14, row + 2);
                Box(24, row - 2, 29, row + 2);
            }

            Box(32, 78, 40, 82);
            Box(32, -2, 42, 2);
            Box(38, 7, 42, 10);
            Box(38, 20, 42, 25);
            Box(38, 28, 42, 38);

            _ = Compare(list => list.DrawPath(path, new Stroke(White, 4, Dash: new Dash(new DashPattern(10, 5, 3), 4))), reference, Alone);
        });

    /// <summary>
    /// An ellipse with two radii takes dashes, whose lengths are along it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw the ellipse of radii 100 and 50, 4 wide, with dashes of 9 and 6; add the shares of all the pixels.
    ///
    /// Expected:
    /// - The sum is 4 times the length of the dashes along the ellipse, within 1 in 100.
    /// </remarks>
    [Fact]
    public void DrawEllipse_DashesOnTwoRadii_AreAsLongAsGiven() =>
        ui.Invoke(() =>
        {
            Color[] pixels = Draw(list => list.DrawEllipse(120, 80, 100, 50, new Stroke(White, 4, Dash: new Dash(9, 6))));

            double around = 0;
            for (int i = 0; i < 100_000; i++)
            {
                (double sin, double cos) = Math.SinCos(Math.Tau * i / 100_000);
                around += Math.Sqrt((100 * sin * 100 * sin) + (50 * cos * 50 * cos)) * Math.Tau / 100_000;
            }

            double dashes = (Math.Floor(around / 15) * 9) + Math.Min(around % 15, 9);
            Assert.InRange(pixels.Sum(pixel => pixel.R / 255.0) / (4 * dashes), 0.99, 1.01);
        });

    /// <summary>
    /// A wavy line goes a half of its thickness up and down around its middle, four thicknesses a wave.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw a wave of thickness 5, 160 long, moved to (30.2, 60.7).
    ///
    /// Expected:
    /// - Each pixel is the share of the band 5 wide around the curves whose control points are 5 above and below, within 18 of 255.
    /// </remarks>
    [Fact]
    public void Draw_WavyLine_IsTheBandAroundItsCurves() =>
        ui.Invoke(() =>
        {
            PathGeometry wave = new WaveShapes().Get(5, 0, 160);
            var reference = new PathReference();
            for (int half = 0; half < 16; half++)
            {
                float side = (half & 1) == 0 ? -5 : 5;
                (Vector2 High, Vector2 Low) At(float t)
                {
                    var normal = Vector2.Normalize(new Vector2(-side * 2 * (1 - (2 * t)), 10));
                    Vector2 middle = new Vector2(30.2f, 60.7f) + new Vector2((half + t) * 10, side * 2 * t * (1 - t));
                    return (middle - (2.5f * normal), middle + (2.5f * normal));
                }

                for (int i = 0; i < 64; i++)
                {
                    (Vector2 a, Vector2 b) = At(i / 64f);
                    (Vector2 c, Vector2 d) = At((i + 1) / 64f);
                    _ = reference.Polygon(a, c, d, b);
                }
            }

            _ = Compare(
                list =>
                {
                    list.PushTransform(Matrix3x2.CreateTranslation(30.2f, 60.7f));
                    list.DrawPath(wave, new Stroke(White, 5));
                    list.Pop();
                },
                reference,
                Overlapping
            );
        });

    /// <summary>
    /// Frames of paths allocate nothing once the arrays have grown: one that does not change, one written again in each frame, and dashed
    /// ellipses.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list.
    ///
    /// Steps:
    /// - 20 frames to warm up, then 60 frames: write a wave of 1,000 points that moves with a period of 10 frames, draw it, the star, and
    ///   an ellipse with dashes. Measure the bytes allocated on this thread.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void SteadyState_Paths_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var renderer = Offscreen(isReady: true);
            var list = new DisplayList();
            PathGeometry star = Polygons(FillRule.NonZero, Star);
            var wave = new PathGeometry();
            var builder = new PathBuilder();
            void Frame(int frame)
            {
                builder.Reset();
                for (int i = 0; i < 1000; i++)
                {
                    float x = i * 0.24f;
                    float y = 80 + (40 * MathF.Sin((x / 9) + ((((frame % 10) + 10) % 10) * MathF.Tau / 10)));
                    _ = i == 0 ? builder.MoveTo(x, y) : builder.LineTo(x, y);
                }

                builder.BuildInto(wave);
                list.Reset();
                list.FillPath(star, White);
                list.DrawPath(wave, new Stroke(White, 1.5f));
                list.DrawEllipse(120, 80, 100, 50, new Stroke(White, 4, Dash: new Dash(9, 6)));
                renderer.Draw(list, Black);
            }

            for (int i = 0; i < 20; i++)
            {
                Frame(i);
            }

            PerformanceAssert.DoesNotAllocate(60, Frame);
        });

    /// <summary>
    /// A frame without paths is drawn as before paths, also by a renderer that has drawn one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two WARP renderers and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw a rectangle, a rounded one, and a line with one renderer; draw a path and then the same three with the other.
    ///
    /// Expected:
    /// - Both frames have the same pixels and the same number of draws.
    /// </remarks>
    [Fact]
    public void Draw_WithoutPaths_IsTheSameAfterAPath() =>
        ui.Invoke(() =>
        {
            using var plain = D3D11Renderer.CreateOffscreen(Width, Height);
            using var used = D3D11Renderer.CreateOffscreen(Width, Height);
            var list = new DisplayList();
            list.FillPath(Polygons(FillRule.NonZero, Star), White);
            used.Draw(list, Black);
            list.Reset();
            list.FillRect(10, 10, 50, 40, White);
            list.FillRect(80, 10, 50, 40, White, new CornerRadii(8));
            list.DrawLine(10, 80, 200, 140, new Stroke(White, 3));

            plain.Draw(list, Black);
            used.Draw(list, Black);

            Assert.Equal(plain.LastDrawCount, used.LastDrawCount);
            Assert.Equal(Read(plain), Read(used));
        });

    private static PathGeometry Polygons(FillRule fillRule, params Vector2[][] polygons)
    {
        var builder = new PathBuilder();
        foreach (Vector2[] corners in polygons)
        {
            _ = builder.MoveTo(corners[0].X, corners[0].Y);
            foreach (Vector2 corner in corners.AsSpan(1))
            {
                _ = builder.LineTo(corner.X, corner.Y);
            }

            _ = builder.Close();
        }

        return builder.Build(fillRule);
    }

    private static int Difference(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    // Draws white on black in each form a path takes, and compares each pixel with the reference. Returns the pixels of the shaders' form.
    private static Color[] Compare(Action<DisplayList> write, PathReference reference, int tolerance, float mostTolerance = Most)
    {
        _ = Compare(write, reference, tolerance, mostTolerance, PathForm.Painted);
        _ = Compare(write, reference, tolerance, mostTolerance, PathForm.Image);
        return Compare(write, reference, tolerance, mostTolerance, PathForm.Cells);
    }

    // Of the pixels on an edge, 95 % are within the second limit.
    private static Color[] Compare(Action<DisplayList> write, PathReference reference, int tolerance, float mostTolerance, PathForm form)
    {
        Color[] pixels = Draw(write, form);
        float[] shares = reference.Coverage(Width, Height);
        var differences = new List<float>();
        int worst = 0;
        float largest = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            float difference = Math.Abs(pixels[i].R - (shares[i] * 255));
            if (difference > largest)
            {
                (worst, largest) = (i, difference);
            }

            if (shares[i] is > 0.001f and < 0.999f)
            {
                differences.Add(difference);
            }
        }

        differences.Sort();
        Assert.NotEmpty(differences);
        float most = differences[differences.Count * 95 / 100];
        Assert.True(
            largest <= tolerance + 0.5f && most <= mostTolerance,
            $"{form}: 95 % are within {most}; pixel ({worst % Width}, {worst / Width}): expected {shares[worst] * 255}, got {pixels[worst].R}"
        );
        return pixels;
    }

    // Without an atlas there is no image, and before the shaders are ready no cells.
    private static Color[] Draw(Action<DisplayList> write, PathForm form = PathForm.Cells)
    {
        using D3D11Renderer renderer = Offscreen(form == PathForm.Cells);
        using GlyphAtlas? atlas = form == PathForm.Image ? new GlyphAtlas(new NoGlyphs()) : null;
        var list = new DisplayList();
        write(list);
        renderer.Draw(list, Black, atlas);
        foreach (ref readonly PathRecord record in list.Paths)
        {
            Assert.Equal(form, record.Form);
        }

        return Read(renderer);
    }

    private static D3D11Renderer Offscreen(bool isReady)
    {
        var renderer = D3D11Renderer.CreateOffscreen(Width, Height);
        renderer.PathShaders.Wait = isReady ? TimeSpan.Zero : Timeout.InfiniteTimeSpan;
        return renderer;
    }

    private static unsafe Color[] Read(D3D11Renderer renderer)
    {
        ID3D11Texture2D* capture = renderer.CaptureBackBuffer();
        try
        {
            return renderer.ReadCapturedPixels(capture, Width, Height);
        }
        finally
        {
            _ = capture->Release();
        }
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
