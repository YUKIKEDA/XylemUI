using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes a tree's row sees of it (design §13.1, "The list and data group", "The looks"): the item, its level,
/// and whether it is selected, open, and checked. A selected row also has the pseudo-state <c>Selected</c>.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item, written again when the item of the row's key changes.</param>
/// <param name="Level">The node's level, from 1 for a root: a node that moves to another level gets a row of its own.</param>
/// <param name="IsSelected">Whether the row's item is selected.</param>
/// <param name="IsExpanded">Whether the node is open.</param>
/// <param name="Check">The node's check, or <see langword="null"/> for a tree with no checks (<see cref="TreeOptions{T, TKey}.Checked"/>).</param>
public readonly record struct TreeRowLook<T>(
    IReadOnlySignal<T> Item,
    int Level,
    IReadOnlySignal<bool> IsSelected,
    IReadOnlySignal<bool> IsExpanded,
    IReadOnlySignal<CheckState>? Check
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TreeRowLook";
        }

        var text = RecordText.Begin("TreeRowLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
