using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// Where a list asks for its rows to move (design §13.1, "The list and data group", "Reordering"): before the item of a key, or to
/// the end of the list. A key and not an index, so that a change of the items before the app moves them does not move them elsewhere.
/// </summary>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
/// <param name="Before">The key of the item the rows go before; <see langword="default"/>, and no key, when <paramref name="AtEnd"/>
/// is <see langword="true"/>.</param>
/// <param name="AtEnd">Whether the rows go to the end of the list, after its last item.</param>
public readonly record struct MoveTarget<TKey>(TKey Before, bool AtEnd)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MoveTarget";
        }

        var text = RecordText.Begin("MoveTarget");
        return RecordText.End(text, PrintMembers(text));
    }
}
