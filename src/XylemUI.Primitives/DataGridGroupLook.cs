using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the function that makes the content of a data grid's group header sees of the group (design §13.1, "行のグループの形"): its
/// key, its text, how many of the grid's shown rows it holds, and whether it is open. The grid makes the content again when one of
/// them changes.
/// </summary>
/// <typeparam name="TGroupKey">The type of a group's key.</typeparam>
/// <param name="Key">The group's key.</param>
/// <param name="Text">The group's text, <see cref="DataGridGroups{T, TGroupKey}.Text"/> or the key's text.</param>
/// <param name="Count">How many of the grid's shown rows are in the group, whether it is open or closed.</param>
/// <param name="Expanded">Whether the group is open.</param>
public readonly record struct DataGridGroupLook<TGroupKey>(TGroupKey Key, string Text, int Count, bool Expanded)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DataGridGroupLook";
        }

        var text = RecordText.Begin("DataGridGroupLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
