using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a column's header sees of it (design §13.1, "Table", "The table's looks"): the content the column's
/// function made, the grip at the header's right edge, and whether the column is the last. The element the function returns holds the
/// content and the grip, and is the column header: it takes the focus, the role ColumnHeader, and the column menu.
/// </summary>
/// <param name="Content">The content of the header, which the column's <see cref="TableColumn{T, TColumnKey}.Header"/> made.</param>
/// <param name="Grip">The band at the header's right edge that a press drags the column's width from, 8 wide, placed over the edge;
/// it has the pseudo-state <c>Pressed</c> while it is pressed.</param>
/// <param name="IsLast">Whether the header's column is the last of the columns.</param>
public readonly record struct TableHeaderLook(Element Content, Element Grip, IReadOnlySignal<bool> IsLast)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TableHeaderLook";
        }

        var text = RecordText.Begin("TableHeaderLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
