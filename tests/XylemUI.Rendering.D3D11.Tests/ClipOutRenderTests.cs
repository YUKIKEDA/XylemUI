using System.Numerics;
using TerraFX.Interop.DirectX;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Rendering.D3D11.Tests;

// The clip that cuts a rounded rectangle out on the D3D11 renderer (row R11, design §5.0, "The clip that cuts out"). The pixels are
// read back on WARP and compared with a CPU reference, each channel within 1: a command's coverage times the coverage of each
// clip that keeps its inside and one less the coverage of each cut-out, each taken by the distance to the rounded rectangle's
// edge. Text is compared with text drawn without the cut-out, as ClipRenderTests compares it. The hit test is compared with the
// coverage drawn, and a shape drawn alone between two states is checked to join the states' draw with the same pixels.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed unsafe class ClipOutRenderTests(UiThreadFixture ui)
{
    private static readonly byte[] FontBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf"));
    private static readonly TextLanguage Japanese = TextLanguage.FromTag("ja");
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Ink = Color.FromRgb(0x2040C0);
    private static readonly Color Paper = Color.FromRgb(0xF0F0F0);
    private static readonly Color HalfRed = new(0xE0, 0x20, 0x20, 128);
    private static readonly Vector4 Window = new(0, 0, 236, 156);
    private static readonly NodeHandle Node = new(1, 1);

    /// <summary>
    /// A cut-out circle leaves a rectangle drawn outside it, with its edge antialiased as one less a rounded clip's coverage.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Push the cut-out (90, 50, 60, 60) of radius 30, a circle; fill (10, 10, 200, 120) with ink; pop. Read every pixel.
    ///
    /// Expected:
    /// - Inside the rectangle, ink times one less the circle's coverage; outside it, the clear color; each channel within 1.
    /// </remarks>
    [Fact]
    public void ClipOut_Circle_LeavesTheOutside() =>
        ui.Invoke(() =>
            ShapeRenderTests.Compare(
                list =>
                {
                    list.PushClipOut(90, 50, 60, 60, new CornerRadii(30));
                    list.FillRect(10, 10, 200, 120, Ink);
                    list.Pop();
                },
                Window,
                p =>
                    Inside(p, new Vector4(10, 10, 200, 120))
                        ? ShapeReference.Premultiply(Ink) * Out(p, new Vector4(90, 50, 60, 60), 30)
                        : Vector4.Zero,
                tolerance: 1
            )
        );

    /// <summary>
    /// A cut-out inside a rounded clip leaves what lies inside the clip and outside the cut-out, each edge antialiased.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Push the clip (40, 30, 140, 100) of radius 30; push the cut-out (90, 50, 60, 50) with radii 20, 8, 0, and 14; fill (10, 10,
    ///   220, 140) with ink; pop twice. Read every pixel.
    ///
    /// Expected:
    /// - Ink times the clip's coverage times one less the cut-out's, over the clear color, each channel within 1.
    /// </remarks>
    [Fact]
    public void ClipOut_InARoundedClip_LeavesTheRingBetween() =>
        ui.Invoke(() =>
            ShapeRenderTests.Compare(
                list =>
                {
                    list.PushClip(40, 30, 140, 100, new CornerRadii(30));
                    list.PushClipOut(90, 50, 60, 50, new CornerRadii(20, 8, 0, 14));
                    list.FillRect(10, 10, 220, 140, Ink);
                    list.Pop();
                    list.Pop();
                },
                Window,
                p =>
                    ShapeReference.Premultiply(Ink)
                    * ShapeReference.Coverage(p, new Vector4(40, 30, 140, 100), new Vector4(30))
                    * (1 - ShapeReference.Coverage(p, new Vector4(90, 50, 60, 50), new Vector4(20, 8, 0, 14))),
                tolerance: 1
            )
        );

    /// <summary>
    /// A cut-out in a rotation turns with it, as does the rectangle it cuts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Push the rotation by -20 degrees about (118, 78); push the cut-out (78, 48, 80, 60) of radius 24; fill (40, 20, 160, 120)
    ///   with ink; pop twice. Read every pixel.
    ///
    /// Expected:
    /// - Ink times the rectangle's coverage times one less the cut-out's, both at the pixel turned back, over the clear color, each
    ///   channel within 1.
    /// </remarks>
    [Fact]
    public void ClipOut_InARotation_TurnsWithIt() =>
        ui.Invoke(() =>
        {
            Matrix3x2 rotation = Matrix3x2.CreateRotation(-MathF.PI / 9, new Vector2(118, 78));
            Matrix3x2.Invert(rotation, out Matrix3x2 back);
            ShapeRenderTests.Compare(
                list =>
                {
                    list.PushTransform(rotation);
                    list.PushClipOut(78, 48, 80, 60, new CornerRadii(24));
                    list.FillRect(40, 20, 160, 120, Ink);
                    list.Pop();
                    list.Pop();
                },
                Window,
                p =>
                {
                    Vector2 q = Vector2.Transform(p, back);
                    return ShapeReference.Premultiply(Ink)
                        * ShapeReference.Coverage(q, new Vector4(40, 20, 160, 120), Vector4.Zero)
                        * Out(q, new Vector4(78, 48, 80, 60), 24);
                },
                tolerance: 1
            );
        });

    /// <summary>
    /// A group whose children overlap is a layer: a cut-out pushed around the group is applied once, to the layer as it is
    /// composited, and one pushed inside it is applied to each child.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Case around: push the cut-out (70, 40, 90, 70) of radius 30; push opacity 0.5; fill (20, 20, 180, 110) with ink and (60,
    ///   30, 150, 100) with red of alpha 128; pop twice.
    /// - Case inside: push opacity 0.5, then the cut-out; the same fills; pop twice.
    /// - Read every pixel.
    ///
    /// Expected:
    /// - Around: (red over ink) times 0.5 times one less the cut-out's coverage c. Inside: (red times (1 − c) over ink times (1 − c))
    ///   times 0.5. Over the clear color, each channel within 1; one layer.
    /// </remarks>
    /// <param name="around">Whether the cut-out is pushed around the group.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClipOut_AndAGroup_CutsTheLayerOrEachChild(bool around) =>
        ui.Invoke(() =>
        {
            var cut = new Vector4(70, 40, 90, 70);
            ShapeRenderTests.Compare(
                list =>
                {
                    if (around)
                    {
                        list.PushClipOut(cut.X, cut.Y, cut.Z, cut.W, new CornerRadii(30));
                        list.PushOpacity(0.5f);
                    }
                    else
                    {
                        list.PushOpacity(0.5f);
                        list.PushClipOut(cut.X, cut.Y, cut.Z, cut.W, new CornerRadii(30));
                    }

                    list.FillRect(20, 20, 180, 110, Ink);
                    list.FillRect(60, 30, 150, 100, HalfRed);
                    list.Pop();
                    list.Pop();
                },
                Window,
                p =>
                {
                    float kept = Out(p, cut, 30);
                    Vector4 red = Inside(p, new Vector4(60, 30, 150, 100)) ? ShapeReference.Premultiply(HalfRed) : Vector4.Zero;
                    Vector4 ink = Inside(p, new Vector4(20, 20, 180, 110)) ? ShapeReference.Premultiply(Ink) : Vector4.Zero;
                    return around ? Over(red, ink) * 0.5f * kept : Over(red * kept, ink * kept) * 0.5f;
                },
                tolerance: 1,
                check: renderer => Assert.Equal(1, renderer.LayerCount)
            );
        });

    /// <summary>
    /// A cut-out past MaxRoundedClips rounded clips is a layer, composited with the clips around it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - For k from 0 to MaxRoundedClips − 1: push the rotation by 4k degrees about (118, 78), then the rounded clip (20 + 8k, 14 +
    ///   6k, 180 − 10k, 120 − 12k) of radius 30 + 4k. Push the cut-out (88, 48, 60, 60) of radius 30. Fill (0, 0, 236, 156) with
    ///   ink; pop as many times as pushed. Read every pixel.
    ///
    /// Expected:
    /// - Ink times the product of the clips' coverages and one less the cut-out's (inside the last rotation), over the clear color,
    ///   each channel within 1; one layer.
    /// </remarks>
    [Fact]
    public void ClipOut_PastTheLimit_IsALayer() =>
        ui.Invoke(() =>
        {
            const int Count = DisplayList.MaxRoundedClips;
            ShapeRenderTests.Compare(
                list =>
                {
                    for (int k = 0; k < Count; k++)
                    {
                        list.PushTransform(Matrix3x2.CreateRotation(4 * k * MathF.PI / 180, new Vector2(118, 78)));
                        list.PushClip(20 + (8 * k), 14 + (6 * k), 180 - (10 * k), 120 - (12 * k), new CornerRadii(30 + (4 * k)));
                    }

                    list.PushClipOut(88, 48, 60, 60, new CornerRadii(30));
                    list.FillRect(0, 0, 236, 156, Ink);
                    for (int k = 0; k < (2 * Count) + 1; k++)
                    {
                        list.Pop();
                    }
                },
                Window,
                p =>
                {
                    float coverage = 1;
                    Matrix3x2 transform = Matrix3x2.Identity;
                    Matrix3x2 back = Matrix3x2.Identity;
                    for (int k = 0; k < Count; k++)
                    {
                        transform = Matrix3x2.CreateRotation(4 * k * MathF.PI / 180, new Vector2(118, 78)) * transform;
                        Matrix3x2.Invert(transform, out back);
                        var rect = new Vector4(20 + (8 * k), 14 + (6 * k), 180 - (10 * k), 120 - (12 * k));
                        coverage *= ShapeReference.Coverage(Vector2.Transform(p, back), rect, new Vector4(30 + (4 * k)));
                    }

                    return ShapeReference.Premultiply(Ink) * coverage * Out(Vector2.Transform(p, back), new Vector4(88, 48, 60, 60), 30);
                },
                tolerance: 1,
                check: renderer => Assert.Equal(1, renderer.LayerCount)
            );
        });

    /// <summary>
    /// A cut-out that covers all that is drawn leaves nothing; one of width or height 0 cuts out nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - Case "covering": push the cut-out (0, 0, 236, 156) with no radius; fill (10, 10, 200, 120) with ink; pop.
    /// - Case "no width": the cut-out (50, 40, 0, 60) of radius 10. Case "no height": the cut-out (50, 40, 60, 0) of radius 10.
    /// - Read every pixel.
    ///
    /// Expected:
    /// - Covering: the clear color everywhere. No width and no height: ink inside the rectangle and the clear color outside it.
    ///   Each channel within 1.
    /// </remarks>
    /// <param name="case">The case.</param>
    [Theory]
    [InlineData("covering")]
    [InlineData("no width")]
    [InlineData("no height")]
    public void ClipOut_CoveringOrEmpty_CutsAllOrNothing(string @case) =>
        ui.Invoke(() =>
            ShapeRenderTests.Compare(
                list =>
                {
                    switch (@case)
                    {
                        case "covering":
                            list.PushClipOut(0, 0, 236, 156, default);
                            break;
                        case "no width":
                            list.PushClipOut(50, 40, 0, 60, new CornerRadii(10));
                            break;
                        default:
                            list.PushClipOut(50, 40, 60, 0, new CornerRadii(10));
                            break;
                    }

                    list.FillRect(10, 10, 200, 120, Ink);
                    list.Pop();
                },
                Window,
                p => @case != "covering" && Inside(p, new Vector4(10, 10, 200, 120)) ? ShapeReference.Premultiply(Ink) : Vector4.Zero,
                tolerance: 1
            )
        );

    /// <summary>
    /// Grayscale and ClearType glyphs under a cut-out are cut as every other command is, and the ClearType run stays ClearType.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP renderers with ClearType text rendering, the test font, an atlas, and a display list each.
    ///
    /// Steps:
    /// - Three frames of paper (0, 0, 220, 120): without text; with "H日" in grayscale at (10.25, 50) and the same in ClearType at
    ///   (10.25, 100), both 40 px in ink; and with the same text inside the cut-out (30, 20, 70, 90) of radius 30. Read every pixel
    ///   of (0, 0, 220, 120).
    ///
    /// Expected:
    /// - Each pixel of the cut frame is the frame with the text times one less the cut-out's coverage, plus the frame without it
    ///   times the coverage; each channel within 1. The cut frame has a ClearType run.
    /// </remarks>
    [Fact]
    public void ClipOut_GlyphsOfEachKind_AreCut()
    {
        var cut = new Vector4(30, 20, 70, 90);
        Color[] plain = TextFrame(text: false, cut: null);
        Color[] text = TextFrame(text: true, cut: null);
        Color[] clipped = TextFrame(text: true, cut: cut);
        for (int y = 0; y < 120; y++)
        {
            for (int x = 0; x < 220; x++)
            {
                float kept = Out(new Vector2(x + 0.5f, y + 0.5f), cut, 30);
                AssertNear(Lerp(plain[(y * 220) + x], text[(y * 220) + x], kept), clipped[(y * 220) + x], x, y);
            }
        }
    }

    /// <summary>
    /// A point hits a rounded region in a turned cut-out at 125 % where the same shape, drawn in the same transform and cut-out,
    /// covers half a pixel or more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.25.
    ///
    /// Steps:
    /// - Push a rotation by 20 degrees about (90, 60) and the cut-out (70, 40, 50, 40) of radius 16; fill (40, 20, 110, 80) with
    ///   corners of radius 20 in ink and write the same rectangle as the region of a node; pop both. Draw, read every pixel, and take
    ///   each pixel's coverage from its blue channel between the clear color and ink. Test each pixel by its integer coordinates.
    ///
    /// Expected:
    /// - Where the coverage is 0.53 or more the pixel hits the node, and where it is 0.47 or less it misses. Pixels where both the
    ///   shape's and the cut-out's edges pass are skipped. Hits, misses inside the cut-out, and at least 50 edge pixels are checked.
    /// </remarks>
    [Fact]
    public void HitRegion_InATurnedCutOut_HitsWhereTheShapeCoversHalf() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("cut-out hits", 240, 160);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            const float Scale = 1.25f;
            Matrix3x2 turn = Matrix3x2.CreateRotation(MathF.PI / 9, new Vector2(90, 60));
            var cut = new Vector4(70, 40, 50, 40);
            var shape = new Vector4(40, 20, 110, 80);
            var list = new DisplayList();
            list.Reset(Scale);
            list.PushTransform(turn);
            list.PushClipOut(cut.X, cut.Y, cut.Z, cut.W, new CornerRadii(16));
            list.FillRect(shape.X, shape.Y, shape.Z, shape.W, new Paint(Ink), new CornerRadii(20));
            list.HitRegion(Node, shape.X, shape.Y, shape.Z, shape.W, new CornerRadii(20));
            list.Pop();
            list.Pop();
            renderer.Draw(list, Clear);

            Assert.True(Matrix3x2.Invert(turn, out Matrix3x2 back));
            Color[] pixels = Capture(renderer, width, height);
            int edges = 0;
            int hits = 0;
            int holes = 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Vector2 local = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f) / Scale, back);
                    float shapeCoverage = ShapeReference.Coverage(local * Scale, shape * Scale, new Vector4(20 * Scale));
                    float cutCoverage = ShapeReference.Coverage(local * Scale, cut * Scale, new Vector4(16 * Scale));
                    if (shapeCoverage is > 0 and < 1 && cutCoverage is > 0 and < 1)
                    {
                        continue;
                    }

                    float coverage = (pixels[(y * width) + x].B - Clear.B) / (float)(Ink.B - Clear.B);
                    if (coverage is > 0.47f and < 0.53f)
                    {
                        continue;
                    }

                    bool hit = list.HitTest(x, y) == Node;
                    Assert.True(hit == coverage >= 0.53f, $"pixel ({x}, {y}): coverage {coverage}, hit {hit}");
                    edges += coverage is > 0.02f and < 0.98f ? 1 : 0;
                    hits += hit ? 1 : 0;
                    holes += !hit && shapeCoverage == 1 && cutCoverage == 1 ? 1 : 0;
                }
            }

            renderer.Present();
            Assert.True(edges >= 50 && hits > 0 && holes > 0, $"{edges} edge pixels, {hits} hits, {holes} misses in the cut-out");
        });

    /// <summary>
    /// A shape drawn alone outside every state between two states, as an avatar's badge between avatars that cut a circle out, is
    /// drawn in the states' draw with the same pixels; two shapes outside states keep their own draw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - For three avatars at x = 10, 80, and 150, y = 40: push the cut-out (x + 21, y + 21, 12, 12) of radius 6; fill (x, y, 32, 32)
    ///   of radius 16 with ink; pop; fill the badge (x + 22, y + 22, 10, 10) of radius 5 with paper, and, when `twice`, the same
    ///   badge again. Read every pixel and the draws.
    ///
    /// Expected:
    /// - Each avatar is ink times one less the cut-out's coverage, with the badge (or the badge twice) over it, over the clear color,
    ///   each channel within 1. One badge: 2 draws (the first two badges join the states' draw; the last, after which no state comes,
    ///   keeps its own). Two badges: 6 draws, a state's and the badges' for each avatar.
    /// </remarks>
    /// <param name="twice">Whether each badge is drawn twice.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shape_BetweenStates_JoinsTheirDrawWithTheSamePixels(bool twice) =>
        ui.Invoke(() =>
            ShapeRenderTests.Compare(
                list =>
                {
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 10 + (70 * k);
                        list.PushClipOut(x + 21, 61, 12, 12, new CornerRadii(6));
                        list.FillRect(x, 40, 32, 32, new Paint(Ink), new CornerRadii(16));
                        list.Pop();
                        list.FillRect(x + 22, 62, 10, 10, new Paint(Paper), new CornerRadii(5));
                        if (twice)
                        {
                            list.FillRect(x + 22, 62, 10, 10, new Paint(Paper), new CornerRadii(5));
                        }
                    }
                },
                Window,
                p =>
                {
                    Vector4 color = Vector4.Zero;
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 10 + (70 * k);
                        Vector4 avatar =
                            ShapeReference.Premultiply(Ink)
                            * ShapeReference.Coverage(p, new Vector4(x, 40, 32, 32), new Vector4(16))
                            * Out(p, new Vector4(x + 21, 61, 12, 12), 6);
                        Vector4 badge =
                            ShapeReference.Premultiply(Paper) * ShapeReference.Coverage(p, new Vector4(x + 22, 62, 10, 10), new Vector4(5));
                        color += Over(badge, twice ? Over(badge, avatar) : avatar);
                    }

                    return color;
                },
                tolerance: 1,
                check: renderer => Assert.Equal(twice ? 6 : 2, renderer.LastDrawCount)
            )
        );

    /// <summary>
    /// A shape drawn alone outside every state before a state's draw of another pixel shader, as an avatar's badge before an image
    /// avatar, is drawn as a state's with the same pixels.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer and a display list at scale 1.
    ///
    /// Steps:
    /// - For three avatars at x = 10, 80, and 150, y = 40: push the cut-out (x + 21, y + 21, 12, 12) of radius 6; push opacity 0.5;
    ///   fill (x, y, 32, 32) of radius 16 with ink; pop twice; fill the badge (x + 22, y + 22, 10, 10) of radius 5 with paper. Read
    ///   every pixel and the draws.
    ///
    /// Expected:
    /// - Each avatar is ink times 0.5 times one less the cut-out's coverage, with the badge over it, over the clear color, each
    ///   channel within 1. 6 draws: the faded avatar's and the badge's for each avatar, as the pixel shaders differ.
    /// </remarks>
    [Fact]
    public void Shape_BeforeAnotherShadersStateDraw_KeepsItsPixels() =>
        ui.Invoke(() =>
            ShapeRenderTests.Compare(
                list =>
                {
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 10 + (70 * k);
                        list.PushClipOut(x + 21, 61, 12, 12, new CornerRadii(6));
                        list.PushOpacity(0.5f);
                        list.FillRect(x, 40, 32, 32, new Paint(Ink), new CornerRadii(16));
                        list.Pop();
                        list.Pop();
                        list.FillRect(x + 22, 62, 10, 10, new Paint(Paper), new CornerRadii(5));
                    }
                },
                Window,
                p =>
                {
                    Vector4 color = Vector4.Zero;
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 10 + (70 * k);
                        Vector4 avatar =
                            ShapeReference.Premultiply(Ink)
                            * 0.5f
                            * ShapeReference.Coverage(p, new Vector4(x, 40, 32, 32), new Vector4(16))
                            * Out(p, new Vector4(x + 21, 61, 12, 12), 6);
                        Vector4 badge =
                            ShapeReference.Premultiply(Paper) * ShapeReference.Coverage(p, new Vector4(x + 22, 62, 10, 10), new Vector4(5));
                        color += Over(badge, avatar);
                    }

                    return color;
                },
                tolerance: 1,
                check: renderer => Assert.Equal((6, 0), (renderer.LastDrawCount, renderer.LayerCount))
            )
        );

    /// <summary>
    /// A shape or a shadow drawn alone outside every state, before the draw of a state of each kind (a shape's, a solid rectangle's,
    /// a faded shape's, an image's, a ClearType run's, a grayscale run's, a curve's, a shadow's), is drawn in that state's draw with
    /// the pixels it has outside states.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen WARP renderer with ClearType text rendering, the test font, an atlas, a texture cache with a 32 x 32 image of
    ///   four colors, and a display list at scale 1.
    ///
    /// Steps:
    /// - Two frames of three avatars at x = 10, 80, and 150, y = 40.
    /// - Each avatar pushes the cut-out (x + 21, 61, 12, 12) of radius 6 and draws, by `next`:
    ///   - "shape": a filled circle (x, 40, 32, 32) of radius 16;
    ///   - "rect": the solid rectangle (x, 40, 32, 32);
    ///   - "faded": the circle in opacity 0.5;
    ///   - "image": the image at (x, 40, 32, 32);
    ///   - "cleartype" and "gray": "AB", 20 px, at (x + 4, 64), in ClearType or grayscale;
    ///   - "curve": the ellipse at (x + 16, 56) of radii 16;
    ///   - "shadow": the circle's shadow (offset (0, 2), blur 4).
    /// - After the pop comes the badge (x + 22, 62, 10, 10) of radius 5, by `lone`: the filled circle ("shape") or its shadow
    ///   (offset (0, 1), blur 3) alone ("shadow").
    /// - The first frame draws a paper square (230, 110, 1, 1) after each badge, so that no badge is the last draw before a state's.
    ///   The second draws the three squares last.
    /// - Read every pixel of (0, 0, 240, 120) and the shapes taken into a state's draw.
    ///
    /// Expected:
    /// - Each pixel of the two frames is the same, each channel within 1.
    /// - The first frame takes no shape in; the second takes in the first two badges (the last is followed by no state).
    /// </remarks>
    /// <param name="lone">The badge drawn alone outside the states: "shape" or "shadow".</param>
    /// <param name="next">The kind of the state's draw after the badge.</param>
    [Theory]
    [InlineData("shape", "shape")]
    [InlineData("shape", "rect")]
    [InlineData("shape", "faded")]
    [InlineData("shape", "image")]
    [InlineData("shape", "cleartype")]
    [InlineData("shape", "gray")]
    [InlineData("shape", "curve")]
    [InlineData("shape", "shadow")]
    [InlineData("shadow", "shape")]
    [InlineData("shadow", "rect")]
    [InlineData("shadow", "faded")]
    [InlineData("shadow", "image")]
    [InlineData("shadow", "cleartype")]
    [InlineData("shadow", "gray")]
    [InlineData("shadow", "curve")]
    [InlineData("shadow", "shadow")]
    public void Lone_BeforeEachKindOfStateDraw_KeepsItsPixels(string lone, string next) =>
        ui.Invoke(() =>
        {
            using D3D11Renderer renderer = D3D11Renderer.CreateOffscreen(240, 120);
            renderer.TextRendering = new TextRenderingParameters(
                GlyphCoverage.Rgb,
                false,
                Gamma: 1.8f,
                GrayscaleContrast: 1.0f,
                ClearTypeContrast: 0.5f
            );
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var cache = new TextureCache();
            ImageHandle image = cache.Add(32, 32, Quadrants());
            ShapedGlyph[] initials = shaper.Shape(font, "AB", Japanese).ToArray();

            (Color[] Pixels, int Joins) Frame(bool apart)
            {
                atlas.BeginFrame();
                var list = new DisplayList();
                for (int k = 0; k < 3; k++)
                {
                    float x = 10 + (70 * k);
                    list.PushClipOut(x + 21, 61, 12, 12, new CornerRadii(6));
                    switch (next)
                    {
                        case "rect":
                            list.FillRect(x, 40, 32, 32, Ink);
                            break;
                        case "faded":
                            list.PushOpacity(0.5f);
                            list.FillRect(x, 40, 32, 32, new Paint(Ink), new CornerRadii(16));
                            list.Pop();
                            break;
                        case "image":
                            list.DrawImage(x, 40, 32, 32, image, new Vector4(0, 0, 32, 32));
                            break;
                        case "cleartype":
                            _ = list.DrawText(initials, font, 20, atlas, x + 4, 64, Ink, GlyphCoverage.Rgb);
                            break;
                        case "gray":
                            _ = list.DrawText(initials, font, 20, atlas, x + 4, 64, Ink, GlyphCoverage.Gray);
                            break;
                        case "curve":
                            list.FillEllipse(x + 16, 56, 16, 16, new Paint(Ink));
                            break;
                        case "shadow":
                            list.DrawShadow(x, 40, 32, 32, new CornerRadii(16), new BoxShadow(Ink, new Vector2(0, 2), 4));
                            break;
                        default:
                            list.FillRect(x, 40, 32, 32, new Paint(Ink), new CornerRadii(16));
                            break;
                    }

                    list.Pop();
                    if (lone == "shadow")
                    {
                        list.DrawShadow(x + 22, 62, 10, 10, new CornerRadii(5), new BoxShadow(HalfRed, new Vector2(0, 1), 3));
                    }
                    else
                    {
                        list.FillRect(x + 22, 62, 10, 10, new Paint(Paper), new CornerRadii(5));
                    }

                    if (apart)
                    {
                        list.FillRect(230, 110, 1, 1, Paper);
                    }
                }

                for (int k = 0; !apart && k < 3; k++)
                {
                    list.FillRect(230, 110, 1, 1, Paper);
                }

                list.ResolveGlyphs(atlas);
                renderer.Draw([list], Clear, atlas, cache);
                return (renderer.CaptureFrame(), renderer.LastJoinCount);
            }

            (Color[] apartPixels, int apartJoins) = Frame(apart: true);
            (Color[] joinedPixels, int joins) = Frame(apart: false);
            Assert.Equal((0, 2), (apartJoins, joins));
            for (int y = 0; y < 120; y++)
            {
                for (int x = 0; x < 240; x++)
                {
                    AssertNear(apartPixels[(y * 240) + x], joinedPixels[(y * 240) + x], x, y);
                }
            }
        });

    /// <summary>
    /// A frame of avatars that cut circles out, with badges joined to the states' draw, text under a cut-out, and a cut-out past the
    /// limit in a layer allocates nothing once its textures and streams are made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A WARP renderer, the test font, an atlas, and a display list.
    ///
    /// Steps:
    /// - 20 frames to warm up, then 100 frames: reset; 30 avatars, each a circle and initials in a cut-out with a badge after it; two
    ///   rounded clips and a cut-out in them; resolve, draw, and present. Measure the bytes allocated on this thread.
    ///
    /// Expected:
    /// - 0 bytes; the list did not grow; the layer textures made in the warm-up are the ones used, none added.
    /// </remarks>
    [Fact]
    public void SteadyState_CutOuts_AllocateNothing() =>
        ui.Invoke(() =>
        {
            using var window = new Win32Window("steady cut-outs", 300, 200);
            (int width, int height) = window.ClientSize;
            using var renderer = D3D11Renderer.Create(window.Handle, width, height, useWarp: true);
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            ShapedGlyph[] initials = shaper.Shape(font, "AB", Japanese).ToArray();
            void Frame(int frame)
            {
                atlas.BeginFrame();
                list.Reset();
                for (int k = 0; k < 30; k++)
                {
                    float x = ((k * 37) + (frame * 3)) % 260;
                    float y = 10 + ((k * 11) % 120);
                    list.PushClipOut(x + 21, y + 21, 12, 12, new CornerRadii(6));
                    list.FillRect(x, y, 32, 32, new Paint(Ink), new CornerRadii(16));
                    _ = list.DrawText(initials, font, 12, atlas, x + 8, y + 20, Paper);
                    list.Pop();
                    list.FillRect(x + 22, y + 22, 10, 10, new Paint(Paper), new CornerRadii(5));
                }

                list.PushClip(150, 120, 120, 70, new CornerRadii(20));
                list.PushTransform(Matrix3x2.CreateRotation(0.1f, new Vector2(200, 150)));
                list.PushClip(160, 125, 100, 60, new CornerRadii(16));
                list.PushClipOut(190, 135, 40, 40, new CornerRadii(20));
                list.FillRect(140, 110, 150, 90, HalfRed);
                list.Pop();
                list.Pop();
                list.Pop();
                list.Pop();
                list.ResolveGlyphs(atlas);
                renderer.Draw(list, Clear, atlas);
                renderer.Present();
            }

            for (int i = 0; i < 20; i++)
            {
                Frame(i);
            }

            int growth = list.GrowthCount;
            (int layers, long bytes) = (renderer.LayerCount, renderer.LayerBytes);
            PerformanceAssert.DoesNotAllocate(100, i => Frame(i + 1_000));
            Assert.Equal(growth, list.GrowthCount);
            Assert.NotEqual(0, layers);
            Assert.Equal((layers, bytes), (renderer.LayerCount, renderer.LayerBytes));
        });

    private static bool Inside(Vector2 p, Vector4 rect) => p.X >= rect.X && p.X < rect.X + rect.Z && p.Y >= rect.Y && p.Y < rect.Y + rect.W;

    // What a cut-out leaves at the point: one less the coverage of its rounded rectangle, with one radius.
    private static float Out(Vector2 p, Vector4 rect, float radius) => 1 - ShapeReference.Coverage(p, rect, new Vector4(radius));

    private static Vector4 Over(Vector4 top, Vector4 bottom) => top + (bottom * (1 - top.W));

    private static Color Lerp(Color without, Color with, float coverage) =>
        new(
            (byte)MathF.Round(without.R + ((with.R - without.R) * coverage)),
            (byte)MathF.Round(without.G + ((with.G - without.G) * coverage)),
            (byte)MathF.Round(without.B + ((with.B - without.B) * coverage)),
            255
        );

    // A 32 x 32 opaque image of four colors, one in each quarter, as BGRA bytes.
    private static byte[] Quadrants()
    {
        Color[] colors = [Color.FromRgb(0xC03030), Color.FromRgb(0x30A040), Color.FromRgb(0x3050C0), Color.FromRgb(0xE0C020)];
        byte[] pixels = new byte[32 * 32 * 4];
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                Color color = colors[(x / 16) + (2 * (y / 16))];
                int i = ((y * 32) + x) * 4;
                pixels[i] = color.B;
                pixels[i + 1] = color.G;
                pixels[i + 2] = color.R;
                pixels[i + 3] = 255;
            }
        }

        return pixels;
    }

    private static void AssertNear(Color expected, Color actual, int x, int y)
    {
        bool near = Math.Abs(expected.R - actual.R) <= 1 && Math.Abs(expected.G - actual.G) <= 1 && Math.Abs(expected.B - actual.B) <= 1;
        Assert.True(near, $"pixel ({x}, {y}): expected {expected}, got {actual}");
    }

    // The frame of ClipOut_GlyphsOfEachKind_AreCut: paper, with the text or not, inside the cut-out when there is one.
    private Color[] TextFrame(bool text, Vector4? cut)
    {
        Color[] pixels = [];
        ui.Invoke(() =>
        {
            using var window = new Win32Window("cut text", 400, 300);
            using var renderer = D3D11Renderer.Create(window.Handle, window.ClientSize.Width, window.ClientSize.Height, useWarp: true);
            renderer.TextRendering = new TextRenderingParameters(
                GlyphCoverage.Rgb,
                false,
                Gamma: 1.8f,
                GrayscaleContrast: 1.0f,
                ClearTypeContrast: 0.5f
            );
            using var font = new Font(FontBytes);
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            var atlas = new GlyphAtlas(rasterizer);
            var list = new DisplayList();
            list.FillRect(0, 0, 220, 120, Paper);
            if (text)
            {
                if (cut is { } edges)
                {
                    list.PushClipOut(edges.X, edges.Y, edges.Z, edges.W, new CornerRadii(30));
                }

                _ = list.DrawText(shaper.Shape(font, "H日", Japanese), font, 40, atlas, 10.25f, 50, Ink);
                _ = list.DrawText(shaper.Shape(font, "H日", Japanese), font, 40, atlas, 10.25f, 100, Ink, GlyphCoverage.Rgb);
                if (cut is not null)
                {
                    list.Pop();
                }
            }

            list.ResolveGlyphs(atlas);
            Assert.Equal(text, HasClearType(list));
            renderer.Draw(list, Clear, atlas);
            pixels = Capture(renderer, 220, 120);
            renderer.Present();
        });
        return pixels;
    }

    private static bool HasClearType(DisplayList list)
    {
        bool clearType = false;
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    _ = reader.ReadFillRect();
                    break;
                case CommandTag.GlyphRun:
                    clearType |= reader.ReadGlyphRun().Coverage == GlyphCoverage.Rgb;
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                default:
                    reader.ReadPop();
                    break;
            }
        }

        return clearType;
    }

    private static Color[] Capture(D3D11Renderer renderer, int width, int height)
    {
        ID3D11Texture2D* capture = renderer.CaptureBackBuffer();
        try
        {
            return renderer.ReadCapturedPixels(capture, width, height);
        }
        finally
        {
            _ = capture->Release();
        }
    }
}
