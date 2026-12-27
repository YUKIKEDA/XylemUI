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
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key, which tells the rows apart.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key, which tells the columns apart.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="columns">The columns, in their order across; the keys of the columns differ.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The current cell, how the columns change width, the column menu, typing, invoking, and how the rows are
    /// made; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's root, which holds the header and the box of the rows.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DataGrid<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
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
    /// <see cref="DataGrid{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the rows it changes.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <param name="items">The items of the rows, in their order.</param>
    /// <param name="columns">The columns, in their order across; the keys of the columns differ.</param>
    /// <param name="selection">The selection of the rows, whose mode the grid follows.</param>
    /// <param name="options">The current cell, how the columns change width, the column menu, typing, invoking, and how the rows are
    /// made; the defaults when <see langword="null"/>.</param>
    /// <returns>The grid's root, which holds the header and the box of the rows.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DataGrid<T, TKey, TColumnKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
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
        var state = new DataGridState<T, TKey, TColumnKey>(
            items,
            items.Key,
            columns,
            selection,
            options ?? new DataGridOptions<T, TKey, TColumnKey>()
        );
        _ = state.From(items);
        return state.BuildGrid();
    }

    // One data grid: a table's list box and columns, with the current cell. The current row is the row focused last (the list's);
    // the grid keeps the current column, and writes the pair to the signal of the current cell, which the app may write too.
    private sealed class DataGridState<T, TKey, TColumnKey> : ListBoxState<T, TKey>
        where TKey : notnull
        where TColumnKey : notnull
    {
        private static readonly EqualityComparer<TKey> RowKeys = EqualityComparer<TKey>.Default;
        private static readonly EqualityComparer<TColumnKey> ColumnKeys = EqualityComparer<TColumnKey>.Default;

        private readonly IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> _columns;
        private readonly DataGridOptions<T, TKey, TColumnKey> _options;
        private readonly TableGrid<T, TKey, TColumnKey> _grid;
        private readonly Signal<DataGridCellKey<TKey, TColumnKey>?> _current;

        // The made cells, by their keys and by their nodes.
        private readonly Dictionary<DataGridCellKey<TKey, TColumnKey>, Element> _cellOf = [];
        private readonly Dictionary<NodeHandle, DataGridCellKey<TKey, TColumnKey>> _cellAt = [];

        // The made element of the current cell, which the current row tells assistive technology as its active descendant; none while
        // the cell is not made.
        private readonly Signal<Element> _active = Signal.Create<Element>(default);

        // The current column, and the cell the grid wrote to the signal last, which tells the app's writes from its own.
        private TColumnKey _column = default!;
        private bool _hasColumn;
        private DataGridCellKey<TKey, TColumnKey>? _written;

        public DataGridState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            DataGridOptions<T, TKey, TColumnKey> options
        )
            : base(items, key, selection, NoLook, ListOptions(options))
        {
            _columns = columns;
            _options = options;
            _grid = new TableGrid<T, TKey, TColumnKey>(columns, TableOptionsOf(options))
            {
                CellRole = SemanticsRole.GridCell,
                MarksLast = options.Cell is not null,
            };
            _current = options.CurrentCell ?? Signal.Create<DataGridCellKey<TKey, TColumnKey>?>(null);
        }

        public Element BuildGrid()
        {
            Element root = _grid.Build(this, BuildRows, GridInfo, ItemCount);
            _ = Effect.Create(ColumnsChanged);
            _ = Effect.Create(Asked);
            return root;
        }

        // The box of the rows, which takes the moves along a row, and a press that makes a cell current before the row takes it.
        private Element BuildRows() => Build().OnActionsOf<DataGridAction>(Act).On(PointerEventKind.Down, EventPhase.Capture, CellDown);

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

        protected override AccessibilityInfo ListInfo() => NoInfo;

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
            Element row = _grid.MakeRow(k, item, isSelected, column => MakeCell(column, item, k));
            return row.ActiveDescendant(Computed.Create(() => _current.Get() is { } cell && RowKeys.Equals(cell.Row, k) ? _active.Get() : default));
        }

        // A cell of a row: the column's content in the options' look, a grid's cell for assistive technology, kept by its key while
        // it is made.
        private Element MakeCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column, IReadOnlySignal<T> item, TKey row)
        {
            TColumnKey columnKey = column.Get().Key;
            var at = new DataGridCellKey<TKey, TColumnKey>(row, columnKey);
            Element content = _grid.MadeCell(column, item);
            Element cell = _options.Cell is { } look ? LookCell(look, content, at) : content;
            _ = _grid.MarkCell(cell, columnKey);
            NodeHandle node = cell.Node;
            _cellOf[at] = cell;
            _cellAt[node] = at;
            ShowActive();
            Scope.OnCleanup(() =>
            {
                if (_cellOf.TryGetValue(at, out Element kept) && kept.Node == node)
                {
                    _ = _cellOf.Remove(at);
                }

                _ = _cellAt.Remove(node);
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

        // Control with Home and End, the list's moves to the first and the last row, take the current column to the first and the
        // last (PrimitiveKeyBindings.AddDataGrid); the list then moves the row.
        protected override bool TakeAction(TKey k, ListAction action)
        {
            if (action.Step is ListStep.First or ListStep.Last && _grid.ColumnList is { Count: > 0 } list)
            {
                int index = action.Step == ListStep.First ? 0 : list.Count - 1;
                (_column, _hasColumn) = (list[index].Key, true);
                Write();
                _grid.RevealColumn(index);
            }

            return false;
        }

        // The moves along the current row: to the column before and after, stopping at the ends, and to the first and the last.
        private void Act(in ActionEvent<DataGridAction> e)
        {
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
            if (!CellAt(e.TargetNode, e.Position, out DataGridCellKey<TKey, TColumnKey> at))
            {
                return;
            }

            (_column, _hasColumn) = (at.Column, true);
            if (TryCurrentRow(out TKey current) && RowKeys.Equals(current, at.Row))
            {
                Write();
            }
        }

        private bool CellAt(NodeHandle target, Vector2 position, out DataGridCellKey<TKey, TColumnKey> at)
        {
            for (NodeHandle node = target; !node.IsNone && Tree.Nodes.IsAlive(node); node = Tree.Nodes.GetRef(node).Parent)
            {
                if (_cellAt.TryGetValue(node, out at))
                {
                    return true;
                }
            }

            if (TryRowKey(target, out TKey row))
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

        // A column the current cell is at that leaves the columns gives way to the first column.
        private void ColumnsChanged()
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columns.Get();
            if (_hasColumn && _grid.IndexOfColumn(_column, list) < 0)
            {
                _hasColumn = false;
                Write();
            }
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

        // The made element of the current cell, for the current row's active descendant.
        private void ShowActive()
        {
            Element active = _written is { } cell && _cellOf.TryGetValue(cell, out Element made) ? made : default;
            if (active.Node != _active.Peek().Node)
            {
                _active.Set(active);
            }
        }

        // The grid's settings as a list box's: the rows run down, and the box takes the grid's scroll bars.
        private static ListBoxOptions<T, TKey> ListOptions(DataGridOptions<T, TKey, TColumnKey> options) =>
            new()
            {
                TextOf = options.TextOf,
                OnInvoke = options.OnInvoke,
                Virtual = (options.Virtual ?? new VirtualOptions()) with { Axis = ScrollAxis.Vertical },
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

        private static readonly AccessibilityInfo SelectableRowInfo = new() { Role = SemanticsRole.Row, States = SemanticsStates.Selectable };

        private static readonly AccessibilityInfo SelectedRowInfo = new()
        {
            Role = SemanticsRole.Row,
            States = SemanticsStates.Selectable | SemanticsStates.Selected,
        };
    }
}
