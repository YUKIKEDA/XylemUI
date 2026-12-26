namespace XylemUI.DevToolsTests;

// A clock that moves only when a test moves it: a handler that "takes 30 ms" moves it by 30 ms.
internal sealed class ManualClock : TimeProvider
{
    private long _now;

    public override long TimestampFrequency => 1_000_000;

    // How far each reading moves it, in milliseconds.
    public double Step { get; set; }

    public override long GetTimestamp()
    {
        Advance(Step);
        return _now;
    }

    public void Advance(double milliseconds) => _now += (long)(milliseconds * 1000);
}
