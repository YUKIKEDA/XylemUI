namespace XylemUI.Primitives.Tests;

// The table of what a drag made at each place (row SC9, design §13.1, "予定表", "ドラッグ"), with the keys and values a schedule's drag
// keeps in it.
public sealed class ScheduleDragMemoTests
{
    private static readonly DateOnly Monday = new(2000, 1, 3);

    private static readonly Appointment<string> Made = new("a", "a", new DateTime(2000, 1, 3, 9, 0, 0), new DateTime(2000, 1, 3, 10, 0, 0));

    /// <summary>
    /// The table takes its room at the first start only, and a drag that comes to more places than the bound keeps no more than the
    /// bound, in the same room, without allocating.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A new table.
    ///
    /// Steps:
    /// - Start it twice, measuring the bytes of each start.
    /// - 3,080 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: add the place of the iteration's number, its
    ///   cell of a week of half hours and its row of 300.
    /// - Start again, and add places 0 to 3 times the bound and 4 more.
    ///
    /// Expected:
    /// - The first start allocates; the second does not; the room is at least the bound, and stays the same through the adds.
    /// - No add allocates, and the count is never above the bound.
    /// - At the end, the count is the 5 places after the last drop, and the last place is found but the first is not.
    /// </remarks>
    [Fact]
    public void Adds_PastTheBound_StayInTheRoomOfTheFirstStart()
    {
        var memo =
            new ScheduleDragMemo<(ScheduleCell Cell, (ScheduleTimelineRowKind Kind, string Name) Row), (Appointment<string> After, bool Refused)>();
        string[] rows = [.. Enumerable.Range(0, 300).Select(i => $"r{i}")];
        int bound = ScheduleDragMemo<int, int>.Bound;

        long before = GC.GetAllocatedBytesForCurrentThread();
        memo.Start();
        long first = GC.GetAllocatedBytesForCurrentThread() - before;
        int room = memo.Capacity;
        before = GC.GetAllocatedBytesForCurrentThread();
        memo.Start();
        long second = GC.GetAllocatedBytesForCurrentThread() - before;
        int most = 0;

        void Add(int i)
        {
            memo.Add(Place(i), (Made, false));
            most = Math.Max(most, memo.Count);
        }

        (ScheduleCell, (ScheduleTimelineRowKind, string)) Place(int i) =>
            (new ScheduleCell(Monday.AddDays((i % 336) / 48), (i % 48) * 30), (ScheduleTimelineRowKind.Resource, rows[(i / 336) % 300]));

        _ = PerformanceAssert.DoesNotAllocate(3_080, Add);
        int measured = most;
        memo.Start();
        int adds = (3 * bound) + 5;
        for (int i = 0; i < adds; i++)
        {
            Add(i);
        }

        Assert.True(first > 0, $"{first}");
        Assert.Equal(0, second);
        Assert.True(room >= bound, $"{room}");
        Assert.Equal(room, memo.Capacity);
        Assert.True(measured <= bound && most <= bound, $"{measured}, {most}");
        Assert.Equal(5, memo.Count);
        Assert.True(memo.TryGet(Place(adds - 1), out _));
        Assert.False(memo.TryGet(Place(0), out _));
    }
}
