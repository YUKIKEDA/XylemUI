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
/// refresh from the last displayed one and the period, waits on a one-shot high-resolution timer until
/// <see cref="LateStartMarginMilliseconds"/> before it, handling messages, and runs the frame then (design §2.11, "Frames that
/// start late"). The period is derived from two refreshes at least <see cref="PeriodRefreshes"/> apart. The counts can go back
/// (the series changed when the window moved to MPO on the measuring machine, spike #687): the scheduler anchors again then, and
/// when the period is out of range. A frame asked for while no frame was pending, outside a callback (a key on a static screen,
/// which DWM composes: starting it late made input to display longer, Issue #694), and a frame after a long callback, after a
/// timeout or the timer, with unreadable statistics, or with a last displayed refresh more than
/// <see cref="StaleMilliseconds"/> old run at once.
/// </para>
/// <para>
/// The frame after one run at once on a static screen is not run at once on those grounds while the statistics have not counted
/// that frame's display: while DWM composes the window, the statistics hardly move, the check of their age ran the next frame at
/// once, and the display then showed it a refresh after the frame before, a gap of 33 ms. Until a displayed refresh comes after
/// the present of the frame run at once, the next frame waits until one period after that present (design §2.11, "The frame after
/// a frame drawn at once", row R9).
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
    /// How long before the next refresh a frame that starts late runs: the drawing of the measured scene (CPU 0.2 ms, GPU 0.1 ms)
    /// and the share of DWM and the driver. 2 ms made the p95 of input to display 43.1 ms (spike #687).
    /// </summary>
    internal const double LateStartMarginMilliseconds = 4;

    /// <summary>A callback longer than this (half the margin, <c>Present</c> included) makes the next frame run at once.</summary>
    internal const double LongCallbackMilliseconds = 2;

    /// <summary>A last displayed refresh older than this makes the frame run at once: the period's error grows with the gap.</summary>
    internal const double StaleMilliseconds = 1000;

    /// <summary>A computed wait this short or shorter is not waited.</summary>
    internal const double ShortestWaitMilliseconds = 0.5;

    /// <summary>How late a late start's wake may be before <see cref="LateWakes"/> counts it.</summary>
    internal const double LateWakeAllowanceMilliseconds = 1;

    /// <summary>How many refreshes apart the two refreshes that give the period are.</summary>
    internal const uint PeriodRefreshes = 30;

    private const double ShortestPeriodMilliseconds = 4;
    private const double LongestPeriodMilliseconds = 50;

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

    /// <summary>Gets a value indicating whether a callback is waiting for the next frame.</summary>
    public bool HasPendingFrame => _pending is not null;

    /// <summary>Gets a value indicating whether the frame clock is running. It runs only while a frame is pending.</summary>
    internal bool IsClockRunning => _timerRunning;

    /// <summary>Gets the handle the message loop waits on while a frame is pending.</summary>
    public HANDLE WaitHandle =>
        _lateWaiting ? _lateTimer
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

    /// <summary>Gets or sets a value indicating whether frames start late; the benchmarks turn it off to compare.</summary>
    internal static bool LateStartEnabled { get; set; } = true;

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
    /// start late (see the remarks), or the timer again when the object is zero. A pending frame carries over to the new clock.
    /// </summary>
    /// <param name="waitableObject">The swap chain's frame latency waitable object, or zero for the timer.</param>
    /// <param name="lastRefresh">
    /// The reader of the swap chain's last displayed refresh, or <see langword="null"/> to run each frame when the object signals.
    /// </param>
    /// <param name="refreshRate">The refresh rate of the window's monitor in Hz, used until the period is derived.</param>
    public void SetFrameClock(HANDLE waitableObject, LastRefreshReader? lastRefresh, double refreshRate)
    {
        UiThread.VerifyAccess();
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

        // A new swap chain's object starts signaled: no present is owed to it.
        _lastDidNotPresent = false;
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
        if (!_timerRunning)
        {
            StartTimer();
        }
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
        // A frame run while the late start waits (a window's timer in an OS loop, RunPendingFrames) uses the signal that wait took.
        StopLateStart();
        WaitDeadline = 0;
        Action? callback = _pending;
        _pending = null;
        if (callback is not null)
        {
            bool fromIdle = _requestedFromIdle;
            _presented = false;
            _requestedFromIdle = false;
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

    /// <summary>
    /// Returns how long to wait from <paramref name="now"/> until <paramref name="margin"/> before the first refresh after it, the
    /// refreshes coming every <paramref name="period"/> from <paramref name="refreshTime"/>. All values are in counter ticks.
    /// </summary>
    /// <param name="now">The counter now.</param>
    /// <param name="refreshTime">The counter at a displayed refresh.</param>
    /// <param name="period">The refresh period.</param>
    /// <param name="margin">The margin.</param>
    /// <returns>The wait; zero or less when that start is already past.</returns>
    internal static double WaitUntilLateStart(long now, long refreshTime, double period, double margin)
    {
        double next = refreshTime + ((Math.Floor((now - refreshTime) / period) + 1) * period);
        return next - margin - now;
    }

    // Arms the late start's timer for the frame whose signal was just taken, and returns whether the loop waits on it now.
    private bool StartLate()
    {
        if (!LateStartEnabled || _lastRefresh is null || _pending is null || _requestedFromIdle)
        {
            return false;
        }

        double frequency = Stopwatch.Frequency;
        bool afterAtOnce = _afterAtOnce;
        _afterAtOnce = false;
        if (!afterAtOnce && _lastCallbackTicks > LongCallbackMilliseconds * frequency / 1000)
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

        if (!read || _lastCallbackTicks > LongCallbackMilliseconds * frequency / 1000)
        {
            return false;
        }

        if (now - refreshTime > StaleMilliseconds * frequency / 1000)
        {
            return false;
        }

        return WaitLate(now, WaitUntilLateStart(now, refreshTime, period, LateStartMarginMilliseconds * frequency / 1000));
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
