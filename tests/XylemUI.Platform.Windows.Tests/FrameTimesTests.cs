namespace XylemUI.Platform.Windows.Tests;

// The times of a window's last frames, from which the late start's margin comes (design §2.11, "余裕").
public sealed class FrameTimesTests
{
    /// <summary>
    /// The 90th percentile is the one of the last 60 times sorted anew after each one, also with equal times, and the longest while
    /// 10 or fewer are known.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No times; the value is 0.
    ///
    /// Steps:
    /// - Add 1,000 times drawn from 0 to 39 with a fixed seed, so that many are equal, and sort the last 60 after each one.
    /// - Clear them, and add 7 and then 3.
    ///
    /// Expected:
    /// - After each time the value is the one at nine tenths of the sorted times; with 10 or fewer, the longest.
    /// - After the clear the value is 0, then 7 and 7.
    /// </remarks>
    [Fact]
    public void Percentile90_IsThatOfTheLastSixtyTimes()
    {
        var random = new Random(2348);
        var times = new FrameTimes();
        List<long> all = [];
        Assert.Equal(0, times.Percentile90);

        for (int i = 0; i < 1000; i++)
        {
            long time = random.Next(40);
            times.Add(time);
            all.Add(time);

            long[] last = [.. all.TakeLast(FrameTimes.Capacity).Order()];
            Assert.Equal(last[(last.Length * 9) / 10], times.Percentile90);
            if (last.Length <= 10)
            {
                Assert.Equal(last[^1], times.Percentile90);
            }
        }

        times.Clear();
        Assert.Equal(0, times.Percentile90);
        times.Add(7);
        Assert.Equal(7, times.Percentile90);
        times.Add(3);
        Assert.Equal(7, times.Percentile90);
    }

    /// <summary>Adding a time and reading the percentile allocate nothing: a frame does both (design §2.11).</summary>
    /// <remarks>
    /// Preconditions:
    /// - Times with one more than <see cref="FrameTimes.Capacity"/> added, so that one has replaced the oldest: the first search for
    ///   the oldest makes the runtime's sort helper for <see langword="long"/>, 24 bytes once in the process.
    ///
    /// Steps:
    /// - Add 200 times, rising and falling, and read the percentile after each.
    ///
    /// Expected:
    /// - 0 bytes.
    /// </remarks>
    [Fact]
    public void Add_AllocatesNothing()
    {
        var times = new FrameTimes();
        for (int i = 0; i <= FrameTimes.Capacity; i++)
        {
            times.Add(i);
        }

        long sum = 0;
        _ = PerformanceAssert.DoesNotAllocate(200, i =>
        {
            times.Add(Math.Abs(i * 37) % 101);
            sum += times.Percentile90;
        });
        Assert.NotEqual(0, sum);
    }
}
