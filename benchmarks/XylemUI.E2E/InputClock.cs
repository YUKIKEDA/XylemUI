namespace XylemUI.E2E;

// The one clock of a scene that types: its time moves only by the inputs, and the window reads the same time. With the system's clock
// in the window, a field compared the inputs' times with the time since the PC started, and whether two edits joined one group of
// undo, whose record is most of what a keystroke allocates, depended on that time (Issue #1230). Its timers are the system's.
internal class InputClock : TimeProvider
{
    private long _now = TimeSpan.TicksPerSecond;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _now;

    // The time of the next input, a second after the one before, so that no two edits are one group of undo.
    public TimeSpan Next() => TimeSpan.FromTicks(_now += TimeSpan.TicksPerSecond);
}
