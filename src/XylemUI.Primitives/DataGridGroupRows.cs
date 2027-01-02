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
internal sealed class DataGridGroupRows<T, TGroupKey> : IDataGridGroupLines<TGroupKey>
    where TGroupKey : notnull
{
    // A line at or above 0 is the index of its row in the shown rows; a header's line is the complement of its group's index.
    private readonly int[] _lines;

    // The line of each shown row, or -1 while its group is closed.
    private readonly int[] _lineOfRow;

    // The group of each shown row, and each row's place in its group, from 0.
    private readonly int[] _groupOfRow;
    private readonly int[] _placeOfRow;

    private readonly TGroupKey[] _keys;
    private readonly int[] _counts;
    private readonly bool[] _expanded;
    private readonly int[] _headerLines;

    // The rows of the open groups, in the lines' order, are the grid's list's items: each line's item, or -1 for a header, and each
    // item's line.
    private readonly int[] _itemOfLine;
    private readonly int[] _lineOfItem;

    private DataGridGroupRows(
        int[] lines,
        int[] lineOfRow,
        int[] groupOfRow,
        int[] placeOfRow,
        TGroupKey[] keys,
        int[] counts,
        bool[] expanded,
        int[] headerLines
    )
    {
        (_lines, _lineOfRow, _groupOfRow, _placeOfRow) = (lines, lineOfRow, groupOfRow, placeOfRow);
        (_keys, _counts, _expanded, _headerLines) = (keys, counts, expanded, headerLines);
        _itemOfLine = new int[lines.Length];
        _lineOfItem = new int[lines.Length - keys.Length];
        int item = 0;
        for (int line = 0; line < lines.Length; line++)
        {
            if (lines[line] < 0)
            {
                _itemOfLine[line] = -1;
                continue;
            }

            _itemOfLine[line] = item;
            _lineOfItem[item++] = line;
        }
    }

    /// <summary>
    /// Gets the number of lines: the headers, and the rows of the open groups.
    /// </summary>
    public int Count => _lines.Length;

    /// <summary>
    /// Gets the number of groups that show.
    /// </summary>
    public int GroupCount => _keys.Length;

    /// <inheritdoc/>
    public int ItemCount => _lineOfItem.Length;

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

        int lineCount = groupCount;
        for (int g = 0; g < groupCount; g++)
        {
            lineCount += expanded[g] ? counts[g] : 0;
        }

        int[] lines = new int[lineCount];
        int[] lineOfRow = new int[rowCount];
        Array.Fill(lineOfRow, -1);
        int[] headerLines = new int[groupCount];
        int line = 0;
        for (int g = 0; g < groupCount; g++)
        {
            headerLines[g] = line;
            lines[line++] = ~g;
            if (!expanded[g])
            {
                continue;
            }

            for (int r = starts[g]; r < starts[g + 1]; r++)
            {
                lineOfRow[byGroup[r]] = line;
                lines[line++] = byGroup[r];
            }
        }

        return new(lines, lineOfRow, groupOfRow, placeOfRow, keys, counts, expanded, headerLines);
    }

    /// <summary>
    /// Gets whether a line is a group's header.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>Whether it is a header.</returns>
    public bool IsHeader(int line) => _lines[line] < 0;

    /// <summary>
    /// Gets the group of a line: the group a header heads, or the group of a row.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The group's index, from 0.</returns>
    public int GroupOf(int line)
    {
        int entry = _lines[line];
        return entry < 0 ? ~entry : _groupOfRow[entry];
    }

    /// <summary>
    /// Gets the index in the shown rows of a row's line.
    /// </summary>
    /// <param name="line">The line, from 0, of a row.</param>
    /// <returns>The row's index in the shown rows.</returns>
    /// <exception cref="ArgumentException">The line is a header's.</exception>
    public int RowOf(int line)
    {
        int entry = _lines[line];
        return entry >= 0 ? entry : throw new ArgumentException("The line is a group's header.", nameof(line));
    }

    /// <summary>
    /// Gets the line of a shown row.
    /// </summary>
    /// <param name="row">The row's index in the shown rows.</param>
    /// <returns>The line, from 0, or -1 while the row's group is closed.</returns>
    public int LineOfRow(int row) => _lineOfRow[row];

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
    public int CountOf(int group) => _counts[group];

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
    public int HeaderOf(int group) => _headerLines[group];

    /// <inheritdoc/>
    public int ItemOfLine(int line) => _itemOfLine[line];

    /// <inheritdoc/>
    public int LineOfItem(int item) => _lineOfItem[item];

    /// <inheritdoc/>
    public int RowOfItem(int item) => _lines[_lineOfItem[item]];
}

/// <summary>
/// The lines of a data grid whose rows are in groups, as the grid reads them (design §13.1, "行のグループの形"): its list's items are the
/// rows of the open groups, in the lines' order, and its list's rows are the lines. <see cref="DataGridGroupRows{T, TGroupKey}"/>
/// makes them again for each change; a form that repairs them in place for a toggle can stand in for it.
/// </summary>
/// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
internal interface IDataGridGroupLines<TGroupKey>
    where TGroupKey : notnull
{
    /// <summary>
    /// Gets the number of lines: the headers, and the rows of the open groups.
    /// </summary>
    int Count { get; }

    /// <summary>
    /// Gets the number of the list's items: the rows of the open groups.
    /// </summary>
    int ItemCount { get; }

    /// <summary>
    /// Gets the number of groups that show.
    /// </summary>
    int GroupCount { get; }

    /// <summary>
    /// Gets whether a line is a group's header.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>Whether it is a header.</returns>
    bool IsHeader(int line);

    /// <summary>
    /// Gets the group of a line: the group a header heads, or the group of a row.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The group's index, from 0.</returns>
    int GroupOf(int line);

    /// <summary>
    /// Gets the list's item of a line.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The item's index, or -1 for a header.</returns>
    int ItemOfLine(int line);

    /// <summary>
    /// Gets the line of one of the list's items.
    /// </summary>
    /// <param name="item">The item's index.</param>
    /// <returns>The line, from 0.</returns>
    int LineOfItem(int item);

    /// <summary>
    /// Gets the index in the shown rows of one of the list's items.
    /// </summary>
    /// <param name="item">The item's index.</param>
    /// <returns>The row's index in the shown rows.</returns>
    int RowOfItem(int item);

    /// <summary>
    /// Gets a group's key.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>The key.</returns>
    TGroupKey KeyOf(int group);

    /// <summary>
    /// Gets the number of a group's shown rows.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>The count.</returns>
    int CountOf(int group);

    /// <summary>
    /// Gets whether a group is open.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>Whether it is open.</returns>
    bool IsExpanded(int group);

    /// <summary>
    /// Gets the line of a group's header.
    /// </summary>
    /// <param name="group">The group's index, from 0.</param>
    /// <returns>The line, from 0.</returns>
    int HeaderOf(int group);
}
