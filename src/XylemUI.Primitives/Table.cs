using System.Diagnostics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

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
    /// edge drags the width, as a second press of a double click there fits it to the cells made. The table has no look of its own.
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

    // One table: a list box whose rows hold the cells of the columns' range, the header above it, and the columns' widths.
    private sealed partial class TableState<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        TableOptions<T, TKey, TColumnKey> options
    ) : ListBoxState<T, TKey>(items, key, selection, NoLook, ListOptions(options))
        where TKey : notnull
        where TColumnKey : notnull
    {
        private static readonly Func<TableColumn<T, TColumnKey>, TColumnKey> ColumnKey = static column => column.Key;

        private readonly IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> _columns = columns;
        private readonly TableOptions<T, TKey, TColumnKey> _options = options;

        // The index of each column's key in the list of columns read last (IndexOfColumn).
        private readonly Dictionary<TColumnKey, int> _indexOf = [];

        // The information of a cell and of a header in each column, by the column's index: one record for the column, shared by its
        // cells in every row.
        private readonly List<AccessibilityInfo> _cellInfo = [];
        private readonly List<AccessibilityInfo> _headerInfo = [];

        // The made rows that TableOptions.RowName names, by key.
        private readonly Dictionary<TKey, NamedRow> _namedOf = [];

        // The list of columns whose keys _indexOf holds.
        private IReadOnlyList<TableColumn<T, TColumnKey>>? _indexed;

        // The columns read last, for the handlers and the made headers, which read no signal.
        private IReadOnlyList<TableColumn<T, TColumnKey>> _columnList = [];

        private VirtualColumns _cells = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private NodeHandle _root;
        private NodeHandle _body;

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

        public Element BuildTable()
        {
            _cells = new VirtualColumns(List);
            _strings = PrimitiveStrings.Use();
            _ = Effect.Create(() => _columnList = _columns.Get());
            Element body = Build();
            _body = body.Node;
            _ = Effect.Create(TrackFit);
            _ = Effect.Create(ResolveWidths);
            Tree.SetStyle(_body, Tree.Nodes.GetRef(_body).Layout.Style with { FlexGrow = 1, MinHeight = Length.Px(0), MinWidth = Length.Px(0) });
            Element header = MakeHeader();
            Element root = Column(header, body).PartKeyContext(PrimitiveKeyBindings.TableContext);
            _root = root.Node;
            _ = Effect.Create(() => Tree.SetPartAccessibility(_root, TableInfo(ItemCount(), _columns.Get().Count)));
            return root;
        }

        // The number of rows: the items' (a list signal's count is read as its list).
        private int ItemCount() => Items.Get().Count;

        // The rows' box scrolls down and across; the rows run down.
        protected override Element MakeBox() => Box().Overflow(Overflow.Scroll, Overflow.Scroll);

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
            return _namedOf.TryGetValue(k, out NamedRow? named) && named.InfoOf(info) is { } withName ? withName : info;
        }

        // A row holds the cells of the columns' range, which it tells apart by the columns' keys. Its name, when nothing else names
        // it (TableOptions.RowName, then the app's), joins its cells' names in their order with the separator of the window's
        // language, as WinUI's TableView names its rows (design §13.1, "Table", Issue #1460; TableViewRowAutomationPeer.cpp lines
        // 492 to 573): without one, assistive technology reads a nameless data item at each row the focus moves to.
        protected override Element MakeLook(IReadOnlySignal<T> item, TKey k, IReadOnlySignal<bool> isSelected)
        {
            if (_options.RowName is { } rowName)
            {
                var named = new NamedRow(Computed.Create(() => rowName(item.Get())));
                _namedOf[k] = named;
                Scope.OnCleanup(() =>
                {
                    if (_namedOf.TryGetValue(k, out NamedRow? kept) && kept == named)
                    {
                        _ = _namedOf.Remove(k);
                    }
                });
            }

            Element row = Box().VirtualCells(_cells, _columns, ColumnKey, column => MakeCell(column, item));
            NodeHandle node = row.Node;
            _ = Effect.Create(() => Tree.SetAccessibilityNameSeparator(node, _strings.Get().TableCellSeparator));
            return row;
        }

        private Element MakeCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column, IReadOnlySignal<T> item)
        {
            TableColumn<T, TColumnKey> made = column.Get();
            Element cell = made.Cell(item);
            ErrorNode.Verify(Tree, cell, "The cell of a table's column must be a node of the same tree with no parent.");
            NodeHandle node = cell.Node;
            TColumnKey columnKey = made.Key;
            _ = Effect.Create(() => Tree.SetPartAccessibility(node, InfoOf(_cellInfo, SemanticsRole.Cell, IndexOfColumn(columnKey, _columns.Get()))));
            return cell;
        }

        // The information of a cell or a header in a column, made once for each index.
        private static AccessibilityInfo InfoOf(List<AccessibilityInfo> made, SemanticsRole role, int index)
        {
            if (index < 0)
            {
                return role == SemanticsRole.Cell ? Roles.Cell : Roles.ColumnHeader;
            }

            while (made.Count <= index)
            {
                made.Add(
                    new AccessibilityInfo
                    {
                        Role = role,
                        Table = new SemanticsTable { ColumnIndex = made.Count + 1 },
                    }
                );
            }

            return made[index];
        }

        // The index of a column's key in the list of columns; -1 when it is not there.
        private int IndexOfColumn(TColumnKey columnKey, IReadOnlyList<TableColumn<T, TColumnKey>> list)
        {
            if (!ReferenceEquals(_indexed, list))
            {
                _indexOf.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    _indexOf[list[i].Key] = i;
                }

                _indexed = list;
            }

            return _indexOf.TryGetValue(columnKey, out int index) ? index : -1;
        }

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

        // The name TableOptions.RowName gives a made row, and the row's information with it, selected and not, made again only when
        // the name changes: a row's information without it is one of the three above, and the one when it is not selected stays.
        private sealed class NamedRow(Computed<string?> name)
        {
            private string? _named;
            private AccessibilityInfo? _plain;
            private AccessibilityInfo? _selected;

            // The row's information with its name; null when the function gives none, for the name the cells' names make.
            public AccessibilityInfo? InfoOf(AccessibilityInfo info)
            {
                string? now = name.Get();
                if (string.IsNullOrEmpty(now))
                {
                    return null;
                }

                if (now != _named)
                {
                    (_named, _plain, _selected) = (now, null, null);
                }

                return ReferenceEquals(info, SelectedRowInfo) ? _selected ??= info with { Name = now } : _plain ??= info with { Name = now };
            }
        }
    }
}
