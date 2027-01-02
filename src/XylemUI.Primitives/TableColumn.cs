using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A column of a table (design §13.1, "Table"; round 3's questions 7 to 9): its stable key, which tells its cells apart in each row
/// with the row's key, what makes its header and its cells, and its width, which the app keeps outside the rows and the table writes
/// when the user drags the header's edge or changes the width from the keyboard. In a data grid, such a column only shows its cells
/// (design §13.1, "編集できる表", "編集の公開の形").
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
/// <param name="Key">The column's key; the keys of a table's columns differ.</param>
/// <param name="Header">Makes the content of the column's header, once for each header cell the table makes.</param>
/// <param name="Cell">Makes the content of the column's cell in a row, from the row's item.</param>
/// <param name="Width">The column's width.</param>
public sealed record TableColumn<T, TColumnKey>(
    TColumnKey Key,
    Func<Element> Header,
    Func<IReadOnlySignal<T>, Element> Cell,
    Signal<ColumnWidth> Width
) : IDataGridColumn<T, TColumnKey>
    where TColumnKey : notnull
{
    TableColumn<T, TColumnKey> IDataGridColumn<T, TColumnKey>.Table => this;

    bool IDataGridColumn<T, TColumnKey>.IsEditable => false;

    bool IDataGridColumn<T, TColumnKey>.CanSort => false;

    bool IDataGridColumn<T, TColumnKey>.CanFilter => false;

    string IDataGridColumn<T, TColumnKey>.Text(T item, LocaleData locale, bool use24HourFormat) =>
        throw new InvalidOperationException("A table's column has no value to filter by.");

    // A table's column in a data grid moves as any other (design §13.1, "列の順"; the owner's answer on Issue #1822's comment
    // 8116220848): a table, which only reads, moves no column, so the column has no CanMove of its own.
    bool IDataGridColumn<T, TColumnKey>.CanMove => true;

    DataGridSortKeys IDataGridColumn<T, TColumnKey>.SortKeys(IReadOnlyList<T> items) =>
        throw new InvalidOperationException("A table's column only shows its cells; it does not sort.");

    bool IDataGridColumn<T, TColumnKey>.Edits(T item) => false;

    bool IDataGridColumn<T, TColumnKey>.Turns => false;

    void IDataGridColumn<T, TColumnKey>.Turn(T item) => throw new InvalidOperationException("A table's column only shows its cells.");

    DataGridEdit IDataGridColumn<T, TColumnKey>.Edit(T item, bool atEnd, Action commit, Action cancel, DataGridEditors editors) =>
        throw new InvalidOperationException("A table's column only shows its cells; a data grid edits a DataGridColumn's.");

    void IDataGridColumn<T, TColumnKey>.WriteCopy(T item, ref CopyWriter text) => text.Write(CopyText?.Invoke(item));

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TableColumn";
        }

        var text = RecordText.Begin("TableColumn");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the narrowest the column is, in logical pixels; 0 by default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public float MinWidth
    {
        get;
        init =>
            field =
                float.IsFinite(value) && value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(MinWidth), value, "A column's minimum width is a finite number of at least 0.");
    }

    /// <summary>
    /// Gets the widest the column is, in logical pixels; no bound (<see cref="float.PositiveInfinity"/>) by default. Below
    /// <see cref="MinWidth"/>, the minimum wins.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
    public float MaxWidth
    {
        get;
        init =>
            field =
                !float.IsNaN(value) && value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(MaxWidth), value, "A column's maximum width is a number of at least 0.");
    } = float.PositiveInfinity;

    /// <summary>
    /// Gets a value indicating whether the user can change the column's width, by its header's edge and from the keyboard;
    /// <see langword="true"/> by default.
    /// </summary>
    public bool IsResizable { get; init; } = true;

    /// <summary>
    /// Gets the text a copy of a data grid's rows gives the column's cell of a row's item (design §13.1, "表のコピー"; the owner's
    /// decision on Issue #2331's comment 8285285821); <see langword="null"/>, the default, for an empty cell, since the column holds
    /// no value. A table that is not a data grid does not read it.
    /// </summary>
    public Func<T, string?>? CopyText { get; init; }

    /// <summary>
    /// Returns a width kept within the column's bounds: the minimum wins over a maximum below it.
    /// </summary>
    /// <param name="width">The width, in logical pixels.</param>
    /// <returns>The width within the bounds.</returns>
    internal float Bound(float width) => Math.Max(MinWidth, Math.Min(width, MaxWidth));
}

/// <summary>
/// What a drag of a column header's edge, and a change of its width from the keyboard, does to the other columns (design §13.1,
/// round 1's question 16).
/// </summary>
public enum ColumnResizeMode : byte
{
    /// <summary>
    /// The default: the column takes the width in logical pixels, the shares divide the room that is left, and a table wider than its
    /// viewport scrolls across (Avalonia's table view).
    /// </summary>
    Grow,

    /// <summary>
    /// The table keeps its width: the column takes the width from the columns after it, each down to its minimum, when it grows, and
    /// gives it to the next column, taking it from itself and the columns before it, when it shrinks (zed's redistributable columns);
    /// the columns it changes become shares, so that the table fits its viewport when the viewport changes.
    /// </summary>
    Redistribute,
}
