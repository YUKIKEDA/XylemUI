using System.Diagnostics;
using System.Numerics;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The data grid (design §13.1, "編集できる表").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a data grid (design §13.1, "編集できる表"): a table (<see cref="Table{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, TableOptions{T, TKey, TColumnKey}?)"/>)
    /// whose rows also hold a current cell, which assistive technology is told as the cell the focus is on: the grid is a grid, its
    /// cells are a grid's cells, and the focused row's active descendant is the current cell (design §13.1, "編集できる表", "a11y" and
    /// "キーボードのフォーカス"). The rows take the focus and the keys of a list box, and the current column goes with the moves among
    /// the rows; the left and the right arrows move the current cell along its row and leave the selection, stopping at the ends; Home
    /// and End move it to the row's first and last cells; and Control with Home and End to the first and the last row's. A press on a
    /// cell makes it the current cell. The app reads and writes the current cell through the options'
    /// <see cref="DataGridOptions{T, TKey, TColumnKey}.CurrentCell"/>. The header, the columns' widths, and the looks are a table's.
    /// F2, or a press on the current cell, edits it when its column is a <see cref="DataGridColumn{T, TColumnKey, TValue}"/> with a
    /// commit function (design §13.1, "編集できる表", "編集の始め方"): the column's editor takes the cell's place and the focus.
    /// Enter commits and moves down, Tab commits and edits the next editable cell (Shift with Tab the one before), Esc cancels, and
    /// the focus leaving the grid or a press on another cell commits; a value the column refuses keeps the cell in editing.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key, which tells the rows apart.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key, which tells the columns apart.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="columns">The columns, in their order across, which only show their cells (<see cref="TableColumn{T, TColumnKey}"/>)
    /// or can edit them (<see cref="DataGridColumn{T, TColumnKey, TValue}"/>); the keys of the columns differ.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The current cell, how the columns change width, the column menu, typing, invoking, and how the rows are
    /// made; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's root, which holds the header and the box of the rows.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DataGrid<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(selection);
        RequireScope(nameof(DataGrid));
        return new DataGridState<T, TKey, TColumnKey>(
            items,
            key,
            columns,
            selection,
            options ?? new DataGridOptions<T, TKey, TColumnKey>()
        ).BuildGrid();
    }

    /// <summary>
    /// Makes a data grid of the items of a list signal, as
    /// <see cref="DataGrid{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the rows it changes.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="columns">The columns, in their order across, which only show their cells (<see cref="TableColumn{T, TColumnKey}"/>)
    /// or can edit them (<see cref="DataGridColumn{T, TColumnKey, TValue}"/>); the keys of the columns differ.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The current cell, how the columns change width, the column menu, typing, invoking, and how the rows are
    /// made; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's root, which holds the header and the box of the rows.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DataGrid<T, TKey, TColumnKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(selection);
        RequireScope(nameof(DataGrid));
        DataGridOptions<T, TKey, TColumnKey> given = options ?? new DataGridOptions<T, TKey, TColumnKey>();
        var shown = new ShownRows<T, TKey, TColumnKey>(items, given, columns);
        var state = new DataGridState<T, TKey, TColumnKey>(shown.Rows, items.Key, columns, selection, given, shown.Order);
        _ = state.From(shown.Rows);
        shown.Start();
        return state.BuildGrid();
    }

    // One data grid: a table's list box and columns, with the current cell. The current row is the row focused last (the list's);
    // the grid keeps the current column, and writes the pair to the signal of the current cell, which the app may write too.
    private sealed partial class DataGridState<T, TKey, TColumnKey> : ListBoxState<T, TKey>
        where TKey : notnull
        where TColumnKey : notnull
    {
        private static readonly EqualityComparer<TKey> RowKeys = EqualityComparer<TKey>.Default;
        private static readonly EqualityComparer<TColumnKey> ColumnKeys = EqualityComparer<TColumnKey>.Default;

        // What the grid asks the field inside an editor before it commits, which holds nothing.
        private static readonly EditorActions.ReadInput ReadInput = new();

        private readonly IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> _columns;
        private readonly RowOrder<T, TColumnKey> _order;
        private readonly DataGridOptions<T, TKey, TColumnKey> _options;

        // The parts the default editors are made of, from the options.
        private readonly DataGridEditors _editors;

        // The columns as a table's, which the grid lays out, and each table's column's own column, by its instance.
        private readonly Computed<IReadOnlyList<TableColumn<T, TColumnKey>>> _tableColumns;
        private readonly Dictionary<TableColumn<T, TColumnKey>, IDataGridColumn<T, TColumnKey>> _dataOf = new(ReferenceEqualityComparer.Instance);
        private readonly TableGrid<T, TKey, TColumnKey> _grid;
        private readonly Signal<DataGridCellKey<TKey, TColumnKey>?> _current;

        // The made cells, by their keys and by their nodes.
        private readonly Dictionary<DataGridCellKey<TKey, TColumnKey>, Element> _cellOf = [];
        private readonly Dictionary<NodeHandle, DataGridCellKey<TKey, TColumnKey>> _cellAt = [];

        // The made rows' nodes that hold their details (DataGridOptions.RowDetails), which keys and presses inside pass by, and the
        // same nodes by the rows' keys.
        private readonly HashSet<NodeHandle> _detailsAt = [];
        private readonly Dictionary<TKey, NodeHandle> _detailsOf = [];

        // The made rows' nodes by their keys, which Tab passes into but for the row it stops at (StopChanged, _tabRow).
        private readonly Dictionary<TKey, NodeHandle> _rowNodeOf = [];

        // The made cells of the columns that edit: the box that holds the content or the editor, the content, the cell's scope, under
        // which an editor is made, and the row's item.
        private readonly Dictionary<DataGridCellKey<TKey, TColumnKey>, EditableCell> _editableOf = [];

        // The key context of an editable cell, read once: each cell made sets it, and reading its text again would make a context
        // for each cell (PR #1937's review, B2).
        private readonly XylemUI.KeyContext _editContext = XylemUI.KeyContext.Parse(PrimitiveKeyBindings.DataGridEditContext);

        // The made element of the current cell, which the current row tells assistive technology as its active descendant; none while
        // the cell is not made.
        private readonly Signal<Element> _active = Signal.Create<Element>(default);

        // The row the list keeps made while it scrolls out of view, the editing row (design §13.1, "編集の途中の行が見えなくなる時").
        private readonly EditKeep _keep;

        // The reason the editing's last commit was refused, while the editing keeps it (design §13.1, "受け付けられない値の見せ方"): set
        // by a refused commit, cleared when the editing ends. Whether the reason's tooltip shows follows it.
        private readonly Signal<string?> _editError = Signal.Create<string?>(null);
        private readonly Signal<bool> _errorShown = Signal.Create(false);

        // The key of the row Tab stops inside, whose parts Tab does not pass (StopChanged), and whether there is one.
        private TKey _tabRow = default!;
        private bool _hasTabRow;

        // The index of the current row before a sort or a filter ordered the rows again, until the list takes them (Reshaping); -1 otherwise.
        private int _reshapeAt = -1;

        // The editing, while a cell is in it: the cell, its column's editing, the editor's scope, and the editor.
        private DataGridEdit? _edit;
        private DataGridCellKey<TKey, TColumnKey> _editAt;
        private ScopeHandle _editScope;
        private NodeHandle _editor;

        // The node the editor stands in, and the least height it had before the editing held it at its height.
        private NodeHandle _editHolder;
        private Length _heldMin;

        // The cell that was current when a press came down on it, which the click then edits (design §13.1, "編集の始め方").
        private DataGridCellKey<TKey, TColumnKey>? _pressedCurrent;

        // The cell of a check box the press came down on, which the click turns.
        private DataGridCellKey<TKey, TColumnKey>? _pressedTurn;

        // Whether the press came down in the editor, which its click reads: a click on an option of a select's list closes the list
        // before the click comes to the row, so the click's target is then in no popup and below no editor. Each press in the rows
        // writes it, and its click, a cancel, or a click with no press (of a key or of assistive technology) clears it.
        private bool _pressInEditor;

        // The current column, and the cell the grid wrote to the signal last, which tells the app's writes from its own.
        private TColumnKey _column = default!;
        private bool _hasColumn;

        // The columns as the grid last showed them, to find where a column that leaves was.
        private IReadOnlyList<TableColumn<T, TColumnKey>> _shownColumns = [];
        private DataGridCellKey<TKey, TColumnKey>? _written;

        // Tells a screen reader that the cell F2 was pressed on is read-only; null where nothing reads.
        private BurstAnnouncer? _readOnly;

        // Tells a screen reader where a column the user moved went; null where nothing reads. The move the grid asked the app for, until
        // the app's list changes: the column, the index it goes to, and its header's text; and the move the announcer tells of.
        private BurstAnnouncer? _columnMoved;
        private (TColumnKey Column, int To, string Name)? _moveAsked;
        private (string Name, int Place, int Count) _moveTold;

        public DataGridState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            DataGridOptions<T, TKey, TColumnKey> options
        )
            : this(
                items,
                key,
                columns,
                selection,
                options,
                RowOrder<T, TColumnKey>.Of(items, columns, options, new OrderedItems<T, TKey>.Maker(key).Make)
            ) { }

        // A grid of a list signal's rows, which ShownRows keeps in the order that sorts them.
        public DataGridState(
            ListSignal<T, TKey> shown,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            DataGridOptions<T, TKey, TColumnKey> options,
            RowOrder<T, TColumnKey> order
        )
            : this(shown, key, columns, selection, options, new EditKeep(options.Virtual?.KeptIndex), order) { }

        private DataGridState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            DataGridOptions<T, TKey, TColumnKey> options,
            RowOrder<T, TColumnKey> order
        )
            : this(order.Rows, key, columns, selection, options, new EditKeep(options.Virtual?.KeptIndex), order) { }

        private DataGridState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            DataGridOptions<T, TKey, TColumnKey> options,
            EditKeep keep,
            RowOrder<T, TColumnKey> order
        )
            : base(items, key, selection, NoLook, ListOptions(options, keep))
        {
            _order = order;
            order.Reshaping = Reshaping;
            _columns = columns;
            _options = options;
            _editors = new DataGridEditors(
                options.TextEditor,
                options.NumberEditor,
                options.DecimalEditor,
                options.DateEditor,
                options.DateTimeEditor
            );
            _keep = keep;
            _keep.Editing = EditingIndex;
            _tableColumns = Computed.Create(TableColumns);
            _grid = new TableGrid<T, TKey, TColumnKey>(_tableColumns, TableOptionsOf(options))
            {
                Sorts = SortBy,
                ClearsSort = ClearSortBy,
                SortOf = _order.DirectionOf,
                FilterButton = MakeFilterButton,
                FilteredOf = _order.FiltersBy,
                OpensFilter = OpenFilter,
                ClearsFilter = ClearFilterBy,
                ClearsFilters = ClearFilters,
                HeaderMade = FilterFlyout,
                CanMove = options.MoveColumnRequested is null ? null : CanMoveColumn,
                Moves = options.MoveColumnRequested is null ? null : MoveColumn,
                HeaderKeyContext = PrimitiveKeyBindings.DataGridContext,
                CellRole = SemanticsRole.GridCell,
                MarksLast = options.Cell is not null,
            };
            _current = options.CurrentCell ?? Signal.Create<DataGridCellKey<TKey, TColumnKey>?>(null);
            FindCopyParts();
        }

        // Whether the user can move a column: a data grid's column's CanMove; a table's column moves.
        private bool CanMoveColumn(TColumnKey columnKey)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _grid.ColumnList;
            int index = _grid.IndexOfColumn(columnKey, list);
            return index >= 0 && (!_dataOf.TryGetValue(list[index], out IDataGridColumn<T, TColumnKey>? data) || data.CanMove);
        }

        // Asks the app to move a column, once the editing cell commits (design §13.1, "列の順", derived from "並べ替えと編集"); a value
        // the column refuses keeps the editing, and no move is asked for.
        private bool MoveColumn(TColumnKey columnKey, int index)
        {
            if (!End(commit: true))
            {
                return false;
            }

            _moveAsked = _columnMoved is not null && _grid.HeaderTextOf(columnKey) is { } name ? (columnKey, index, name) : null;
            _options.MoveColumnRequested!(columnKey, index);
            return true;
        }

        // Announces a move the user asked for once the app's list has it (design §13.1, "列の順"): the first change of the list after the
        // request tells whether the app moved the column there, and a change the app makes of its own is not announced.
        private void TellMove(IReadOnlyList<TableColumn<T, TColumnKey>> before, IReadOnlyList<TableColumn<T, TColumnKey>> now)
        {
            if (_moveAsked is not { } asked)
            {
                return;
            }

            _moveAsked = null;
            int from = _grid.IndexOfColumn(asked.Column, before);
            if (from != asked.To && IsMove(before, now, from, asked.To))
            {
                _moveTold = (asked.Name, asked.To + 1, now.Count);
                _columnMoved!.Changed();
            }
        }

        // Whether the columns differ only by the one at an index before, which stands at another index now.
        private static bool IsMove(IReadOnlyList<TableColumn<T, TColumnKey>> before, IReadOnlyList<TableColumn<T, TColumnKey>> now, int from, int to)
        {
            if (from < 0 || to >= now.Count || before.Count != now.Count || !ColumnKeys.Equals(before[from].Key, now[to].Key))
            {
                return false;
            }

            for (int i = 0; i < before.Count - 1; i++)
            {
                if (!ColumnKeys.Equals(before[i < from ? i : i + 1].Key, now[i < to ? i : i + 1].Key))
                {
                    return false;
                }
            }

            return true;
        }

        public Element BuildGrid()
        {
            Element root = DataGridDefaults.CheckCell.Provide(_options.CheckCell, () => _grid.Build(this, BuildRows, GridInfo, ItemCount));
            BuildFilter(root);
            _ = Effect.Create(ColumnsChanged);
            _ = Effect.Create(Asked);
            _readOnly = BurstAnnouncer.Use(Tree, AnnouncePriority.Normal, static strings => strings.ReadOnlyCellMessage);
            _columnMoved = BurstAnnouncer.Use(Tree, AnnouncePriority.Normal, strings =>
                strings.ColumnMovedMessage(_moveTold.Name, _moveTold.Place, _moveTold.Count)
            );
            return root;
        }

        // The box of the rows, which takes the moves along a row, and a press that makes a cell current before the row takes it.
        private Element BuildRows() =>
            Build()
                .OnActionsOf<DataGridAction>(Act)
                .OnActionsOf<TextAction>(Copy, CanCopy)
                .OnAction<ListActions.SelectFocused>(SpaceTurns, EventPhase.Capture)
                .On(PointerEventKind.Down, EventPhase.Capture, CellDown)
                .On(PointerEventKind.Cancel, EventPhase.Capture, PressCancelled)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusLeft);

        // The rows' keys add the grid's own to the list's.
        protected override string KeyContext => base.KeyContext + " " + PrimitiveKeyBindings.DataGridContext;

        // The grid's role, and how many rows and columns it has.
        private AccessibilityInfo GridInfo(int rows, int count)
        {
            SemanticsStates states = Mode is SelectionMode.Multiple or SelectionMode.Extended
                ? SemanticsStates.Multiselectable
                : SemanticsStates.None;
            return new AccessibilityInfo
            {
                Role = SemanticsRole.Grid,
                States = states,
                Table = new SemanticsTable { RowCount = rows, ColumnCount = count },
            };
        }

        private int ItemCount() => Items.Get().Count;

        protected override Element MakeBox() => TableGrid<T, TKey, TColumnKey>.MakeBox();

        // The box of the rows is a row group under the grid's root, as a table's (row AX9).
        protected override AccessibilityInfo ListInfo() => Roles.RowGroup;

        protected override AccessibilityInfo RowInfo(TKey k, bool selected)
        {
            AccessibilityInfo info =
                Mode == SelectionMode.None ? Roles.Row
                : selected ? SelectedRowInfo
                : SelectableRowInfo;
            return _grid.NamedInfo(k, info);
        }

        // A row of the table's, whose cells are the grid's, and whose active descendant is the current cell while it is the current
        // row: the focus is on the row, and assistive technology reads the cell it moves to (AccessKit's focus is the focused node's
        // active descendant).
        protected override Element MakeLook(IReadOnlySignal<T> item, TKey k, IReadOnlySignal<bool> isSelected)
        {
            Element made = _options.RowDetails is { } details
                ? _grid.MakeRow(k, item, isSelected, column => MakeCell(column, item, k), look => MakeDetails(details, look, k))
                : _grid.MakeRow(k, item, isSelected, column => MakeCell(column, item, k));
            NodeHandle node = made.Node;
            _rowNodeOf[k] = node;
            Tree.SetTabSkipsInside(node, !(TryStop(out TKey stop) && RowKeys.Equals(stop, k)));
            Scope.OnCleanup(() =>
            {
                if (_rowNodeOf.TryGetValue(k, out NodeHandle kept) && kept == node)
                {
                    _ = _rowNodeOf.Remove(k);
                }
            });
            return made.ActiveDescendant(Computed.Create(() => _current.Get() is { } cell && RowKeys.Equals(cell.Row, k) ? _active.Get() : default));
        }

        // The node that holds a row's details below its cells (design §13.1, "行の詳細"): the details DataGridOptions.RowDetails makes
        // while the row shows them, made again each time they show, and nothing while it does not. Assistive technology reads the
        // node as a group named "Details" after the cells, and nothing while it is empty. Frozen details stay at the start of the
        // view while the rows scroll across, as wide as the view.
        private Element MakeDetails(Func<TableRowLook<T>, Element> details, TableRowLook<T> look, TKey k)
        {
            DataGridRowDetailsVisibility visibility = _options.RowDetailsVisibility;
            IReadOnlySignal<IReadOnlySet<TKey>>? open = _options.OpenRowDetails;
            Computed<bool> shown = Computed.Create(() =>
                visibility == DataGridRowDetailsVisibility.Visible
                || (visibility == DataGridRowDetailsVisibility.WhenSelected && look.IsSelected.Get())
                || (open is not null && open.Get().Contains(k))
            );
            Element holder = Elements.Column(Elements.Show(shown, () => details(look)));
            NodeHandle node = holder.Node;
            _ = Effect.Create(() =>
                Tree.SetPartAccessibility(
                    node,
                    shown.Get() ? new AccessibilityInfo { Role = SemanticsRole.Group, Name = _grid.Strings.Get().RowDetailsLabel } : NoInfo
                )
            );
            if (_options.RowDetailsFrozen)
            {
                _ = Effect.Create(() =>
                {
                    Tree.SetTransform(node, Matrix3x2.CreateTranslation(List.Scroll.Offset.Get().X, 0));
                    Tree.SetStyle(node, Tree.WrittenStyleOf(node) with { Width = Length.Px(List.Scroll.Viewport.Get().Width) });
                });
            }

            _ = _detailsAt.Add(node);
            _detailsOf[k] = node;
            Scope.OnCleanup(() =>
            {
                _ = _detailsAt.Remove(node);
                if (_detailsOf.TryGetValue(k, out NodeHandle kept) && kept == node)
                {
                    _ = _detailsOf.Remove(k);
                }
            });
            return holder;
        }

        // Tab stops inside the row it stops at alone, at the parts of the current cell and of the row's details, then leaves the grid
        // (design §13.1, "行の詳細", derived from the owner's answer on Issue #1822's comment 8088157657); it passes the parts of the
        // other rows and cells. A press still focuses any part, whose row the list then stops at.
        protected override void StopChanged()
        {
            if (_hasTabRow && _rowNodeOf.TryGetValue(_tabRow, out NodeHandle old) && Tree.Nodes.IsAlive(old))
            {
                Tree.SetTabSkipsInside(old, true);
            }

            _hasTabRow = TryStop(out _tabRow);
            if (_hasTabRow && _rowNodeOf.TryGetValue(_tabRow, out NodeHandle row) && Tree.Nodes.IsAlive(row))
            {
                Tree.SetTabSkipsInside(row, false);
            }

            ShowCellStops();
        }

        // In the row Tab stops at, Tab passes the parts of the cells but the current one.
        private void ShowCellStops()
        {
            if (!_hasTabRow)
            {
                return;
            }

            IReadOnlyList<TableColumn<T, TColumnKey>> list = _grid.ColumnList;
            for (int i = 0; i < list.Count; i++)
            {
                var at = new DataGridCellKey<TKey, TColumnKey>(_tabRow, list[i].Key);
                if (_cellOf.TryGetValue(at, out Element cell) && Tree.Nodes.IsAlive(cell.Node))
                {
                    Tree.SetTabSkipsInside(cell.Node, !(_written is { } current && current.Equals(at)));
                }
            }
        }

        // Whether a place in the window is at or below the top of a row's details.
        private bool InDetailsBand(TKey row, Vector2 position) =>
            _detailsOf.TryGetValue(row, out NodeHandle node) && Tree.WindowBoxOf(node) is { } box && box.Height > 0 && position.Y >= box.Y;

        // Whether a node is in a row's details, or in a popup of a part of them.
        private bool InDetails(NodeHandle node)
        {
            for (; !node.IsNone && Tree.Nodes.IsAlive(node); node = Tree.KeyParent(node))
            {
                if (_detailsAt.Contains(node))
                {
                    return true;
                }
            }

            return false;
        }

        // A cell of a row: the column's content in the options' look, a grid's cell for assistive technology, kept by its key while
        // it is made.
        private Element MakeCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column, IReadOnlySignal<T> item, TKey row)
        {
            TColumnKey columnKey = column.Get().Key;
            var at = new DataGridCellKey<TKey, TColumnKey>(row, columnKey);
            Element content = _grid.MadeCell(column, item);
            bool editable = _dataOf.TryGetValue(column.Get(), out IDataGridColumn<T, TColumnKey>? data) && data.IsEditable;

            // An editor takes the content's place in its parent: the look's cell, or with no look a box that holds the content, since
            // the content is then the cell itself. The cell's keys end the editing.
            Element inner = editable && _options.Cell is null ? Elements.Column(content) : content;
            Element cell = _options.Cell is { } look ? LookCell(look, inner, at) : inner;
            if (editable)
            {
                Tree.SetPartKeyContext(cell.Node, _editContext);
                _editableOf[at] = new EditableCell(content.Node, Scope.Current, item, data!);
            }

            _ = _grid.MarkCell(cell, columnKey);

            // In the row Tab stops at, Tab stops at the parts of the current cell alone (ShowCellStops).
            NodeHandle node = cell.Node;
            if (_hasTabRow && RowKeys.Equals(_tabRow, row))
            {
                Tree.SetTabSkipsInside(node, !(_written is { } current && current.Equals(at)));
            }

            _cellOf[at] = cell;
            _cellAt[node] = at;
            ShowActive();
            Scope.OnCleanup(() =>
            {
                if (_cellOf.TryGetValue(at, out Element kept) && kept.Node == node)
                {
                    _ = _cellOf.Remove(at);
                    _ = _editableOf.Remove(at);
                }

                _ = _cellAt.Remove(node);
                if (_edit is not null && _editAt.Equals(at))
                {
                    // The row went (its item left the items): its editing goes with its scope, which held the editor's.
                    (_edit, _editScope, _editor, _editHolder) = (null, default, default, default);
                    _errorShown.Set(false);
                    _editError.Set(null);
                }

                ShowActive();
            });
            return cell;
        }

        private Element LookCell(Func<DataGridCellLook, Element> look, Element content, DataGridCellKey<TKey, TColumnKey> at)
        {
            Computed<bool> isCurrent = Computed.Create(() => _current.Get() is { } cell && cell.Equals(at));
            Element cell = look(new DataGridCellLook(content, _grid.IsLast(at.Column), _grid.MeetsEnd, isCurrent));
            ErrorNode.Verify(Tree, cell, "The cell a data grid's look makes must be a node of the same tree with no parent.");
            return cell;
        }

        // The focus came to another row, or the current row's item went: the current cell follows, at the current column, or at the
        // first column before any.
        protected override void CurrentRowChanged() => Write();

        // A sort or a filter orders the rows again (the owner's decision on Issue #1822's comment 8287837275, for both): the list
        // keeps its scroll position, and the current cell stays at its row's index and its column, on the row that comes there, the
        // last row when there are fewer; a focus in a row goes with it (VirtualListState.KeepPlace). The selection stays with its
        // rows, by their keys; a row the filter hides leaves it.
        private void Reshaping()
        {
            _reshapeAt = TryCurrentRow(out TKey k) && TryIndexOf(k, out int at) ? at : -1;
            KeepPlace();
        }

        // The list took the rows in their new order: the current row is the one at the index the current row had.
        protected override void TookItems()
        {
            int at = _reshapeAt;
            _reshapeAt = -1;
            if (at >= 0 && ItemCountRead > 0)
            {
                SetCurrent(KeyAt(Math.Min(at, ItemCountRead - 1)));
            }
        }

        // Control with Home and End, the list's moves to the first and the last row, take the current column to the first and the
        // last (PrimitiveKeyBindings.AddDataGrid); the list then moves the row. A move to another row brings the current column into
        // view across, as WCT's grid does (DataGrid.cs lines 4489 to 4516); a press does not.
        protected override bool TakeAction(TKey k, ListAction action)
        {
            if (action.Step is ListStep.First or ListStep.Last && _grid.ColumnList is { Count: > 0 } list)
            {
                int index = action.Step == ListStep.First ? 0 : list.Count - 1;
                (_column, _hasColumn) = (list[index].Key, true);
                Write();
                _grid.RevealColumn(index);
            }
            else if (action.Step is ListStep.Previous or ListStep.Next or ListStep.PageUp or ListStep.PageDown && _hasColumn)
            {
                int index = _grid.IndexOfColumn(_column, _grid.ColumnList);
                if (index >= 0)
                {
                    _grid.RevealColumn(index);
                }
            }

            return false;
        }

        // The moves along the current row: to the column before and after, stopping at the ends, and to the first and the last.
        private void Act(in ActionEvent<DataGridAction> e)
        {
            if (InDetails(e.TargetNode))
            {
                e.Propagate();
                return;
            }

            // A key that ends the editing from inside a popup of the editor (a select's list, a date picker's calendar) is the popup's
            // first: Esc closes the popup alone, as the window's popup::Dismiss after this row does, and the editing goes on. The popup
            // that holds the grid (a dialog, a flyout) is not one: its keys are the editing's.
            if (
                e.Action.Step is DataGridStep.CommitDown or DataGridStep.CommitNext or DataGridStep.CommitPrevious or DataGridStep.Cancel
                && InEditorsPopup(e.TargetNode)
            )
            {
                e.Propagate();
                return;
            }

            switch (e.Action.Step)
            {
                case DataGridStep.Edit:
                    if (_edit is not null || _written is not { } currentCell || !Begin(currentCell, atEnd: true))
                    {
                        if (_edit is null && _written is { } shown && IsReadOnly(shown))
                        {
                            _readOnly?.Changed();
                        }

                        e.Propagate();
                    }

                    return;
                case DataGridStep.CommitDown:
                    CommitDown();
                    return;
                case DataGridStep.CommitNext or DataGridStep.CommitPrevious:
                    CommitAcross(e.Action.Step == DataGridStep.CommitPrevious);
                    return;
                case DataGridStep.Cancel:
                    _ = End(commit: false);
                    return;
                case DataGridStep.Sort
                or DataGridStep.ClearSort
                or DataGridStep.OpenFilter
                or DataGridStep.ClearFilter
                or DataGridStep.ClearAllFilters
                or DataGridStep.MoveColumnPrevious
                or DataGridStep.MoveColumnNext
                or DataGridStep.CancelColumnMove:
                    e.Propagate();
                    return;
            }

            IReadOnlyList<TableColumn<T, TColumnKey>> list = _grid.ColumnList;
            if (!TryRowKey(e.TargetNode, out TKey k) || list.Count == 0)
            {
                e.Propagate();
                return;
            }

            int at = _hasColumn ? _grid.IndexOfColumn(_column, list) : -1;
            int to = e.Action.Step switch
            {
                DataGridStep.Previous => Math.Max(at - 1, 0),
                DataGridStep.Next => at < 0 ? 0 : Math.Min(at + 1, list.Count - 1),
                DataGridStep.First => 0,
                _ => list.Count - 1,
            };
            (_column, _hasColumn) = (list[to].Key, true);
            if (!TryCurrentRow(out TKey current) || !RowKeys.Equals(current, k))
            {
                _ = PlaceCurrent(k);
            }

            Write();
            _grid.RevealColumn(to);
        }

        // A press on a cell makes its column the current column before the list moves the row; on the current row it moves the cell
        // at once. A cell that writes no hit region of its own (a box with no handler) is not the press's target, so the cell is found
        // across the pressed row by the pointer's place.
        private void CellDown(in PointerEvent e)
        {
            _pressedCurrent = null;
            _pressInEditor = false;
            if (!CellAt(e.TargetNode, e.Position, out DataGridCellKey<TKey, TColumnKey> at))
            {
                return;
            }

            if (_edit is not null)
            {
                // A press in the editing cell is the editor's; a press on another cell commits first, and a refused value keeps the
                // editing and the press goes nowhere (the owner's decision on Issue #1822's comment 8016568816).
                if (_editAt.Equals(at))
                {
                    return;
                }

                if (!End(commit: true))
                {
                    e.StopPropagation();
                    return;
                }
            }

            if (Nullable.Equals(_written, at))
            {
                _pressedCurrent = at;
            }

            _pressedTurn = _editableOf.TryGetValue(at, out EditableCell turning) && turning.Column.Turns ? at : null;

            (_column, _hasColumn) = (at.Column, true);
            if (TryCurrentRow(out TKey current) && RowKeys.Equals(current, at.Row))
            {
                Write();
            }
        }

        private bool CellAt(NodeHandle target, Vector2 position, out DataGridCellKey<TKey, TColumnKey> at)
        {
            if (InDetails(target))
            {
                at = default;
                return false;
            }

            for (NodeHandle node = target; !node.IsNone && Tree.Nodes.IsAlive(node); node = Tree.Nodes.GetRef(node).Parent)
            {
                if (_cellAt.TryGetValue(node, out at))
                {
                    return true;
                }
            }

            // A press on the row's details, which write no hit region of their own, is on no cell.
            if (TryRowKey(target, out TKey row) && !InDetailsBand(row, position))
            {
                IReadOnlyList<TableColumn<T, TColumnKey>> list = _grid.ColumnList;
                for (int i = 0; i < list.Count; i++)
                {
                    var cell = new DataGridCellKey<TKey, TColumnKey>(row, list[i].Key);
                    if (
                        _cellOf.TryGetValue(cell, out Element made)
                        && Tree.WindowBoxOf(made.Node) is { } box
                        && position.X >= box.X
                        && position.X < box.X + box.Width
                    )
                    {
                        at = cell;
                        return true;
                    }
                }
            }

            at = default;
            return false;
        }

        // A press on a header, or Enter or Space on it, sorts by its column (design §13.1, "並べ替えの順" and "複数の列での並べ替え"):
        // alone, turned when the rows were sorted by it and rising otherwise; with Shift added at the end, or turned where it is
        // (Avalonia's DataGridColumnHeader.cs lines 270 to 302). An editing
        // cell commits first, and a commit the column refuses keeps the order (the owner's decision on Issue #1822's comment
        // 8016203920).
        private void SortBy(TColumnKey columnKey, bool extend)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _grid.ColumnList;
            int at = _grid.IndexOfColumn(columnKey, list);
            if (at < 0 || !_dataOf.TryGetValue(list[at], out IDataGridColumn<T, TColumnKey>? column) || !column.CanSort || !End(commit: true))
            {
                return;
            }

            _order.Toggle(columnKey, extend);
        }

        // The column menu's "並べ替えを解除" (design §13.1, "並べ替えの順"; the owner's decision on Issue #2024's comment 8092679472): an editing cell commits first, as for a sort.
        private bool ClearSortBy(TColumnKey columnKey) => End(commit: true) && _order.Clear(columnKey);

        // A column the current cell is at that leaves the columns (the app hides it, design §13.1, "列を隠す") ends its editing first:
        // the value is committed, and a value the column refuses is dropped (the owner's decision on Issue #1822's comment
        // 8088229631; WCT's DataGridColumns.cs lines 770 to 777). The current cell then goes to the column that came after it, or with
        // none the one before it (the owner's decision on PR #2037's comment 8089186678; WCT's DataGridColumns.cs lines 715 to 760).
        private void ColumnsChanged()
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _tableColumns.Get();
            IReadOnlyList<TableColumn<T, TColumnKey>> before = _shownColumns;
            _shownColumns = list;
            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                if (_edit is not null && _grid.IndexOfColumn(_editAt.Column, list) < 0 && !End(commit: true))
                {
                    _ = End(commit: false);
                }

                if (_hasColumn && _grid.IndexOfColumn(_column, list) < 0)
                {
                    _hasColumn = ColumnBeside(_column, before, list, out _column);
                    Write();
                }

                _order.Drop(key => _grid.IndexOfColumn(key, list) >= 0);
                TellMove(before, list);
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        // The first column after a column that left, in the columns before the change, that is still shown; with none, the last one
        // before it.
        private bool ColumnBeside(
            TColumnKey gone,
            IReadOnlyList<TableColumn<T, TColumnKey>> before,
            IReadOnlyList<TableColumn<T, TColumnKey>> now,
            out TColumnKey beside
        )
        {
            int at = _grid.IndexOfColumn(gone, before);
            for (int i = at + 1; at >= 0 && i < before.Count; i++)
            {
                if (_grid.IndexOfColumn(before[i].Key, now) >= 0)
                {
                    beside = before[i].Key;
                    return true;
                }
            }

            for (int i = at - 1; i >= 0; i--)
            {
                if (_grid.IndexOfColumn(before[i].Key, now) >= 0)
                {
                    beside = before[i].Key;
                    return true;
                }
            }

            beside = default!;
            return false;
        }

        // A cell the app writes becomes the current cell: its row is the current row, taking the focus when the grid holds it, and
        // its column the current column, both scrolled into view. A cell the grid cannot make current is written back.
        private void Asked()
        {
            DataGridCellKey<TKey, TColumnKey>? asked = _current.Get();
            if (Nullable.Equals(asked, _written))
            {
                return;
            }

            if (asked is { } cell && _grid.IndexOfColumn(cell.Column, _grid.ColumnList) is int index and >= 0)
            {
                (TColumnKey before, bool had) = (_column, _hasColumn);
                (_column, _hasColumn) = (cell.Column, true);
                if (PlaceCurrent(cell.Row))
                {
                    _grid.RevealColumn(index);
                }
                else
                {
                    (_column, _hasColumn) = (before, had);
                }
            }

            Write();
        }

        // Writes the current cell, from the current row and the current column (the first column when there is none yet).
        private void Write()
        {
            DataGridCellKey<TKey, TColumnKey>? cell = null;
            if (TryCurrentRow(out TKey row))
            {
                if (!_hasColumn && _grid.ColumnList is { Count: > 0 } list)
                {
                    (_column, _hasColumn) = (list[0].Key, true);
                }

                if (_hasColumn)
                {
                    cell = new DataGridCellKey<TKey, TColumnKey>(row, _column);
                }
            }

            _written = cell;
            if (!Nullable.Equals(_current.Peek(), cell))
            {
                _current.Set(cell);
            }

            ShowActive();
        }

        // The made element of the current cell, for the current row's active descendant. The current cell alone is kept when its
        // column scrolls out of the range (design §3.4, "2 軸の仮想化の残り"): its editing, and the row's active descendant that
        // assistive technology reads, stay with it. One mark on the current cell, and none on the others, so that a cell costs no
        // binding of its own.
        private void ShowActive()
        {
            Element active = _written is { } cell && _cellOf.TryGetValue(cell, out Element made) ? made : default;
            NodeHandle before = _active.Peek().Node;
            if (active.Node != before)
            {
                if (Tree.Nodes.IsAlive(before))
                {
                    Tree.SetKeepAlive(before, false);
                }

                if (!active.Node.IsNone)
                {
                    Tree.SetKeepAlive(active.Node, true);
                }

                _active.Set(active);
                ShowCellStops();
            }
        }

        // The columns as a table's, and each one's own column by the table's column, rebuilt when the columns change.
        private IReadOnlyList<TableColumn<T, TColumnKey>> TableColumns()
        {
            IReadOnlyList<IDataGridColumn<T, TColumnKey>> list = _columns.Get();
            var tables = new TableColumn<T, TColumnKey>[list.Count];
            _dataOf.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                IDataGridColumn<T, TColumnKey> column = list[i] ?? throw new InvalidOperationException("A data grid's column is null.");
                tables[i] = column.Table;
                _dataOf[tables[i]] = column;
            }

            return tables;
        }

        // The index of the editing row, which the list keeps made out of view; -1 while no cell is in editing.
        private int EditingIndex() => _edit is not null && TryIndexOf(_editAt.Row, out int index) ? index : -1;

        // The list's keys pass by the editor to its own keys and its text input; the grid's moves along the row pass by it too.
        // The keys of the parts in a row's details are theirs too.
        protected override bool PassesKeys(NodeHandle target) => (_edit is not null && Within(target, _editor)) || InDetails(target);

        // A press in the editor is the editor's: the list neither selects nor moves the focus.
        protected override bool PressPart(TKey k, in PointerEvent e) => _pressInEditor = _edit is not null && Within(e.TargetNode, _editor);

        // A click on the cell that was current when the press came down edits it (design §13.1, "編集の始め方"; WCT's DataGrid.cs lines
        // 8645 to 8649), with its text all selected; the click then selects nothing more.
        // A click of a key or of assistive technology (a click count of 0) follows no press, so it reads neither.
        protected override bool ClickPart(TKey k, in PointerEvent e)
        {
            bool pointer = e.ClickCount > 0;
            bool inEditor = pointer && _pressInEditor;
            DataGridCellKey<TKey, TColumnKey>? pressedCurrent = pointer ? _pressedCurrent : null;
            DataGridCellKey<TKey, TColumnKey>? pressedTurn = pointer ? _pressedTurn : null;
            (_pressInEditor, _pressedCurrent, _pressedTurn) = (false, null, null);
            if (_edit is not null)
            {
                return inEditor || Within(e.TargetNode, _editor);
            }

            // One press on a check box's cell turns it, current or not, and the row is selected as by any press (the owner's answer,
            // Issue #1822's comment 8087930676).
            if (pressedTurn is { } turn && RowKeys.Equals(turn.Row, k))
            {
                _ = TurnAt(turn);
                return false;
            }

            return pressedCurrent is { } pressed && RowKeys.Equals(pressed.Row, k) && Begin(pressed, atEnd: false);
        }

        // The reason's tooltip, under the editing's scope (design §13.1, "編集の公開の形"): near the editor, while a refused commit's
        // reason stands, in the frame the theme gives tooltips; the editor is described by its text while it shows, as WCT's cell shows
        // its error near it. The tooltip does not take the focus, and stays until the value is taken or the editing ends.
        private void ShowsReason(Element editor, ScopeHandle scope, Func<Element, Element>? frame)
        {
            UiTree? previousTree = UiTree.Current;
            UiTree.Current = Tree;
            try
            {
                _ = Scope.Run(scope, () =>
                    editor.Popup(
                        _errorShown,
                        () =>
                        {
                            Element text = Elements.Text(() => _editError.Get() ?? string.Empty);
                            NodeHandle described = editor.Node;
                            Tree.AddAccessibilityRelation(described, AccessibilityRelation.DescribedBy, text.Node);
                            Scope.OnCleanup(() =>
                            {
                                if (Tree.Nodes.IsAlive(described))
                                {
                                    Tree.RemoveAccessibilityRelation(described, AccessibilityRelation.DescribedBy, text.Node);
                                }
                            });
                            return frame?.Invoke(text) ?? text;
                        },
                        ReasonOptions
                    )
                );
            }
            finally
            {
                UiTree.Current = previousTree;
            }
        }

        // The frame of a refused value the theme gives (design §13.1, "受け付けられない値の見せ方"), made for the editing cell alone
        // under the editing's scope, over the cell's other children (WCT's InvalidVisualElement after the focus visual, DataGrid.xaml
        // lines 484 to 499): the scope's end takes it out, so that a cell that is not edited holds no node for it.
        private void FramesError(DataGridCellKey<TKey, TColumnKey> at, ScopeHandle scope)
        {
            if (_options.ErrorFrame is not { } frame || !_cellOf.TryGetValue(at, out Element cell))
            {
                return;
            }

            UiTree? previousTree = UiTree.Current;
            Computation? running = ReactiveRuntime.Current;
            UiTree.Current = Tree;
            ReactiveRuntime.Current = null;
            try
            {
                _ = Scope.Run(scope, () =>
                {
                    Element made = frame(_errorShown);
                    ErrorNode.Verify(Tree, made, "The error frame of a data grid must be a node of the same tree with no parent.");
                    Tree.AppendChild(cell.Node, made.Node);
                });
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiTree.Current = previousTree;
            }
        }

        // Whether the node is in a popup the editor opened: one that is open, and not the popup that holds the editor itself.
        private bool InEditorsPopup(NodeHandle node) =>
            _edit is not null
            && Tree.WindowOfPart(BoxNode).Popups.PopupContaining(node) is { } popup
            && popup != Tree.WindowOfPart(BoxNode).Popups.PopupContaining(_editor);

        // A press that is cancelled (the capture lost) clicks nothing.
        private void PressCancelled(in PointerEvent e) => (_pressInEditor, _pressedCurrent, _pressedTurn) = (false, null, null);

        // Space on the current cell of a check box turns it, in place of selecting the row: the capture stops it before the list
        // selects. With Shift or Ctrl, and on a row the column's CanEdit refuses, it selects as in a list (WCT's
        // DataGridCheckBoxColumn.cs lines 316 to 327, which turns the current cell's CheckBox on Space).
        private void SpaceTurns(in ActionEvent<ListActions.SelectFocused> e)
        {
            if (_edit is null && !e.Action.Extend && !e.Action.Keep && _written is { } at && !InDetails(e.TargetNode) && TurnAt(at))
            {
                e.StopPropagation();
            }
        }

        // Turns a cell of a check box and commits it; false when the cell is no check box's that edits, or its row is refused.
        private bool TurnAt(DataGridCellKey<TKey, TColumnKey> at)
        {
            if (!_editableOf.TryGetValue(at, out EditableCell cell) || !cell.Column.Turns)
            {
                return false;
            }

            // A row the column refuses is read-only: its press and Space do no more than on a column with no commit.
            T item = cell.Item.Get();
            if (!cell.Column.Edits(item))
            {
                return false;
            }

            cell.Column.Turn(item);
            _order.Written();
            return true;
        }

        // Starts editing a cell of an editable column that is made: its column's editor, made under the cell's scope so that it reads
        // the cell's contexts, takes the content's place in its parent, and the focus. False when the cell cannot edit.
        private bool Begin(DataGridCellKey<TKey, TColumnKey> at, bool atEnd)
        {
            // A check box's cell has no editor: a press or Space turns it (TurnAt).
            if (_edit is not null || !_editableOf.TryGetValue(at, out EditableCell cell) || cell.Column.Turns || !cell.Column.Edits(cell.Item.Get()))
            {
                return false;
            }

            DataGridEdit? edit = null;
            ScopeHandle made = default;
            Func<Element, Element>? frame = null;
            UiTree? previousTree = UiTree.Current;
            Computation? running = ReactiveRuntime.Current;
            UiTree.Current = Tree;
            ReactiveRuntime.Current = null;
            try
            {
                T item = cell.Item.Get();
                _ = Scope.Run(cell.Scope, () =>
                    made = Scope.Create(
                        () =>
                        {
                            frame = TooltipFrame.Use();
                            edit = cell.Column.Edit(item, atEnd, CommitDown, CancelEdit, _editors);
                        },
                        "Data grid editor"
                    )
                );
            }
            finally
            {
                ReactiveRuntime.Current = running;
                UiTree.Current = previousTree;
            }

            Element editor = edit!.Editor;
            ErrorNode.Verify(Tree, editor, "The editor of a data grid's column must be a node of the same tree with no parent.");
            Hold(cell.Content);
            Tree.ReplaceChild(cell.Content, editor.Node);
            (_edit, _editAt, _editScope, _editor) = (edit, at, made, editor.Node);
            ShowsReason(editor, made, frame);
            FramesError(at, made);
            if (!Tree.WindowOfPart(BoxNode).Focus.Focus(editor.Node))
            {
                _ = Tree.WindowOfPart(BoxNode).Focus.FocusFirstIn(editor.Node);
            }

            edit.Focused();
            return true;
        }

        // Ends the editing: a commit the column refuses keeps it, with the reason, and returns false. Otherwise the content takes the
        // editor's place again, and the focus, when the editor held it, goes back to the row.
        private bool End(bool commit)
        {
            if (_edit is not { } edit)
            {
                return true;
            }

            // The field inside the editor reads what was typed first, as it would when the focus left it, so that a number box, a
            // date picker, or a date and time field of the app's own does not lose it on Tab or a press on another cell (design
            // §13.1, "確定の前に読む").
            if (commit && Within(Tree.WindowOfPart(BoxNode).Focus.Focused, _editor))
            {
                _ = Tree.WindowOfPart(BoxNode).Actions.Dispatch(Tree.WindowOfPart(BoxNode).Focus.KeyTarget, ReadInput);
            }

            if (commit && !edit.Commit())
            {
                string? reason = edit.Error.Get();
                _editError.Set(reason);
                _errorShown.Set(reason is not null);
                return false;
            }

            _errorShown.Set(false);
            _editError.Set(null);
            if (commit)
            {
                _order.Written();
            }

            bool had = Within(Tree.WindowOfPart(BoxNode).Focus.Focused, _editor);
            if (_editableOf.TryGetValue(_editAt, out EditableCell cell))
            {
                Tree.ReplaceChild(_editor, cell.Content);
                Release();
            }

            _editHolder = default;

            ScopeHandle scope = _editScope;
            (_edit, _editScope, _editor) = (null, default, default);
            Scope.Dispose(scope);
            if (had && _cellOf.TryGetValue(_editAt, out Element made) && TryRowAt(made.Node, out _, out NodeHandle row))
            {
                _ = Tree.WindowOfPart(BoxNode).Focus.Focus(row);
            }

            return true;
        }

        // The node the content stands in keeps at least the height it was laid out at while the editor stands in it, so that a row
        // does not shrink when an editing begins and no other row moves (the owner's answer, PR #1937's comment 8086111827: a row
        // that is high because its text wraps keeps its height); an editor higher than the row still makes it higher while it stands
        // (the owner's decision, Issue #1822's comment 8066329112). A node not laid out yet is left free.
        private void Hold(NodeHandle content)
        {
            NodeHandle holder = Tree.Nodes.GetRef(content).Parent;
            float height = holder.IsNone ? 0 : Tree.Nodes.GetRef(holder).Layout.Rect.Height;
            if (height <= 0)
            {
                return;
            }

            LayoutStyle style = Tree.WrittenStyleOf(holder);
            (_editHolder, _heldMin) = (holder, style.MinHeight);
            Tree.SetStyle(holder, style with { MinHeight = Length.Px(height) });
        }

        // The editing ended: the node the content stands in takes its own least height again, so that a row whose committed text
        // needs another height takes it.
        private void Release()
        {
            if (_editHolder.IsNone)
            {
                return;
            }

            LayoutStyle style = Tree.WrittenStyleOf(_editHolder);
            Tree.SetStyle(_editHolder, style with { MinHeight = _heldMin });
        }

        private void CancelEdit() => _ = End(commit: false);

        // Enter: commits and moves to the cell below, as the list's Down does from the row (design §13.1, "編集の終わり方").
        private void CommitDown()
        {
            if (_edit is null)
            {
                return;
            }

            DataGridCellKey<TKey, TColumnKey> at = _editAt;
            if (End(commit: true) && _cellOf.TryGetValue(at, out Element made) && TryRowAt(made.Node, out _, out NodeHandle row))
            {
                _ = new Element(Tree, row).Dispatch(new ListActions.SelectNext());
            }
        }

        // Tab: commits and edits the next editable cell along the row, then the next row's first; past the last, the focus leaves the
        // grid (design §13.1, "編集の終わり方"; WCT's DataGrid.cs lines 7664, 7728 to 7730, and 7743 to 7746). Shift with Tab goes back.
        private void CommitAcross(bool backward)
        {
            if (_edit is null)
            {
                return;
            }

            DataGridCellKey<TKey, TColumnKey> from = _editAt;
            if (!End(commit: true))
            {
                return;
            }

            if (NextEditable(from, backward) is not { } to)
            {
                _ = Tree.WindowOfPart(BoxNode).Focus.MoveInTabOrder(backward);
                return;
            }

            (_column, _hasColumn) = (to.Column, true);
            if (!RowKeys.Equals(to.Row, from.Row))
            {
                _ = PlaceCurrent(to.Row);
            }

            Write();
            _grid.RevealColumn(_grid.IndexOfColumn(to.Column, _grid.ColumnList));
            _ = Begin(to, atEnd: false);
        }

        // The next editable cell after a cell, along its row and then the rows after it (before, going back); none past the end.
        private DataGridCellKey<TKey, TColumnKey>? NextEditable(DataGridCellKey<TKey, TColumnKey> from, bool backward)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _grid.ColumnList;
            IReadOnlyList<T> items = Items.Get();
            if (!TryIndexOf(from.Row, out int row))
            {
                return null;
            }

            int step = backward ? -1 : 1;
            int column = _grid.IndexOfColumn(from.Column, list) + step;
            for (; row >= 0 && row < items.Count; row += step, column = backward ? list.Count - 1 : 0)
            {
                for (; column >= 0 && column < list.Count; column += step)
                {
                    if (_dataOf.TryGetValue(list[column], out IDataGridColumn<T, TColumnKey>? data) && !data.Turns && data.Edits(items[row]))
                    {
                        return new DataGridCellKey<TKey, TColumnKey>(KeyAt(row), list[column].Key);
                    }
                }
            }

            return null;
        }

        // Whether no editing can ever start in a cell now: its column has no commit, or the column refuses the row (design §13.1, "読むだけの
        // セル"). A check box's cell is not read-only, though F2 starts no editing there: a press or Space turns it.
        private bool IsReadOnly(DataGridCellKey<TKey, TColumnKey> at)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _grid.ColumnList;
            int column = _grid.IndexOfColumn(at.Column, list);
            return column >= 0
                && TryIndexOf(at.Row, out int row)
                && !(_dataOf.TryGetValue(list[column], out IDataGridColumn<T, TColumnKey>? data) && data.Edits(Items.Get()[row]));
        }

        // The focus leaving the grid commits the editing (the owner's decision on Issue #1822's comment 8066284800; WCT's DataGrid.cs
        // lines 5782 to 5788); a refused value stays in the cell with its reason, and the focus goes on.
        private void FocusLeft(in FocusEvent e)
        {
            if (_edit is not null && !Within(Tree.WindowOfPart(BoxNode).Focus.Focused, BoxNode))
            {
                _ = End(commit: true);
            }
        }

        // Whether a node is a given node or below it, counting a popup as below the node that opened it (its key parent): a popup of
        // an editor, as a select's list or a date picker's calendar, is inside the editing (design §13.1, "編集の公開の形").
        private bool Within(NodeHandle node, NodeHandle root)
        {
            for (; !node.IsNone && Tree.Nodes.IsAlive(node); node = Tree.KeyParent(node))
            {
                if (node == root)
                {
                    return true;
                }
            }

            return false;
        }

        // A made cell of an editable column: its content, which an editor replaces in its parent, the cell's scope, the row's item, and
        // the column.
        private readonly struct EditableCell(NodeHandle content, ScopeHandle scope, IReadOnlySignal<T> item, IDataGridColumn<T, TColumnKey> column)
        {
            public NodeHandle Content { get; } = content;

            public ScopeHandle Scope { get; } = scope;

            public IReadOnlySignal<T> Item { get; } = item;

            public IDataGridColumn<T, TColumnKey> Column { get; } = column;
        }

        // The grid's settings as a list box's: the rows run down, and the box takes the grid's scroll bars.
        private static ListBoxOptions<T, TKey> ListOptions(DataGridOptions<T, TKey, TColumnKey> options, EditKeep keep) =>
            new()
            {
                TextOf = options.TextOf,
                OnInvoke = options.OnInvoke,
                Virtual = (options.Virtual ?? new VirtualOptions()) with { Axis = ScrollAxis.Vertical, KeptIndex = keep.Kept },
                ScrollBars = options.ScrollBars,
            };

        // The settings the grid shares with a table, for the columns; the cells' look is the grid's own (MakeCell).
        private static TableOptions<T, TKey, TColumnKey> TableOptionsOf(DataGridOptions<T, TKey, TColumnKey> options) =>
            new()
            {
                ResizeMode = options.ResizeMode,
                FrozenCount = options.FrozenCount,
                KeyboardStep = options.KeyboardStep,
                ColumnMenu = options.ColumnMenu,
                TextOf = options.TextOf,
                RowName = options.RowName,
                OnInvoke = options.OnInvoke,
                Virtual = options.Virtual,
                ScrollBars = options.ScrollBars,
                Row = options.Row,
                HeaderCell = options.HeaderCell,
                HeaderRow = options.HeaderRow,
            };

        private static Element NoLook(ListRowLook<T> look) => throw new UnreachableException();

        private static readonly AccessibilityInfo NoInfo = new();

        // The reason's tooltip: below the editor, attached to it as it keeps the focus, and not closed by a press outside it.
        private static readonly PopupOptions ReasonOptions = new() { ShowMode = PopupShowMode.Attached, DismissOnOutsidePress = false };

        private static readonly AccessibilityInfo SelectableRowInfo = new() { Role = SemanticsRole.Row, States = SemanticsStates.Selectable };

        private static readonly AccessibilityInfo SelectedRowInfo = new()
        {
            Role = SemanticsRole.Row,
            States = SemanticsStates.Selectable | SemanticsStates.Selected,
        };

        // The row the list keeps made out of view: the editing row, else the app's.
        private sealed class EditKeep(Func<int>? app)
        {
            public Func<int>? Editing { get; set; }

            public int Kept() => Editing?.Invoke() is int index and >= 0 ? index : app?.Invoke() ?? -1;
        }
    }

    // The order the rows show in (design §13.1, "並べ替えの公開の形" and "絞り込みの形"): the items as they are while nothing filters
    // or sorts them, else a view of them. The view keeps the items the filter leaves (the app's FilterRows, or the texts of the cells
    // the columns hide, and the app's RowFilter), and sorts them (the app's SortRows, given the items left, or a stable sort by the
    // sorted columns that the grid has and can sort by). A commit filters and sorts the rows again, so that a row whose value
    // changed goes to its place or leaves. The view is made when the items, the filter, the sorting, the columns, or a commit change
    // it, not in a frame.
    private sealed class RowOrder<T, TColumnKey> : IDisposable
        where TColumnKey : notnull
    {
        private static readonly EqualityComparer<TColumnKey> ColumnKeys = EqualityComparer<TColumnKey>.Default;

        private readonly IReadOnlySignal<IReadOnlyList<T>> _items;
        private readonly IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> _columns;
        private readonly Signal<IReadOnlyList<DataGridSort<TColumnKey>>> _sort;
        private readonly Func<IReadOnlyList<T>, IReadOnlyList<DataGridSort<TColumnKey>>, IReadOnlyList<int>>? _sortRows;
        private readonly Signal<IReadOnlyList<DataGridFilter<TColumnKey>>> _filter;
        private readonly IReadOnlySignal<Func<T, bool>?>? _rowFilter;
        private readonly Func<IReadOnlyList<T>, IReadOnlyList<DataGridFilter<TColumnKey>>, CancellationToken, Task<IReadOnlyList<int>>>? _filterRows;

        private readonly Func<
            IReadOnlyList<T>,
            TColumnKey,
            IReadOnlyList<DataGridFilter<TColumnKey>>,
            CancellationToken,
            Task<IReadOnlyList<string>>
        >? _filterValues;

        // Gives the items in an order as a list that knows their keys (OrderedItems): the items, their version, and the index of the item
        // at each place, null for the items' own order. Null for the rows a list signal takes, which has its own index.
        private readonly Func<IReadOnlyList<T>, ulong, int[]?, IReadOnlyList<T>>? _make;

        private readonly IReadOnlySignal<LocaleData> _locale;
        private readonly IReadOnlySignal<bool>? _use24;
        private readonly Signal<int> _commits = Signal.Create(0);

        // The kinds of the cell texts of each column a filter or a value list read (Kinds), for the items they were made of.
        private readonly Dictionary<TColumnKey, Kinds> _kinds = new(ColumnKeys);

        // The answers of the app's FilterRows and FilterValues, which may come later (the owner's decision on Issue #1822's comment
        // 8302238371), and a signal an answer of the rows that came later moves, so that Rows reads it.
        private readonly AwaitedAnswer<IReadOnlyList<int>> _rowsAnswer = new();
        private readonly AwaitedAnswer<List<string>> _valuesAnswer = new();
        private readonly Signal<int> _rowsCame = Signal.Create(0);

        // The sort the rows were ordered by last, to tell a change of it from the other changes.
        private IReadOnlyList<DataGridSort<TColumnKey>>? _sorted;

        // The filter the rows were last filtered by, to tell a new one from an items change.
        private IReadOnlyList<DataGridFilter<TColumnKey>>? _filtered;

        // What the ask of the rows under way asked of, the last answer and what it answered, and the rows Rows showed last, which stay
        // while the rows are awaited.
        private (IReadOnlyList<T> Items, ulong Version, IReadOnlyList<DataGridFilter<TColumnKey>> Filter, int Commits)? _rowsAsked;

        private (
            (IReadOnlyList<T> Items, ulong Version, IReadOnlyList<DataGridFilter<TColumnKey>> Filter, int Commits) Ask,
            IReadOnlyList<int> Indexes
        )? _rowsKept;

        private IReadOnlyList<T>? _shown;

        public RowOrder(
            IReadOnlySignal<IReadOnlyList<T>> items,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            Signal<IReadOnlyList<DataGridSort<TColumnKey>>> sort,
            Func<IReadOnlyList<T>, IReadOnlyList<DataGridSort<TColumnKey>>, IReadOnlyList<int>>? sortRows,
            Signal<IReadOnlyList<DataGridFilter<TColumnKey>>> filter,
            IReadOnlySignal<Func<T, bool>?>? rowFilter,
            Func<IReadOnlyList<T>, IReadOnlyList<DataGridFilter<TColumnKey>>, CancellationToken, Task<IReadOnlyList<int>>>? filterRows,
            Func<
                IReadOnlyList<T>,
                TColumnKey,
                IReadOnlyList<DataGridFilter<TColumnKey>>,
                CancellationToken,
                Task<IReadOnlyList<string>>
            >? filterValues,
            Func<IReadOnlyList<T>, ulong, int[]?, IReadOnlyList<T>>? make
        )
        {
            (_items, _columns, _sort, _sortRows) = (items, columns, sort, sortRows);
            (_filter, _rowFilter, _filterRows, _filterValues) = (filter, rowFilter, filterRows, filterValues);
            _make = make;
            _locale = Localization.Data.Use();
            _use24 = Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? given) ? given : null;
            Rows = Computed.Create(Order);
        }

        public IReadOnlySignal<IReadOnlyList<T>> Rows { get; }

        // Whether the rows were in a view of their own, filtered or sorted, when Rows last read them.
        public bool Shapes { get; private set; }

        // Whether the filter hid an item when Rows last read them, and how many items there were.
        public bool Filters { get; private set; }

        public int ItemCount { get; private set; }

        public IReadOnlySignal<IReadOnlyList<DataGridFilter<TColumnKey>>> Filter => _filter;

        // Whether the rows wait for the app's FilterRows, as Rows last read them.
        public bool AwaitsRows => _rowsAnswer.Pending;

        // Called when an answer of the app's FilterRows that came later shows.
        public Action? RowsAnswered { get; set; }

        // Called as Rows orders the rows again because the sort or the filter changed, before anything reads the new order: the grid keeps its
        // place (the owner's decision on Issue #1822's comment 8287837275). Another change, the items' or a commit's, does not call it.
        public Action? Reshaping { get; set; }

        public static RowOrder<T, TColumnKey> Of<TKey>(
            IReadOnlySignal<IReadOnlyList<T>> items,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            DataGridOptions<T, TKey, TColumnKey> options,
            Func<IReadOnlyList<T>, ulong, int[]?, IReadOnlyList<T>>? make = null
        )
            where TKey : notnull =>
            new(
                items,
                columns,
                options.Sort ?? Signal.Create<IReadOnlyList<DataGridSort<TColumnKey>>>([]),
                options.SortRows,
                options.Filter ?? Signal.Create<IReadOnlyList<DataGridFilter<TColumnKey>>>([]),
                options.RowFilter,
                options.FilterRows,
                options.FilterValues,
                make
            );

        // The direction the rows are sorted by a column; null while they are not.
        public Computed<SortDirection?> DirectionOf(TColumnKey columnKey) =>
            Computed.Create<SortDirection?>(() =>
            {
                foreach (DataGridSort<TColumnKey> by in _sort.Get())
                {
                    if (ColumnKeys.Equals(by.Column, columnKey))
                    {
                        return by.Direction;
                    }
                }

                return null;
            });

        // Whether the filter hides texts of a column.
        public Computed<bool> FiltersBy(TColumnKey columnKey) => Computed.Create(() => HiddenOf(_filter.Get(), columnKey) is not null);

        // The texts the filter hides of a column; null while it hides none.
        public static IReadOnlySet<string>? HiddenOf(IReadOnlyList<DataGridFilter<TColumnKey>> filter, TColumnKey columnKey)
        {
            foreach (DataGridFilter<TColumnKey> one in filter)
            {
                if (ColumnKeys.Equals(one.Column, columnKey) && one.Hidden.Count > 0)
                {
                    return one.Hidden;
                }
            }

            return null;
        }

        // The sorting and the filter by the columns that left the grid are undone, and the columns that only moved keep theirs (the
        // owner's decision on Issue #1822's comment 8088158030).
        public void Drop(Func<TColumnKey, bool> kept)
        {
            IReadOnlyList<DataGridSort<TColumnKey>> now = _sort.Peek();
            int stays = 0;
            foreach (DataGridSort<TColumnKey> by in now)
            {
                stays += kept(by.Column) ? 1 : 0;
            }

            if (stays != now.Count)
            {
                var list = new List<DataGridSort<TColumnKey>>(stays);
                foreach (DataGridSort<TColumnKey> by in now)
                {
                    if (kept(by.Column))
                    {
                        list.Add(by);
                    }
                }

                _sort.Set(list);
            }

            IReadOnlyList<DataGridFilter<TColumnKey>> filter = _filter.Peek();
            int left = 0;
            foreach (DataGridFilter<TColumnKey> one in filter)
            {
                left += kept(one.Column) ? 1 : 0;
            }

            if (left != filter.Count)
            {
                var list = new List<DataGridFilter<TColumnKey>>(left);
                foreach (DataGridFilter<TColumnKey> one in filter)
                {
                    if (kept(one.Column))
                    {
                        list.Add(one);
                    }
                }

                _filter.Set(list);
            }
        }

        // A value was committed: the rows are filtered and sorted again.
        public void Written() => _commits.Set(_commits.Peek() + 1);

        // Stops sorting by a column; false when the rows were not sorted by it.
        public bool Clear(TColumnKey columnKey)
        {
            IReadOnlyList<DataGridSort<TColumnKey>> now = _sort.Peek();
            var list = new List<DataGridSort<TColumnKey>>(now.Count);
            foreach (DataGridSort<TColumnKey> by in now)
            {
                if (!ColumnKeys.Equals(by.Column, columnKey))
                {
                    list.Add(by);
                }
            }

            if (list.Count == now.Count)
            {
                return false;
            }

            _sort.Set(list);
            return true;
        }

        // Hides a column's texts, or none with an empty set; false when the filter already hid those (design §13.1, "絞り込みの形":
        // the grid writes a new list only when the filter changes). A column that hides none leaves the list.
        public bool SetFilter(TColumnKey columnKey, HashSet<string> hidden)
        {
            IReadOnlyList<DataGridFilter<TColumnKey>> now = _filter.Peek();
            var next = new DataGridFilter<TColumnKey>(columnKey, hidden);
            var list = new List<DataGridFilter<TColumnKey>>(now.Count + 1);
            bool found = false;
            bool changed = false;
            foreach (DataGridFilter<TColumnKey> one in now)
            {
                if (!ColumnKeys.Equals(one.Column, columnKey))
                {
                    list.Add(one);
                    continue;
                }

                found = true;
                changed |= !one.Equals(next);
                if (hidden.Count > 0)
                {
                    list.Add(next);
                }
            }

            if (!found)
            {
                if (hidden.Count == 0)
                {
                    return false;
                }

                list.Add(next);
                changed = true;
            }

            if (!changed)
            {
                return false;
            }

            _filter.Set(list);
            return true;
        }

        // Stops filtering by a column; false when the rows were not filtered by it.
        public bool ClearFilter(TColumnKey columnKey) =>
            HiddenOf(_filter.Peek(), columnKey) is not null && SetFilter(columnKey, new HashSet<string>(StringComparer.Ordinal));

        // Stops filtering by every column; false when no column filtered the rows.
        public bool ClearFilters()
        {
            IReadOnlyList<DataGridFilter<TColumnKey>> now = _filter.Peek();
            bool any = false;
            foreach (DataGridFilter<TColumnKey> one in now)
            {
                any |= one.Hidden.Count > 0;
            }

            if (now.Count > 0)
            {
                _filter.Set([]);
            }

            return any;
        }

        // The texts the list of a column's filter offers (design §13.1, "絞り込みの形"): those of the cells of the items the other
        // columns' filter and the app's condition leave, once each, in the order the column sorts, the empty text last; or the
        // app's FilterValues, in its order, the empty text last. An answer of the app's is awaited (AwaitedAnswer).
        // Returns false while the app's answer is awaited: it comes to later on the UI thread, an empty list if it fails.
        public bool Values(IDataGridColumn<T, TColumnKey> column, Action<List<string>> later, out List<string> values)
        {
            IReadOnlyList<T> items = PeekOf(_items);
            IReadOnlyList<DataGridFilter<TColumnKey>> filter = _filter.Peek();
            var others = new List<DataGridFilter<TColumnKey>>(filter.Count);
            foreach (DataGridFilter<TColumnKey> one in filter)
            {
                if (!ColumnKeys.Equals(one.Column, column.Key))
                {
                    others.Add(one);
                }
            }

            Func<CancellationToken, Task<List<string>>> ask;
            if (_filterValues is { } make)
            {
                ask = async token => Listed(await make(items, column.Key, others, token).ConfigureAwait(true));
            }
            else if (_filterRows is { } filterRows && FilteredColumns(others).Count > 0)
            {
                ask = async token => OwnValues(column, items, others, await filterRows(items, others, token).ConfigureAwait(true));
            }
            else
            {
                values = OwnValues(column, items, others, null);
                return true;
            }

            return _valuesAnswer.Ask(ask, later, _ => later([]), out values);
        }

        // Whether the list waits for the app's answer.
        public bool AwaitsValues => _valuesAnswer.Pending;

        // Drops the answer of the list that is awaited, as the list closes.
        public void CancelValues() => _valuesAnswer.Cancel();

        // Cancels what is awaited, as the grid goes.
        public void Dispose()
        {
            _rowsAnswer.Dispose();
            _valuesAnswer.Dispose();
        }

        // The texts of the app's FilterValues, once each, the empty text last.
        private static List<string> Listed(IReadOnlyList<string> texts)
        {
            bool blank = false;
            var values = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string text in texts)
            {
                if (text.Length == 0)
                {
                    blank = true;
                }
                else if (seen.Add(text))
                {
                    values.Add(text);
                }
            }

            if (blank)
            {
                values.Add(string.Empty);
            }

            return values;
        }

        // The texts of the cells of the items the other columns' filter (or the app's FilterRows, given) and the app's condition
        // leave, the kinds they hold in the column's order, the empty text last.
        private List<string> OwnValues(
            IDataGridColumn<T, TColumnKey> column,
            IReadOnlyList<T> items,
            IReadOnlyList<DataGridFilter<TColumnKey>> others,
            IReadOnlyList<int>? given
        )
        {
            int[] left = KeptAt(items, others, _rowFilter is { } rowFilter ? PeekOf(rowFilter) : null, given, out bool hid);
            Kinds kinds = KindsOf(column, items);
            bool[]? seen = null;
            if (hid)
            {
                seen = new bool[kinds.Texts.Length];
                foreach (int item in left)
                {
                    seen[kinds.Of[item]] = true;
                }
            }

            int[] ranked = kinds.Ranked();
            var values = new List<string>(ranked.Length + 1);
            foreach (int kind in ranked)
            {
                if (seen is null || seen[kind])
                {
                    values.Add(kinds.Texts[kind]);
                }
            }

            if (kinds.Blank >= 0 && (seen is null || seen[kinds.Blank]))
            {
                values.Add(string.Empty);
            }

            return values;
        }

        public void Toggle(TColumnKey columnKey, bool extend)
        {
            IReadOnlyList<DataGridSort<TColumnKey>> now = _sort.Peek();
            int at = -1;
            for (int i = 0; i < now.Count && at < 0; i++)
            {
                if (ColumnKeys.Equals(now[i].Column, columnKey))
                {
                    at = i;
                }
            }

            DataGridSort<TColumnKey> next =
                at >= 0 ? now[at] with { Direction = Turned(now[at].Direction) } : new(columnKey, SortDirection.Ascending);
            if (!extend)
            {
                _sort.Set([next]);
                return;
            }

            var list = new List<DataGridSort<TColumnKey>>(now);
            if (at >= 0)
            {
                list[at] = next;
            }
            else
            {
                list.Add(next);
            }

            _sort.Set(list);
        }

        private static SortDirection Turned(SortDirection direction) =>
            direction == SortDirection.Ascending ? SortDirection.Descending : SortDirection.Ascending;

        // The columns that can filter and whose texts a filter hides, with those texts.
        private List<(IDataGridColumn<T, TColumnKey> Column, IReadOnlySet<string> Hidden)> FilteredColumns(
            IReadOnlyList<DataGridFilter<TColumnKey>> filter
        )
        {
            IReadOnlyList<IDataGridColumn<T, TColumnKey>> columns = PeekOf(_columns);
            var by = new List<(IDataGridColumn<T, TColumnKey> Column, IReadOnlySet<string> Hidden)>(filter.Count);
            foreach (DataGridFilter<TColumnKey> one in filter)
            {
                if (one.Hidden.Count == 0)
                {
                    continue;
                }

                foreach (IDataGridColumn<T, TColumnKey> column in columns)
                {
                    if (column.CanFilter && ColumnKeys.Equals(column.Key, one.Column))
                    {
                        by.Add((column, one.Hidden));
                        break;
                    }
                }
            }

            return by;
        }

        // The indexes of the items a filter and a condition leave, in the items' order: the app's FilterRows gave the filter's, or
        // the grid's own filter compares the kind numbers of the cells (Kinds), so that it reads no cell text and looks up no text
        // once the kinds are made.
        private int[] KeptAt(
            IReadOnlyList<T> items,
            IReadOnlyList<DataGridFilter<TColumnKey>> filter,
            Func<T, bool>? condition,
            IReadOnlyList<int>? given,
            out bool hid
        )
        {
            List<(IDataGridColumn<T, TColumnKey> Column, IReadOnlySet<string> Hidden)> by = given is null ? FilteredColumns(filter) : [];
            int[] kept;
            int n;
            if (given is { } indexes)
            {
                kept = new int[indexes.Count];
                for (int i = 0; i < kept.Length; i++)
                {
                    kept[i] = indexes[i];
                }

                n = kept.Length;
            }
            else if (by.Count > 0)
            {
                // For each filtered column, its items' kinds and whether each kind is hidden.
                var hides = new (int[] Of, bool[] Hidden)[by.Count];
                for (int c = 0; c < hides.Length; c++)
                {
                    (IDataGridColumn<T, TColumnKey> column, IReadOnlySet<string> hidden) = by[c];
                    Kinds kinds = KindsOf(column, items);
                    bool[] hiddenKinds = new bool[kinds.Texts.Length];
                    for (int kind = 0; kind < hiddenKinds.Length; kind++)
                    {
                        hiddenKinds[kind] = hidden.Contains(kinds.Texts[kind]);
                    }

                    hides[c] = (kinds.Of, hiddenKinds);
                }

                kept = new int[items.Count];
                n = 0;
                for (int i = 0; i < kept.Length; i++)
                {
                    bool shows = true;
                    foreach ((int[] of, bool[] hiddenKinds) in hides)
                    {
                        if (hiddenKinds[of[i]])
                        {
                            shows = false;
                            break;
                        }
                    }

                    if (shows)
                    {
                        kept[n++] = i;
                    }
                }
            }
            else
            {
                kept = new int[items.Count];
                for (int i = 0; i < kept.Length; i++)
                {
                    kept[i] = i;
                }

                n = kept.Length;
            }

            if (condition is not null)
            {
                int left = 0;
                for (int i = 0; i < n; i++)
                {
                    if (condition(items[kept[i]]))
                    {
                        kept[left++] = kept[i];
                    }
                }

                n = left;
            }

            if (n != kept.Length)
            {
                Array.Resize(ref kept, n);
            }

            hid = n != items.Count;
            return kept;
        }

        // The version of the items' signal, which a splice of a list signal moves while the list stays the same.
        private ulong ItemsVersion() => _items is ReactiveNode node ? node.Version : 0;

        // The kinds of a column's cell texts for the items, made once and kept until the items, the column, the locale, the hours,
        // or a commit change (design §13.1, "絞り込みの形", 作り手の選択).
        private Kinds KindsOf(IDataGridColumn<T, TColumnKey> column, IReadOnlyList<T> items)
        {
            LocaleData locale = PeekOf(_locale);
            bool use24 = _use24 is { } hours && PeekOf(hours);
            (int commits, ulong version) = (_commits.Peek(), ItemsVersion());
            if (_kinds.TryGetValue(column.Key, out Kinds? made) && made.Holds(items, version, column, locale, use24, commits))
            {
                return made;
            }

            Kinds kinds = new(items, version, column, locale, use24, commits);
            _kinds[column.Key] = kinds;
            return kinds;
        }

        // The kinds of the cell texts of one column (row DG1c, 作り手の選択): a number for each item, the text of each number, and
        // the first item of each, whose value places the kind in the column's order. A filter hides the kinds whose texts it holds
        // and then compares numbers; the value list reads the kinds the items left hold. Made the first time a filter or the list
        // needs the column; an int for each item, and a string for each kind.
        private sealed class Kinds
        {
            private readonly IReadOnlyList<T> _items;
            private readonly ulong _version;
            private readonly IDataGridColumn<T, TColumnKey> _column;
            private readonly LocaleData _locale;
            private readonly bool _use24;
            private readonly int _commits;
            private readonly int[] _firsts;
            private int[]? _ranked;

            public Kinds(IReadOnlyList<T> items, ulong version, IDataGridColumn<T, TColumnKey> column, LocaleData locale, bool use24, int commits)
            {
                (_items, _version, _column, _locale, _use24, _commits) = (items, version, column, locale, use24, commits);
                var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
                var texts = new List<string>();
                var firsts = new List<int>();
                Of = new int[items.Count];
                for (int i = 0; i < Of.Length; i++)
                {
                    string text = column.Text(items[i], locale, use24);
                    if (!numbers.TryGetValue(text, out int kind))
                    {
                        kind = texts.Count;
                        numbers.Add(text, kind);
                        texts.Add(text);
                        firsts.Add(i);
                    }

                    Of[i] = kind;
                }

                Texts = [.. texts];
                _firsts = [.. firsts];
                Blank = numbers.TryGetValue(string.Empty, out int blank) ? blank : -1;
            }

            // The kind of each item, by its index.
            public int[] Of { get; }

            // The text of each kind, by its number.
            public string[] Texts { get; }

            // The kind of the empty text, or -1.
            public int Blank { get; }

            public bool MadeOf(IReadOnlyList<T> items, ulong version) => ReferenceEquals(items, _items) && version == _version;

            public bool Holds(
                IReadOnlyList<T> items,
                ulong version,
                IDataGridColumn<T, TColumnKey> column,
                LocaleData locale,
                bool use24,
                int commits
            ) =>
                MadeOf(items, version)
                && ReferenceEquals(column, _column)
                && ReferenceEquals(locale, _locale)
                && use24 == _use24
                && commits == _commits;

            // The kinds but the empty text's, in the order of their first items' values as the column's sort compares them; equal
            // values by their texts. Sorted the first time the list asks.
            public int[] Ranked()
            {
                if (_ranked is { } ranked)
                {
                    return ranked;
                }

                int count = Blank >= 0 ? Texts.Length - 1 : Texts.Length;
                var kinds = new int[count];
                var firsts = new T[count];
                int at = 0;
                for (int kind = 0; kind < Texts.Length; kind++)
                {
                    if (kind != Blank)
                    {
                        (kinds[at], firsts[at]) = (kind, _items[_firsts[kind]]);
                        at++;
                    }
                }

                // The keys compare by the positions in firsts; the positions sort, and map back to the kinds.
                int[] positions = new int[count];
                for (int i = 0; i < count; i++)
                {
                    positions[i] = i;
                }

                DataGridSortKeys keys = _column.SortKeys(firsts);
                string[] texts = Texts;
                Array.Sort(positions, (x, y) =>
                {
                    int compared = keys.Compare(x, y);
                    return compared != 0 ? compared : string.CompareOrdinal(texts[kinds[x]], texts[kinds[y]]);
                });
                ranked = new int[count];
                for (int i = 0; i < count; i++)
                {
                    ranked[i] = kinds[positions[i]];
                }

                _ranked = ranked;
                return ranked;
            }
        }

        private IReadOnlyList<T> Order()
        {
            IReadOnlyList<T> shown = Reorder();
            _shown = shown;
            return shown;
        }

        private IReadOnlyList<T> Reorder()
        {
            IReadOnlyList<T> items = _items.Get();
            IReadOnlyList<DataGridSort<TColumnKey>> sort = _sort.Get();
            IReadOnlyList<DataGridFilter<TColumnKey>> filter = _filter.Get();
            Func<T, bool>? condition = _rowFilter?.Get();
            int commits = _commits.Get();
            _ = _rowsCame.Get();

            // While the app's FilterRows is awaited, the rows stay as they show, none at first (the owner's decision on Issue
            // #1822's comment 8302238371): the grid keeps its place when the answer shows.
            IReadOnlyList<int>? given = null;
            if (_filterRows is not null && HasHidden(filter))
            {
                _ = _columns.Get();
                if (FilteredColumns(filter).Count > 0 && !RowsOf(items, filter, commits, out given))
                {
                    return _shown ?? [];
                }
            }

            if (given is null)
            {
                _rowsAnswer.Cancel();
                _rowsAsked = null;
            }

            // A sort or a filter that the app or a press writes anew orders the rows again: the grid keeps its place and the current
            // row's index (Reshaping); a change of the items does not.
            if ((_sorted is not null && !ReferenceEquals(sort, _sorted)) || (_filtered is not null && !ReferenceEquals(filter, _filtered)))
            {
                Reshaping?.Invoke();
            }

            (_sorted, _filtered) = (sort, filter);

            // The kinds of other items go, so as not to keep them.
            foreach (Kinds kinds in _kinds.Values)
            {
                if (!kinds.MadeOf(items, ItemsVersion()))
                {
                    _kinds.Clear();
                    break;
                }
            }

            ItemCount = items.Count;
            Shapes = false;
            Filters = false;
            bool filters = condition is not null || HasHidden(filter);
            if (filters)
            {
                // The texts of the types follow the locale and the hours.
                _ = _locale.Get();
                _ = _use24?.Get();
                _ = _columns.Get();
            }

            if (sort.Count == 0 && !filters)
            {
                return InOrder(items, null);
            }

            // The items the filter leaves, null for all of them.
            int[]? kept = null;
            if (filters)
            {
                kept = KeptAt(items, filter, condition, given, out bool hid);
                Filters = hid;
                Shapes = true;
            }

            if (sort.Count == 0)
            {
                return InOrder(items, kept);
            }

            IReadOnlyList<T> left = kept is null ? items : ItemsAt(items, kept);
            if (_sortRows is { } sortRows)
            {
                IReadOnlyList<int> answer = sortRows(left, sort);
                int[] order = new int[answer.Count];
                for (int i = 0; i < order.Length; i++)
                {
                    order[i] = kept is null ? answer[i] : kept[answer[i]];
                }

                Shapes = true;
                return InOrder(items, order);
            }

            IReadOnlyList<IDataGridColumn<T, TColumnKey>> columns = _columns.Get();
            var by = new List<(DataGridSortKeys Keys, int Sign)>(sort.Count);
            foreach (DataGridSort<TColumnKey> one in sort)
            {
                foreach (IDataGridColumn<T, TColumnKey> column in columns)
                {
                    if (column.CanSort && ColumnKeys.Equals(column.Key, one.Column))
                    {
                        by.Add((column.SortKeys(left), one.Direction == SortDirection.Ascending ? 1 : -1));
                        break;
                    }
                }
            }

            if (by.Count == 0)
            {
                return InOrder(items, kept);
            }

            int[] indexes = new int[left.Count];
            for (int i = 0; i < indexes.Length; i++)
            {
                indexes[i] = i;
            }

            // Each column's values are read once, and the comparisons compare them by the rows' indexes. Array.Sort is not stable;
            // the indexes break the ties, so that equal rows keep the items' order.
            (DataGridSortKeys Keys, int Sign)[] keys = [.. by];
            Array.Sort(indexes, (x, y) =>
            {
                foreach ((DataGridSortKeys column, int sign) in keys)
                {
                    int compared = column.Compare(x, y);
                    if (compared != 0)
                    {
                        return compared * sign;
                    }
                }

                return x.CompareTo(y);
            });
            if (kept is not null)
            {
                for (int i = 0; i < indexes.Length; i++)
                {
                    indexes[i] = kept[indexes[i]];
                }
            }

            Shapes = true;
            return InOrder(items, indexes);
        }

        // The items in an order, null for their own.
        private IReadOnlyList<T> InOrder(IReadOnlyList<T> items, int[]? order) =>
            _make is not null ? _make(items, ItemsVersion(), order)
            : order is null ? items
            : ItemsAt(items, order);

        private static T[] ItemsAt(IReadOnlyList<T> items, int[] order)
        {
            var at = new T[order.Length];
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = items[order[i]];
            }

            return at;
        }

        // The app's FilterRows's answer for the items and the filter: the last answer when it answered them, else a new ask that
        // cancels the one under way; false while it is awaited.
        private bool RowsOf(IReadOnlyList<T> items, IReadOnlyList<DataGridFilter<TColumnKey>> filter, int commits, out IReadOnlyList<int>? given)
        {
            // What the app is asked of: the items, their version, the filter, and the commits; lists compare by reference.
            (IReadOnlyList<T> Items, ulong Version, IReadOnlyList<DataGridFilter<TColumnKey>> Filter, int Commits) ask = (
                items,
                ItemsVersion(),
                filter,
                commits
            );
            if (_rowsKept is { } kept && kept.Ask == ask)
            {
                _rowsAnswer.Cancel();
                _rowsAsked = null;
                given = kept.Indexes;
                return true;
            }

            given = null;
            if (_rowsAsked == ask && _rowsAnswer.Pending)
            {
                return false;
            }

            _rowsAsked = ask;
            Func<IReadOnlyList<T>, IReadOnlyList<DataGridFilter<TColumnKey>>, CancellationToken, Task<IReadOnlyList<int>>> filterRows = _filterRows!;
            if (!_rowsAnswer.Ask(token => filterRows(items, filter, token), RowsCame, _ => RowsFailed(), out IReadOnlyList<int> now))
            {
                return false;
            }

            (_rowsAsked, _rowsKept, given) = (null, (ask, now), now);
            return true;
        }

        private void RowsCame(IReadOnlyList<int> indexes)
        {
            if (_rowsAsked is not { } ask)
            {
                return;
            }

            (_rowsAsked, _rowsKept) = (null, (ask, indexes));
            _rowsCame.Set(_rowsCame.Peek() + 1);
            RowsAnswered?.Invoke();
        }

        // The filter goes back to the one the rows show, as a failed sort's does.
        private void RowsFailed()
        {
            _rowsAsked = null;
            IReadOnlyList<DataGridFilter<TColumnKey>> shown = _filtered ?? [];
            if (!ReferenceEquals(_filter.Peek(), shown))
            {
                _filter.Set(shown);
            }
        }

        private static bool HasHidden(IReadOnlyList<DataGridFilter<TColumnKey>> filter)
        {
            foreach (DataGridFilter<TColumnKey> one in filter)
            {
                if (one.Hidden.Count > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // The rows of a grid of a list signal (design §13.1, "並べ替えの公開の形"): a list signal of the grid's own that the rows are
    // made from. While nothing sorts the rows, each splice of the app's list is the same splice of this one, in proportion to the
    // rows it changes; while the rows are sorted, a change of the app's list sorts them again, in proportion to the items, as
    // PropertyGrid's shown list does while a query hides items (§13.1, "PropertyGrid", 8).
    private sealed class ShownRows<T, TKey, TColumnKey> : IListSpliceListener
        where TKey : notnull
        where TColumnKey : notnull
    {
        private readonly ListSignal<T, TKey> _source;
        private readonly List<(int Start, int Removed, T[] Items)> _pending = [];
        private bool _sorted;

        public ShownRows(
            ListSignal<T, TKey> source,
            DataGridOptions<T, TKey, TColumnKey> options,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns
        )
        {
            _source = source;
            Order = RowOrder<T, TColumnKey>.Of(source, columns, options);
            T[] items = new T[source.Count];
            int i = 0;
            foreach (T item in source)
            {
                items[i++] = item;
            }

            Rows = Signal.CreateList<T, TKey>(items, source.Key);
        }

        public ListSignal<T, TKey> Rows { get; }

        public RowOrder<T, TColumnKey> Order { get; }

        public void Start()
        {
            _source.AddListener(this);
            Scope.OnCleanup(() => _source.RemoveListener(this));
            _ = Effect.Create(Follow);
        }

        void IListSpliceListener.Removing(int start, int count) { }

        void IListSpliceListener.Inserted(int start, int count) { }

        // A list signal cannot be written while another of its type is (ListSignal.BeginWrite), so a splice of the app's list is
        // kept here and made on the shown list by Follow, which the same change runs before the effects that read the rows.
        void IListSpliceListener.Spliced(int start, int removed, int inserted)
        {
            if (_sorted)
            {
                return;
            }

            var items = new T[inserted];
            ListSignal<T, TKey>.Reader reader = inserted > 0 ? _source.From(start) : default;
            for (int i = 0; i < inserted; i++)
            {
                _ = reader.Next(out items[i]);
            }

            _pending.Add((start, removed, items));
        }

        // The sorted rows replace the shown ones, and once the app's order when the rows stop being sorted; while they are not sorted, the
        // splices of the app's list are made on the shown one.
        private void Follow()
        {
            // The app's list itself, as the rows in its order are the same list after a splice, which tells Rows' readers nothing.
            _ = _source.Get();
            IReadOnlyList<T> rows = Order.Rows.Get();
            bool sorted = Order.Shapes;
            if (sorted || _sorted)
            {
                T[] list = rows as T[] ?? [.. rows];
                Rows.Set(list);
            }
            else
            {
                foreach ((int start, int removed, T[] items) in _pending)
                {
                    Rows.Splice(start, removed, items);
                }
            }

            _pending.Clear();

            _sorted = sorted;
        }
    }
}
