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
    /// <remarks>
    /// A row's line hashes as its key does, and a header as the complement of its group's hash; <see cref="Equals(DataGridLineKey{TKey, TGroupKey})"/>
    /// tells a header from a row. The tree's row key does the same (Tree.cs, RowKey).
    /// </remarks>
    public override int GetHashCode() =>
        IsHeader ? ~EqualityComparer<TGroupKey>.Default.GetHashCode(Group) : EqualityComparer<TKey>.Default.GetHashCode(Row);

    /// <inheritdoc/>
    public override string ToString() => IsHeader ? $"header {Group}" : $"row {Row}";
}
