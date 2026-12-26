using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a data grid's cell sees of it (design §13.1, "編集できる表"): the content the column's function made,
/// whether the column is the last, whether the last column's end meets the box's, and whether the cell is the grid's current cell.
/// The element the function returns holds the content and is the cell for assistive technology. A look draws the current cell's
/// focus ring while the cell's row has the focus, after a press as after a key, as WCT's DataGrid does while it has the focus
/// (<c>DataGridCell.cs</c> lines 286 to 295): unlike the rings of the other parts, which show only while the focus is visible
/// (design §13.1, "編集できる表", "今のセルの見た目").
/// </summary>
/// <param name="Content">The content of the cell, which the column's <see cref="TableColumn{T, TColumnKey}.Cell"/> made.</param>
/// <param name="IsLast">Whether the cell's column is the last of the columns.</param>
/// <param name="MeetsEnd">Whether the last column's end meets the end of the rows' box across, as a table's cell's
/// <see cref="TableCellLook.MeetsEnd"/> says. One signal for the grid.</param>
/// <param name="IsCurrent">Whether the cell is the grid's current cell.</param>
public readonly record struct DataGridCellLook(
    Element Content,
    IReadOnlySignal<bool> IsLast,
    IReadOnlySignal<bool> MeetsEnd,
    IReadOnlySignal<bool> IsCurrent
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridCellLook";
        }

        var text = RecordText.Begin("DataGridCellLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
