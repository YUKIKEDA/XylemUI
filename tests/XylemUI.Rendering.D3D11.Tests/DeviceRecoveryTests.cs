using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Rendering.D3D11.Tests;

// The recovery from a lost device (roadmap row R1, design §5.0.2, "デバイスの喪失からの復帰"): the one place that finds the loss
// makes the shared objects again once, and each renderer its own, after 0.35 s and then every 0.1 s, five tries on a kind of device,
// then WARP, then the end. Offscreen on WARP: the fault hooks lose the device without touching the GPU (DeviceLossFaults), and the
// hardware's device is a WARP device that calls itself the hardware's (D3D11DeviceResources.CreateWarpAsHardware).
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class DeviceRecoveryTests(UiThreadFixture ui)
{
    private static readonly Color Clear = Color.FromRgb(0x2A2A2A);
    private static readonly Color Red = Color.FromRgb(0xCC2020);
    private static readonly Color Blue = Color.FromRgb(0x2040CC);
    private static readonly PathGeometry Triangle = PathGeometry.Parse("M6 2L16 2L6 12Z");
    private static readonly PathGeometry Corner = PathGeometry.Parse("M48 30L60 30L60 44Z");

    /// <summary>
    /// A loss in the middle of a frame drops the frame without an exception, and the renderer is made again 0.35 s later on a new
    /// device, and draws the picture it drew before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock; it drew a frame of rectangles and paths, in a clip,
    ///   in an opacity group, and outside both.
    ///
    /// Steps:
    /// - Read the frame. Make the next checked call fail as on a lost device, and draw the frame. Read the
    ///   frame back. Advance the clock by 349 ms, then by 1 ms. Draw the frame and read it back.
    ///
    /// Expected:
    /// - The draw throws nothing, and the renderer and the device are lost; the read while lost throws
    ///   <see cref="InvalidOperationException"/>. The renderer was told lost once. At 349 ms it is still lost; at 350 ms it was made
    ///   again once and told so once. The frame after equals the frame before.
    /// </remarks>
    [Fact]
    public void LossInAFrame_DropsIt_AndTheRendererIsMadeAgainWithTheSamePicture() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            int lost = 0;
            int recreated = 0;
            device.RendererLost = _ => lost++;
            device.RendererRecreated = _ => recreated++;
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            Color[] before = DrawAndRead(renderer, Red);

            DeviceLossFaults.FailNextCall();
            renderer.Draw(Frame(Red), Clear);
            Assert.True(renderer.IsLost);
            Assert.True(device.IsLost);
            _ = Assert.Throws<InvalidOperationException>(renderer.CaptureFrame);
            time.Advance(TimeSpan.FromMilliseconds(349));
            Assert.True(renderer.IsLost);
            time.Advance(TimeSpan.FromMilliseconds(1));

            Assert.False(renderer.IsLost);
            Assert.Equal((1, 1, 1), (lost, recreated, device.Recoveries));
            Assert.Equal(before, DrawAndRead(renderer, Red));
        });

    /// <summary>
    /// A transition between gradients drawn before a loss is drawn the same after it: the shaders of the transitions are made again on
    /// the new device (row AN2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock; it drew a rectangle a quarter of the way from a linear
    ///   to a radial gradient.
    ///
    /// Steps:
    /// - Read the frame. Lose the device in a frame, advance the clock by 350 ms, draw the frame again, and read it back.
    ///
    /// Expected:
    /// - The frame after equals the frame before.
    /// </remarks>
    [Fact]
    public void LossDuringAGradientTransition_DrawsItTheSameAfterwards() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            var mix = new GradientMix();
            mix.Start(ShapeRenderTests.Brush("linear 45"), ShapeRenderTests.Brush("radial"));
            mix.Move(0.25f);
            Color[] before = Draw();

            Lose(renderer, DXGI.DXGI_ERROR_DEVICE_HUNG);
            time.Advance(TimeSpan.FromMilliseconds(350));

            Assert.False(renderer.IsLost);
            Assert.Equal(before, Draw());

            Color[] Draw()
            {
                var list = new DisplayList();
                list.FillRect(8, 8, 40, 30, mix.Brush, default);
                renderer.Draw(list, Clear);
                return renderer.CaptureFrame();
            }
        });

    /// <summary>
    /// A loss that one of two renderers finds loses both, and both are made again on one new device: a size set while lost is
    /// kept, and a renderer made while lost is made with them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two offscreen renderers of the shared device on WARP, with a test clock, that drew a red and a blue frame.
    ///
    /// Steps:
    /// - Make the next checked call fail, and draw with the first. Draw with the second, resize it to 40 x 40, and make a third.
    ///   Advance the clock by 350 ms. Draw with the three and read them back.
    ///
    /// Expected:
    /// - The three are lost after the first's draw, the second's draw throws nothing, and the third is made lost. After 350 ms the
    ///   three are made again: the second is 40 x 40, and each frame equals that of a renderer of its size that was never lost.
    /// </remarks>
    [Fact]
    public void LossWithTwoRenderers_MakesThemAllAgainOnOneDevice() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer first = device.CreateRenderer(0, 64, 48, composed: false);
            using D3D11Renderer second = device.CreateRenderer(0, 48, 32, composed: false);
            Color[] firstBefore = DrawAndRead(first, Red);
            _ = DrawAndRead(second, Blue);

            DeviceLossFaults.FailNextCall();
            first.Draw(Frame(Red), Clear);
            second.Draw(Frame(Blue), Clear);
            second.Resize(40, 40);
            using D3D11Renderer third = device.CreateRenderer(0, 40, 40, composed: false);
            Assert.True(first.IsLost && second.IsLost && third.IsLost);
            time.Advance(TimeSpan.FromMilliseconds(350));

            Assert.False(first.IsLost || second.IsLost || third.IsLost);
            Assert.Equal((40, 40), (second.Width, second.Height));
            using var alone = D3D11Renderer.CreateOffscreen(40, 40);
            alone.Draw(Frame(Blue), Clear);
            Assert.Equal(firstBefore, DrawAndRead(first, Red));
            Assert.Equal(alone.CaptureFrame(), DrawAndRead(second, Blue));
            Assert.Equal(alone.CaptureFrame(), DrawAndRead(third, Blue));
        });

    /// <summary>
    /// The host's code that throws for one renderer, when the device is lost or made again, is reported, and the other renderers are
    /// still told: one window's failure leaves no other window unpainted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two offscreen renderers of the shared device on WARP, with a test clock; the host's callbacks of a loss and of the return
    ///   record each renderer and throw for the first; the reports are recorded.
    ///
    /// Steps:
    /// - Lose the device in a frame of the first. Advance the clock by 350 ms.
    ///
    /// Expected:
    /// - Both renderers were told of the loss and of the return, in their order, and both are made again. Two reports came, the
    ///   exceptions thrown for the first, from the window's host.
    /// </remarks>
    [Fact]
    public void HostCodeThatThrowsForOneRenderer_IsReported_AndTheOthersAreStillTold() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer first = device.CreateRenderer(0, 64, 48, composed: false);
            using D3D11Renderer second = device.CreateRenderer(0, 48, 32, composed: false);
            var lost = new List<D3D11Renderer>();
            var recreated = new List<D3D11Renderer>();
            var thrown = new List<Exception>();
            device.RendererLost = renderer => Record(lost, renderer);
            device.RendererRecreated = renderer => Record(recreated, renderer);
            var reports = new List<ErrorReport>();
            Action<ErrorReport> handler = ErrorReporting.Handler;
            ErrorReporting.Handler = reports.Add;
            try
            {
                Lose(first, DXGI.DXGI_ERROR_DEVICE_RESET);
                time.Advance(D3D11SharedDevice.FirstWait);

                Assert.Equal([first, second], lost);
                Assert.Equal([first, second], recreated);
                Assert.False(first.IsLost || second.IsLost);
                Assert.Equal(thrown, reports.Select(report => report.Exception));
                Assert.Equal(2, thrown.Count);
                Assert.All(reports, report => Assert.Equal(ExceptionSource.Window, report.Source));
            }
            finally
            {
                ErrorReporting.Handler = handler;
            }

            void Record(List<D3D11Renderer> told, D3D11Renderer renderer)
            {
                told.Add(renderer);
                if (renderer == first)
                {
                    var exception = new InvalidOperationException("The host's code failed.");
                    thrown.Add(exception);
                    throw exception;
                }
            }
        });

    /// <summary>
    /// The event the driver sets when it removes the device is found by the loop's check, which starts the same recovery; a check of
    /// a device that was not removed changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock.
    ///
    /// Steps:
    /// - Run the loop's check with no event set. Ring the event of a loss with the reason DEVICE_HUNG, wait for it with no timeout,
    ///   and run the check. Advance the clock by 350 ms.
    ///
    /// Expected:
    /// - The first check leaves the renderer drawing. The event is set; after the check the renderer is lost, and the device has a
    ///   new event after 350 ms, when the renderer is made again.
    /// </remarks>
    [Fact]
    public void LossEvent_FoundByTheLoop_StartsTheRecovery() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            device.LossEventSignaled();
            Assert.False(renderer.IsLost);
            HANDLE before = device.LossEvent;

            DeviceLossFaults.RingLossEvent(device, DXGI.DXGI_ERROR_DEVICE_HUNG);
            Assert.Equal(WAIT.WAIT_OBJECT_0, WaitForSingleObject(before, 0));
            device.LossEventSignaled();
            Assert.True(renderer.IsLost);
            Assert.Equal(HANDLE.NULL, device.LossEvent);
            time.Advance(TimeSpan.FromMilliseconds(350));

            Assert.False(renderer.IsLost);
            Assert.NotEqual(HANDLE.NULL, device.LossEvent);
        });

    /// <summary>
    /// Five tries that fail on WARP, the first 0.35 s after the loss and each next 0.1 s after the one before, end the recovery: the
    /// exception is reported and handed to the host, and no renderer draws again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock; the creation hook makes the next five renderers on
    ///   WARP fail; the error handler records its reports.
    ///
    /// Steps:
    /// - Lose the device in a frame. Advance the clock by 350 ms, then four times by 100 ms, reading the failed tries after each.
    ///
    /// Expected:
    /// - The failed tries are 1, 2, 3, 4, and 5. Before the fifth nothing ended; after it the host was handed a
    ///   <see cref="GpuDeviceLostException"/>, which was reported from the window, the device has ended, and the renderer stays
    ///   lost.
    /// </remarks>
    [Fact]
    public void FiveFailedTriesOnWarp_EndTheRecovery() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            GpuDeviceLostException? ended = null;
            device.Ended = exception => ended = exception;
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            var reports = new List<ErrorReport>();
            Action<ErrorReport> handler = ErrorReporting.Handler;
            ErrorReporting.Handler = reports.Add;
            try
            {
                RendererCreationFaults.Fail(hardware: 0, warp: 5);
                DeviceLossFaults.FailNextCall();
                renderer.Draw(Frame(Red), Clear);
                var tries = new List<int>();
                time.Advance(D3D11SharedDevice.FirstWait);
                tries.Add(device.FailedTries);
                for (int i = 0; i < 4; i++)
                {
                    Assert.Null(ended);
                    time.Advance(D3D11SharedDevice.Between);
                    tries.Add(device.FailedTries);
                }

                Assert.Equal([1, 2, 3, 4, 5], tries);
                Assert.NotNull(ended);
                Assert.True(device.HasEnded);
                Assert.True(renderer.IsLost);
                ErrorReport report = Assert.Single(reports);
                Assert.Same(ended, report.Exception);
                Assert.Equal(ExceptionSource.Window, report.Source);
            }
            finally
            {
                ErrorReporting.Handler = handler;
                RendererCreationFaults.Fail(0, 0);
            }
        });

    /// <summary>
    /// Five tries that fail on the hardware's device go on with WARP 0.1 s after the fifth, which makes the renderer again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of a shared device on the "hardware", a WARP device that calls itself the hardware's; a test clock;
    ///   the creation hook makes the next five renderers on the hardware fail.
    ///
    /// Steps:
    /// - Lose the device in a frame. Advance the clock by 350 ms and four times by 100 ms; then by 100 ms once more.
    ///
    /// Expected:
    /// - The renderer drew on the hardware before. After the five failed tries it is still lost; 100 ms later it is made again on
    ///   WARP, and nothing ended.
    /// </remarks>
    [Fact]
    public void FiveFailedTriesOnTheHardware_GoOnWithWarp() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: false, time) { CreateHardware = D3D11DeviceResources.CreateWarpAsHardware };
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            Assert.False(renderer.IsWarp);
            try
            {
                RendererCreationFaults.Fail(hardware: 5, warp: 0);
                DeviceLossFaults.FailNextCall();
                renderer.Draw(Frame(Red), Clear);
                time.Advance(D3D11SharedDevice.FirstWait + (4 * D3D11SharedDevice.Between));
                Assert.Equal(5, device.FailedTries);
                Assert.True(renderer.IsLost);
                time.Advance(D3D11SharedDevice.Between);

                Assert.False(renderer.IsLost);
                Assert.True(renderer.IsWarp);
                Assert.False(device.HasEnded);
            }
            finally
            {
                RendererCreationFaults.Fail(0, 0);
            }
        });

    /// <summary>
    /// More than five losses on the hardware for DEVICE_HUNG or DRIVER_INTERNAL_ERROR, each within 10 s of the one before, leave the
    /// process on WARP; five, or losses 10 s apart, do not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of a shared device on the "hardware", with a test clock.
    ///
    /// Steps:
    /// - Five times: lose the device in a frame with the reason DEVICE_HUNG, advance by 11 s. Then five times: lose it with the
    ///   reasons DEVICE_HUNG and DRIVER_INTERNAL_ERROR in turn, advance by 350 ms. Then once more.
    ///
    /// Expected:
    /// - After the losses 11 s apart and after the five close ones, the renderer is on the hardware. After the sixth close one it
    ///   is made again on WARP and the device is on WARP only.
    /// </remarks>
    [Fact]
    public void MoreThanFiveHangsWithin10Seconds_LeaveTheProcessOnWarp() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: false, time) { CreateHardware = D3D11DeviceResources.CreateWarpAsHardware };
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            for (int i = 0; i < 5; i++)
            {
                Lose(renderer, DXGI.DXGI_ERROR_DEVICE_HUNG);
                time.Advance(TimeSpan.FromSeconds(11));
            }

            Assert.False(renderer.IsWarp);
            for (int i = 0; i < 5; i++)
            {
                Lose(renderer, i % 2 == 0 ? DXGI.DXGI_ERROR_DEVICE_HUNG : DXGI.DXGI_ERROR_DRIVER_INTERNAL_ERROR);
                time.Advance(D3D11SharedDevice.FirstWait);
            }

            Assert.False(renderer.IsWarp);
            Assert.False(device.WarpOnly);
            Lose(renderer, DXGI.DXGI_ERROR_DEVICE_HUNG);
            time.Advance(D3D11SharedDevice.FirstWait);

            Assert.True(device.WarpOnly);
            Assert.True(renderer.IsWarp);
            Assert.False(renderer.IsLost);
        });

    /// <summary>
    /// On WARP, more than five losses of any reason, each within 10 s of the one before, end the recovery; five do not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock; the error handler records its reports.
    ///
    /// Steps:
    /// - Five times: lose the device in a frame with the reason DEVICE_REMOVED and advance by 350 ms. Then once more.
    ///
    /// Expected:
    /// - After five, the renderer was made again each time and nothing ended. The sixth ends at once: the host was handed the
    ///   exception and no try is made.
    /// </remarks>
    [Fact]
    public void MoreThanFiveLossesOnWarpWithin10Seconds_EndTheRecovery() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            GpuDeviceLostException? ended = null;
            device.Ended = exception => ended = exception;
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            Action<ErrorReport> handler = ErrorReporting.Handler;
            ErrorReporting.Handler = static _ => { };
            try
            {
                for (int i = 0; i < 5; i++)
                {
                    Lose(renderer, DXGI.DXGI_ERROR_DEVICE_REMOVED);
                    time.Advance(D3D11SharedDevice.FirstWait);
                }

                Assert.Equal((5, false, false), (device.Recoveries, renderer.IsLost, device.HasEnded));
                Lose(renderer, DXGI.DXGI_ERROR_DEVICE_REMOVED);

                Assert.NotNull(ended);
                Assert.True(device.HasEnded);
                Assert.Null(time.UntilNextTimer());
            }
            finally
            {
                ErrorReporting.Handler = handler;
            }
        });

    /// <summary>
    /// On a WARP that the GPU's failure chose, the change of the adapters takes the renderers back to the hardware at once, when its
    /// device can be made, with the same picture; a WARP the app asked for waits for no change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of a shared device with no hardware device, so on WARP, that drew a frame; the frame is read.
    ///
    /// Steps:
    /// - Run the check of the adapters with no hardware device. Let the "hardware" be made (a WARP device that calls itself the
    ///   hardware's), set the event of a change of the adapters, wait for it with no timeout, and run the check. Draw the frame
    ///   again. Make a shared device on WARP the app asked for.
    ///
    /// Expected:
    /// - The first check leaves the renderer on WARP. After the second, the renderer is on the hardware with no wait, not lost, and
    ///   draws the same frame; an external surface was told Lost once; the device went back once and waits for the adapters no longer. The device on the app's WARP has no
    ///   event of the adapters.
    /// </remarks>
    [Fact]
    public void AdaptersChanged_OnAWarpTheGpuChose_GoesBackToTheHardware() =>
        ui.Invoke(() =>
        {
            using var device = new D3D11SharedDevice(useWarp: false, new TestTime()) { CreateHardware = static _ => null };
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            Assert.True(renderer.IsWarp);
            Color[] before = DrawAndRead(renderer, Red);
            ExternalSurface.AddTarget(renderer);
            using var surface = new ExternalSurface();
            int told = 0;
            surface.Lost += () => told++;
            HANDLE adapters = device.AdaptersChangedEvent;
            Assert.NotEqual(HANDLE.NULL, adapters);
            device.AdaptersChanged();
            Assert.True(renderer.IsWarp);
            Assert.Equal(0, told);

            device.CreateHardware = D3D11DeviceResources.CreateWarpAsHardware;
            device.RingAdaptersChangedForTest();
            Assert.Equal(WAIT.WAIT_OBJECT_0, WaitForSingleObject(adapters, 0));
            device.AdaptersChanged();

            Assert.False(renderer.IsWarp);
            Assert.False(renderer.IsLost);
            Assert.Equal((1, 1), (device.ReturnsToHardware, told));
            ExternalSurface.RemoveTarget(renderer);
            Assert.Equal(HANDLE.NULL, device.AdaptersChangedEvent);
            Assert.Equal(before, DrawAndRead(renderer, Red));
            using var asked = new D3D11SharedDevice(useWarp: true, new TestTime());
            using D3D11Renderer onWarp = asked.CreateRenderer(0, 64, 48, composed: false);
            Assert.Equal(HANDLE.NULL, asked.AdaptersChangedEvent);
        });

    /// <summary>
    /// A frame of a renderer of the shared device with no loss allocates nothing: the check of the fault hook and the catch of a
    /// loss cost no allocation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP that drew the frame once.
    ///
    /// Steps:
    /// - Draw and present the same frame 100 times.
    ///
    /// Expected:
    /// - No byte is allocated.
    /// </remarks>
    [Fact]
    public void Frame_WithNoLoss_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var device = new D3D11SharedDevice(useWarp: true, new TestTime());
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            DisplayList list = Frame(Red);
            _ = DrawAndRead(renderer, Red);
            PerformanceAssert.DoesNotAllocate(100, _ =>
            {
                renderer.Draw(list, Clear);
                renderer.Present();
            });
        });

    /// <summary>
    /// The GPU's times go on over a loss with the number of their draw, the dropped one counted too, and a renderer made again after
    /// the measuring stopped does not start it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock, that measures and drew two frames.
    ///
    /// Steps:
    /// - Lose the device in the third frame, and draw a fourth while it is lost. Advance the clock by 350 ms. Draw a fifth, read it
    ///   back, and wait for its time. Stop measuring, lose the device in a frame, and advance the clock by 350 ms.
    ///
    /// Expected:
    /// - The first time after the loss is that of draw 4, from 0. After the stop, the renderer made again measures nothing.
    /// </remarks>
    [Fact]
    public void MeasureGpu_GoesOnOverALoss_UntilItIsStopped() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            IRenderTarget target = renderer;
            target.MeasureGpu(true);
            _ = DrawAndRead(renderer, Red);
            _ = DrawAndRead(renderer, Red);

            Lose(renderer, DXGI.DXGI_ERROR_DEVICE_HUNG);
            renderer.Draw(Frame(Red), Clear);
            time.Advance(TimeSpan.FromMilliseconds(350));
            Assert.False(renderer.IsLost);
            _ = DrawAndRead(renderer, Red);
            int draw = -1;
            Assert.True(SpinWait.SpinUntil(() => target.TryReadGpu(out draw, out _), TimeSpan.FromSeconds(10)));

            Assert.Equal(4, draw);

            target.MeasureGpu(false);
            Lose(renderer, DXGI.DXGI_ERROR_DEVICE_HUNG);
            time.Advance(TimeSpan.FromMilliseconds(350));

            Assert.False(renderer.IsLost);
            Assert.False(renderer.MeasuresFrames);
        });

    /// <summary>
    /// After a loss, every renderer draws its glyphs right from the one atlas the windows share: the textures made again take the pages
    /// from the atlas, also those of glyphs that were sent before the loss, and those another renderer's frame rasterized while lost.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two offscreen renderers of the shared device on WARP, with a test clock, one atlas, and the test font. The first drew "H日", the
    ///   second "日W".
    ///
    /// Steps:
    /// - Make the next checked call fail, and draw the first's frame. Write a list with the new glyph "語" and draw it with the second,
    ///   which drops it. Advance the clock by 350 ms. Draw the first's frame with the second and the list of "語" with the first.
    ///
    /// Expected:
    /// - Both frames are equal to those a renderer of the size that was never lost draws from an atlas of its own.
    /// </remarks>
    [Fact]
    public void LossWithASharedAtlas_EveryRendererDrawsItsGlyphsAfter() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer first = device.CreateRenderer(0, 120, 60, composed: false);
            using D3D11Renderer second = device.CreateRenderer(0, 120, 60, composed: false);
            using var alone = D3D11Renderer.CreateOffscreen(120, 60);
            using var font = new Font(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf")));
            using var shaper = new TextShaper();
            using var rasterizer = new DirectWriteGlyphRasterizer();
            using var atlas = new GlyphAtlas(rasterizer);
            using var aloneAtlas = new GlyphAtlas(rasterizer);
            first.Draw(Write(atlas, "H日"), Clear, atlas);
            second.Draw(Write(atlas, "日W"), Clear, atlas);

            DeviceLossFaults.FailNextCall();
            first.Draw(Write(atlas, "H日"), Clear, atlas);
            Assert.True(first.IsLost && second.IsLost);
            DisplayList written = Write(atlas, "語");
            second.Draw(written, Clear, atlas);
            time.Advance(TimeSpan.FromMilliseconds(350));
            Assert.False(first.IsLost || second.IsLost);

            Assert.Equal(DrawAlone("H日"), Read(second, Write(atlas, "H日")));
            Assert.Equal(DrawAlone("語"), Read(first, written));

            DisplayList Write(GlyphAtlas glyphs, string text)
            {
                glyphs.BeginFrame();
                var list = new DisplayList();
                _ = list.DrawText(shaper.Shape(font, text, TextLanguage.FromTag("ja")), font, 32, glyphs, 10, 40, Red);
                list.ResolveGlyphs(glyphs);
                return list;
            }

            Color[] Read(D3D11Renderer renderer, DisplayList list)
            {
                renderer.Draw(list, Clear, atlas);
                return renderer.CaptureFrame();
            }

            Color[] DrawAlone(string text)
            {
                alone.Draw(Write(aloneAtlas, text), Clear, aloneAtlas);
                return alone.CaptureFrame();
            }
        });

    /// <summary>
    /// A frame read back for the developer tools that finds the loss gives no picture and starts the recovery, and none is given while
    /// the device is lost.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An offscreen renderer of the shared device on WARP, with a test clock, that drew a frame.
    ///
    /// Steps:
    /// - Make the next checked call fail, and read the frame back; read again. Advance the clock by 350 ms, draw, and read.
    ///
    /// Expected:
    /// - No picture twice, and the renderer is lost. Made again, the picture of the frame.
    /// </remarks>
    [Fact]
    public void ReadBack_FindsTheLoss_AndGivesNoPicture() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var device = new D3D11SharedDevice(useWarp: true, time);
            using D3D11Renderer renderer = device.CreateRenderer(0, 64, 48, composed: false);
            IRenderTarget target = renderer;
            Color[] before = DrawAndRead(renderer, Red);

            DeviceLossFaults.FailNextCall();
            Assert.Null(target.ReadBack(out _, out _));
            Assert.True(renderer.IsLost);
            Assert.Null(target.ReadBack(out _, out _));
            time.Advance(TimeSpan.FromMilliseconds(350));

            _ = DrawAndRead(renderer, Red);
            Assert.Equal(before, target.ReadBack(out _, out _));
        });

    private static void Lose(D3D11Renderer renderer, int reason)
    {
        DeviceLossFaults.FailNextCall(DXGI.DXGI_ERROR_DEVICE_REMOVED, reason);
        renderer.Draw(Frame(Red), Clear);
        Assert.True(renderer.IsLost);
    }

    private static Color[] DrawAndRead(D3D11Renderer renderer, Color color)
    {
        renderer.Draw(Frame(color), Clear);
        return renderer.CaptureFrame();
    }

    // A 16 x 16 rectangle cut by a clip of its size with a path in it, a group at half the opacity of two rectangles, and a path outside.
    private static DisplayList Frame(Color color)
    {
        var list = new DisplayList();
        list.PushClip(4, 0, 16, 16, default);
        list.FillRect(4, 0, 32, 32, color);
        list.FillPath(Triangle, Blue);
        list.Pop();
        list.PushOpacity(0.5f);
        list.FillRect(4, 20, 16, 8, color);
        list.FillRect(8, 20, 4, 8, color);
        list.Pop();
        list.FillRect(30, 30, 10, 10, Blue);
        list.PushTransform(System.Numerics.Matrix3x2.CreateTranslation(24, 0));
        list.FillPath(Triangle, color);
        list.Pop();
        list.FillPath(Corner, color);
        return list;
    }
}
