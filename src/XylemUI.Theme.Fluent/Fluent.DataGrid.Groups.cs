using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent data grid with row groups of row DG1e (design §13.1, "行のグループの形"): the Fluent data grid's looks.
public static partial class Fluent
{
    /// <summary>
    /// Makes a data grid whose rows are in groups
    /// (<see cref="Primitive.DataGrid{T, TKey, TColumnKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridGroups{T, TGroupKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>),
    /// drawn as the Fluent data grid
    /// (<see cref="DataGrid{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?, TableStyle?)"/>).
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="groups">How the rows go in groups.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the grid looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's frame, which holds the grid.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DataGrid<T, TKey, TColumnKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridGroups<T, TGroupKey> groups,
        DataGridOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.DataGrid(items, key, columns, selection, groups, look.GridOptions(options)));
    }

    /// <summary>
    /// Makes a data grid of the items of a list signal whose rows are in groups
    /// (<see cref="Primitive.DataGrid{T, TKey, TColumnKey, TGroupKey}(ListSignal{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridGroups{T, TGroupKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>),
    /// drawn as the other overload's.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="groups">How the rows go in groups.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the grid looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's frame, which holds the grid.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DataGrid<T, TKey, TColumnKey, TGroupKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridGroups<T, TGroupKey> groups,
        DataGridOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.DataGrid(items, columns, selection, groups, look.GridOptions(options)));
    }
}
