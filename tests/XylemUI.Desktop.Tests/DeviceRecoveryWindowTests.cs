using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The Windows host's side of the recovery from a lost device (roadmap row R1, design §5.0.2, "作り直しの時と回数" and "作り直す形"):
// the loop's wait finds the driver's event, the window's frames stop until the renderer is made again, and then the window draws
// once, on the new swap chain's clock. A hidden window of the host's path (XylemApp.OpenWindow) on WARP, whose device's clock the
// test advances; the fault hooks ring the event without touching the GPU (DeviceLossFaults).
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class DeviceRecoveryWindowTests(UiThreadFixture ui)
{
    private static readonly Color Before = Color.FromRgb(0x336699);
    private static readonly Color Changed = Color.FromRgb(0xCC2020);

    /// <summary>
    /// The event of a loss ends the loop's wait and loses the window's renderer; the frames the window asks for meanwhile do not
    /// run; when the renderer is made again, the window draws once, with the change made while it was lost, and its frames go on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window of the host's path on WARP, whose device has a test clock; its tree's root is painted a color and drawn.
    ///
    /// Steps:
    /// - Ring the device's event of a loss and run the loop until the renderer is lost.
    /// - Paint the root another color, and run the loop through five rounds of posted work.
    /// - Advance the device's clock by 350 ms. Run the loop until a frame is presented, then through five rounds of posted work.
    ///   Read the frame back.
    /// - Paint the root the first color again and run the loop until a frame is presented.
    ///
    /// Expected:
    /// - The loop waited for the device's event, and the wait ended with the renderer lost and giving no waitable object. No frame
    ///   was presented while lost, and the window asked the scheduler for none.
    /// - After 350 ms the renderer is made again, and the loop waits for the new device's event. One frame was presented, with the
    ///   second color, and no frame is pending after it.
    /// - The next change is drawn as before the loss: the loop waits on the new swap chain's object without a failure.
    /// </remarks>
    [Fact]
    public void LossEvent_StopsTheWindowsFrames_AndTheReturnDrawsOnce() =>
        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var window = new TestWindow(Box, new WindowOptions("recovery", 160, 120), useWarp: true, host: new TestHost(true, time: time));
            D3D11SharedDevice device = window.Host.Graphics.Device;
            D3D11Renderer renderer = window.Host.Window!.Renderer;
            Win32FrameClocks clocks = Win32MessageLoop.Clocks;
            PaintAndPresent(window, Before);
            Assert.Equal(device.LossEvent, clocks.DeviceLossEvent);

            DeviceLossFaults.RingLossEvent(device);
            Run(() => renderer.IsLost);
            Assert.Equal(0, renderer.FrameLatencyWaitableObject);
            int presents = window.Frames.PresentCount;
            window.Tree.SetBackground(window.Tree.Root, new Paint(Changed));
            RunRounds(5);
            Assert.Equal(presents, window.Frames.PresentCount);
            Assert.False(window.Scheduler.HasPendingFrame);

            time.Advance(D3D11SharedDevice.FirstWait);
            Assert.False(renderer.IsLost);
            Assert.NotEqual(0, renderer.FrameLatencyWaitableObject);
            Assert.Equal(device.LossEvent, clocks.DeviceLossEvent);
            Run(() => window.Frames.PresentCount > presents);
            RunRounds(5);
            Assert.Equal(presents + 1, window.Frames.PresentCount);
            Assert.False(window.Scheduler.HasPendingFrame);
            Assert.All(renderer.CaptureFrame(), pixel => Assert.Equal(Changed, pixel));

            PaintAndPresent(window, Before);
            Assert.All(renderer.CaptureFrame(), pixel => Assert.Equal(Before, pixel));
        });

    /// <summary>
    /// A window opened with Mica while the device is lost keeps Mica, and shows it when its renderer is made again with a
    /// composition swap chain.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows draws the system backdrop (build 22621 or later). A hidden window of the host's path on WARP, whose device has a
    ///   test clock; its device is lost.
    ///
    /// Steps:
    /// - Open a second window with Mica. Advance the device's clock by 350 ms.
    ///
    /// Expected:
    /// - While lost, the second window's renderer is lost, and the window, its Win32 window, and its surface use Mica. After 350 ms
    ///   its renderer has a composition swap chain, and the three still use Mica.
    /// </remarks>
    [Fact]
    public void MicaWindow_OpenedWhileTheDeviceIsLost_ShowsMicaWhenTheRendererIsMadeAgain()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
        {
            Assert.Skip("Windows draws the system backdrop from build 22621 on.");
        }

        ui.Invoke(() =>
        {
            var time = new TestTime();
            using var first = new TestWindow(Box, new WindowOptions("recovery", 160, 120), useWarp: true, host: new TestHost(true, time: time));
            D3D11SharedDevice device = first.Host.Graphics.Device;
            DeviceLossFaults.RingLossEvent(device);
            device.LossEventSignaled();
            using var text = new TextContext(first.Host.Fonts);

            using WindowCore second = XylemApp.OpenWindow(
                first.Host,
                text,
                Box,
                new WindowOptions("recovery with Mica", 160, 120) { Backdrop = WindowBackdrop.Mica },
                show: false
            );
            Win32PlatformWindow window = first.Host.Window!;
            Assert.True(window.Renderer.IsLost);
            Assert.True(window.UsesMica && window.Window.UsesMica && second.Surface.UsesMica);

            time.Advance(D3D11SharedDevice.FirstWait);

            Assert.False(window.Renderer.IsLost);
            Assert.True(window.Renderer.IsComposed);
            Assert.True(window.UsesMica && window.Window.UsesMica && second.Surface.UsesMica);
        });
    }

    private static void PaintAndPresent(TestWindow window, Color color)
    {
        int presents = window.Frames.PresentCount;
        window.Tree.SetBackground(window.Tree.Root, new Paint(color));
        Run(() => window.Frames.PresentCount > presents);
    }

    private static void Run(Func<bool> isDone)
    {
        using var watchdog = new LoopWatchdog();
        LoopTestHelpers.RunLoop(watchdog, isDone, static () => { });
        Assert.False(watchdog.Expired);
    }

    // Runs the loop until work posted to it ran this many times, each posted by the one before: the loop waits between them.
    private static void RunRounds(int rounds)
    {
        int ran = 0;
        _ = Win32MessageLoop.Dispatcher;
        using var watchdog = new LoopWatchdog();
        LoopTestHelpers.RunLoop(watchdog, () => ran == rounds, () => Win32MessageLoop.PostFromAnyThread(Next, null));
        Assert.False(watchdog.Expired);

        void Next(object? state)
        {
            if (++ran < rounds)
            {
                Win32MessageLoop.PostFromAnyThread(Next, null);
            }
        }
    }
}
