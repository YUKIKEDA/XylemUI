namespace XylemUI.Primitives;

/// <summary>
/// A column of a data grid (design §13.1, "編集できる表", "編集の公開の形"): a <see cref="TableColumn{T, TColumnKey}"/>, which only
/// shows its cells, or a <see cref="DataGridColumn{T, TColumnKey, TValue}"/>, which holds a value of its own type and can edit it.
/// The grid takes columns of different value types in one list. Only these two types are data grid columns.
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
public interface IDataGridColumn<T, TColumnKey>
    where TColumnKey : notnull
{
    /// <summary>
    /// Gets the column's key; the keys of a grid's columns differ.
    /// </summary>
    TColumnKey Key { get; }

    /// <summary>
    /// Gets the column as a table's column: its key, header, cells, and width, which the grid lays out as a table does.
    /// </summary>
    internal TableColumn<T, TColumnKey> Table { get; }

    /// <summary>
    /// Gets a value indicating whether the column's cells can be edited.
    /// </summary>
    internal bool IsEditable { get; }

    /// <summary>
    /// Gets whether a row's cell of the column can be edited now: the column <see cref="IsEditable"/>, and its row allows it.
    /// </summary>
    /// <param name="item">The row's item.</param>
    /// <returns>Whether the cell can be edited.</returns>
    internal bool Edits(T item);

    /// <summary>
    /// Gets a value indicating whether the rows can be sorted by the column.
    /// </summary>
    internal bool CanSort { get; }

    /// <summary>
    /// Gets a value indicating whether the rows can be filtered by the column's cells (design §13.1, "絞り込みの形").
    /// </summary>
    internal bool CanFilter { get; }

    /// <summary>
    /// Gets the text of a row's cell that the column's filter goes by (design §13.1, "絞り込みの形"): the column's Format's, or the
    /// type's text in the locale; empty for a cell that writes nothing.
    /// </summary>
    /// <param name="item">The row's item.</param>
    /// <param name="locale">The locale of the types' texts.</param>
    /// <param name="use24HourFormat">Whether the hours run to 24.</param>
    /// <returns>The cell's text.</returns>
    internal string Text(T item, LocaleData locale, bool use24HourFormat);

    /// <summary>
    /// Gets a value indicating whether the user can grab the column's header and move it with the keys.
    /// </summary>
    internal bool CanMove { get; }

    /// <summary>
    /// Reads the column's value of each row once, for the grid's sort, which then compares the rows by their indexes.
    /// </summary>
    /// <param name="items">The rows' items.</param>
    /// <returns>The values, in the items' order, and how two of them compare.</returns>
    internal DataGridSortKeys SortKeys(IReadOnlyList<T> items);

    /// <summary>
    /// Gets a value indicating whether a press or Space on a cell turns its value, a check box's, and commits it, with no editing.
    /// </summary>
    internal bool Turns { get; }

    /// <summary>
    /// Turns a row's value of a column that <see cref="Turns"/> and commits it.
    /// </summary>
    /// <param name="item">The row's item.</param>
    internal void Turn(T item);

    /// <summary>
    /// Starts editing a row's cell of the column: the editor, on a copy of the cell's value.
    /// </summary>
    /// <param name="item">The row's item.</param>
    /// <param name="atEnd">Whether F2 started the editing, which puts the caret at the end of a text; a press selects it all.</param>
    /// <param name="commit">Commits the editing and moves down, as Enter does; the default text editor's Enter calls it.</param>
    /// <param name="cancel">Cancels the editing.</param>
    /// <param name="editors">What makes the parts of the default editors; <see langword="null"/> in each for the primitive's
    /// own.</param>
    /// <returns>The editing.</returns>
    /// <exception cref="InvalidOperationException">The column cannot edit.</exception>
    internal DataGridEdit Edit(T item, bool atEnd, Action commit, Action cancel, DataGridEditors editors);

    /// <summary>
    /// Writes the text a copy gives a row's cell of the column (design §13.1, "表のコピー").
    /// </summary>
    /// <param name="item">The row's item.</param>
    /// <param name="text">What the text is written to; nothing is for an empty cell.</param>
    internal void WriteCopy(T item, ref CopyWriter text);
}

/// <summary>
/// The editing of one cell, made by its column: the editor and the commit of the copy it edits.
/// </summary>
internal abstract class DataGridEdit
{
    /// <summary>
    /// Gets the editor, the cell's content while the editing lasts.
    /// </summary>
    public abstract Element Editor { get; }

    /// <summary>
    /// Gets why the last commit was refused, for the editor's input error or by the column; <see langword="null"/> while none was.
    /// </summary>
    public abstract IReadOnlySignal<string?> Error { get; }

    /// <summary>
    /// Commits the edited value through the column's commit function unless the editor reports an input error, and writes the reason
    /// to <see cref="Error"/>.
    /// </summary>
    /// <returns>Whether the column accepted the value.</returns>
    public abstract bool Commit();

    /// <summary>
    /// Tells the editing that its editor took the focus, after which a text field places its caret (a field that takes the focus
    /// selects its text).
    /// </summary>
    public virtual void Focused() { }
}

/// <summary>
/// A column's values of the rows, read once for a sort, so that a comparison of two rows reads no item and calls no function of the
/// app's but the comparer.
/// </summary>
internal abstract class DataGridSortKeys
{
    /// <summary>
    /// Compares the values of two rows.
    /// </summary>
    /// <param name="x">The first row's index in the items.</param>
    /// <param name="y">The second row's index in the items.</param>
    /// <returns>Less than 0 when the first row's value comes first, 0 when they are equal, more than 0 otherwise.</returns>
    public abstract int Compare(int x, int y);
}

/// <summary>
/// The values of a column of one type: by the column's comparer, else a <see cref="string"/>'s UTF-16 code units
/// (<see cref="StringComparer.Ordinal"/>), else the type's own order.
/// </summary>
/// <typeparam name="TValue">The type of the column's value.</typeparam>
/// <param name="keys">The rows' values, in the items' order.</param>
/// <param name="comparer">The column's comparer; <see langword="null"/> for the type's own order.</param>
internal sealed class DataGridSortKeys<TValue>(TValue[] keys, IComparer<TValue>? comparer) : DataGridSortKeys
{
    /// <inheritdoc/>
    public override int Compare(int x, int y) =>
        comparer is { } given ? given.Compare(keys[x], keys[y])
        : typeof(TValue) == typeof(string) ? string.CompareOrdinal((string?)(object?)keys[x], (string?)(object?)keys[y])
        : Comparer<TValue>.Default.Compare(keys[x], keys[y]);
}
