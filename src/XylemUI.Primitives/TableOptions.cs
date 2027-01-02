using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How the columns of a table or a tree table change width, its column menu, how its rows are found by typing, what names and invokes
/// them, and how it makes them (design §13.1, "Table" and "The tree with columns").
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TKey">The type of a row's key.</typeparam>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
public sealed record TableOptions<T, TKey, TColumnKey>
    where TKey : notnull
    where TColumnKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TableOptions";
        }

        var text = RecordText.Begin("TableOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets what a change of a column's width does to the other columns; <see cref="ColumnResizeMode.Grow"/> by default.
    /// </summary>
    public ColumnResizeMode ResizeMode { get; init; }

    /// <summary>
    /// Gets the number of columns from the first that stay at the start of the view while the rows scroll across (design §3.4, "先頭の列の
    /// 固定"; <see cref="VirtualColumns.FrozenCount"/>); <see langword="null"/>, the default, freezes none. While they are as wide as the
    /// view or wider, the whole row scrolls. The app may write another number while the table shows: the position across stays. A negative
    /// number throws an <see cref="ArgumentOutOfRangeException"/>, and one past the columns freezes them all.
    /// </summary>
    public IReadOnlySignal<int>? FrozenCount { get; init; }

    /// <summary>
    /// Gets the column of a tree table whose cells hold the disclosure and the indent of their row (design §13.1, "The tree with
    /// columns"): none chosen, the default, or a key that no column has, for the first column. A table has no disclosure and does not
    /// read it.
    /// </summary>
    public ColumnChoice<TColumnKey> ExpanderColumn { get; init; }

    /// <summary>
    /// Gets what makes, for each row of a tree table, the part of the expander column's cell before the column's own content: the
    /// indent of the row's level and the disclosure, a node of it marked with <see cref="Primitive.TreeDisclosure"/>, as a tree's row
    /// look marks its own (design §13.1, "The tree with columns"). The row's look has no check: a tree table has none.
    /// <see langword="null"/>, the default, for nothing before the content, as a tree table with no look of its own; the keys and
    /// assistive technology still open and close the nodes. A table has no disclosure and does not read it.
    /// </summary>
    public Func<TreeRowLook<T>, Element>? Expander { get; init; }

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
                    : throw new ArgumentOutOfRangeException(nameof(KeyboardStep), value, "A table's keyboard step is a finite number above 0.");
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
    /// the default, finds none. A tree table takes the text from its own <c>textOf</c>, which it requires, and refuses this one.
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
    /// Gets how the table makes its rows; <see langword="null"/> for the defaults. The rows run down whatever the options'
    /// <see cref="VirtualOptions.Axis"/> says, and the box scrolls across too; the columns are made within the options'
    /// <see cref="VirtualOptions.CacheExtent"/> before and after the viewport across.
    /// </summary>
    public VirtualOptions? Virtual { get; init; }

    /// <summary>
    /// Gets when the scroll bars of the table's box show, how thick they are, and what draws them (design §13.1, "The parts that take
    /// scroll bars"); <see langword="null"/> for the defaults.
    /// </summary>
    public ScrollBarOptions? ScrollBars { get; init; }

    /// <summary>
    /// Gets what makes a row around the row of its cells (design §13.1, "Table", "The table's looks"): the element it returns holds
    /// <see cref="TableRowLook{T}.Cells"/> and is the row, which takes the focus, the pseudo-state <c>Selected</c>, the role Row, and
    /// the row's name, and in a tree table the keys that open and close the node. <see langword="null"/>, the default, for the row of
    /// the cells itself. It runs once for each row the table makes.
    /// </summary>
    public Func<TableRowLook<T>, Element>? Row { get; init; }

    /// <summary>
    /// Gets what makes a cell of a row around the content its column made (design §13.1, "Table", "The table's looks"): the element
    /// it returns holds <see cref="TableCellLook.Content"/> and, in a tree table's expander column, <see cref="TableCellLook.Lead"/>,
    /// and is the cell for assistive technology. <see langword="null"/>, the default, for the content itself, after the lead in a tree
    /// table's expander column. It runs once for each cell the table makes.
    /// </summary>
    public Func<TableCellLook, Element>? Cell { get; init; }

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
