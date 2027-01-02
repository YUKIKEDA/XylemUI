namespace XylemUI.Primitives.Tests;

// The places of a drag in the columns of resources (row SC12, design §13.1, "予定表の列の表示", "ドラッグ").
public sealed class ScheduleColumnDragMathTests
{
    /// <summary>
    /// A place is in the column it is over, and one past the columns in the nearest.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 3 columns 120 wide.
    ///
    /// Steps:
    /// - Ask for the column of a place.
    ///
    /// Expected:
    /// - Each column from its left edge up to the next one's; the first and the last outside.
    /// </remarks>
    /// <param name="x">The place.</param>
    /// <param name="column">The column.</param>
    [Theory]
    [InlineData(-50, 0)]
    [InlineData(0, 0)]
    [InlineData(119.9f, 0)]
    [InlineData(120, 1)]
    [InlineData(240, 2)]
    [InlineData(360, 2)]
    [InlineData(1e9f, 2)]
    public void ColumnAt_IsTheOneUnderThePlace(float x, int column) => Assert.Equal(column, ScheduleColumnDragMath.ColumnAt(x, 120, 3));

    /// <summary>
    /// The wait that turns to other days starts at an edge only once the columns scroll no farther that way, and a trace has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Columns that scroll up to 300, or that are all in view for the rows with an end of 0.
    ///
    /// Steps:
    /// - Ask for the edge with the pointer in the room at the left, at the right, or in neither.
    ///
    /// Expected:
    /// - The left at 0, the right at the end, none between them, and none for a trace.
    /// </remarks>
    /// <param name="past">How far the pointer is into the room at an edge.</param>
    /// <param name="offset">The scroll.</param>
    /// <param name="end">The farthest scroll.</param>
    /// <param name="traces">Whether the drag is a trace.</param>
    /// <param name="turn">The edge.</param>
    [Theory]
    [InlineData(-5, 0, 300, false, -1)]
    [InlineData(-5, 1, 300, false, 0)]
    [InlineData(5, 299, 300, false, 0)]
    [InlineData(5, 300, 300, false, 1)]
    [InlineData(0, 300, 300, false, 0)]
    [InlineData(-5, 0, 0, false, -1)]
    [InlineData(5, 0, 0, false, 1)]
    [InlineData(-5, 0, 300, true, 0)]
    [InlineData(5, 300, 300, true, 0)]
    public void TurnAt_WaitsForTheScrollToEnd(float past, float offset, float end, bool traces, int turn) =>
        Assert.Equal(turn, ScheduleColumnDragMath.TurnAt(past, offset, end, traces));
}
