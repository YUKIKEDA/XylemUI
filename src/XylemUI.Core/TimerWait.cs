namespace XylemUI;

/// <summary>
/// Whether a wait of a timer is over when its callback runs on the UI thread. A callback posted before the wait started again comes
/// early, and waits for the rest (Issue #1191).
/// </summary>
internal static class TimerWait
{
    /// <summary>
    /// Gets how long a wait still lasts. The system's timers count whole milliseconds, on a coarser clock than the timestamp, and can
    /// ring a little early: less than a millisecond is no time left, which a timer would take as 0 and ring at once, again and again.
    /// </summary>
    /// <param name="dueAt">When the wait ends, in the time since the timestamp 0.</param>
    /// <param name="now">The time now, on the same clock.</param>
    /// <returns>The time left, a millisecond or more, or <see langword="null"/> when the wait is over.</returns>
    public static TimeSpan? Left(TimeSpan dueAt, TimeSpan now) => dueAt - now is { Ticks: >= TimeSpan.TicksPerMillisecond } left ? left : null;
}
