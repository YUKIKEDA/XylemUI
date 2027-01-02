using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// One column of a data grid's filter, in <see cref="DataGridOptions{T, TKey, TColumnKey}.Filter"/> (design §13.1, "絞り込みの形";
/// the owner's decisions on Issue #1822's comments 8285916387 and 8286020171): the texts of the cells the column hides. A row shows
/// while the text of its cell in each filtered column is not among that column's hidden texts, so a row with a value no one hid
/// shows, a new one included. The empty text is the list's "(空白)", the cells with no text.
/// </summary>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
/// <param name="Column">The key of the column that hides the rows.</param>
/// <param name="Hidden">The texts of the column's cells whose rows are hidden, as the column writes its cells.</param>
public sealed record DataGridFilter<TColumnKey>(TColumnKey Column, IReadOnlySet<string> Hidden)
    where TColumnKey : notnull
{
    /// <summary>
    /// Gets whether the other filter hides the same texts of the same column: the texts compare as a set, whatever the sets' types.
    /// </summary>
    /// <param name="other">The other filter.</param>
    /// <returns>Whether the two filter the same.</returns>
    public bool Equals(DataGridFilter<TColumnKey>? other) =>
        other is not null
        && EqualityComparer<TColumnKey>.Default.Equals(Column, other.Column)
        && (ReferenceEquals(Hidden, other.Hidden) || (Hidden.Count == other.Hidden.Count && Hidden.SetEquals(other.Hidden)));

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(EqualityComparer<TColumnKey>.Default.GetHashCode(Column), Hidden.Count);

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridFilter";
        }

        var text = RecordText.Begin("DataGridFilter");
        return RecordText.End(text, PrintMembers(text));
    }
}
