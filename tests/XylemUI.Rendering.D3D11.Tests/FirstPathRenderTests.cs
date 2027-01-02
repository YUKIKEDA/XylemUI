using System.Numerics;
using TerraFX.Interop.DirectX;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// What is drawn for paths before their shaders are ready, and that nothing of it stays (row R5, design §5.0, "The first path"). The pixels
// are read back on WARP.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class FirstPathRenderTests(UiThreadFixture ui)
{
    private const int Width = 320;
    private const int Height = 120;

    private static readonly Color Black = Color.FromRgb(0);
    private static readonly Color White = Color.FromRgb(0xFFFFFF);

    /// <summary>
    /// The coarse form of large paths is over with the second their shaders are given: after it, each pixel is the one of a renderer that
    /// never drew that form.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two WARP renderers with an atlas each: the shaders of one wait a second on a clock the test moves, those of the other none. A list
    ///   with a wave of 300 x 6, larger than a plot of the atlas and, above it, one of 100 x 6, which is an image in the atlas.
    ///
    /// Steps:
    /// - Draw the list with both; move the clock by a second, and draw it with the first again.
    ///
    /// Expected:
    /// - Before the second is over, the large wave is painted, and pixels of its rows differ from the other renderer's; those of the small
    ///   wave do not. After it, the large wave is drawn by the shaders, and no pixel differs.
    /// </remarks>
    [Fact]
    public void Draw_AfterTheShadersHadTheirTime_LeavesNothingOfTheCoarseForm() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            var waves = new WaveShapes();
            var list = new DisplayList();
            foreach ((float top, float length) in (ReadOnlySpan<(float, float)>)[(30.3f, 100), (80.3f, 300)])
            {
                list.PushTransform(Matrix3x2.CreateTranslation(10.3f, top));
                list.DrawPath(waves.Get(3, 0, length), new Stroke(White, 3));
                list.Pop();
            }

            using var waiting = D3D11Renderer.CreateOffscreen(Width, Height);
            waiting.PathShaders.Time = time;
            using var ready = D3D11Renderer.CreateOffscreen(Width, Height);
            ready.PathShaders.Wait = TimeSpan.Zero;
            using var atlas = new GlyphAtlas(new NoGlyphs());
            using var other = new GlyphAtlas(new NoGlyphs());

            Color[] expected = Draw(ready, list, other, PathForm.Cells);
            Color[] first = Draw(waiting, list, atlas, PathForm.Painted);
            time.Advance(TimeSpan.FromSeconds(1));
            Color[] second = Draw(waiting, list, atlas, PathForm.Cells);

            const int Half = Width * Height / 2;
            Assert.Equal(expected[..Half], first[..Half]);
            Assert.NotEqual(expected[Half..], first[Half..]);
            Assert.Equal(expected, second);
        });

    private static unsafe Color[] Draw(D3D11Renderer renderer, DisplayList list, GlyphAtlas atlas, PathForm large)
    {
        renderer.Draw(list, Black, atlas);
        Assert.Equal((PathForm.Image, large), (list.Paths[0].Form, list.Paths[1].Form));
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
