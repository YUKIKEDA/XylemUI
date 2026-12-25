using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A cell of a data grid, told apart by its row's key and its column's key (design §13.1, "編集できる表", "今のセルを読み書きする").
/// </summary>
/// <typeparam name="TKey">The type of a row's key.</typeparam>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
/// <param name="Row">The key of the cell's row.</param>
/// <param name="Column">The key of the cell's column.</param>
public readonly record struct DataGridCellKey<TKey, TColumnKey>(TKey Row, TColumnKey Column)
    where TKey : notnull
    where TColumnKey : notnull
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridCellKey";
        }

        var text = RecordText.Begin("DataGridCellKey");
        return RecordText.End(text, PrintMembers(text));
    }
}
