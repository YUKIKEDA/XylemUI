using System.Numerics;
using TerraFX.Interop.DirectX;
using XylemUI.Text;

namespace XylemUI.Rendering.D3D11.Tests;

// Clips to a path on the D3D11 renderer (roadmap row R5, design §5.0, "The clip to a path"). The pixels are read back on WARP over black and
// compared with PathReference: the share of the path in a pixel times what is drawn there without the clip.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class ClipPathRenderTests(UiThreadFixture ui)
{
    private const int Width = 240;
    private const int Height = 160;

    private static readonly Color Black = Color.FromRgb(0);
    private static readonly Color White = Color.FromRgb(0xFFFFFF);
    private static readonly Color Red = Color.FromRgb(0xE02020);
    private static readonly Color Blue = Color.FromRgb(0x2040C0);
    private static readonly Vector2[] Shape = [new(30.3f, 20.7f), new(200.1f, 42.4f), new(171.9f, 140.2f), new(63.6f, 121.5f)];

    /// <summary>
    /// Two shapes, one over the other, in a clip are cut as one: at the clip's edge nothing of the lower one shows. So it is in each form of
    /// the path: its cells, its picture in the atlas, and a picture painted for the draw while the paths' shaders are not ready.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - In a clip to a quadrangle whose corners are on no pixel's side, fill the window red and then blue; read every pixel.
    /// - Do the same with an opacity of 0.5 on the clip, as a node gives it.
    ///
    /// Expected:
    /// - Each pixel is the reference's share of blue, times the opacity, within 3 of 255 on each channel. One layer, and none refused.
    /// </remarks>
    /// <param name="alpha">The clip's opacity.</param>
    /// <param name="form">The form of the path.</param>
    [Theory]
    [InlineData(1, nameof(PathForm.Cells))]
    [InlineData(0.5f, nameof(PathForm.Cells))]
    [InlineData(1, nameof(PathForm.Image))]
    [InlineData(0.5f, nameof(PathForm.Image))]
    [InlineData(1, nameof(PathForm.Painted))]
    [InlineData(0.5f, nameof(PathForm.Painted))]
    public void Clip_OverlappingShapes_AreCutAsOne(float alpha, string form) =>
        ui.Invoke(() =>
            Compare(
                list =>
                {
                    list.PushClip(Path(Shape), Vector2.Zero, alpha);
                    list.FillRect(0, 0, Width, Height, Red);
                    list.FillRect(0, 0, Width, Height, Blue);
                    list.Pop();
                },
                Shares(Shape).Select(share => share * alpha).ToArray(),
                Blue,
                form: Enum.Parse<PathForm>(form)
            )
        );

    /// <summary>
    /// A clip in a transform and in a clip to another path leaves what is inside both, and what follows is not cut.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Fill the triangle and the quadrangle alone in white, in the same form, turned by 0.3 about (120, 80), for their shares of each
    ///   pixel.
    /// - In a clip to a triangle, turned by 0.3 about (120, 80) with its content, push the clip to the quadrangle and fill the window white.
    ///   After both, fill (0, 150, 240, 10) white. Read every pixel.
    ///
    /// Expected:
    /// - Each pixel is the product of the two shares, within 3 of 255, and white in the last ten rows. Two layers, and none refused.
    /// </remarks>
    /// <param name="form">The form of the clips' paths.</param>
    [Theory]
    [InlineData(nameof(PathForm.Cells))]
    [InlineData(nameof(PathForm.Image))]
    [InlineData(nameof(PathForm.Painted))]
    public void Clip_InAnotherAndATransform_LeavesTheInsideOfBoth(string form) =>
        ui.Invoke(() =>
        {
            Vector2[] triangle = [new(20, 10), new(220, 60), new(60, 148)];
            Matrix3x2 turn = Matrix3x2.CreateRotation(0.3f, new Vector2(120, 80));
            float[] outer = Filled(triangle);
            float[] inner = Filled(Shape);
            float[] both = [.. outer.Select((share, i) => i >= 150 * Width ? 1 : share * inner[i])];

            Compare(
                list =>
                {
                    list.PushTransform(turn);
                    list.PushClip(Path(triangle));
                    list.PushClip(Path(Shape));
                    list.FillRect(-200, -200, 800, 800, White);
                    list.Pop();
                    list.Pop();
                    list.Pop();
                    list.FillRect(0, 150, Width, 10, White);
                },
                both,
                White,
                layers: 2,
                form: Enum.Parse<PathForm>(form)
            );

            // The share of the pixels the same path covers when it is filled. The forms differ from each other by a few of 255 on an edge.
            float[] Filled(Vector2[] corners) =>
                [
                    .. Draw(
                            list =>
                            {
                                list.PushTransform(turn);
                                list.FillPath(Path(corners), White);
                                list.Pop();
                            },
                            out _,
                            out _,
                            form: Enum.Parse<PathForm>(form)
                        )
                        .Select(pixel => pixel.R / 255f),
                ];
        });

    /// <summary>
    /// When there is no room for the clip's layer, what is in it is cut to the whole pixels around the path, and takes the opacity itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer whose layers may hold 0 bytes, and a display list at scale 1.
    ///
    /// Steps:
    /// - In a clip to the quadrangle with an opacity of 0.5, fill the window white; read every pixel.
    ///
    /// Expected:
    /// - Half white in columns 30 to 200 and rows 20 to 140, and black elsewhere, within 1. One layer refused.
    /// </remarks>
    [Fact]
    public void Clip_NoRoomForTheLayer_CutsToTheBoxAroundThePath() =>
        ui.Invoke(() =>
        {
            var box = new float[Width * Height];
            for (int i = 0; i < box.Length; i++)
            {
                box[i] = i % Width is >= 30 and < 201 && i / Width is >= 20 and < 141 ? 0.5f : 0;
            }

            Compare(
                list =>
                {
                    list.PushClip(Path(Shape), Vector2.Zero, 0.5f);
                    list.FillRect(0, 0, Width, Height, White);
                    list.Pop();
                },
                box,
                White,
                tolerance: 1,
                layers: 0,
                refused: 1
            );
        });

    /// <summary>
    /// A clip whose path, or whose content, is outside the window or outside the clip around it takes no layer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - In a clip to the quadrangle moved 300 right, fill the window white. In a clip to the quadrangle, fill (210, 0, 20, 20). In the
    ///   clip (0, 0, 20, 20) and the one to the quadrangle, fill the window white.
    ///
    /// Expected:
    /// - Every pixel is black, and no layer is made or refused.
    /// </remarks>
    [Fact]
    public void Clip_NothingOfItInTheWindow_TakesNoLayer() =>
        ui.Invoke(() =>
            Compare(
                list =>
                {
                    list.PushTransform(Matrix3x2.CreateTranslation(300, 0));
                    list.PushClip(Path(Shape));
                    list.FillRect(-300, 0, Width, Height, White);
                    list.FillRect(0, 0, Width, Height, White);
                    list.Pop();
                    list.Pop();
                    list.PushClip(Path(Shape));
                    list.FillRect(210, 0, 20, 20, White);
                    list.Pop();
                    list.PushClip(0, 0, 20, 20, default);
                    list.PushClip(Path(Shape));
                    list.FillRect(0, 0, Width, Height, White);
                    list.Pop();
                    list.Pop();
                },
                new float[Width * Height],
                White,
                layers: 0
            )
        );

    // Draws over black and compares each pixel with the reference's share of a color.
    private static void Compare(
        Action<DisplayList> write,
        float[] shares,
        Color color,
        int tolerance = 3,
        int layers = 1,
        int refused = 0,
        PathForm form = PathForm.Cells
    )
    {
        Color[] pixels = Draw(write, out int made, out int left, hasRoom: refused == 0, form);
        for (int i = 0; i < pixels.Length; i++)
        {
            Color got = pixels[i];
            float difference = MathF.Max(
                MathF.Abs(got.R - (color.R * shares[i])),
                MathF.Max(MathF.Abs(got.G - (color.G * shares[i])), MathF.Abs(got.B - (color.B * shares[i])))
            );
            Assert.True(difference <= tolerance + 0.5f, $"Pixel ({i % Width}, {i / Width}): {got} for a share of {shares[i]}.");
        }

        Assert.Equal((layers, refused), (made, left));
    }

    private static unsafe Color[] Draw(
        Action<DisplayList> write,
        out int layers,
        out int refused,
        bool hasRoom = true,
        PathForm form = PathForm.Cells
    )
    {
        // Without an atlas there is no image, and before the shaders are ready no cells.
        using var renderer = D3D11Renderer.CreateOffscreen(Width, Height);
        using GlyphAtlas? atlas = form == PathForm.Image ? new GlyphAtlas(new NoGlyphs()) : null;
        renderer.PathShaders.Wait = form == PathForm.Cells ? TimeSpan.Zero : Timeout.InfiniteTimeSpan;
        if (!hasRoom)
        {
            renderer.LayerCapacityBytes = 0;
        }

        var list = new DisplayList();
        write(list);
        renderer.Draw(list, Black, atlas);
        foreach (ref readonly PathRecord record in list.Paths)
        {
            Assert.Equal(form, record.Form);
        }

        (layers, refused) = (renderer.LayerCount, renderer.LayersRefused);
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

    private static float[] Shares(Vector2[] corners) => new PathReference().Polygon(corners).Coverage(Width, Height);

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
