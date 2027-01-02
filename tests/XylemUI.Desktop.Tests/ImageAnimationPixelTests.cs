using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Animated images in a headless app on WARP (design §5.0.4, "Animations" and "Headless"; row IM1's 3c): the real decoders on the
// thread pool, the frames written into the image's texture, and the headless switch. The frames' expected pixels are Pillow's
// (XylemUI.Imaging.Tests/Images/README.md).
public sealed class ImageAnimationPixelTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Images");

    /// <summary>
    /// By default a headless app shows an animated image's first frame and keeps no timer for it: the pump settles, time does not
    /// change the picture, and the app ends with nothing left ("Headless").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 x 80 on WARP with the default options, showing an animation at its own size (48 x 32).
    ///
    /// Steps:
    /// - Wait for the decode and pump until settled; read the frame. Advance the clock by 1 s, pump, and read the frame again.
    ///
    /// Expected:
    /// - Both frames hold the animation's first frame, each channel within 1; the second pump runs no iteration that draws.
    /// </remarks>
    /// <param name="name">The animation: a GIF, and a WebP, which the decoders did not read before the animations.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("anim-previous.gif")]
    [InlineData("anim-lossless.webp")]
    public async Task AnimatedImage_ByDefault_ShowsItsFirstFrame(string name)
    {
        string path = Path.Combine(Folder, name);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Image(ImageSource.FromFile(path)).Width(48).Height(32), Options(false));

        Settle(app);
        AssertFrame(app, name, 0);
        int presents = app.PresentCount;

        app.Time.Advance(TimeSpan.FromSeconds(1));
        Settle(app);
        AssertFrame(app, name, 0);
        Assert.Equal(presents, app.PresentCount);
    }

    /// <summary>
    /// With <see cref="HeadlessOptions.ImageAnimation"/>, an animated image plays on the virtual clock: its frames are decoded on
    /// the thread pool and written into its texture, and an animation that plays once ends on its last frame with no timer left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 x 80 on WARP whose images play, showing anim-previous.gif (4 frames, one play) at its own size.
    ///
    /// Steps:
    /// - 10 times, wait until no decode is in flight and pump until settled (the pump waits for the frames' timers on the virtual
    ///   clock); read the frame.
    ///
    /// Expected:
    /// - The frame read is the animation's frame 3, each channel within 1, and at least 4 frames were presented, one for each
    ///   frame of the animation. The app ends with no timer left (its disposal does not throw).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnimatedImage_WithTheOption_PlaysToItsLastFrame()
    {
        const string Name = "anim-previous.gif";
        string path = Path.Combine(Folder, Name);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Image(ImageSource.FromFile(path)).Width(48).Height(32), Options(true));

        int presents = app.PresentCount;

        for (int i = 0; i < 10; i++)
        {
            Settle(app);
        }

        AssertFrame(app, Name, 3);
        Assert.True(app.PresentCount - presents >= 4);
    }

    /// <summary>
    /// An animation with no end plays frame by frame as the test advances the clock by each frame's duration, and a test that
    /// takes the image out of the tree before it ends leaves no timer (design §2.14, "Tests").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 x 80 on WARP whose images play, showing anim-keep.gif (frames of 100, 50, 200, and 30 ms, no end)
    ///   while a signal is true.
    ///
    /// Steps:
    /// - Wait for the decode, pump 0 ms, and read the frame (a pump until settled would not end while the image plays). Wait
    ///   until no decode is in flight and pump 100 ms; read the frame. Wait again and pump 50 ms; read the frame.
    /// - Set the signal false, wait until no decode is in flight, and pump until settled.
    ///
    /// Expected:
    /// - The frames read are the animation's frames 0, 1, and 2. With the image out of the tree the pump settles: the timer that
    ///   was running rings once and no other is started, and the app ends with nothing left (its disposal does not throw).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnimatedImage_WithNoEnd_PlaysFrameByFrame_UntilItLeavesTheTree()
    {
        const string Name = "anim-keep.gif";
        string path = Path.Combine(Folder, Name);
        Signal<bool> shown = Signal.Create(true);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Show(shown, () => Image(ImageSource.FromFile(path)).Width(48).Height(32)),
            Options(true)
        );

        Wait();
        app.Pump(TimeSpan.Zero);
        AssertFrame(app, Name, 0);

        Wait();
        app.Pump(TimeSpan.FromMilliseconds(100));
        AssertFrame(app, Name, 1);

        Wait();
        app.Pump(TimeSpan.FromMilliseconds(50));
        AssertFrame(app, Name, 2);

        shown.Set(false);
        Wait();
        _ = app.PumpAndSettle();

        static void Wait() => Assert.True(SpinWait.SpinUntil(() => ImageDecodeQueue.InFlight == 0, TimeSpan.FromSeconds(30)));
    }

    /// <summary>
    /// An animation whose node's visibility is Hidden is not drawn, so it asks for no next frame and the pump settles; shown again,
    /// it is drawn and asks for its next frame (design §3.2, "Nodes not shown"; §5.0.4, "How it advances").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 x 80 on WARP whose images play, showing anim-keep.gif (no end) in a node whose visibility is a signal
    ///   at Visible.
    ///
    /// Steps:
    /// - Wait for the decode and pump 0 ms; read the frame. Set the signal to Hidden; wait and pump until settled; read whether a
    ///   timer is left. Set it to Visible; wait and pump 0 ms twice; read whether a timer is left. Set it to Hidden; wait and settle.
    ///
    /// Expected:
    /// - The animation's frame 0 at first. Hidden, the pump settles with no timer left (a playing animation with no end would not
    ///   let it). Shown, a timer is due again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnimatedImage_Hidden_StopsAdvancing_AndGoesOnWhenShown()
    {
        const string Name = "anim-keep.gif";
        string path = Path.Combine(Folder, Name);
        Signal<Visibility> visibility = Signal.Create(Visibility.Visible);
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Image(ImageSource.FromFile(path)).Width(48).Height(32).Visibility(visibility),
            Options(true)
        );

        Wait();
        app.Pump(TimeSpan.Zero);
        AssertFrame(app, Name, 0);

        visibility.Set(Visibility.Hidden);
        Settle(app);
        bool timerWhileHidden = app.Time.UntilNextTimer() is not null;

        visibility.Set(Visibility.Visible);
        Wait();
        app.Pump(TimeSpan.Zero);
        Wait();
        app.Pump(TimeSpan.Zero);
        bool timerWhenShown = app.Time.UntilNextTimer() is not null;

        visibility.Set(Visibility.Hidden);
        Settle(app);

        Assert.False(timerWhileHidden);
        Assert.True(timerWhenShown);

        static void Wait() => Assert.True(SpinWait.SpinUntil(() => ImageDecodeQueue.InFlight == 0, TimeSpan.FromSeconds(30)));
    }

    /// <summary>
    /// An animation that plays counts for what it holds: its texture and the buffer it uploads from, the decoder's two canvases,
    /// and the file's bytes when the decode read them itself, not when the app gave them (design §5.0.4, "The bytes counted").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two headless apps whose images play and that ask for less motion, so that the animation stays on its first frame with
    ///   its decoder: one shows anim-previous.gif (48 x 32) from its file, one from the file's bytes.
    ///
    /// Steps:
    /// - Wait for the decode and pump until settled; read the bytes the window's cache counts.
    ///
    /// Expected:
    /// - From the file: 48 x 32 x 4 x 2 for the texture and the buffer, 48 x 32 x 4 x 2 for the canvases, and the file's length.
    ///   From bytes: the same without the file's length.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnimatedImage_ThatPlays_CountsWhatItHolds()
    {
        string path = Path.Combine(Folder, "anim-previous.gif");
        byte[] bytes = File.ReadAllBytes(path);
        HeadlessOptions options = Options(true) with { ReduceMotion = true };
        await using (HeadlessApp fromFile = await HeadlessApp.StartAsync(() => Image(ImageSource.FromFile(path)), options))
        {
            Settle(fromFile);
            Assert.Equal((48 * 32 * 4 * 4) + bytes.Length, fromFile.Tree.MainWindow.CachedImages.CountedBytes);
        }

        await using HeadlessApp fromBytes = await HeadlessApp.StartAsync(() => Image(ImageSource.FromBytes(bytes)), options);
        Settle(fromBytes);
        Assert.Equal(48 * 32 * 4 * 4, fromBytes.Tree.MainWindow.CachedImages.CountedBytes);
    }

    private static HeadlessOptions Options(bool animate) =>
        new()
        {
            Width = 100,
            Height = 80,
            Renderer = () => new WarpRenderer(),
            ImageAnimation = animate,
        };

    // Waits until no decode is in flight, then runs the UI queue (where the results were posted), the timers, and the frames.
    private static void Settle(HeadlessApp app)
    {
        Assert.True(SpinWait.SpinUntil(() => ImageDecodeQueue.InFlight == 0, TimeSpan.FromSeconds(30)));
        _ = app.PumpAndSettle();
    }

    // Each pixel of the box at the top left, against the animation's expected frame over white.
    private static void AssertFrame(HeadlessApp app, string name, int index)
    {
        byte[] expected = File.ReadAllBytes(Path.Combine(Folder, $"{name}.{index}.bgra"));
        Color[] frame = app.Capture(out int frameWidth, out _);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 48; x++)
            {
                int i = ((y * 48) + x) * 4;
                int under = 255 - expected[i + 3];
                (int b, int g, int r) = (expected[i] + under, expected[i + 1] + under, expected[i + 2] + under);
                Color actual = frame[(y * frameWidth) + x];
                int difference = Math.Max(Math.Abs(actual.R - r), Math.Max(Math.Abs(actual.G - g), Math.Abs(actual.B - b)));
                Assert.True(difference <= 1, $"frame {index}, pixel ({x}, {y}): expected ({r}, {g}, {b}), got {actual}");
            }
        }
    }
}
