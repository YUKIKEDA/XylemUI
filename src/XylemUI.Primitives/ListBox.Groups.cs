using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The list box with groups (design §13.1, "The list and data group", "Group headers").
/// </content>
public static partial class Primitive
{
    // The most accessibility records a list with groups keeps for the places and counts of its rows (GroupedListBoxState.RowInfo):
    // a frame that moves the selection reads the records of its rows again, and makes none once they are kept. A record is one place
    // in one size of group, selected or not, so the limit holds every record of groups up to 512 items; past that, the records are
    // dropped when the limit is reached, and a move among the rows of a larger group can make a record (one AccessibilityInfo).
    private const int RowInfoLimit = 1024;

    /// <summary>
    /// Makes a list box whose items are in groups, each under a header (design §13.1, "Group headers"): a header is a row of the
    /// list that takes no focus and cannot be selected, and the keys, the selection, and Control+A pass over it. Items next to each
    /// other with the same group's key are one group, in the order of the items. While
    /// <see cref="ListBoxOptions{T, TKey}.StickyGroupHeaders"/> is set, the default, a group's header stays at the start of the viewport
    /// while its rows scroll under it. Assistive technology reads each group as a group named by its header, its items under it, and
    /// an item's place and count within its group. Everything else is as in <see cref="ListBox{T, TKey}"/>.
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

    // A list box with groups: its virtualized rows are the headers and the items in one flat list, each group's header before its
    // items. The list keeps the items' indices as a list without groups does, and maps them to the rows' indices.
    private sealed class GroupedListBoxState<T, TKey, TGroupKey>(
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
        private readonly Dictionary<long, AccessibilityInfo> _infos = [];
        private readonly bool _selects = selection.Mode != SelectionMode.None;

        // For each item its row and its group; for each row its item, or -1 for a header; for each group its header's row, its first
        // item, and its number of items.
        private int[] _rowOfItem = [];
        private int[] _groupOfItem = [];
        private int[] _itemOfRow = [];
        private int[] _headerRow = [];
        private int[] _firstItem = [];
        private int[] _groupSize = [];

        protected override void Fill(Element box, VirtualListState list)
        {
            VirtualOptions options = (Settings.Virtual ?? new VirtualOptions()) with
            {
                StickyParent = Settings.StickyGroupHeaders ? HeaderOf : null,
                AccessibleParent = HeaderOf,
                AccessibleItem = static _ => Roles.Group,
            };
            _ = box.VirtualFor(_entries, static e => e.Key, MakeEntry, list, options);
        }

        // Takes the items in: their groups, in the order of the items, with a header before each. A run of items with a group's key
        // that came before another group's is a group of its own, under a header of its own, and the change is reported once (the
        // answer to design §13.1's question 27): every item is shown, as WinUI shows two groups of one name as two.
        protected override void TakeItems(IReadOnlyList<T> list)
        {
            int count = list.Count;
            int groups = 0;
            bool has = false;
            TGroupKey last = default!;
            for (int i = 0; i < count; i++)
            {
                TGroupKey g = group(list[i]);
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
                TGroupKey g = group(item);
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
                ErrorReporting.Report(
                    new InvalidOperationException(
                        "The items of a list box's group are next to each other: a group's key came again after another group's, and its items are shown as a group of their own."
                    ),
                    ExceptionSource.Effect
                );
            }
        }

        protected override bool CanMove => false;

        protected override int RowIndex(int item) => _rowOfItem[item];

        protected override int ItemIndex(int row, int step)
        {
            for (int at = row; at >= 0 && at < _itemOfRow.Length; at += step)
            {
                if (_itemOfRow[at] >= 0)
                {
                    return _itemOfRow[at];
                }
            }

            return -1;
        }

        // An item's place and count are within its group (design §13.1, "Group headers"); the records are kept, at most RowInfoLimit,
        // so that in groups of up to 512 items moving the selection makes none once each place has been read. In a larger group the
        // records are dropped as the limit is reached, and a step can make one to three (128 B each, docs/benchmarks/b4b-listbox.md);
        // roadmap row B13 keeps the records for the rows made only.
        protected override AccessibilityInfo RowInfo(TKey item, bool selected)
        {
            _ = _entries.Get();
            int index = IndexOf(item);
            if (index < 0 || index >= _groupOfItem.Length)
            {
                return base.RowInfo(item, selected);
            }

            int g = _groupOfItem[index];
            int place = index - _firstItem[g] + 1;
            int size = _groupSize[g];
            bool on = selected && _selects;
            long id = ((long)size << 32) | ((long)place << 1) | (on ? 1L : 0L);
            if (_infos.TryGetValue(id, out AccessibilityInfo? info))
            {
                return info;
            }

            if (_infos.Count >= RowInfoLimit)
            {
                _infos.Clear();
            }

            info = new AccessibilityInfo
            {
                Role = _selects ? SemanticsRole.ListBoxItem : SemanticsRole.ListItem,
                States = on ? SemanticsStates.Selected : SemanticsStates.None,
                PositionInSet = place,
                SizeOfSet = size,
            };
            _infos[id] = info;
            return info;
        }

        // The row of a row's group's header, or -1 for a header: the row that stays over the group's rows, and the node their nodes
        // go under for assistive technology.
        private int HeaderOf(int row)
        {
            int item = _itemOfRow[row];
            return item < 0 ? -1 : _headerRow[_groupOfItem[item]];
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
        // its own, so that an item keeps its row when it moves to another group.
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

            public override int GetHashCode() => Header ? HashCode.Combine(1, Group, Run) : HashCode.Combine(0, Item);
        }
    }
}
