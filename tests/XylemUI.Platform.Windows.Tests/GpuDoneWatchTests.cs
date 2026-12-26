using System.Diagnostics;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace XylemUI.Platform.Windows.Tests;

// The thread pool wait that reads when the GPU finished a frame (design §2.11, "待たない場合", row R2). An event stands in for the
// GPU's.
public sealed unsafe class GpuDoneWatchTests
{
    /// <summary>
    /// The pool's callback stores the counter when the event is set, under the frame's number: an older frame's number reads
    /// nothing, and a frame armed again reads nothing until its own event comes. Arming and reading allocate nothing once a
    /// callback has run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A watch, and an event that is not set.
    ///
    /// Steps:
    /// - Arm the watch on the event; read it; set the event, and read it until it has a time, for at most 5 s.
    /// - Reset the event and arm the watch again; read the first frame's number and the second's; set the event and wait for the
    ///   time.
    /// - Count the bytes the thread allocates for a reset, an arm, a set, and the reads until the time comes. The first callback on
    ///   a thread of the pool attaches it to the runtime, which makes its Thread object once: the steps before warm that up, and
    ///   the pool's threads are not counted here.
    ///
    /// Expected:
    /// - Before the set, there is no time; after it, the time is between the counter before the set and the counter after the read.
    /// - After the second arm, neither number reads a time until the set.
    /// - The counted steps allocate nothing.
    /// </remarks>
    [Fact]
    public void Callback_StoresTheTimeUnderTheFramesNumber()
    {
        HANDLE done = CreateEventW(null, BOOL.TRUE, BOOL.FALSE, null);
        Assert.NotEqual(HANDLE.NULL, done);
        try
        {
            using var watch = new GpuDoneWatch();
            ushort first = watch.Arm(done);
            Assert.False(watch.TryRead(first, Stopwatch.GetTimestamp(), out _));

            long before = Stopwatch.GetTimestamp();
            _ = SetEvent(done);
            long doneAt = WaitForTime(watch, first, out long after);
            Assert.InRange(doneAt, before, after);

            _ = ResetEvent(done);
            ushort second = watch.Arm(done);
            Assert.NotEqual(first, second);
            Assert.False(watch.TryRead(first, Stopwatch.GetTimestamp(), out _));
            Assert.False(watch.TryRead(second, Stopwatch.GetTimestamp(), out _));
            _ = SetEvent(done);
            _ = WaitForTime(watch, second, out _);

            long start = GC.GetAllocatedBytesForCurrentThread();
            _ = ResetEvent(done);
            ushort third = watch.Arm(done);
            _ = SetEvent(done);
            _ = WaitForTime(watch, third, out _);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
        }
        finally
        {
            _ = CloseHandle(done);
        }
    }

    /// <summary>
    /// A watch armed on an event that is never set is taken off it by its disposal, after which the event can be closed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A watch armed on an event that is not set.
    ///
    /// Steps:
    /// - Dispose the watch, dispose it again, and close the event.
    ///
    /// Expected:
    /// - Nothing throws, and the event closes.
    /// </remarks>
    [Fact]
    public void Dispose_TakesTheWaitOffItsEvent()
    {
        HANDLE done = CreateEventW(null, BOOL.TRUE, BOOL.FALSE, null);
        Assert.NotEqual(HANDLE.NULL, done);
        var watch = new GpuDoneWatch();
        _ = watch.Arm(done);
        watch.Dispose();
        watch.Dispose();
        Assert.True(CloseHandle(done));
    }

    private static long WaitForTime(GpuDoneWatch watch, ushort frame, out long now)
    {
        long limit = Stopwatch.GetTimestamp() + (5 * Stopwatch.Frequency);
        while (true)
        {
            now = Stopwatch.GetTimestamp();
            if (watch.TryRead(frame, now, out long doneAt))
            {
                return doneAt;
            }

            Assert.True(now < limit, "The pool's callback did not store a time within 5 s.");
            _ = Thread.Yield();
        }
    }
}
