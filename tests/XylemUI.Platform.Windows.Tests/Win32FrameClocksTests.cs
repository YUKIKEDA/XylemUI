using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The loop's wait for the frames of several windows (row MW1, design §6.0.1, "フレームの段"): each window's scheduler has its clock,
// its deadline, and its count; the wait is fair, and leaves no window out for more than one wait. Events stand in for the swap
// chains' objects and a fake clock for the deadlines, so no window and no display is needed. A wait that would not end is ended by a timer and fails the test (Loop.Wait).
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32FrameClocksTests(UiThreadFixture ui)
{
    private static readonly long Millisecond = Stopwatch.Frequency / 1000;

    /// <summary>
    /// A request of one window neither replaces nor stops another's: the frames of both run, each on its own object.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two schedulers of one loop, each with an auto-reset event as its clock, and a pending frame each.
    ///
    /// Steps:
    /// - Signal the second's event and wait; signal the first's and wait.
    ///
    /// Expected:
    /// - The first wait ran the second's frame alone; the second wait ran the first's. The queue had no input to tell of.
    /// </remarks>
    [Fact]
    public void Wait_RunsTheFrameOfTheWindowWhoseObjectIsSignaled() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(2);
            loop.RequestAll();

            loop.Signal(1);
            bool inputAfterFirst = loop.Wait();
            (int First, int Second) afterFirst = (loop.Runs[0], loop.Runs[1]);
            loop.Signal(0);
            _ = loop.Wait();

            Assert.False(inputAfterFirst);
            Assert.Equal((0, 1), afterFirst);
            Assert.Equal((1, 1), (loop.Runs[0], loop.Runs[1]));
        });

    /// <summary>
    /// When the objects of several windows are signaled, one wait runs the frame of each, from the window after the one served last
    /// on, so that the first of the list is not always the first served.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four schedulers of one loop, each with an auto-reset event as its clock, that ask for the next frame in each frame.
    ///
    /// Steps:
    /// - Signal the third's event alone and wait. Signal all four and wait once.
    ///
    /// Expected:
    /// - The second wait ran the frame of each window once: the first's, whose handle the system returned, then the fourth's, the
    ///   one after the window served last, then the second's and the third's.
    /// </remarks>
    [Fact]
    public void Wait_ServesEverySignaledWindow_FromTheOneAfterTheLastServed() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(4) { AsksAgain = true };
            loop.RequestAll();
            loop.Signal(2);
            _ = loop.Wait();
            loop.Order.Clear();

            for (int i = 0; i < 4; i++)
            {
                loop.Signal(i);
            }

            _ = loop.Wait();

            Assert.Equal([0, 3, 1, 2], loop.Order);
        });

    /// <summary>
    /// A window whose object stays unsignaled runs its frame 50 ms after the loop began to wait for it, though another window's
    /// frames end every wait before that; the timeout is that window's alone, and its deadline starts again with its next wait.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two schedulers of one loop at 0 ms of a fake clock, with a pending frame each; the second asks for the next one in each
    ///   frame, and the first's event is never signaled.
    ///
    /// Steps:
    /// - Every 10 ms from 0 ms to 60 ms, signal the second's event and wait. Ask for the first's frame again at 60 ms, and do the
    ///   same every 10 ms to 100 ms.
    ///
    /// Expected:
    /// - The first's frame ran in the wait at 50 ms and not before, counted as a timeout of the first's clock and none of the
    ///   second's. The frame asked for at 60 ms has not run at 100 ms.
    /// - The second's frame ran in every wait.
    /// </remarks>
    [Fact]
    public void Deadline_OfAWindowThatIsNotSignaled_IsKeptWhileAnotherRuns() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(2);
            loop.RequestAll();
            var firstRuns = new List<int>();
            for (int at = 0; at <= 100; at += 10)
            {
                loop.Milliseconds = at;
                int before = loop.Runs[0];
                loop.Windows[1].RequestFrame(loop.Frames[1]);
                loop.Signal(1);
                _ = loop.Wait();
                if (loop.Runs[0] > before)
                {
                    firstRuns.Add(at);
                }

                if (at == 60)
                {
                    loop.Windows[0].RequestFrame(loop.Frames[0]);
                }
            }

            Assert.Equal([50], firstRuns);
            Assert.Equal((1L, 0L), (loop.Windows[0].ClockTimeouts, loop.Windows[1].ClockTimeouts));
            Assert.Equal(11, loop.Runs[1]);
        });

    /// <summary>
    /// A window whose object is signaled when its deadline passes takes the signal: the frame is not counted as run on a timeout, and
    /// no signal is left for the next one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two schedulers of one loop at 0 ms of a fake clock, with a pending frame each. A wait that only the first's event ended,
    ///   so that the second's deadline is set.
    ///
    /// Steps:
    /// - At 60 ms, signal both events and wait.
    ///
    /// Expected:
    /// - The second's frame ran, with no timeout counted, and its event is not signaled any more.
    /// </remarks>
    [Fact]
    public void Deadline_WithTheObjectSignaled_TakesTheSignal() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(2);
            loop.RequestAll();
            loop.Signal(0);
            _ = loop.Wait();
            loop.Windows[0].RequestFrame(loop.Frames[0]);

            loop.Milliseconds = 60;
            loop.Signal(0);
            loop.Signal(1);
            _ = loop.Wait();

            Assert.Equal((2, 1), (loop.Runs[0], loop.Runs[1]));
            Assert.Equal(0L, loop.Windows[1].ClockTimeouts);
            Assert.Equal((uint)WAIT.WAIT_TIMEOUT, WaitForSingleObject(loop.Objects[1], 0));
        });

    /// <summary>
    /// With more windows asking than the system can wait for at once, every window's frame runs within two waits, whether all their
    /// objects are signaled or one alone, and the wait that leaves a window out is short.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 62 schedulers of one loop, one more than the loop waits for at once, that ask for the next frame in each frame.
    ///
    /// Steps:
    /// - Signal every event and wait twice.
    /// - For each window in turn, signal its event alone and wait once.
    ///
    /// Expected:
    /// - After the first two waits, every window's frame ran. Each signal given alone ran its window's frame in that wait, the one
    ///   whose wait left the window out included: its object is asked for after the wait.
    /// </remarks>
    [Fact]
    public void Wait_WithMoreWindowsThanTheSystemTakes_ServesEachWithinTwoWaits() =>
        ui.Invoke(() =>
        {
            const int count = Win32FrameClocks.MostWaited + 1;
            using var loop = new Loop(count) { AsksAgain = true };
            loop.RequestAll();
            for (int i = 0; i < count; i++)
            {
                loop.Signal(i);
            }

            _ = loop.Wait();
            _ = loop.Wait();
            bool all = loop.Runs.All(static runs => runs == 1);
            var missed = new List<int>();
            for (int i = 0; i < count; i++)
            {
                loop.Signal(i);
                _ = loop.Wait();
                if (loop.Runs[i] != 2)
                {
                    missed.Add(i);
                }
            }

            Assert.Equal(62, count);
            Assert.True(all);
            Assert.Empty(missed);
        });

    /// <summary>
    /// The window a wait left out is the first of the next one, and that wait lasts a frame of 60 Hz and not the 50 ms of the
    /// deadline, so that a window left out is not late by more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 62 schedulers of one loop with a pending frame each, that ask for the next frame in each frame.
    ///
    /// Steps:
    /// - Signal the first's event and wait: the last is left out. Signal the first's and the last's and wait.
    /// - With no event signaled, wait 20 times and take the shortest time (a busy machine makes a wait longer, never shorter).
    ///
    /// Expected:
    /// - The second wait ran the last's frame before the first's: the system returns the first signaled of the array.
    /// - The shortest wait took less than 40 ms.
    /// </remarks>
    [Fact]
    public void Wait_AfterOneThatLeftAWindowOut_StartsFromIt_AndIsShort() =>
        ui.Invoke(() =>
        {
            const int last = Win32FrameClocks.MostWaited;
            using var loop = new Loop(last + 1) { AsksAgain = true };
            loop.RequestAll();
            loop.Signal(0);
            _ = loop.Wait();
            loop.Order.Clear();
            loop.Signal(0);
            loop.Signal(last);
            _ = loop.Wait();
            int[] order = [.. loop.Order];

            TimeSpan shortest = TimeSpan.MaxValue;
            for (int i = 0; i < 20; i++)
            {
                long start = Stopwatch.GetTimestamp();
                _ = loop.Wait();
                TimeSpan took = Stopwatch.GetElapsedTime(start);
                shortest = took < shortest ? took : shortest;
            }

            Assert.Equal([last, 0], order);
            Assert.True(shortest < TimeSpan.FromMilliseconds(40), $"The shortest wait took {shortest.TotalMilliseconds} ms.");
        });

    /// <summary>
    /// A window closed inside another's frame leaves the wait at once, with its frame, and the others go on: the first's frame
    /// closes the second, whose object is signaled too, and the third's still runs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three schedulers of one loop with a pending frame each; the first's frame disposes the second's scheduler and closes its
    ///   event.
    ///
    /// Steps:
    /// - Signal all three events and wait once. Ask for a frame of the closed window.
    ///
    /// Expected:
    /// - The first's and the third's frames ran and the second's did not. The loop has two schedulers, and the closed one holds no
    ///   frame.
    /// </remarks>
    [Fact]
    public void Dispose_InsideAnotherWindowsFrame_LeavesTheOthersRunning() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(3);
            loop.RequestAll();
            loop.InFrame = window =>
            {
                if (window == 0)
                {
                    loop.Close(1);
                }
            };
            loop.Signal(0);
            loop.Signal(1);
            loop.Signal(2);

            _ = loop.Wait();
            loop.Windows[1].RequestFrame(loop.Frames[1]);

            Assert.Equal((1, 0, 1), (loop.Runs[0], loop.Runs[1], loop.Runs[2]));
            Assert.Equal(2, loop.Clocks.Count);
            Assert.False(loop.Windows[1].HasPendingFrame);
        });

    /// <summary>
    /// The frames of every window run on a window's timer while an OS loop runs in place of the message loop (design §2.11.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three schedulers of one loop; the first and the third have a pending frame.
    ///
    /// Steps:
    /// - Run the pending frames.
    ///
    /// Expected:
    /// - The frames of the first and the third ran, and the second's did not.
    /// </remarks>
    [Fact]
    public void RunPendingFrames_RunsEveryWindowsPendingFrame() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(3);
            loop.Windows[0].RequestFrame(loop.Frames[0]);
            loop.Windows[2].RequestFrame(loop.Frames[2]);

            loop.Clocks.RunPendingFrames();

            Assert.Equal((1, 0, 1), (loop.Runs[0], loop.Runs[1], loop.Runs[2]));
        });

    /// <summary>
    /// The waits and the frames of two windows allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two schedulers of one loop that ask for the next frame in each frame.
    ///
    /// Steps:
    /// - Signal both events and wait, 100 times, under PerformanceAssert.
    ///
    /// Expected:
    /// - 0 bytes, and each window's frame ran in every wait.
    /// </remarks>
    [Fact]
    public void Wait_WithTwoWindows_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(2) { AsksAgain = true, Records = false };
            loop.RequestAll();
            int waits = PerformanceAssert.DoesNotAllocate(100, run =>
            {
                loop.Signal(0);
                loop.Signal(1);
                _ = loop.Wait();
            });
            Assert.Equal((waits, waits), (loop.Runs[0], loop.Runs[1]));
        });

    /// <summary>
    /// While the OS runs a loop for one window, the frames of the others run without a wait, that window's stays pending, and the
    /// signals the presents left are taken, so that the message loop afterwards waits as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three schedulers of one loop with a pending frame each, that ask for the next frame in each frame. No object is signaled.
    ///
    /// Steps:
    /// - Run the pending frames but the first's, five times, signaling the second's object after each, as the display does.
    /// - Then signal the second's object once more and wait.
    ///
    /// Expected:
    /// - The second and the third ran five frames, the first none.
    /// - The wait takes the signal of the last present, and one more signal runs the second's next frame: no more than one present
    ///   was still counted.
    /// </remarks>
    [Fact]
    public void RunPendingFrames_RunsTheOtherWindows_AndTakesTheirSignals() =>
        ui.Invoke(() =>
        {
            using var loop = new Loop(3) { AsksAgain = true };
            loop.RequestAll();
            for (int i = 0; i < 5; i++)
            {
                loop.Clocks.RunPendingFrames(except: loop.Windows[0]);
                loop.Signal(1);
            }

            int[] inTheOSLoop = [.. loop.Runs];
            _ = loop.Wait();
            int afterOne = loop.Runs[1];
            loop.Signal(1);
            _ = loop.Wait();

            Assert.Equal([0, 5, 5], inTheOSLoop);
            Assert.Equal((5, 6), (afterOne, loop.Runs[1]));
        });

    // A loop's schedulers, each with an auto-reset event as its swap chain's object, at a time the test sets. A frame counts its run,
    // and presents, so that the clock stays the object, as a window's animation does.
    private sealed class Loop : IDisposable
    {
        private readonly bool[] _closed;
        private readonly Timer _limit;
        private volatile bool _expired;

        public Loop(int windows)
        {
            uint uiThread = GetCurrentThreadId();
            _limit = new Timer(_ =>
            {
                _expired = true;
                _ = PostThreadMessageW(uiThread, WM.WM_NULL, default, default);
            });
            Clocks.Now = () => 1 + (Milliseconds * Millisecond);
            _closed = new bool[windows];
            Runs = new int[windows];
            Windows = new Win32FrameScheduler[windows];
            Objects = new HANDLE[windows];
            Frames = new Action[windows];
            for (int i = 0; i < windows; i++)
            {
                int index = i;
                Objects[i] = CreateEventW(null, BOOL.FALSE, BOOL.FALSE, null);
                Assert.NotEqual(HANDLE.NULL, Objects[i]);
                Windows[i] = Clocks.Add();
                Windows[i].SetFrameClock(Objects[i]);
                Frames[i] = () => Run(index);
            }
        }

        public Win32FrameClocks Clocks { get; } = new();

        public Win32FrameScheduler[] Windows { get; }

        public HANDLE[] Objects { get; }

        public Action[] Frames { get; }

        public int[] Runs { get; }

        // The windows whose frames ran, in the order they ran.
        public List<int> Order { get; } = [];

        public long Milliseconds { get; set; }

        public bool AsksAgain { get; init; }

        public bool Records { get; init; } = true;

        public Action<int>? InFrame { get; set; }

        public void RequestAll()
        {
            for (int i = 0; i < Windows.Length; i++)
            {
                Windows[i].RequestFrame(Frames[i]);
            }
        }

        // The loop's wait. Every wait of these tests has an object signaled or a deadline; one that has neither, by a fault, waits
        // until the timer posts a message after 10 seconds, and fails here, so that no test hangs. The limit is each wait's own: a
        // slow machine may take long for all of a test's. The queue is emptied first, as Win32MessageLoop.Run does before each wait:
        // the tests share the UI thread with those that open windows, and a message one of them left ends a wait before the objects.
        public bool Wait()
        {
            MSG message;
            while (PeekMessageW(&message, HWND.NULL, 0, 0, PM.PM_REMOVE) != BOOL.FALSE)
            {
                _ = DispatchMessageW(&message);
            }

            _ = _limit.Change(10_000, Timeout.Infinite);
            bool input = Clocks.Wait();
            _ = _limit.Change(Timeout.Infinite, Timeout.Infinite);
            if (_expired)
            {
                Assert.Fail("The loop's wait did not end by itself.");
            }

            return input;
        }

        public void Signal(int window) => Assert.True(SetEvent(Objects[window]));

        // The scheduler leaves the wait before its object is closed, as a window's host does.
        public void Close(int window)
        {
            if (!_closed[window])
            {
                _closed[window] = true;
                Windows[window].Dispose();
                _ = CloseHandle(Objects[window]);
            }
        }

        public void Dispose()
        {
            _limit.Dispose();
            for (int i = 0; i < Windows.Length; i++)
            {
                Close(i);
            }
        }

        private void Run(int window)
        {
            Runs[window]++;
            if (Records)
            {
                Order.Add(window);
            }

            Windows[window].FramePresented();
            if (AsksAgain)
            {
                Windows[window].RequestFrame(Frames[window]);
            }

            InFrame?.Invoke(window);
        }
    }
}
