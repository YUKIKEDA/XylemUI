using XylemUI.TestSupport;

namespace XylemUI.Testing.Tests;

// The thread that the tests of every project start (tests/Shared/TestThread.cs, Issue #1737).
public sealed class TestThreadTests
{
    /// <summary>
    /// What a thread's body throws reaches the test that joins the thread, with the place it was thrown at, and does not stop or hold
    /// the run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two threads: one whose body throws, and one whose body waits for an event.
    ///
    /// Steps:
    /// - Join the first, with no limit and with one. Join the second with a limit of 1 ms; set the event, and join it.
    ///
    /// Expected:
    /// - Both joins of the first throw the body's exception, whose stack trace names the method that threw it.
    /// - The second is not ended at the limit; once the event is set, it ends and throws nothing.
    /// </remarks>
    [Fact]
    public void Join_ThrowsWhatTheBodyThrew()
    {
        using var release = new ManualResetEventSlim();
        var throwing = TestThread.Start(Fail);
        var waiting = TestThread.Start(() => release.Wait());

        InvalidOperationException unlimited = Assert.Throws<InvalidOperationException>(throwing.Join);
        Assert.Contains(nameof(Fail), unlimited.StackTrace, StringComparison.Ordinal);
        _ = Assert.Throws<InvalidOperationException>(() => throwing.Join(TimeSpan.FromSeconds(30)));

        Assert.False(waiting.Join(TimeSpan.FromMilliseconds(1)));
        release.Set();
        waiting.Join();
    }

    private static void Fail() => throw new InvalidOperationException("the body");
}
