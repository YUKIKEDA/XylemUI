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
        var view = new GroupView<T, TKey, TGroupKey>(items, key, group, isExpanded);
        var state = new GroupedDataGridState<T, TKey, TColumnKey, TGroupKey>(
            items,
            key,
            columns,
            selection,
            view,
            options ?? new DataGridOptions<T, TKey, TColumnKey>()
        );
        _ = state.From(view.Visible);
        view.Start();
        return state.BuildGrid();
    }

    // A data grid whose rows are in groups. Its list's items are the rows of the open groups in the lines' order, a list signal, so
    // that a closed group's rows leave the selection as any row that goes does (round 1's question 3), Ctrl+A selects the rows that
    // show, and a toggle is a splice of the rows it shows or hides; its list's rows are the lines, headers included, and the headers
    // take the focus as a tree's nodes do.
    private sealed class GroupedDataGridState<T, TKey, TColumnKey, TGroupKey> : DataGridState<T, TKey, TColumnKey>
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        private readonly GroupView<T, TKey, TGroupKey> _view;
        private readonly Func<T, TKey> _key;

        public GroupedDataGridState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            GroupView<T, TKey, TGroupKey> view,
            DataGridOptions<T, TKey, TColumnKey> options
        )
            : base(items, key, columns, selection, options, view.Of)
        {
            _view = view;
            _key = key;
        }

        protected override bool HeadersTakeFocus => true;

        protected override void FocusHeader(int row) => _ = List.FocusIndex(row);

        protected override bool IsHeaderRow(int row) => _view.Lines.IsHeader(row);

        // Ctrl+A selects the rows that show (round 1's question 3): a closed group's rows stay out, also when it opens again.
        protected override void SelectAll(SelectionModel<TKey> selection)
        {
            IReadOnlyList<T> shown = ItemsRead;
            if (shown.Count > 0)
            {
                selection.SelectRange(shown, _key, 0, shown.Count - 1);
            }
        }

        protected override int RowIndex(int item) => _view.Lines.LineOfItem(item);

        protected override int ItemIndex(int row, int step)
        {
            DataGridGroupRows<T, TGroupKey> lines = _view.Lines;
            for (int at = row; at >= 0 && at < lines.Count; at += step)
            {
                if (lines.ItemOfLine(at) is int item and >= 0)
                {
                    return item;
                }
            }

            return -1;
        }

        protected override void Fill(Element box, VirtualListState list) => _ = box.VirtualFor(_view.LineList, MakeLine, list, RowOptions);

        private Element MakeLine(IReadOnlySignal<GroupLine<T, TKey, TGroupKey>> line)
        {
            GroupLine<T, TKey, TGroupKey> first = line.Get();
            if (!first.Key.IsHeader)
            {
                return MakeRow(Computed.Create(() => line.Get().Item));
            }

            // The header's look, its keys, and its place for assistive technology come with the public form (Issue #2361).
            Element content = Elements.Text(first.Key.Group.ToString() ?? string.Empty);
            return Box(content).LabelledBy(content).Focusable();
        }
    }

    // A line of a grid with groups: a header's key, or a row's key with its row.
    private readonly struct GroupLine<T, TKey, TGroupKey>(DataGridLineKey<TKey, TGroupKey> key, T item) : IEquatable<GroupLine<T, TKey, TGroupKey>>
        where TKey : notnull
        where TGroupKey : notnull
    {
        public DataGridLineKey<TKey, TGroupKey> Key { get; } = key;

        public T Item { get; } = item;

        public bool Equals(GroupLine<T, TKey, TGroupKey> other) => Key.Equals(other.Key) && EqualityComparer<T>.Default.Equals(Item, other.Item);

        public override bool Equals(object? obj) => obj is GroupLine<T, TKey, TGroupKey> other && Equals(other);

        public override int GetHashCode() => Key.GetHashCode();
    }

    // The rows of a grid's open groups, from the rows the grid shows (sorted, and later filtered), as two list signals: the rows of
    // the open groups, which are the list's items, and the lines, which are its rows. A change of the shown rows or of the items
    // makes both again, in proportion to the rows; a change of the open groups alone opens or closes each group that changed in
    // place, a splice of its rows, in proportion to the groups and to the rows that come or go.
    private sealed class GroupView<T, TKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<T, TGroupKey> group,
        IReadOnlySignal<Func<TGroupKey, bool>> isExpanded
    )
        where TKey : notnull
        where TGroupKey : notnull
    {
        private IReadOnlySignal<IReadOnlyList<T>>? _shown;
        private IReadOnlyList<T>? _readRows;
        private IReadOnlyList<T>? _readItems;
        private ulong _rowsVersion;
        private ulong _itemsVersion;
        private T[] _rowBuffer = [];
        private GroupLine<T, TKey, TGroupKey>[] _lineBuffer = [];

        public ListSignal<T, TKey> Visible { get; } = Signal.CreateList<T, TKey>([], key);

        public ListSignal<GroupLine<T, TKey, TGroupKey>, DataGridLineKey<TKey, TGroupKey>> LineList { get; } =
            Signal.CreateList<GroupLine<T, TKey, TGroupKey>, DataGridLineKey<TKey, TGroupKey>>([], static line => line.Key);

        public DataGridGroupRows<T, TGroupKey> Lines { get; private set; } = DataGridGroupRows<T, TGroupKey>.Of([], [], group, static _ => true);

        // The grid's list reads the rows of the open groups, from the shown rows.
        public ListSignal<T, TKey> Of(IReadOnlySignal<IReadOnlyList<T>> shown)
        {
            _shown = shown;
            return Visible;
        }

        public void Start() => _ = Effect.Create(Follow);

        private void Follow()
        {
            IReadOnlyList<T> all = items.Get();
            IReadOnlyList<T> rows = _shown!.Get();
            Func<TGroupKey, bool> open = isExpanded.Get();
            if (
                ReferenceEquals(rows, _readRows)
                && ReferenceEquals(all, _readItems)
                && VersionOf(_shown) == _rowsVersion
                && VersionOf(items) == _itemsVersion
            )
            {
                Toggle(rows, open);
                return;
            }

            (_readRows, _readItems, _rowsVersion, _itemsVersion) = (rows, all, VersionOf(_shown), VersionOf(items));
            DataGridGroupRows<T, TGroupKey> lines = DataGridGroupRows<T, TGroupKey>.Of(all, rows, group, open);
            Lines = lines;
            var visible = new T[lines.ItemCount];
            var made = new GroupLine<T, TKey, TGroupKey>[lines.Count];
            int item = 0;
            for (int g = 0; g < lines.GroupCount; g++)
            {
                int header = lines.HeaderOf(g);
                made[header] = new(DataGridLineKey<TKey, TGroupKey>.OfHeader(lines.KeyOf(g)), default!);
                if (!lines.IsExpanded(g))
                {
                    continue;
                }

                for (int place = 0; place < lines.CountOf(g); place++)
                {
                    T row = rows[lines.RowIn(g, place)];
                    visible[item++] = row;
                    made[header + 1 + place] = new(DataGridLineKey<TKey, TGroupKey>.OfRow(key(row)), row);
                }
            }

            Visible.Set(visible);
            LineList.Set(made);
        }

        // Opens or closes each group whose state changed: its rows leave both lists or come back at their places.
        private void Toggle(IReadOnlyList<T> rows, Func<TGroupKey, bool> open)
        {
            DataGridGroupRows<T, TGroupKey> lines = Lines;
            for (int g = 0; g < lines.GroupCount; g++)
            {
                bool expanded = open(lines.KeyOf(g));
                if (!lines.SetExpanded(g, expanded))
                {
                    continue;
                }

                int item = lines.ItemStartOf(g);
                int header = lines.HeaderOf(g);
                int count = lines.CountOf(g);
                if (!expanded)
                {
                    Visible.Splice(item, count, []);
                    LineList.Splice(header + 1, count, []);
                    continue;
                }

                if (_rowBuffer.Length < count)
                {
                    _rowBuffer = new T[count];
                    _lineBuffer = new GroupLine<T, TKey, TGroupKey>[count];
                }

                for (int place = 0; place < count; place++)
                {
                    T row = rows[lines.RowIn(g, place)];
                    _rowBuffer[place] = row;
                    _lineBuffer[place] = new(DataGridLineKey<TKey, TGroupKey>.OfRow(key(row)), row);
                }

                Visible.Splice(item, 0, _rowBuffer.AsSpan(0, count));
                LineList.Splice(header + 1, 0, _lineBuffer.AsSpan(0, count));
                Array.Clear(_rowBuffer, 0, count);
                Array.Clear(_lineBuffer, 0, count);
            }
        }

        private static ulong VersionOf(IReadOnlySignal<IReadOnlyList<T>> signal) => signal is ReactiveNode node ? node.Version : 0;
    }
}
