using System.Numerics;
using TerraFX.Interop.DirectX;

namespace XylemUI.Rendering.D3D11.Tests;

// The edges of shapes and clips inside a transform with different scales in x and y (Issue #1886; design §5.0, "The API of layers,
// clips, transforms, and DrawingContext"). The pixels are read back on WARP, white on black. The reference takes the outline of each
// shape as points, moves the points by the transform, and measures the distance to them in physical pixels.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class UnevenScaleRenderTests(UiThreadFixture ui)
{
    private const int Width = 240;
    private const int Height = 160;

    private static readonly Color Black = Color.FromRgb(0);
    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly Vector2 Middle = new(120, 80);

    /// <summary>
    /// Which shape a case draws. Each is around (120, 80).
    /// </summary>
    public enum Shape
    {
        /// <summary>A rounded rectangle.</summary>
        Rounded,

        /// <summary>The border of a rounded rectangle that has no fill.</summary>
        Border,

        /// <summary>A shadow with no blur, beside its element.</summary>
        Shadow,

        /// <summary>A filled ellipse.</summary>
        Ellipse,

        /// <summary>The outline of an ellipse.</summary>
        Ring,

        /// <summary>A line with round caps that runs at a slope.</summary>
        Line,

        /// <summary>An arc with round caps.</summary>
        Arc,

        /// <summary>A sector of three quarters of a turn.</summary>
        Sector,

        /// <summary>A rounded clip over a filled window.</summary>
        Clip,

        /// <summary>A rounded clip that cuts out, over a filled window.</summary>
        ClipOut,
    }

    /// <summary>
    /// The edges of every shape and clip are a pixel wide on the screen, whatever the scales in x and y.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Push the transform: the case's scales about (120, 80), then its turn, which is also turned by 0.3 before the scales when the
    ///   case turns; draw the case's shape in white; read every pixel.
    ///
    /// Expected:
    /// - Each pixel is within 12 of 255 of the reference, half a pixel less the distance on the screen to the moved outline; 26 for the
    ///   sector, whose sharp corners are where two edges are near. With one scale for both, the mean, the differences were 46 to 64.
    /// </remarks>
    /// <param name="shape">The shape.</param>
    /// <param name="across">The scale in x.</param>
    /// <param name="down">The scale in y.</param>
    /// <param name="angle">The turn, in radians.</param>
    [Theory]
    [InlineData(Shape.Rounded, 4f, 1f, 0f)]
    [InlineData(Shape.Rounded, 1f, 0.3f, 0f)]
    [InlineData(Shape.Rounded, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Border, 4f, 1f, 0f)]
    [InlineData(Shape.Border, 1f, 0.3f, 0f)]
    [InlineData(Shape.Border, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Shadow, 4f, 1f, 0f)]
    [InlineData(Shape.Shadow, 1f, 0.3f, 0f)]
    [InlineData(Shape.Shadow, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Ellipse, 4f, 1f, 0f)]
    [InlineData(Shape.Ellipse, 1f, 0.3f, 0f)]
    [InlineData(Shape.Ellipse, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Ring, 4f, 1f, 0f)]
    [InlineData(Shape.Ring, 1f, 0.3f, 0f)]
    [InlineData(Shape.Ring, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Line, 4f, 1f, 0f)]
    [InlineData(Shape.Line, 1f, 0.3f, 0f)]
    [InlineData(Shape.Line, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Arc, 4f, 1f, 0f)]
    [InlineData(Shape.Arc, 1f, 0.3f, 0f)]
    [InlineData(Shape.Arc, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Sector, 4f, 1f, 0f)]
    [InlineData(Shape.Sector, 1f, 0.3f, 0f)]
    [InlineData(Shape.Sector, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.Clip, 4f, 1f, 0f)]
    [InlineData(Shape.Clip, 1f, 0.3f, 0f)]
    [InlineData(Shape.Clip, 0.4f, 1.1f, 0.5f)]
    [InlineData(Shape.ClipOut, 4f, 1f, 0f)]
    [InlineData(Shape.ClipOut, 1f, 0.3f, 0f)]
    [InlineData(Shape.ClipOut, 0.4f, 1.1f, 0.5f)]
    public void Edge_UnderDifferentScales_IsAPixelWide(Shape shape, float across, float down, float angle) =>
        ui.Invoke(() =>
        {
            Matrix3x2 transform =
                Matrix3x2.CreateRotation(angle == 0 ? 0 : 0.3f, Middle)
                * Matrix3x2.CreateScale(across, down, Middle)
                * Matrix3x2.CreateRotation(angle, Middle);
            Vector2[][] outlines = [.. Outlines(shape).Select(outline => outline.Select(p => Vector2.Transform(p, transform)).ToArray())];

            Color[] pixels = Draw(list =>
            {
                list.PushTransform(transform);
                Write(list, shape);
                list.Pop();
            });

            (int worst, int at) = (0, 0);
            for (int i = 0; i < pixels.Length; i++)
            {
                float expected = 255 * Math.Clamp(0.5f - Distance(outlines, new Vector2((i % Width) + 0.5f, (i / Width) + 0.5f)), 0, 1);
                int difference = (int)MathF.Abs(pixels[i].R - (shape == Shape.ClipOut ? 255 - expected : expected));
                (worst, at) = difference > worst ? (difference, i) : (worst, at);
            }

            Assert.True(
                worst <= (shape == Shape.Sector ? 26 : 12),
                $"pixel ({at % Width}, {at / Width}) is {pixels[at].R}, {worst} from the reference"
            );
        });

    /// <summary>
    /// The pixels beside a rectangle scaled by 4 in x only have the share of them that is covered, and a thin line is as light as its
    /// height on the screen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Push the scale (4, 1); fill the rectangles (5, 20.25, 30, 20) and, with rounded corners, (5, 60.25, 30, 20) in white; draw the line
    ///   from (5, 100.5) to (35, 100.5), 0.5 wide.
    /// - Read the pixels at the left side, the top, and the line.
    ///
    /// Expected:
    /// - For both rectangles: (19, middle) is black and (20, middle) white, as the left side is on a pixel's side; the row under the top
    ///   edge is three quarters of white and the one above it black.
    /// - The line is half of white.
    /// </remarks>
    [Fact]
    public void Edge_ScaledInXOnly_IsTheShareCovered() =>
        ui.Invoke(() =>
        {
            Color[] pixels = Draw(list =>
            {
                list.PushTransform(Matrix3x2.CreateScale(4, 1));
                list.FillRect(5, 20.25f, 30, 20, White);
                list.FillRect(5, 60.25f, 30, 20, White, new CornerRadii(4));
                list.DrawLine(5, 100.5f, 35, 100.5f, new Stroke(White, 0.5f));
                list.Pop();
            });

            foreach (int top in (int[])[20, 60])
            {
                Assert.Equal(0, pixels[((top + 10) * Width) + 19].R);
                Assert.Equal(255, pixels[((top + 10) * Width) + 20].R);
                Assert.InRange(pixels[(top * Width) + 80].R, 190, 192);
                Assert.Equal(0, pixels[((top - 1) * Width) + 80].R);
            }

            Assert.InRange(pixels[(100 * Width) + 80].R, 127, 128);
        });

    /// <summary>
    /// The edges of an image are a pixel wide on the screen too, whatever the scales in x and y.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer, a display list at scale 1, and a white image of 16 by 16.
    ///
    /// Steps:
    /// - Push the transform as for the shapes; draw the image in (100, 50, 40, 60); read every pixel.
    ///
    /// Expected:
    /// - Each pixel more than two from a corner of the moved rectangle, where two edges are near, is within 3 of 255 of the reference.
    /// </remarks>
    /// <param name="across">The scale in x.</param>
    /// <param name="down">The scale in y.</param>
    /// <param name="angle">The turn, in radians.</param>
    [Theory]
    [InlineData(4f, 1f, 0f)]
    [InlineData(1f, 0.3f, 0f)]
    [InlineData(0.4f, 1.1f, 0.5f)]
    public void Edge_OfAnImage_IsAPixelWide(float across, float down, float angle) =>
        ui.Invoke(() =>
        {
            Matrix3x2 transform =
                Matrix3x2.CreateRotation(angle == 0 ? 0 : 0.3f, Middle)
                * Matrix3x2.CreateScale(across, down, Middle)
                * Matrix3x2.CreateRotation(angle, Middle);
            Vector2[] corners = [new(100, 50), new(140, 50), new(140, 110), new(100, 110)];
            Vector2[] outline = [.. corners.Select(p => Vector2.Transform(p, transform))];
            using D3D11Renderer renderer = Create();
            var cache = new TextureCache();
            byte[] texels = new byte[16 * 16 * 4];
            texels.AsSpan().Fill(255);
            ImageHandle image = cache.Add(16, 16, texels);
            var list = new DisplayList();
            list.PushTransform(transform);
            list.DrawImage(100, 50, 40, 60, image, new Vector4(0, 0, 16, 16));
            list.Pop();
            renderer.Draw([list], Black, null, cache);
            Color[] pixels = renderer.CaptureFrame();

            for (int i = 0; i < pixels.Length; i++)
            {
                var p = new Vector2((i % Width) + 0.5f, (i / Width) + 0.5f);
                if (outline.Any(corner => Vector2.Distance(corner, p) <= 2))
                {
                    continue;
                }

                float expected = 255 * Math.Clamp(0.5f - Distance([outline], p), 0, 1);
                Assert.True(MathF.Abs(pixels[i].R - expected) <= 3, $"pixel {p} is {pixels[i].R}, not {expected}");
            }
        });

    /// <summary>
    /// Only a state with different scales in x and y, its own or those of a clip around it, takes the shaders for uneven scales: clips,
    /// turns, mirror images, and zooms stay in one draw, and the shader changes where such a state starts and ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Draw a rounded rectangle in a rounded clip; in 40 turns, each with a zoom of its own, every other one mirrored; then in the
    ///   scale (1.2, 0.8); then in the clip again.
    /// - Draw the rounded rectangle in the clip, then in a rounded clip pushed inside the scale (1.2, 0.8) whose scale is taken back
    ///   inside it, then in the first clip again.
    ///
    /// Expected:
    /// - Each list is three draws: before, in, and after the uneven state.
    /// </remarks>
    [Fact]
    public void Draws_AreSplit_OnlyWhereTheScalesDiffer() =>
        ui.Invoke(() =>
        {
            Matrix3x2 uneven = Matrix3x2.CreateScale(1.2f, 0.8f, Middle);
            Assert.True(Matrix3x2.Invert(uneven, out Matrix3x2 back));
            using D3D11Renderer renderer = Create();

            var turns = new DisplayList();
            InClip(turns);
            for (int i = 0; i < 40; i++)
            {
                float zoom = 0.3f + (0.17f * i);
                turns.PushTransform(Matrix3x2.CreateScale(i % 2 == 0 ? zoom : -zoom, zoom) * Matrix3x2.CreateRotation(0.37f * i, Middle));
                Write(turns, Shape.Rounded);
                turns.Pop();
            }

            turns.PushTransform(uneven);
            Write(turns, Shape.Rounded);
            turns.Pop();
            InClip(turns);
            renderer.Draw(turns, Black);
            Assert.Equal(3, renderer.LastDrawCount);

            var clips = new DisplayList();
            InClip(clips);
            clips.PushTransform(uneven);
            clips.PushClip(90, 50, 60, 60, new CornerRadii(8));
            clips.PushTransform(back);
            Write(clips, Shape.Rounded);
            clips.Pop();
            clips.Pop();
            clips.Pop();
            InClip(clips);
            renderer.Draw(clips, Black);
            Assert.Equal(3, renderer.LastDrawCount);

            static void InClip(DisplayList list)
            {
                list.PushClip(90, 50, 60, 60, new CornerRadii(8));
                Write(list, Shape.Rounded);
                list.Pop();
            }
        });

    /// <summary>
    /// A shape of an uneven scale is drawn with the shader of even scales until the driver had its time for its own, and the renderer tells
    /// the window that there is something to replace, and when it can be.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer whose shaders for uneven scales wait a second on a clock that the test moves, and a list with a rounded rectangle
    ///   in a turn and another in the scale (1.2, 0.8).
    ///
    /// Steps:
    /// - Draw the list; move the clock by 0.999 seconds and draw it again; move it by another 0.001 and draw it a third time.
    ///
    /// Expected:
    /// - The first two draws are one draw call, and leave a stand-in that cannot be replaced before the second is over. The third is two
    ///   draw calls, and leaves none.
    /// </remarks>
    [Fact]
    public void Draw_BeforeTheShaderHadItsTime_UsesTheOneOfEvenScales() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            renderer.UnevenShaders.Time = time;
            IRenderTarget target = renderer;
            var list = new DisplayList();
            list.PushTransform(Matrix3x2.CreateRotation(0.37f, Middle));
            Write(list, Shape.Rounded);
            list.Pop();
            list.PushTransform(Matrix3x2.CreateScale(1.2f, 0.8f, Middle));
            Write(list, Shape.Rounded);
            list.Pop();

            renderer.Draw(list, Black);
            Assert.Equal((1, true, false), (renderer.LastDrawCount, target.DrewStandIns, target.CanReplaceStandIns));
            time.Advance(TimeSpan.FromMilliseconds(999));
            renderer.Draw(list, Black);
            Assert.Equal((1, true, false), (renderer.LastDrawCount, target.DrewStandIns, target.CanReplaceStandIns));
            time.Advance(TimeSpan.FromMilliseconds(1));
            Assert.True(target.CanReplaceStandIns);
            renderer.Draw(list, Black);
            Assert.Equal((2, false), (renderer.LastDrawCount, target.DrewStandIns));
        });

    /// <summary>
    /// A frame makes one shader for uneven scales or draws with one for the first time, and leaves the others to the next frames: WARP
    /// compiles a shader in its first draw, and a frame with several would take the sum.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer whose shaders for uneven scales wait a second on a clock that the test moves, and a list with a rounded rectangle
    ///   and an ellipse, which need a shader each, in the scale (1.2, 0.8).
    ///
    /// Steps:
    /// - Draw the list twice; move the clock by a second and draw it twice more.
    ///
    /// Expected:
    /// - The first draw leaves a shader that the next frame can make at once. After the second both are made, and no stand-in can be replaced
    ///   before the second is over. The third replaces one and leaves the other to the next frame, and the fourth leaves no stand-in.
    /// </remarks>
    [Fact]
    public void Draw_OfTwoKinds_TakesOneShaderInAFrame() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            renderer.UnevenShaders.Time = time;
            IRenderTarget target = renderer;
            var list = new DisplayList();
            list.PushTransform(Matrix3x2.CreateScale(1.2f, 0.8f, Middle));
            Write(list, Shape.Rounded);
            Write(list, Shape.Ellipse);
            list.Pop();

            renderer.Draw(list, Black);
            Assert.Equal((true, true), (target.DrewStandIns, target.CanReplaceStandIns));
            renderer.Draw(list, Black);
            Assert.Equal((true, false), (target.DrewStandIns, target.CanReplaceStandIns));
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.True(target.CanReplaceStandIns);
            renderer.Draw(list, Black);
            Assert.Equal((true, true), (target.DrewStandIns, target.CanReplaceStandIns));
            renderer.Draw(list, Black);
            Assert.False(target.DrewStandIns);
        });

    private static void Write(DisplayList list, Shape shape)
    {
        switch (shape)
        {
            case Shape.Rounded:
                list.FillRect(100, 50, 40, 60, White, new CornerRadii(12));
                break;
            case Shape.Border:
                list.FillRect(100, 50, 40, 60, default(Color), new CornerRadii(18), new Border(new BorderWidths(8), White));
                break;
            case Shape.Shadow:
                list.DrawShadow(300, 50, 40, 60, new CornerRadii(12), new BoxShadow(White, new Vector2(-200, 0), 0));
                break;
            case Shape.Ellipse:
                list.FillEllipse(120, 80, 20, 30, White);
                break;
            case Shape.Ring:
                list.DrawEllipse(120, 80, 20, 30, new Stroke(White, 8));
                break;
            case Shape.Line:
                list.DrawLine(105, 60, 135, 100, new Stroke(White, 12, LineCap.Round));
                break;
            case Shape.Arc:
                list.DrawArc(120, 80, 22, 20, 250, new Stroke(White, 10, LineCap.Round));
                break;
            case Shape.Sector:
                list.FillSector(120, 80, 25, 30, 270, White);
                break;
            case Shape.Clip:
                list.PushClip(100, 50, 40, 60, new CornerRadii(12));
                list.FillRect(-1000, -1000, 3000, 3000, White);
                list.Pop();
                break;
            default:
                list.PushClipOut(100, 50, 40, 60, new CornerRadii(12));
                list.FillRect(-1000, -1000, 3000, 3000, White);
                list.Pop();
                break;
        }
    }

    // The outlines of what Write draws, closed; a point inside one of them is inside the shape, and inside two of them is not.
    private static Vector2[][] Outlines(Shape shape) =>
        shape switch
        {
            Shape.Border => [RoundedRect(100, 50, 40, 60, 18), RoundedRect(108, 58, 24, 44, 10)],
            Shape.Ellipse => [Ellipse(20, 30, 0)],
            Shape.Ring => [Ellipse(20, 30, 4), Ellipse(20, 30, -4)],
            Shape.Line => [Pill(new Vector2(105, 60), new Vector2(135, 100), 6)],
            Shape.Arc => [ArcBand(22, 20, 250, 5)],
            Shape.Sector =>
            [
                [Middle, .. Turn(Middle, 25, 30, 300, 270)],
            ],
            _ => [RoundedRect(100, 50, 40, 60, 12)],
        };

    // Points of a circle's arc between two angles in degrees, clockwise from the top.
    private static IEnumerable<Vector2> Turn(Vector2 center, float radius, float from, float to, int count) =>
        Enumerable
            .Range(0, count + 1)
            .Select(i => (from + ((to - from) * i / count)) * MathF.PI / 180)
            .Select(angle => center + (radius * new Vector2(MathF.Sin(angle), -MathF.Cos(angle))));

    private static Vector2[] RoundedRect(float x, float y, float width, float height, float radius) =>
        [
            .. Turn(new Vector2(x + width - radius, y + radius), radius, 0, 90, 40),
            .. Turn(new Vector2(x + width - radius, y + height - radius), radius, 90, 180, 40),
            .. Turn(new Vector2(x + radius, y + height - radius), radius, 180, 270, 40),
            .. Turn(new Vector2(x + radius, y + radius), radius, 270, 360, 40),
        ];

    // The ellipse about the middle, or the line `offset` outside it along its normals.
    private static Vector2[] Ellipse(float a, float b, float offset) =>
        [
            .. Enumerable
                .Range(0, 360)
                .Select(i => i * MathF.PI / 180)
                .Select(t =>
                    Middle
                    + new Vector2(a * MathF.Cos(t), b * MathF.Sin(t))
                    + (offset * Vector2.Normalize(new Vector2(b * MathF.Cos(t), a * MathF.Sin(t))))
                ),
        ];

    private static Vector2[] Pill(Vector2 from, Vector2 to, float radius)
    {
        float angle = MathF.Atan2(to.X - from.X, from.Y - to.Y) * 180 / MathF.PI;
        return [.. Turn(to, radius, angle - 90, angle + 90, 80), .. Turn(from, radius, angle + 90, angle + 270, 80)];
    }

    // The band of half the width `half` along an arc about the middle, with its round ends.
    private static Vector2[] ArcBand(float radius, float start, float sweep, float half)
    {
        float end = start + sweep;
        Vector2 At(float angle) => Middle + (radius * new Vector2(MathF.Sin(angle * MathF.PI / 180), -MathF.Cos(angle * MathF.PI / 180)));
        return
        [
            .. Turn(Middle, radius + half, start, end, 250),
            .. Turn(At(end), half, end, end + 180, 80),
            .. Turn(Middle, radius - half, end, start, 250),
            .. Turn(At(start), half, start + 180, start + 360, 80),
        ];
    }

    // The distance from p to the nearest outline, below 0 inside.
    private static float Distance(Vector2[][] outlines, Vector2 p)
    {
        float nearest = float.MaxValue;
        bool inside = false;
        foreach (Vector2[] outline in outlines)
        {
            Vector2 a = outline[^1];
            foreach (Vector2 b in outline)
            {
                Vector2 side = b - a;
                float length = side.LengthSquared();
                float t = length > 0 ? Math.Clamp(Vector2.Dot(p - a, side) / length, 0, 1) : 0;
                nearest = MathF.Min(nearest, Vector2.DistanceSquared(p, a + (t * side)));
                inside ^= a.Y <= p.Y != b.Y <= p.Y && p.X < a.X + ((p.Y - a.Y) * side.X / side.Y);
                a = b;
            }
        }

        return inside ? -MathF.Sqrt(nearest) : MathF.Sqrt(nearest);
    }

    private static D3D11Renderer Create()
    {
        D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
        renderer.UnevenShaders.Wait = TimeSpan.Zero;
        return renderer;
    }

    private static unsafe Color[] Draw(Action<DisplayList> write)
    {
        using D3D11Renderer renderer = Create();
        var list = new DisplayList();
        write(list);
        renderer.Draw(list, Black);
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
}
