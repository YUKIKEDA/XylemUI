using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a table's cell sees of it (design §13.1, "Table", "The table's looks"): the content the column's
/// function made, the part before it in a tree table's expander column, and whether the column is the last. The element the function
/// returns holds the content and the part, and is the cell for assistive technology.
/// </summary>
/// <param name="Content">The content of the cell, which the column's <see cref="TableColumn{T, TColumnKey}.Cell"/> made.</param>
/// <param name="Lead">The part the expander makes in a tree table's expander column (<see cref="TableOptions{T, TKey, TColumnKey}.Expander"/>),
/// which goes before the content; <see langword="null"/> in the other cells.</param>
/// <param name="IsLast">Whether the cell's column is the last of the columns.</param>
/// <param name="MeetsEnd">Whether the last column's end meets the end of the rows' box across, within half a pixel, as the columns'
/// widths, the box's width, and the scroll position across leave it; false while the box keeps room for its scroll bar across. A
/// look that frames the table leaves out the last column's line while it is true and the cell's column is the last (design §13.1,
/// "表と列のあるツリーの値"). One signal for the table.</param>
public readonly record struct TableCellLook(Element Content, Element? Lead, IReadOnlySignal<bool> IsLast, IReadOnlySignal<bool> MeetsEnd)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TableCellLook";
        }

        var text = RecordText.Begin("TableCellLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
