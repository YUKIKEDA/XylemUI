namespace XylemUI.Primitives;

/// <summary>
/// The lines of a data grid whose rows are in groups (design §13.1, "編集できる表", "行のグループ"; Issue #2361): each group's header,
/// then, while the group is open, its rows. A group holds the shown rows whose items give its key, so the rows that the filter leaves
/// and the sort orders; a group none of them gives does not show. The groups are in the order their keys first come in the app's
/// items (round 1's question 2), so that a sort orders the rows within each group and keeps the groups where they are (round 7's
/// proposal 7), and a group's rows are in the shown order. A closed group keeps its count and shows only its header.
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
internal sealed class DataGridGroupRows<T, TGroupKey>
    where TGroupKey : notnull
{
    // The shown rows by group: group g's rows, in the shown order, are _byGroup[_starts[g] .. _starts[g + 1]).
    private readonly int[] _byGroup;
    private readonly int[] _starts;

    // The group of each shown row, and each row's place in its group, from 0.
    private readonly int[] _groupOfRow;
    private readonly int[] _placeOfRow;

    private readonly TGroupKey[] _keys;
    private readonly bool[] _expanded;

    // The grid's list's items are the rows of the open groups, in the lines' order: group g's first item is _itemStarts[g], and the
    // last entry is the number of items. Group g's header is the line _itemStarts[g] + g, as each group before it has one header.
    private readonly int[] _itemStarts;

    private DataGridGroupRows(int[] byGroup, int[] starts, int[] groupOfRow, int[] placeOfRow, TGroupKey[] keys, bool[] expanded)
    {
        (_byGroup, _starts, _groupOfRow, _placeOfRow, _keys, _expanded) = (byGroup, starts, groupOfRow, placeOfRow, keys, expanded);
        _itemStarts = new int[keys.Length + 1];
        CountItemsFrom(0);
    }

    /// <summary>
    /// Gets the number of lines: the headers, and the rows of the open groups.
    /// </summary>
    public int Count => _keys.Length + ItemCount;

    /// <summary>
    /// Gets the number of groups that show.
    /// </summary>
    public int GroupCount => _keys.Length;

    /// <summary>
    /// Gets the number of the grid's list's items: the rows of the open groups.
    /// </summary>
    public int ItemCount => _itemStarts[^1];

    /// <summary>
    /// Makes the lines of the shown rows in groups.
    /// </summary>
    /// <param name="items">The app's items, whose order gives the groups' order.</param>
    /// <param name="shown">The rows that show, in their order: the items the filter leaves, as the sort orders them.</param>
    /// <param name="group">The function that gives the key of an item's group.</param>
    /// <param name="isExpanded">Whether the group of a key is open.</param>
    /// <returns>The lines.</returns>
    public static DataGridGroupRows<T, TGroupKey> Of(
        IReadOnlyList<T> items,
        IReadOnlyList<T> shown,
        Func<T, TGroupKey> group,
        Func<TGroupKey, bool> isExpanded
    )
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(isExpanded);

        // The keys in the order they first come in the items. A shown row is one of the items, so its key is here; a key that is not
        // (an item the app changed between the two lists) goes after the others rather than failing.
        var ordinals = new Dictionary<TGroupKey, int>();
        var firstKeys = new List<TGroupKey>();
        for (int i = 0; i < items.Count; i++)
        {
            TGroupKey key = group(items[i]);
            if (ordinals.TryAdd(key, firstKeys.Count))
            {
                firstKeys.Add(key);
            }
        }

        int rowCount = shown.Count;
        int[] ordinalOfRow = new int[rowCount];
        var rowsOfOrdinal = new List<int>(firstKeys.Count);
        for (int i = 0; i < firstKeys.Count; i++)
        {
            rowsOfOrdinal.Add(0);
        }

        for (int i = 0; i < rowCount; i++)
        {
            TGroupKey key = group(shown[i]);
            if (!ordinals.TryGetValue(key, out int ordinal))
            {
                ordinal = firstKeys.Count;
                ordinals.Add(key, ordinal);
                firstKeys.Add(key);
                rowsOfOrdinal.Add(0);
            }

            ordinalOfRow[i] = ordinal;
            rowsOfOrdinal[ordinal]++;
        }

        // The groups that hold a shown row, in the keys' order.
        int[] groupOfOrdinal = new int[firstKeys.Count];
        int groupCount = 0;
        for (int o = 0; o < firstKeys.Count; o++)
        {
            groupOfOrdinal[o] = rowsOfOrdinal[o] > 0 ? groupCount++ : -1;
        }

        var keys = new TGroupKey[groupCount];
        int[] counts = new int[groupCount];
        bool[] expanded = new bool[groupCount];
        for (int o = 0; o < firstKeys.Count; o++)
        {
            if (groupOfOrdinal[o] is int g and >= 0)
            {
                keys[g] = firstKeys[o];
                counts[g] = rowsOfOrdinal[o];
                expanded[g] = isExpanded(firstKeys[o]);
            }
        }

        // Each group's rows, in the shown order: a stable bucket by group.
        int[] starts = new int[groupCount + 1];
        for (int g = 0; g < groupCount; g++)
        {
            starts[g + 1] = starts[g] + counts[g];
        }

        int[] groupOfRow = new int[rowCount];
        int[] placeOfRow = new int[rowCount];
        int[] byGroup = new int[rowCount];
        int[] filled = new int[groupCount];
        for (int i = 0; i < rowCount; i++)
        {
            int g = groupOfOrdinal[ordinalOfRow[i]];
            groupOfRow[i] = g;
            placeOfRow[i] = filled[g];
            byGroup[starts[g] + filled[g]++] = i;
        }

        return new(byGroup, starts, groupOfRow, placeOfRow, keys, expanded);
    }

    /// <summary>
    /// Opens or closes a group in place: its rows leave the items, or come back at its place, and the lines after it move by its
    /// count. It costs in proportion to the groups after it.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <param name="expanded">Whether the group is to be open.</param>
    /// <returns>Whether the group changed.</returns>
    public bool SetExpanded(int group, bool expanded)
    {
        if (_expanded[group] == expanded)
        {
            return false;
        }

        _expanded[group] = expanded;
        CountItemsFrom(group);
        return true;
    }

    /// <summary>
    /// Gets whether a line is a group's header.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>Whether it is a header.</returns>
    public bool IsHeader(int line) => HeaderOf(GroupOf(line)) == line;

    /// <summary>
    /// Gets the group of a line: the group a header heads, or the group of a row.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The group's index, from 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The line is not one of the lines.</exception>
    public int GroupOf(int line)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(line, Count);

        // The last group whose header is at or before the line.
        int low = 0;
        int high = _keys.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) >> 1;
            if (HeaderOf(middle) <= line)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>
    /// Gets the index in the shown rows of a row's line.
    /// </summary>
    /// <param name="line">The line, from 0, of a row.</param>
    /// <returns>The row's index in the shown rows.</returns>
    /// <exception cref="ArgumentException">The line is a header's.</exception>
    public int RowOf(int line) =>
        ItemOfLine(line) is int item and >= 0 ? RowOfItem(item) : throw new ArgumentException("The line is a group's header.", nameof(line));

    /// <summary>
    /// Gets the line of a shown row.
    /// </summary>
    /// <param name="row">The row's index in the shown rows.</param>
    /// <returns>The line, from 0, or -1 while the row's group is closed.</returns>
    public int LineOfRow(int row)
    {
        int group = _groupOfRow[row];
        return _expanded[group] ? HeaderOf(group) + 1 + _placeOfRow[row] : -1;
    }

    /// <summary>
    /// Gets a shown row's group.
    /// </summary>
    /// <param name="row">The row's index in the shown rows.</param>
    /// <returns>The group's index, from 0.</returns>
    public int GroupOfRow(int row) => _groupOfRow[row];

    /// <summary>
    /// Gets a shown row's place in its group, which assistive technology reads with the group's count (design §13.1, "グループの
    /// 見出し": the place and the count are within the group).
    /// </summary>
    /// <param name="row">The row's index in the shown rows.</param>
    /// <returns>The place, from 0.</returns>
    public int PlaceOfRow(int row) => _placeOfRow[row];

    /// <summary>
    /// Gets a group's key.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>The key.</returns>
    public TGroupKey KeyOf(int group) => _keys[group];

    /// <summary>
    /// Gets the number of a group's shown rows, which its header shows, open or closed.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>The count.</returns>
    public int CountOf(int group) => _starts[group + 1] - _starts[group];

    /// <summary>
    /// Gets whether a group is open.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>Whether it is open.</returns>
    public bool IsExpanded(int group) => _expanded[group];

    /// <summary>
    /// Gets the line of a group's header.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>The line, from 0.</returns>
    public int HeaderOf(int group) => _itemStarts[group] + group;

    /// <summary>
    /// Gets the list's item of a line.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The item's index, or -1 for a header.</returns>
    public int ItemOfLine(int line)
    {
        int group = GroupOf(line);
        int header = HeaderOf(group);
        return line == header ? -1 : _itemStarts[group] + (line - header - 1);
    }

    /// <summary>
    /// Gets the line of one of the list's items.
    /// </summary>
    /// <param name="item">The item's index.</param>
    /// <returns>The line, from 0.</returns>
    public int LineOfItem(int item) => item + ItemGroup(item) + 1;

    /// <summary>
    /// Gets the index in the shown rows of one of the list's items.
    /// </summary>
    /// <param name="item">The item's index.</param>
    /// <returns>The row's index in the shown rows.</returns>
    public int RowOfItem(int item)
    {
        int group = ItemGroup(item);
        return _byGroup[_starts[group] + (item - _itemStarts[group])];
    }

    /// <summary>
    /// Gets the index in the shown rows of a group's row.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <param name="place">The row's place in the group, from 0.</param>
    /// <returns>The row's index in the shown rows.</returns>
    public int RowIn(int group, int place) => _byGroup[_starts[group] + place];

    /// <summary>
    /// Gets a group's first item, or where its items would come while it is closed.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>The item's index.</returns>
    public int ItemStartOf(int group) => _itemStarts[group];

    // The group of one of the items: the last group whose first item is at or before it, which holds it, as a closed group holds none.
    private int ItemGroup(int item)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(item);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(item, ItemCount);
        int low = 0;
        int high = _keys.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) >> 1;
            if (_itemStarts[middle] <= item)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    // Counts the items again from a group on.
    private void CountItemsFrom(int group)
    {
        for (int g = group; g < _keys.Length; g++)
        {
            _itemStarts[g + 1] = _itemStarts[g] + (_expanded[g] ? _starts[g + 1] - _starts[g] : 0);
        }
    }
}
