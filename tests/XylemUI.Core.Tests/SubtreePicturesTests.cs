using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The pictures of subtrees in a window's frame (row B5, design §13.1, "タブの一覧"): the slot a picture takes, the list it is drawn
// from, and the frames that draw one.
[Collection(UiThreadGroup.Name)]
public sealed class SubtreePicturesTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);
    private static readonly Color Red = Color.FromRgb(0xCC3333);

    /// <summary>
    /// A reserved image is alive with its size, queues no upload, and gives its slot to the next image once released.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty cache.
    ///
    /// Steps:
    /// - Reserve 30 x 20; read it; release it; reserve 10 x 10. Reserve 0 x 1 and 1 x 8193.
    ///
    /// Expected:
    /// - Alive, 30 x 20, no upload queued, no pixels; the slot queued as released once; the same slot with the next generation. The
    ///   last two throw.
    /// </remarks>
    [Fact]
    public void Reserve_TakesASlotWithNoPixels()
    {
        var cache = new TextureCache();
        ImageHandle first = cache.Reserve(30, 20);
        cache.GetSize(first, out int width, out int height);
        _ = cache.GetSlot(first.Index, out _, out _, out byte[]? pixels);

        Assert.Equal((true, 30, 20, 1), (cache.IsAlive(first), width, height, cache.Count));
        Assert.True(cache.PendingUploads.IsEmpty);
        Assert.Null(pixels);

        cache.Release(first);
        ImageHandle second = cache.Reserve(10, 10);

        Assert.Equal([first.Index], cache.Released.ToArray());
        Assert.Equal((first.Index, first.Generation + 1), (second.Index, second.Generation));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => cache.Reserve(0, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => cache.Reserve(1, TextureCache.MaxSide + 1));
    }

    /// <summary>
    /// A picture is the subtree's box from the image's top left at the picture's scale, though an ancestor hides it; the pointer
    /// still finds what the window shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root of 200 x 100 with a hidden-by-visibility parent that holds a red box of 50 x 20 at (30, 40), at scale 2.
    ///
    /// Steps:
    /// - Draw the box into an image at scale 0.5 in a frame; read the list and the hit at the box.
    ///
    /// Expected:
    /// - One command, a rectangle of 25 x 10 at (0, 0) in red, over the clear color; the box takes no hit.
    /// </remarks>
    [Fact]
    public void Capture_DrawsAHiddenSubtree_FromItsTopLeft() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle parent = Box(
                tree,
                root,
                Fixed(200, 100) with
                {
                    Padding = new EdgeInsets<LengthPercentage>(LengthPercentage.Px(30), LengthPercentage.Px(40), default, default),
                }
            );
            NodeHandle box = Box(tree, parent, Fixed(50, 20));
            tree.SetBackground(box, new Paint(Red));
            tree.SetVisibility(parent, Visibility.Hidden);
            var target = new CapturingTarget();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, new CountingScheduler(), Gray);
            ImageHandle image = tree.MainWindow.Images.Reserve(25, 10);
            tree.MainWindow.Pictures.Add(new Pictures(due: f => f.Capture(box, image, 0.5f)));

            frames.Resize(new Size(200, 100), 2);

            Assert.Equal([(image, Gray, 1, 0.5f)], target.Captures);
            Assert.Equal(new FillRectCommand(0, 0, 25, 10, Red), target.FirstRect);
        });

    /// <summary>
    /// The due pictures are asked for in every frame, the live ones in a frame that draws; a frame that drew a picture presents, and
    /// one in which nothing changed does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root with a box; a picture that is due in the first frame asked for alone.
    ///
    /// Steps:
    /// - Resize; run a frame with nothing changed; mark a picture due and run a frame; change the box's color and run a frame.
    ///
    /// Expected:
    /// - Presents 1, 1, 2, 3; live draws 1, 1, 2, 3; due asked 4 times.
    /// </remarks>
    [Fact]
    public void Frame_DrawsTheLivePictures_OnlyWhenItDraws() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle box = Box(tree, root, Fixed(50, 20));
            tree.SetBackground(box, new Paint(Gray));
            var target = new CapturingTarget();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, new CountingScheduler(), Gray);
            ImageHandle image = tree.MainWindow.Images.Reserve(50, 20);
            bool due = false;
            int asked = 0;
            int live = 0;
            tree.MainWindow.Pictures.Add(
                new Pictures(
                    due: f =>
                    {
                        asked++;
                        if (due)
                        {
                            f.Capture(box, image, 1);
                            due = false;
                        }
                    },
                    live: _ => live++
                )
            );
            var seen = new List<(int Presents, int Live)>();

            frames.Resize(new Size(200, 100), 1);
            seen.Add((target.Presents, live));
            frames.RunFrame();
            seen.Add((target.Presents, live));
            due = true;
            frames.RunFrame();
            seen.Add((target.Presents, live));
            tree.SetBackground(box, new Paint(Red));
            frames.RunFrame();
            seen.Add((target.Presents, live));

            Assert.Equal([(1, 1), (1, 1), (2, 2), (3, 3)], seen);
            Assert.Equal(4, asked);
        });

    /// <summary>
    /// A picture drawn again uses the shape of a dashed ellipse that it drew before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that draws an ellipse with dashes, in a picture.
    ///
    /// Steps:
    /// - Draw the picture in three frames.
    ///
    /// Expected:
    /// - The three lists hold the same object, and it was not written again.
    /// </remarks>
    [Fact]
    public void Capture_Again_KeepsTheShapesOfDashedCurves() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle box = Box(tree, root, Fixed(50, 20));
            var dashed = new Stroke(new Paint(Red), 2, Dash: new Dash(5, 3));
            tree.SetDraw(box, (context, _) => context.DrawEllipse(25, 10, 20, 8, dashed));
            var target = new CapturingTarget();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, new CountingScheduler(), Gray);
            ImageHandle image = tree.MainWindow.Images.Reserve(50, 20);
            tree.MainWindow.Pictures.Add(new Pictures(due: f => f.Capture(box, image, 1)));

            frames.Resize(new Size(200, 100), 1);
            frames.RunFrame();
            frames.RunFrame();

            Assert.Equal(3, target.Paths.Count);
            Assert.All(target.Paths, path => Assert.Equal(target.Paths[0], path));
        });

    /// <summary>
    /// Two pictures drawn in the same frames keep the shapes of both: the second does not let go what the first has drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes that draw ellipses with dashes, of different sizes, each in a picture.
    ///
    /// Steps:
    /// - Draw both pictures in each of three frames.
    ///
    /// Expected:
    /// - Two shapes are made in all: each picture holds the same object in every frame, and none was written again.
    /// </remarks>
    [Fact]
    public void Capture_OfTwoPictures_KeepsTheShapesOfBoth() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle first = Box(tree, root, Fixed(50, 20));
            NodeHandle second = Box(tree, root, Fixed(50, 20));
            var dashed = new Stroke(new Paint(Red), 2, Dash: new Dash(5, 3));
            tree.SetDraw(first, (context, _) => context.DrawEllipse(25, 10, 20, 8, dashed));
            tree.SetDraw(second, (context, _) => context.DrawEllipse(25, 10, 16, 6, dashed));
            var target = new CapturingTarget();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, new CountingScheduler(), Gray);
            ImageHandle firstImage = tree.MainWindow.Images.Reserve(50, 20);
            ImageHandle secondImage = tree.MainWindow.Images.Reserve(50, 20);
            tree.MainWindow.Pictures.Add(
                new Pictures(due: f =>
                {
                    f.Capture(first, firstImage, 1);
                    f.Capture(second, secondImage, 1);
                })
            );

            frames.Resize(new Size(200, 100), 1);
            frames.RunFrame();
            frames.RunFrame();

            Assert.Equal(6, target.Paths.Count);
            Assert.Equal(2, target.Paths.Distinct().Count());
        });

    /// <summary>
    /// A picture of a part inside a node cut to a shape for its size asks for the shape at the node's own size alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of 200 x 100 with a look when the pointer is over it, cut to a shape for its size; in it a box of 50 x 20, in a picture.
    ///
    /// Steps:
    /// - Draw two frames, each with the picture.
    ///
    /// Expected:
    /// - The shape is asked for once, at 200 x 100.
    /// </remarks>
    [Fact]
    public void Capture_InsideAShapeForTheSize_AsksForItAtTheNodesSize() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle parent = Box(tree, root, Fixed(200, 100));
            NodeHandle box = Box(tree, parent, Fixed(50, 20));
            var asked = new List<Size>();
            tree.SetHoveredStyle(parent, new PaintStyle { Background = Red });
            tree.SetClip(
                parent,
                (path, size) =>
                {
                    asked.Add(size);
                    _ = path.MoveTo(0, 0).LineTo(size.Width, 0).LineTo(0, size.Height).Close();
                },
                FillRule.NonZero
            );
            var target = new CapturingTarget();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, new CountingScheduler(), Gray);
            ImageHandle image = tree.MainWindow.Images.Reserve(50, 20);
            tree.MainWindow.Pictures.Add(new Pictures(due: f => f.Capture(box, image, 1)));

            frames.Resize(new Size(200, 100), 1);
            frames.RunFrame();

            Assert.Equal(2, target.Captures.Count);
            Assert.Equal([new Size(200, 100)], asked);
        });

    private sealed class Pictures(Action<WindowFrames> due, Action<WindowFrames>? live = null) : ISubtreePictures
    {
        public void DrawDue(WindowFrames frames) => due(frames);

        public void DrawLive(WindowFrames frames) => live?.Invoke(frames);

        public int Lost { get; private set; }

        public void PicturesLost() => Lost++;
    }

    private sealed class CapturingTarget : IRenderTarget
    {
        public int Presents { get; private set; }

        public List<(ImageHandle Image, Color Clear, int Commands, float Scale)> Captures { get; } = [];

        // The paths of the captures, each as it was written when it was captured.
        public List<(PathGeometry Path, int Version)> Paths { get; } = [];

        // The rectangle the last capture starts with, in pixels.
        public FillRectCommand FirstRect { get; private set; }

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) { }

        public void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images)
        {
            Captures.Add((image, clearColor, list.CommandCount, list.Scale));
            foreach (ref readonly PathRecord record in list.Paths)
            {
                Paths.Add((record.Path, record.Version));
            }

            DisplayListReader reader = list.GetReader();
            if (reader.TryNext(out CommandTag tag) && tag == CommandTag.FillRect)
            {
                FirstRect = reader.ReadFillRect();
            }
        }

        public PresentResult Present()
        {
            Presents++;
            return PresentResult.Shown;
        }
    }
}
