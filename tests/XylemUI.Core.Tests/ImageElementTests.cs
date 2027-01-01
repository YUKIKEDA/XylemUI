using System.Numerics;
using XylemUI.Testing;
using static XylemUI.Elements;
using static XylemUI.Tests.ImageDoubles;

namespace XylemUI.Tests;

// The image element (design §5.0.4, "API", "Size", "Display", "Screen readers", "Owner and lifetime"; row IM1, 1b-2), on a tree
// with no GPU and no loop: the decode runs where the element asks for it (ImageBlock with no SynchronizationContext), and a test
// decode stands in for the decoders. An image's bytes here are its width and its height; no bytes is an image that cannot be read.
[Collection(UiThreadGroup.Name)]
public sealed class ImageElementTests(UiThreadFixture ui)
{
    /// <summary>
    /// A box given no size takes the image's pixels as logical pixels; given its width, its height follows the image's ratio; given
    /// both, both; and a box whose image could not be read takes the error part's size, or 0 with none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 at scale 1 whose root lines its children up at the start; the test decode.
    ///
    /// Steps:
    /// - Mount, each in the root (which does not stretch them): an image of 40 x 20; the same with the width 80; the same with the width 30 and the height 30; an image
    ///   that cannot be read with an error part of 12 x 7; one with none.
    ///
    /// Expected:
    /// - The boxes are 40 x 20, 80 x 40, 30 x 30, 12 x 7, and 0 x 0; the window holds three images.
    /// </remarks>
    [Fact]
    public void Size_FollowsTheImage_OrTheErrorPart() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                Element[] made = new Element[5];
                scene.MountEach(() =>
                    [
                        made[0] = Image(Sized(40, 20)),
                        made[1] = Image(Sized(40, 20)).Width(80),
                        made[2] = Image(Sized(40, 20)).Width(30).Height(30),
                        made[3] = Image(Broken, new ImageOptions { Error = () => Box().Width(12).Height(7) }),
                        made[4] = Image(Broken),
                    ]
                );

                Assert.Equal(
                    [(40f, 20f), (80f, 40f), (30f, 30f), (12f, 7f), (0f, 0f)],
                    made.Select(e => (scene.Tree.GetRect(e.Node).Width, scene.Tree.GetRect(e.Node).Height))
                );
                Assert.Equal(3, scene.Tree.MainWindow.Images.Count);
            })
        );

    /// <summary>
    /// A box given no size that its container stretches takes the stretched side as a given side, and its other side follows the
    /// box's ratio (design §5.0.4, "Size"; IM1's Grill, Q12): in a column of a fixed width, in a column whose width the row it is in
    /// gives it, and in a row of a fixed height. CSS does the same: a stretched size is definite when the container's cross size is
    /// (CSS Flexbox §9.8) and the item's ratio takes its main size from it (§9.2.3 B). A row of no height does not give a
    /// definite stretch, nor does a column that wraps (§9.8 counts a single-line container only), so the image keeps its size
    /// there; a maximum bounds the stretched side before the ratio; an image its container does not stretch keeps its size; and a
    /// ratio written on the node in place of the image's gives the other side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows as above; images of 40 x 20 with no size of their own.
    ///
    /// Steps:
    /// - Mount, each in the first root: a column 30 wide of the image; a row 30 wide of a column with no least width of the image;
    ///   a row 10 high of the image. Each in the second: a row of no height of the image; a column 30
    ///   wide of the image with a maximum width of 20; a row 10 high aligning its items at the start, of the image; a column 30
    ///   wide of the image. Read the images' boxes. Write a ratio of 1 on the last image's node; run the frame; read its box. In a
    ///   third window, mount a column 30 wide of the image; make the column wrap; run the frame; read the image's box.
    ///
    /// Expected:
    /// - 30 x 15, 30 x 15, 20 x 10, 40 x 20, 20 x 10, 40 x 20, and 30 x 15. After the ratio of 1, 30 x 30. In the wrapping column,
    ///   40 x 20: a multi-line container's stretch is not definite (§9.8), so the column's width does not reach the ratio.
    /// </remarks>
    [Fact]
    public void Size_OfAStretchedBox_FollowsTheImagesRatio() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                Element[] made = new Element[3];
                scene.MountEach(() =>
                    [
                        Column(made[0] = Image(Sized(40, 20))).Width(30),
                        Row(Column(made[1] = Image(Sized(40, 20))).MinWidth(0)).Width(30),
                        Row(made[2] = Image(Sized(40, 20))).Height(10),
                    ]
                );

                // A second window, so that the root's row of seven is not wider than the window and shrinks none of them.
                using var other = new ImageScene();
                Element[] more = new Element[4];
                other.MountEach(() =>
                    [
                        Row(more[0] = Image(Sized(40, 20))),
                        Column((more[1] = Image(Sized(40, 20))).MaxWidth(20)).Width(30),
                        Row(more[2] = Image(Sized(40, 20))).Height(10).AlignItems(AlignItems.Start),
                        Column(more[3] = Image(Sized(40, 20))).Width(30),
                    ]
                );

                Assert.Equal(
                    [(30f, 15f), (30f, 15f), (20f, 10f), (40f, 20f), (20f, 10f), (40f, 20f), (30f, 15f)],
                    made.Select(e => (scene.Tree.GetRect(e.Node).Width, scene.Tree.GetRect(e.Node).Height))
                        .Concat(more.Select(e => (other.Tree.GetRect(e.Node).Width, other.Tree.GetRect(e.Node).Height)))
                );

                NodeHandle node = more[3].Node;
                other.Tree.SetStyle(node, other.Tree.WrittenStyleOf(node) with { AspectRatio = 1 });
                other.Frames.RunFrame();
                Assert.Equal((30f, 30f), (other.Tree.GetRect(node).Width, other.Tree.GetRect(node).Height));

                // A wrapping column 30 wide: its line is as wide as the image, so the stretch is not definite (§9.8, a multi-line
                // container) and the image keeps its size.
                using var wrapping = new ImageScene();
                Element column = default;
                Element wrapped = default;
                wrapping.MountEach(() => [column = Column(wrapped = Image(Sized(40, 20))).Width(30)]);
                LayoutStyle style = wrapping.Tree.WrittenStyleOf(column.Node);
                var flex = (LayoutAlgorithm.Flex)style.Algorithm;
                wrapping.Tree.SetStyle(column.Node, style with { Algorithm = flex with { Props = flex.Props with { Wrap = FlexWrap.Wrap } } });
                wrapping.Frames.RunFrame();
                Assert.Equal((40f, 20f), (wrapping.Tree.GetRect(wrapped.Node).Width, wrapping.Tree.GetRect(wrapped.Node).Height));
            })
        );

    /// <summary>
    /// A box given no size in a block takes the block's width, and its height follows the box's ratio (decided in Issue #2270's
    /// comments 8120361434 and 8283696513): narrower than the image it shrinks, wider it grows, as a stretched box in a flex column does and as
    /// Flutter's tight width does. Automatic side margins take nothing from that width, as CSS's automatic width fills the block
    /// first; a maximum width bounds it before the ratio; a width given as a fraction of the block is a given side. Chromium's
    /// <c>img</c> keeps its own width in a block (40 x 20) and Taffy's leaf gets no known width in its layout (30 x 20); the design
    /// takes neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows as above; images of 40 x 20 with no size of their own.
    ///
    /// Steps:
    /// - Mount, each in the first root: a block 30 wide of the image; a block 60 wide of the image; a column 60 wide of the image.
    ///   Each in the second: a block 60 wide of the image with automatic margins on its four sides; a block 30 wide of the image
    ///   with a maximum width of 20; a block 30 wide of the image half its width wide. Read the images' boxes.
    ///
    /// Expected:
    /// - 30 x 15, 60 x 30, 60 x 30 (the flex column gives the same), 60 x 30 at the block's left, 20 x 10, and 15 x 7.5.
    /// </remarks>
    [Fact]
    public void Size_InABlock_TakesTheBlocksWidth_AndTheRatiosHeight() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                Element[] made = new Element[3];
                scene.MountEach(() =>
                    [
                        Box(made[0] = Image(Sized(40, 20))).Width(30),
                        Box(made[1] = Image(Sized(40, 20))).Width(60),
                        Column(made[2] = Image(Sized(40, 20))).Width(60),
                    ]
                );

                using var other = new ImageScene();
                Element[] more = new Element[3];
                other.MountEach(() =>
                    [
                        Box(more[0] = Image(Sized(40, 20))).Width(60),
                        Box((more[1] = Image(Sized(40, 20))).MaxWidth(20)).Width(30),
                        Box((more[2] = Image(Sized(40, 20))).WidthFraction(0.5f)).Width(30),
                    ]
                );
                LayoutStyle style = other.Tree.WrittenStyleOf(more[0].Node);
                LengthPercentageAuto auto = LengthPercentageAuto.Auto;
                other.Tree.SetStyle(more[0].Node, style with { Margin = new EdgeInsets<LengthPercentageAuto>(auto, auto, auto, auto) });
                other.Frames.RunFrame();

                Assert.Equal(
                    [(30f, 15f), (60f, 30f), (60f, 30f), (60f, 30f), (20f, 10f), (15f, 7.5f)],
                    made.Select(e => (scene.Tree.GetRect(e.Node).Width, scene.Tree.GetRect(e.Node).Height))
                        .Concat(more.Select(e => (other.Tree.GetRect(e.Node).Width, other.Tree.GetRect(e.Node).Height)))
                );
                Assert.Equal(0f, other.Tree.GetRect(more[0].Node).X);
            })
        );

    /// <summary>
    /// The frame draws the image as its fit asks, inside the box less its padding: Contain centers the whole image, Cover draws the
    /// box with the part that covers it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window above; images of 40 x 20 in boxes of 60 x 60 with padding 5 (a content box of 50 x 50 at (5, 5) in the box).
    ///
    /// Steps:
    /// - Mount two such boxes in a row: Contain, then Cover. Read the frame's image commands.
    ///
    /// Expected:
    /// - Contain: (5, 17.5, 50, 25), its edges on the nearest pixels as a rectangle's (17.5 to 18, 42.5 to 43): (5, 18, 50, 25), the
    ///   whole image. Cover: (65, 5, 50, 50), the part (10, 0, 20, 20).
    /// </remarks>
    [Fact]
    public void Draw_FollowsTheFit_InTheContentBox() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                scene.Mount(() =>
                    Row(
                        Image(Sized(40, 20)).Width(60).Height(60).Padding(5),
                        Image(Sized(40, 20), new ImageOptions { Fit = ImageFit.Cover }).Width(60).Height(60).Padding(5)
                    )
                );

                List<ImageCommand> images = Images(scene.Frames.List);
                Assert.Equal(2, images.Count);
                Assert.Equal((5f, 18f, 50f, 25f, new Vector4(0, 0, 40, 20)), Of(images[0]));
                Assert.Equal((65f, 5f, 50f, 50f, new Vector4(10, 0, 20, 20)), Of(images[1]));
            })
        );

    /// <summary>
    /// A source that changes reads the new one and leaves the image shown to the window's cache; a source that changes to an equal
    /// one reads nothing; the element's scope disposed leaves its image to the cache too (design §5.0.4, "Cache": an element never
    /// releases an image itself).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window above; a signal of a source of 40 x 20; the test decode, counting its calls; the cache's default limits.
    ///
    /// Steps:
    /// - Mount an image of the signal's source. Set the signal to another source of 10 x 10; to an equal source of 10 x 10 (other
    ///   bytes, the same memory). Dispose the root scope.
    ///
    /// Expected:
    /// - Mounted: one decode, one image, the box 40 x 20. After the change: two decodes, two images (the first alive in the cache),
    ///   the box 10 x 10. After the equal source: still two decodes. After the dispose: still two images, both counted.
    /// </remarks>
    [Fact]
    public void Source_Changes_ReadTheNewImage() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                byte[] small = [10, 10];

                // Compared by reference, so that the equal source reaches the element, which compares the values itself.
                var source = new Signal<ImageSource>(Sized(40, 20), ReferenceEqualityComparer.Instance);
                Element image = default;
                scene.Mount(() => Row(image = Image(() => source.Get())));
                ImageHandle first = Shown(image);
                Assert.Equal((1, 1), (Decodes, scene.Tree.MainWindow.Images.Count));

                source.Set(ImageSource.FromBytes(small));
                scene.Frames.RunFrame();

                Assert.Equal((2, 2), (Decodes, scene.Tree.MainWindow.Images.Count));
                Assert.True(scene.Tree.MainWindow.Images.IsAlive(first));
                Assert.Equal((10f, 10f), (scene.Tree.GetRect(image.Node).Width, scene.Tree.GetRect(image.Node).Height));

                source.Set(ImageSource.FromBytes(small));
                Assert.Equal(2, Decodes);

                Scope.Dispose(scene.RootScope);
                Assert.Equal((2, 2), (scene.Tree.MainWindow.Images.Count, scene.Cache.CountedCount));
            })
        );

    /// <summary>
    /// While its decode runs on the thread pool, an image shows its loading part at the part's size; the result, posted to the UI
    /// thread, replaces it with the image. An element disposed while its decode ran shows nothing, and the result stays in the
    /// window's cache as an image no element shows (design §5.0.4, "Cache", "A decode nobody waits for").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window above; the test decode; a context that keeps what is posted to it until the test runs it.
    ///
    /// Steps:
    /// - Mount an image of 40 x 20 whose loading part is a 15 x 5 box, and a second image; wait until no decode is in flight. Dispose
    ///   the second's scope. Run what was posted; run a frame.
    ///
    /// Expected:
    /// - Before the posts run: the first element's child is the loading part, 15 x 5, and the window holds no image.
    /// - After: the first element has no child and is 40 x 20; the window holds two images, the disposed element's among them.
    /// </remarks>
    [Fact]
    public void Loading_ShowsThePart_UntilThePostedResultArrives() =>
        ui.Invoke(() =>
        {
            var posts = new KeepingContext();
            WithDecode(
                () =>
                {
                    using var scene = new ImageScene();
                    Element first = default;
                    Element loading = default;
                    ScopeHandle second = default;
                    scene.MountEach(() =>
                    {
                        Element inner = default;
                        second = Scope.Create(() => inner = Image(Sized(10, 10)));
                        first = Image(Sized(40, 20), new ImageOptions { Loading = () => loading = Box().Width(15).Height(5) });
                        return [first, Box(inner)];
                    });
                    Assert.True(SpinWait.SpinUntil(() => ImageDecodeQueue.InFlight == 0, TimeSpan.FromSeconds(30)));

                    Assert.Equal(first.Node, scene.Tree.Nodes.GetRef(loading.Node).Parent);
                    Rect part = scene.Tree.GetRect(loading.Node);
                    Assert.Equal((15f, 5f, 0), (part.Width, part.Height, scene.Tree.MainWindow.Images.Count));

                    Scope.Dispose(second);
                    posts.RunAll();
                    scene.Frames.RunFrame();

                    Rect image = scene.Tree.GetRect(first.Node);
                    Assert.True(scene.Tree.Nodes.GetRef(first.Node).FirstChild.IsNone);
                    Assert.Equal((40f, 20f, 2), (image.Width, image.Height, scene.Tree.MainWindow.Images.Count));
                },
                posts
            );
        });

    /// <summary>
    /// The decode is asked for the size the options give, in the image's pixels.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window above; the test decode, keeping the size it was asked for.
    ///
    /// Steps:
    /// - Mount an image of 40 x 20 with DecodeWidth 10.
    ///
    /// Expected:
    /// - The decode was asked for 10 x 0; the image is 10 x 5, and so is its box.
    /// </remarks>
    [Fact]
    public void DecodeWidth_IsAskedOfTheDecode() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                Element image = default;
                scene.Mount(() => Row(image = Image(Sized(40, 20), new ImageOptions { DecodeWidth = 10 })));

                Assert.Equal((10, 0), Asked);
                Assert.Equal((10f, 5f), (scene.Tree.GetRect(image.Node).Width, scene.Tree.GetRect(image.Node).Height));
            })
        );

    /// <summary>
    /// An image with a label is an image to a screen reader, named by it; one with none is decoration, left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window above.
    ///
    /// Steps:
    /// - Mount an image labeled "Logo" and one with no label.
    ///
    /// Expected:
    /// - The first has the role Image and the name "Logo" and is not excluded; the second is excluded.
    /// </remarks>
    [Fact]
    public void Label_MakesAnImageNode_OrNone() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                Element labeled = default;
                Element plain = default;
                scene.Mount(() => Row(labeled = Image(Sized(4, 4), new ImageOptions { Label = "Logo" }), plain = Image(Sized(4, 4))));

                AccessibilityInfo info = scene.Tree.AccessibilityInfoOf(labeled.Node)!;
                Assert.Equal((SemanticsRole.Image, "Logo"), (info.Role, info.Name));
                Assert.False(scene.Tree.IsAccessibilityExcluded(labeled.Node));
                Assert.True(scene.Tree.IsAccessibilityExcluded(plain.Node));
            })
        );

    /// <summary>
    /// Frames that draw images already shown allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window above with 10 images of 40 x 20 in a row, shown.
    ///
    /// Steps:
    /// - In the windows of PerformanceAssert.DoesNotAllocate: mark the first image to paint again, and run the frame.
    ///
    /// Expected:
    /// - No allocation; each frame drew the 10 images.
    /// </remarks>
    [Fact]
    public void Frames_WithImages_AllocateNothing() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                using var scene = new ImageScene();
                Element[] made = new Element[10];
                scene.Mount(() =>
                {
                    for (int i = 0; i < made.Length; i++)
                    {
                        made[i] = Image(Sized(40, 20)).Width(18);
                    }

                    return Row(made);
                });

                _ = PerformanceAssert.DoesNotAllocate(200, _ =>
                {
                    Invalidation.Invalidate(scene.Tree, made[0].Node, ChangeKind.Color);
                    scene.Frames.RunFrame();
                });
                Assert.Equal(10, Images(scene.Frames.List).Count);
            })
        );

    private static (float X, float Y, float Width, float Height, Vector4 Part) Of(ImageCommand image) =>
        (image.X, image.Y, image.Width, image.Height, image.Source);

    private static ImageHandle Shown(Element image)
    {
        UiTree tree = image.Tree!;
        for (int i = 0; i < tree.MainWindow.Images.SlotCount; i++)
        {
            if (tree.MainWindow.Images.GetSlot(i, out _, out _, out _) != 0)
            {
                return new ImageHandle(i, tree.MainWindow.Images.GetSlot(i, out _, out _, out _));
            }
        }

        return default;
    }
}
