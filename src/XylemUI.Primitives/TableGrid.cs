using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The columns of a table and of a tree table (design §13.1, "Table", "The tree with columns").
/// </content>
public static partial class Primitive
{
    // The columns of a table, which a table's and a tree table's rows share: the columns' range and widths, the header above the box
    // of the rows, and the cells of a row. The rows are a list box's (the table's) or a tree's (the tree table's).
    private sealed partial class TableGrid<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        TableOptions<T, TKey, TColumnKey> options
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        public static readonly Func<TableColumn<T, TColumnKey>, TColumnKey> ColumnKey = static column => column.Key;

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

        private ListBoxState<T, TKey> _rows = null!;
        private VirtualColumns _cells = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private NodeHandle _root;
        private NodeHandle _body;

        // The key of the last column, which the cells and the headers that a look function makes read (TableCellLook.IsLast and
        // TableHeaderLook.IsLast); made only for a table with such a function.
        private Computed<(bool Has, TColumnKey Key)>? _last;

        // The role of the cells: a table's are cells, a data grid's are a grid's cells (design §13.1, "編集できる表", "a11y").
        public SemanticsRole CellRole { get; init; } = SemanticsRole.Cell;

        // Whether the cells read which column is the last (IsLast) though the options give no look of a cell: a data grid's look of a
        // cell is its own (DataGridState).
        public bool MarksLast { get; init; }

        private static readonly AccessibilityInfo NoColumnGridCell = new() { Role = SemanticsRole.GridCell };

        // The tree and the list state of the rows' box.
        private UiTree Tree => _rows.Tree;

        private VirtualListState List => _rows.List;

        // The columns' range and widths, which each row's cells read.
        public VirtualColumns Cells => _cells;

        // Builds the table around the box of the rows: the header above it, the columns' widths, and the root with the table's role
        // and its numbers of rows and columns.
        public Element Build(ListBoxState<T, TKey> rows, Func<Element> makeBody, Func<int, int, AccessibilityInfo> info, Func<int> rowCount)
        {
            _rows = rows;
            _cells = new VirtualColumns(rows.List);
            _strings = PrimitiveStrings.Use();
            _ = Effect.Create(() => _columnList = _columns.Get());
            if (_options.Cell is not null || _options.HeaderCell is not null || MarksLast)
            {
                _last = Computed.Create(LastColumn);
            }

            Element body = makeBody();
            _body = body.Node;
            _ = Effect.Create(TrackFit);
            _ = Effect.Create(ResolveWidths);
            Tree.SetStyle(_body, Tree.Nodes.GetRef(_body).Layout.Style with { FlexGrow = 1, MinHeight = Length.Px(0), MinWidth = Length.Px(0) });
            Element header = MakeHeader();
            Element root = Column(header, body).PartKeyContext(PrimitiveKeyBindings.TableContext);
            _root = root.Node;
            _ = Effect.Create(() => Tree.SetPartAccessibility(_root, info(rowCount(), _columns.Get().Count)));
            return root;
        }

        // The rows' box scrolls down and across; the rows run down.
        public static Element MakeBox() => Box().Overflow(Overflow.Scroll, Overflow.Scroll);

        // A row of the table: the cells of the columns' range, which it tells apart by the columns' keys, in the row the options' look
        // makes around them (LookRow), with its name (NameRow).
        public Element MakeRow(TKey k, IReadOnlySignal<T> item, IReadOnlySignal<bool> isSelected) =>
            MakeRow(k, item, isSelected, column => MakeCell(column, item));

        // A row whose cells a function makes: a data grid's, whose cells it marks as its own (DataGridState).
        public Element MakeRow(
            TKey k,
            IReadOnlySignal<T> item,
            IReadOnlySignal<bool> isSelected,
            Func<IReadOnlySignal<TableColumn<T, TColumnKey>>, Element> cell
        ) => NameRow(LookRow(Box().VirtualCells(_cells, _columns, ColumnKey, cell), item, isSelected), k, item);

        // The columns read last, for the handlers, which read no signal.
        public IReadOnlyList<TableColumn<T, TColumnKey>> ColumnList => _columnList;

        // The row TableOptions.Row makes around a row's cells, which is the row (design §13.1, "Table", "The table's looks"); the
        // cells themselves when the options give no look.
        public Element LookRow(Element cells, IReadOnlySignal<T> item, IReadOnlySignal<bool> isSelected)
        {
            if (_options.Row is not { } look)
            {
                return cells;
            }

            Element row = look(new TableRowLook<T>(item, isSelected, cells));
            ErrorNode.Verify(Tree, row, "The row a table's look makes must be a node of the same tree with no parent.");
            return row;
        }

        // Names a made row of a table or a tree table in the row's scope. Its name, when nothing else names it (TableOptions.RowName,
        // then the app's), joins its cells' names in their order with the separator of the window's language, as WinUI's TableView
        // names its rows (design §13.1, "Table", Issue #1460; TableViewRowAutomationPeer.cpp lines 492 to 573): without one, assistive
        // technology reads a nameless data item at each row the focus moves to. The row's information takes the name of
        // TableOptions.RowName through NamedInfo.
        public Element NameRow(Element row, TKey k, IReadOnlySignal<T> item)
        {
            NodeHandle node = row.Node;
            _ = Effect.Create(() => Tree.SetAccessibilityNameSeparator(node, _strings.Get().TableCellSeparator));
            NameByOptions(k, item);
            return row;
        }

        // Keeps the name TableOptions.RowName gives a made row while the row lives. The closures are in KeepName, which only a row
        // with such a function calls, so that a row without one allocates none of them.
        private void NameByOptions(TKey k, IReadOnlySignal<T> item)
        {
            if (_options.RowName is { } rowName)
            {
                KeepName(rowName, k, item);
            }
        }

        private void KeepName(Func<T, string?> rowName, TKey k, IReadOnlySignal<T> item)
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

        // A made row's information with the name TableOptions.RowName gives it; the information as it is when the options give none.
        public AccessibilityInfo NamedInfo(TKey k, AccessibilityInfo info) =>
            _namedOf.TryGetValue(k, out NamedRow? named) && named.InfoOf(info) is { } withName ? withName : info;

        // A column's cell from the row's item, a cell of its column for assistive technology.
        public Element MakeCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column, IReadOnlySignal<T> item)
        {
            TColumnKey columnKey = column.Get().Key;
            return MarkCell(LookCell(MadeCell(column, item), null, columnKey), columnKey);
        }

        // The cell TableOptions.Cell makes around a cell's content and the part before it (design §13.1, "Table", "The table's
        // looks"); the content, after the part when there is one, when the options give no look.
        public Element LookCell(Element content, Element? lead, TColumnKey columnKey)
        {
            if (_options.Cell is not { } look)
            {
                return lead is { } before ? Row(before, content) : content;
            }

            Element cell = look(new TableCellLook(content, lead, IsLast(columnKey)));
            ErrorNode.Verify(Tree, cell, "The cell a table's look makes must be a node of the same tree with no parent.");
            return cell;
        }

        // Whether a column is the last, from the one key of the last column that the table keeps.
        public Computed<bool> IsLast(TColumnKey columnKey)
        {
            Computed<(bool Has, TColumnKey Key)> last = _last!;
            return Computed.Create(() => last.Get() is (true, var key) && EqualityComparer<TColumnKey>.Default.Equals(key, columnKey));
        }

        private (bool Has, TColumnKey Key) LastColumn()
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columns.Get();
            return list.Count > 0 ? (true, list[^1].Key) : (false, default!);
        }

        // The content of a column's cell from the row's item, which the column's function makes.
        public Element MadeCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column, IReadOnlySignal<T> item)
        {
            Element cell = column.Get().Cell(item);
            ErrorNode.Verify(Tree, cell, "The cell of a table's column must be a node of the same tree with no parent.");
            return cell;
        }

        // Makes a node a cell of a column for assistive technology, with the column's index, which follows the columns.
        public Element MarkCell(Element cell, TColumnKey columnKey)
        {
            NodeHandle node = cell.Node;
            _ = Effect.Create(() => Tree.SetPartAccessibility(node, InfoOf(_cellInfo, CellRole, IndexOfColumn(columnKey, _columns.Get()))));
            return cell;
        }

        // The information of a cell or a header in a column, made once for each index.
        private static AccessibilityInfo InfoOf(List<AccessibilityInfo> made, SemanticsRole role, int index)
        {
            if (index < 0)
            {
                return role switch
                {
                    SemanticsRole.Cell => Roles.Cell,
                    SemanticsRole.GridCell => NoColumnGridCell,
                    _ => Roles.ColumnHeader,
                };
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
        public int IndexOfColumn(TColumnKey columnKey, IReadOnlyList<TableColumn<T, TColumnKey>> list)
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

        // The name TableOptions.RowName gives a made row, and the row's information with it, made again only when the name changes or
        // the information without it is neither of the last two: a table's row switches between two (selected and not), a tree
        // table's between two at a level until it opens or closes.
        private sealed class NamedRow(Computed<string?> name)
        {
            private string? _named;
            private (AccessibilityInfo From, AccessibilityInfo To)? _last;
            private (AccessibilityInfo From, AccessibilityInfo To)? _before;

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
                    (_named, _last, _before) = (now, null, null);
                }

                if (_last is { } last && ReferenceEquals(last.From, info))
                {
                    return last.To;
                }

                if (_before is { } before && ReferenceEquals(before.From, info))
                {
                    (_last, _before) = (before, _last);
                    return before.To;
                }

                AccessibilityInfo made = info with { Name = now };
                (_last, _before) = ((info, made), _last);
                return made;
            }
        }
    }
}
