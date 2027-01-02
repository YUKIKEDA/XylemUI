using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The data grid with row groups (design §13.1, "行のグループの形").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a data grid whose rows are in groups (design §13.1, "行のグループの形"): a header before each group's rows, which opens
    /// and closes it. The grid is <see cref="DataGrid{T, TKey, TColumnKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>
    /// with its sorted and filtered rows in the groups: the groups come in the order of their first rows, and a closed group's rows
    /// leave the selection as a row that goes does. A header takes the focus as a tree's node does: → opens it, ← closes it, Enter
    /// and Space toggle it, and * opens every group (<see cref="PrimitiveKeyBindings.DataGridGroupHeaderContext"/>).
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The rows.</param>
    /// <param name="key">Gives a row's key.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="selection">The selection of the rows.</param>
    /// <param name="groups">How the rows go in groups.</param>
    /// <param name="options">The grid's options.</param>
    /// <returns>The grid.</returns>
    public static Element DataGrid<T, TKey, TColumnKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridGroups<T, TGroupKey> groups,
        DataGridOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        return GroupedDataGrid(items, key, columns, selection, groups, options);
    }

    /// <summary>
    /// Makes a data grid whose rows are in groups from a list signal of the rows, whose keys are the list's (design §13.1,
    /// "行のグループの形"). It is
    /// <see cref="DataGrid{T, TKey, TColumnKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, IReadOnlySignal{IReadOnlyList{IDataGridColumn{T, TColumnKey}}}, SelectionModel{TKey}, DataGridGroups{T, TGroupKey}, DataGridOptions{T, TKey, TColumnKey}?)"/>
    /// otherwise.
    /// </summary>
    /// <typeparam name="T">The type of a row's item.</typeparam>
    /// <typeparam name="TKey">The type of a row's key.</typeparam>
    /// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
    /// <param name="items">The rows, with their keys.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="selection">The selection of the rows.</param>
    /// <param name="groups">How the rows go in groups.</param>
    /// <param name="options">The grid's options.</param>
    /// <returns>The grid.</returns>
    public static Element DataGrid<T, TKey, TColumnKey, TGroupKey>(
        ListSignal<T, TKey> items,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridGroups<T, TGroupKey> groups,
        DataGridOptions<T, TKey, TColumnKey>? options = null
    )
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        return GroupedDataGrid(items, items.Key, columns, selection, groups, options);
    }

    private static Element GroupedDataGrid<T, TKey, TColumnKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
        SelectionModel<TKey> selection,
        DataGridGroups<T, TGroupKey> groups,
        DataGridOptions<T, TKey, TColumnKey>? options
    )
        where TKey : notnull
        where TColumnKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(groups.Key);
        RequireScope(nameof(DataGrid));
        Signal<DataGridGroupState<TGroupKey>> groupState = groups.State ?? Signal.Create(DataGridGroupState<TGroupKey>.AllExpanded);
        var view = new GroupView<T, TKey, TGroupKey>(items, key, groups.Key, groupState);
        var state = new GroupedDataGridState<T, TKey, TColumnKey, TGroupKey>(
            items,
            key,
            columns,
            selection,
            view,
            groups,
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
        private readonly DataGridGroups<T, TGroupKey> _groups;

        // Whether the group closing holds the current row, and whether the focus that comes in now is a header's.
        private bool _closingCurrent;
        private bool _headerFocused;

        public GroupedDataGridState(
            IReadOnlySignal<IReadOnlyList<T>> items,
            Func<T, TKey> key,
            IReadOnlySignal<IReadOnlyList<IDataGridColumn<T, TColumnKey>>> columns,
            SelectionModel<TKey> selection,
            GroupView<T, TKey, TGroupKey> view,
            DataGridGroups<T, TGroupKey> groups,
            DataGridOptions<T, TKey, TColumnKey> options
        )
            : base(items, key, columns, selection, options, view.Of)
        {
            _view = view;
            _key = key;
            _groups = groups;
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

        protected override void Fill(Element box, VirtualListState list)
        {
            _view.Closing = Closing;
            _view.Closed = Closed;
            VirtualOptions? options = _groups.StickyHeaders ? (RowOptions ?? new VirtualOptions()) with { StickyParent = HeaderOfLine } : RowOptions;
            _ = box.VirtualFor(_view.LineList, MakeLine, list, options).On(FocusEventKind.FocusIn, EventPhase.Bubble, LineFocused);
        }

        private Element MakeLine(IReadOnlySignal<GroupLine<T, TKey, TGroupKey>> line)
        {
            GroupLine<T, TKey, TGroupKey> first = line.Get();
            if (!first.Key.IsHeader)
            {
                return MakeRow(new LineItem<T, TKey, TGroupKey>(line));
            }

            // The header's content, made again when what it shows changes; the band, the mark, and the header's place for assistive
            // technology come with the grid's look (Issue #2361).
            TGroupKey group = first.Key.Group;
            Computed<IReadOnlyList<DataGridGroupLook<TGroupKey>>> look = Computed.Create<IReadOnlyList<DataGridGroupLook<TGroupKey>>>(() =>
                [LookOf(group)]
            );
            Element content = Box().For(look, static l => l, shown => MakeHeader(shown.Get()));
            Element header = Box(content).LabelledBy(content).Focusable().KeyContext(PrimitiveKeyBindings.DataGridGroupHeaderContext);
            NodeHandle node = header.Node;
            return header
                .OnActionsOf<DataGridAction>((in ActionEvent<DataGridAction> e) => ActOnHeader(group, e))
                .OnActionsOf<ListAction>((in ActionEvent<ListAction> e) => MoveFromHeader(group, e))
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) =>
                {
                    if (e.TargetNode == node)
                    {
                        _headerFocused = true;
                        OnHeader();
                    }
                });
        }

        // What a group's header shows: its text, how many of the shown rows it holds, and whether it is open.
        private DataGridGroupLook<TGroupKey> LookOf(TGroupKey group)
        {
            int count = _view.CountOf(group);
            bool expanded = _view.State.Get().IsExpanded(group);
            string text = _groups.Text is { } textOf ? textOf(group) : group.ToString() ?? string.Empty;
            return new DataGridGroupLook<TGroupKey>(group, text, count, expanded);
        }

        // The content of a header: the app's, or the group's text.
        private Element MakeHeader(DataGridGroupLook<TGroupKey> look)
        {
            if (_groups.Header is not { } header)
            {
                return Elements.Text(look.Text);
            }

            Element made = header(look);
            ErrorNode.Verify(Tree, made, "The header a data grid's groups make must be a node of the same tree with no parent.");
            return made;
        }

        // The line of the header of a line's group, which stays at the top while the group's rows scroll; none for a header.
        private int HeaderOfLine(int line)
        {
            DataGridGroupRows<T, TGroupKey> lines = _view.Lines;
            return line >= lines.Count || lines.IsHeader(line) ? -1 : lines.HeaderOf(lines.GroupOf(line));
        }

        // A header took the focus: it is the current line.
        private void OnHeader()
        {
            // While a header is the current line, the grid has no current cell; the column it had stays for the row the focus goes to.
            OnGroupHeader = true;
            CurrentRowChanged();
        }

        // A line took the focus, one handler for the box rather than one for each row: after a header, a row is the current line
        // again, at the column the grid kept. The header's own handler, which comes first, marks its focus.
        private void LineFocused(in FocusEvent e)
        {
            if (_headerFocused)
            {
                _headerFocused = false;
            }
            else if (OnGroupHeader && e.TargetNode != BoxNode)
            {
                OnGroupHeader = false;
                CurrentRowChanged();
            }
        }

        // A header's line now.
        private int HeaderLine(TGroupKey group) => _view.LineList.IndexOf(DataGridLineKey<TKey, TGroupKey>.OfHeader(group));

        // A group's keys on its header (design §13.1, "行のグループの形"): the arrows across open and close it as a tree's node, and
        // the right arrow on an open group goes to its first row; Enter and Space toggle it; * opens every group.
        private void ActOnHeader(TGroupKey group, in ActionEvent<DataGridAction> e)
        {
            int line = HeaderLine(group);
            if (line < 0)
            {
                e.Propagate();
                return;
            }

            DataGridGroupRows<T, TGroupKey> lines = _view.Lines;
            bool open = lines.IsExpanded(lines.GroupOf(line));
            switch (e.Action.Step)
            {
                case DataGridStep.ExpandGroup when open:
                    if (line + 1 < lines.Count && lines.ItemOfLine(line + 1) is int first and >= 0)
                    {
                        MoveTo(first, first, extend: false, keep: false);
                    }

                    return;
                case DataGridStep.ExpandGroup:
                    _view.SetExpanded(group, true);
                    return;
                case DataGridStep.CollapseGroup:
                    _view.SetExpanded(group, false);
                    return;
                case DataGridStep.ToggleGroup:
                    _view.SetExpanded(group, !open);
                    return;
                case DataGridStep.ExpandAllGroups:
                    _view.State.Set(DataGridGroupState<TGroupKey>.AllExpanded);
                    return;
                default:
                    e.Propagate();
                    return;
            }
        }

        // The moves along the lines from a header, as from a row: to the line before or after it, the first or the last line, or a
        // page's length away; a header stops them as a tree's node does.
        private void MoveFromHeader(TGroupKey group, in ActionEvent<ListAction> e)
        {
            int line = HeaderLine(group);
            DataGridGroupRows<T, TGroupKey> lines = _view.Lines;
            if (line < 0)
            {
                e.Propagate();
                return;
            }

            int target;
            switch (e.Action.Step)
            {
                case ListStep.Previous:
                    target = line - 1;
                    break;
                case ListStep.Next:
                    target = line + 1;
                    break;
                case ListStep.First:
                    target = 0;
                    break;
                case ListStep.Last:
                    target = lines.Count - 1;
                    break;
                case ListStep.PageUp or ListStep.PageDown:
                    float viewport = Tree.Nodes.GetRef(BoxNode).Layout.Rect.Height;
                    float position = List.PositionOf(line) + (e.Action.Step == ListStep.PageUp ? -viewport : viewport);
                    target = Math.Clamp(List.IndexAt(position), 0, lines.Count - 1);
                    break;
                case ListStep.SelectAll when Mode is SelectionMode.Multiple or SelectionMode.Extended:
                    SelectAll(Selection);
                    return;
                default:
                    e.Propagate();
                    return;
            }

            if (target < 0 || target >= lines.Count || target == line)
            {
                return;
            }

            if (lines.ItemOfLine(target) is int item and >= 0)
            {
                MoveTo(item, item, e.Action.Extend, e.Action.Keep);
            }
            else
            {
                FocusHeader(target);
            }
        }

        // A group closes: when it holds the current row, its header becomes the current line once the rows went.
        private void Closing(int start, int count)
        {
            _closingCurrent = !OnGroupHeader && TryCurrentRow(out TKey k) && TryIndexOf(k, out int at) && at >= start && at < start + count;
        }

        private void Closed(int line)
        {
            if (!_closingCurrent)
            {
                return;
            }

            _closingCurrent = false;
            bool focused = FocusWithin();
            OnHeader();
            if (focused)
            {
                FocusHeader(line);
            }
        }

        // Whether the focus is in the grid's rows.
        private bool FocusWithin()
        {
            NodeHandle box = BoxNode;
            for (NodeHandle at = Tree.WindowOfPart(box).Focus.Focused; !at.IsNone; at = Tree.Nodes.GetRef(at).Parent)
            {
                if (at == box)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // A row's item, read through its line's signal, which a reader then follows: no computation of its own for each row made.
    private sealed class LineItem<T, TKey, TGroupKey>(IReadOnlySignal<GroupLine<T, TKey, TGroupKey>> line) : IReadOnlySignal<T>
        where TKey : notnull
        where TGroupKey : notnull
    {
        public T Get() => line.Get().Item;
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
        Signal<DataGridGroupState<TGroupKey>> state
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

        public Signal<DataGridGroupState<TGroupKey>> State => state;

        // Told before a group's rows leave, with its first item and its count; and after, with its header's line.
        public Action<int, int>? Closing { get; set; }

        public Action<int>? Closed { get; set; }

        public DataGridGroupRows<T, TGroupKey> Lines { get; private set; } = DataGridGroupRows<T, TGroupKey>.Of([], [], group, static _ => true);

        // The groups by their keys, made again with the lines; the signal tells the headers that their counts may have changed.
        private readonly Dictionary<TGroupKey, int> _groupOf = [];
        private readonly Signal<int> _made = Signal.Create(0);

        // How many of the shown rows a group holds, open or closed; 0 for a group with no rows.
        public int CountOf(TGroupKey key)
        {
            _ = _made.Get();
            return _groupOf.TryGetValue(key, out int g) ? Lines.CountOf(g) : 0;
        }

        // The grid's list reads the rows of the open groups, from the shown rows.
        public ListSignal<T, TKey> Of(IReadOnlySignal<IReadOnlyList<T>> shown)
        {
            _shown = shown;
            return Visible;
        }

        public void Start() => _ = Effect.Create(Follow);

        // Opens or closes a group, as its header's keys do.
        public void SetExpanded(TGroupKey key, bool expanded) => state.Set(state.Peek().With(key, expanded));

        private void Follow()
        {
            IReadOnlyList<T> all = items.Get();
            IReadOnlyList<T> rows = _shown!.Get();
            DataGridGroupState<TGroupKey> open = state.Get();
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
            DataGridGroupRows<T, TGroupKey> lines = DataGridGroupRows<T, TGroupKey>.Of(all, rows, group, open.IsExpanded);
            Lines = lines;
            _groupOf.Clear();
            for (int g = 0; g < lines.GroupCount; g++)
            {
                _groupOf[lines.KeyOf(g)] = g;
            }

            _made.Set(_made.Peek() + 1);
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
        private void Toggle(IReadOnlyList<T> rows, DataGridGroupState<TGroupKey> open)
        {
            DataGridGroupRows<T, TGroupKey> lines = Lines;
            for (int g = 0; g < lines.GroupCount; g++)
            {
                TGroupKey groupKey = lines.KeyOf(g);
                bool expanded = open.IsExpanded(groupKey);
                if (lines.IsExpanded(g) == expanded)
                {
                    continue;
                }

                if (!expanded)
                {
                    Closing?.Invoke(lines.ItemStartOf(g), lines.CountOf(g));
                }

                _ = lines.SetExpanded(g, expanded);

                int item = lines.ItemStartOf(g);
                int header = lines.HeaderOf(g);
                int count = lines.CountOf(g);
                if (!expanded)
                {
                    Visible.Splice(item, count, []);
                    LineList.Splice(header + 1, count, []);
                    Closed?.Invoke(header);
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
