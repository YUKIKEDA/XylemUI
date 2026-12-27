using System.Diagnostics;

namespace XylemUI.Platform.Windows.Tests;

// The test helper that stops a loop which does not finish (LoopTestHelpers.cs): a Restart counts its 5 s from the call, also while
// the watchdog waits out a longer first limit (Issue #2124, PR #2133's review).
[Trait("Category", "OsTiming")]
public sealed class LoopWatchdogTests
{
    /// <summary>
    /// A watchdog with a first limit of 85 s expires 5 s after a Restart, not at the end of the first limit, and a Restart after
    /// its disposal does nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A watchdog made off the UI thread, with a first limit of 85 s.
    ///
    /// Steps:
    /// - Wait 1 s, so that the watchdog's thread is in its wait; restart it, and wait up to 30 s for it to expire; dispose it and
    ///   restart it again.
    ///
    /// Expected:
    /// - It expired about 5 s after the Restart (from 4.9 s, the tick count's step allowed for) and before 30 s; the Restart after
    ///   the disposal threw nothing.
    /// </remarks>
    [Fact]
    public void Restart_DuringAFirstLimit_ExpiresFiveSecondsAfterIt()
    {
        var watchdog = new LoopWatchdog(TimeSpan.FromSeconds(85));

        // The watchdog's thread is in its wait of 85 s by then: a Restart before the thread first read the deadline would pass
        // without the wake.
        Thread.Sleep(TimeSpan.FromSeconds(1));
        long restarted = Stopwatch.GetTimestamp();
        watchdog.Restart();
        bool expired = SpinWait.SpinUntil(() => watchdog.Expired, TimeSpan.FromSeconds(30));
        TimeSpan took = Stopwatch.GetElapsedTime(restarted);
        watchdog.Dispose();
        watchdog.Restart();

        Assert.True(expired, $"Not expired {took.TotalSeconds:F1} s after the Restart.");
        Assert.InRange(took, TimeSpan.FromSeconds(4.9), TimeSpan.FromSeconds(30));
    }
}
