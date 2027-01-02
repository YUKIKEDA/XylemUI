namespace XylemUI.Primitives;

/// <summary>
/// The places of a drag in a schedule's columns of resources (design §13.1, "予定表の列の表示", "ドラッグ"): which column a place is
/// in, and when the edges scroll across and turn to other days. The times and the resources a drag gives are those of
/// <see cref="ScheduleDragMath"/>.
/// </summary>
internal static class ScheduleColumnDragMath
{
    /// <summary>
    /// Returns the column at a place across the columns.
    /// </summary>
    /// <param name="x">The place, from the left of the first column, with the scroll.</param>
    /// <param name="width">The width of a column.</param>
    /// <param name="count">How many columns there are, at least one.</param>
    /// <returns>The index of the column; a place outside them is in the first or the last.</returns>
    public static int ColumnAt(float x, float width, int count) => (int)Math.Clamp(x / width, 0, count - 1);

    /// <summary>
    /// Returns the edge the pointer waits at to turn to the days before or after: none while the columns still scroll that way, so
    /// that the wait starts when the scroll across ends, whatever the scroll down does. A trace never turns.
    /// </summary>
    /// <param name="past">How far the pointer is into the room at an edge: negative at the left, positive at the right.</param>
    /// <param name="offset">The scroll across.</param>
    /// <param name="end">The farthest scroll across; 0 when all the columns are in view.</param>
    /// <param name="traces">Whether the drag traces a new appointment.</param>
    /// <returns>-1 at the left, 1 at the right, 0 for no wait.</returns>
    public static int TurnAt(float past, float offset, float end, bool traces) =>
        traces ? 0
        : past < 0 && offset <= 0 ? -1
        : past > 0 && offset >= end ? 1
        : 0;
}
