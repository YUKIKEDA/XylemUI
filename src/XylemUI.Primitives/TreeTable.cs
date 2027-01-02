using System.Diagnostics;
using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The tree with columns (design §13.1, "The tree with columns").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a tree with columns (design §13.1, "The tree with columns"; round 1's question 14 and round 2's question 5): a table whose
    /// rows are a tree's shown nodes. The nodes are read and flattened as a tree reads and flattens them
    /// (<see cref="Tree{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, Func{T, IReadOnlySignal{IReadOnlyList{T}}}, Func{T, bool}, Signal{IReadOnlySet{TKey}}, SelectionModel{TKey}, Func{T, string}, Func{TreeRowLook{T}, Element}, TreeOptions{T, TKey}?)"/>),
    /// and each row holds the cells of the columns as a table's row does
    /// (<see cref="Table{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{TableColumn{T, TColumnKey}}}, SelectionModel{TKey}, TableOptions{T, TKey, TColumnKey}?)"/>),
    /// under the same header, with the same widths, and in the same box that scrolls down and across. The cell of the expander column
    /// (<see cref="TableOptions{T, TKey, TColumnKey}.ExpanderColumn"/>, the first column by default) starts with the row's indent and
    /// disclosure (<see cref="TableOptions{T, TKey, TColumnKey}.Expander"/>). The rows take a tree's keys: the right arrow opens a
    /// closed node and moves to an open node's first child, the left arrow closes an open node and moves to the parent of another,
    /// and <c>*</c> opens the focused node's siblings, as Avalonia's TreeDataGrid's rows do; the arrows across do not scroll. Tab
    /// stops once in the header and once in the rows. Assistive technology reads a tree grid whose rows, each with its level and
    /// whether it is open, nest under their parents' rows, as a tree's items do. The tree table has no look of its own: the options' <see cref="TableOptions{T, TKey, TColumnKey}.Row"/>, <see cref="TableOptions{T, TKey, TColumnKey}.Cell"/>, <see cref="TableOptions{T, TKey, TColumnKey}.HeaderCell"/>, and <see cref="TableOptions{T, TKey, TColumnKey}.HeaderRow"/> give one.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the nodes apart in the whole tree.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key, which tells the columns apart.</typeparam>
    /// <param name="roots">The nodes at the top, in their order.</param>
    /// <param name="key">The function that gives an item's key; the keys of the nodes differ, and a node whose key came before is left
    /// out with the nodes below it, as in a tree.</param>
    /// <param name="children">The function that gives a node's children; the tree table calls it once for a node, when the node is
    /// first opened, and follows the list it returns.</param>
    /// <param name="hasChildren">Whether a node has children before they are read, so that it shows as one that opens.</param>
    /// <param name="expanded">The keys of the open nodes, which the app keeps; the tree table writes a new set when a node opens or
    /// closes, as a tree does. Either list of nodes may be a <see cref="ListSignal{T, TKey}"/>, whose splices replace only the rows of
    /// the nodes they change.</param>
    /// <param name="columns">The columns, in their order across; the keys of the columns differ.</param>
    /// <param name="selection">The selection, whose mode the tree table follows.</param>
    /// <param name="textOf">The text of an item, which typing finds it by and which names a node assistive technology reads when its
    /// row is not made; it returns a text the item keeps.</param>
    /// <param name="options">The expander column and what makes its disclosure, how the columns change width, the column menu,
    /// invoking, and how the rows are made; the defaults when <see langword="null"/>.</param>
    /// <returns>The tree table's root, which holds the header and the box of the rows.</returns>
    /// <exception cref="ArgumentException">The options give <see cref="TableOptions{T, TKey, TColumnKey}.TextOf"/>: the tree table
    /// takes the text from <paramref name="textOf"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope. A change of the
    /// nodes that names a key twice is reported to <see cref="ErrorReporting"/> with this type, once for the change, as in a
    /// tree.</exception>
    public static Element TreeTable<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> expanded,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        Func<T, string> textOf,
        TableOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(hasChildren);
        ArgumentNullException.ThrowIfNull(expanded);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(textOf);
        options ??= new TableOptions<T, TKey, TColumnKey>();
        if (options.TextOf is not null)
        {
            throw new ArgumentException("A tree table finds its rows by the text of textOf; its options give no TextOf.", nameof(options));
        }

        RequireScope(nameof(TreeTable));
        return new TreeTableState<T, TKey, TColumnKey>(
            roots,
            key,
            children,
            hasChildren,
            expanded,
            columns,
            selection,
            textOf,
            options
        ).BuildTreeTable();
    }

    // One tree table: a tree whose rows hold the cells of the columns' range, with the columns (TableGrid) around its box.
    private sealed class TreeTableState<T, TKey, TColumnKey>(
        IReadOnlySignal<IReadOnlyList<T>> roots,
        Func<T, TKey> key,
        Func<T, IReadOnlySignal<IReadOnlyList<T>>> children,
        Func<T, bool> hasChildren,
        Signal<IReadOnlySet<TKey>> expanded,
        IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        Func<T, string> textOf,
        TableOptions<T, TKey, TColumnKey> options
    ) : TreeState<T, TKey>(roots, key, children, hasChildren, expanded, selection, textOf, NoLook, TreeOptionsOf(options))
        where TKey : notnull
        where TColumnKey : notnull
    {
        private static readonly EqualityComparer<TColumnKey> ColumnKeys = EqualityComparer<TColumnKey>.Default;

        private readonly TableGrid<T, TKey, TColumnKey> _grid = new(columns, options);
        private readonly IReadOnlySignal<IReadOnlyList<TableColumn<T, TColumnKey>>> _columns = columns;
        private readonly Func<TreeRowLook<T>, Element>? _expander = options.Expander;
        private readonly ColumnChoice<TColumnKey> _expanderColumn = options.ExpanderColumn;

        // The list of columns the expander column was found in, and its key there; none for a list with no column.
        private IReadOnlyList<TableColumn<T, TColumnKey>>? _expanderFor;
        private TColumnKey _expanderKey = default!;
        private bool _hasExpander;

        public Element BuildTreeTable() => _grid.Build(this, BuildTree, TreeGridInfo, RowCount);

        // The number of rows: the shown nodes' (reading them records a read of the rows).
        private int RowCount() => Items.Get().Count;

        // The tree grid's role, whether many rows can be selected, and how many rows (the shown nodes) and columns it has.
        private AccessibilityInfo TreeGridInfo(int rows, int count) =>
            new()
            {
                Role = SemanticsRole.TreeGrid,
                States = Mode is SelectionMode.Multiple or SelectionMode.Extended ? SemanticsStates.Multiselectable : SemanticsStates.None,
                Table = new SemanticsTable { RowCount = rows, ColumnCount = count },
            };

        // The rows' box scrolls down and across; the rows run down.
        protected override Element MakeBox() => TableGrid<T, TKey, TColumnKey>.MakeBox();

        // The box of the rows is a row group under the tree grid's root, which holds the header and the box; the box holds the
        // roots' count and the roots' rows (row AX9).
        protected override AccessibilityInfo ListInfo() => Roles.RowGroup;

        // A node's row is a row of the tree grid, with the level, the selection, and the open state of a tree's item.
        protected override SemanticsRole ItemRole => SemanticsRole.Row;

        // A row holds the cells of the columns' range; the expander column's cell is told apart from the same column's cell made while
        // another column was the expander, so that a change of the expander column makes the two columns' cells again.
        protected override Element MakeTreeRow(RowState state, TreeRowLook<T> look) =>
            _grid.NameRow(
                _grid.LookRow(
                    Box().VirtualCells(_grid.Cells, _columns, CellKeyOf, column => MakeCell(column, state, look)),
                    state.Key,
                    look.Item,
                    look.IsSelected
                ),
                state.Key,
                look.Item
            );

        // A row is the tree's row with the name TableOptions.RowName gives it, as a table's row (TableGrid.NameRow).
        protected override AccessibilityInfo RowInfo(TKey k, bool selected) => _grid.NamedInfo(k, base.RowInfo(k, selected));

        private CellKey CellKeyOf(TableColumn<T, TColumnKey> column) => new(column.Key, _expander is not null && IsExpander(column.Key));

        // A column's cell; the expander column's starts with the part the expander makes, whose disclosure is the row's.
        private Element MakeCell(IReadOnlySignal<TableColumn<T, TColumnKey>> column, RowState state, TreeRowLook<T> look)
        {
            TColumnKey columnKey = column.Get().Key;
            if (_expander is not { } expander || !IsExpander(columnKey))
            {
                return _grid.MakeCell(column, look.Item);
            }

            Element content = _grid.MadeCell(column, look.Item);
            Element before = MakeMarked(state, expander, look);
            ErrorNode.Verify(Tree, before, "The part a tree table's expander makes must be a node of the same window with no parent.");
            return _grid.MarkCell(_grid.LookCell(content, before, columnKey), columnKey);
        }

        // Whether a column is the expander column: the chosen one while a column has its key, else the first. It is read where the
        // columns are read already: in the rows' cells, which follow them.
        private bool IsExpander(TColumnKey columnKey)
        {
            IReadOnlyList<TableColumn<T, TColumnKey>> list = _columns.Get();
            if (!ReferenceEquals(list, _expanderFor))
            {
                _expanderFor = list;
                (_expanderKey, _hasExpander) =
                    _expanderColumn.IsChosen && _grid.IndexOfColumn(_expanderColumn.Key, list) >= 0 ? (_expanderColumn.Key, true)
                    : list.Count > 0 ? (list[0].Key, true)
                    : (default!, false);
            }

            return _hasExpander && ColumnKeys.Equals(columnKey, _expanderKey);
        }

        // The tree table's settings as a tree's: the rows run down, and the box takes the table's scroll bars.
        private static TreeOptions<T, TKey> TreeOptionsOf(TableOptions<T, TKey, TColumnKey> options) =>
            new()
            {
                OnInvoke = options.OnInvoke,
                Virtual = (options.Virtual ?? new VirtualOptions()) with { Axis = ScrollAxis.Vertical },
                ScrollBars = options.ScrollBars,
            };

        // The look of a row is the tree table's own (MakeTreeRow).
        private static Element NoLook(TreeRowLook<T> look) => throw new UnreachableException();

        // A cell's key in its row: its column's key, and whether the column was the expander column when the cell was made.
        private readonly struct CellKey(TColumnKey key, bool isExpander) : IEquatable<CellKey>
        {
            public TColumnKey Key { get; } = key;

            public bool IsExpander { get; } = isExpander;

            public bool Equals(CellKey other) => IsExpander == other.IsExpander && ColumnKeys.Equals(Key, other.Key);

            public override bool Equals(object? obj) => obj is CellKey other && Equals(other);

            public override int GetHashCode() => ColumnKeys.GetHashCode(Key);
        }
    }
}
