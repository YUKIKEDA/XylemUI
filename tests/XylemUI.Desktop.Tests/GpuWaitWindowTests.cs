using System.Diagnostics;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Text;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The UI thread while the GPU is slower than the frames (row R2, design §2.11, "GPU を待つ間も UI スレッドを止めない", "測ること"): a
// hidden window of the host's path on WARP, whose renderer is wrapped in a GPU the test makes slow. The wrapper's event of the frame
// presented last is set 100 ms after the present, and a present before then waits for it, as DXGI's Present waits while the GPU
// has not finished the frames queued before. The work posted to the loop meanwhile runs at once; with the wait turned off, the
// thread stops inside Present and the same work waits. A load drawn on WARP is not used: WARP runs on the CPUs the UI thread
// shares, so the GPU time of a list moves with the machine (CI's first run found no list over 100 ms within its 5 s).
[Collection(UiThreadGroup.Name)]
[Trait("Category", "Gpu")]
public sealed class GpuWaitWindowTests(UiThreadFixture ui)
{
    // The longest a posted callback may wait while the GPU draws (design §2.11, "測ること"), and how long the GPU takes a frame.
    private const double MostDelayMilliseconds = 10;
    private const int GpuFrameMilliseconds = 100;

    // The rounds with the wait, of which one must keep every callback within the limit (see the test's remarks).
    private const int Rounds = 3;

    /// <summary>
    /// While each frame keeps the GPU 100 ms, the callbacks posted to the loop run within 10 ms, as the presents wait for the GPU
    /// with the messages; with the wait turned off, the thread stops inside <c>Present</c> and a callback waits longer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A hidden window of the host's path on WARP, 400 x 300, whose renderer is wrapped in the slow GPU (see the class comment).
    ///
    /// Steps:
    /// - Post a chain of callbacks, each of which changes the root's color (a new frame) and posts the next, and run the loop
    ///   until 5 more frames are presented; record how long each callback waited from its post. If a callback waited 10 ms or
    ///   more, do it again, up to 3 times in all.
    /// - Turn the wait off, and do the same once.
    ///
    /// Expected:
    /// - With the wait, in every round the presents waited for the GPU and no present waited inside the wrapper, and in one round
    ///   no callback waited 10 ms or more.
    /// - Without it, no present waited for the GPU, presents waited inside the wrapper, and a callback waited 10 ms or more.
    ///
    /// The rounds are for a stop of this thread that the frames do not cause, and that delays a callback however they wait: a CI run
    /// of PR #2081 (run 51977213901) saw a callback wait 21.1 ms with the wait while no present had waited inside the wrapper
    /// (Issue #2124). A blocking collection of generation 2, which <c>PerformanceAssert</c> makes in the tests that run beside this
    /// one, stops every thread of the process; each round's message gives the GC pauses within it. A wait that does not work fails
    /// every round: its presents wait inside the wrapper, about 100 ms each.
    /// </remarks>
    [Fact]
    public void SlowGpu_PostedWorkRunsWithin10ms_AndWaitsWithoutTheWait() =>
        ui.Invoke(() =>
        {
            SlowGpu? gpu = null;
            var host = new TestHost(useWarp: true, wrapTarget: target => gpu = new SlowGpu(target));
            var window = new TestWindow(() => Box().Width(400).Height(300), new WindowOptions("gpu wait", 400, 300), host: host);
            try
            {
                var rounds = new List<string>();
                double shortest = double.MaxValue;
                for (int round = 0; round < Rounds && shortest >= MostDelayMilliseconds; round++)
                {
                    TimeSpan pausedBefore = GC.GetTotalPauseDuration();
                    int fullBefore = GC.CollectionCount(2);
                    double withWait = Measure(window, gpu!, out long waits, out int blocked);
                    Assert.True(waits > 0, "No present waited for the GPU.");
                    Assert.Equal(0, blocked);
                    rounds.Add(
                        $"{withWait:F1} ms (GC pauses {(GC.GetTotalPauseDuration() - pausedBefore).TotalMilliseconds:F1} ms, "
                            + $"{GC.CollectionCount(2) - fullBefore} of generation 2)"
                    );
                    shortest = Math.Min(shortest, withWait);
                }

                Assert.True(
                    shortest < MostDelayMilliseconds,
                    $"In each round a callback waited 10 ms or more with the wait; the longest wait of each: {string.Join(", ", rounds)}."
                );

                Win32FrameScheduler.WaitsForGpu = false;
                try
                {
                    double withoutWait = Measure(window, gpu!, out long waitsWithout, out int blockedWithout);
                    Assert.Equal(0, waitsWithout);
                    Assert.True(blockedWithout > 0, "No present waited inside Present.");
                    Assert.True(withoutWait >= MostDelayMilliseconds, $"A callback waited {withoutWait:F1} ms at most without the wait.");
                }
                finally
                {
                    Win32FrameScheduler.WaitsForGpu = true;
                }
            }
            finally
            {
                // The window's scheduler lets go of the event when the window closes (TestWindow's disposal); the event after it.
                window.Dispose();
                gpu?.Dispose();
            }
        });

    // Runs the chain of posted callbacks until 5 frames are presented, and returns the longest a callback waited from its post,
    // with the presents that waited for the GPU and the presents that waited inside the wrapper meanwhile.
    private static double Measure(TestWindow window, SlowGpu gpu, out long waits, out int blocked)
    {
        int presents = window.Frames.PresentCount;
        long waitsBefore = window.Scheduler.GpuWaits;
        int blockedBefore = gpu.Blocked;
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
        blocked = gpu.Blocked - blockedBefore;
        return longest;
    }

    // A change that asks for a frame.
    private static void Repaint(TestWindow window, int round) =>
        window.Tree.SetBackground(window.Tree.MainWindow.Root, new Paint(round % 2 == 0 ? Color.FromRgb(0x202020) : Color.FromRgb(0x303030)));

    // The renderer behind a GPU that takes GpuFrameMilliseconds a frame: its event is set that long after each present, and a
    // present waits for the event of the frame before.
    private sealed unsafe class SlowGpu(IRenderTarget inner) : IRenderTarget, IDisposable
    {
        private readonly HANDLE _done = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
        private Timer? _timer;
        private bool _presented;

        // The presents that waited for the frame before.
        public int Blocked { get; private set; }

        public nint LastFrameDoneEvent => _presented ? (nint)_done : 0;

        public void Draw(ReadOnlySpan<DisplayList> lists, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
            inner.Draw(lists, clearColor, atlas, images);

        public void CaptureInto(DisplayList list, ImageHandle image, Color clearColor, GlyphAtlas atlas, TextureCache images) =>
            inner.CaptureInto(list, image, clearColor, atlas, images);

        public PresentResult Present()
        {
            if (WaitForSingleObject(_done, 0) != WAIT.WAIT_OBJECT_0)
            {
                Blocked++;
                Assert.Equal(WAIT.WAIT_OBJECT_0, WaitForSingleObject(_done, 5000));
            }

            PresentResult result = inner.Present();
            _ = ResetEvent(_done);
            _presented = true;
            _timer ??= new Timer(_ => _ = SetEvent(_done));
            _ = _timer.Change(GpuFrameMilliseconds, Timeout.Infinite);
            return result;
        }

        public void Dispose()
        {
            // The timer's callback sets the event: it has ended before the event is closed.
            using var ended = new ManualResetEvent(false);
            if (_timer is not null && _timer.Dispose(ended))
            {
                _ = ended.WaitOne();
            }

            _ = CloseHandle(_done);
        }
    }
}
