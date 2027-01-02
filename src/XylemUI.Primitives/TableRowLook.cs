using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a table's row sees of it (design §13.1, "Table", "The table's looks"): the item, whether it is
/// selected, and the row of its cells, which the element the function returns holds. That element is the row: it takes the focus,
/// the pseudo-state <c>Selected</c>, the role Row, and the row's name.
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <param name="Item">The item, written again when the item of the row's key changes.</param>
/// <param name="IsSelected">Whether the row's item is selected.</param>
/// <param name="Cells">The row of the cells of the columns' range, which the row holds.</param>
/// <param name="MeetsBottom">Whether the row's end meets the bottom of the rows' box: of the rows, the one whose end is nearest the
/// box's bottom, within half a pixel (a pixel at the end of the scroll); false for every row while the box keeps room for its scroll
/// bar below. A look that frames the table leaves out the row's line below while it is true (design §13.1, "表と列のあるツリーの値").
/// When the row changes, only the row that left and the row that came are told.</param>
/// <param name="Details">The row's details (design §13.1, "行の詳細"): a data grid's with <c>RowDetails</c>, which the row holds below
/// its cells, in a surface of the look's own; none (<see cref="Element.IsNone"/>) for a table's row and a data grid's with no details.
/// They come and go with the row's <c>RowDetailsVisibility</c> and <c>OpenRowDetails</c>; the node stays, empty while they are
/// hidden. The colors of the row's selection and of the pointer over it belong to the cells' part.</param>
public readonly record struct TableRowLook<T>(
    IReadOnlySignal<T> Item,
    IReadOnlySignal<bool> IsSelected,
    Element Cells,
    IReadOnlySignal<bool> MeetsBottom,
    Element Details = default
)
{
    /// <summary>
    /// Gets the row's index among the rows, from 0, as a signal the table sets when the index changes (an item inserted or removed
    /// before the row, or the items written again). It is made at the first call, which is made while the look runs: a table whose
    /// look does not call it makes no signal for its rows. A banded look reads the parity (design §13.1, "Table", "The table's
    /// looks").
    /// </summary>
    /// <returns>The signal of the row's index.</returns>
    /// <exception cref="InvalidOperationException">The look that made the row returned before the call.</exception>
    public IReadOnlySignal<int> RowIndex() =>
        VirtualRowIndex.Ask() ?? throw new InvalidOperationException("A table's row reads its index while its look runs; the look returned.");

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TableRowLook";
        }

        var text = RecordText.Begin("TableRowLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
