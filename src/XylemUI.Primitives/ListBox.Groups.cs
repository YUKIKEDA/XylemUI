using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The list box with groups (design §13.1, "The list and data group", "Group headers").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a list box whose items are in groups, each under a header (design §13.1, "Group headers"): a header is a row of the
    /// list that takes no focus and cannot be selected, and the keys, the selection, and Control+A pass over it. Items next to each
    /// other with the same group's key are one group, in the order of the items. While
    /// <see cref="ListBoxOptions{T, TKey}.StickyGroupHeaders"/> is set, the default, a group's header stays at the start of the viewport
    /// while its rows scroll under it. Assistive technology reads each group as a group named by its header, its items under it, and
    /// an item's place and count within its group. Everything else is as in <see cref="ListBox{T, TKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, ListBoxOptions{T, TKey}?)"/>.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key, which tells the rows apart.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key, which tells the headers apart.</typeparam>
    /// <param name="items">The items, in the order of the list; the items of a group are next to each other.</param>
    /// <param name="key">The function that gives an item's key; the keys of the items differ.</param>
    /// <param name="selection">The selection, whose mode the list follows.</param>
    /// <param name="row">Makes the look of a row; the row is the node it returns, which the list makes take the focus.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the look of a group's header from the group's key; its text names the group.</param>
    /// <param name="options">Which way the list runs, which items can be chosen, how they are found by typing, what invokes them, and
    /// whether the headers stay; the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope. A change of the
    /// items that puts a group's items apart (the group's key again after another group's) is reported to
    /// <see cref="ErrorReporting"/> with this type, once for the change, and each run of the items is shown as a group of its own
    /// under a header of its own.</exception>
    public static Element ListBox<T, TKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        Func<T, TGroupKey> group,
        Func<TGroupKey, Element> groupHeader,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(groupHeader);
        RequireScope(nameof(ListBox));
        return new GroupedListBoxState<T, TKey, TGroupKey>(
            items,
            key,
            selection,
            row,
            group,
            groupHeader,
            options ?? new ListBoxOptions<T, TKey>()
        ).Build();
    }

    /// <summary>
    /// Makes a list box with groups of the items of a list signal, as
    /// <see cref="ListBox{T, TKey, TGroupKey}(IReadOnlySignal{IReadOnlyList{T}}, Func{T, TKey}, SelectionModel{TKey}, Func{ListRowLook{T}, Element}, Func{T, TGroupKey}, Func{TGroupKey, Element}, ListBoxOptions{T, TKey}?)"/>
    /// does, with the list's keys. A splice of the list costs in proportion to the rows it changes: the list maps it to its rows,
    /// headers included, and decides again only the headers next to the changed items (design §13.1, question 21).
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <typeparam name="TKey">The type of an item's key.</typeparam>
    /// <typeparam name="TGroupKey">The type of a group's key, which tells the headers apart.</typeparam>
    /// <param name="items">The items, in the order of the list; the items of a group are next to each other.</param>
    /// <param name="selection">The selection, whose mode the list follows.</param>
    /// <param name="row">Makes the look of a row; the row is the node it returns, which the list makes take the focus.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="groupHeader">Makes the look of a group's header from the group's key; its text names the group.</param>
    /// <param name="options">Which way the list runs, which items can be chosen, how they are found by typing, what invokes them, and
    /// whether the headers stay; the defaults when <see langword="null"/>.</param>
    /// <returns>The list's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope. A splice that
    /// puts a group's items apart is reported to <see cref="ErrorReporting"/> with this type, once for the splice, and each run of
    /// the items is shown as a group of its own under a header of its own.</exception>
    public static Element ListBox<T, TKey, TGroupKey>(
        ListSignal<T, TKey> items,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> row,
        Func<T, TGroupKey> group,
        Func<TGroupKey, Element> groupHeader,
        ListBoxOptions<T, TKey>? options = null
    )
        where TKey : notnull
        where TGroupKey : notnull
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(groupHeader);
        RequireScope(nameof(ListBox));
        return new GroupedListBoxState<T, TKey, TGroupKey>(
            items,
            items.Key,
            selection,
            row,
            group,
            groupHeader,
            options ?? new ListBoxOptions<T, TKey>()
        )
            .FromSpliced(items)
            .Build();
    }

    // A list box with groups: its virtualized rows are the headers and the items in one flat list, each group's header before its
    // items. The list keeps the items' indices as a list without groups does, and maps them to the rows' indices. A property grid's
    // list is one whose rows take no focus.
    private class GroupedListBoxState<T, TKey, TGroupKey>(
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        SelectionModel<TKey> selection,
        Func<ListRowLook<T>, Element> look,
        Func<T, TGroupKey> group,
        Func<TGroupKey, Element> groupHeader,
        ListBoxOptions<T, TKey> settings
    ) : ListBoxState<T, TKey>(items, key, selection, look, settings)
        where TKey : notnull
        where TGroupKey : notnull
    {
        private static readonly EqualityComparer<TGroupKey> Groups = EqualityComparer<TGroupKey>.Default;

        private readonly Signal<IReadOnlyList<Entry>> _entries = Signal.Create<IReadOnlyList<Entry>>(Array.Empty<Entry>());
        private readonly Dictionary<TGroupKey, int> _runs = [];
        private readonly Func<T, TGroupKey> _group = group;

        // With a list signal, the number of headers of each group's key.
        private readonly Dictionary<TGroupKey, int> _headers = [];

        // For each item its row and its group; for each row its item, or -1 for a header; for each group its header's row, its first
        // item, and its number of items.
        private int[] _rowOfItem = [];
        private int[] _groupOfItem = [];
        private int[] _itemOfRow = [];
        private int[] _headerRow = [];
        private int[] _firstItem = [];
        private int[] _groupSize = [];

        // With a list signal: the rows, headers and items, in a list whose counted items are the items (design §13.1, question 21).
        private ListSignal<T, TKey>? _source;
        private ListSignal<Entry, EntryKey>? _rows;
        private bool _split;

        // Takes the items from a list signal and makes the rows: before Build.
        public GroupedListBoxState<T, TKey, TGroupKey> FromSpliced(ListSignal<T, TKey> spliced)
        {
            _ = From(spliced);
            _source = spliced;
            ListSignal<Entry, EntryKey>? rows = null;
            rows = new ListSignal<Entry, EntryKey>(
                static e => e.Key,
                static e => !e.Key.Header,
                k =>
                {
                    // An item's row: its index in the app's list, mapped by the rows' counts (no table of the items' keys of its own).
                    int item = k.Header ? -1 : spliced.IndexOf(k.Item);
                    return item < 0 ? -1 : rows!.IndexOfCounted(item);
                }
            );
            _rows = rows;
            OnSpliced(0, 0, spliced.Count);
            return this;
        }

        protected override void Fill(Element box, VirtualListState list)
        {
            VirtualOptions options = (Settings.Virtual ?? new VirtualOptions()) with
            {
                StickyParent = Settings.StickyGroupHeaders ? HeaderOf : null,
                AccessibleParent = HeaderOf,
                AccessibleItem = static _ => Roles.Group,
                AccessiblePlace = PlaceOf,
                AccessibleCount = CountOf,

                // A grid view's headers take a line of their own (design §13.1, "GridView", G8), in place of the app's FullLine.
                Tiles = Tiles is { } tiles ? tiles with { FullLine = IsHeaderRow } : Settings.Virtual?.Tiles,
            };
            _ = _rows is { } rows
                ? box.VirtualFor(rows, MakeEntry, list, options)
                : box.VirtualFor(_entries, static e => e.Key, MakeEntry, list, options);
        }

        // Maps the splice of the items [start, start + removed) to the rows: from the row of item start (from its header, when one is
        // before it) to the row of the old item start + removed, replaced by the new items' rows with a header before each whose group
        // differs from the item before it, and before the item after them (design §13.1, question 21). It costs in proportion to the
        // removed and inserted rows.
        protected override void OnSpliced(int start, int removed, int inserted)
        {
            ListSignal<Entry, EntryKey> rows = _rows!;
            int rowCount = rows.Count;
            int itemCount = rows.CountedTotal;
            int from = start < itemCount ? rows.IndexOfCounted(start) : rowCount;
            if (from > 0 && rows[from - 1].Key.Header)
            {
                from--;
            }

            int to = start + removed < itemCount ? rows.IndexOfCounted(start + removed) : rowCount;
            if (to > from)
            {
                ListSignal<Entry, EntryKey>.Reader reader = rows.From(from);
                for (int i = from; i < to; i++)
                {
                    if (reader.Next(out Entry entry).Header)
                    {
                        int left = _headers[entry.Group] - 1;
                        if (left == 0)
                        {
                            _ = _headers.Remove(entry.Group);
                        }
                        else
                        {
                            _headers[entry.Group] = left;
                        }
                    }
                }
            }

            _split = false;
            var source = new RowSource(this, start, inserted);
            rows.SpliceFrom(from, to - from, ref source);
            if (_split)
            {
                ReportSplit();
            }
        }

        // A header's row for a group: its key's run is the lowest number no other header of the key holds, so a header keeps its row
        // while the group stays, and two runs of one key (a group put apart) differ.
        private Entry MakeHeader(TGroupKey g)
        {
            int headers = _headers.GetValueOrDefault(g);
            _split |= headers > 0;
            _headers[g] = headers + 1;
            int run = 0;
            while (_rows!.HoldsKey(new EntryKey(default!, g, run, header: true)))
            {
                run++;
            }

            return new Entry(default!, g, new EntryKey(default!, g, run, header: true));
        }

        private static void ReportSplit() =>
            ErrorReporting.Report(
                new InvalidOperationException(
                    "The items of a list box's group are next to each other: a group's key came again after another group's, and its items are shown as a group of their own."
                ),
                ExceptionSource.Effect
            );

        // Takes the items in: their groups, in the order of the items, with a header before each. A run of items with a group's key
        // that came before another group's is a group of its own, under a header of its own, and the change is reported once (the
        // answer to design §13.1's question 27): every item is shown, as WinUI shows two groups of one name as two.
        protected override void TakeItems(IReadOnlyList<T> list)
        {
            if (_rows is not null)
            {
                // The rows follow the list signal's splices where they happen.
                return;
            }

            int count = list.Count;
            int groups = 0;
            bool has = false;
            TGroupKey last = default!;
            for (int i = 0; i < count; i++)
            {
                TGroupKey g = _group(list[i]);
                if (has && Groups.Equals(g, last))
                {
                    continue;
                }

                (last, has) = (g, true);
                groups++;
            }

            var entries = new Entry[count + groups];
            int[] rowOfItem = new int[count];
            int[] groupOfItem = new int[count];
            int[] itemOfRow = new int[count + groups];
            int[] headerRow = new int[groups];
            int[] firstItem = new int[groups];
            int[] groupSize = new int[groups];
            int at = 0;
            int current = -1;
            bool again = false;
            _runs.Clear();
            for (int i = 0; i < count; i++)
            {
                T item = list[i];
                TGroupKey g = _group(item);
                if (current < 0 || !Groups.Equals(g, last))
                {
                    current++;
                    last = g;
                    int run = _runs.GetValueOrDefault(g);
                    _runs[g] = run + 1;
                    again |= run > 0;
                    headerRow[current] = at;
                    firstItem[current] = i;
                    itemOfRow[at] = -1;
                    entries[at++] = new Entry(default!, g, new EntryKey(default!, g, run, header: true));
                }

                groupSize[current]++;
                groupOfItem[i] = current;
                rowOfItem[i] = at;
                itemOfRow[at] = i;
                entries[at++] = new Entry(item, g, new EntryKey(KeyOf(item), default!, 0, header: false));
            }

            (_rowOfItem, _groupOfItem, _itemOfRow, _headerRow, _firstItem, _groupSize) = (
                rowOfItem,
                groupOfItem,
                itemOfRow,
                headerRow,
                firstItem,
                groupSize
            );
            _entries.Set(entries);
            if (again)
            {
                ReportSplit();
            }
        }

        // The key of a row's group; the reader follows the rows.
        public TGroupKey GroupOfRow(int row) => _rows is { } rows ? rows[row].Group : _entries.Get()[row].Group;

        // The row of the header of a group's first run, or -1 when the group has no item. A list of a list signal has no table of
        // its headers, and none goes to its groups.
        public int HeaderRowOf(TGroupKey g)
        {
            IReadOnlyList<Entry> entries = _entries.Get();
            foreach (int row in _headerRow)
            {
                if (Groups.Equals(entries[row].Group, g))
                {
                    return row;
                }
            }

            return -1;
        }

        // Puts a group's header at the start of the viewport and makes its first item the one the list's next focus lands on; the
        // focus stays where it is.
        public void GoTo(TGroupKey g)
        {
            if (HeaderRowOf(g) is int row and >= 0)
            {
                List.ScrollToIndex(row, ScrollAlign.Top);
                SetCurrent(KeyOf(ItemsRead[_itemOfRow[row + 1]]));
            }
        }

        protected override bool CanMove => false;

        protected override bool IsHeaderRow(int row) => _rows is { } rows ? rows[row].Key.Header : _itemOfRow[row] < 0;

        protected override int RowIndex(int item) => _rows is { } rows ? rows.IndexOfCounted(item) : _rowOfItem[item];

        protected override int ItemIndex(int row, int step)
        {
            if (_rows is { } rows)
            {
                for (int at = row; at >= 0 && at < rows.Count; at += step)
                {
                    if (!rows[at].Key.Header)
                    {
                        return rows.CountedBefore(at);
                    }
                }

                return -1;
            }

            for (int at = row; at >= 0 && at < _itemOfRow.Length; at += step)
            {
                if (_itemOfRow[at] >= 0)
                {
                    return _itemOfRow[at];
                }
            }

            return -1;
        }

        // The row of a row's group's header, or -1 for a header: the row that stays over the group's rows, and the node their nodes
        // go under for assistive technology.
        private int HeaderOf(int row)
        {
            if (_rows is { } rows)
            {
                // The rows before it that are headers, by the counts of the rows' tree: the last of them is its group's.
                return rows[row].Key.Header ? -1 : rows.IndexOfUncounted(row - rows.CountedBefore(row) - 1);
            }

            int item = _itemOfRow[row];
            return item < 0 ? -1 : _headerRow[_groupOfItem[item]];
        }

        // An item's place within its group, from 1, and 0 for a header (design §13.1, "Group headers"): the list reads it from the
        // tables TakeItems keeps, so that a key that moves the selection makes nothing.
        private int PlaceOf(int row)
        {
            if (_rows is not null)
            {
                int header = HeaderOf(row);
                return header < 0 ? 0 : row - header;
            }

            int item = _itemOfRow[row];
            return item < 0 ? 0 : item - _firstItem[_groupOfItem[item]] + 1;
        }

        // The number of a group's items, which its header's node holds for assistive technology to read as each item's count; 0 for
        // an item, and for the list's node (-1), whose children are the groups.
        private int CountOf(int row)
        {
            if (row < 0)
            {
                return 0;
            }

            if (_rows is { } rows)
            {
                // The rows up to the next header, or to the end.
                if (!rows[row].Key.Header)
                {
                    return 0;
                }

                int next = rows.IndexOfUncounted(row - rows.CountedBefore(row) + 1);
                return (next < 0 ? rows.Count : next) - row - 1;
            }

            // A header's group is that of the item after it: every group has an item.
            return _itemOfRow[row] < 0 ? _groupSize[_groupOfItem[_itemOfRow[row + 1]]] : 0;
        }

        private Element MakeEntry(IReadOnlySignal<Entry> entry)
        {
            Entry first = entry.Get();
            if (!first.Key.Header)
            {
                IReadOnlySignal<T> item = Computed.Create(() => entry.Get().Item);
                return MakeRow(item);
            }

            // The header's look sits in a group whose name is the look's text; the group takes no focus, and the list's items go under
            // it for assistive technology.
            Element content = groupHeader(first.Group);
            Element header = Box(content).LabelledBy(content);
            header.Tree!.SetPartAccessibility(header.Node, Roles.Group);
            return header;
        }

        // Gives the rows of the new items [start, start + inserted) of the list signal, with a header before each item whose group
        // differs from the item before it, then a header before the item after them when it needs one; it reads the items once, in
        // order, and writes nothing of its own.
        private struct RowSource : IListSource<Entry>
        {
            private readonly GroupedListBoxState<T, TKey, TGroupKey> _owner;
            private readonly int _end;
            private readonly int _total;
            private ListSignal<T, TKey>.Reader _reader;
            private int _next;
            private bool _hasPrevious;
            private TGroupKey _previous;
            private bool _pending;
            private Entry _pendingEntry;

            public RowSource(GroupedListBoxState<T, TKey, TGroupKey> owner, int start, int inserted)
            {
                ListSignal<T, TKey> items = owner._source!;
                _owner = owner;
                _total = items.Count;
                _end = start + inserted;
                _next = start;
                _previous = default!;
                _pendingEntry = default;
                if (start > 0)
                {
                    _reader = items.From(start - 1);
                    _ = _reader.Next(out T before);
                    (_previous, _hasPrevious) = (owner._group(before), true);
                }
                else if (_total > 0)
                {
                    _reader = items.From(0);
                }
            }

            public bool TryNext(out Entry item)
            {
                if (_pending)
                {
                    _pending = false;
                    item = _pendingEntry;
                    return true;
                }

                if (_next <= _end && _next < _total)
                {
                    TKey k = _reader.Next(out T value);
                    TGroupKey g = _owner._group(value);
                    bool needsHeader = !_hasPrevious || !Groups.Equals(g, _previous);
                    (_previous, _hasPrevious) = (g, true);
                    bool after = _next == _end;
                    _next++;
                    if (after)
                    {
                        // The item after the new ones keeps its row: only its header is decided again.
                        _next = int.MaxValue;
                        if (needsHeader)
                        {
                            item = _owner.MakeHeader(g);
                            return true;
                        }
                    }
                    else
                    {
                        var entry = new Entry(value, g, new EntryKey(k, default!, 0, header: false));
                        if (!needsHeader)
                        {
                            item = entry;
                            return true;
                        }

                        (_pendingEntry, _pending) = (entry, true);
                        item = _owner.MakeHeader(g);
                        return true;
                    }
                }

                item = default;
                return false;
            }
        }

        // A row of the flat list: a header, with its group's key, or an item.
        private readonly struct Entry(T item, TGroupKey group, EntryKey key) : IEquatable<Entry>
        {
            public T Item { get; } = item;

            public TGroupKey Group { get; } = group;

            public EntryKey Key { get; } = key;

            public bool Equals(Entry other) =>
                Key.Equals(other.Key) && EqualityComparer<T>.Default.Equals(Item, other.Item) && Groups.Equals(Group, other.Group);

            public override bool Equals(object? obj) => obj is Entry other && Equals(other);

            public override int GetHashCode() => Key.GetHashCode();
        }

        // The key of a row of the flat list: a header's is its group's key with the number of runs of that key before it, an item's
        // its own, so that an item keeps its row when it moves to another group. An item's row hashes as its key alone, which costs
        // what the key's own hash costs (the tree's row key, docs/benchmarks/b4f-tree.md).
        private readonly struct EntryKey(TKey item, TGroupKey group, int run, bool header) : IEquatable<EntryKey>
        {
            public TKey Item { get; } = item;

            public TGroupKey Group { get; } = group;

            public int Run { get; } = run;

            public bool Header { get; } = header;

            public bool Equals(EntryKey other) =>
                Header == other.Header
                && (Header ? Run == other.Run && Groups.Equals(Group, other.Group) : EqualityComparer<TKey>.Default.Equals(Item, other.Item));

            public override bool Equals(object? obj) => obj is EntryKey other && Equals(other);

            public override int GetHashCode() => Header ? HashCode.Combine(Group, Run) : EqualityComparer<TKey>.Default.GetHashCode(Item);
        }
    }
}
