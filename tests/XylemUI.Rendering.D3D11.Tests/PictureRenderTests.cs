using System.Numerics;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// Display lists drawn into images (row B5, design §13.1, "タブの一覧") on an offscreen WARP renderer: the pictures of a tab overview.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class PictureRenderTests(UiThreadFixture ui)
{
    private const int Width = 100;
    private const int Height = 80;
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Paper = Color.FromRgb(0xFFFFFF);
    private static readonly Color Red = Color.FromRgb(0xE02020);
    private static readonly Color Blue = Color.FromRgb(0x2040E0);

    /// <summary>
    /// A list drawn into an image shows where the image is drawn, over the image's clear color, a translucent group included; the
    /// frame around it is drawn at the frame's own size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A renderer of 100 x 80; a reserved image of 40 x 120, taller than the frame.
    ///
    /// Steps:
    /// - Draw into the image a red box of 10 x 10 at (5, 100) and a blue one of 10 x 10 at (20, 100) in a group of opacity 0.5, over
    ///   white. Draw a frame with the image's part (0, 90, 40, 30) at (10, 20), and a red box at (90, 70, 10, 10). Read it.
    ///
    /// Expected:
    /// - Red at (20, 35), blue half over white at (35, 35), white at (12, 22), the clear color at (5, 5), and red at (95, 75), each
    ///   within 1; one capture, one texture, and no upload.
    /// </remarks>
    [Fact]
    public void Capture_ShowsWhereTheImageIsDrawn() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            var cache = new TextureCache();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            ImageHandle image = cache.Reserve(40, 120);
            var picture = new DisplayList();
            picture.FillRect(5, 100, 10, 10, Red);
            picture.PushOpacity(0.5f);
            picture.FillRect(20, 100, 10, 10, Blue);
            picture.FillRect(20, 100, 10, 5, Blue);
            picture.Pop();

            renderer.CaptureInto(picture, image, Paper, atlas, cache);
            Color[] frame = Draw(renderer, cache, list =>
            {
                list.DrawImage(10, 20, 40, 30, image, new Vector4(0, 90, 40, 30));
                list.FillRect(90, 70, 10, 10, Red);
            });

            AssertNear(Red, frame[(35 * Width) + 20]);
            AssertNear(Color.FromRgb(0x90A0F0), frame[(35 * Width) + 35]);
            AssertNear(Paper, frame[(22 * Width) + 12]);
            AssertNear(Clear, frame[(5 * Width) + 5]);
            AssertNear(Red, frame[(75 * Width) + 95]);
            Assert.Equal((1, 1, 0), (renderer.ImageCaptures, renderer.ImageTexturesMade, renderer.ImageUploads));
        });

    /// <summary>
    /// A second capture into an image draws over its texture; a released image lets its texture go, and the next image of the slot
    /// gets its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A renderer; a reserved image of 20 x 20.
    ///
    /// Steps:
    /// - Capture red, then blue; draw it; read. Release it; draw a frame; read the textures. Reserve 30 x 30, capture red, draw; read.
    ///
    /// Expected:
    /// - Blue with one texture made; none left; red, two made, one held.
    /// </remarks>
    [Fact]
    public void Capture_KeepsTheTexture_UntilTheImageIsReleased() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            var cache = new TextureCache();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            ImageHandle image = cache.Reserve(20, 20);
            renderer.CaptureInto(new DisplayList(), image, Red, atlas, cache);
            renderer.CaptureInto(new DisplayList(), image, Blue, atlas, cache);

            AssertNear(Blue, Draw(renderer, cache, list => list.DrawImage(0, 0, 20, 20, image, new Vector4(0, 0, 20, 20)))[(10 * Width) + 10]);
            Assert.Equal((1, 1), (renderer.ImageTexturesMade, renderer.ImageTextureCount));

            cache.Release(image);
            _ = Draw(renderer, cache, static _ => { });
            Assert.Equal(0, renderer.ImageTextureCount);

            ImageHandle next = cache.Reserve(30, 30);
            renderer.CaptureInto(new DisplayList(), next, Red, atlas, cache);
            AssertNear(Red, Draw(renderer, cache, list => list.DrawImage(0, 0, 30, 30, next, new Vector4(0, 0, 30, 30)))[(25 * Width) + 25]);
            Assert.Equal((image.Index, 2, 1), (next.Index, renderer.ImageTexturesMade, renderer.ImageTextureCount));
        });

    /// <summary>
    /// A capture that a buffer cannot hold leaves the image's earlier picture as it was, is reported once until a capture fits, and
    /// does not stop the frame's draw (design §5.0.2, "インスタンスのバッファの上限").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A renderer whose buffer limit holds 256 instances; a reserved image of 20 x 20; a handler that keeps the reports.
    ///
    /// Steps:
    /// - Capture red (no command). Capture 300 blue rectangles over blue, twice; draw the image and read it. Capture blue (no
    ///   command); capture 300 again.
    ///
    /// Expected:
    /// - The two large captures are dropped and the image is still red, drawn by the frame; one report. The small blue capture fits;
    ///   the large one after it is reported again: 2 reports, 3 dropped.
    /// </remarks>
    [Fact]
    public void Capture_ABufferCannotHold_KeepsTheEarlierPictureAndReportsOnce() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            renderer.BufferLimit = 256 * 32;
            var cache = new TextureCache();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            ImageHandle image = cache.Reserve(20, 20);
            var large = new DisplayList();
            for (int i = 0; i < 300; i++)
            {
                large.FillRect(0, 0, 20, 20, Blue);
            }

            var reports = new List<Exception>();
            Action<ErrorReport> previous = ErrorReporting.Handler;
            ErrorReporting.Handler = report =>
            {
                if (report.Exception is FrameTooLargeException)
                {
                    reports.Add(report.Exception);
                }
            };
            try
            {
                renderer.CaptureInto(new DisplayList(), image, Red, atlas, cache);
                Assert.False(renderer.DroppedLastCapture);
                renderer.CaptureInto(large, image, Blue, atlas, cache);
                Assert.True(renderer.DroppedLastCapture);
                renderer.CaptureInto(large, image, Blue, atlas, cache);
                Color[] frame = Draw(renderer, cache, list => list.DrawImage(0, 0, 20, 20, image, new Vector4(0, 0, 20, 20)));

                AssertNear(Red, frame[(10 * Width) + 10]);
                Assert.False(renderer.DroppedLastDraw);
                _ = Assert.Single(reports);

                renderer.CaptureInto(new DisplayList(), image, Blue, atlas, cache);
                Assert.False(renderer.DroppedLastCapture);
                renderer.CaptureInto(large, image, Blue, atlas, cache);
                Assert.Equal(2, reports.Count);
                Assert.Equal(3, renderer.DroppedFrames);
            }
            finally
            {
                ErrorReporting.Handler = previous;
            }
        });

    /// <summary>
    /// A frame that lets go of pictures ends with one Flush, however many they are; a frame that lets go of none, and one that lets go
    /// of a decoded image alone, has none (question 9 of the tab overview,
    /// https://github.com/YUKIKEDA/XylemUI/pull/1557#issuecomment-7947158083).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A renderer; three reserved images and a decoded one, all of 8 x 8.
    ///
    /// Steps:
    /// - Capture into the three; draw two frames. Release the decoded one; draw. Release the three; draw two frames. Read the number of
    ///   flushes after each frame.
    ///
    /// Expected:
    /// - 0, 0; 0; 1, 1; no texture is left.
    /// </remarks>
    [Fact]
    public void ReleasedPictures_AreFollowedByOneFlush() =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(Width, Height);
            var cache = new TextureCache();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            ImageHandle decoded = cache.Add(8, 8, new byte[8 * 8 * 4]);
            ImageHandle[] pictures = [cache.Reserve(8, 8), cache.Reserve(8, 8), cache.Reserve(8, 8)];
            foreach (ImageHandle picture in pictures)
            {
                renderer.CaptureInto(new DisplayList(), picture, Red, atlas, cache);
            }

            var flushes = new List<int>();
            void Frame()
            {
                _ = Draw(renderer, cache, static _ => { });
                flushes.Add(renderer.PictureFlushes);
            }

            Frame();
            Frame();
            Assert.Equal(4, renderer.ImageTextureCount);
            cache.Release(decoded);
            Frame();
            Assert.Equal(3, renderer.ImageTextureCount);
            foreach (ImageHandle picture in pictures)
            {
                cache.Release(picture);
            }

            Frame();
            Frame();

            Assert.Equal([0, 0, 0, 1, 1], flushes);
            Assert.Equal(0, renderer.ImageTextureCount);
        });

    private static Color[] Draw(D3D11Renderer renderer, TextureCache cache, Action<DisplayList> write)
    {
        var list = new DisplayList();
        write(list);
        renderer.Draw([list], Clear, null, cache);
        return renderer.CaptureFrame();
    }

    private static void AssertNear(Color expected, Color actual)
    {
        int difference = Math.Max(Math.Abs(expected.R - actual.R), Math.Max(Math.Abs(expected.G - actual.G), Math.Abs(expected.B - actual.B)));
        Assert.True(difference <= 1, $"expected {expected}, got {actual}");
    }

    private sealed class NoGlyphs : IGlyphRasterizer
    {
        public GlyphBox Measure(in GlyphKey glyph) => default;

        public void Rasterize(in GlyphKey glyph, Span<byte> destination, int stride) { }
    }
}
