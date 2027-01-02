using System.Runtime.CompilerServices;
using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.ImageDoubles;

namespace XylemUI.Tests;

// The app's one image cache with two windows (design §2.7, "別の窓へ移す時", and §5.0.4, "Cache"): what they share, whose frame clock
// an animated image plays on, and what a loss of the GPU device does once for both. The frames of an animation are a stand-in's
// (FakeFrames): frame i is filled with the byte i, which the target that takes the upload records.
[Collection(UiThreadGroup.Name)]
public sealed class ImagesAcrossWindowsTests(UiThreadFixture ui)
{
    /// <summary>
    /// Two windows that show the same source share one decode and one image, which stays while either shows it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows of one cache whose count limit is 0, with no loop; the test decode.
    ///
    /// Steps:
    /// - Show the source in both and draw both. Take it away in the first, then in the second.
    ///
    /// Expected:
    /// - One decode and one image, which both lists draw. It lives after the first element went, and not after the second.
    /// </remarks>
    [Fact]
    public void SameSource_InTwoWindows_SharesOneDecodeAndOneImage() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                var tree = new UiTree();
                AppImageCache cache = tree.CachedImages;
                cache.Limit(0, 0);
                using var first = new ImageScene(tree: tree);
                using var second = new ImageScene(tree: tree);
                ImageSource source = Sized(10, 10);

                Shown one = first.Show(source);
                Shown other = second.Show(source);

                ImageHandle image = Assert.Single(first.Draw()).Image;
                Assert.Equal(image, Assert.Single(second.Draw()).Image);
                Assert.Equal((1, 1), (Decodes, cache.Images.Count));

                Scope.Dispose(one.Scope);
                Assert.True(cache.Images.IsAlive(image));
                Scope.Dispose(other.Scope);
                Assert.Equal((0, 0), (cache.Images.Count, cache.Count));
            })
        );

    /// <summary>
    /// An animated image that two windows show plays once for both: each step is decoded and uploaded once, in the frame of one window,
    /// and the other window is asked to draw it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows of one cache that show an animation of frames of 100 ms with no end, both drawn; the targets take the uploads.
    ///
    /// Steps:
    /// - Let the worker's decode arrive, advance the clock by 100 ms, and draw the window whose frame is asked for, then the other.
    ///
    /// Expected:
    /// - Only the second window, which drew the image last, is asked for a frame at 100 ms. Its frame uploads frame 1 and asks the
    ///   first for a frame, which uploads nothing and draws the image. The animation was asked for one frame a step.
    /// </remarks>
    [Fact]
    public void Animation_InTwoWindows_StepsOnceForBoth() =>
        ui.Invoke(() =>
        {
            var frames = new FakeFrames(0, 100, 100, 100);
            WithTwoWindows(frames, (first, second, posts) =>
            {
                posts.Settle();
                (first.Scheduler.Requests, second.Scheduler.Requests) = (0, 0);
                first.Time.Advance(TimeSpan.FromMilliseconds(100));
                Assert.Equal((0, 1), (first.Scheduler.Requests, second.Scheduler.Requests));

                _ = second.Draw();
                Assert.Equal([1], second.Target.Uploads);
                Assert.Equal(1, first.Scheduler.Requests);
                _ = Assert.Single(first.Draw());
                Assert.Equal([0], first.Target.Uploads);

                posts.Settle();
                Assert.Equal(2, frames.Calls);
            });
        });

    /// <summary>
    /// A frame of an animation that is due in a window goes to the other one when the window is hidden, closes, or has the image no
    /// more, and waits while every window that shows the image is hidden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above; the next frame is due in the second window, which drew the image last, and that window has not run its frame.
    ///
    /// Steps:
    /// - <paramref name="change"/>: hide the second window, dispose the element there, or hide both and show the first again. Draw the
    ///   first window.
    ///
    /// Expected:
    /// - The second window's clock runs nothing, the first one's runs the animation (nothing while both are hidden), and the first
    ///   window's frame uploads frame 1.
    /// </remarks>
    /// <param name="change">What happens to the windows.</param>
    [Theory]
    [InlineData("hidden")]
    [InlineData("removed")]
    [InlineData("both hidden")]
    public void AnimationDue_WhenItsWindowShowsItNoMore_GoesOnInTheOther(string change) =>
        ui.Invoke(() => WithTwoWindows(new FakeFrames(0, 100, 100, 100), (first, second, posts) =>
            {
                posts.Settle();
                first.Time.Advance(TimeSpan.FromMilliseconds(100));
                Assert.Equal((0, 1), Running(first, second));

                switch (change)
                {
                    case "hidden":
                        second.Frames.SetVisible(false);
                        break;
                    case "removed":
                        second.DisposeElements();
                        break;
                    default:
                        first.Frames.SetVisible(false);
                        second.Frames.SetVisible(false);
                        Assert.Equal((0, 0), Running(first, second));
                        first.Frames.SetVisible(true);
                        break;
                }

                Assert.Equal((1, 0), Running(first, second));
                _ = first.Draw();
                Assert.Equal([0, 1], first.Target.Uploads);
            }));

    /// <summary>
    /// A window's setting of less motion holds the animation for what that window draws: another window goes on with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above, and the first window shows less motion.
    ///
    /// Steps:
    /// - Draw the first window, and then the second. Let the decode arrive, advance by 100 ms, and draw the second.
    ///
    /// Expected:
    /// - The second window uploads frame 1. The first one's clock runs nothing.
    /// </remarks>
    [Fact]
    public void ReducedMotion_InOneWindow_LeavesTheOtherPlaying() =>
        ui.Invoke(() => WithTwoWindows(new FakeFrames(0, 100, 100, 100), (first, second, posts) =>
            {
                first.Window.Animations.ReduceMotion = true;
                _ = first.Draw();
                _ = second.Draw();
                posts.Settle();
                second.Time.Advance(TimeSpan.FromMilliseconds(100));
                first.Time.Advance(TimeSpan.FromMilliseconds(100));

                Assert.Equal(0, first.Window.Animations.Count);
                _ = second.Draw();
                Assert.Equal([1], second.Target.Uploads);
            }));

    /// <summary>
    /// After a loss of the GPU device that both windows draw on, the images are decoded again once, though each window tells of the
    /// device made again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two windows of one cache on one device that show the same source, drawn, their uploads taken; no loop, so that a decode ends at
    ///   once. Another image that no element shows is in the cache.
    ///
    /// Steps:
    /// - Tell both windows that the target was made again, on another device; draw both after each told.
    ///
    /// Expected:
    /// - One more decode, and the cache holds the shown image alone. The image the first window uploaded to the new device is the one
    ///   both draw.
    /// </remarks>
    [Fact]
    public void DeviceMadeAgain_ReloadsTheImagesOnceForBothWindows() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                var tree = new UiTree();
                AppImageCache cache = tree.CachedImages;
                using var first = new ImageScene(tree: tree);
                using var second = new ImageScene(tree: tree);
                (first.Target.TakesUploads, second.Target.TakesUploads) = (true, true);
                Lose(first, second);
                ImageSource source = Sized(10, 10);
                _ = first.Show(source);
                _ = second.Show(source);
                Scope.Dispose(first.Show(Sized(5, 5)).Scope);
                _ = first.Draw();
                _ = second.Draw();
                Assert.Equal((2, 2), (Decodes, cache.Count));

                object device = new();
                (first.Target.TextureDevice, second.Target.TextureDevice) = (device, device);
                first.Frames.TargetRecreated();
                ImageHandle image = Assert.Single(first.Draw()).Image;
                second.Frames.TargetRecreated();

                Assert.Equal(image, Assert.Single(second.Draw()).Image);
                Assert.Equal((3, 1), (Decodes, cache.Count));
            })
        );

    /// <summary>
    /// A window that opens on another device than the cache's textures are on lets the images of the old device go: the device was lost
    /// and made again while no window was open to tell of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A cache with an image that a window on a device uploaded and no element shows; no loop; the test decode.
    ///
    /// Steps:
    /// - Tell the cache that a window connects on the same device, then that one connects on another. Show the source again.
    ///
    /// Expected:
    /// - The image stays after the first, and is gone after the second: the source is decoded again.
    /// </remarks>
    [Fact]
    public void WindowOnAnotherDevice_DropsTheImagesOfTheOldOne() =>
        ui.Invoke(() =>
            WithDecode(() =>
            {
                var tree = new UiTree();
                AppImageCache cache = tree.CachedImages;
                using var scene = new ImageScene(tree: tree);
                scene.Target.TakesUploads = true;
                object device = new();
                cache.TargetConnected(device);
                ImageSource source = Sized(10, 10);
                Shown shown = scene.Show(source);
                _ = scene.Draw();
                Scope.Dispose(shown.Scope);

                cache.TargetConnected(device);
                cache.TargetConnected(null);
                Assert.Equal((1, 1), (Decodes, cache.Images.Count));

                cache.TargetConnected(new object());
                Assert.Equal((0, 0), (cache.Images.Count, cache.Count));
                _ = scene.Show(source);
                Assert.Equal((2, 1), (Decodes, cache.Images.Count));
            })
        );

    /// <summary>
    /// A window that closed is let go of, though the app's cache keeps an animation the window showed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of the cache that shows an animation drew it, ran the frame of its next step on its clock, and drew it last.
    ///
    /// Steps:
    /// - <paramref name="shownIn"/>: the window alone shows the animation; the same, and it is hidden before it closes; or another
    ///   window that stays open shows it too. Close the window and collect the garbage.
    ///
    /// Expected:
    /// - The cache keeps the animation, whose decoder is open. The window's core, its tree, its window, and its frames are collected.
    /// </remarks>
    /// <param name="shownIn">The windows that show the animation.</param>
    [Theory]
    [InlineData("the closed one")]
    [InlineData("the closed one, hidden")]
    [InlineData("both")]
    public void ClosedWindow_IsCollected_WhileTheCacheKeepsItsAnimation(string shownIn) =>
        ui.Invoke(() =>
        {
            var posts = new KeepingContext();
            var frames = new FakeFrames(0, 100, 100, 100);
            WithDecode(
                () =>
                {
                    using var app = new AppCore("images");
                    AppImageCache cache = app.Tree.CachedImages;
                    var time = new TestTime();
                    using var atlas = new GlyphAtlas(new NoGlyphs());
                    ImageSource source = Sized(2, 2);
                    WindowCore? other = shownIn == "both" ? Open(app.Tree, source, atlas, time) : null;

                    WeakReference[] closed = DrawAndClose(app.Tree, source, atlas, time, posts, shownIn.EndsWith("hidden", StringComparison.Ordinal));
                    for (int i = 0; i < 3; i++)
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                    }

                    Assert.Equal((1, 1), (cache.Count, cache.Images.Count));
                    Assert.False(frames.Disposed);
                    Assert.All(closed, part => Assert.False(part.IsAlive));
                    other?.Dispose();
                    cache.ReleaseAll();
                },
                posts,
                (_, _, _) => frames.First()
            );
        });

    // Both windows on one device from now on, as their frames say when they are made.
    private static void Lose(ImageScene first, ImageScene second)
    {
        object device = new();
        (first.Target.TextureDevice, second.Target.TextureDevice) = (device, device);
        first.Frames.TargetRecreated();
        second.Frames.TargetRecreated();
    }

    private static (int First, int Second) Running(ImageScene first, ImageScene second) =>
        (first.Window.Animations.Count, second.Window.Animations.Count);

    // Two windows of one cache that show the animation and drew its frame 0, the first before the second, so that the first one's clock
    // runs the timer. The first window's target took its upload.
    private static void WithTwoWindows(FakeFrames frames, Action<ImageScene, ImageScene, KeepingContext> test)
    {
        var posts = new KeepingContext();
        WithDecode(
            () =>
            {
                var tree = new UiTree();
                using var first = new ImageScene(tree: tree);
                using var second = new ImageScene(tree: tree);
                (first.Target.TakesUploads, second.Target.TakesUploads) = (true, true);
                ImageSource source = Sized(2, 2);
                _ = first.Show(source);
                _ = second.Show(source);
                posts.Settle();
                _ = first.Draw();
                _ = second.Draw();
                Assert.Equal([0], first.Target.Uploads);
                Assert.Empty(second.Target.Uploads);

                test(first, second, posts);
                tree.CachedImages.ReleaseAll();
            },
            posts,
            (_, _, _) => frames.First()
        );
    }

    private static WindowCore Open(UiTree tree, ImageSource source, GlyphAtlas atlas, TestTime time)
    {
        var core = new WindowCore(tree, new WindowCoreTests.FakeSettings(), null, null, null, null);
        core.Connect(new WindowCoreTests.FakeWindow(), atlas, Color.FromRgb(0x808080), time);
        core.Mount(() => Elements.Image(source), null, default, "images", new Size(200, 100), 1);
        return core;
    }

    // In a method of its own, so that no local of the test holds the window. The names are those of the parts an assertion prints.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] DrawAndClose(UiTree tree, ImageSource source, GlyphAtlas atlas, TestTime time, KeepingContext posts, bool hide)
    {
        WindowCore core = Open(tree, source, atlas, time);
        posts.Settle();
        core.Frames.RunFrame();
        posts.Settle();
        time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(1, core.UiWindow.Animations.Count);
        core.Frames.RunFrame();
        posts.Settle();
        Assert.Equal(1, tree.CachedImages.Advances);
        if (hide)
        {
            core.Frames.SetVisible(false);
        }

        core.Dispose();
        return [new(core), new(core.UiWindow), new(core.Frames)];
    }
}
