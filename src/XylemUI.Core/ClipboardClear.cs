namespace XylemUI;

/// <summary>
/// The request of <see cref="IClipboard.ClearAfter"/> that a clipboard holds (design §6.0, "時間で消す（行 PL6）"): at most one, which
/// clears what the clipboard wrote last when its time comes, and only while that is still on the clipboard. A clipboard makes one
/// and gives it the two calls that need its OS (<see cref="IOwner"/>).
/// </summary>
/// <remarks>
/// The time is the app's clock: the deadline is measured with <see cref="TimeProvider.GetTimestamp"/>, which on Windows counts the time the PC
/// sleeps, and the timer only wakes the check, which compares the deadline again. Every call is on the UI thread; the timer's
/// callback comes on another and is posted to the UI thread's queue (<paramref name="queue"/>).
/// </remarks>
/// <param name="time">The app's clock.</param>
/// <param name="queue">The UI thread's queue, where the check runs.</param>
/// <param name="owner">Checks and clears the clipboard.</param>
internal sealed class ClipboardClear(TimeProvider time, SynchronizationContext queue, ClipboardClear.IOwner owner) : IClipboardClear
{
    /// <summary>The longest time, as for <c>Task.Delay</c>: 4,294,967,294 ms.</summary>
    internal static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>How long the clear waits before it opens again a clipboard another program holds open.</summary>
    internal static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>How long the clear at the app's end tries to open a clipboard another program holds open (作り手の選択).</summary>
    internal static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(1);

    private ITimer? _timer;
    private bool _pending;
    private ulong _mark;
    private long _start;
    private TimeSpan _delay;

    // Changed by every arming and every cancel: a timer's callback, or a check it posted, of an older arming does nothing.
    private int _arming;

    /// <summary>What <see cref="IOwner.TryClear"/> did.</summary>
    internal enum Outcome
    {
        /// <summary>The clipboard held what was written, and is empty now.</summary>
        Cleared,

        /// <summary>The clipboard holds something else: another program wrote, or it was emptied.</summary>
        NotOurs,

        /// <summary>Another program holds the clipboard open, and it still held what was written when last read.</summary>
        Busy,
    }

    /// <summary>The calls of the clipboard's OS.</summary>
    internal interface IOwner
    {
        /// <summary>Returns whether the clipboard still holds what was written with <paramref name="mark"/>.</summary>
        /// <param name="mark">The mark the write took.</param>
        /// <returns>Whether it holds it.</returns>
        bool Holds(ulong mark);

        /// <summary>
        /// Empties the clipboard when it still holds what was written with <paramref name="mark"/>, checking and emptying in one opening
        /// of the clipboard.
        /// </summary>
        /// <param name="mark">The mark the write took.</param>
        /// <returns>What it did.</returns>
        Outcome TryClear(ulong mark);

        /// <summary>Waits between two tries at the app's end (<see cref="End"/>): the one wait of the UI thread.</summary>
        /// <param name="interval">How long: <see cref="RetryInterval"/>.</param>
        void Wait(TimeSpan interval);
    }

    /// <inheritdoc/>
    public bool IsPending => _pending;

    /// <summary>Throws when <paramref name="delay"/> is not a time a request can wait.</summary>
    /// <param name="delay">The time.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delay"/> is negative or longer than
    /// <see cref="MaxDelay"/>.</exception>
    internal static void VerifyDelay(TimeSpan delay)
    {
        if (delay < TimeSpan.Zero || delay > MaxDelay)
        {
            throw new ArgumentOutOfRangeException(nameof(delay), delay, "The delay is from 0 to 4,294,967,294 milliseconds.");
        }
    }

    /// <summary>
    /// Holds a request to clear what was written with <paramref name="mark"/> after <paramref name="delay"/>, in place of the one held.
    /// A request is not held when the clipboard holds something else; the one held goes then too.
    /// </summary>
    /// <param name="delay">The time, checked with <see cref="VerifyDelay"/> by the caller.</param>
    /// <param name="mark">The mark of the clipboard's last successful write.</param>
    /// <returns>Whether a request is held.</returns>
    public bool Request(TimeSpan delay, ulong mark)
    {
        if (!owner.Holds(mark))
        {
            Cancel();
            return false;
        }

        _pending = true;
        _mark = mark;
        _start = time.GetTimestamp();
        _delay = delay;
        Arm(delay);
        return true;
    }

    /// <summary>Drops the request held, if any: the clipboard wrote again.</summary>
    public void Cancel()
    {
        _pending = false;
        _arming++;
        _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Checks the deadline again: the PC woke from sleep, when the timer may be late.</summary>
    public void Resumed()
    {
        if (_pending)
        {
            Check(_arming);
        }
    }

    /// <summary>
    /// Clears at the app's end what the request holds, if the clipboard still holds it, trying to open a clipboard another program
    /// holds open for <see cref="EndLimit"/>, with <see cref="IOwner.Wait"/> between two tries; the request goes.
    /// </summary>
    public void End()
    {
        if (!_pending)
        {
            return;
        }

        ulong mark = _mark;
        Cancel();
        _timer?.Dispose();
        _timer = null;

        // Counted, not timed: the clock of a test does not go on while the app ends.
        for (int tries = 1; owner.TryClear(mark) == Outcome.Busy && tries * RetryInterval <= EndLimit; tries++)
        {
            owner.Wait(RetryInterval);
        }
    }

    private void Arm(TimeSpan due)
    {
        int arming = ++_arming;
        if (due == TimeSpan.Zero)
        {
            // At the next item of the queue, never inside the call that asked.
            _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            Post(arming);
            return;
        }

        _timer ??= time.CreateTimer(static state => ((ClipboardClear)state!).Fired(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _ = _timer.Change(due, Timeout.InfiniteTimeSpan);
    }

    // On the timer's thread: the arming is read there, so that a check of an older arming does nothing.
    private void Fired() => Post(Volatile.Read(ref _arming));

    private void Post(int arming) =>
        queue.Post(
            static state =>
            {
                var (clear, arming) = ((ClipboardClear, int))state!;
                clear.Check(arming);
            },
            (this, arming)
        );

    private void Check(int arming)
    {
        if (!_pending || arming != _arming)
        {
            return;
        }

        TimeSpan left = _delay - time.GetElapsedTime(_start);
        if (left > TimeSpan.Zero)
        {
            Arm(left);
            return;
        }

        switch (owner.TryClear(_mark))
        {
            case Outcome.Busy:
                Arm(RetryInterval);
                break;
            default:
                Cancel();
                break;
        }
    }
}

/// <summary>
/// What a clipboard calls on its <see cref="ClipboardClear"/>. The clipboard holds the request as this interface, and makes the
/// request only in <see cref="IClipboard.ClearAfter"/>: an app that never calls it leaves the request's code out of its executable
/// (design §6.0, "使わないアプリ").
/// </summary>
internal interface IClipboardClear
{
    /// <summary>Gets a value indicating whether a request is held.</summary>
    bool IsPending { get; }

    /// <inheritdoc cref="ClipboardClear.Request"/>
    bool Request(TimeSpan delay, ulong mark);

    /// <inheritdoc cref="ClipboardClear.Cancel"/>
    void Cancel();

    /// <inheritdoc cref="ClipboardClear.Resumed"/>
    void Resumed();

    /// <inheritdoc cref="ClipboardClear.End"/>
    void End();
}
