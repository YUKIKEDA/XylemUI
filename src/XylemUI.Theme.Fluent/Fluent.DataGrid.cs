using XylemUI.Primitives;

namespace XylemUI.Theme.Fluent;

// The Fluent data grid of row DG1 (design §13.1, "編集できる表"): the Fluent table's looks, with the focus ring on the current cell
// instead of the row (the owner's form A, Issue #1822's comment 8018120785). WCT is the Windows Community Toolkit's DataGrid at
// winui-7.1.2, CommunityToolkit.WinUI.UI.Controls.DataGrid/DataGrid/DataGrid.xaml.
public static partial class Fluent
{
    /// <summary>
    /// Makes a data grid (<see cref="Primitive.DataGrid{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>)
    /// drawn as the Fluent table (<see cref="Table{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, TableOptions{T, TKey, TColumnKey}?, TableStyle?)"/>),
    /// but for the focus ring: while a row has the focus, after a press as after a key, its current cell draws a ring of 2 in
    /// colorStrokeFocus2 with one of 1 in colorStrokeFocus1 inside it, with the corners 4 and 1 below the cell's top, and the row draws
    /// none (WCT's cell's focus visual, DataGrid.xaml lines 484 to 490, which DataGridCell.cs lines 286 to 295 show while the grid has
    /// the focus). In high contrast the rings are WindowText and Window. While a header has the focus, or the focus is outside the grid,
    /// no cell draws a ring. The options' own values win.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="key">The function that gives an item's key.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the grid looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's frame, which holds the grid.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DataGrid<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.DataGrid(items, key, columns, selection, look.GridOptions(options)));
    }

    /// <summary>
    /// Makes a data grid of the items of a list signal
    /// (<see cref="Primitive.DataGrid{T, TKey, TColumnKey}(ListSignal{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>),
    /// drawn as the other overload's.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="columns">The columns, in their order across.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The grid's options; the defaults when <see langword="null"/>.</param>
    /// <param name="style">How the grid looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's frame, which holds the grid.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No theme is provided here; or no window's root function is running, or there is
    /// no current scope.</exception>
    [UiThreadOnly]
    public static Element DataGrid<T, TKey, TColumnKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridOptions<T, TKey, TColumnKey>? options = null,
        TableStyle? style = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        var look = new TableLook<T, TKey, TColumnKey>(FluentTheme.UseForControl(), style, hasChildren: null);
        return look.Frame(Primitive.DataGrid(items, columns, selection, look.GridOptions(options)));
    }

    private sealed partial class TableLook<T, TKey, TColumnKey>
    {
        public DataGridOptions<T, TKey, TColumnKey> GridOptions(DataGridOptions<T, TKey, TColumnKey>? options)
        {
            DataGridOptions<T, TKey, TColumnKey> given = options ?? new DataGridOptions<T, TKey, TColumnKey>();
            return given with
            {
                Row = given.Row ?? GridRow,
                Cell = given.Cell ?? GridCell,
                ErrorFrame = given.ErrorFrame ?? ErrorFrame,
                HeaderCell = given.HeaderCell ?? HeaderCell,
                HeaderRow = given.HeaderRow ?? HeaderRow,
                ScrollBars = given.ScrollBars ?? ScrollBarOptions(),
            };
        }

        private Element GridRow(TableRowLook<T> look) => Row(look, focusRing: false);

        // A cell of the table with the current cell's ring over it, in the row's state group so that it shows while the row has the
        // focus, also after a press (the owner's answer, Issue #1822's comment 8022661499: unlike the other parts' rings, which follow
        // focus-visible); 1 below the cell's top, so that it does not meet the line of the row above, and the corners 4 of the row's
        // ground.
        private Element GridCell(DataGridCellLook look)
        {
            Element ring = Elements.Box().Absolute(0, 1, 0, 0).CornerRadius(4).HitTestVisible(false);
            Element cell = ThemeLayout.Append(Cell(new TableCellLook(look.Content, null, look.IsLast, look.MeetsEnd)), ring);
            IReadOnlySignal<bool> isCurrent = look.IsCurrent;
            _ = Effect.Create(() =>
            {
                TableLooks looks = TableLooks.Of(theme.Get());
                _ = ring.GroupFocused(RowGroup, isCurrent.Get() ? looks.CellFocus : default);
            });
            return cell;
        }

        // The frame of a refused value over the editing cell, where the ring lies, square (the owner's decision A, Issue #1822's
        // comment 8082076484: WCT's InvalidVisualElement, a rectangle of 1 over the cell, DataGrid.xaml line 499).
        private Element ErrorFrame(IReadOnlySignal<bool> shown)
        {
            Element frame = Elements.Box().Absolute(0, 1, 0, 0).HitTestVisible(false);
            _ = Effect.Create(() => frame.Border(1, shown.Get() ? TableLooks.Of(theme.Get()).Invalid : default));
            return frame;
        }
    }
}
