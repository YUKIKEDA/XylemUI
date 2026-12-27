namespace XylemUI.Core.Tests;

// The request of IClipboard.ClearAfter that a clipboard holds (row PL6, design §6.0, "時間で消す（行 PL6）"): the time across the
// PC's sleep, the tries while another program holds the clipboard open, and the clear at the app's end.
public sealed class ClipboardClearTests
{
    /// <summary>
    /// The time goes on while the PC sleeps: the deadline is read on the app's clock, which counts the sleep, and the wake checks it
    /// again, while the timer that skipped the sleep has not fired (design §6.0, "PC が眠っている間").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A request of 30 seconds on a clock whose timer does not fire while it sleeps, and an owner that holds what was written.
    ///
    /// Steps:
    /// - Sleep 10 seconds and wake; run the queue. Sleep 25 more and wake; run the queue.
    ///
    /// Expected:
    /// - After the first wake nothing is cleared and the timer is armed for the 20 seconds left. After the second, the owner is
    ///   cleared and no request is held.
    /// </remarks>
    [Fact]
    public void Wake_AfterTheDeadline_Clears_AndBeforeIt_ArmsWhatIsLeft()
    {
        var (clock, queue, owner) = (new SleepClock(), new ManualQueue(), new Owner());
        var clear = new ClipboardClear(clock, queue, owner);
        Assert.True(clear.Request(TimeSpan.FromSeconds(30), owner.Mark));

        clock.Sleep(TimeSpan.FromSeconds(10));
        clear.Resumed();
        queue.Run();
        Assert.Equal((0, TimeSpan.FromSeconds(20)), (owner.Clears, clock.Timer!.Due));

        clock.Sleep(TimeSpan.FromSeconds(25));
        clear.Resumed();
        queue.Run();
        Assert.Equal(1, owner.Clears);
        Assert.False(clear.IsPending);
    }

    /// <summary>
    /// The timer only wakes the check: it posts to the UI thread's queue, and a check of an arming that was replaced or cancelled does
    /// nothing (design §6.0, "何を消すか").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A request of 10 seconds.
    ///
    /// Steps:
    /// - Fire the timer at 10 seconds, but request 20 seconds before the queue runs; run the queue. Fire it again at 20 seconds and
    ///   cancel before the queue runs; run the queue.
    ///
    /// Expected:
    /// - The owner is never cleared: each posted check belongs to an arming that is gone.
    /// </remarks>
    [Fact]
    public void PostedCheck_OfAReplacedOrCancelledArming_DoesNothing()
    {
        var (clock, queue, owner) = (new SleepClock(), new ManualQueue(), new Owner());
        var clear = new ClipboardClear(clock, queue, owner);
        Assert.True(clear.Request(TimeSpan.FromSeconds(10), owner.Mark));

        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.True(clear.Request(TimeSpan.FromSeconds(20), owner.Mark));
        queue.Run();
        clock.Advance(TimeSpan.FromSeconds(20));
        clear.Cancel();
        queue.Run();

        Assert.Equal((0, 0), (owner.Tries, owner.Clears));
    }

    /// <summary>
    /// A clipboard another program holds open is opened again every 100 milliseconds until it clears, or until it holds something
    /// else (design §6.0, "開けない時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A request of 1 second; the owner is busy.
    ///
    /// Steps:
    /// - At 1 second, run the queue; at 100 milliseconds more, run it; free the owner; at 100 more, run it. Then request 0 with the
    ///   owner busy; run the queue; let another program write; at 100 milliseconds more, run it.
    ///
    /// Expected:
    /// - Two tries are busy, each arming 100 milliseconds; the third clears. In the second request the try after the other write
    ///   finds the clipboard not ours and holds no request.
    /// </remarks>
    [Fact]
    public void BusyClipboard_IsTriedAgainEvery100Milliseconds()
    {
        var (clock, queue, owner) = (new SleepClock(), new ManualQueue(), new Owner { Busy = true });
        var clear = new ClipboardClear(clock, queue, owner);
        Assert.True(clear.Request(TimeSpan.FromSeconds(1), owner.Mark));

        clock.Advance(TimeSpan.FromSeconds(1));
        queue.Run();
        Assert.Equal((1, TimeSpan.FromMilliseconds(100)), (owner.Tries, clock.Timer!.Due));
        clock.Advance(TimeSpan.FromMilliseconds(100));
        queue.Run();
        owner.Busy = false;
        clock.Advance(TimeSpan.FromMilliseconds(100));
        queue.Run();
        Assert.Equal((3, 1), (owner.Tries, owner.Clears));
        Assert.False(clear.IsPending);

        owner.Busy = true;
        Assert.True(clear.Request(TimeSpan.Zero, owner.Mark));
        queue.Run();
        owner.Mark++;
        clock.Advance(TimeSpan.FromMilliseconds(100));
        queue.Run();
        Assert.Equal((5, 1), (owner.Tries, owner.Clears));
        Assert.False(clear.IsPending);
    }

    /// <summary>
    /// 0 clears at the next item of the queue, never inside the call; the times outside 0 to 4,294,967,294 milliseconds throw
    /// (design §6.0, "時間").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An owner that holds what was written.
    ///
    /// Steps:
    /// - Request 0; read the clears; run the queue. Check a negative time, the infinite time, the longest time, and one millisecond
    ///   more.
    ///
    /// Expected:
    /// - No clear inside the call, one after the queue ran. The longest time passes; the others throw.
    /// </remarks>
    [Fact]
    public void Zero_ClearsAtTheNextItem_AndTimesOutsideTheRangeThrow()
    {
        var (clock, queue, owner) = (new SleepClock(), new ManualQueue(), new Owner());
        var clear = new ClipboardClear(clock, queue, owner);
        Assert.True(clear.Request(TimeSpan.Zero, owner.Mark));
        Assert.Equal(0, owner.Clears);
        queue.Run();
        Assert.Equal(1, owner.Clears);

        ClipboardClear.VerifyDelay(TimeSpan.FromMilliseconds(4_294_967_294));
        foreach (TimeSpan delay in new[] { TimeSpan.FromTicks(-1), Timeout.InfiniteTimeSpan, TimeSpan.FromMilliseconds(4_294_967_295) })
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => ClipboardClear.VerifyDelay(delay));
        }
    }

    /// <summary>
    /// A mark the clipboard no longer holds holds no request, and drops the one held (design §6.0, "戻り値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A request of 10 seconds.
    ///
    /// Steps:
    /// - Request with a mark the clipboard does not hold. Fire the time and run the queue.
    ///
    /// Expected:
    /// - It returns false and holds no request; nothing is tried.
    /// </remarks>
    [Fact]
    public void MarkTheClipboardDoesNotHold_HoldsNone_AndDropsTheRequest()
    {
        var (clock, queue, owner) = (new SleepClock(), new ManualQueue(), new Owner());
        var clear = new ClipboardClear(clock, queue, owner);
        Assert.True(clear.Request(TimeSpan.FromSeconds(10), owner.Mark));
        Assert.False(clear.Request(TimeSpan.FromSeconds(10), owner.Mark + 1));
        clock.Advance(TimeSpan.FromSeconds(10));
        queue.Run();
        Assert.Equal((false, 0), (clear.IsPending, owner.Tries));
    }

    /// <summary>
    /// At the app's end a request clears at once, and a busy clipboard is tried 11 times, 10 waits of 100 milliseconds, which is
    /// 1 second (design §6.0, "アプリを終える時", 作り手の選択).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A request of 1 hour.
    ///
    /// Steps:
    /// - End. Request again with the owner busy; end, recording the waits. End once more.
    ///
    /// Expected:
    /// - The first end clears with no wait. The second tries 11 times with 10 waits of 100 milliseconds and clears nothing. The last
    ///   does nothing: no request is held.
    /// </remarks>
    [Fact]
    public void End_Clears_AndTriesABusyClipboardFor1Second()
    {
        var (clock, queue, owner) = (new SleepClock(), new ManualQueue(), new Owner());
        var clear = new ClipboardClear(clock, queue, owner);
        Assert.True(clear.Request(TimeSpan.FromHours(1), owner.Mark));
        clear.End();
        Assert.Equal((1, 0), (owner.Clears, owner.Waits.Count));

        owner.Busy = true;
        Assert.True(clear.Request(TimeSpan.FromHours(1), owner.Mark));
        clear.End();
        Assert.Equal((12, 1), (owner.Tries, owner.Clears));
        Assert.Equal(Enumerable.Repeat(TimeSpan.FromMilliseconds(100), 10), owner.Waits);

        clear.End();
        Assert.Equal(12, owner.Tries);
    }

    // A clipboard's OS in memory: the mark is the count of its changes.
    private sealed class Owner : ClipboardClear.IOwner
    {
        public ulong Mark { get; set; } = 1;

        public bool Busy { get; set; }

        public int Tries { get; private set; }

        public int Clears { get; private set; }

        public List<TimeSpan> Waits { get; } = [];

        public void Wait(TimeSpan interval) => Waits.Add(interval);

        public bool Holds(ulong mark) => mark == Mark;

        public ClipboardClear.Outcome TryClear(ulong mark)
        {
            Tries++;
            if (mark != Mark)
            {
                return ClipboardClear.Outcome.NotOurs;
            }

            if (Busy)
            {
                return ClipboardClear.Outcome.Busy;
            }

            Clears++;
            return ClipboardClear.Outcome.Cleared;
        }
    }

    // The UI thread's queue, which the test runs.
    private sealed class ManualQueue : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback, object?)> _items = new();

        public override void Post(SendOrPostCallback d, object? state) => _items.Enqueue((d, state));

        public void Run()
        {
            while (_items.TryDequeue(out (SendOrPostCallback Callback, object? State) item))
            {
                item.Callback(item.State);
            }
        }
    }

    // A clock with the timer it made last, which fires when Advance passes its time and not while the clock sleeps, as .NET's timer on Windows.
    private sealed class SleepClock : TimeProvider
    {
        private long _now;

        public FakeTimer? Timer { get; private set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            // The latest: the clear makes a new one after the app's end disposed the last.
            Timer = new FakeTimer(callback, state);
            _ = Timer.Change(dueTime, period);
            return Timer;
        }

        public void Advance(TimeSpan by)
        {
            _now += by.Ticks;
            if (Timer is not { } timer || timer.Due == Timeout.InfiniteTimeSpan)
            {
                return;
            }

            TimeSpan left = timer.Due - by;
            _ = timer.Change(left <= TimeSpan.Zero ? Timeout.InfiniteTimeSpan : left, Timeout.InfiniteTimeSpan);
            if (left <= TimeSpan.Zero)
            {
                timer.Fire();
            }
        }

        public void Sleep(TimeSpan by) => _now += by.Ticks;

        public sealed class FakeTimer(TimerCallback callback, object? state) : ITimer
        {
            public TimeSpan Due { get; private set; } = Timeout.InfiniteTimeSpan;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime;
                return true;
            }

            public void Fire() => callback(state);

            public void Dispose() => Due = Timeout.InfiniteTimeSpan;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
