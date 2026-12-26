namespace XylemUI.DevToolsTests;

// A clock on which a wait ends when the test says so, and never because the machine is slow.
internal sealed class HeldClock : TimeProvider
{
    private readonly HashSet<HeldTimer> _waiting = [];
    private int _begun;

    // How many waits have neither ended nor been given up.
    public int Waiting
    {
        get
        {
            lock (_waiting)
            {
                return _waiting.Count;
            }
        }
    }

    // How many waits have begun since the clock was made.
    public int Begun
    {
        get
        {
            lock (_waiting)
            {
                return _begun;
            }
        }
    }

    // Ends every wait.
    public void Pass()
    {
        HeldTimer[] ended;
        lock (_waiting)
        {
            ended = [.. _waiting];
            _waiting.Clear();
        }

        foreach (HeldTimer timer in ended)
        {
            timer.End();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new HeldTimer(this, callback, state);
        _ = timer.Change(dueTime, period);
        return timer;
    }

    private void Hold(HeldTimer timer, bool waits)
    {
        lock (_waiting)
        {
            if (waits)
            {
                _begun += _waiting.Add(timer) ? 1 : 0;
            }
            else
            {
                _ = _waiting.Remove(timer);
            }
        }
    }

    private sealed class HeldTimer(HeldClock clock, TimerCallback callback, object? state) : ITimer
    {
        public void End() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            clock.Hold(this, dueTime != Timeout.InfiniteTimeSpan);
            return true;
        }

        public void Dispose() => clock.Hold(this, false);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
