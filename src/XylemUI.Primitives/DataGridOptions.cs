using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The current cell of a data grid, how its columns change width, its column menu, how its rows are found by typing, what names and
/// invokes them, and how it makes them (design §13.1, "編集できる表"). The settings it shares with a table mean what a table's do
/// (<see cref="TableOptions{T, TKey, TColumnKey}"/>).
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TKey">The type of a row's key.</typeparam>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
public sealed record DataGridOptions<T, TKey, TColumnKey>
    where TKey : notnull
    where TColumnKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridOptions";
        }

        var text = RecordText.Begin("DataGridOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the signal of the grid's sorting, which the app reads and writes (design §13.1, "並べ替えの公開の形"; the owner's decision
    /// on Issue #2024's comment 8091861958): the columns the rows are sorted by, the first before the others, each with its
    /// direction. A press on a header (or Enter or Space on it) sorts by that column alone: turned when the rows were sorted by it,
    /// rising otherwise; with Shift it adds the column at the end, rising, or turns its direction where it is. The grid sorts a view of the
    /// items and leaves the app's list as it is; the sort is stable, so that rows with equal values keep the list's order. A column
    /// the grid does not have, or that cannot sort, is passed over. <see langword="null"/>, the default, for a signal of the grid's
    /// own.
    /// </summary>
    public Signal<IReadOnlyList<DataGridSort<TColumnKey>>>? Sort { get; init; }

    /// <summary>
    /// Gets what sorts the rows in the grid's place (design §13.1, "並べ替えの公開の形"), such as a database that sorts them itself:
    /// given the items and the sorting, it returns the indexes of the items in the order the rows show, the first row's first; an
    /// index it leaves out hides its item. <see langword="null"/>, the default, for the grid's own sort by the columns' values.
    /// </summary>
    public Func<IReadOnlyList<T>, IReadOnlyList<DataGridSort<TColumnKey>>, IReadOnlyList<int>>? SortRows { get; init; }

    /// <summary>
    /// Gets the signal of the grid's filter, which the app reads and writes (design §13.1, "絞り込みの形"; the owner's decisions on
    /// Issue #1822's comments 8285916387 to 8286020171): for each filtered column, the texts of its cells whose rows are hidden. The
    /// filter button of a column's header opens the list of its cells' texts, and its OK writes the signal when the list changed it;
    /// a column the grid does not have, or that cannot filter, is passed over, and a column that leaves the grid's columns leaves
    /// the filter. The grid filters before it sorts, and the app's <see cref="RowFilter"/> filters with it.
    /// <see langword="null"/>, the default, for a signal of the grid's own.
    /// </summary>
    public Signal<IReadOnlyList<DataGridFilter<TColumnKey>>>? Filter { get; init; }

    /// <summary>
    /// Gets the signal of the app's own condition on the rows (design §13.1, "絞り込みの形"): a row shows while it returns true and the
    /// columns' filter shows it. The app writes a new function when the condition changes, and the grid filters again.
    /// <see langword="null"/>, the default, or a signal of <see langword="null"/>, for no condition.
    /// </summary>
    public IReadOnlySignal<Func<T, bool>?>? RowFilter { get; init; }

    /// <summary>
    /// Gets what filters the rows by the columns' filter in the grid's place (design §13.1, "絞り込みの形"), such as a database that
    /// filters them itself: given the items, the filter, and a token that cancels the ask, it answers, now or later, with the indexes
    /// of the items that show, in the items' order. The grid then applies <see cref="RowFilter"/> and sorts what is left;
    /// <see cref="SortRows"/> is given that list. A task that is complete applies at once; while one is not, the grid shows the rows
    /// it showed, and a new filter, a change of the items, a commit, or the grid's removal cancels it, and its answer is dropped.
    /// What it throws goes to <see cref="ErrorReporting"/>, and the filter goes back to the one the rows show. The answer applies on
    /// the UI thread. <see langword="null"/>, the default, for the grid's own filter by the cells' texts.
    /// </summary>
    public Func<
        IReadOnlyList<T>,
        IReadOnlyList<DataGridFilter<TColumnKey>>,
        CancellationToken,
        Task<IReadOnlyList<int>>
    >? FilterRows { get; init; }

    /// <summary>
    /// Gets what makes the list of a column's filter in the grid's place (design §13.1, "絞り込みの形"): given the items, the column's
    /// key, the filter of the other columns, and a token that cancels the ask, it answers, now or later, with the texts the list
    /// offers, in the order it shows them; the empty text is the list's "(空白)", which the grid puts last. While a task is not
    /// complete, the list shows the loading row from 400 ms on; closing the list or removing the grid cancels it. What it throws
    /// goes to <see cref="ErrorReporting"/>, and the list stays empty. <see langword="null"/>, the default, for the texts of the
    /// cells of the rows the other columns leave, in the order the column sorts.
    /// </summary>
    public Func<
        IReadOnlyList<T>,
        TColumnKey,
        IReadOnlyList<DataGridFilter<TColumnKey>>,
        CancellationToken,
        Task<IReadOnlyList<string>>
    >? FilterValues { get; init; }

    /// <summary>
    /// Gets what lays out the panel a column's filter button opens, from its parts (design §13.1, "絞り込みの形"); with
    /// <see langword="null"/>, the default, the parts stand in a column.
    /// </summary>
    public Func<DataGridFilterLook, Element>? FilterPanel { get; init; }

    /// <summary>
    /// Gets what makes the content of each header's filter button (design §13.1, "絞り込みの形"), a theme's icon, given whether the
    /// column filters the rows: the icon of a filtered column is another shape, so that high contrast shows it too (the owner's
    /// decision on Issue #1822's comment 8296634910). With <see langword="null"/>, the default, the button holds an empty box and the
    /// header's look draws it.
    /// </summary>
    public Func<IReadOnlySignal<bool>, Element>? FilterButtonContent { get; init; }

    /// <summary>
    /// Gets what moves a column, which the app does (design §13.1, "列の順"; the owner's answers on Issue #1822's comments 8088014485
    /// and 8116220848): given the column's key and its new place in the app's list of columns, from 0, it moves the column there in
    /// the list, as <c>(column, index) =&gt; columns.Move(column, index)</c>; the grid moves none itself, and shows the new order once
    /// the list changes. The user asks for a move by dragging a header, which the grid asks for at the drop, or with Control, Shift,
    /// and the left or the right arrow on a focused header, which moves the column one place before or after. A column whose
    /// <c>CanMove</c> is false is not asked for, and no move takes a column across the border of the frozen columns
    /// (<see cref="FrozenCount"/>). An editing cell commits before a move; a value the column refuses keeps the editing, and the
    /// move is not asked for. <see langword="null"/>, the default, for a grid whose columns do not move.
    /// </summary>
    public Action<TColumnKey, int>? MoveColumnRequested { get; init; }

    /// <summary>
    /// Gets the signal of the grid's current cell, which the app reads and writes (design §13.1, "編集できる表", "今のセルを読み書きする",
    /// as WCT's DataGrid's <c>CurrentColumn</c> and <c>CurrentCellChanged</c>): the grid writes it when the keys, a press, or the focus
    /// move the cell, and a cell the app writes becomes the current one, scrolled into view, its row taking the focus when the grid
    /// holds it. <see langword="null"/> while no row has taken the focus, and after the current row's item goes. A cell whose row no
    /// item has, or whose item cannot be chosen, or whose column the grid does not have, is written back to the current one.
    /// <see langword="null"/>, the default, for a signal of the grid's own.
    /// </summary>
    public Signal<DataGridCellKey<TKey, TColumnKey>?>? CurrentCell { get; init; }

    /// <summary>
    /// Gets what a change of a column's width does to the other columns; <see cref="ColumnResizeMode.Grow"/> by default.
    /// </summary>
    public ColumnResizeMode ResizeMode { get; init; }

    /// <summary>
    /// Gets the number of columns from the first that stay at the start of the view while the rows scroll across (design §3.4, "先頭の列の
    /// 固定"; <see cref="VirtualColumns.FrozenCount"/>); <see langword="null"/>, the default, freezes none. While they are as wide as the
    /// view or wider, the whole row scrolls. The app may write another number while the grid shows: the position across and the current
    /// cell stay, and so does an editing. A negative number throws an <see cref="ArgumentOutOfRangeException"/>, and one past the
    /// columns freezes them all.
    /// </summary>
    public IReadOnlySignal<int>? FrozenCount { get; init; }

    /// <summary>
    /// Gets how much a column's width changes at each key, in logical pixels, 10 by default (design §13.1, round 2's question 6): Alt
    /// and the left or the right arrow on a focused header, and the left or the right arrow while the header changes the width. With
    /// Shift, the step is four times as much, as WinUI's resize gripper's is (<c>ResizeGripper.cpp</c> line 20).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is 0, negative, or not a finite number.</exception>
    public float KeyboardStep
    {
        get;
        init =>
            field =
                float.IsFinite(value) && value > 0
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(KeyboardStep), value, "A data grid's keyboard step is a finite number above 0.");
    } = 10;

    /// <summary>
    /// Gets what makes a column's menu, the panel of a <see cref="Primitive.Menu"/> made each time the menu opens, from the column's
    /// key: Shift+F10 and the application key open it below a focused header, and the up of the right button over a header at the
    /// pointer. Its items name the table's actions (<see cref="Primitive.MenuItem(IAction, Func{Computed{KeyBinding}, Element})"/>
    /// with <see cref="TableActions.ResizeColumn"/> and <see cref="TableActions.FitColumn"/>, whose words are
    /// <see cref="PrimitiveStrings"/>' <c>ResizeColumnLabel</c> and <c>FitColumnLabel</c>), which the header the menu opened from
    /// takes. <see langword="null"/>, the default, for no menu: Alt and the arrows and a drag of the header's edge still change the
    /// width.
    /// </summary>
    public Func<TColumnKey, Element>? ColumnMenu { get; init; }

    /// <summary>
    /// Gets the text a row is found by when the user types its first letters, as a list box finds an item; <see langword="null"/>,
    /// the default, finds none.
    /// </summary>
    public Func<T, string>? TextOf { get; init; }

    /// <summary>
    /// Gets the name assistive technology reads for a row, from its item; <see langword="null"/>, the default, or a function that
    /// returns <see langword="null"/> or an empty string, for the names of the row's made cells joined in the columns' order with
    /// <see cref="PrimitiveStrings"/>' <c>TableCellSeparator</c> (design §13.1, "Table", "A row's name"). The function runs each
    /// time the row's item changes, and again when a signal it reads changes. A name given here wins over the cells' as WinUI's
    /// <c>AutomationProperties.Name</c> on a TableView's row does (<c>TableViewRowAutomationPeer.cpp</c> lines 504 to 508).
    /// </summary>
    public Func<T, string?>? RowName { get; init; }

    /// <summary>
    /// Gets what invokes a row: Enter, a double click, and assistive technology's click on a row; <see langword="null"/>, the default,
    /// for nothing.
    /// </summary>
    public Action<TKey>? OnInvoke { get; init; }

    /// <summary>
    /// Gets how the grid makes its rows; <see langword="null"/> for the defaults. The rows run down whatever the options'
    /// <see cref="VirtualOptions.Axis"/> says, and the box scrolls across too; the columns are made within the options'
    /// <see cref="VirtualOptions.CacheExtent"/> before and after the viewport across.
    /// </summary>
    public VirtualOptions? Virtual { get; init; }

    /// <summary>
    /// Gets when the scroll bars of the grid's box show, how thick they are, and what draws them (design §13.1, "The parts that take
    /// scroll bars"); <see langword="null"/> for the defaults.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets what makes a row around the row of its cells (design §13.1, "Table", "The table's looks"): the element it returns holds
    /// <see cref="TableRowLook{T}.Cells"/> and is the row, which takes the focus, the pseudo-state <c>Selected</c>, the role Row, and
    /// the row's name. <see langword="null"/>, the default, for the row of
    /// the cells itself. It runs once for each row the table makes.
    /// </summary>
    public Func<TableRowLook<T>, Element>? Row { get; init; }

    /// <summary>
    /// Gets what makes a row's details (design §13.1, "行の詳細"; the owner's answer on Issue #1822's comment 8116220848), from the row's
    /// look, whose <see cref="TableRowLook{T}.Cells"/> the row holds itself: the grid puts them in the row below its cells, in the row's
    /// height, while <see cref="RowDetailsVisibility"/> or <see cref="OpenRowDetails"/> shows them, and makes them again each time they
    /// show. Tab goes from the row through the parts of its cells, then those of its details. Assistive technology reads them as a
    /// group named by <see cref="PrimitiveStrings"/>' <c>RowDetailsLabel</c>, after the cells. <see langword="null"/>, the default,
    /// for rows with no details.
    /// </summary>
    public Func<TableRowLook<T>, Element>? RowDetails { get; init; }

    /// <summary>
    /// Gets which rows show their <see cref="RowDetails"/>; <see cref="DataGridRowDetailsVisibility.WhenSelected"/> by default, as WCT's
    /// and Avalonia's grids do. The grid has no key or button of its own that opens or closes details: an app that wants one puts it in a
    /// cell and writes <see cref="OpenRowDetails"/>.
    /// </summary>
    public DataGridRowDetailsVisibility RowDetailsVisibility { get; init; }

    /// <summary>
    /// Gets the signal of the keys of the rows the app opens: they show their <see cref="RowDetails"/> besides the rows
    /// <see cref="RowDetailsVisibility"/> shows. The grid keeps rows by their keys, so a sort does not move what is open.
    /// <see langword="null"/>, the default, for none.
    /// </summary>
    public IReadOnlySignal<IReadOnlySet<TKey>>? OpenRowDetails { get; init; }

    /// <summary>
    /// Gets a value indicating whether a row's <see cref="RowDetails"/> stay where they are while the rows scroll across, as wide as
    /// the view; <see langword="false"/>, the default, for details that scroll with the row, as wide as its cells (WCT's
    /// <c>AreRowDetailsFrozen</c>, <c>DataGrid.cs</c> line 530).
    /// </summary>
    public bool RowDetailsFrozen { get; init; }

    /// <summary>
    /// Gets what makes a cell of a row around the content its column made (design §13.1, "編集できる表"): the element it returns holds
    /// <see cref="DataGridCellLook.Content"/> and is the cell for assistive technology; <see cref="DataGridCellLook.IsCurrent"/> says
    /// whether it is the current cell. <see langword="null"/>, the default, for the content itself. It runs once for each cell the grid
    /// makes.
    /// </summary>
    public Func<DataGridCellLook, Element>? Cell { get; init; }

    /// <summary>
    /// Gets what makes the frame of a refused value over the editing cell (design §13.1, "受け付けられない値の見せ方"; WCT's
    /// InvalidVisualElement): it is given whether a refused commit's reason stands, and returns a node that draws the frame while it
    /// does, which the grid puts last in the cell, over its other children, when the editing begins, and takes out when it ends, so
    /// that only the editing cell holds one. <see langword="null"/>, the default, for none.
    /// </summary>
    public Func<IReadOnlySignal<bool>, Element>? ErrorFrame { get; init; }

    /// <summary>
    /// Gets what makes the field of the default editor, which a column of strings with no <c>Editor</c> edits in (design §13.1,
    /// "編集中のセルの見た目"): it is given the copy of the cell's text and the field's options, the selection and the submit that
    /// commits, and returns the field, which takes the content's place in the cell. <see langword="null"/>, the default, for
    /// <see cref="Primitive.TextField(Signal{string}, TextFieldOptions?)"/>.
    /// </summary>
    public Func<Signal<string>, TextFieldOptions, Element>? TextEditor { get; init; }

    /// <summary>
    /// Gets what makes the number box of the default editor of a column of <see cref="int"/> or <see cref="double"/>, or their nullable
    /// types, with no <c>Editor</c> (design §13.1, "列の型ごとの既定の編集の部品"): it is given the box's value and options, and returns the
    /// box. <see langword="null"/>, the default, for <see cref="Primitive.NumberBox(Signal{double?}, NumberBoxOptions?)"/>.
    /// </summary>
    public Func<Signal<double?>, NumberBoxOptions, Element>? NumberEditor { get; init; }

    /// <summary>
    /// Gets what makes the number box of the default editor of a column of <see cref="decimal"/> or <see cref="Nullable{T}"/> of it,
    /// with no <c>Editor</c>; <see langword="null"/>, the default, for
    /// <see cref="Primitive.NumberBox(Signal{decimal?}, NumberBoxOptions?)"/>.
    /// </summary>
    public Func<Signal<decimal?>, NumberBoxOptions, Element>? DecimalEditor { get; init; }

    /// <summary>
    /// Gets what makes the date picker of the default editor of a column of <see cref="DateOnly"/> or <see cref="Nullable{T}"/> of it,
    /// with no <c>Editor</c>; <see langword="null"/>, the default, for
    /// <see cref="Primitive.CalendarDatePicker(Signal{DateOnly?}, CalendarDatePickerOptions?)"/>.
    /// </summary>
    public Func<Signal<DateOnly?>, CalendarDatePickerOptions, Element>? DateEditor { get; init; }

    /// <summary>
    /// Gets what makes the date and time field of the default editor of a column of <see cref="DateTime"/> or
    /// <see cref="Nullable{T}"/> of it, with no <c>Editor</c>; <see langword="null"/>, the default, for
    /// <see cref="Primitive.DateTimeField(Signal{DateTime?}, DateTimeFieldOptions?)"/>.
    /// </summary>
    public Func<Signal<DateTime?>, DateTimeFieldOptions, Element>? DateTimeEditor { get; init; }

    /// <summary>
    /// Gets what makes the check box of a cell of a column of <see cref="bool"/> or <see cref="Nullable{T}"/> of it with no
    /// <c>Format</c> (design §13.1, "チェックボックスの列"): it is given the box's state, which follows the row's value, and options, of
    /// three states for <see cref="Nullable{T}"/>, and returns the box. A press or Space on the cell turns the value and commits it.
    /// <see langword="null"/>, the default, for <see cref="Primitive.Checkbox(Element, Signal{bool?}, CheckboxOptions?)"/>.
    /// </summary>
    public Func<Signal<bool?>, CheckboxOptions, Element>? CheckCell { get; init; }

    /// <summary>
    /// Gets what makes a column's header around the content its column made and the grip at its right edge (design §13.1, "Table",
    /// "The table's looks"): the element it returns holds <see cref="TableHeaderLook.Content"/> and <see cref="TableHeaderLook.Grip"/>
    /// and is the column header, which takes the focus, the role ColumnHeader, and the column menu. <see langword="null"/>, the
    /// default, for a row of the content and the grip. It runs once for each header the table makes.
    /// </summary>
    public Func<TableHeaderLook, Element>? HeaderCell { get; init; }

    /// <summary>
    /// Gets what makes the header around the box that holds the row of the column headers and cuts it at the table's width (design
    /// §13.1, "Table", "The table's looks"): the element it returns holds the box it receives. <see langword="null"/>, the default, for
    /// the box itself. It runs once, when the table is made.
    /// </summary>
    public Func<Element, Element>? HeaderRow { get; init; }
}
