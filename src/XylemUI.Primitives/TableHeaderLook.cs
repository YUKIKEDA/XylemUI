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
/// <param name="MeetsEnd">Whether the last column's end meets the end of the rows' box across, within half a pixel, as the columns'
/// widths, the box's width, and the scroll position across leave it; false while the box keeps room for its scroll bar across. A
/// look that frames the table leaves out the last column's line while it is true and the header's column is the last (design §13.1,
/// "表と列のあるツリーの値"). One signal for the table.</param>
/// <param name="Sort">The direction the rows are sorted by the header's column, for the look's mark (design §13.1, "並べ替えの公開の形");
/// <see langword="null"/> while they are not, and always for a table's header, which sorts nothing.</param>
public readonly record struct TableHeaderLook(
    Element Content,
    Element Grip,
    IReadOnlySignal<bool> IsLast,
    IReadOnlySignal<bool> MeetsEnd,
    IReadOnlySignal<SortDirection?> Sort
)
{
    /// <summary>
    /// Gets the filter button of a data grid's column (design §13.1, "絞り込みの形"), which the look places in the header, as a press
    /// on it opens the column's filter and no sort; no node for a table's header and for a column that cannot filter.
    /// </summary>
    public Element Filter { get; init; }

    /// <summary>
    /// Gets whether the rows are filtered by the header's column, for the filter button's look (design §13.1, "絞り込みの形"); always
    /// false for a table's header.
    /// </summary>
    public IReadOnlySignal<bool> IsFiltered { get; init; } = Unfiltered;

    private static readonly IReadOnlySignal<bool> Unfiltered = Signal.Create(false);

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
