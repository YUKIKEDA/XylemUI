using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// One column of a data grid's sorting, in <see cref="DataGridOptions{T, TKey, TColumnKey}.Sort"/> (design §13.1, "並べ替えの公開の形";
/// the owner's decision on Issue #2024's comment 8091861958).
/// </summary>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
/// <param name="Column">The key of the column the rows are sorted by.</param>
/// <param name="Direction">Whether the column's values rise or fall down the rows.</param>
public readonly record struct DataGridSort<TColumnKey>(TColumnKey Column, SortDirection Direction)
    where TColumnKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridSort";
        }

        var text = RecordText.Begin("DataGridSort");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The direction a data grid's rows are sorted by a column (design §13.1, "並べ替えの公開の形").
/// </summary>
public enum SortDirection : byte
{
    /// <summary>
    /// The smallest value first.
    /// </summary>
    Ascending,

    /// <summary>
    /// The largest value first.
    /// </summary>
    Descending,
}
