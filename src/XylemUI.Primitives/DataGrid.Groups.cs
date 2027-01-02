using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The data grid with row groups (design §13.1, "行のグループの形").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a data grid whose rows are in groups (row DG1e), as the public form will make it: the key of a row's group, and
    /// whether a group's key is open.
    /// </summary>
    /// <typeparam name="T">The type of a row.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The rows.</param>
    /// <param name="key">Gives a row's key.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="selection">The selection of the rows.</param>
    /// <param name="group">Gives a row's group's key.</param>
    /// <param name="isExpanded">Whether a group is open.</param>
    /// <param name="options">The grid's options.</param>
    /// <returns>The grid.</returns>
    internal static Element GroupedDataGrid<T, TKey, TColumnKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        Func<T, TGroupKey> group,
        IReadOnlySignal<Func<TGroupKey, bool>> isExpanded,
        DataGridOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(isExpanded);
        RequireScope(nameof(DataGrid));
        return new GroupedDataGridState<T, TKey, TColumnKey, TGroupKey>(
            items,
            key,
            columns,
            selection,
            new GroupView<T, TGroupKey>(items, group, isExpanded),
            options ?? new DataGridOptions<T, TKey, TColumnKey>()
        ).BuildGrid();
    }

    // A data grid whose rows are in groups. Its list's items are the rows of the open groups in the lines' order, so that a closed
    // group's rows leave the selection as any row that goes does (round 1's question 3) and Ctrl+A selects the rows that show; its
    // list's rows are the lines, headers included, and the headers take the focus as a tree's nodes do.
    private sealed class GroupedDataGridState<T, TKey, TColumnKey, TGroupKey> : DataGridState<T, TKey, TColumnKey>
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        private readonly Signal<IReadOnlyList<Line>> _lines = Signal.Create<IReadOnlyList<Line>>(Array.Empty<Line>());
        private readonly Func<T, TKey> _key;
        private IDataGridGroupLines<TGroupKey> _groups;

        public GroupedDataGridState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            GroupView<T, TGroupKey> view,
            DataGridOptions<T, TKey, TColumnKey> options
        )
            : base(items, key, columns, selection, options, view.Of)
        {
            _key = key;
            _groups = view.Empty;
        }

        protected override bool HeadersTakeFocus => true;

        protected override void FocusHeader(int row) => _ = List.FocusIndex(row);

        protected override bool IsHeaderRow(int row) => _groups.IsHeader(row);

        // Ctrl+A selects the rows that show (round 1's question 3): a closed group's rows stay out, also when it opens again.
        protected override void SelectAll(SelectionModel<TKey> selection)
        {
            IReadOnlyList<T> shown = ItemsRead;
            if (shown.Count > 0)
            {
                selection.SelectRange(shown, _key, 0, shown.Count - 1);
            }
        }

        protected override int RowIndex(int item) => _groups.LineOfItem(item);

        protected override int ItemIndex(int row, int step)
        {
            for (int at = row; at >= 0 && at < _groups.Count; at += step)
            {
                if (_groups.ItemOfLine(at) is int item and >= 0)
                {
                    return item;
                }
            }

            return -1;
        }

        // The list takes the rows of the open groups: their lines, headers included, are the virtualized rows.
        protected override void TakeItems(IReadOnlyList<T> list)
        {
            var shown = (VisibleRows<T, TGroupKey>)list;
            IDataGridGroupLines<TGroupKey> groups = shown.Lines;
            var lines = new Line[groups.Count];
            for (int line = 0; line < lines.Length; line++)
            {
                int item = groups.ItemOfLine(line);
                lines[line] =
                    item < 0
                        ? new Line(DataGridLineKey<TKey, TGroupKey>.OfHeader(groups.KeyOf(groups.GroupOf(line))), default!)
                        : new Line(DataGridLineKey<TKey, TGroupKey>.OfRow(_key(shown[item])), shown[item]);
            }

            _groups = groups;
            _lines.Set(lines);
        }

        protected override void Fill(Element box, VirtualListState list) =>
            _ = box.VirtualFor(_lines, static line => line.Key, MakeLine, list, RowOptions);

        private Element MakeLine(IReadOnlySignal<Line> line)
        {
            Line first = line.Get();
            if (!first.Key.IsHeader)
            {
                return MakeRow(Computed.Create(() => line.Get().Item));
            }

            // The header's look, its keys, and its place for assistive technology come with the public form (Issue #2361).
            Element content = Elements.Text(first.Key.Group.ToString() ?? string.Empty);
            return Box(content).LabelledBy(content).Focusable();
        }

        // A line of the list: a header's key, or a row's key with its row.
        private readonly struct Line(DataGridLineKey<TKey, TGroupKey> key, T item) : IEquatable<Line>
        {
            public DataGridLineKey<TKey, TGroupKey> Key { get; } = key;

            public T Item { get; } = item;

            public bool Equals(Line other) => Key.Equals(other.Key) && EqualityComparer<T>.Default.Equals(Item, other.Item);

            public override bool Equals(object? obj) => obj is Line other && Equals(other);

            public override int GetHashCode() => Key.GetHashCode();
        }
    }

    // The rows of a grid's open groups, from the rows the grid shows (sorted, and later filtered): the lines are made again for each
    // change of the shown rows, of the items, and of the open groups.
    private sealed class GroupView<T, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TGroupKey> group,
        IReadOnlySignal<Func<TGroupKey, bool>> isExpanded
    )
        where TGroupKey : notnull
    {
        public IDataGridGroupLines<TGroupKey> Empty { get; } = DataGridGroupRows<T, TGroupKey>.Of([], [], group, static _ => true);

        public Computed<IReadOnlyList<T>> Of(IReadOnlySignal<IReadOnlyList<T>> shown) =>
            Computed.Create<IReadOnlyList<T>>(() =>
            {
                IReadOnlyList<T> rows = shown.Get();
                var lines = DataGridGroupRows<T, TGroupKey>.Of(items.Get(), rows, group, isExpanded.Get());
                return new VisibleRows<T, TGroupKey>(lines, rows);
            });
    }

    // The rows of the open groups, in the lines' order, over the shown rows, with the lines they come from.
    private sealed class VisibleRows<T, TGroupKey>(DataGridGroupRows<T, TGroupKey> lines, IReadOnlyList<T> shown) : IReadOnlyList<T>
        where TGroupKey : notnull
    {
        public IDataGridGroupLines<TGroupKey> Lines => lines;

        public int Count => lines.ItemCount;

        public T this[int index] => shown[lines.RowOfItem(index)];

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
