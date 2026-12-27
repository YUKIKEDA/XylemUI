using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The present that waits for the GPU (design §2.11, "GPU を待つ間も UI スレッドを止めない", row R2). An event stands in for the swap
// chain's object, another for the GPU's event of the frame presented last, and a fake clock for the counter; the test runs the
// frames and sets the GPU's event itself, so nothing waits but the resize's wait, which the clock makes run out at once.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32FrameSchedulerPresentTests(UiThreadFixture ui)
{
    private static readonly double Tick = Stopwatch.Frequency / 1000.0;

    /// <summary>
    /// When the GPU has finished the frame presented before, the present runs inside the callback, and nothing is waited for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, and a GPU event that is set.
    ///
    /// Steps:
    /// - Run a frame that asks for its present, and then for the next frame.
    ///
    /// Expected:
    /// - The present ran once, inside the frame; no wait for the GPU is counted, and the next frame waits on the swap chain's
    ///   object with its 50 ms timeout.
    /// </remarks>
    [Fact]
    public void GpuDone_PresentsInsideTheCallback() => Run(gpuSet: true, (scheduler, clock, gpu, frame) =>
        {
            frame.AsksNext = true;
            scheduler.RequestFrame(frame.Run);
            scheduler.RunFrame();

            Assert.Equal((1, 1, 0L), (frame.Runs, frame.Presents, scheduler.GpuWaits));
            Assert.False(scheduler.IsPresentWaiting);
            Assert.Equal(
                (clock, Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds),
                (scheduler.WaitHandle, Win32FrameSchedulerTests.Timeout(scheduler))
            );
        });

    /// <summary>
    /// While the GPU has not finished, the frame drawn waits for its present on the GPU's event, for at most 500 ms, and the frame
    /// asked for meanwhile does not run; when the event is set, the present runs, and that frame waits on the swap chain's object.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, and a GPU event that is not set.
    ///
    /// Steps:
    /// - Run a frame that asks for its present and for the next frame.
    /// - Run the scheduler as its loop would with no wait taken (an OS loop's timer), then set the GPU's event and give the
    ///   scheduler the signaled wait.
    ///
    /// Expected:
    /// - After the frame, nothing is presented, a frame is pending, the loop waits on the GPU's event with a 500 ms timeout, and
    ///   the timer does not run.
    /// - The run with no wait presents nothing and runs no frame while the event is not set.
    /// - After the event, the present ran once, the next frame has not run and waits on the swap chain's object, and one wait for
    ///   the GPU and no timeout are counted.
    /// </remarks>
    [Fact]
    public void GpuBusy_WaitsOnTheEventWithTheMessages_ThenPresents() => Run(gpuSet: false, (scheduler, clock, gpu, frame) =>
        {
            frame.AsksNext = true;
            scheduler.RequestFrame(frame.Run);
            scheduler.RunFrame();

            Assert.Equal((1, 0), (frame.Runs, frame.Presents));
            Assert.True(scheduler.HasPendingFrame);
            Assert.True(scheduler.IsPresentWaiting);
            Assert.Equal(gpu, scheduler.WaitHandle);
            Assert.Equal(500u, Win32FrameSchedulerTests.Timeout(scheduler));
            Assert.False(scheduler.IsClockRunning);

            scheduler.RunFrame();
            Assert.Equal((1, 0), (frame.Runs, frame.Presents));

            _ = SetEvent(gpu);
            scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
            Assert.Equal((1, 1), (frame.Runs, frame.Presents));
            Assert.False(scheduler.IsPresentWaiting);
            Assert.True(scheduler.HasPendingFrame);
            Assert.Equal(
                (clock, Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds),
                (scheduler.WaitHandle, Win32FrameSchedulerTests.Timeout(scheduler))
            );
            Assert.Equal((1L, 0L), (scheduler.GpuWaits, scheduler.GpuWaitTimeouts));
        });

    /// <summary>
    /// A GPU event that is not set within 500 ms does not hold the frame longer: the loop's timeout presents it, and so does a run
    /// with no wait taken once the 500 ms have passed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, and a GPU event that is never set.
    ///
    /// Steps:
    /// - Run a frame that asks for its present, and give the scheduler a wait that timed out.
    /// - Run another such frame; run the scheduler with no wait taken 499 ms later, then 501 ms later.
    ///
    /// Expected:
    /// - The timeout presents the first frame, and counts one timeout.
    /// - The run at 499 ms presents nothing; the run at 501 ms presents the second frame, and counts the second timeout.
    /// </remarks>
    [Fact]
    public void GpuEventNotSetIn500ms_PresentsOnTheTimeout() => Run(gpuSet: false, (scheduler, clock, gpu, frame) =>
        {
            scheduler.RequestFrame(frame.Run);
            scheduler.RunFrame();
            scheduler.RunFrame(WAIT.WAIT_TIMEOUT);
            Assert.Equal((1, 1L), (frame.Presents, scheduler.GpuWaitTimeouts));

            scheduler.RequestFrame(frame.Run);
            scheduler.RunFrame();
            long start = scheduler.Now();
            scheduler.Now = () => start + (long)(499 * Tick);
            scheduler.RunFrame();
            Assert.Equal(1, frame.Presents);

            scheduler.Now = () => start + (long)(501 * Tick);
            scheduler.RunFrame();
            Assert.Equal((2, 2L), (frame.Presents, scheduler.GpuWaitTimeouts));
        });

    /// <summary>
    /// A present that waited and did not show the frame (the window was occluded) does not count as a present: the next frame waits
    /// on the 16 ms timer, as after a frame that did not present.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, a GPU event that is not set, and a present that does not call FramePresented.
    ///
    /// Steps:
    /// - Run a frame that asks for its present and for the next frame; set the GPU's event and give the signaled wait.
    ///
    /// Expected:
    /// - The next frame waits on a handle other than the swap chain's object, with no timeout, and the timer runs.
    /// </remarks>
    [Fact]
    public void WaitedPresentThatDidNotShow_NextFrameWaitsOnTheTimer() => Run(gpuSet: false, (scheduler, clock, gpu, frame) =>
        {
            frame.Shows = false;
            frame.AsksNext = true;
            scheduler.RequestFrame(frame.Run);
            scheduler.RunFrame();
            _ = SetEvent(gpu);
            scheduler.RunFrame(WAIT.WAIT_OBJECT_0);

            Assert.Equal(1, frame.Presents);
            Assert.NotEqual(clock, scheduler.WaitHandle);
            Assert.Equal((INFINITE, true), (Win32FrameSchedulerTests.Timeout(scheduler), scheduler.IsClockRunning));
        });

    /// <summary>
    /// The synchronous resize path drops a frame that waits for its present; inside it, a present waits for the GPU in place, for
    /// what is left of 100 ms from the size message, and past that the frame is not presented and the path is told.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, and a GPU event that is not set.
    ///
    /// Steps:
    /// - Run a frame that asks for its present and for the next frame; start a resize.
    /// - 100 ms after the resize's start, ask for a present from outside any callback (the resize's frame); end the resize.
    /// - Start another resize, set the GPU's event, ask for a present, and end the resize.
    ///
    /// Expected:
    /// - The resize's start drops the waiting present without running it, and the frame asked for waits on the swap chain's object.
    /// - The resize's present does not run; its end says that a frame was given up, and one dropped frame is counted.
    /// - In the second resize, the present runs at once, and its end says that no frame was given up.
    /// </remarks>
    [Fact]
    public void Resize_DropsTheWaitingPresent_AndGivesUpAfter100ms() => Run(gpuSet: false, (scheduler, clock, gpu, frame) =>
        {
            frame.AsksNext = true;
            scheduler.RequestFrame(frame.Run);
            scheduler.RunFrame();
            Assert.True(scheduler.IsPresentWaiting);

            long start = scheduler.Now();
            scheduler.BeginResize();
            Assert.False(scheduler.IsPresentWaiting);
            Assert.Equal(clock, scheduler.WaitHandle);

            int resizePresents = 0;
            scheduler.Now = () => start + (long)(Win32FrameScheduler.ResizeWaitLimitMilliseconds * Tick);
            scheduler.RequestPresent((nint)gpu, () => resizePresents++);
            Assert.Equal(0, frame.Presents);
            Assert.Equal(0, resizePresents);
            Assert.True(scheduler.EndResize());
            Assert.Equal(1L, scheduler.ResizeFramesDropped);

            scheduler.BeginResize();
            _ = SetEvent(gpu);
            scheduler.RequestPresent((nint)gpu, () => resizePresents++);
            Assert.Equal(1, resizePresents);
            Assert.False(scheduler.EndResize());
        });

    /// <summary>
    /// A new clock (a swap chain that replaced the one before, or a device that was lost) drops a frame that waits for its present,
    /// and the frame asked for meanwhile waits on the new clock.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, a GPU event that is not set, and another event for the new clock.
    ///
    /// Steps:
    /// - Run a frame that asks for its present and for the next frame; give the scheduler the other clock. Set the GPU's event, and
    ///   give the scheduler the new clock's signal.
    ///
    /// Expected:
    /// - The present waits before the change and not after it; the loop waits on the new clock with its 50 ms timeout.
    /// - After the signal, the next frame ran and presented; the dropped present never ran.
    /// </remarks>
    [Fact]
    public void NewClock_DropsTheWaitingPresent() => Run(gpuSet: false, (scheduler, clock, gpu, frame) =>
        {
            HANDLE next = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            Assert.NotEqual(HANDLE.NULL, next);
            try
            {
                frame.AsksNext = true;
                scheduler.RequestFrame(frame.Run);
                scheduler.RunFrame();
                Assert.True(scheduler.IsPresentWaiting);

                scheduler.SetFrameClock(next);
                Assert.False(scheduler.IsPresentWaiting);
                Assert.Equal(
                    (next, Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds),
                    (scheduler.WaitHandle, Win32FrameSchedulerTests.Timeout(scheduler))
                );

                _ = SetEvent(gpu);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, 1), (frame.Runs, frame.Presents));
            }
            finally
            {
                scheduler.SetFrameClock(default);
                _ = CloseHandle(next);
            }
        });

    /// <summary>
    /// The frame after a present that waited for the GPU runs on its signal at once, where the same frame after a present that did
    /// not wait starts late: a late start would send the GPU its commands later.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with a reader of a refresh 1 ms before now, and a GPU event that is not set.
    ///
    /// Steps:
    /// - Ask for a frame from outside any callback and give its signal: it asks for the next frame and for its present, which
    ///   waits. Set the GPU's event and give the signaled wait, which presents.
    /// - 16 ms later, give the next frame its signal; it presents at once, the event being set.
    /// - 16 ms later, give the next signal.
    ///
    /// Expected:
    /// - The frame after the waited present runs on its signal, with no late start counted.
    /// - The next signal, after a present that did not wait, starts the frame late: the frame does not run, and the loop waits on
    ///   the late start's timer.
    /// </remarks>
    [Fact]
    public void FrameAfterAWaitedPresent_DoesNotStartLate() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            HANDLE gpu = CreateEventW(null, BOOL.TRUE, BOOL.FALSE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            Assert.NotEqual(HANDLE.NULL, gpu);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                double now = 10_000;
                scheduler.Now = () => (long)(now * Tick);
                scheduler.SetFrameClock(
                    clock,
                    (out long time, out uint count) =>
                    {
                        (time, count) = ((long)((now - 1) * Tick), 100);
                        return true;
                    },
                    60
                );
                var frame = new Frame(scheduler, gpu) { AsksNext = true };
                scheduler.RequestFrame(frame.Run);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((1, 0), (frame.Runs, frame.Presents));
                Assert.True(scheduler.IsPresentWaiting);
                _ = SetEvent(gpu);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(1, frame.Presents);

                now += 16;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, 2, 0L), (frame.Runs, frame.Presents, scheduler.LateStarts));
                Assert.False(scheduler.IsLateWaiting);

                now += 16;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(2, frame.Runs);
                Assert.True(scheduler.IsLateWaiting);
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(gpu);
                _ = CloseHandle(clock);
            }
        });

    private void Run(bool gpuSet, Action<Win32FrameScheduler, HANDLE, HANDLE, Frame> test) =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            HANDLE gpu = CreateEventW(null, BOOL.TRUE, gpuSet ? BOOL.TRUE : BOOL.FALSE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            Assert.NotEqual(HANDLE.NULL, gpu);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                // The counter at 1, as Win32FrameSchedulerTests.Timeout reads the deadlines from there.
                scheduler.Now = () => 1;
                scheduler.SetFrameClock(clock);
                test(scheduler, clock, gpu, new Frame(scheduler, gpu));
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(gpu);
                _ = CloseHandle(clock);
            }
        });

    // A frame as WindowFrames runs one: it may ask for the next frame, then asks for its present on the GPU's event, and the
    // present calls FramePresented when it shows the frame.
    private sealed class Frame
    {
        private readonly Win32FrameScheduler _scheduler;
        private readonly HANDLE _gpu;
        private readonly Action _present;

        public Frame(Win32FrameScheduler scheduler, HANDLE gpu)
        {
            (_scheduler, _gpu) = (scheduler, gpu);
            _present = () =>
            {
                Presents++;
                if (Shows)
                {
                    _scheduler.FramePresented();
                }
            };
            Run = () =>
            {
                Runs++;
                if (AsksNext)
                {
                    _scheduler.RequestFrame(Run!);
                }

                _scheduler.RequestPresent((nint)_gpu, _present);
            };
        }

        public Action Run { get; }

        public bool AsksNext { get; set; }

        public bool Shows { get; set; } = true;

        public int Runs { get; private set; }

        public int Presents { get; private set; }
    }
}
