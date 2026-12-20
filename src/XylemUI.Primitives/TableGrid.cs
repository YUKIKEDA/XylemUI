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

        // The list of columns whose keys _indexOf holds.
        private IReadOnlyList<TableColumn<T, TColumnKey>>? _indexed;

        // The columns read last, for the handlers and the made headers, which read no signal.
        private IReadOnlyList<TableColumn<T, TColumnKey>> _columnList = [];

        private ListBoxState<T, TKey> _rows = null!;
        private VirtualColumns _cells = null!;
        private NodeHandle _root;
        private NodeHandle _body;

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
            _ = Effect.Create(() => _columnList = _columns.Get());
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

        // A row of the table: the cells of the columns' range, which it tells apart by the columns' keys.
        public Element MakeRow(IReadOnlySignal<T> item) => Box().VirtualCells(_cells, _columns, ColumnKey, column => MakeCell(column, item));

        // A column's cell from the row's item, a cell of its column for assistive technology.
        public Element MakeCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column, IReadOnlySignal<T> item) =>
            MarkCell(MadeCell(column, item), column.Get().Key);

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
    }
}
