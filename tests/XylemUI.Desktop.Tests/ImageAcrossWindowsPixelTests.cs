using XylemUI.Rendering.D3D11;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Images in several windows of a headless app on WARP, whose windows draw on one device and share the app's image cache (design §2.7,
// "別の窓へ移す時", and §5.0.4, "Cache").
public sealed class ImageAcrossWindowsPixelTests
{
    private static readonly string Photo = Path.Combine(AppContext.BaseDirectory, "Images", "baseline.jpg");

    /// <summary>
    /// The windows of an app show a picture from one decode and one texture, and a window that opens after the others closed shows it
    /// at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 x 80 on WARP that shows baseline.jpg with a caption; settled.
    ///
    /// Steps:
    /// - Open a second window of the same size and content, and settle. Close it and the first one in turn, opening a third before the
    ///   last closes; then read the third window's first frame, without settling.
    ///
    /// Expected:
    /// - Each window's frame equals the first one's, its caption included. One decode, and one texture made and uploaded, in the first
    ///   window's renderer.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Picture_InSeveralWindows_IsDecodedAndUploadedOnce()
    {
        var made = new List<WarpRenderer>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(Content, Options(made));
        Settle(app);
        Color[] before = app.Capture(out _, out _);

        HeadlessWindow second = app.OpenWindow(Content, new WindowOptions(Width: 100, Height: 80));
        Settle(app);
        Assert.Equal(before, second.Capture(out _, out _));
        Assert.Equal(before, app.Capture(out _, out _));

        second.Close();
        HeadlessWindow third = app.OpenWindow(Content, new WindowOptions(Width: 100, Height: 80));
        app.Windows[0].Close();
        Assert.Equal(before, third.Capture(out _, out _));

        Assert.Equal(1, app.Images.Decodes);
        Assert.Equal([(1, 1), (0, 0), (0, 0)], made.Select(warp => (warp.Renderer!.ImageTexturesMade, warp.Renderer.ImageUploads)));
        Assert.Single(made.Select(warp => warp.Device).Distinct());
    }

    /// <summary>
    /// A picture stays in the app's cache past the window that showed it, and goes when the app's limits take it out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app on WARP with an empty window, and a second window that shows baseline.jpg; settled.
    ///
    /// Steps:
    /// - Close the second window. Clear the cache.
    ///
    /// Expected:
    /// - The cache holds the picture after the window closed, and none after it was cleared.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Picture_StaysPastItsWindow_UntilTheCacheLetsItGo()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box(), Options([]));
        HeadlessWindow second = app.OpenWindow(Content);
        Settle(app);

        second.Close();
        _ = app.PumpAndSettle();
        Assert.Equal((1, 1), (app.Images.Count, app.Images.Images.Count));

        ImageCache.Clear();
        Assert.Equal((0, 0), (app.Images.Count, app.Images.Images.Count));
    }

    /// <summary>
    /// After the device the windows share is lost and made again, each picture is decoded again once, and every window draws what it
    /// drew.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app on WARP with two windows that show baseline.jpg with a caption; settled.
    ///
    /// Steps:
    /// - Read both frames and the number of decodes. Ring the device's event of a loss and run the loop's check; advance the clock by
    ///   350 ms; settle; read both frames.
    ///
    /// Expected:
    /// - One more decode, and both frames equal those of before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DeviceMadeAgain_DecodesEachPictureOnceForEveryWindow()
    {
        var made = new List<WarpRenderer>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(Content, Options(made));
        HeadlessWindow second = app.OpenWindow(Content, new WindowOptions(Width: 100, Height: 80));
        Settle(app);
        Color[] before = app.Capture(out _, out _);
        Color[] other = second.Capture(out _, out _);
        int decodes = app.Images.Decodes;

        D3D11SharedDevice device = made[0].Device!;
        DeviceLossFaults.RingLossEvent(device);
        device.LossEventSignaled();
        Assert.All(made, warp => Assert.True(warp.Renderer!.IsLost));
        app.Time.Advance(D3D11SharedDevice.FirstWait);
        Settle(app);

        Assert.Equal(decodes + 1, app.Images.Decodes);
        Assert.Equal(before, app.Capture(out _, out _));
        Assert.Equal(other, second.Capture(out _, out _));
    }

    private static Element Content() => Column(Image(ImageSource.FromFile(Photo)).Width(40), Elements.Text("Photo")).AlignItems(AlignItems.Start);

    private static HeadlessOptions Options(List<WarpRenderer> made) =>
        new()
        {
            Width = 100,
            Height = 80,
            Renderer = () =>
            {
                var warp = new WarpRenderer();
                made.Add(warp);
                return warp;
            },
        };

    // Waits until no decode is in flight, then runs the UI queue (where the results were posted) and the frames.
    private static void Settle(HeadlessApp app)
    {
        Assert.True(SpinWait.SpinUntil(() => ImageDecodeQueue.InFlight == 0, TimeSpan.FromSeconds(30)));
        _ = app.PumpAndSettle();
    }
}
