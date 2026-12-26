using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// Which handle the scheduler waits on after a frame that did not present (design §2.11, "Frames that do not present", I1c). An
// event stands in for the swap chain's frame latency waitable object, and the test runs the frames itself, so nothing waits.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32FrameSchedulerTests(UiThreadFixture ui)
{
    /// <summary>
    /// After a callback that did not present, the next frame waits on the timer, also when it is asked for after the callback
    /// returned; a callback that presents goes back to the swap chain's object.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is an event in place of a swap chain's object.
    ///
    /// Steps:
    /// - Run a frame that presents nothing and asks for no frame. Then ask for a frame from outside any callback.
    /// - Run that frame: it presents and asks for the next one.
    /// - Run that one: it asks for the next one and presents nothing.
    ///
    /// Expected:
    /// - Before any frame, a request waits on the object with the 50 ms timeout, and the timer is stopped.
    /// - After the frame that did not present, the timer is stopped while nothing is pending; the later request starts it, and
    ///   the loop waits on it with no timeout.
    /// - After the frame that presented, the request it made waits on the object, and the timer is stopped.
    /// - After the last frame, the request it made waits on the timer, which runs.
    /// </remarks>
    [Fact]
    public void FrameWithoutPresent_NextFrameWaitsOnTheTimer_WhoeverAsks() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                Action nothing = () => { };
                Action presentsAndAsks = null!;
                Action asksAndPresentsNothing = () => scheduler.RequestFrame(nothing);
                presentsAndAsks = () =>
                {
                    scheduler.FramePresented();
                    scheduler.RequestFrame(asksAndPresentsNothing);
                };

                scheduler.RequestFrame(nothing);
                Assert.Equal((clock, Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds, false), State(scheduler));
                scheduler.RunFrame();
                Assert.False(scheduler.IsClockRunning);

                scheduler.RequestFrame(presentsAndAsks);
                Assert.NotEqual(clock, scheduler.WaitHandle);
                Assert.Equal((INFINITE, true), (Timeout(scheduler), scheduler.IsClockRunning));

                scheduler.RunFrame();
                Assert.Equal((clock, Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds, false), State(scheduler));

                scheduler.RunFrame();
                Assert.NotEqual(clock, scheduler.WaitHandle);
                Assert.Equal((INFINITE, true), (Timeout(scheduler), scheduler.IsClockRunning));
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// A scheduler disposed twice closes its timers once: the second time closes no handle that something else got since
    /// (Issue #1178).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler disposed, then 64 events made, of which some take the values of the closed handles.
    ///
    /// Steps:
    /// - Dispose the scheduler again.
    ///
    /// Expected:
    /// - Every event is still open.
    /// </remarks>
    [Fact]
    public void Dispose_Twice_ClosesNoOtherHandle() =>
        ui.Invoke(() =>
        {
            var scheduler = new Win32FrameScheduler();
            scheduler.Dispose();
            var events = new HANDLE[64];
            for (int i = 0; i < events.Length; i++)
            {
                events[i] = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            }

            scheduler.Dispose();

            int open = 0;
            foreach (HANDLE handle in events)
            {
                uint flags;
                open += GetHandleInformation(handle, &flags) ? 1 : 0;
                _ = CloseHandle(handle);
            }

            Assert.Equal(events.Length, open);
        });

    /// <summary>
    /// A present outside any callback (the synchronous resize path) gives the clock back to the swap chain's object at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is an event in place of a swap chain's object, after a frame that did not present.
    ///
    /// Steps:
    /// - Report a present from outside any callback, then ask for a frame.
    ///
    /// Expected:
    /// - The request waits on the object, and the timer is stopped.
    /// </remarks>
    [Fact]
    public void PresentOutsideACallback_ReturnsToTheSwapChainClock() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                scheduler.RequestFrame(() => { });
                scheduler.RunFrame();

                scheduler.FramePresented();
                scheduler.RequestFrame(() => { });
                Assert.Equal((clock, Win32FrameScheduler.SwapChainWaitTimeoutMilliseconds, false), State(scheduler));
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// After a present that did not wait (the synchronous resize path), the next signal of the swap chain's object is taken
    /// without running the frame, and the one after it runs the frame (design §2.11, "Presents that did not wait").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is an event in place of a swap chain's object.
    ///
    /// Steps:
    /// - Report a present from outside any callback, then ask for a frame that presents and asks for the next one.
    /// - Give the scheduler a signaled wait, then another, then a third.
    ///
    /// Expected:
    /// - The first signal runs no frame: the callback has not run, a frame is still pending, and one signal was taken for the
    ///   present.
    /// - The second signal runs the frame once.
    /// - The third runs the frame the second asked for: the present inside a frame that waited owes nothing.
    /// </remarks>
    [Fact]
    public void PresentThatDidNotWait_NextSignalRunsNoFrame() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                int runs = 0;
                Action frame = null!;
                frame = () =>
                {
                    runs++;
                    scheduler.FramePresented();
                    scheduler.RequestFrame(frame);
                };

                scheduler.FramePresented();
                scheduler.RequestFrame(frame);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((0, true, 1L), (runs, scheduler.HasPendingFrame, scheduler.SignalsOwed));

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(1, runs);

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, 1L), (runs, scheduler.SignalsOwed));
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// After the synchronous resize path's present and the wait for the composition, the signals the object already holds for
    /// presents that did not wait are taken without waiting; the first unsignaled wait ends it, and the rest stay counted (design
    /// §2.11, "Presents that did not wait", row RS1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is a semaphore holding two signals in place of a swap chain's object.
    ///
    /// Steps:
    /// - Report three presents from outside any callback, and take the owed signals. Ask for a frame that counts its runs; give the
    ///   scheduler a signaled wait, then another.
    ///
    /// Expected:
    /// - Two signals were taken, and the semaphore holds none.
    /// - The first signaled wait runs no frame (the third present is still counted); the second runs it.
    /// </remarks>
    [Fact]
    public unsafe void TakeOwedSignals_TakesWhatTheObjectHolds_AndLeavesTheRestCounted() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateSemaphoreW(null, 2, 10, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                int runs = 0;
                scheduler.FramePresented();
                scheduler.FramePresented();
                scheduler.FramePresented();

                scheduler.TakeOwedSignals();

                Assert.Equal(2L, scheduler.SignalsOwed);
                Assert.Equal((uint)WAIT.WAIT_TIMEOUT, WaitForSingleObject(clock, 0));

                scheduler.RequestFrame(() => runs++);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((0, 3L), (runs, scheduler.SignalsOwed));
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(1, runs);
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// Taking the owed signals takes no more than are counted: the object's other signals are left for the frames (design §2.11,
    /// "Presents that did not wait", row RS1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is a semaphore holding three signals in place of a swap chain's object.
    ///
    /// Steps:
    /// - Report one present from outside any callback, and take the owed signals. Ask for a frame that counts its runs; give the
    ///   scheduler a signaled wait.
    ///
    /// Expected:
    /// - One signal was taken, and the semaphore still holds two.
    /// - The signaled wait runs the frame.
    /// </remarks>
    [Fact]
    public unsafe void TakeOwedSignals_TakesNoMoreThanAreCounted() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateSemaphoreW(null, 3, 10, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                int runs = 0;
                scheduler.FramePresented();

                scheduler.TakeOwedSignals();

                int held;
                Assert.True(ReleaseSemaphore(clock, 1, &held));
                Assert.Equal((1L, 2), (scheduler.SignalsOwed, held));

                scheduler.RequestFrame(() => runs++);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(1, runs);
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// More presents counted than the object holds signals for (a long resize drag): the wait that times out right after a
    /// signal was taken without a frame sets the count back, and the present of the frame run on that timeout is not counted, so
    /// the next signal runs a frame (PR #680's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is an event in place of a swap chain's object.
    ///
    /// Steps:
    /// - Report three presents from outside any callback, then ask for a frame that presents and asks for the next one.
    /// - Give the scheduler a signaled wait, then a timed-out wait, then two signaled waits.
    ///
    /// Expected:
    /// - The first signal runs no frame.
    /// - The timed-out wait runs the frame, though two counted presents remain.
    /// - Each of the next two signals runs a frame: the count went back to zero, and the present on the timeout was not counted.
    /// </remarks>
    [Fact]
    public void TimeoutAfterASignalTakenWithoutAFrame_SetsTheCountBack() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                int runs = 0;
                Action frame = null!;
                frame = () =>
                {
                    runs++;
                    scheduler.FramePresented();
                    scheduler.RequestFrame(frame);
                };

                scheduler.FramePresented();
                scheduler.FramePresented();
                scheduler.FramePresented();
                scheduler.RequestFrame(frame);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(0, runs);

                scheduler.RunFrame(WAIT.WAIT_TIMEOUT);
                Assert.Equal(1, runs);

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((3, 1L, 1L), (runs, scheduler.SignalsOwed, scheduler.ClockTimeouts));
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// A frame run on the wait's timeout presents without having waited, so the next signal runs no frame; the frames after it
    /// run on every signal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is an event in place of a swap chain's object.
    ///
    /// Steps:
    /// - Ask for a frame that presents and asks for the next one, and run it on a timed-out wait.
    /// - Give the scheduler three signaled waits.
    ///
    /// Expected:
    /// - The timed-out wait runs the frame and is counted as a timeout.
    /// - The first signal runs no frame and is counted as owed; the next two run a frame each.
    /// </remarks>
    [Fact]
    public void FrameOnTimeout_NextSignalRunsNoFrame() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                int runs = 0;
                Action frame = null!;
                frame = () =>
                {
                    runs++;
                    scheduler.FramePresented();
                    scheduler.RequestFrame(frame);
                };

                scheduler.RequestFrame(frame);
                scheduler.RunFrame(WAIT.WAIT_TIMEOUT);
                Assert.Equal((1, 1L), (runs, scheduler.ClockTimeouts));

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((1, 1L), (runs, scheduler.SignalsOwed));

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((3, 1L), (runs, scheduler.SignalsOwed));
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// A frame that took a signal and did not present, then one on the timer that presents, owe nothing: the next signal runs a
    /// frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose frame clock is an event in place of a swap chain's object.
    ///
    /// Steps:
    /// - Run a frame that presents nothing and asks for the next one, on a signaled wait.
    /// - Run that one, now on the timer, where it presents and asks for one more.
    /// - Give the scheduler a signaled wait.
    ///
    /// Expected:
    /// - The frame on the timer runs (the clock is the timer after the frame without a present).
    /// - The last signal runs the third frame, and no signal was counted as owed.
    /// </remarks>
    [Fact]
    public void FrameWithoutPresentThenTimer_OwesNothing() =>
        ui.Invoke(() =>
        {
            HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
            Assert.NotEqual(HANDLE.NULL, clock);
            using var scheduler = new Win32FrameScheduler();
            try
            {
                scheduler.SetFrameClock(clock);
                int runs = 0;
                Action last = () => runs++;
                Action presents = () =>
                {
                    runs++;
                    scheduler.FramePresented();
                    scheduler.RequestFrame(last);
                };
                Action presentsNothing = () =>
                {
                    runs++;
                    scheduler.RequestFrame(presents);
                };

                scheduler.RequestFrame(presentsNothing);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.NotEqual(clock, scheduler.WaitHandle);

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(clock, scheduler.WaitHandle);

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((3, 0L), (runs, scheduler.SignalsOwed));
            }
            finally
            {
                scheduler.CancelFrame();
                _ = CloseHandle(clock);
            }
        });

    /// <summary>
    /// Gets how long the loop would wait for the scheduler's object: until its deadline, or without end for a timer.
    /// </summary>
    /// <param name="scheduler">The scheduler, with a pending frame.</param>
    /// <returns>The time in milliseconds.</returns>
    internal static uint Timeout(Win32FrameScheduler scheduler)
    {
        long deadline = scheduler.StartWait(1);
        return deadline == long.MaxValue ? INFINITE : (uint)((deadline - 1) * 1000 / Stopwatch.Frequency);
    }

    private static (HANDLE Handle, uint Timeout, bool TimerRunning) State(Win32FrameScheduler scheduler) =>
        (scheduler.WaitHandle, Timeout(scheduler), scheduler.IsClockRunning);
}
