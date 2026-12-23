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
public readonly record struct TableCellLook(Element Content, Element? Lead, IReadOnlySignal<bool> IsLast)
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
