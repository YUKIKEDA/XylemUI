using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A column of a table chosen by its key, or none chosen (design §13.1, "The tree with columns"; the answer to question 8 of row B4's
/// seventh PR): a value with a mark, so that a key of a value type, such as an enumeration's, can say "none" too, which
/// <c>TColumnKey?</c> cannot when <c>TColumnKey</c> is a value type.
/// </summary>
/// <typeparam name="TColumnKey">The type of a column's key.</typeparam>
public readonly record struct ColumnChoice<TColumnKey>
    where TColumnKey : notnull
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ColumnChoice{TColumnKey}"/> struct that chooses the column of a key.
    /// </summary>
    /// <param name="key">The key of the column chosen.</param>
    public ColumnChoice(TColumnKey key) => (Key, IsChosen) = (key, true);

    /// <summary>
    /// Gets the key of the column chosen; <see langword="default"/> when <see cref="IsChosen"/> is <see langword="false"/>.
    /// </summary>
    public TColumnKey Key { get; }

    /// <summary>
    /// Gets a value indicating whether a column is chosen; <see langword="false"/> for the default value, which chooses none.
    /// </summary>
    public bool IsChosen { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ColumnChoice";
        }

        var text = RecordText.Begin("ColumnChoice");
        return RecordText.End(text, PrintMembers(text));
    }
}
