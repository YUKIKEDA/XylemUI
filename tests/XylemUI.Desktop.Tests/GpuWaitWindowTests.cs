using System.Diagnostics;
using XylemUI.Platform.Windows;
using XylemUI.Rendering.D3D11;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The UI thread while the GPU is slower than the frames (row R2, design §2.11, "GPU を待つ間も UI スレッドを止めない", "測ること"): a
// hidden window of the host's path on WARP draws a list that keeps the GPU over 100 ms a frame, and the work posted to the loop
// meanwhile runs at once. With the wait turned off, the thread stops inside Present and the same work waits.
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class GpuWaitWindowTests(UiThreadFixture ui)
{
    // The longest a posted callback may wait while the GPU draws (design §2.11, "測ること"), and the GPU time a frame must take.
    private const double MostDelayMilliseconds = 10;
    private const double HeavyFrameMilliseconds = 100;

    private static readonly Color Translucent = new(0x20, 0x40, 0x80, 0x10);

    /// <summary>
    /// While each frame keeps the GPU over 100 ms, the callbacks posted to the loop run within 10 ms, as the presents wait for the
    /// GPU with the messages; with the wait turned off, the thread stops inside <c>Present</c> and a callback waits longer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window of the host's path on WARP, 400 x 300, whose root draws a number of translucent rectangles over its whole
    ///   box, and measures its frames' GPU time.
    ///
    /// Steps:
    /// - Double the rectangles until a frame's GPU time is over 100 ms.
    /// - Post a chain of callbacks, each of which changes the root's color (a new frame) and posts the next, and run the loop
    ///   until 5 more frames are presented; record how long each callback waited from its post.
    /// - Turn the wait off, and do the same.
    ///
    /// Expected:
    /// - With the wait, the presents waited for the GPU, and no callback waited 10 ms or more.
    /// - Without it, no present waited, and a callback waited 10 ms or more.
    /// </remarks>
    [Fact]
    public void HeavyGpuFrames_PostedWorkRunsWithin10ms_AndWaitsWithoutTheWait() =>
        ui.Invoke(() =>
        {
            int rectangles = 500;
            using var window = new TestWindow(
                () =>
                    Box()
                        .Width(400)
                        .Height(300)
                        .Draw(
                            (context, bounds) =>
                            {
                                for (int i = 0; i < rectangles; i++)
                                {
                                    context.FillRect(0, 0, bounds.Width, bounds.Height, Translucent);
                                }
                            }
                        ),
                new WindowOptions("gpu wait", 400, 300),
                useWarp: true
            );
            D3D11Renderer renderer = window.Host.Window!.Renderer;
            renderer.StartMeasuringFrames();
            Calibrate(window, renderer, ref rectangles);

            double withWait = Measure(window, out long waits);
            Assert.True(waits > 0, "No present waited for the GPU.");
            Assert.True(withWait < MostDelayMilliseconds, $"A callback waited {withWait:F1} ms with the wait, with {rectangles} rectangles.");

            Win32FrameScheduler.WaitsForGpu = false;
            try
            {
                double withoutWait = Measure(window, out long waitsWithout);
                Assert.Equal(0, waitsWithout);
                Assert.True(withoutWait >= MostDelayMilliseconds, $"A callback waited {withoutWait:F1} ms at most without the wait.");
            }
            finally
            {
                Win32FrameScheduler.WaitsForGpu = true;
            }
        });

    // Doubles the rectangles until a frame's GPU time, read once the GPU finished it, is over HeavyFrameMilliseconds.
    private static void Calibrate(TestWindow window, D3D11Renderer renderer, ref int rectangles)
    {
        for (int round = 0; round < 8; round++)
        {
            Repaint(window, round);
            double gpu = 0;
            using var watchdog = new LoopWatchdog();
            long start = Stopwatch.GetTimestamp();
            LoopTestHelpers.RunLoop(
                watchdog,
                () => renderer.TryReadGpuMilliseconds(out gpu) || Stopwatch.GetElapsedTime(start).TotalSeconds > 3,
                static () => Win32MessageLoop.Wake()
            );
            Assert.False(watchdog.Expired);
            if (gpu > HeavyFrameMilliseconds)
            {
                return;
            }

            rectangles *= 2;
        }

        Assert.Fail($"The GPU time of a frame stayed under {HeavyFrameMilliseconds} ms with {rectangles} rectangles.");
    }

    // Runs the chain of posted callbacks until 5 frames are presented, and returns the longest a callback waited from its post,
    // with the presents that waited for the GPU meanwhile.
    private static double Measure(TestWindow window, out long waits)
    {
        int presents = window.Frames.PresentCount;
        long waitsBefore = window.Scheduler.GpuWaits;
        double longest = 0;
        long posted = 0;
        int ticks = 0;
        bool done = false;
        SendOrPostCallback? tick = null;
        tick = _ =>
        {
            if (done)
            {
                return;
            }

            longest = Math.Max(longest, Stopwatch.GetElapsedTime(posted).TotalMilliseconds);
            Repaint(window, ++ticks);
            posted = Stopwatch.GetTimestamp();
            Win32MessageLoop.PostFromAnyThread(tick!, null);
        };

        using var watchdog = new LoopWatchdog();
        LoopTestHelpers.RunLoop(
            watchdog,
            () => done = window.Frames.PresentCount >= presents + 5,
            () =>
            {
                posted = Stopwatch.GetTimestamp();
                Win32MessageLoop.PostFromAnyThread(tick, null);
            }
        );
        done = true;
        Assert.False(watchdog.Expired);
        waits = window.Scheduler.GpuWaits - waitsBefore;
        return longest;
    }

    // A change that asks for a frame which draws every rectangle again.
    private static void Repaint(TestWindow window, int round) =>
        window.Tree.SetBackground(window.Tree.Root, new Paint(round % 2 == 0 ? Color.FromRgb(0x202020) : Color.FromRgb(0x303030)));
}
