using System.Numerics;
using XylemUI.Platform.Windows;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// The shadows of text on the D3D11 renderer (design §4.8, roadmap row T14): the pixels drawn on WARP are compared with a Gaussian blur
// computed on the CPU, in double precision and at full size, of the coverage DirectWrite gives for the glyph. The shadows are opaque
// white on black, so that a pixel is its coverage: the coverage is not corrected for the color, as text's is.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class TextShadowRenderTests(UiThreadFixture ui)
{
    private const int Width = 200;
    private const int Height = 160;
    private static readonly string EmojiPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguiemj.ttf");
    private static readonly byte[] FontBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf"));
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");
    private static readonly Color Black = Color.FromRgb(0x000000);
    private static readonly Color White = Color.FromRgb(0xFFFFFF);

    /// <summary>
    /// A shadow is the Gaussian blur of the glyph's coverage: as it is without blur, at full size for a small one, and shrunk and
    /// stretched for a large one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of 200 x 160, the test font, a shaper, a DirectWrite rasterizer, an atlas, and a display list.
    ///
    /// Steps:
    /// - Draw the shadow of "日" at 28 px in white over black, pen 80.25, baseline 90, with the blur radius <paramref name="radius"/>.
    ///
    /// Expected:
    /// - Every pixel of the frame is the CPU blur of the glyph's coverage at a quarter of a pixel, within
    ///   <paramref name="tolerance"/> of 255; without blur, that is the coverage itself. The radii have a standard deviation that is a
    ///   step's, so that rounding it adds nothing. The brightest pixel is over 20, so that the comparison sees the shadow.
    /// </remarks>
    /// <param name="radius">The blur radius: twice the standard deviation.</param>
    /// <param name="tolerance">The largest difference: 1 for rounding, 7 for an image that is stretched (design §4.8's trial: 5.4).</param>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(4, 1)]
    [InlineData(8, 7)]
    [InlineData(16, 7)]
    public void Shadow_IsTheGaussianBlurOfTheGlyph(float radius, int tolerance) =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            ReadOnlySpan<ShapedGlyph> glyphs = shaper.Shape(font, "日", Japanese);
            uint glyph = glyphs[0].GlyphId;

            list.DrawTextShadow(glyphs, font, 28, atlas, 80.25f, 90, default, radius, White);
            list.ResolveGlyphs(atlas);
            renderer.Draw(list, Black, atlas);

            double[] expected = Blurred(rasterizer, new GlyphKey(font, glyph, 28, 1), 80, 90, radius / 2.0);
            AssertNear(expected, renderer.CaptureFrame(), tolerance);
        });

    /// <summary>
    /// Inside a transform, the shadow is blurred at the size it is shown at; a clip cuts it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above.
    ///
    /// Steps:
    /// - Draw the shadow of "日" at 28 px, pen 80, baseline 90, blur radius 4 and 16; then, in another frame, at 14 px, pen 40, baseline
    ///   45, with half the radius inside a scale of 2, clipped to the rectangle (0, 0, 88, 160) in the window's pixels.
    ///
    /// Expected:
    /// - Left of the clip's edge, each pixel is the one drawn without the transform, within 1; right of it, all are black.
    /// </remarks>
    /// <param name="radius">The blur radius shown.</param>
    [Theory]
    [InlineData(4)]
    [InlineData(16)]
    public void Shadow_InATransformAndAClip_IsTheOneOfTheSizeShown(float radius) =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            list.DrawTextShadow(shaper.Shape(font, "日", Japanese), font, 28, atlas, 80, 90, default, radius, White);
            list.ResolveGlyphs(atlas);
            renderer.Draw(list, Black, atlas);
            Color[] plain = renderer.CaptureFrame();

            list.Reset();
            list.PushClip(0, 0, 88, 160, default);
            list.PushTransform(Matrix3x2.CreateScale(2));
            list.DrawTextShadow(shaper.Shape(font, "日", Japanese), font, 14, atlas, 40, 45, default, radius / 2, White);
            list.Pop();
            list.Pop();
            list.ResolveGlyphs(atlas);
            renderer.Draw(list, Black, atlas);
            Color[] scaled = renderer.CaptureFrame();

            for (int i = 0; i < plain.Length; i++)
            {
                int expected = i % Width < 88 ? plain[i].R : 0;
                Assert.True(
                    Math.Abs(expected - scaled[i].R) <= 1,
                    $"The pixel ({i % Width}, {i / Width}) is {scaled[i].R}, and {expected} was expected."
                );
            }
        });

    /// <summary>
    /// A group's opacity scales the shadow, in the frame that makes its image and in the next one, and nothing of the blur is cut at the
    /// layer's edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above.
    ///
    /// Steps:
    /// - Draw the shadow of "日" at 28 px, pen 80, baseline 90, with a blur radius of 16 and an offset of (7, 5), in a group of opacity
    ///   0.5, in two frames, the first with an empty atlas; then without the group.
    ///
    /// Expected:
    /// - Each pixel of both frames is half that without the group, within 1.
    /// </remarks>
    [Fact]
    public void Shadow_InAGroup_TakesItsOpacity() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            Color[] first = Frame(group: true);
            Color[] second = Frame(group: true);
            Color[] plain = Frame(group: false);

            for (int i = 0; i < plain.Length; i++)
            {
                Assert.InRange(first[i].R - (plain[i].R / 2.0), -1.01, 1.01);
                Assert.Equal(first[i], second[i]);
            }

            Color[] Frame(bool group)
            {
                atlas.BeginFrame();
                list.Reset();
                if (group)
                {
                    list.PushOpacity(0.5f);
                }

                list.DrawTextShadow(shaper.Shape(font, "日", Japanese), font, 28, atlas, 80, 90, new Vector2(7, 5), 16, White);
                if (group)
                {
                    list.Pop();
                }

                list.ResolveGlyphs(atlas);
                renderer.Draw(list, Black, atlas);
                return renderer.CaptureFrame();
            }
        });

    /// <summary>
    /// The shadow of a decoration's line is the Gaussian blur of its rectangle, whose edges are not rounded to pixels, in a transform and
    /// a group too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of 200 x 160 and a display list.
    ///
    /// Steps:
    /// - Draw the shadow of the rectangle (30.3, 60.6, 90.5, 1.4) with a blur radius of <paramref name="radius"/> and an offset of (7, 5) in
    ///   white over black; again at half the size inside a scale of 2; and again in a group of opacity 0.5.
    ///
    /// Expected:
    /// - Each pixel of the first two is the product of the blurred step edges at its center (the normal distribution's differences along x
    ///   and y), within 3 of 255 (the shader's formula of the error function is an approximation); of the third, half that within 3. The
    ///   brightest is over 20.
    /// </remarks>
    /// <param name="radius">The blur radius: twice the standard deviation.</param>
    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    public void RectShadow_IsTheGaussianBlurOfTheRectangle(float radius) =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            Color[] plain = Frame(l => l.DrawRectShadow(30.3f, 60.6f, 90.5f, 1.4f, new TextShadow(White, new Vector2(7, 5), radius)), 0);
            Color[] scaled = Frame(
                l =>
                {
                    l.PushTransform(Matrix3x2.CreateScale(2));
                    l.DrawRectShadow(15.15f, 30.3f, 45.25f, 0.7f, new TextShadow(White, new Vector2(3.5f, 2.5f), radius / 2));
                },
                1
            );
            Color[] group = Frame(
                l =>
                {
                    l.PushOpacity(0.5f);
                    l.DrawRectShadow(30.3f, 60.6f, 90.5f, 1.4f, new TextShadow(White, new Vector2(7, 5), radius));
                },
                1
            );

            double[] expected = new double[Width * Height];
            for (int i = 0; i < expected.Length; i++)
            {
                double across = Between((i % Width) + 0.5, 37.3, 127.8, radius / 2.0);
                double down = Between((i / Width) + 0.5, 65.6, 67, radius / 2.0);
                expected[i] = 255 * across * down;
            }

            AssertNear(expected, plain, 3);
            AssertNear(expected, scaled, 3);
            AssertNear([.. expected.Select(e => e / 2)], group, 3);

            Color[] Frame(Action<DisplayList> draw, int scopes)
            {
                list.Reset();
                draw(list);
                for (int i = 0; i < scopes; i++)
                {
                    list.Pop();
                }

                renderer.Draw(list, Black, atlas);
                return renderer.CaptureFrame();
            }
        });

    // How much of the interval from `from` to `to`, blurred with a standard deviation, is at a place.
    private static double Between(double at, double from, double to, double sigma)
    {
        // The normal distribution by the midpoint rule, 64 steps a standard deviation.
        double step = sigma / 64;
        double sum = 0;
        for (double x = from + (step / 2); x < to; x += step)
        {
            sum += Math.Exp(-(x - at) * (x - at) / (2 * sigma * sigma)) * step;
        }

        return sum / (sigma * Math.Sqrt(2 * Math.PI));
    }

    /// <summary>
    /// A color glyph's shadow is its shape in the shadow's one color, and the text over it is drawn as without a shadow.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, and Segoe UI Emoji (skipped where Windows lacks it).
    ///
    /// Steps:
    /// - Draw the shadow of "😀" at 32 px in white over black, pen 40, baseline 80, without blur, with an offset of (60, 0); then the
    ///   emoji itself with the pen at 40.
    ///
    /// Expected:
    /// - Every pixel of the right half is gray (its three channels are the same), and its value is the alpha of the emoji's image in the
    ///   atlas there, within 1. Some pixel of the left half has red and blue more than 60 apart.
    /// </remarks>
    [Fact]
    public void Shadow_OfAColorGlyph_IsItsShapeInOneColor() =>
        ui.Invoke(() =>
        {
            Assert.SkipUnless(File.Exists(EmojiPath), "Windows has no Segoe UI Emoji (seguiemj.ttf).");
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            using Font emoji = Font.FromFile(EmojiPath, 0);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            ReadOnlySpan<ShapedGlyph> glyphs = shaper.Shape(emoji, "😀", Japanese);

            list.DrawTextShadow(glyphs, emoji, 32, atlas, 40, 80, new Vector2(60, 0), 0, White);
            _ = list.DrawText(glyphs, emoji, 32, atlas, 40, 80, White);
            list.ResolveGlyphs(atlas);
            renderer.Draw(list, Black, atlas);
            Color[] frame = renderer.CaptureFrame();

            Assert.True(atlas.TryGet(new GlyphKey(emoji, glyphs[0].GlyphId, 32, 0), out AtlasGlyph image));
            Assert.Equal(GlyphCoverage.Color, image.Coverage);
            ReadOnlySpan<byte> page = atlas.GetPagePixels(GlyphCoverage.Color, image.Page);
            int side = atlas.GetPageSize(GlyphCoverage.Color);
            bool colored = false;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    Color pixel = frame[(y * Width) + x];
                    if (x < 96)
                    {
                        colored |= Math.Abs(pixel.R - pixel.B) > 60;
                        continue;
                    }

                    int column = x - 100 - image.BearingX;
                    int row = y - 80 + image.BearingY;
                    bool inside = column >= 0 && column < image.Width && row >= 0 && row < image.Height;
                    int alpha = inside ? page[((((image.Y + row) * side) + image.X + column) * 4) + 3] : 0;
                    Assert.True(pixel.R == pixel.G && pixel.G == pixel.B, $"The pixel ({x}, {y}) of the shadow is {pixel}.");
                    Assert.True(Math.Abs(alpha - pixel.R) <= 1, $"The pixel ({x}, {y}) is {pixel.R}, and the emoji's alpha is {alpha}.");
                }
            }

            Assert.True(colored, "No pixel of the emoji has red and blue apart.");
        });

    /// <summary>
    /// A steady-state frame with shadows allocates nothing, and draws them in as many draws as the kinds of pixel change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer, the test font, an atlas, and a display list rewritten each frame with the shadow of "Hello 日本語" at 24 px
    ///   with a blur radius of 4 and one of 16, and the text over them. Warmed up with 20 frames.
    ///
    /// Steps:
    /// - Run 100 frames, measuring the bytes allocated on this thread.
    ///
    /// Expected:
    /// - 0 bytes; no image was made and the display list never grew; the frame is 2 draws: the two shadows, and the text.
    /// </remarks>
    [Fact]
    public void SteadyState_FrameWithShadows_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            for (int i = 0; i < 20; i++)
            {
                Frame(i);
            }

            int rasterized = atlas.RasterizeCount;
            int growth = list.GrowthCount;
            PerformanceAssert.DoesNotAllocate(100, i => Frame(i + 1_000));
            Assert.Equal(rasterized, atlas.RasterizeCount);
            Assert.Equal(growth, list.GrowthCount);
            Assert.Equal(2, renderer.LastDrawCount);

            void Frame(int frame)
            {
                atlas.BeginFrame();
                list.Reset();
                ReadOnlySpan<ShapedGlyph> glyphs = shaper.Shape(font, "Hello 日本語", Japanese);
                float pen = 10 + (frame % 3);
                list.DrawTextShadow(glyphs, font, 24, atlas, pen, 60, new Vector2(2, 2), 4, White);
                list.DrawTextShadow(glyphs, font, 24, atlas, pen, 60, new Vector2(0, 4), 16, White);
                _ = list.DrawText(glyphs, font, 24, atlas, pen, 60, White);
                list.ResolveGlyphs(atlas);
                renderer.Draw(list, Black, atlas);
            }
        });

    /// <summary>
    /// After a lost device is made again (design §5.0.2, "デバイスの喪失からの復帰"), the shadows are drawn as before, outside a clip and
    /// in one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock, the test font, an atlas, and a frame of "n" at 24 px with
    ///   a shadow of a blur radius of 4 and one of 16 in a clip.
    ///
    /// Steps:
    /// - Draw and read the frame. Make the next checked call fail as on a lost device, and draw. Advance the clock by 350 ms; draw and read
    ///   the frame.
    ///
    /// Expected:
    /// - The renderer is lost, then not. The two frames are equal, and not all black.
    /// </remarks>
    [Fact]
    public void Shadows_AfterALostDevice_AreDrawnAsBefore() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer renderer = device.CreateRenderer(0, Width, Height, composed: false);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            Color[] before = Read();

            DeviceLossFaults.FailNextCall();
            Draw();
            Assert.True(renderer.IsLost);
            time.Advance(TimeSpan.FromMilliseconds(350));

            Assert.False(renderer.IsLost);
            Assert.Equal(before, Read());
            Assert.Contains(before, static pixel => pixel.R > 0);

            Color[] Read()
            {
                Draw();
                return renderer.CaptureFrame();
            }

            void Draw()
            {
                atlas.BeginFrame();
                var list = new DisplayList();
                ReadOnlySpan<ShapedGlyph> glyphs = shaper.Shape(font, "n", Japanese);
                list.DrawTextShadow(glyphs, font, 24, atlas, 20, 60, Vector2.Zero, 4, White);
                list.PushClip(50, 0, 60, 100, new CornerRadii(8));
                list.DrawTextShadow(glyphs, font, 24, atlas, 70, 60, Vector2.Zero, 16, White);
                list.Pop();
                list.ResolveGlyphs(atlas);
                renderer.Draw(list, Black, atlas);
            }
        });

    // The frame a shadow should give, 0 to 255: the glyph's coverage placed with its pen at (pen, baseline), blurred along the rows and
    // the columns.
    private static double[] Blurred(DirectWriteGlyphRasterizer rasterizer, in GlyphKey key, int pen, int baseline, double sigma)
    {
        GlyphBox box = rasterizer.Measure(key);
        byte[] ink = new byte[box.Width * box.Height];
        rasterizer.Rasterize(key, ink, box.Width);
        double[] frame = new double[Width * Height];
        for (int y = 0; y < box.Height; y++)
        {
            for (int x = 0; x < box.Width; x++)
            {
                frame[((baseline - box.Top + y) * Width) + pen + box.Left + x] = ink[(y * box.Width) + x];
            }
        }

        return sigma > 0 ? Pass(Pass(frame, sigma, 1), sigma, Width) : frame;
    }

    private static double[] Pass(double[] from, double sigma, int step)
    {
        int reach = (int)Math.Ceiling(4 * sigma);
        double[] weights = [.. Enumerable.Range(-reach, (2 * reach) + 1).Select(i => Math.Exp(-(i * i) / (2 * sigma * sigma)))];
        double sum = weights.Sum();
        double[] to = new double[from.Length];
        for (int i = 0; i < from.Length; i++)
        {
            for (int w = 0; w < weights.Length; w++)
            {
                int at = i + ((w - reach) * step);
                if (at >= 0 && at < from.Length)
                {
                    to[i] += from[at] * weights[w] / sum;
                }
            }
        }

        return to;
    }

    private static void AssertNear(double[] expected, Color[] actual, int tolerance)
    {
        int brightest = 0;
        double worst = 0;
        int at = 0;
        for (int i = 0; i < actual.Length; i++)
        {
            brightest = Math.Max(brightest, actual[i].R);
            double difference = Math.Abs(expected[i] - actual[i].R);
            if (difference > worst)
            {
                (worst, at) = (difference, i);
            }
        }

        Assert.True(
            worst <= tolerance + 0.5,
            $"The pixel ({at % Width}, {at / Width}) is {actual[at].R}, and the blur gives {expected[at]:0.0} (within {tolerance})."
        );
        Assert.True(brightest > 20, $"The brightest pixel is {brightest}.");
    }
}
