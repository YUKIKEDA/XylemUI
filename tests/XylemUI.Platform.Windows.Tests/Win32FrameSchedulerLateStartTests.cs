using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// When a frame that the swap chain's object signaled for runs (design §2.11, "Frames that start late"). An event stands in for
// the object, a fake reader for its statistics, and a fake clock for the counter; the test runs the frames itself, so nothing
// waits on the late start's timer. An animation asks for each next frame inside the frame before, as WindowFrames does.
[Collection(UiThreadGroup.Name)]
public sealed unsafe class Win32FrameSchedulerLateStartTests(UiThreadFixture ui)
{
    private static readonly double Tick = Stopwatch.Frequency / 1000.0;

    /// <summary>
    /// The wait runs until the margin before the first refresh that a frame started now can reach, also when the statistics are ahead
    /// of now, and is not positive when that start is past.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A refresh at 1,000 ms, a period of 16 ms, a margin of 4 ms, and frames of 1.5 ms.
    ///
    /// Steps:
    /// - Compute the wait at 1,001 ms, at 1,014 ms, at 1,040 ms, and at 998 ms.
    /// - Compute it at 1,015.8 ms and at 999.8 ms, 0.2 ms before a refresh (a signal that comes early, Issue #2088).
    ///
    /// Expected:
    /// - 11 ms (to 1,012 ms), −2 ms (that start is past), 4 ms (to 1,044 ms), and −2 ms (the refresh at 1,000 ms is the next one).
    /// - 12.2 ms both times, to the margin before the refresh after: 1,028 ms and 1,012 ms.
    /// </remarks>
    [Fact]
    public void WaitUntilLateStart_IsToTheMarginBeforeTheNextRefresh()
    {
        static double Wait(double now) =>
            Win32FrameScheduler.WaitUntilLateStart((long)(now * Tick), (long)(1000 * Tick), 16 * Tick, 4 * Tick, (long)(1.5 * Tick)) / Tick;

        Assert.Equal(11, Wait(1001), 3);
        Assert.Equal(-2, Wait(1014), 3);
        Assert.Equal(4, Wait(1040), 3);
        Assert.Equal(-2, Wait(998), 3);
        Assert.Equal(12.2, Wait(1015.8), 3);
        Assert.Equal(12.2, Wait(999.8), 3);
    }

    /// <summary>
    /// In an animation, a signal with fresh statistics does not run the frame: the loop waits on the late start's timer with no
    /// timeout, and the timer's wake runs the frame and goes back to the swap chain's object.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with a reader whose last refresh is 1 ms before now, and an animation started.
    ///
    /// Steps:
    /// - Give the scheduler a signaled wait for the animation's next frame.
    /// - Give it the late start timer's wake.
    ///
    /// Expected:
    /// - After the signal, the frame has not run, a frame is pending, and the loop waits on a handle other than the object with
    ///   no timeout.
    /// - After the timer, the frame has run, one late start is counted, and the loop waits on the object again.
    /// </remarks>
    [Fact]
    public void Signal_InAnAnimation_WaitsForTheLateStart() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                animation.Start();
                Assert.Equal(1, animation.Runs);

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((1, true), (animation.Runs, scheduler.HasPendingFrame));
                Assert.NotEqual(clock, scheduler.WaitHandle);
                Assert.Equal(INFINITE, Win32FrameSchedulerTests.Timeout(scheduler));

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, 1L), (animation.Runs, scheduler.LateStarts));
                Assert.Equal(clock, scheduler.WaitHandle);
            }
        );

    /// <summary>
    /// A signal that comes 0.2 ms before the refresh it stands for waits for the late start before the refresh after, as a signal
    /// after the refresh does (Issue #2088), also when a frame takes less than that.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, an animation whose frames take the given time, and the monitor's 60 Hz as the period. The
    ///   animation's first two frames have run.
    ///
    /// Steps:
    /// - With the last displayed refresh 16.467 ms before now, give a signal for the next frame.
    /// - Give the late start's timer 1.5 ms after the margin before the refresh after, 0.2 + 16.667 − 4 + 1.5 ms later.
    ///
    /// Expected:
    /// - The signal does not run the frame, and the loop waits on the late start.
    /// - The timer runs it, and its wake is counted 1.5 ms late, so it was set for that start.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(0.1)]
    public void Signal_JustBeforeItsRefresh_WaitsForTheLateStartBeforeTheNextOne(double frame) =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                animation.Body = () => refresh.Now += frame;
                animation.Start();
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, false), (animation.Runs, scheduler.IsLateWaiting));

                refresh.Last = refresh.Now - 16.4667;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, true), (animation.Runs, scheduler.IsLateWaiting));

                refresh.Now += 0.2 + 16.6667 - 4 + 1.5;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(3, animation.Runs);
                Assert.Equal(1.5, scheduler.LateWakes.LatestMilliseconds, 2);
            }
        );

    /// <summary>
    /// A frame asked for while none was pending, outside a callback (a key on a static screen), runs on its signal at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with fresh statistics.
    ///
    /// Steps:
    /// - Ask for a frame from outside any callback, and give a signal; do it again.
    ///
    /// Expected:
    /// - Each frame runs on its signal, and no late start is counted.
    /// </remarks>
    [Fact]
    public void Signal_ForAFrameAskedFromIdle_RunsAtOnce() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                for (int i = 1; i <= 2; i++)
                {
                    scheduler.RequestFrame(animation.Frame);
                    animation.Stop();
                    scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                    Assert.Equal(i, animation.Runs);
                }

                Assert.Equal(0L, scheduler.LateStarts);
            }
        );

    /// <summary>
    /// In an animation, a signal runs the frame at once with statistics older than 1 s, with no statistics, when the late start is
    /// off, and after a callback of 10 ms; a timeout runs it at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with a reader whose last refresh is 1 ms before now unless a step changes it, and an
    ///   animation started, whose next frame ran late.
    ///
    /// Steps:
    /// - Make the last refresh 1.5 s old, and give a signal.
    /// - Make the reader return no statistics, and give a signal.
    /// - Turn the late start off with fresh statistics, and give a signal.
    /// - Make the frames move the fake clock 10 ms, and give a signal and the late start's timer.
    /// - Give a signal, and then a wait that timed out.
    ///
    /// Expected:
    /// - Each frame runs on its wait, but for the one that waited for the timer: two late starts in all with the one before.
    /// </remarks>
    [Fact]
    public void Signal_RunsAtOnce_WhenTheLateStartDoesNotApply() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                animation.Start();
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, 1L), (animation.Runs, scheduler.LateStarts));

                refresh.Last = refresh.Now - 1500;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(3, animation.Runs);

                refresh.Last = refresh.Now - 1;
                refresh.Readable = false;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(4, animation.Runs);

                refresh.Readable = true;
                Win32FrameScheduler.LateStartEnabled = false;
                try
                {
                    scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                    Assert.Equal(5, animation.Runs);
                }
                finally
                {
                    Win32FrameScheduler.LateStartEnabled = true;
                }

                animation.Body = () =>
                {
                    refresh.Now += 10;
                    refresh.Last = refresh.Now - 1;
                };
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((6, 2L), (animation.Runs, scheduler.LateStarts));

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(7, animation.Runs);

                scheduler.RunFrame(WAIT.WAIT_TIMEOUT);
                Assert.Equal((8, 2L), (animation.Runs, scheduler.LateStarts));
            }
        );

    /// <summary>
    /// The late start comes 3 ms and the time of a frame before the next refresh, and never less than 4 ms before it: a PC that
    /// draws in 3 ms starts 6 ms before, and one that draws in 0.3 ms or 1 ms starts 4 ms before (Issue #2348).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, the monitor's 60 Hz as the period, and an animation whose frames all take the given
    ///   time.
    ///
    /// Steps:
    /// - Run 100 frames, each signaled 0.1 ms after a refresh, and give the late start's timer at the margin before the next one.
    /// - Signal one more, and give the timer 1.5 ms after that time.
    ///
    /// Expected:
    /// - Each of the 100 frames waits for its late start, and no wake is counted late.
    /// - The margin is the given one, and the last wake is counted 1.5 ms late, so the timer was set for it.
    /// </remarks>
    [Theory]
    [InlineData(0.3, 4)]
    [InlineData(1, 4)]
    [InlineData(3, 6)]
    public void Margin_IsTheDrawingTimeAndThreeMilliseconds_AndAtLeastFour(double frame, double margin) =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                animation.Body = () => refresh.Now += frame;
                animation.Start();
                for (int i = 0; i < 100; i++)
                {
                    Assert.True(Signal(scheduler, refresh, animation, margin));
                }

                Assert.Equal((100L, 0L), (scheduler.LateStarts, scheduler.LateWakes.Count));
                Assert.Equal(margin, scheduler.LateStartMargin, 3);

                Assert.True(Signal(scheduler, refresh, animation, margin - 1.5));
                Assert.Equal(1L, scheduler.LateWakes.Count);
                Assert.Equal(1.5, scheduler.LateWakes.LatestMilliseconds, 2);
            }
        );

    /// <summary>
    /// While the drawing time and 3 ms come to more than 12 ms, or to the period of a fast monitor, every frame runs at once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, the given refresh rate, and an animation whose frames all take the given time.
    ///
    /// Steps:
    /// - Run 20 frames, each signaled 0.1 ms after a refresh.
    ///
    /// Expected:
    /// - Each frame runs on its signal, and no late start is counted.
    /// </remarks>
    [Theory]
    [InlineData(10, 60)]
    [InlineData(4.5, 144)]
    public void Signal_RunsAtOnce_WhileTheMarginLeavesNoWait(double frame, double refreshRate) =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                refresh.Period = 1000 / refreshRate;
                scheduler.SetFrameClock(clock, refresh.Read, refreshRate);
                animation.Body = () => refresh.Now += frame;
                animation.Start();
                for (int i = 0; i < 20; i++)
                {
                    Assert.False(Signal(scheduler, refresh, animation, 0));
                }

                Assert.Equal((21, 0L), (animation.Runs, scheduler.LateStarts));
            }
        );

    /// <summary>
    /// One frame of 20 ms among frames of 0.3 ms makes only the next one run at once: the margin stays 4 ms, and the frame after
    /// that starts late again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, the monitor's 60 Hz as the period, and an animation whose frames take 0.3 ms, 30 of
    ///   which have run.
    ///
    /// Steps:
    /// - Run one frame that takes 20 ms.
    /// - Signal the next two frames, 0.1 ms after a refresh each.
    ///
    /// Expected:
    /// - The first runs on its signal and the second at its late start, with a margin of 4 ms both times.
    /// </remarks>
    [Fact]
    public void Margin_StaysTheSame_AfterOneLongFrame() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                double frame = 0.3;
                animation.Body = () => refresh.Now += frame;
                animation.Start();
                for (int i = 0; i < 30; i++)
                {
                    Assert.True(Signal(scheduler, refresh, animation, 4));
                }

                frame = 20;
                Assert.True(Signal(scheduler, refresh, animation, 4));
                frame = 0.3;
                Assert.False(Signal(scheduler, refresh, animation, 4));
                Assert.Equal(4, scheduler.LateStartMargin, 3);
                Assert.True(Signal(scheduler, refresh, animation, 4));
                Assert.Equal(4, scheduler.LateStartMargin, 3);
            }
        );

    /// <summary>
    /// After a window opens with a frame of 30 ms, its next ten frames run at once, and the eleventh starts late with 4 ms; a new
    /// swap chain begins again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, the monitor's 60 Hz as the period, and an animation whose first frame takes 30 ms and
    ///   whose others take 0.3 ms.
    ///
    /// Steps:
    /// - Start the animation, and signal eleven more frames, 0.1 ms after a refresh each.
    /// - Set the frame clock again, as for a new swap chain, with the last frame's time 0, and signal a frame.
    ///
    /// Expected:
    /// - The first ten run on their signal: with ten times or fewer, the margin follows the longest. The eleventh starts late.
    /// - After the clock is set again the margin is the least, 4 ms.
    /// </remarks>
    [Fact]
    public void FirstFrames_RunAtOnce_UntilElevenTimesAreKnown() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                double frame = 30;
                animation.Body = () => refresh.Now += frame;
                animation.Start();
                frame = 0.3;
                for (int i = 0; i < 10; i++)
                {
                    Assert.False(Signal(scheduler, refresh, animation, 4));
                    Assert.Equal(33, scheduler.LateStartMargin, 3);
                }

                Assert.True(Signal(scheduler, refresh, animation, 4));
                Assert.Equal((12, 1L), (animation.Runs, scheduler.LateStarts));

                frame = 5;
                Assert.True(Signal(scheduler, refresh, animation, 4));
                scheduler.SetFrameClock(clock, refresh.Read, 60);
                Assert.Equal(4, scheduler.LateStartMargin, 3);
                Assert.True(Signal(scheduler, refresh, animation, 4));
            }
        );

    /// <summary>
    /// Each window has its own margin: with their frames in turn, one that draws in 3 ms starts 6 ms before the refresh and one that
    /// draws in 0.3 ms starts 4 ms before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two schedulers, each with its clock and its statistics, and an animation in each: frames of 3 ms and of 0.3 ms.
    ///
    /// Steps:
    /// - Signal 20 frames of each in turn, 0.1 ms after a refresh each, and give each late start's timer at its own margin.
    ///
    /// Expected:
    /// - Each frame starts late, no wake is counted late, and the margins are 6 ms and 4 ms.
    /// </remarks>
    [Fact]
    public void Margin_IsEachWindowsOwn() =>
        Run(
            (slow, _, slowRefresh, slowAnimation) =>
                RunOnThisThread(
                    (fast, _, fastRefresh, fastAnimation) =>
                    {
                        slowAnimation.Body = () => slowRefresh.Now += 3;
                        fastAnimation.Body = () => fastRefresh.Now += 0.3;
                        slowAnimation.Start();
                        fastAnimation.Start();
                        for (int i = 0; i < 20; i++)
                        {
                            Assert.True(Signal(slow, slowRefresh, slowAnimation, 6));
                            Assert.True(Signal(fast, fastRefresh, fastAnimation, 4));
                        }

                        Assert.Equal((0L, 0L), (slow.LateWakes.Count, fast.LateWakes.Count));
                        Assert.Equal(6, slow.LateStartMargin, 3);
                        Assert.Equal(4, fast.LateStartMargin, 3);
                    }
                )
        );

    /// <summary>
    /// The frame after one run at once from idle waits until one period after that frame's present while the statistics have not
    /// counted a refresh after it, also after a long callback and with statistics older than 1 s or none; once they count one, the
    /// late start follows the statistics again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with a reader whose last refresh is 1.5 s before now (DWM composes the window and
    ///   the statistics stand still), and the monitor's 60 Hz as the period.
    ///
    /// Steps:
    /// - Start an animation whose first frame, asked for from idle, takes 3 ms and presents at 10,003 ms; give a signal for the
    ///   next frame at 10,005 ms, and the late start's timer at 10,021.167 ms (1.5 ms after 10,003 + 16.667 ms).
    /// - Give a signal for the frame after it.
    /// - Stop the animation; ask for a frame from idle and start the animation again with no statistics (the reader fails); give a
    ///   signal 1 ms later.
    /// - Stop; make the statistics fresh and start the animation again at 10,100 ms with the reader's last refresh at 10,100.5 ms
    ///   (after the present); give a signal at 10,101 ms and the timer at 10,112.667 ms (1.5 ms after the margin of 6 ms before
    ///   10,117.167 ms: the first frame took 3 ms).
    ///
    /// Expected:
    /// - The first signal does not run the frame; the timer runs it, and its wake is counted 1.5 ms late, so it was set for
    ///   10,019.667 ms.
    /// - The frame after it runs on its signal at once (only the frame after the one run at once waits).
    /// - With no statistics, the next frame waits for its late start too.
    /// - With statistics that count the present, the wait is the usual one: the timer's wake is counted 1.5 ms late again.
    /// - Two frames are counted as held after a frame run at once.
    /// </remarks>
    [Fact]
    public void FrameAfterOneRunAtOnce_WaitsAPeriodFromItsPresent_UntilTheStatisticsCountIt() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                refresh.Last = refresh.Now - 1500;
                animation.Body = () => refresh.Now += 3;
                animation.Start();
                animation.Body = null;
                Assert.Equal(1, animation.Runs);

                refresh.Now = 10_005;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((1, true), (animation.Runs, scheduler.IsLateWaiting));
                refresh.Now = 10_003 + 16.6667 + 1.5;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, 1L, 1L), (animation.Runs, scheduler.LateStarts, scheduler.LateWakes.Count));
                Assert.Equal(1.5, scheduler.LateWakes.LatestMilliseconds, 2);

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((3, false), (animation.Runs, scheduler.IsLateWaiting));

                animation.Stop();
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                refresh.Readable = false;
                animation.Start();
                refresh.Now += 1;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.True(scheduler.IsLateWaiting);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(2L, scheduler.LateStarts);

                animation.Stop();
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                refresh.Readable = true;
                refresh.Now = 10_100;
                refresh.Last = 10_100.5;
                animation.Start();
                refresh.Now = 10_101;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.True(scheduler.IsLateWaiting);
                refresh.Now = 10_100.5 + 16.6667 - 6 + 1.5;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((3L, 2L), (scheduler.LateStarts, scheduler.LateWakes.Count));
                Assert.Equal(1.5, scheduler.LateWakes.LatestMilliseconds, 2);
                Assert.Equal(2L, scheduler.WaitsAfterAtOnce);
            }
        );

    /// <summary>
    /// The frame after one run at once runs on its signal at once when the period after that present is 0.5 ms away or less.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with a reader whose last refresh is 1.5 s before now, and the monitor's 60 Hz as
    ///   the period.
    ///
    /// Steps:
    /// - Start an animation, whose first frame runs at once and presents at 10,000 ms; give a signal for the next frame at
    ///   10,016.5 ms.
    ///
    /// Expected:
    /// - The frame runs on the signal, and no late start is counted; the frame is counted as held after the frame run at once.
    /// </remarks>
    [Fact]
    public void FrameAfterOneRunAtOnce_RunsAtOnce_WhenThePeriodIsAlmostOver() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                refresh.Last = refresh.Now - 1500;
                animation.Start();
                refresh.Now = 10_016.5;
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal((2, 0L, false), (animation.Runs, scheduler.LateStarts, scheduler.IsLateWaiting));
                Assert.Equal(1L, scheduler.WaitsAfterAtOnce);
            }
        );

    /// <summary>
    /// The period is derived from two refreshes 30 apart, and the scheduler anchors again when the count goes back or the period
    /// is out of range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with a reader of refreshes every 16.6662 ms, the first numbered 1,000, and an
    ///   animation started.
    ///
    /// Steps:
    /// - Read refresh 1,000, then 1,029: one short of 30 apart.
    /// - Read 1,030.
    /// - Read refresh 500 (the count went back), 200 ms later; then 529 and 530 every 16.6662 ms from there.
    /// - Read 560 with a time that gives more than 50 ms a refresh from the anchor at 500, then 590 at 17 ms a refresh from 560.
    ///
    /// Expected:
    /// - No period after 1,029; 16.6662 ms after 1,030.
    /// - After the count went back, the period stays 16.6662 ms until 530 gives it again from the new anchor.
    /// - The out-of-range period is not taken, and the next is derived from the anchor at 560.
    /// </remarks>
    [Fact]
    public void Period_IsDerivedAndAnchoredAgain() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                const double period = 16.6662;
                void Read(uint count, double time)
                {
                    refresh.Count = count;
                    refresh.Last = time;
                    refresh.Now = time + 1;
                    scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                    scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                }

                animation.Start();
                Read(1000, 10_000);
                Read(1029, 10_000 + (29 * period));
                Assert.Equal(0, scheduler.DerivedPeriodMilliseconds);
                Read(1030, 10_000 + (30 * period));
                Assert.Equal(period, scheduler.DerivedPeriodMilliseconds, 3);

                double back = 10_000 + (30 * period) + 200;
                Read(500, back);
                Read(529, back + (29 * period));
                Read(530, back + (30 * period));
                Assert.Equal(period, scheduler.DerivedPeriodMilliseconds, 3);

                double far = back + (30 * period) + (30 * 120);
                Read(560, far);
                Assert.Equal(period, scheduler.DerivedPeriodMilliseconds, 3);
                Read(590, far + (30 * 17.0));
                Assert.Equal(17.0, scheduler.DerivedPeriodMilliseconds, 3);
            }
        );

    /// <summary>
    /// A frame run from outside the loop's wait (a window's timer in an OS loop) or a present from outside any callback (the
    /// synchronous resize path of a WM_SIZE) while the late start waits takes that wait's signal, and a cancel ends the wait.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with fresh statistics, and an animation started.
    ///
    /// Steps:
    /// - Give a signal, so that the next frame waits on the late start, and run the pending frame with no wait (a window's timer
    ///   in an OS loop).
    /// - Give a signal, so that the frame that one asked for waits on the late start; report a present from outside any
    ///   callback; then give a signal and the late start's timer.
    /// - Give a signal again, so that the next frame waits on the late start, and cancel it.
    ///
    /// Expected:
    /// - After the frame run with no wait, it has run, and the loop waits on the object again.
    /// - After the outside present, the loop waits on the object with the frame still pending; the signal and the timer run it.
    /// - After the cancel, nothing is pending and a new request waits on the object.
    /// </remarks>
    [Fact]
    public void LateStart_EndsOnTheResizePathAndOnCancel() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                animation.Start();
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.NotEqual(clock, scheduler.WaitHandle);
                scheduler.RunFrame();
                Assert.Equal(2, animation.Runs);
                Assert.Equal(clock, scheduler.WaitHandle);

                // The pending frame's present used the signal the late start took, so the next signal starts late again. A present
                // from outside any callback (a WM_SIZE's synchronous resize path) ends that wait, and the frame stays pending on
                // the object; its signal runs it.
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.NotEqual(clock, scheduler.WaitHandle);
                scheduler.FramePresented();
                Assert.Equal((clock, true, 2), (scheduler.WaitHandle, scheduler.HasPendingFrame, animation.Runs));
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.Equal(3, animation.Runs);

                scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                Assert.NotEqual(clock, scheduler.WaitHandle);
                scheduler.CancelFrame();
                Assert.False(scheduler.HasPendingFrame);
                animation.Stop();
                scheduler.RequestFrame(animation.Frame);
                Assert.Equal((clock, 3), (scheduler.WaitHandle, animation.Runs));
            }
        );

    /// <summary>
    /// A frame's time runs from the callback's start to the GPU's end (row R2): after short callbacks whose GPU work ends 1.5 ms and
    /// 2.5 ms after their start, the margins are 4.5 ms and 5.5 ms; after one whose GPU work ends 10 ms after it, before the next
    /// signal, the next frame runs at once. A frame whose GPU has finished by the end of its callback arms no watch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scheduler whose clock is an event, with fresh statistics, and an event for the GPU that is set (no frame on it).
    /// - Frames that ask for the next one, take 0.5 ms, set the GPU's event (the frame before is done), present at once through
    ///   <c>RequestPresent</c>, whose present resets the event as the renderer does; one kind of frame sets it again before its
    ///   end (its GPU work is done by then).
    ///
    /// Steps:
    /// - Run the first frame from idle. Store the GPU's end 1.5 ms after its start, move the clock to 16.7 ms after it with the
    ///   statistics 1 ms before, and give a signal and the late start's timer.
    /// - Store the end 2.5 ms after the start of the frame that ran, move the clock a period on, and give a signal and the timer.
    /// - Make the frames finish their GPU work before their end. Store the end 10 ms after the start of the frame that ran, move the
    ///   clock a period on, and give a signal.
    ///
    /// Expected:
    /// - After the 1.5 ms and 2.5 ms frames, the signal does not run the frame and the timer does; the margins are 4.5 and 5.5 ms.
    /// - After the 10 ms frame, the signal runs the frame, with no third late start: the time read was 10 ms, not the callback's
    ///   0.5 ms.
    /// - The GPU's end was checked after each of the 4 frames and watched only for the first 3.
    /// </remarks>
    [Fact]
    public void FrameAfterALongGpuFrame_RunsAtOnce_FromTheCallbacksStartToTheGpusEnd() =>
        Run(
            (scheduler, clock, refresh, animation) =>
            {
                HANDLE gpu = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
                Assert.NotEqual(HANDLE.NULL, gpu);
                try
                {
                    double start = 0;
                    bool doneByTheEnd = false;
                    int runs = 0;
                    Action present = () =>
                    {
                        _ = ResetEvent(gpu);
                        scheduler.FramePresented();
                    };
                    Action frame = null!;
                    frame = () =>
                    {
                        runs++;
                        start = refresh.Now;
                        refresh.Now += 0.5;
                        _ = SetEvent(gpu);
                        scheduler.RequestPresent((nint)gpu, present);
                        if (doneByTheEnd)
                        {
                            _ = SetEvent(gpu);
                        }

                        scheduler.RequestFrame(frame);
                    };

                    // The GPU's end of the frame that ran, and the next refresh's signal a period after its start.
                    void Next(double gpuMilliseconds)
                    {
                        scheduler.GpuWatch!.Store((long)((start + gpuMilliseconds) * Tick));
                        refresh.Now = start + 16.6667;
                        refresh.Last = refresh.Now - 1;
                        scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                    }

                    scheduler.RequestFrame(frame);
                    scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                    Next(1.5);
                    Assert.Equal(1, runs);
                    Assert.Equal(4.5, scheduler.LateStartMargin, 3);
                    scheduler.RunFrame(WAIT.WAIT_OBJECT_0);

                    Next(2.5);
                    Assert.Equal(2, runs);
                    Assert.Equal(5.5, scheduler.LateStartMargin, 3);
                    scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
                    Assert.Equal((3, 2L), (runs, scheduler.LateStarts));

                    doneByTheEnd = true;
                    Next(10);
                    Assert.Equal((4, 2L), (runs, scheduler.LateStarts));
                    Assert.Equal((4L, 3L), (scheduler.GpuEndChecks, scheduler.GpuEndWatches));
                }
                finally
                {
                    // The watch lets go of the event before it is closed.
                    scheduler.GpuWatch?.Cancel();
                    _ = CloseHandle(gpu);
                }
            }
        );

    // Signals the animation's next frame 0.1 ms after the first refresh from now, and gives the late start's timer the margin
    // before the refresh after that when the frame waits for it. Returns whether it waited.
    private static bool Signal(Win32FrameScheduler scheduler, FakeRefresh refresh, Animation animation, double margin)
    {
        int runs = animation.Runs;
        refresh.ToNextRefresh();
        scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
        bool waited = scheduler.IsLateWaiting;
        Assert.Equal(waited ? runs : runs + 1, animation.Runs);
        if (waited)
        {
            refresh.Now = refresh.Last + refresh.Period - margin;
            scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
            Assert.Equal(runs + 1, animation.Runs);
        }

        return waited;
    }

    private void Run(Action<Win32FrameScheduler, HANDLE, FakeRefresh, Animation> test) => ui.Invoke(() => RunOnThisThread(test));

    private static void RunOnThisThread(Action<Win32FrameScheduler, HANDLE, FakeRefresh, Animation> test)
    {
        HANDLE clock = CreateEventW(null, BOOL.TRUE, BOOL.TRUE, null);
        Assert.NotEqual(HANDLE.NULL, clock);
        using var scheduler = new Win32FrameScheduler();
        var refresh = new FakeRefresh();
        try
        {
            scheduler.Now = refresh.ReadNow;
            scheduler.SetFrameClock(clock, refresh.Read, 60);
            test(scheduler, clock, refresh, new Animation(scheduler));
        }
        finally
        {
            scheduler.CancelFrame();
            _ = CloseHandle(clock);
        }
    }

    // The statistics and the counter, in milliseconds: the last displayed refresh is 1 ms before now unless a test moves it.
    private sealed class FakeRefresh
    {
        public double Now { get; set; } = 10_000;

        public double Last { get; set; } = 9_999;

        public uint Count { get; set; } = 100;

        public bool Readable { get; set; } = true;

        public double Period { get; set; } = 1000.0 / 60;

        // Shows the first refresh after now, and moves now to 0.1 ms after it, when the swap chain's object signals.
        public void ToNextRefresh()
        {
            double periods = Math.Floor((Now - Last) / Period) + 1;
            Last += periods * Period;
            Count += (uint)periods;
            Now = Last + 0.1;
        }

        public long ReadNow() => (long)(Now * Tick);

        public bool Read(out long qpcTime, out uint refreshCount)
        {
            qpcTime = Readable ? (long)(Last * Tick) : 0;
            refreshCount = Count;
            return Readable;
        }
    }

    // Frames that present and, while the animation runs, ask for the next one inside themselves.
    private sealed class Animation
    {
        private readonly Win32FrameScheduler _scheduler;
        private bool _running;

        public Animation(Win32FrameScheduler scheduler)
        {
            _scheduler = scheduler;
            Frame = () =>
            {
                Runs++;
                Body?.Invoke();
                _scheduler.FramePresented();
                if (_running)
                {
                    _scheduler.RequestFrame(Frame!);
                }
            };
        }

        public Action Frame { get; }

        public Action? Body { get; set; }

        public int Runs { get; private set; }

        // Asks for the first frame from outside (it runs at once on the first signal), which asks for the next.
        public void Start()
        {
            _running = true;
            _scheduler.RequestFrame(Frame);
            _scheduler.RunFrame(WAIT.WAIT_OBJECT_0);
        }

        public void Stop() => _running = false;
    }
}
