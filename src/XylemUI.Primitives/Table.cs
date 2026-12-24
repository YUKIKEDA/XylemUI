using System.Diagnostics;

namespace XylemUI.Primitives;

/// <content>
/// The table (design §13.1, "Table").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a table (design §13.1, "Table"): a header row above a box that scrolls down and across and makes a row for each item that
    /// shows, as a list box does, with the selection the app keeps. In each row and in the header, only the cells of the columns that
    /// show across and of those within the cache extent before and after are made (<see cref="VirtualColumns"/>); a cell is told apart
    /// by its row's key and its column's key, so that a scroll across keeps the cells of the columns that stay. The header follows the
    /// box's position across. The rows take the focus and the keys of a list box, the left and the right arrows scroll across, and Tab
    /// stops once in the header and once in the rows. In the header, the arrows across, Home, and End move among the column headers,
    /// scrolling the column into view; Alt and an arrow across change the focused column's width by
    /// <see cref="TableOptions{T, TKey, TColumnKey}.KeyboardStep"/>, four times as much with Shift; and a press on a header's right
    /// edge drags the width, as a second press of a double click there fits it to the cells made. The table has no look of its own: the options' <see cref="TableOptions{T, TKey, TColumnKey}.Row"/>, <see cref="TableOptions{T, TKey, TColumnKey}.Cell"/>, <see cref="TableOptions{T, TKey, TColumnKey}.HeaderCell"/>, and <see cref="TableOptions{T, TKey, TColumnKey}.HeaderRow"/> give one.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key, which tells the rows apart.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key, which tells the columns apart.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="columns">The columns, in their order across; the keys of the columns differ.</param>
    /// <param name="selection">The selection of the rows, whose mode the table follows.</param>
    /// <param name="options">How the columns change width, the column menu, typing, invoking, and how the rows are made; the defaults
    /// when <see langword="null"/>.</param>
    /// <returns>The table's root, which holds the header and the box of the rows.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Table<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        TableOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(selection);
        RequireScope(nameof(Table));
        return new TableState<T, TKey, TColumnKey>(items, key, columns, selection, options ?? new TableOptions<T, TKey, TColumnKey>()).BuildTable();
    }

    /// <summary>
    /// Makes a table of the items of a list signal, as
    /// <see cref="Table{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, TableOptions{T, TKey, TColumnKey}?)"/>
    /// does, with the list's keys (design §13.1, question 12 of the list signal). A splice of the list costs in proportion to the rows
    /// it changes; the keys it removes leave the selection when the batch ends, unless the same batch puts them back.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="columns">The columns, in their order across; the keys of the columns differ.</param>
    /// <param name="selection">The selection of the rows, whose mode the table follows.</param>
    /// <param name="options">How the columns change width, the column menu, typing, invoking, and how the rows are made; the defaults
    /// when <see langword="null"/>.</param>
    /// <returns>The table's root, which holds the header and the box of the rows.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element Table<T, TKey, TColumnKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        TableOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(selection);
        RequireScope(nameof(Table));
        var state = new TableState<T, TKey, TColumnKey>(items, items.Key, columns, selection, options ?? new TableOptions<T, TKey, TColumnKey>());
        _ = state.From(items);
        return state.BuildTable();
    }

    // One table: a list box whose rows hold the cells of the columns' range, with the columns (TableGrid) around its box.
    private sealed class TableState<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        TableOptions<T, TKey, TColumnKey> options
    ) : ListBoxState<T, TKey>(items, key, selection, NoLook, ListOptions(options))
        where TKey : notnull
        where TColumnKey : notnull
    {
        private readonly TableGrid<T, TKey, TColumnKey> _grid = new(columns, options);

        // The table's role, and how many rows and columns it has.
        private AccessibilityInfo TableInfo(int rows, int count)
        {
            SemanticsStates states = Mode is SelectionMode.Multiple or SelectionMode.Extended
                ? SemanticsStates.Multiselectable
                : SemanticsStates.None;
            return new AccessibilityInfo
            {
                Role = SemanticsRole.Table,
                States = states,
                Table = new SemanticsTable { RowCount = rows, ColumnCount = count },
            };
        }

        public Element BuildTable() => _grid.Build(this, Build, TableInfo, ItemCount);

        // The number of rows: the items' (a list signal's count is read as its list).
        private int ItemCount() => Items.Get().Count;

        // The rows' box scrolls down and across; the rows run down.
        protected override Element MakeBox() => TableGrid<T, TKey, TColumnKey>.MakeBox();

        // The box of the rows has no role: the table's root is the table, which holds the header and the rows.
        protected override AccessibilityInfo ListInfo() => NoInfo;

        // A row is a row of the table, selected or not when the table selects, with no selected state when it selects nothing, and
        // with the name the options give it from its item when they give one; the virtualized list writes its index.
        protected override AccessibilityInfo RowInfo(TKey k, bool selected)
        {
            AccessibilityInfo info =
                Mode == SelectionMode.None ? Roles.Row
                : selected ? SelectedRowInfo
                : SelectableRowInfo;
            return _grid.NamedInfo(k, info);
        }

        // A row holds the cells of the columns' range, which it tells apart by the columns' keys, in the row of TableOptions.Row, and has the name of
        // TableOptions.RowName or of its cells (TableGrid.NameRow).
        protected override Element MakeLook(IReadOnlySignal<T> item, TKey k, IReadOnlySignal<bool> isSelected) => _grid.MakeRow(k, item, isSelected);

        // The table's settings as a list box's: the rows run down, and the box takes the table's scroll bars.
        private static ListBoxOptions<T, TKey> ListOptions(TableOptions<T, TKey, TColumnKey> options) =>
            new()
            {
                TextOf = options.TextOf,
                OnInvoke = options.OnInvoke,
                Virtual = (options.Virtual ?? new VirtualOptions()) with { Axis = ScrollAxis.Vertical },
                ScrollBars = options.ScrollBars,
            };

        // The look of a row is the table's own (MakeLook).
        private static Element NoLook(ListRowLook<T> look) => throw new UnreachableException();

        private static readonly AccessibilityInfo NoInfo = new();

        private static readonly AccessibilityInfo SelectableRowInfo = new() { Role = SemanticsRole.Row, States = SemanticsStates.Selectable };

        private static readonly AccessibilityInfo SelectedRowInfo = new()
        {
            Role = SemanticsRole.Row,
            States = SemanticsStates.Selectable | SemanticsStates.Selected,
        };
    }
}
