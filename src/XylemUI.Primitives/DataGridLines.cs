namespace XylemUI.Primitives;

/// <summary>
/// A line of a data grid whose rows are in groups, told apart by its row's key or by its group's key (design §13.1, "行のグループの
/// 形"): the grid's current line is one of these, so that a group's header can be the current line as a tree's node can.
/// </summary>
/// <typeparam name="TKey">The type of a row's key.</typeparam>
/// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
internal readonly struct DataGridLineKey<TKey, TGroupKey> : IEquatable<DataGridLineKey<TKey, TGroupKey>>
    where TKey : notnull
    where TGroupKey : notnull
{
    private DataGridLineKey(bool isHeader, TKey row, TGroupKey group) => (IsHeader, Row, Group) = (isHeader, row, group);

    /// <summary>
    /// Gets a value indicating whether the line is a group's header.
    /// </summary>
    public bool IsHeader { get; }

    /// <summary>
    /// Gets the key of the line's row; the default while the line is a header.
    /// </summary>
    public TKey Row { get; }

    /// <summary>
    /// Gets the key of the group the line heads; the default while the line is a row.
    /// </summary>
    public TGroupKey Group { get; }

    /// <summary>
    /// Makes the key of a row's line.
    /// </summary>
    /// <param name="row">The row's key.</param>
    /// <returns>The line's key.</returns>
    public static DataGridLineKey<TKey, TGroupKey> OfRow(TKey row) => new(false, row, default!);

    /// <summary>
    /// Makes the key of a group's header.
    /// </summary>
    /// <param name="group">The group's key.</param>
    /// <returns>The line's key.</returns>
    public static DataGridLineKey<TKey, TGroupKey> OfHeader(TGroupKey group) => new(true, default!, group);

    /// <inheritdoc/>
    public bool Equals(DataGridLineKey<TKey, TGroupKey> other) =>
        IsHeader == other.IsHeader
        && (IsHeader ? EqualityComparer<TGroupKey>.Default.Equals(Group, other.Group) : EqualityComparer<TKey>.Default.Equals(Row, other.Row));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is DataGridLineKey<TKey, TGroupKey> other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        IsHeader
            ? HashCode.Combine(true, EqualityComparer<TGroupKey>.Default.GetHashCode(Group))
            : HashCode.Combine(false, EqualityComparer<TKey>.Default.GetHashCode(Row));

    /// <inheritdoc/>
    public override string ToString() => IsHeader ? $"header {Group}" : $"row {Row}";
}

/// <summary>
/// The lines of a data grid whose rows are in groups, with their keys (design §13.1, "行のグループの形"): where the current line goes
/// when a group closes, and when a sort or a filter changes the lines.
/// </summary>
/// <typeparam name="T">The type of a row's item.</typeparam>
/// <typeparam name="TKey">The type of a row's key.</typeparam>
/// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
internal sealed class DataGridLines<T, TKey, TGroupKey>
    where TKey : notnull
    where TGroupKey : notnull
{
    private readonly IReadOnlyList<T> _shown;
    private readonly Func<T, TKey> _key;
    private readonly Dictionary<TKey, int> _rowOf;
    private readonly Dictionary<TGroupKey, int> _groupOf;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataGridLines{T, TKey, TGroupKey}"/> class.
    /// </summary>
    /// <param name="rows">The lines of the shown rows in groups.</param>
    /// <param name="shown">The shown rows the lines index.</param>
    /// <param name="key">The function that gives a row's key.</param>
    public DataGridLines(DataGridGroupRows<T, TGroupKey> rows, IReadOnlyList<T> shown, Func<T, TKey> key)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(key);
        (Rows, _shown, _key) = (rows, shown, key);
        _rowOf = new Dictionary<TKey, int>(shown.Count);
        for (int i = 0; i < shown.Count; i++)
        {
            _rowOf[key(shown[i])] = i;
        }

        _groupOf = new Dictionary<TGroupKey, int>(rows.GroupCount);
        for (int g = 0; g < rows.GroupCount; g++)
        {
            _groupOf[rows.KeyOf(g)] = g;
        }
    }

    /// <summary>
    /// Gets the lines of the shown rows in groups.
    /// </summary>
    public DataGridGroupRows<T, TGroupKey> Rows { get; }

    /// <summary>
    /// Gets the number of lines.
    /// </summary>
    public int Count => Rows.Count;

    /// <summary>
    /// Gets the key of a line.
    /// </summary>
    /// <param name="line">The line, from 0.</param>
    /// <returns>The key of its row, or of the group it heads.</returns>
    public DataGridLineKey<TKey, TGroupKey> KeyOf(int line) =>
        Rows.IsHeader(line)
            ? DataGridLineKey<TKey, TGroupKey>.OfHeader(Rows.KeyOf(Rows.GroupOf(line)))
            : DataGridLineKey<TKey, TGroupKey>.OfRow(_key(_shown[Rows.RowOf(line)]));

    /// <summary>
    /// Finds the line of a key.
    /// </summary>
    /// <param name="key">The key of a row or of a group.</param>
    /// <param name="line">The line, from 0, or -1.</param>
    /// <returns>Whether the line shows: false for a row that no shown row is, or whose group is closed, and for a group that does
    /// not show.</returns>
    public bool TryLineOf(DataGridLineKey<TKey, TGroupKey> key, out int line)
    {
        if (key.IsHeader)
        {
            line = _groupOf.TryGetValue(key.Group, out int group) ? Rows.HeaderOf(group) : -1;
        }
        else
        {
            line = _rowOf.TryGetValue(key.Row, out int row) ? Rows.LineOfRow(row) : -1;
        }

        return line >= 0;
    }

    /// <summary>
    /// Gives the line the current line goes to when a group opens or closes: its own line while it shows, and the header of its group
    /// while it is a row of a closed group (design §13.1, "行のグループの形", derived from the tree's nodes).
    /// </summary>
    /// <param name="key">The current line's key.</param>
    /// <returns>The line, from 0, or -1 when the key's row or group does not show.</returns>
    public int AfterToggle(DataGridLineKey<TKey, TGroupKey> key)
    {
        if (TryLineOf(key, out int own))
        {
            return own;
        }

        return !key.IsHeader && _rowOf.TryGetValue(key.Row, out int row) ? Rows.HeaderOf(Rows.GroupOfRow(row)) : -1;
    }

    /// <summary>
    /// Gives the line the current line goes to after a sort or a filter: the line at the same number, whichever line it is now, a
    /// group's header included, or the last line when there are fewer (Issue #1822's comment 8287837275; design §13.1,
    /// "行のグループの形").
    /// </summary>
    /// <param name="line">The current line's number before the change.</param>
    /// <returns>The line, from 0, or -1 when there are no lines.</returns>
    public int AtSameNumber(int line) => Count == 0 ? -1 : Math.Clamp(line, 0, Count - 1);
}
