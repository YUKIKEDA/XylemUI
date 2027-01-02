using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Core.Tests;

/// <summary>
/// Which paths are painted once into the glyph atlas, which are drawn by the shaders, and what is remembered of them (row R5, design §5.0,
/// "Small paths painted once").
/// </summary>
public sealed class PathImagesTests
{
    private const int GoldenWidth = 300;
    private const int GoldenHeight = 130;
    private const string Star = "M12 1L16 14L5 6H19L8 14Z";
    private static readonly Color Black = Color.FromRgb(0);
    private static readonly Color Red = Color.FromRgb(0xFF0000);

    /// <summary>
    /// A small path that does not change is painted once: another color, another place by whole pixels, and a second one of the same shape
    /// use the same image, and a frame of them allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A star of 14 x 13 pixels; the shaders are ready.
    ///
    /// Steps:
    /// - Prepare it black; red; moved by (30, 7); twice in one list at two places. Prepare the last list 100 times more.
    ///
    /// Expected:
    /// - It is an image each time, in the same place of the atlas, and was painted once. The 100 frames allocate 0 bytes.
    /// </remarks>
    [Fact]
    public void Prepare_OfAStillPath_PaintsItOnce()
    {
        using var scene = new Scene();
        PathGeometry star = PathGeometry.Parse(Star);

        uint image = scene.Frame(list => list.FillPath(star, Black)).ImageOrigin;
        PathRecord red = scene.Frame(list => list.FillPath(star, Red));
        PathRecord moved = scene.Frame(list => At(list, star, 30, 7));
        PathRecord second = scene.Frame(list =>
        {
            At(list, star, 30, 7);
            At(list, star, 60, 9);
        });

        Assert.All([red, moved, second], record => Assert.Equal((PathForm.Image, image), (record.Form, record.ImageOrigin)));
        Assert.Equal(moved.PlaceLeft + 30, second.PlaceLeft);
        Assert.Equal(1, scene.Images.PaintCount);
        PerformanceAssert.DoesNotAllocate(100, _ => scene.Prepare());
        Assert.Equal(1, scene.Images.PaintCount);
    }

    /// <summary>
    /// A path that moves by parts of a pixel, or whose points change, is drawn by the shaders from its second frame, and painted when it
    /// stops.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A star; the shaders are ready.
    ///
    /// Steps:
    /// - Prepare it at 0, 0.3, 0.6, 0.9 pixels, and twice more at 0.9.
    ///
    /// Expected:
    /// - The forms are Image, Cells, Cells, Cells, Image, Image, and it was painted twice.
    /// </remarks>
    [Fact]
    public void Prepare_OfAMovingPath_LeavesItToTheShaders()
    {
        using var scene = new Scene();
        PathGeometry star = PathGeometry.Parse(Star);
        var forms = new List<PathForm>();
        foreach (float x in (float[])[0, 0.3f, 0.6f, 0.9f, 0.9f, 0.9f])
        {
            forms.Add(scene.Frame(list => At(list, star, x, 0)).Form);
        }

        Assert.Equal([PathForm.Image, PathForm.Cells, PathForm.Cells, PathForm.Cells, PathForm.Image, PathForm.Image], forms);
        Assert.Equal(2, scene.Images.PaintCount);
    }

    /// <summary>
    /// What changes a path's pixels makes another image: the scale, the stroke's width, the fill rule, the edges without smoothing, and the
    /// points of a path built again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A triangle built into a path that may be built again; the shaders are ready.
    ///
    /// Steps:
    /// - Prepare in one list the triangle filled; at twice the size; stroked by 1 and by 2; and with aliased edges. Build other points into
    ///   the same path, and prepare the list once more after a frame without it.
    ///
    /// Expected:
    /// - 5 images are painted, and then 5 more.
    /// </remarks>
    [Fact]
    public void Prepare_OfOtherPixels_PaintsAnotherImage()
    {
        using var scene = new Scene();
        var path = new PathGeometry();
        new PathBuilder().MoveTo(1, 1).LineTo(12, 4).LineTo(3, 11).Close().BuildInto(path);
        void Write(DisplayList list)
        {
            list.FillPath(path, Black);
            list.PushTransform(Matrix3x2.CreateScale(2));
            list.FillPath(path, Black);
            list.Pop();
            list.DrawPath(path, new Stroke(Black, 1));
            list.DrawPath(path, new Stroke(Black, 2));
            list.FillPath(path, Black, new Rect(0, 0, 20, 20), isAliased: true);
        }

        _ = scene.Frame(Write);
        Assert.Equal(5, scene.Images.PaintCount);

        new PathBuilder().MoveTo(0, 0).LineTo(9, 3).LineTo(2, 8).Close().BuildInto(path);
        scene.Skip(2);
        _ = scene.Frame(Write);
        Assert.Equal(10, scene.Images.PaintCount);
    }

    /// <summary>
    /// A frame paints up to a limit, and the shaders draw what is left until the next frames paint it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 40 rectangles with a slanted side, each of 60 x 40 pixels and of other points; the shaders are ready.
    ///
    /// Steps:
    /// - Prepare them all in each of 6 frames.
    ///
    /// Expected:
    /// - The first frame paints some, and not all; each frame has at least as many images as the one before; the last has 40.
    /// </remarks>
    [Fact]
    public void Prepare_OfManyNewPaths_SpreadsThePainting()
    {
        using var scene = new Scene();
        PathGeometry[] paths = [.. Enumerable.Range(0, 40).Select(i => PathGeometry.Parse($"M0 0H60V40H{(i * 0.5f) + 1}Z"))];
        int before = 0;
        for (int frame = 0; frame < 6; frame++)
        {
            _ = scene.Frame(list =>
            {
                foreach (PathGeometry path in paths)
                {
                    list.FillPath(path, Black);
                }
            });

            int images = 0;
            foreach (ref readonly PathRecord record in scene.List.Paths)
            {
                images += record.Form == PathForm.Image ? 1 : 0;
            }

            Assert.True(images >= before && images > 0 && (frame > 0 || images < 40), $"Frame {frame}: {images} images after {before}.");
            before = images;
        }

        Assert.Equal(40, before);
    }

    /// <summary>
    /// A path larger than a plot of the atlas is drawn by the shaders, and painted for its draw until they are ready.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A triangle of 255 x 20 pixels, one more than a plot holds, and one of 254 x 20.
    ///
    /// Steps:
    /// - Prepare each with the shaders ready, and not ready.
    ///
    /// Expected:
    /// - The smaller one is an image both times. The larger one is Cells, and Painted before the shaders are ready.
    /// </remarks>
    [Fact]
    public void Prepare_OfALargePath_PaintsNoImage()
    {
        PathGeometry fits = PathGeometry.Parse("M0 0H254V20Z");
        PathGeometry large = PathGeometry.Parse("M0 0H255V20Z");
        foreach (bool isReady in (bool[])[true, false])
        {
            using var scene = new Scene { IsReady = isReady };
            Assert.Equal(PathForm.Image, scene.Frame(list => list.FillPath(fits, Black)).Form);
            Assert.Equal(isReady ? PathForm.Cells : PathForm.Painted, scene.Frame(list => list.FillPath(large, Black)).Form);
        }
    }

    /// <summary>
    /// While its shaders are not ready, a large path is painted with its curves cut more coarsely (owner decision on #2560), and looks as
    /// the golden does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Waves of thickness 1.5, 3, and 6, each 280 long, and an ellipse of 270 x 50, at parts of a pixel. The shaders are not ready.
    ///
    /// Steps:
    /// - Paint each into one picture of 300 x 130, as a draw does while it waits. Paint the ellipse as its shaders would draw it, too.
    ///
    /// Expected:
    /// - The picture is that of Goldens' "PathsBeforeTheShaders.png", to 1 of 255. The ellipse's edge differs from that of the shaders by
    ///   more than 2 of 255, and by no more than the 8 that 1/32 of a pixel is, and 1 of rounding.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task Paint_BeforeTheShadersAreReady_CutsCurvesCoarsely()
    {
        using var scene = new Scene { IsReady = false };
        var waves = new WaveShapes();
        _ = scene.Frame(list =>
        {
            foreach ((float thickness, float top) in (ReadOnlySpan<(float, float)>)[(1.5f, 10.3f), (3, 25.6f), (6, 45.1f)])
            {
                list.PushTransform(Matrix3x2.CreateTranslation(10.3f, top));
                list.DrawPath(waves.Get(thickness, 0, 280), new Stroke(Black, thickness));
                list.Pop();
            }

            list.FillPath(new PathBuilder().ArcAround(150.2f, 95.7f, 135, 25, 0, 360).Close().Build(), Black);
        });
        var picture = new Color[GoldenWidth * GoldenHeight];
        Array.Fill(picture, Color.FromRgb(0xFFFFFF));
        for (int i = 0; i < scene.List.Paths.Length; i++)
        {
            Assert.Equal(PathForm.Painted, scene.List.Paths[i].Form);
            byte[] shares = Paint(i, isExact: false);
            for (int k = 0; k < shares.Length; k++)
            {
                byte left = (byte)Math.Max(0, picture[k].R - shares[k]);
                picture[k] = new Color(left, left, left);
            }
        }

        int largest = Paint(3, isExact: false).Zip(Paint(3, isExact: true), static (a, b) => Math.Abs(a - b)).Max();

        Assert.InRange(largest, 3, 9);
        await Goldens.MatchAsync("PathsBeforeTheShaders.png", picture, GoldenWidth, GoldenHeight, new GoldenTolerance(1));

        byte[] Paint(int path, bool isExact) =>
            scene.Images.Paint(scene.List, scene.List.Paths[path], new Vector4(0, 0, GoldenWidth, GoldenHeight), isExact).ToArray();
    }

    /// <summary>
    /// An image whose plot was emptied for others is painted again, and no other image is drawn in its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An atlas of one page with 4 plots of 32 pixels; a star.
    ///
    /// Steps:
    /// - Prepare the star. Prepare 4 other paths of 30 x 30 pixels one frame each, which take every plot, and the star again.
    ///
    /// Expected:
    /// - The atlas emptied a plot; the star is an image, painted twice.
    /// </remarks>
    [Fact]
    public void Prepare_AfterAnEviction_PaintsAgain()
    {
        using var scene = new Scene(new GlyphAtlas(new NoGlyphs(), pageSize: 64, plotSize: 32, maxPages: 1));
        PathGeometry star = PathGeometry.Parse(Star);
        _ = scene.Frame(list => list.FillPath(star, Black));
        for (int i = 0; i < 4; i++)
        {
            PathGeometry other = PathGeometry.Parse($"M0 0H30V30H{i + 1}Z");
            Assert.Equal(PathForm.Image, scene.Frame(list => list.FillPath(other, Black)).Form);
        }

        Assert.True(scene.Atlas.EvictionCount > 0);
        Assert.Equal(PathForm.Image, scene.Frame(list => list.FillPath(star, Black)).Form);
        Assert.Equal(6, scene.Images.PaintCount);
    }

    /// <summary>
    /// What nothing draws any more is forgotten: the forms of a path that moved after some hundred frames, and an image with its path after
    /// some thousand.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 50 paths the test holds only weakly.
    ///
    /// Steps:
    /// - Prepare them all. Prepare a star that moves by 0.01 pixels a frame for 600 frames. Go on with 1,400 frames of the star in its place,
    ///   and collect the garbage.
    ///
    /// Expected:
    /// - After the move, fewer than 400 forms are remembered; at the end one, and none of the 50 paths is alive.
    /// </remarks>
    [Fact]
    public void EndFrame_ForgetsWhatNothingDraws()
    {
        using var scene = new Scene();
        WeakReference[] paths = Paths(scene);
        PathGeometry star = PathGeometry.Parse(Star);
        for (int i = 0; i < 600; i++)
        {
            float x = i * 0.01f;
            _ = scene.Frame(list => At(list, star, x, 0));
        }

        Assert.True(scene.Images.Count < 400, $"{scene.Images.Count} forms are remembered.");
        for (int i = 0; i < 1400; i++)
        {
            _ = scene.Frame(list => list.FillPath(star, Black));
        }

        Assert.Equal(1, scene.Images.Count);
        GC.Collect();
        Assert.DoesNotContain(paths, path => path.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] Paths(Scene scene)
        {
            PathGeometry[] paths = [.. Enumerable.Range(0, 50).Select(i => PathGeometry.Parse($"M0 0H9V9H{i * 0.1f}Z"))];
            _ = scene.Frame(list =>
            {
                foreach (PathGeometry path in paths)
                {
                    list.FillPath(path, Black);
                }
            });
            return [.. paths.Select(path => new WeakReference(path))];
        }
    }

    private static void At(DisplayList list, PathGeometry path, float x, float y)
    {
        list.PushTransform(Matrix3x2.CreateTranslation(x, y));
        list.FillPath(path, Black);
        list.Pop();
    }

    // A window's list, atlas, and images: each frame writes the list again and prepares it.
    private sealed class Scene(GlyphAtlas? atlas = null) : IDisposable
    {
        public GlyphAtlas Atlas { get; } = atlas ?? new GlyphAtlas(new NoGlyphs());

        public PathImages Images { get; } = new();

        public DisplayList List { get; } = new();

        public bool IsReady { get; init; } = true;

        // Returns the last path.
        public PathRecord Frame(Action<DisplayList> write)
        {
            List.Reset(1);
            write(List);
            Prepare();
            return List.Paths[^1];
        }

        public void Prepare()
        {
            Atlas.BeginFrame();
            Images.Prepare(List, Atlas, IsReady);
            Images.EndFrame();
            Atlas.ClearDirtyRegions();
        }

        public void Skip(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                Images.EndFrame();
            }
        }

        public void Dispose() => Atlas.Dispose();
    }
}
