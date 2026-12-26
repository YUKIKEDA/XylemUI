using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// The renderer with no window (design §12.3, row P02a2): it draws into a texture on WARP, presents nothing, and reads the whole
// frame back. The checks of HelloWindow's --auto run here: the color of a rectangle and the ink of a line of text.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class OffscreenRenderTests(UiThreadFixture ui)
{
    private static readonly byte[] FontBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf"));
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Accent = Color.FromRgb(0x3366CC);
    private static readonly Color Light = Color.FromRgb(0xE8E8E8);

    /// <summary>
    /// The GPU's time of each draw comes back with the draw's number, also when a draw between them had no free query, and nothing is
    /// measured after the measuring stopped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer that measures, and a rectangle.
    ///
    /// Steps:
    /// - Draw 20 frames without reading a time, more than there are queries; read the times that are ready; draw one more and wait for
    ///   its time. Stop measuring and draw again.
    ///
    /// Expected:
    /// - The numbers go up, from 0, and the last is 20; no time is below 0. No time after the stop.
    /// </remarks>
    [Fact]
    public void MeasureGpu_GivesEachTimeItsDraw() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(64, 64);
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            list.FillRect(0, 0, 40, 40, Accent);
            IRenderTarget target = renderer;
            List<int> draws = [];

            target.MeasureGpu(true);
            for (int i = 0; i < 20; i++)
            {
                renderer.Draw(list, Clear, atlas);
            }

            _ = renderer.CaptureFrame();
            Read();
            int seen = draws.Count;
            renderer.Draw(list, Clear, atlas);
            _ = renderer.CaptureFrame();
            Read();

            Assert.Equal(0, draws[0]);
            Assert.InRange(seen, 1, 19);
            Assert.Equal(draws.Distinct().Order(), draws);
            Assert.Equal(20, draws[^1]);

            target.MeasureGpu(false);
            renderer.Draw(list, Clear, atlas);
            _ = renderer.CaptureFrame();
            Assert.False(target.TryReadGpu(out _, out _));

            // The queries of a frame that was read back are ready soon after it.
            void Read()
            {
                for (int tries = 0; tries < 200; tries++)
                {
                    while (target.TryReadGpu(out int draw, out double milliseconds))
                    {
                        Assert.True(milliseconds >= 0);
                        draws.Add(draw);
                    }

                    Thread.Sleep(1);
                }
            }
        });

    /// <summary>
    /// An offscreen renderer is WARP with no swap chain: it draws a rectangle and a line of text into its texture, its present
    /// does nothing, and the frame read back is the size asked for, with the rectangle's color and the text's ink.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of 320 x 120, the test font, a shaper, a DirectWrite rasterizer, an atlas, and a display list.
    ///
    /// Steps:
    /// - Draw a 40 x 40 rectangle of the accent at (0, 0) and "Hello, World! 日本語" at 24 px (pen 60, baseline 30), as
    ///   HelloWindow's frame does; present; read the frame back.
    ///
    /// Expected:
    /// - The renderer is WARP, with no swap chain and no waitable object; the frame is 320 x 120; the pixel (20, 20) is the accent;
    ///   some pixel of the box of the first glyph differs from the clear color by more than 100 in red; the corner (319, 119) is
    ///   the clear color.
    /// </remarks>
    [Fact]
    public void Offscreen_DrawsIntoItsTexture_AndReadsTheFrameBack() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(320, 120);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            list.FillRect(0, 0, 40, 40, Accent);
            _ = list.DrawText(shaper.Shape(font, "Hello, World! 日本語", Japanese), font, 24, atlas, 60, 30, Light);
            list.ResolveGlyphs(atlas);
            GlyphInstance first = FirstGlyph(list);

            renderer.Draw(list, Clear, atlas);
            renderer.Present();
            Color[] frame = renderer.CaptureFrame();

            Assert.True(renderer.IsWarp);
            Assert.Equal(0, renderer.FrameLatencyWaitableObject);
            unsafe
            {
                Assert.True(renderer.SwapChain is null);
            }

            Assert.Equal(320 * 120, frame.Length);
            Assert.Equal(Accent, frame[(20 * 320) + 20]);
            Assert.Equal(Clear, frame[^1]);
            bool ink = false;
            for (int y = first.Y; y < first.Y + first.Height && !ink; y++)
            {
                for (int x = first.X; x < first.X + first.Width && !ink; x++)
                {
                    ink = Math.Abs(frame[(y * 320) + x].R - Clear.R) > 100;
                }
            }

            Assert.True(ink);
        });

    /// <summary>
    /// The picture of a transition between two gradients of different kinds or color spaces is the sum of both, each by its share,
    /// and that of two of a kind is one gradient (design §2.14, "グラデーションの混ぜ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <c>GradientMix</c> from one brush of <see cref="ShapeRenderTests.Brush"/> to another, a quarter of the way.
    ///
    /// Steps:
    /// - Fill a rectangle of 60 x 40 in an offscreen frame of 120 x 80 with the mix's brush.
    ///
    /// Expected:
    /// - Each pixel is within 2 of three quarters of the first gradient's premultiplied sRGB color and a quarter of the second's: for
    ///   other kinds, for another color space, and with a stop of no alpha. The two linear ones of the same angle, stops, and
    ///   offsets give the same sum.
    /// </remarks>
    /// <param name="from">The brush the move starts from.</param>
    /// <param name="to">The brush the move goes to.</param>
    [Theory]
    [InlineData("linear 45", "radial")]
    [InlineData("conic", "fade")]
    [InlineData("fade", "oklab")]
    [InlineData("linear 90", "hard")]
    public void GradientMix_AQuarterOfTheWay_IsTheSumOfBoth(string from, string to) =>
        ui.Invoke(() =>
        {
            GradientBrush first = ShapeRenderTests.Brush(from);
            GradientBrush second = ShapeRenderTests.Brush(to);
            var mix = new GradientMix();
            mix.Start(first, second);
            mix.Move(0.25f);
            var rect = new Vector4(30, 20, 60, 40);
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(120, 80);
            var list = new DisplayList();
            list.FillRect(30, 20, 60, 40, mix.Brush, default);
            renderer.Draw(list, Clear);
            Color[] frame = renderer.CaptureFrame();
            for (int y = 0; y < 80; y++)
            {
                for (int x = 0; x < 120; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    Vector4 sum = Vector4.Lerp(ShapeReference.Gradient(first, p, rect), ShapeReference.Gradient(second, p, rect), 0.25f);
                    Color expected = ShapeReference.Over(sum * ShapeReference.Coverage(p, rect, Vector4.Zero), Clear);
                    Color actual = frame[(y * 120) + x];
                    int difference = Math.Max(
                        Math.Abs(expected.R - actual.R),
                        Math.Max(Math.Abs(expected.G - actual.G), Math.Abs(expected.B - actual.B))
                    );
                    Assert.True(difference <= 2, $"pixel ({x}, {y}): expected {expected}, got {actual}");
                }
            }
        });

    /// <summary>
    /// A transition's picture is the sum of its gradients inside a group's opacity and inside a clip too, and the list after it, whose
    /// gradient does not move, is drawn as before (design §2.14, "グラデーションの混ぜ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <c>GradientMix</c> a quarter of the way from a linear to a radial gradient, and an offscreen renderer of 120 x 80.
    ///
    /// Steps:
    /// - Fill a rectangle of 60 x 40 with the first gradient, then with the mix, then with the first gradient again, one frame each,
    ///   with an opacity of 0.5 around it, a clip of its left 30 columns, both, or neither.
    ///
    /// Expected:
    /// - Each pixel of the mix's frame is within 2 of the sum of the gradients' colors by their shares, times the opacity, inside the
    ///   clip, and of the clear color outside. The third frame equals the first.
    /// </remarks>
    /// <param name="faded">Whether a group's opacity is around the rectangle.</param>
    /// <param name="clipped">Whether a clip is around the rectangle.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void GradientMix_InAGroupOrAClip_IsTheSumOfBoth_AndLeavesTheNextListAlone(bool faded, bool clipped) =>
        ui.Invoke(() =>
        {
            GradientBrush first = ShapeRenderTests.Brush("linear 45");
            GradientBrush second = ShapeRenderTests.Brush("radial");
            var mix = new GradientMix();
            mix.Start(first, second);
            mix.Move(0.25f);
            var rect = new Vector4(30, 20, 60, 40);
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(120, 80);

            Color[] before = Frame(first);
            Color[] frame = Frame(mix.Brush);
            Color[] after = Frame(first);

            for (int y = 0; y < 80; y++)
            {
                for (int x = 0; x < 120; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    Vector4 sum = Vector4.Lerp(ShapeReference.Gradient(first, p, rect), ShapeReference.Gradient(second, p, rect), 0.25f);
                    float shown = clipped && x >= 60 ? 0 : ShapeReference.Coverage(p, rect, Vector4.Zero) * (faded ? 0.5f : 1);
                    Color expected = ShapeReference.Over(sum * shown, Clear);
                    Color actual = frame[(y * 120) + x];
                    int difference = Math.Max(
                        Math.Abs(expected.R - actual.R),
                        Math.Max(Math.Abs(expected.G - actual.G), Math.Abs(expected.B - actual.B))
                    );
                    Assert.True(difference <= 2, $"pixel ({x}, {y}): expected {expected}, got {actual}");
                }
            }

            Assert.Equal(before, after);

            Color[] Frame(GradientBrush brush)
            {
                var list = new DisplayList();
                if (clipped)
                {
                    list.PushClip(0, 0, 60, 80, default);
                }

                if (faded)
                {
                    list.PushOpacity(0.5f);
                }

                list.FillRect(30, 20, 60, 40, brush, default);
                if (faded)
                {
                    list.Pop();
                }

                if (clipped)
                {
                    list.Pop();
                }

                renderer.Draw(list, Clear);
                return renderer.CaptureFrame();
            }
        });

    /// <summary>
    /// A transition's picture in a border is the sum of its gradients there, over a fill of one color and over a gradient, and the fill
    /// inside it is as without it (design §5.0, "Shapes, brushes, and shadows"; §2.14, "グラデーションの混ぜ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A <c>GradientMix</c> a quarter of the way from a linear to a radial gradient, and an offscreen renderer of 120 x 80.
    ///
    /// Steps:
    /// - Fill a rectangle of 60 x 40 with one color, or with a conic gradient, with a border 10 wide of the mix's brush.
    ///
    /// Expected:
    /// - Each pixel is within 2 of the sum of the gradients' colors by their shares over the fill in the border, of the fill inside it,
    ///   and of the clear color outside the rectangle.
    /// </remarks>
    /// <param name="gradient">Whether the fill is a gradient.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GradientMix_InABorder_IsTheSumOfBothOverTheFill(bool gradient) =>
        ui.Invoke(() =>
        {
            GradientBrush first = ShapeRenderTests.Brush("linear 45");
            GradientBrush second = ShapeRenderTests.Brush("radial");
            GradientBrush under = ShapeRenderTests.Brush("conic");
            var solid = Color.FromRgb(0x3366CC);
            var mix = new GradientMix();
            mix.Start(first, second);
            mix.Move(0.25f);
            var rect = new Vector4(30, 20, 60, 40);
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(120, 80);
            var list = new DisplayList();
            list.FillRect(30, 20, 60, 40, gradient ? under : new Paint(solid), default, new Border(new BorderWidths(10), mix.Brush));
            renderer.Draw(list, Clear);
            Color[] frame = renderer.CaptureFrame();
            for (int y = 0; y < 80; y++)
            {
                for (int x = 0; x < 120; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    Vector4 color = gradient ? ShapeReference.Gradient(under, p, rect) : new Vector4(solid.R, solid.G, solid.B, 255) / 255;
                    if (x is < 40 or >= 80 || y is < 30 or >= 50)
                    {
                        Vector4 sum = Vector4.Lerp(ShapeReference.Gradient(first, p, rect), ShapeReference.Gradient(second, p, rect), 0.25f);
                        color = sum + (color * (1 - sum.W));
                    }

                    Color expected = ShapeReference.Over(color * ShapeReference.Coverage(p, rect, Vector4.Zero), Clear);
                    Color actual = frame[(y * 120) + x];
                    int difference = Math.Max(
                        Math.Abs(expected.R - actual.R),
                        Math.Max(Math.Abs(expected.G - actual.G), Math.Abs(expected.B - actual.B))
                    );
                    Assert.True(difference <= 2, $"pixel ({x}, {y}): expected {expected}, got {actual}");
                }
            }
        });

    /// <summary>
    /// A resize makes the texture again at the new size, and the next frame fills it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of 64 x 32 that drew one frame.
    ///
    /// Steps:
    /// - Resize to 100 x 50; draw a frame with only the clear color; read it back.
    ///
    /// Expected:
    /// - The renderer is 100 x 50, and every pixel of the frame read back, 5,000, is the clear color.
    /// </remarks>
    [Fact]
    public void Offscreen_Resize_MakesTheTextureAgain() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(64, 32);
            var list = new DisplayList();
            list.FillRect(0, 0, 64, 32, Accent);
            renderer.Draw(list, Clear, null);

            renderer.Resize(100, 50);
            list.Reset(1);
            renderer.Draw(list, Clear, null);
            Color[] frame = renderer.CaptureFrame();

            Assert.Equal((100, 50), (renderer.Width, renderer.Height));
            Assert.Equal(5_000, frame.Length);
            Assert.All(frame, color => Assert.Equal(Clear, color));
        });

    /// <summary>
    /// After a resize that failed, another resize makes the render target again, to the size before the failure too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of 64 x 32; no device makes a texture of the largest size an int gives.
    ///
    /// Steps:
    /// - Resize to <see cref="int.MaxValue"/> each way, which fails; resize to the size given; draw a frame with only the clear color; read it back.
    ///
    /// Expected:
    /// - The first resize throws; the second does not, and every pixel is the clear color.
    /// </remarks>
    /// <param name="width">The second resize's width.</param>
    [Theory]
    [InlineData(64)]
    [InlineData(100)]
    public void Offscreen_ResizeAfterAFailedOne_MakesTheTextureAgain(int width) =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(64, 32);
            _ = Assert.Throws<InvalidOperationException>(() => renderer.Resize(int.MaxValue, int.MaxValue));

            renderer.Resize(width, 32);
            renderer.Draw(new DisplayList(), Clear, null);
            Color[] frame = renderer.CaptureFrame();

            Assert.Equal((width, 32), (renderer.Width, renderer.Height));
            Assert.Equal(width * 32, frame.Length);
            Assert.All(frame, color => Assert.Equal(Clear, color));
        });

    /// <summary>
    /// A measured renderer with no window has no present latency, as it presents nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer that measures frames.
    ///
    /// Steps:
    /// - Draw and present a frame; read the present latency.
    ///
    /// Expected:
    /// - There is none, and nothing throws.
    /// </remarks>
    [Fact]
    public void Offscreen_Measured_HasNoPresentLatency() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(64, 32);
            renderer.StartMeasuringFrames();
            renderer.Draw(new DisplayList(), Clear, null);
            renderer.Present();

            Assert.False(renderer.TryReadPresentLatency(out _, out _));
        });

    /// <summary>
    /// A rectangle or an image with no width or no height draws nothing, whatever it is painted with, turned by a transform too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of 100 x 100.
    ///
    /// Steps:
    /// - Draw at (50, 50) a rectangle or an image of 0 x 40, 40 x 0, and 0 x 0, as it is or turned by 30 degrees about (50, 50), at an opacity of 1 or 0.5; read the frame back after each.
    ///
    /// Expected:
    /// - Every pixel is the clear color each time.
    /// </remarks>
    /// <param name="paint">What fills it.</param>
    [Theory]
    [InlineData("solid")]
    [InlineData("rounded")]
    [InlineData("border")]
    [InlineData("linear")]
    [InlineData("radial")]
    [InlineData("conic")]
    [InlineData("image")]
    public void ZeroSize_DrawsNothing(string paint) =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(100, 100);
            var cache = new TextureCache();
            ImageHandle image = cache.Add(2, 2, [.. Enumerable.Repeat((byte)255, 16)]);
            GradientStop[] stops = [new(0, Accent), new(1, Light)];
            Paint fill = paint switch
            {
                "linear" => GradientBrush.Linear(1, stops),
                "radial" => GradientBrush.Radial(new Vector2(0.5f, 0.5f), 0.5f, stops),
                "conic" => GradientBrush.Conic(new Vector2(0.5f, 0.5f), 0, stops),
                _ => Accent,
            };
            var wrong = new List<string>();
            foreach (Vector2 size in (Vector2[])[new(0, 40), new(40, 0), new(0, 0)])
            {
                foreach (bool turned in (bool[])[false, true])
                {
                    foreach (float opacity in (float[])[1, 0.5f])
                    {
                        var list = new DisplayList();
                        list.PushOpacity(opacity);
                        if (turned)
                        {
                            list.PushTransform(Matrix3x2.CreateRotation(MathF.PI / 6, new Vector2(50, 50)));
                        }

                        if (paint == "image")
                        {
                            list.DrawImage(50, 50, size.X, size.Y, image, new Vector4(0, 0, 2, 2));
                        }
                        else
                        {
                            Border? border = paint == "border" ? new Border(new BorderWidths(2, 2, 2, 2), new Paint(Light)) : null;
                            list.FillRect(50, 50, size.X, size.Y, fill, new CornerRadii(paint == "rounded" ? 4 : 0), border);
                        }

                        if (turned)
                        {
                            list.Pop();
                        }

                        list.Pop();
                        renderer.Draw([list], Clear, null, cache);
                        Color[] frame = renderer.CaptureFrame();
                        int changed = frame.Count(color => color != Clear);
                        if (changed > 0)
                        {
                            wrong.Add($"{size} turned {turned} opacity {opacity}: {changed} pixels, first {frame.First(color => color != Clear)}");
                        }
                    }
                }
            }

            Assert.True(wrong.Count == 0, string.Join("; ", wrong));
        });

    /// <summary>
    /// The read-back is not public API (design §12.3): the renderer's tests read pixels through internal members, and an app's tests
    /// through a headless app's renderer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Look for the public instance methods of <see cref="D3D11Renderer"/> named ReadPixel, CaptureFrame, or CaptureBackBuffer.
    ///
    /// Expected:
    /// - There are none.
    /// </remarks>
    [Fact]
    public void ReadBack_IsNotPublic()
    {
        string[] names = ["ReadPixel", "CaptureFrame", "CaptureBackBuffer"];
        System.Reflection.MethodInfo[] methods = typeof(D3D11Renderer).GetMethods(
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
        );
        Assert.DoesNotContain(methods, method => names.Contains(method.Name));
    }

    private static GlyphInstance FirstGlyph(DisplayList list)
    {
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            if (tag == CommandTag.FillRect)
            {
                _ = reader.ReadFillRect();
            }
            else
            {
                return reader.ReadGlyphRun().Glyphs[0];
            }
        }

        throw new InvalidOperationException("The list has no glyph run.");
    }
}
