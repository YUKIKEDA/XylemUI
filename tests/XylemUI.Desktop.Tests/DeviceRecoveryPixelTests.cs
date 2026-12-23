using XylemUI.Imaging;
using XylemUI.Rendering.D3D11;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A headless app on WARP whose device is lost and made again (roadmap row R1, design §5.0.2, "Core との契約" and "画像"): its images
// are decoded again and show their loading parts over their boxes meanwhile, the boxes keep their sizes, and the next frame draws
// the picture of before.
public sealed class DeviceRecoveryPixelTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Images");

    /// <summary>
    /// After the device is made again, an image whose box has no height of its own is decoded again: meanwhile its loading part is
    /// placed over the box, which keeps the image's size, and when the decode ends the frame equals the one before the loss.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 x 80 on WARP that shows baseline.jpg from its file, 40 wide and no height given, with a loading part
    ///   of 5 x 5; settled.
    ///
    /// Steps:
    /// - Read the frame, the image's box, and the number of decodes. Ring the device's event of a loss and run the loop's check.
    ///   Advance the clock by 350 ms and run the layout pass, not the app's queue. Read the boxes; settle; read the frame.
    ///
    /// Expected:
    /// - After 350 ms the image's box is the same, and its loading part is in a box placed over it, the image's box in size; one
    ///   more decode was asked for. After it ends, the loading part is gone and the frame equals the one before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Image_AfterTheDeviceIsMadeAgain_KeepsItsBoxAndDrawsTheSamePicture()
    {
        WarpRenderer? warp = null;
        Element image = default;
        Element loading = default;
        string path = Path.Combine(Folder, "baseline.jpg");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Column(image = Image(ImageSource.FromFile(path), new ImageOptions { Loading = () => loading = Box().Width(5).Height(5) }).Width(40))
                    .AlignItems(AlignItems.Start),
            new HeadlessOptions
            {
                Width = 100,
                Height = 80,
                Renderer = () => warp = new WarpRenderer(),
            }
        );
        Settle(app);
        Color[] before = app.Capture(out _, out _);
        Rect box = app.Tree.GetRect(image.Node);
        int decodes = app.Tree.CachedImages.Decodes;

        D3D11SharedDevice device = warp!.Device!;
        DeviceLossFaults.RingLossEvent(device);
        device.LossEventSignaled();
        Assert.True(warp.Renderer!.IsLost);
        app.Time.Advance(D3D11SharedDevice.FirstWait);

        // The layout pass alone, not the app's queue, where the new decode posts its result.
        LayoutEngine.RunLayoutPass(app.Tree);

        Assert.False(warp.Renderer.IsLost);
        Assert.Equal(box, app.Tree.GetRect(image.Node));
        NodeHandle cover = app.Tree.Nodes.GetRef(loading.Node).Parent;
        Assert.Equal(image.Node, app.Tree.Nodes.GetRef(cover).Parent);
        Assert.Equal(new Rect(0, 0, box.Width, box.Height), app.Tree.GetRect(cover));
        Assert.Equal(decodes + 1, app.Tree.CachedImages.Decodes);

        Settle(app);
        Assert.True(app.Tree.Nodes.GetRef(image.Node).FirstChild.IsNone);
        Assert.Equal(box, app.Tree.GetRect(image.Node));
        Assert.Equal(before, app.Capture(out _, out _));
    }

    // Waits until no decode is in flight, then runs the UI queue (where the results were posted) and the frames.
    private static void Settle(HeadlessApp app)
    {
        Assert.True(SpinWait.SpinUntil(() => ImageDecodeQueue.InFlight == 0, TimeSpan.FromSeconds(30)));
        _ = app.PumpAndSettle();
    }
}
