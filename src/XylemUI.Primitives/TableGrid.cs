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
        // WinUI's TerminalEdgeTolerance at the scale of 1 (TableView.cpp lines 398 to 423): half a pixel, widened by a 64th for the
        // rounding of the layout.
        private const float EdgeTolerance = 0.5f + (1f / 64);

        public static readonly Func<TableColumn<T, TColumnKey>, TColumnKey> ColumnKey = static column => column.Key;

        private static readonly EqualityComparer<TKey> Keys = EqualityComparer<TKey>.Default;

        private readonly IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> _columns = columns;
        private readonly TableOptions<T, TKey, TColumnKey> _options = options;

        // The index of each column's key in the list of columns read last (IndexOfColumn).
        private readonly Dictionary<TColumnKey, int> _indexOf = [];

        // The information of a cell and of a header in each column, by the column's index: one record for the column, shared by its
        // cells in every row.
        private readonly List<AccessibilityInfo> _cellInfo = [];
        private readonly List<AccessibilityInfo> _headerInfo = [];

        // The signals of TableRowLook.MeetsBottom, by the made rows' keys: when the row whose end meets the box's bottom changes,
        // only the row that left and the row that came are told (TrackBottom).
        private readonly Dictionary<TKey, Signal<bool>> _bottomOf = [];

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

        // Whether the last column's end meets the end of the rows' box across (TableCellLook.MeetsEnd and TableHeaderLook.MeetsEnd);
        // made with _last.
        private Computed<bool>? _meetsEnd;

        // The key of the one row whose end meets the box's bottom (TrackBottom).
        private bool _hasBottom;
        private TKey _bottomKey = default!;

        // The role of the cells: a table's are cells, a data grid's are a grid's cells (design §13.1, "編集できる表", "a11y").
        public SemanticsRole CellRole { get; init; } = SemanticsRole.Cell;

        // Whether the cells read which column is the last (IsLast) though the options give no look of a cell: a data grid's look of a
        // cell is its own (DataGridState).
        public bool MarksLast { get; init; }

        // What a press on a header, or Enter or Space on it, does: a data grid's sort by the column, adding it with Shift (design
        // §13.1, "並べ替えの公開の形"); null for a table, whose headers sort nothing.
        public Action<TColumnKey, bool>? Sorts { get; init; }

        // The direction the rows are sorted by a column, for its header's look and its accessibility; null for a table.
        public Func<TColumnKey, IReadOnlySignal<SortDirection?>>? SortOf { get; init; }

        // What the column menu's "並べ替えを解除" does on a data grid's header: false when the rows were not sorted by the column.
        public Func<TColumnKey, bool>? ClearsSort { get; init; }

        // A data grid's filter (design §13.1, "絞り込みの形"): the button a header shows, none for a column that cannot filter; whether
        // the rows are filtered by a column; what the column menu's items and Alt+Down do on a header, false when they did nothing;
        // and what a made header is given, the flyout of its column's filter. All null for a table.
        public Func<TColumnKey, Element>? FilterButton { get; init; }

        public Func<TColumnKey, IReadOnlySignal<bool>>? FilteredOf { get; init; }

        public Func<TColumnKey, bool>? OpensFilter { get; init; }

        public Func<TColumnKey, bool>? ClearsFilter { get; init; }

        public Func<bool>? ClearsFilters { get; init; }

        public Action<TColumnKey, Element>? HeaderMade { get; init; }

        // The node of a column's made header; none while it is not made.
        public NodeHandle HeaderNode(TColumnKey columnKey) => _headerOf.TryGetValue(columnKey, out HeaderCell? header) ? header.Node : default;

        // Whether the user can move a column, and what asks the app to move it to an index, false when the editing refused to end
        // (design §13.1, "列の順"): a data grid's with MoveColumnRequested; null for a table and a grid whose columns do not move.
        public Func<TColumnKey, bool>? CanMove { get; init; }

        public Func<TColumnKey, int, bool>? Moves { get; init; }

        // A key context the header row adds to its own: a data grid's, whose header keys sort.
        public string? HeaderKeyContext { get; init; }

        private static readonly AccessibilityInfo NoColumnGridCell = new() { Role = SemanticsRole.GridCell };

        // The tree and the list state of the rows' box.
        private UiTree Tree => _rows.Tree;

        private VirtualListState List => _rows.List;

        // The words of the window's language.
        public IReadOnlySignal<PrimitiveStrings> Strings => _strings;

        // The columns' range and widths, which each row's cells read.
        public VirtualColumns Cells => _cells;

        // Builds the table around the box of the rows: the header above it, the columns' widths, and the root with the table's role
        // and its numbers of rows and columns.
        public Element Build(ListBoxState<T, TKey> rows, Func<Element> makeBody, Func<int, int, AccessibilityInfo> info, Func<int> rowCount)
        {
            _rows = rows;
            _cells = new VirtualColumns(rows.List);
            if (_options.FrozenCount is { } frozen)
            {
                _ = Effect.Create(() => _cells.FrozenCount = frozen.Get());
            }

            _strings = PrimitiveStrings.Use();
            _ = Effect.Create(() => _columnList = _columns.Get());
            if (_options.Cell is not null || _options.HeaderCell is not null || MarksLast)
            {
                _last = Computed.Create(LastColumn);
                _meetsEnd = Computed.Create(EndMeetsBox);
            }

            if (_options.Row is not null)
            {
                _ = Effect.Create(TrackBottom);
            }

            Element body = makeBody();
            _body = body.Node;
            _ = Effect.Create(TrackFit);
            _ = Effect.Create(ResolveWidths);
            Tree.SetStyle(_body, Tree.WrittenStyleOf(_body) with { FlexGrow = 1, MinHeight = Length.Px(0), MinWidth = Length.Px(0) });
            Element header = MakeHeader();

            // The column the table is in would else keep it as tall as its rows, past the height it has.
            Element root = Column(header, body).MinHeight(0).PartKeyContext(PrimitiveKeyBindings.TableContext);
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

        // A row whose cells a function makes: a data grid's, whose cells it marks as its own, and which can hold the row's details
        // below its cells (DataGridState; design §13.1, "行の詳細"). The details are made from the row's look, whose Details is
        // none; the look of the row takes them in its Details, and with no look of a row, they go below the cells in a column.
        public Element MakeRow(
            TKey k,
            IReadOnlySignal<T> item,
            IReadOnlySignal<bool> isSelected,
            Func<IReadOnlySignal<TableColumn<T, TColumnKey>>, Element> cell,
            Func<TableRowLook<T>, Element>? details = null
        )
        {
            Element cells = Box().VirtualCells(_cells, _columns, ColumnKey, cell);
            if (details is null)
            {
                return NameRow(LookRow(cells, k, item, isSelected), k, item);
            }

            var look = new TableRowLook<T>(item, isSelected, cells, MeetsBottom(k));
            Element below = details(look);
            ErrorNode.Verify(Tree, below, "The details of a data grid's row must be a node of the same window with no parent.");
            Element row;
            if (_options.Row is { } rowLook)
            {
                row = rowLook(look with { Details = below });
                ErrorNode.Verify(Tree, row, "The row a table's look makes must be a node of the same window with no parent.");
            }
            else
            {
                row = Column(cells, below);
            }

            return NameRow(row, k, item);
        }

        // The columns read last, for the handlers, which read no signal.
        public IReadOnlyList<TableColumn<T, TColumnKey>> ColumnList => _columnList;

        // The row TableOptions.Row makes around a row's cells, which is the row (design §13.1, "Table", "The table's looks"); the
        // cells themselves when the options give no look.
        public Element LookRow(Element cells, TKey k, IReadOnlySignal<T> item, IReadOnlySignal<bool> isSelected)
        {
            if (_options.Row is not { } look)
            {
                return cells;
            }

            Element row = look(new TableRowLook<T>(item, isSelected, cells, MeetsBottom(k)));
            ErrorNode.Verify(Tree, row, "The row a table's look makes must be a node of the same window with no parent.");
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

            Element cell = look(new TableCellLook(content, lead, IsLast(columnKey), _meetsEnd!));
            ErrorNode.Verify(Tree, cell, "The cell a table's look makes must be a node of the same window with no parent.");
            return cell;
        }

        // Whether a made row's end meets the bottom of the rows' box, a signal of its own that lives with the row's scope.
        private Signal<bool> MeetsBottom(TKey k)
        {
            var meets = Signal.Create(_hasBottom && Keys.Equals(_bottomKey, k));
            _bottomOf[k] = meets;
            Scope.OnCleanup(() =>
            {
                if (_bottomOf.TryGetValue(k, out Signal<bool>? kept) && kept == meets)
                {
                    _ = _bottomOf.Remove(k);
                }
            });
            return meets;
        }

        // Finds the row whose end meets the bottom of the rows' box, as WinUI's table finds it by its bounds after the layout
        // (TableView.cpp lines 1876 to 1912, 1804 to 1845): of the rows, the one whose end is nearest the box's bottom, when it is
        // within the tolerance, twice the tolerance at the end of the scroll. Its bottom is read from the rows' positions, the scroll
        // position, and the viewport, which a change of the layout writes, so that no row's bounds are read. The row that left and
        // the row that came are told; the others are not.
        private void TrackBottom()
        {
            float offset = List.Scroll.Offset.Get().Y;
            float max = List.Scroll.MaxOffset.Get().Y;
            float viewport = List.Scroll.Viewport.Get().Height;
            _ = List.VisibleRange.Get();

            // A reorder that keeps the number of rows and their heights moves no position and no range, and changes the key at the
            // bottom (the review of PR #1794).
            _ = _rows.ItemsTaken.Get();
            (bool has, TKey k) = BottomRow(offset, max, viewport);
            if (has == _hasBottom && (!has || Keys.Equals(k, _bottomKey)))
            {
                return;
            }

            if (_hasBottom && _bottomOf.TryGetValue(_bottomKey, out Signal<bool>? left))
            {
                left.Set(false);
            }

            (_hasBottom, _bottomKey) = (has, k);
            if (has && _bottomOf.TryGetValue(k, out Signal<bool>? came))
            {
                came.Set(true);
            }
        }

        private (bool Has, TKey Key) BottomRow(float offset, float max, float viewport)
        {
            int count = _rows.ItemCountRead;
            if (count == 0 || viewport <= 0 || !Tree.Nodes.IsAlive(_body) || Tree.Nodes.GetRef(_body).Layout.Style.ScrollbarGutter.Height > 0)
            {
                return (false, default!);
            }

            Edges padding = PaddingOf(_body);
            float bottom = offset + viewport - padding.Top;
            int at = List.IndexAt(bottom);
            int nearest = at;
            float distance = MathF.Abs(List.PositionOf(at + 1) - bottom);
            if (at > 0 && MathF.Abs(List.PositionOf(at) - bottom) < distance)
            {
                nearest = at - 1;
                distance = MathF.Abs(List.PositionOf(at) - bottom);
            }

            float tolerance = max > 0 && MathF.Abs(offset - max) <= EdgeTolerance ? 2 * EdgeTolerance : EdgeTolerance;
            return padding.Bottom <= 0 && distance <= tolerance ? (true, _rows.KeyAtIndex(nearest)) : (false, default!);
        }

        // Whether the last column's end meets the end of the rows' box across, as WinUI's table reads it from the last cell's bounds
        // after the layout (TableView.cpp lines 1742 to 1803): the columns' widths after the box's padding at the start, less the
        // scroll position, end within the tolerance of the viewport's end. A box that keeps room for its scroll bar across ends at the
        // bar, not at the frame.
        private bool EndMeetsBox()
        {
            float total = _cells.TotalWidth;
            float offset = List.Scroll.Offset.Get().X;
            float viewport = List.Scroll.Viewport.Get().Width;
            if (total <= 0 || !Tree.Nodes.IsAlive(_body) || Tree.Nodes.GetRef(_body).Layout.Style.ScrollbarGutter.Width > 0)
            {
                return false;
            }

            return MathF.Abs(RowsStart() + total - offset - viewport) <= EdgeTolerance;
        }

        // Whether the last column's end meets the box's, for a data grid's cells; made with _last.
        public Computed<bool> MeetsEnd => _meetsEnd!;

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
            ErrorNode.Verify(Tree, cell, "The cell of a table's column must be a node of the same window with no parent.");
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
