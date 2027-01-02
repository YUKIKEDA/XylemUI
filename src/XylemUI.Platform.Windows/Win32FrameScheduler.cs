using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The frame scheduler of one window, with the Win32 frame clock that <see cref="Win32MessageLoop"/> waits on together with the
/// message queue and the other windows' (design §2.11; §6.0.1, "フレームの段").
/// </summary>
/// <remarks>
/// <para>
/// Everything here is the window's own: the callback, the clock, the count of presents, and the two timers. A timer shared by the
/// windows would run every window every 16 ms while one of them does not present. <see cref="Win32FrameClocks"/> gathers what the
/// windows wait for.
/// </para>
/// <para>
/// With a swap chain, the clock is its frame latency waitable object (<see cref="SetFrameClock(HANDLE)"/>, S7): it is signaled when the
/// swap chain can take the next frame, so frames follow the display. Before a swap chain exists, it is a high-resolution
/// waitable timer of about 60 Hz (see the period below), which runs only while a frame is requested. Either way the loop waits
/// on the clock only while a frame is pending, so an idle UI thread has nothing to wake it.
/// </para>
/// <para>
/// The swap chain's object counts like a semaphore: a wait takes one, a present gives it back. A frame callback that returns
/// without presenting (nothing changed, the window is minimized, an error) leaves it at zero, and it stays so whoever asks for
/// the next frame. The scheduler keeps whether the last callback presented (<see cref="FramePresented"/>): after one that did
/// not, the next frame waits on the timer instead, however and whenever it is asked for, and a callback that presents goes back
/// to the object (design §2.11, "Frames that do not present"). A touchpad contact that rests asks for frames that draw nothing,
/// and DirectManipulation needs one each frame (design §7, I1c). The wait on the object keeps a timeout of
/// <see cref="SwapChainWaitTimeoutMilliseconds"/>, so that an object that stays unsignaled after a present stops no frame.
/// </para>
/// <para>
/// A present that did not wait on the object (the synchronous resize path, a frame run on the timeout) gives back one signal more
/// than was taken, and every frame after it would then present one ahead and show a refresh later. The scheduler counts the
/// presents less the signals taken; when the object signals while that count is above zero, the frame is not run, and the loop
/// waits again: the frame the extra present queued is the one the display shows at that refresh (design §2.11, "Presents that
/// did not wait").
/// </para>
/// <para>
/// The object keeps a bounded number of signals (40 on the measuring machine after more presents that did not wait, PR #680's
/// review), so a long resize drag can count more than it holds. A wait that times out right after a signal was taken without a
/// frame shows that: the count goes back to zero, and the present of the frame run on that timeout is not counted, since it is
/// the only one in flight and its signal is a frame's own. Without this, each such present's own signal was taken without a
/// frame, the next wait timed out again, and the frames stayed at about 16 a second.
/// </para>
/// <para>
/// With a reader of the last displayed refresh (<see cref="SetFrameClock(HANDLE, LastRefreshReader?, double)"/>), a signal of
/// the object does not run the frame at once. The object signals right after the last frame was shown; a frame drawn then waits
/// about a refresh for the display, and a key that comes in that refresh waits for the frame after. The scheduler finds the next
/// refresh from the last displayed one and the period, waits on a one-shot high-resolution timer until a margin before it, handling
/// messages, and runs the frame then (design §2.11, "Frames that start late"). The period is derived from two refreshes at least
/// <see cref="PeriodRefreshes"/> apart. The counts can go back (the series changed when the window moved to MPO on the measuring machine, spike #687): the scheduler anchors again then, and
/// when the period is out of range. A frame asked for while no frame was pending, outside a callback (a key on a static screen,
/// which DWM composes: starting it late made input to display longer, Issue #694), and a frame after a long one, after a
/// timeout or the timer, with unreadable statistics, or with a last displayed refresh more than
/// <see cref="StaleMilliseconds"/> old run at once.
/// </para>
/// <para>
/// The margin follows how fast this window draws on this PC: what nine in ten of its last 60 frames stay within, plus
/// <see cref="LateStartSlackMilliseconds"/>, and never less than <see cref="LeastLateStartMarginMilliseconds"/> (the owner's
/// decision, Issue #2348). With 4 ms for every PC, an Iris Plus whose frames take about 3 ms lost 13 to 20 refreshes in 600 frames.
/// </para>
/// <para>
/// The signal of a refresh can come 0.1 to 0.3 ms before the time the statistics foretell for it. A frame started then cannot reach
/// that refresh, so the scheduler takes the one after as the next. Without this the start was found past, and the frame ran at once
/// among late ones: about one frame in five on an Iris Plus with a margin of 8 to 10 ms (Issue #2088). What a frame takes is the
/// time of nine in ten here too, and at least <see cref="LeastReachMilliseconds"/>.
/// </para>
/// <para>
/// A frame's time runs from its callback's start to its GPU's end. A frame after one longer than the margin runs at once, so that a
/// scene that turns heavy loses one refresh and not one for each frame until the margin follows; so does every frame while the margin
/// would be over <see cref="MostLateStartMarginMilliseconds"/> or not shorter than the period. The GPU's end is
/// read at the callback's end, from the event of the frame it presented, without waiting; a frame whose GPU has not finished by then has its end read by a thread pool
/// wait (<see cref="GpuDoneWatch"/>), only while a late start can follow (design §2.11, "待たない場合", row R2).
/// </para>
/// <para>
/// The frame after one run at once on a static screen is not run at once on those grounds while the statistics have not counted
/// that frame's display: while DWM composes the window, the statistics hardly move, the check of their age ran the next frame at
/// once, and the display then showed it a refresh after the frame before, a gap of 33 ms. Until a displayed refresh comes after
/// the present of the frame run at once, the next frame waits until one period after that present (design §2.11, "The frame after
/// a frame drawn at once", row R9).
/// </para>
/// <para>
/// A callback whose GPU has not finished the frame presented before asks for its present (<see cref="RequestPresent"/>) in place of
/// presenting, so that the thread does not stop inside <c>Present</c>. The scheduler then waits on the GPU's event in place of its
/// clock, with the window's messages, for at most <see cref="PresentWaitLimitMilliseconds"/>, and presents when it is set; no frame
/// runs before that, and a frame asked for meanwhile waits on the clock after it. Inside the synchronous resize path, which handles
/// no message, the wait is in place and shares <see cref="ResizeWaitLimitMilliseconds"/> from the size message's start; past it, the
/// frame is not presented (design §2.11, "GPU を待つ間も UI スレッドを止めない", row R2).
/// </para>
/// </remarks>
internal sealed unsafe class Win32FrameScheduler : IFrameScheduler, IDisposable
{
    // About 60 Hz, as a stand-in until S7. SetWaitableTimer takes the first due time in 100 ns units (negative is relative) and the
    // period in whole milliseconds, so the first frame comes after 16.667 ms and later ones every 16 ms (62.5 Hz).
    private const long FirstDueTime100ns = -166_667;
    private const int PeriodMilliseconds = 16;

    /// <summary>
    /// The longest the loop waits on a swap chain's object for a pending frame: three frames at 60 Hz.
    /// </summary>
    internal const uint SwapChainWaitTimeoutMilliseconds = 50;

    /// <summary>
    /// The least time before the next refresh at which a frame that starts late runs, also on a PC that draws in a few tenths of a
    /// millisecond. 2 ms made the p95 of input to display 43.1 ms there (spike #687).
    /// </summary>
    internal const double LeastLateStartMarginMilliseconds = 4;

    /// <summary>
    /// What the margin adds to the drawing time: the share of DWM and the driver, and how much frames vary. On an Iris Plus, 2 ms
    /// still lost up to 6 refreshes in 600 frames and 3 ms at most 2 (Issue #2348).
    /// </summary>
    internal const double LateStartSlackMilliseconds = 3;

    /// <summary>With a margin over this, frames run at once: little of a 60 Hz period is left to wait.</summary>
    internal const double MostLateStartMarginMilliseconds = 12;

    /// <summary>
    /// The least time a frame is taken to need to reach a refresh: more than a signal comes early (up to 0.3 ms, Issue #2088), for
    /// a PC whose frames are shorter than that.
    /// </summary>
    internal const double LeastReachMilliseconds = 0.5;

    /// <summary>A last displayed refresh older than this makes the frame run at once: the period's error grows with the gap.</summary>
    internal const double StaleMilliseconds = 1000;

    /// <summary>A computed wait this short or shorter is not waited.</summary>
    internal const double ShortestWaitMilliseconds = 0.5;

    /// <summary>How late a late start's wake may be before <see cref="LateWakes"/> counts it.</summary>
    internal const double LateWakeAllowanceMilliseconds = 1;

    /// <summary>How many refreshes apart the two refreshes that give the period are.</summary>
    internal const uint PeriodRefreshes = 30;

    /// <summary>
    /// The longest the loop waits for the GPU's event of a frame before it presents the frame anyway (design §2.11, "待ちの上限").
    /// </summary>
    internal const double PresentWaitLimitMilliseconds = 500;

    /// <summary>
    /// The longest the synchronous resize path waits for the GPU, in all, from the start of its size message (design §2.11, "同期の
    /// リサイズ"; Flutter waits as long for a frame of the new size).
    /// </summary>
    internal const double ResizeWaitLimitMilliseconds = 100;

    private const double ShortestPeriodMilliseconds = 4;
    private const double LongestPeriodMilliseconds = 50;

    // How long this window's last frames took: each window draws its own scene, so each has its own margin.
    private readonly FrameTimes _frameTimes = new();

    private HANDLE _timer;

    // The one-shot timer that a frame which starts late waits on.
    private HANDLE _lateTimer;
    private HANDLE _swapChainClock;
    private Action? _pending;
    private bool _timerRunning;

    // Whether the callback running has presented, and whether the last one that ran did not: the swap chain's object is then
    // unsignaled until a present, so the clock is the timer.
    private bool _presented;
    private bool _lastDidNotPresent;

    // The presents reported on the swap chain's clock less the signals taken from its object: above zero after a present that
    // did not wait, below zero after a frame that took a signal and did not present.
    private int _owed;

    // Whether the last signal was taken without a frame, and whether the frame running was run on a timeout that came right
    // after one (its present is then not counted).
    private bool _lastSignalTaken;
    private bool _presentNotOwed;

    // The late start: the reader of the last displayed refresh, and whether the loop waits on the late start's timer now (the
    // signal for the pending frame is taken).
    private LastRefreshReader? _lastRefresh;
    private bool _lateWaiting;
    private long _lateStartAt;

    // The period in counter ticks (zero before it is derived; the monitor's rate is used then) and the refresh it is derived from.
    private double _nominalPeriod = Stopwatch.Frequency / 60.0;
    private double _period;
    private long _anchorTime;
    private uint _anchorCount;
    private bool _anchored;

    // The length of the last callback, in counter ticks.
    private long _lastCallbackTicks;

    // Whether a callback runs now, and whether the pending frame was asked for while none was pending and outside a callback (a
    // key on a static screen): such a frame runs at once (design §2.11, "Frames that start late", Issue #694).
    private bool _inCallback;
    private bool _requestedFromIdle;

    // Whether the last callback that ran was asked for from idle and presented, and the counter right after it: until the
    // statistics count a refresh after that, the next frame waits a period from it (design §2.11, row R9).
    private bool _afterAtOnce;
    private long _atOnceAt;

    // The present that waits for the GPU (RequestPresent): its event, its deadline, whether the frame's present is owed to the
    // swap chain's object, and whether the frame after it waited for the GPU (it does not start late then).
    private Action? _present;
    private HANDLE _gpuDone;
    private long _presentDeadline;
    private bool _presentOwed;
    private bool _waitedForGpu;

    // The frame's time to the GPU's end (design §2.11, row R2): the event of the frame the running callback presented at once; and,
    // for the last callback, the watch of its GPU's end, the counter at the callback's start, and the frame's number in the watch
    // (0 when it was not armed).
    private HANDLE _presentedDone;
    private GpuDoneWatch? _gpuWatch;
    private long _watchedFrom;
    private ushort _watchedFrame;

    // The end of the synchronous resize path's waits for the GPU (BeginResize), 0 outside it; and whether it gave up a frame.
    private long _resizeDeadline;
    private bool _resizeDropped;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32FrameScheduler"/> class with its high-resolution timer as the clock.
    /// </summary>
    /// <exception cref="Win32Exception">The timer could not be created.</exception>
    public Win32FrameScheduler()
    {
        _timer = CreateWaitableTimerExW(null, null, (uint)CREATE.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, (uint)TIMER_ALL_ACCESS);
        if (_timer == HANDLE.NULL)
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        _lateTimer = CreateWaitableTimerExW(null, null, (uint)CREATE.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, (uint)TIMER_ALL_ACCESS);
        if (_lateTimer == HANDLE.NULL)
        {
            int error = Marshal.GetLastSystemError();
            _ = CloseHandle(_timer);
            throw new Win32Exception(error);
        }
    }

    /// <summary>Gets a value indicating whether a callback is waiting for the next frame, or a frame for its present.</summary>
    public bool HasPendingFrame => _pending is not null || _present is not null;

    /// <summary>Gets a value indicating whether a frame drawn waits for the GPU before its present (<see cref="RequestPresent"/>).</summary>
    internal bool IsPresentWaiting => _present is not null;

    /// <summary>Gets the number of presents that waited for the GPU, for the benchmarks and the tests.</summary>
    internal long GpuWaits { get; private set; }

    /// <summary>
    /// Gets the number of presents made because the GPU's event was not set within <see cref="PresentWaitLimitMilliseconds"/>.
    /// </summary>
    internal long GpuWaitTimeouts { get; private set; }

    /// <summary>
    /// Gets the number of frames the synchronous resize path drew and did not present, as the GPU did not finish within
    /// <see cref="ResizeWaitLimitMilliseconds"/>.
    /// </summary>
    internal long ResizeFramesDropped { get; private set; }

    /// <summary>
    /// Gets the number of callbacks that presented at once and after which a late start could follow, so that the GPU's end of the
    /// frame was read at the callback's end, for the benchmarks.
    /// </summary>
    internal long GpuEndChecks { get; private set; }

    /// <summary>
    /// Gets the number of those frames whose GPU had not finished at the callback's end, so that the thread pool waited for its end,
    /// for the benchmarks.
    /// </summary>
    internal long GpuEndWatches { get; private set; }

    /// <summary>Gets the watch of the GPU's end, once a frame armed it; the tests store its time.</summary>
    internal GpuDoneWatch? GpuWatch => _gpuWatch;

    /// <summary>Gets a value indicating whether the frame clock is running. It runs only while a frame is pending.</summary>
    internal bool IsClockRunning => _timerRunning;

    /// <summary>Gets the handle the message loop waits on while a frame is pending.</summary>
    public HANDLE WaitHandle =>
        _present is not null ? _gpuDone
        : _lateWaiting ? _lateTimer
        : UsesTimer ? _timer
        : _swapChainClock;

    /// <summary>
    /// Gets the counter value at which the loop runs the pending frame although <see cref="WaitHandle"/> was not signaled: set when
    /// the loop starts to wait for the swap chain's object (<see cref="StartWait"/>), 0 without a wait for it. A timer needs none.
    /// </summary>
    internal long WaitDeadline { get; private set; }

    /// <summary>Gets the loop's schedulers that this one is of; <see langword="null"/> for one no loop waits for, in the tests.</summary>
    internal Win32FrameClocks? Clocks { get; init; }

    /// <summary>Gets the number of frames run because the wait on the swap chain's object timed out, for the benchmarks.</summary>
    internal long ClockTimeouts { get; private set; }

    /// <summary>
    /// Gets the number of signals of the swap chain's object taken without running a frame, one for each present that did not
    /// wait (see the remarks), for the benchmarks.
    /// </summary>
    internal long SignalsOwed { get; private set; }

    /// <summary>Gets a value indicating whether the loop waits on the late start's timer now, for the benchmarks.</summary>
    internal bool IsLateWaiting => _lateWaiting;

    /// <summary>Gets the number of frames that waited for their late start, for the benchmarks.</summary>
    internal long LateStarts { get; private set; }

    /// <summary>Gets the margin of the late start that the last frames give, in milliseconds, for the benchmarks.</summary>
    internal double LateStartMargin =>
        Math.Max(LeastLateStartMarginMilliseconds, (_frameTimes.Percentile90 * 1000.0 / Stopwatch.Frequency) + LateStartSlackMilliseconds);

    /// <summary>
    /// Gets the number of frames that the statistics' count of a frame run at once held to a period after its present (see the
    /// remarks), for the benchmarks.
    /// </summary>
    internal long WaitsAfterAtOnce { get; private set; }

    /// <summary>
    /// Gets the number of late starts whose timer woke the loop more than <see cref="LateWakeAllowanceMilliseconds"/> after the
    /// start it was set for, and the latest such wake in milliseconds, for the benchmarks.
    /// </summary>
    internal (long Count, double LatestMilliseconds) LateWakes { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether a present waits for the GPU with the messages (<see cref="RequestPresent"/>); the
    /// tests and the benchmarks turn it off to compare with presenting at once, which stops the thread inside <c>Present</c>.
    /// </summary>
    internal static bool WaitsForGpu { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether frames start late; the benchmarks turn it off to compare.</summary>
    internal static bool LateStartEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a frame's time runs to its GPU's end, not its callback's; the benchmarks turn
    /// it off to compare with the callback's length alone, as before row R2.
    /// </summary>
    internal static bool ReadsGpuEnd { get; set; } = true;

    /// <inheritdoc/>
    public TimeSpan? RefreshInterval => TimeSpan.FromSeconds((_period > 0 ? _period : _nominalPeriod) / Stopwatch.Frequency);

    /// <summary>Gets the refresh period derived from the statistics, in milliseconds; zero before it is derived.</summary>
    internal double DerivedPeriodMilliseconds => _period * 1000.0 / Stopwatch.Frequency;

    /// <summary>Gets or sets the clock of the late start, in <see cref="Stopwatch"/> ticks; the tests set a fake one.</summary>
    internal Func<long> Now { get; set; } = Stopwatch.GetTimestamp;

    // The timer is the clock without a swap chain, and after a callback that did not present.
    private bool UsesTimer => _swapChainClock == HANDLE.NULL || _lastDidNotPresent;

    /// <summary>
    /// Uses a swap chain's frame latency waitable object as the clock, or the timer again when it is zero. A pending frame
    /// carries over to the new clock.
    /// </summary>
    /// <param name="waitableObject">The swap chain's frame latency waitable object, or zero for the timer.</param>
    public void SetFrameClock(HANDLE waitableObject) => SetFrameClock(waitableObject, null, 60);

    /// <summary>
    /// Uses a swap chain's frame latency waitable object as the clock, with a reader of its last displayed refresh so that frames
    /// start late (see the remarks), or the timer again when the object is zero. A pending frame carries over to the new clock; a
    /// present that waits for the GPU is dropped, as its frame was drawn for the swap chain before.
    /// </summary>
    /// <param name="waitableObject">The swap chain's frame latency waitable object, or zero for the timer.</param>
    /// <param name="lastRefresh">
    /// The reader of the swap chain's last displayed refresh, or <see langword="null"/> to run each frame when the object signals.
    /// </param>
    /// <param name="refreshRate">The refresh rate of the window's monitor in Hz, used until the period is derived.</param>
    public void SetFrameClock(HANDLE waitableObject, LastRefreshReader? lastRefresh, double refreshRate)
    {
        UiThread.VerifyAccess();
        (_present, _gpuDone) = (null, HANDLE.NULL);
        StopTimer();
        StopLateStart();
        WaitDeadline = 0;
        _swapChainClock = waitableObject;
        _lastRefresh = waitableObject == HANDLE.NULL ? null : lastRefresh;
        _nominalPeriod = Stopwatch.Frequency / (refreshRate > 0 ? refreshRate : 60);
        _period = 0;
        _anchored = false;
        _lastCallbackTicks = 0;
        _afterAtOnce = false;

        // The device was lost, or the swap chain replaced: the watch lets go of the event of the frame before.
        _gpuWatch?.Cancel();
        _watchedFrame = 0;
        _frameTimes.Clear();

        // A new swap chain's object starts signaled: no present is owed to it. The present that runs now, when a native view's
        // first frame replaced the swap chain inside it, is counted for the new object, also after a wait that timed out.
        _lastDidNotPresent = false;
        _presentNotOwed = false;
        _owed = 0;
        _lastSignalTaken = false;
        if (_pending is not null)
        {
            StartTimer();
        }
    }

    /// <inheritdoc />
    public void RequestFrame(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        UiThread.VerifyAccess();

        // A callback that closed its window can still ask for the next frame: no loop would run it, and the timers are closed.
        if (_disposed)
        {
            return;
        }

        if (_pending is null)
        {
            _requestedFromIdle = !_inCallback;
        }

        _pending = callback;

        // While a frame waits for its present, the clock starts after it (at most one frame drawn and not presented).
        if (!_timerRunning && _present is null)
        {
            StartTimer();
        }
    }

    /// <inheritdoc />
    public void RequestPresent(nint gpuDone, Action present)
    {
        ArgumentNullException.ThrowIfNull(present);
        UiThread.VerifyAccess();
        var done = (HANDLE)gpuDone;
        if (_disposed || !WaitsForGpu || done == HANDLE.NULL || WaitForSingleObject(done, 0) == WAIT.WAIT_OBJECT_0)
        {
            present();

            // The event now tells when the GPU finishes this frame (the target's event of the frame presented last).
            if (_inCallback)
            {
                _presentedDone = done;
            }

            return;
        }

        GpuWaits++;
        if (_resizeDeadline != 0)
        {
            // Inside the size message no message is handled: the wait is here, for what is left of the resize's.
            if (WaitInResize(done))
            {
                present();
            }
            else
            {
                ResizeFramesDropped++;
                _resizeDropped = true;
            }

            return;
        }

        // The loop waits on the event in place of the clock, with the messages (design §2.11, "待つ順", step 4).
        _present = present;
        _gpuDone = done;
        _presentDeadline = Now() + (long)(PresentWaitLimitMilliseconds * Stopwatch.Frequency / 1000);
        _presentOwed = !_presentNotOwed;
        WaitDeadline = 0;
        StopTimer();
        StopLateStart();
    }

    /// <summary>
    /// Starts the synchronous resize path's waits for the GPU (design §2.11, "同期のリサイズ"): a frame drawn and not presented is
    /// dropped, as the new size's buffers take none of it, and the waits from here on share
    /// <see cref="ResizeWaitLimitMilliseconds"/>. <see cref="EndResize"/> ends them.
    /// </summary>
    internal void BeginResize()
    {
        UiThread.VerifyAccess();
        DropPresent();
        _resizeDropped = false;
        _resizeDeadline = Now() + (long)(ResizeWaitLimitMilliseconds * Stopwatch.Frequency / 1000);
    }

    /// <summary>
    /// Waits, inside the synchronous resize path, for the GPU to finish the frame presented last, for what is left of the
    /// resize's waits: before the swap chain's buffers take the new size (design §2.11, "同期のリサイズ").
    /// </summary>
    /// <param name="gpuDone">The target's event (<c>LastFrameDoneEvent</c>); 0 when it cannot be waited for.</param>
    /// <returns><see langword="false"/> when the wait ran out.</returns>
    internal bool WaitForGpuInResize(nint gpuDone)
    {
        var done = (HANDLE)gpuDone;
        return done == HANDLE.NULL || _resizeDeadline == 0 || WaitInResize(done);
    }

    /// <summary>
    /// Ends the synchronous resize path's waits, and returns whether it drew a frame it did not present: the caller then asks for a
    /// frame that draws it again.
    /// </summary>
    /// <returns><see langword="true"/> when a frame was given up.</returns>
    internal bool EndResize()
    {
        _resizeDeadline = 0;
        bool dropped = _resizeDropped;
        _resizeDropped = false;
        return dropped;
    }

    /// <inheritdoc />
    public void CancelFrame()
    {
        UiThread.VerifyAccess();
        _pending = null;
        WaitDeadline = 0;
        StopTimer();
        StopLateStart();
    }

    // Drops the present that waits for the GPU, if any; a frame asked for meanwhile waits on the clock from here on.
    private void DropPresent()
    {
        if (_present is null)
        {
            return;
        }

        (_present, _gpuDone) = (null, HANDLE.NULL);
        WaitDeadline = 0;
        if (_pending is not null && !_timerRunning)
        {
            StartTimer();
        }
    }

    // The wait for the GPU inside the size message, until the resize's deadline.
    private bool WaitInResize(HANDLE done)
    {
        double left = (_resizeDeadline - Now()) * 1000.0 / Stopwatch.Frequency;
        uint milliseconds = left > 0 ? (uint)Math.Ceiling(left) : 0;
        return WaitForSingleObject(done, milliseconds) == WAIT.WAIT_OBJECT_0;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A present outside a callback (the synchronous resize path, design §2.11.1) gives the swap chain's object back too, so the
    /// clock goes back to it at once.
    /// </remarks>
    public void FramePresented()
    {
        // A present outside a callback while the late start waits (the synchronous resize path, which a WM_SIZE runs inside the
        // OS's modal loop) uses the signal that wait took: the wait ends, and the pending frame waits on the object again
        // (PR #695's review).
        if (!_inCallback && _lateWaiting)
        {
            StopLateStart();
        }

        _presented = true;
        _lastDidNotPresent = false;
        if (_swapChainClock != HANDLE.NULL && !_presentNotOwed)
        {
            _owed++;
        }
    }

    /// <summary>
    /// Takes the signals the swap chain's object already holds for presents that did not wait, without waiting: called after the
    /// synchronous resize path's present and the wait for DWM's composition that showed it (design §2.11, "Presents that did not
    /// wait", row RS1). Each signal taken lowers the count; no more are taken than are counted, and the first wait that finds the
    /// object unsignaled ends it, so the rest stay counted for the loop's waits.
    /// </summary>
    /// <remarks>
    /// The composition shows the present, so its signal has come. Without this, a resize drag of more than 40 presents counted more
    /// than the object holds, and the frame after the drag ran on the wait's timeout, 50 ms late (row RS1's first measurement).
    /// </remarks>
    internal void TakeOwedSignals()
    {
        UiThread.VerifyAccess();
        while (_owed > 0 && _swapChainClock != HANDLE.NULL && WaitForSingleObject(_swapChainClock, 0) == WAIT.WAIT_OBJECT_0)
        {
            _owed--;
            SignalsOwed++;
        }
    }

    /// <summary>
    /// Tells the scheduler that the loop waits for its pending frame from <paramref name="now"/> on, if it did not already.
    /// </summary>
    /// <param name="now">The counter now.</param>
    /// <returns>The deadline of the wait (<see cref="WaitDeadline"/>); <see cref="long.MaxValue"/> for a wait on a timer.</returns>
    internal long StartWait(long now)
    {
        if (_present is not null)
        {
            WaitDeadline = _presentDeadline;
            return WaitDeadline;
        }

        if (_lateWaiting || UsesTimer)
        {
            WaitDeadline = 0;
            return long.MaxValue;
        }

        if (WaitDeadline == 0)
        {
            WaitDeadline = now + (SwapChainWaitTimeoutMilliseconds * Stopwatch.Frequency / 1000);
        }

        return WaitDeadline;
    }

    /// <summary>
    /// Drops the pending frame, takes the scheduler out of the loop's wait, and closes the timers. A second call does nothing.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        CancelFrame();
        (_present, _gpuDone) = (null, HANDLE.NULL);

        // Before the renderer closes the event the watch may wait on (Win32PlatformWindow.Dispose).
        _gpuWatch?.Dispose();
        _gpuWatch = null;
        _disposed = true;
        Clocks?.Remove(this);
        _ = CloseHandle(_timer);
        _ = CloseHandle(_lateTimer);

        // The values may be another object's from here on.
        (_timer, _lateTimer) = (HANDLE.NULL, HANDLE.NULL);
    }

    /// <summary>
    /// Takes the result of the loop's wait on <see cref="WaitHandle"/> and runs the pending callback, unless the swap chain's
    /// object signaled for a present that did not wait: that signal is taken and the frame stays pending.
    /// </summary>
    /// <param name="waitResult"><c>WAIT_OBJECT_0</c> when the handle was signaled, <c>WAIT_TIMEOUT</c> when the wait timed out.</param>
    internal void RunFrame(uint waitResult)
    {
        WaitDeadline = 0;

        // The GPU's event, or the limit of its wait: the frame drawn is presented, and the frame asked for meanwhile waits on the
        // clock from here on.
        if (_present is not null)
        {
            if (waitResult != WAIT.WAIT_OBJECT_0)
            {
                GpuWaitTimeouts++;
            }

            RunPresent();
            return;
        }

        // The late start's timer came: the signal for this frame was taken when the wait began.
        if (_lateWaiting)
        {
            _lateWaiting = false;
            LateStarts++;
            double late = (Now() - _lateStartAt) * 1000.0 / Stopwatch.Frequency;
            if (late > LateWakeAllowanceMilliseconds)
            {
                LateWakes = (LateWakes.Count + 1, Math.Max(LateWakes.LatestMilliseconds, late));
            }

            RunFrame();
            return;
        }

        bool signaled = false;
        if (!UsesTimer)
        {
            if (waitResult == WAIT.WAIT_OBJECT_0)
            {
                _owed--;
                if (_owed >= 0)
                {
                    SignalsOwed++;
                    _lastSignalTaken = true;
                    return;
                }

                signaled = true;
            }
            else
            {
                ClockTimeouts++;

                // The object held fewer signals than were counted (see the class remarks).
                if (_lastSignalTaken)
                {
                    _owed = 0;
                    _presentNotOwed = true;
                }
            }
        }

        _lastSignalTaken = false;
        if (signaled && StartLate())
        {
            return;
        }

        RunFrame();
        _presentNotOwed = false;
    }

    /// <summary>
    /// Runs the pending callback, with no wait taken for it (a window's timer while an OS loop runs, design §2.11.1).
    /// </summary>
    internal void RunFrame()
    {
        // A frame that waits for its present, in an OS loop (RunPendingFrames): presented when the GPU has finished or the wait ran out.
        if (_present is not null)
        {
            bool done = WaitForSingleObject(_gpuDone, 0) == WAIT.WAIT_OBJECT_0;
            if (!done && Now() < _presentDeadline)
            {
                return;
            }

            if (!done)
            {
                GpuWaitTimeouts++;
            }

            RunPresent();
            return;
        }

        // A frame run while the late start waits (a window's timer in an OS loop, RunPendingFrames) uses the signal that wait took.
        StopLateStart();
        WaitDeadline = 0;
        Action? callback = _pending;
        _pending = null;
        if (callback is not null)
        {
            bool fromIdle = _requestedFromIdle;
            _presented = false;

            // Read by the late start before this frame (StartLate); a frame on the timer leaves it to none after.
            _waitedForGpu = false;
            _requestedFromIdle = false;
            (_presentedDone, _watchedFrame) = (HANDLE.NULL, 0);
            _inCallback = true;
            long start = Now();
            try
            {
                callback();
            }
            catch (Exception exception)
            {
                ErrorReporting.Report(exception, ExceptionSource.Window);
            }
            finally
            {
                _inCallback = false;
            }

            long end = Now();
            _lastCallbackTicks = end - start;
            (_afterAtOnce, _atOnceAt) = (fromIdle && _presented, end);
            WatchGpu(start);

            // A callback that asked for its present has not presented yet: what it did is known when the present runs.
            if (_present is not null)
            {
                return;
            }

            _lastDidNotPresent = !_presented;
        }

        // The callback may have asked for the next frame; keep the timer running only then, and only while it is the clock. A
        // request made later starts it (RequestFrame).
        if (_pending is null || !UsesTimer)
        {
            StopTimer();
        }
        else if (!_timerRunning)
        {
            StartTimer();
        }
    }

    // Runs the present that waited for the GPU as the end of its frame's callback: whether it presented decides the clock, as after
    // a callback (design §2.11, "Present が返す状態"), and the frame after it does not start late.
    private void RunPresent()
    {
        Action present = _present!;
        (_present, _gpuDone) = (null, HANDLE.NULL);
        _presented = false;
        _presentNotOwed = !_presentOwed;
        _inCallback = true;
        try
        {
            present();
        }
        catch (Exception exception)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }
        finally
        {
            _inCallback = false;
            _presentNotOwed = false;
        }

        _lastDidNotPresent = !_presented;
        _afterAtOnce = false;
        _waitedForGpu = true;
        if (_pending is null || !UsesTimer)
        {
            StopTimer();
        }
        else if (!_timerRunning)
        {
            StartTimer();
        }
    }

    /// <summary>
    /// Returns how long to wait from <paramref name="now"/> until <paramref name="margin"/> before the first refresh that a frame of
    /// <paramref name="frame"/> started now can reach, the refreshes coming every <paramref name="period"/> from
    /// <paramref name="refreshTime"/>. All values are in counter ticks.
    /// </summary>
    /// <param name="now">The counter now.</param>
    /// <param name="refreshTime">The counter at a displayed refresh.</param>
    /// <param name="period">The refresh period.</param>
    /// <param name="margin">The margin.</param>
    /// <param name="frame">The time a frame is taken to need, from its callback's start to its GPU's end.</param>
    /// <returns>The wait; zero or less when that start is already past.</returns>
    internal static double WaitUntilLateStart(long now, long refreshTime, double period, double margin, double frame)
    {
        double next = refreshTime + ((Math.Floor((now + frame - refreshTime) / period) + 1) * period);
        return next - margin - now;
    }

    // After a callback that presented at once, while a late start can follow it: when the GPU has not finished the frame by now,
    // the watch reads when it does, for the margin of the next (design §2.11, row R2). A frame whose GPU has finished ends here.
    private void WatchGpu(long start)
    {
        HANDLE done = _presentedDone;
        _presentedDone = HANDLE.NULL;
        if (
            done == HANDLE.NULL
            || !ReadsGpuEnd
            || !LateStartEnabled
            || _lastRefresh is null
            || _pending is null
            || _requestedFromIdle
            || _lastCallbackTicks > MostLateStartMarginMilliseconds * Stopwatch.Frequency / 1000
        )
        {
            return;
        }

        GpuEndChecks++;
        if (WaitForSingleObject(done, 0) == WAIT.WAIT_OBJECT_0)
        {
            return;
        }

        GpuEndWatches++;
        _gpuWatch ??= new GpuDoneWatch();
        _watchedFrame = _gpuWatch.Arm(done);
        _watchedFrom = start;
    }

    // The last frame's time from its callback's start to its GPU's end: the callback's length when the GPU had finished by its end;
    // with the watch armed, until the end it stored, or until now when it stored none (the GPU has not finished, or the pool's
    // callback is a few microseconds late): the frame is long either way.
    private long FrameTicks()
    {
        ushort frame = _watchedFrame;
        if (frame == 0)
        {
            return _lastCallbackTicks;
        }

        _watchedFrame = 0;
        long now = Now();
        return _gpuWatch!.TryRead(frame, now, out long doneAt) ? Math.Max(doneAt - _watchedFrom, _lastCallbackTicks) : now - _watchedFrom;
    }

    // Arms the late start's timer for the frame whose signal was just taken, and returns whether the loop waits on it now.
    private bool StartLate()
    {
        // The frame after one that waited for the GPU starts at once: a late start would send the GPU its commands later
        // (design §2.11, "遅く描き始めるフレーム（上の R3）との関係").
        if (_waitedForGpu)
        {
            _waitedForGpu = false;
            return false;
        }

        if (!LateStartEnabled || _lastRefresh is null || _pending is null || _requestedFromIdle)
        {
            return false;
        }

        double frequency = Stopwatch.Frequency;
        bool afterAtOnce = _afterAtOnce;
        _afterAtOnce = false;

        // The last frame counts toward the margin; after one longer than the margin, this one does not wait (design §2.11,
        // "待たない場合").
        long frameTicks = FrameTicks();
        _frameTimes.Add(frameTicks);
        double marginMilliseconds = LateStartMargin;
        double margin = marginMilliseconds * frequency / 1000;
        bool tooLong = frameTicks > margin || marginMilliseconds > MostLateStartMarginMilliseconds;
        if (!afterAtOnce && tooLong)
        {
            return false;
        }

        bool read = _lastRefresh(out long refreshTime, out uint refreshCount) && refreshTime != 0;
        if (read)
        {
            UpdatePeriod(refreshTime, refreshCount);
        }

        long now = Now();
        double period = _period > 0 ? _period : _nominalPeriod;

        // The frame run at once before this one is not counted as displayed yet: a period after its present, whatever the
        // callback's length and the statistics' age (see the remarks).
        if (afterAtOnce && (!read || refreshTime < _atOnceAt))
        {
            WaitsAfterAtOnce++;
            return WaitLate(now, _atOnceAt + period - now);
        }

        if (!read || tooLong || margin >= period)
        {
            return false;
        }

        if (now - refreshTime > StaleMilliseconds * frequency / 1000)
        {
            return false;
        }

        double reach = Math.Max(_frameTimes.Percentile90, LeastReachMilliseconds * frequency / 1000);
        return WaitLate(now, WaitUntilLateStart(now, refreshTime, period, margin, reach));
    }

    // Arms the late start's timer to wake after wait counter ticks from now, unless that is too short to wait.
    private bool WaitLate(long now, double wait)
    {
        double waitMilliseconds = wait * 1000 / Stopwatch.Frequency;
        if (waitMilliseconds <= ShortestWaitMilliseconds)
        {
            return false;
        }

        LARGE_INTEGER dueTime = default;
        dueTime.QuadPart = -(long)(waitMilliseconds * 10_000);
        if (!SetWaitableTimer(_lateTimer, &dueTime, 0, null, null, BOOL.FALSE))
        {
            return false;
        }

        _lateWaiting = true;
        _lateStartAt = now + (long)wait;
        return true;
    }

    // Derives the period from the anchor and this refresh, or anchors again when the count went back or the period is out of
    // range (see the remarks).
    private void UpdatePeriod(long refreshTime, uint refreshCount)
    {
        if (!_anchored || refreshCount < _anchorCount)
        {
            (_anchorTime, _anchorCount, _anchored) = (refreshTime, refreshCount, true);
            return;
        }

        uint refreshes = refreshCount - _anchorCount;
        if (refreshes < PeriodRefreshes)
        {
            return;
        }

        double period = (double)(refreshTime - _anchorTime) / refreshes;
        double periodMilliseconds = period * 1000 / Stopwatch.Frequency;
        if (periodMilliseconds is > ShortestPeriodMilliseconds and < LongestPeriodMilliseconds)
        {
            _period = period;
        }
        else
        {
            (_anchorTime, _anchorCount) = (refreshTime, refreshCount);
        }
    }

    private void StopLateStart()
    {
        if (_lateWaiting)
        {
            _ = CancelWaitableTimer(_lateTimer);
            _lateWaiting = false;
        }
    }

    // The swap chain's object signals by itself; only the timer has to be armed.
    private void StartTimer()
    {
        if (!UsesTimer)
        {
            return;
        }

        LARGE_INTEGER dueTime = default;
        dueTime.QuadPart = FirstDueTime100ns;
        if (!SetWaitableTimer(_timer, &dueTime, PeriodMilliseconds, null, null, BOOL.FALSE))
        {
            throw new Win32Exception(Marshal.GetLastSystemError());
        }

        _timerRunning = true;
    }

    private void StopTimer()
    {
        if (_timerRunning)
        {
            _ = CancelWaitableTimer(_timer);
            _timerRunning = false;
        }
    }
}
