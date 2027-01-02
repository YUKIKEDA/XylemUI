using System.Numerics;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// The shadow of a path on the D3D11 renderer (roadmap row R5, design §5.0, "How the shadow of a path is drawn"). The pixels are read back on
// WARP over black and compared with a convolution on the CPU: PathReference's shares of the shape, blurred with the Gaussian itself, times
// the part of the pixel outside the shape.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class PathShadowRenderTests(UiThreadFixture ui)
{
    private const int Width = 240;
    private const int Height = 160;

    // How far around the window the reference holds the shape.
    private const int Margin = 60;

    private static readonly Color Black = Color.FromRgb(0);
    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly Vector2 Offset = new(7.3f, 9.6f);
    private static readonly Vector2[] Shape = [new(50.3f, 40.7f), new(180.1f, 52.4f), new(151.9f, 110.2f), new(83.6f, 101.5f)];

    // A star that crosses itself, whose middle turns twice around.
    private static readonly Vector2[] Star = [new(120, 24.5f), new(158.3f, 131), new(61.2f, 64.9f), new(179.4f, 64.9f), new(82.1f, 131)];

    /// <summary>
    /// The shadow is the shape moved by the offset and blurred with a Gaussian of half the blur radius, and is not drawn inside the shape.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 240 x 160 pixels and a display list at scale 1, over black.
    ///
    /// Steps:
    /// - Draw a white shadow of a quadrangle, or of a star that crosses itself, moved by (7.3, 9.6), with each blur; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is the shape's shares convolved with the Gaussian, times the part of the pixel outside the shape: within 3 of 255 where
    ///   the standard deviation is more than a pixel; for a narrower one, whose weights are of whole pixels, within 5 at one pixel and 12
    ///   below it (11 is the most the weights' own difference at a straight edge comes to, see PathBlur.Taps, and 1 is the rounding).
    /// - Three layers with a blur and one without, and none refused; none at all for the shadow that is painted on the CPU while the
    ///   paths' shaders are not ready.
    /// </remarks>
    /// <param name="star">Whether the shape is the star.</param>
    /// <param name="blur">The blur radius.</param>
    /// <param name="painted">Whether the paths' shaders are not ready.</param>
    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(false, 0, true)]
    [InlineData(false, 0.7f, false)]
    [InlineData(false, 0.7f, true)]
    [InlineData(false, 2, false)]
    [InlineData(false, 2, true)]
    [InlineData(false, 7.9f, false)]
    [InlineData(false, 7.9f, true)]
    [InlineData(false, 8, false)]
    [InlineData(false, 8, true)]
    [InlineData(false, 20, false)]
    [InlineData(false, 20, true)]
    [InlineData(false, 33, false)]
    [InlineData(false, 33, true)]
    [InlineData(true, 3, false)]
    [InlineData(true, 3, true)]
    [InlineData(true, 12, false)]
    [InlineData(true, 12, true)]
    public void Shadow_OfAShape_IsItsConvolutionOutsideIt(bool star, float blur, bool painted) =>
        ui.Invoke(() =>
        {
            Vector2[] corners = star ? Star : Shape;
            int blurred = blur > 0 ? 3 : 1;
            int layers = painted ? 0 : blurred;

            // The tolerance where a pixel's mean is all the picture has. A straight edge at the place e in a pixel covers r(n - e) of the
            // pixel n, with r(x) = clamp(x + 1/2, 0, 1); the renderer gives the sum of w(n) r(n - e), and the Gaussian g gives the integral
            // of g(t) r(t - e). With the weights of PathBlur.Taps, the largest difference over every e, at 200 places a pixel, is 10.7 of
            // 255 for a deviation of 0.02 to 1.3 (at 0.38), and 3.8 at 1; and 1 is for the rounding of the two passes and the target.
            Compare(
                list => list.DrawShadow(Path(corners), new PathShadow(White, Offset, blur)),
                Outside(corners, Blurred([.. corners.Select(corner => corner + Offset)], blur / 2)),
                tolerance: blur switch
                {
                    > 0 and < 2 => 12,
                    2 => 5,
                    _ => 3,
                },
                layers: layers,
                painted: painted
            );
        });

    /// <summary>
    /// A transform turns and stretches the offset and the blur with the shape, and the frame's scale multiplies them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 240 x 160 pixels and a display list at scale 1.25, over black.
    ///
    /// Steps:
    /// - In a transform that moves, turns, or stretches about the middle of the window, or does both, draw a white shadow of the quadrangle at
    ///   0.8 of its size, moved by (5, 6), with a blur of 9.6; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is, within 3 of 255, the transformed shape's shares convolved with the transformed Gaussian of standard deviation 6,
    ///   times what a white fill of the shape in the same transform leaves of the pixel: a turned edge is smoothed as the fill's.
    /// </remarks>
    /// <param name="turn">The angle, in radians.</param>
    /// <param name="across">The scale across, before the turn.</param>
    /// <param name="down">The scale down.</param>
    /// <param name="painted">Whether the paths' shaders are not ready.</param>
    [Theory]
    [InlineData(0, 1, 1, false)]
    [InlineData(0, 1, 1, true)]
    [InlineData(0.4f, 1, 1, false)]
    [InlineData(0.4f, 1, 1, true)]
    [InlineData(0, 1.2f, 0.6f, false)]
    [InlineData(0, 1.2f, 0.6f, true)]
    [InlineData(0.5f, 1.2f, 0.7f, false)]
    [InlineData(0.5f, 1.2f, 0.7f, true)]
    public void Shadow_InATransform_IsTurnedAndStretchedWithTheShape(float turn, float across, float down, bool painted) =>
        ui.Invoke(() =>
        {
            var middle = new Vector2(120, 80);
            Matrix3x2 physical =
                Matrix3x2.CreateScale(across, down, middle) * Matrix3x2.CreateRotation(turn, middle) * Matrix3x2.CreateTranslation(3.4f, -2.7f);
            Matrix3x2 logical = Matrix3x2.CreateScale(1.25f) * physical * Matrix3x2.CreateScale(0.8f);
            Vector2[] corners = [.. Shape.Select(corner => Vector2.Transform(corner, physical))];
            Vector2 offset = Vector2.TransformNormal(new Vector2(5, 6) * 1.25f, physical);

            PathGeometry path = Path([.. Shape.Select(corner => corner * 0.8f)]);
            Color[] fill = Draw(
                list =>
                {
                    list.PushTransform(logical);
                    list.FillPath(path, White);
                    list.Pop();
                },
                out _,
                out _,
                scale: 1.25f,
                painted: painted
            );
            float[] shadow = Blurred([.. corners.Select(corner => corner + offset)], 6, physical);

            Compare(
                list =>
                {
                    list.PushTransform(logical);
                    list.DrawShadow(path, new PathShadow(White, new Vector2(5, 6), 9.6f));
                    list.Pop();
                },
                [.. shadow.Select((share, i) => share * (1 - (fill[i].R / 255f)))],
                layers: painted ? 0 : 3,
                scale: 1.25f,
                painted: painted
            );
        });

    /// <summary>
    /// The shadow does not show through a translucent fill, and is empty inside a shape that is not filled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 240 x 160 pixels and a display list at scale 1, over black.
    ///
    /// Steps:
    /// - Draw a white shadow of the quadrangle, moved by (7.3, 9.6) with a blur of 12, and nothing else; then the same, and the quadrangle in
    ///   half opaque red over it; then the red quadrangle alone. Read every pixel of each.
    ///
    /// Expected:
    /// - In each pixel wholly inside the quadrangle, the first is black, and the second is the third.
    /// - Just below the quadrangle, at (120, 112), the first is lighter than 100 of 255.
    /// </remarks>
    /// <param name="painted">Whether the paths' shaders are not ready.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shadow_InsideTheShape_IsNotDrawn(bool painted) =>
        ui.Invoke(() =>
        {
            var shadow = new PathShadow(White, Offset, 12);
            var red = new Color(0xE0, 0x20, 0x20, 0x80);
            PathGeometry path = Path(Shape);
            Color[] alone = Draw(list => list.DrawShadow(path, shadow), out _, out _, painted: painted);
            Color[] under = Draw(
                list =>
                {
                    list.DrawShadow(path, shadow);
                    list.FillPath(path, red);
                },
                out _,
                out _,
                painted: painted
            );
            Color[] fill = Draw(list => list.FillPath(path, red), out _, out _, painted: painted);
            float[] shares = new PathReference().Polygon(Shape).Coverage(Width, Height);

            int inside = 0;
            for (int i = 0; i < shares.Length; i++)
            {
                if (shares[i] > 0.9999f)
                {
                    inside++;
                    Assert.Equal((Black, fill[i]), (alone[i], under[i]));
                }
            }

            Assert.InRange(inside, 5000, 8000);
            Assert.InRange(alone[(112 * Width) + 120].R, 100, 255);
        });

    /// <summary>
    /// The shadow of a wavy line under text is the wave moved and blurred, and it is drawn under the line too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 240 x 160 pixels and a display list at scale 1, over black.
    ///
    /// Steps:
    /// - Draw a white shadow of a wave of thickness 10, 160 long and moved to (30.2, 60.7), offset by (7.3, 9.6), with each blur, and once into
    ///   an image while the paths' shaders are not ready, which nothing draws again; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is, within 4 of 255, the shares of the band 10 wide around the curves convolved with the Gaussian of half the blur radius,
    ///   inside the wave too.
    /// </remarks>
    /// <param name="blur">The blur radius.</param>
    /// <param name="captured">Whether the shadow is drawn into an image, with the shaders not ready.</param>
    [Theory]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(12, false)]
    [InlineData(12, true)]
    public void Shadow_OfAWave_IsItsConvolutionUnderItToo(float blur, bool captured) =>
        ui.Invoke(() =>
        {
            var at = new Vector2(30.2f, 60.7f);
            List<Vector2> upper = [];
            List<Vector2> lower = [];
            for (int i = 0; i <= 8 * 32; i++)
            {
                // Eight half waves, each a curve whose control point is 10 above or below the line.
                int half = Math.Min(i / 32, 7);
                float t = (i / 32f) - half;
                float side = (half & 1) == 0 ? -10 : 10;
                var normal = Vector2.Normalize(new Vector2(-side * 2 * (1 - (2 * t)), 20));
                Vector2 middle = at + Offset + new Vector2((half + t) * 20, side * 2 * t * (1 - t));
                upper.Add(middle - (5 * normal));
                lower.Add(middle + (5 * normal));
            }

            lower.Reverse();
            Compare(
                list =>
                {
                    list.PushTransform(Matrix3x2.CreateTranslation(at));
                    list.DrawWaveShadow(10, 0, 160, new PathShadow(White, Offset, blur));
                    list.Pop();
                },
                Blurred([.. upper, .. lower], blur / 2),
                tolerance: 4,
                layers: captured ? 0 : 3,
                painted: captured,
                captured: captured
            );
        });

    /// <summary>
    /// Until the paths' shaders are ready, the blurred shadow of a wavy line is an even band of the wave's height, as the shadow of a box is
    /// drawn, in the share of the color the wave covers of it; then it is the wave.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer whose shaders for paths wait a second on a clock that the test moves, and a list with a white shadow of a
    ///   wave of thickness 10, 160 long, moved to (30, 60) and by each transform, offset by (7, 9), with a blur of 12. In another list, the
    ///   shadow of a box of 160 x 20 around the wave's middle, in the color with 0.58 of the opacity.
    ///
    /// Steps:
    /// - Draw the first list; move the clock by 0.999 seconds and draw it again; move it by another 0.001 and draw it a third time. Draw the
    ///   second list with another renderer.
    ///
    /// Expected:
    /// - The first two draws have the pixels of the second list, each within 1 of 255, no layer, and a stand-in that cannot be replaced before
    ///   the second is over. The third has the three layers of the shadow, and leaves no stand-in.
    /// </remarks>
    /// <param name="turned">Whether the lists are turned.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shadow_OfAWave_IsABandUntilTheShadersAreReady(bool turned) =>
        ui.Invoke(() =>
        {
            Matrix3x2 place = Matrix3x2.CreateTranslation(30, 60);
            place = turned ? place * Matrix3x2.CreateRotation(0.3f, new Vector2(110, 60)) : place;
            var offset = new Vector2(7, 9);
            Color[] band = Draw(
                list =>
                {
                    list.PushTransform(place);
                    list.DrawRectShadow(0, -10, 160, 20, new TextShadow(new Color(0xFF, 0xFF, 0xFF, 148), offset, 12));
                    list.Pop();
                },
                out _,
                out _
            );
            var time = new TestTime();
            using var renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            renderer.PathShaders.Time = time;
            IRenderTarget target = renderer;
            var wave = new DisplayList();
            wave.PushTransform(place);
            wave.DrawWaveShadow(10, 0, 160, new PathShadow(White, offset, 12));
            wave.Pop();

            renderer.Draw(wave, Black);
            AssertIsBand();
            time.Advance(TimeSpan.FromMilliseconds(999));
            renderer.Draw(wave, Black);
            AssertIsBand();
            time.Advance(TimeSpan.FromMilliseconds(1));
            Assert.True(target.CanReplaceStandIns);
            renderer.Draw(wave, Black);
            Assert.Equal((3, false), (renderer.LayerCount, target.DrewStandIns));

            void AssertIsBand()
            {
                Assert.Equal((0, true, false), (renderer.LayerCount, target.DrewStandIns, target.CanReplaceStandIns));
                Color[] pixels = renderer.CaptureFrame();
                Assert.All(pixels, (pixel, i) => Assert.InRange(pixel.R - band[i].R, -1, 1));
                Assert.Contains(pixels, pixel => pixel.R > 100);
            }
        });

    /// <summary>
    /// In a clip and an opacity group the shadow is cut and faded as another command is, also where a layer's corner is not the window's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 240 x 160 pixels and a display list at scale 1, over black.
    ///
    /// Steps:
    /// - In the clip (60, 50, 90, 90), in a group of opacity 0.5, draw a white shadow of the quadrangle, moved by (7.3, 9.6) with a blur of
    ///   12, twice.
    ///
    /// Expected:
    /// - Each pixel in the clip is, within 3 of 255, half of the two shadows over each other, and each other one is black.
    /// </remarks>
    /// <param name="painted">Whether the paths' shaders are not ready.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shadow_InAClipAndAGroup_IsCutAndFaded(bool painted) =>
        ui.Invoke(() =>
        {
            float[] once = Outside(Shape, Blurred([.. Shape.Select(corner => corner + Offset)], 6));
            float[] both =
            [
                .. once.Select(
                    (share, i) => i % Width is >= 60 and < 150 && i / Width is >= 50 and < 140 ? (1 - ((1 - share) * (1 - share))) / 2 : 0
                ),
            ];

            Compare(
                list =>
                {
                    list.PushClip(60, 50, 90, 90, default);
                    list.PushOpacity(0.5f);
                    list.DrawShadow(Path(Shape), new PathShadow(White, Offset, 12));
                    list.DrawShadow(Path(Shape), new PathShadow(White, Offset, 12));
                    list.Pop();
                    list.Pop();
                },
                both,
                layers: null,
                painted: painted
            );
        });

    /// <summary>
    /// A shape outside the window casts the part of its shadow that reaches the window; a shadow that does not reach it takes no layer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer of 240 x 160 pixels and a display list at scale 1, over black.
    ///
    /// Steps:
    /// - Draw a white shadow with a blur of 16 of the rectangle (-50, 20) to (-5, 120); then only one of it moved left by 40.
    ///
    /// Expected:
    /// - Each pixel of the first is the convolution within 3 of 255, and the first column is lighter than 40 of 255 in its middle.
    /// - The second is black, with no layer.
    /// </remarks>
    /// <param name="painted">Whether the paths' shaders are not ready.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shadow_OfAShapeOutsideTheWindow_ReachesIntoIt(bool painted) =>
        ui.Invoke(() =>
        {
            Vector2[] beside = [new(-50, 20), new(-5, 20), new(-5, 120), new(-50, 120)];
            float[] shares = Blurred(beside, 8);
            Assert.InRange(shares[70 * Width], 40 / 255f, 0.5f);

            Compare(
                list => list.DrawShadow(Path(beside), new PathShadow(White, Vector2.Zero, 16)),
                shares,
                layers: painted ? 0 : 3,
                painted: painted
            );
            Compare(
                list => list.DrawShadow(Path(beside), new PathShadow(White, new Vector2(-40, 0), 16)),
                new float[Width * Height],
                layers: 0,
                painted: painted
            );
        });

    /// <summary>
    /// When there is no room for its layers, the shadow alone is left out: the shape is drawn, and nothing is thrown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer whose layers may hold 0 bytes, or the bytes of one layer of the shadow, and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw a white shadow of the quadrangle moved by (7.3, 9.6) with a blur of 4, and fill the quadrangle white; read every
    ///   pixel.
    ///
    /// Expected:
    /// - Each pixel is white by the quadrangle's share of it, within 3 of 255, and nothing of the shadow is around it. A layer is refused.
    /// </remarks>
    /// <param name="capacity">The bytes the layers may hold.</param>
    /// <param name="layers">The layers made.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(192 * 128 * 4, 1)]
    public void Shadow_NoRoomForItsLayers_IsLeftOut(long capacity, int layers) =>
        ui.Invoke(() =>
            Compare(
                list =>
                {
                    list.DrawShadow(Path(Shape), new PathShadow(White, Offset, 4));
                    list.FillPath(Path(Shape), White);
                },
                new PathReference().Polygon(Shape).Coverage(Width, Height),
                layers: layers,
                refused: 1,
                capacity: capacity
            )
        );

    /// <summary>
    /// Drawing the same shadows again, or moving them, allocates nothing and computes no cells.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer and a display list; 10 frames are drawn first.
    ///
    /// Steps:
    /// - In each of 100 more frames, write and draw a shadow of the quadrangle with a blur of 4 and one of the star with a blur of 24, moved
    ///   by a part of a pixel from frame to frame.
    ///
    /// Expected:
    /// - 0 bytes, and the count of cells made does not change.
    /// </remarks>
    /// <param name="painted">Whether the paths' shaders are not ready.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shadow_DrawnAgain_AllocatesNothing(bool painted) =>
        ui.Invoke(() =>
        {
            using var renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            renderer.PathShaders.Wait = painted ? Timeout.InfiniteTimeSpan : TimeSpan.Zero;
            var list = new DisplayList();
            PathGeometry shape = Path(Shape);
            PathGeometry star = Path(Star);
            for (int frame = 0; frame < 10; frame++)
            {
                DrawFrame(frame);
            }

            int made = PathCellBuilder.Shared.BuildCount;
            int next = 0;
            _ = PerformanceAssert.DoesNotAllocate(100, _ => DrawFrame(next++ % 20));

            Assert.Equal(made, PathCellBuilder.Shared.BuildCount);

            void DrawFrame(int frame)
            {
                list.Reset(1);
                list.PushTransform(Matrix3x2.CreateTranslation(frame * 0.3f, 0));
                list.DrawShadow(shape, new PathShadow(White, Offset, 4));
                list.DrawShadow(star, new PathShadow(White, Offset, 24));
                list.Pop();
                renderer.Draw(list, Black);
            }
        });

    // The shares of a shape blurred with a Gaussian of a standard deviation in the pixels the transform takes: the integral over each pixel
    // for a narrow one, from squares of a quarter of a pixel, and the sum over the pixels for a wide one, whose bell is smooth over them.
    private static float[] Blurred(Vector2[] corners, float sigma, Matrix3x2? transform = null)
    {
        Matrix3x2 m = transform ?? Matrix3x2.Identity;
        int parts = sigma is > 0 and < 3 ? 4 : 1;
        int width = (Width + (2 * Margin)) * parts;
        int height = (Height + (2 * Margin)) * parts;
        float[] shares = new PathReference().Polygon([.. corners.Select(corner => (corner + new Vector2(Margin)) * parts)]).Coverage(width, height);
        if (sigma > 0)
        {
            double square = (double)sigma * sigma * parts * parts;
            double a = square * ((m.M11 * m.M11) + (m.M21 * m.M21));
            double b = square * ((m.M11 * m.M12) + (m.M21 * m.M22));
            double c = square * ((m.M12 * m.M12) + (m.M22 * m.M22));
            shares = Math.Abs(b) < 1e-3 * a ? Pass(Pass(shares, 1, width, a), width, 1, c) : Turned(shares, a, b, c);
        }

        var pixels = new float[Width * Height];
        for (int i = 0; i < width * height; i++)
        {
            int x = ((i % width) / parts) - Margin;
            int y = ((i / width) / parts) - Margin;
            if (x is >= 0 and < Width && y is >= 0 and < Height)
            {
                pixels[(y * Width) + x] += shares[i] / (parts * parts);
            }
        }

        return pixels;

        float[] Pass(float[] from, int step, int other, double variance)
        {
            int reach = (int)Math.Ceiling(4 * Math.Sqrt(variance));
            double[] weights = [.. Enumerable.Range(-reach, (2 * reach) + 1).Select(n => Math.Exp(-n * n / (2 * variance)))];
            double sum = weights.Sum();
            int length = step == 1 ? width : height;
            var to = new float[from.Length];
            _ = Parallel.For(0, from.Length / length, line =>
            {
                for (int i = 0; i < length; i++)
                {
                    double total = 0;
                    for (int n = Math.Max(-reach, -i); n <= Math.Min(reach, length - 1 - i); n++)
                    {
                        total += weights[n + reach] * from[(line * other) + ((i + n) * step)];
                    }

                    to[(line * other) + (i * step)] = (float)(total / sum);
                }
            });
            return to;
        }

        float[] Turned(float[] from, double a, double b, double c)
        {
            double determinant = (a * c) - (b * b);
            int across = (int)Math.Ceiling(4 * Math.Sqrt(a));
            int down = (int)Math.Ceiling(4 * Math.Sqrt(c));
            var to = new float[from.Length];
            _ = Parallel.For(0, from.Length, at =>
            {
                double total = 0;
                double sum = 0;
                for (int y = -down; y <= down; y++)
                {
                    for (int x = -across; x <= across; x++)
                    {
                        double weight = Math.Exp(-((c * x * x) - (2 * b * x * y) + (a * y * y)) / (2 * determinant));
                        sum += weight;
                        int column = (at % width) + x;
                        int row = (at / width) + y;
                        total += column >= 0 && column < width && row >= 0 && row < height ? weight * from[(row * width) + column] : 0;
                    }
                }

                to[at] = (float)(total / sum);
            });
            return to;
        }
    }

    private static float[] Outside(Vector2[] corners, float[] shadow)
    {
        float[] shares = new PathReference().Polygon(corners).Coverage(Width, Height);
        return [.. shadow.Select((share, i) => share * (1 - shares[i]))];
    }

    // Draws over black and compares each pixel with the share of white.
    private static void Compare(
        Action<DisplayList> write,
        float[] shares,
        float tolerance = 3,
        int? layers = 3,
        int refused = 0,
        long? capacity = null,
        float scale = 1,
        bool painted = false,
        bool captured = false
    )
    {
        Color[] pixels = Draw(write, out int made, out int left, capacity, scale, painted, captured);
        float worst = 0;
        int where = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            float difference = MathF.Abs(pixels[i].R - (255 * shares[i]));
            if (difference > worst)
            {
                (worst, where) = (difference, i);
            }
        }

        Assert.True(
            worst <= tolerance,
            $"Pixel ({where % Width}, {where / Width}): {pixels[where].R} for {255 * shares[where]:0.00}, off by {worst:0.00}."
        );
        Assert.Equal((layers ?? made, refused), (made, left));
    }

    private static Color[] Draw(
        Action<DisplayList> write,
        out int layers,
        out int refused,
        long? capacity = null,
        float scale = 1,
        bool painted = false,
        bool captured = false
    )
    {
        using var renderer = D3D11Renderer.CreateOffscreen(Width, Height);
        renderer.PathShaders.Wait = painted ? Timeout.InfiniteTimeSpan : TimeSpan.Zero;
        renderer.LayerCapacityBytes = capacity ?? renderer.LayerCapacityBytes;
        var list = new DisplayList();
        list.Reset(scale);
        write(list);
        if (captured)
        {
            var cache = new TextureCache();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            ImageHandle image = cache.Reserve(Width, Height);
            renderer.CaptureInto(list, image, Black, atlas, cache);
            list.Reset(scale);
            list.DrawImage(0, 0, Width, Height, image, new Vector4(0, 0, Width, Height));
            renderer.Draw([list], Black, atlas, cache);
        }
        else
        {
            renderer.Draw(list, Black);
        }

        (layers, refused) = (renderer.LayerCount, renderer.LayersRefused);
        return renderer.CaptureFrame();
    }

    private static PathGeometry Path(Vector2[] corners)
    {
        PathBuilder builder = new PathBuilder().MoveTo(corners[0].X, corners[0].Y);
        foreach (Vector2 corner in corners.AsSpan(1))
        {
            _ = builder.LineTo(corner.X, corner.Y);
        }

        return builder.Close().Build();
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
