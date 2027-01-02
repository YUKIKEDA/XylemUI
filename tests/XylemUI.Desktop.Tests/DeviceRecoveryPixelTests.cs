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
        int decodes = app.Tree.MainWindow.CachedImages.Decodes;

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
        Assert.Equal(decodes + 1, app.Tree.MainWindow.CachedImages.Decodes);

        Settle(app);
        Assert.True(app.Tree.Nodes.GetRef(image.Node).FirstChild.IsNone);
        Assert.Equal(box, app.Tree.GetRect(image.Node));
        Assert.Equal(before, app.Capture(out _, out _));
    }

    /// <summary>
    /// A loading part that throws when the device is made again is reported, and the rest of the window goes on: the other image
    /// shows its loading part, and when the decodes end the frame equals the one before the loss.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A headless app of 100 x 80 on WARP that shows baseline.jpg twice from its file, 40 wide; the first image's loading part
    ///   throws from its second run on, the second's is a box of 5 x 5; settled. The reports are recorded.
    ///
    /// Steps:
    /// - Read the frame. Ring the device's event of a loss and run the loop's check. Advance the clock by 350 ms and run the layout
    ///   pass. Settle; read the frame.
    ///
    /// Expected:
    /// - After 350 ms one report came, the loading part's exception, from an effect, and the second image shows its loading
    ///   part. After the decodes end, the frame equals the one before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LoadingPartThatThrows_AfterTheDeviceIsMadeAgain_IsReported_AndTheWindowGoesOn()
    {
        WarpRenderer? warp = null;
        Element second = default;
        Element loading = default;
        int runs = 0;
        var thrown = new InvalidOperationException("The loading part failed.");
        string path = Path.Combine(Folder, "baseline.jpg");
        var reports = new List<ErrorReport>();
        Action<ErrorReport> handler = ErrorReporting.Handler;
        ErrorReporting.Handler = reports.Add;
        try
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    var throwing = new ImageOptions { Loading = () => ++runs > 1 ? throw thrown : Box().Width(5).Height(5) };
                    var shown = new ImageOptions { Loading = () => loading = Box().Width(5).Height(5) };
                    Element first = Image(ImageSource.FromFile(path), throwing).Width(40);
                    second = Image(ImageSource.FromFile(path), shown).Width(40);
                    return Column(first, second).AlignItems(AlignItems.Start);
                },
                new HeadlessOptions
                {
                    Width = 100,
                    Height = 80,
                    Renderer = () => warp = new WarpRenderer(),
                }
            );
            Settle(app);
            Color[] before = app.Capture(out _, out _);
            reports.Clear();

            D3D11SharedDevice device = warp!.Device!;
            DeviceLossFaults.RingLossEvent(device);
            device.LossEventSignaled();
            app.Time.Advance(D3D11SharedDevice.FirstWait);
            LayoutEngine.RunLayoutPass(app.Tree);

            ErrorReport report = Assert.Single(reports);
            Assert.Same(thrown, report.Exception);
            Assert.Equal(ExceptionSource.Effect, report.Source);
            Assert.Equal(second.Node, app.Tree.Nodes.GetRef(app.Tree.Nodes.GetRef(loading.Node).Parent).Parent);

            Settle(app);
            Assert.Equal(before, app.Capture(out _, out _));
        }
        finally
        {
            ErrorReporting.Handler = handler;
        }
    }

    // Waits until no decode is in flight, then runs the UI queue (where the results were posted) and the frames.
    private static void Settle(HeadlessApp app)
    {
        Assert.True(SpinWait.SpinUntil(() => ImageDecodeQueue.InFlight == 0, TimeSpan.FromSeconds(30)));
        _ = app.PumpAndSettle();
    }
}
