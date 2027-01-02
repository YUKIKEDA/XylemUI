namespace XylemUI;

/// <summary>
/// A list of items that knows the key of each index and the index of each key, so that a virtualized list and the part that owns it
/// make no index of their own (design §13.1, "画面を止めない並べ替えと絞り込み"). The list never changes: other items or another
/// order are another list. Its keys are the ones the reader's key function gives, and no key comes twice.
/// </summary>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
internal interface IKeyedItems<TKey>
{
    /// <summary>Gets the key of the item at an index.</summary>
    /// <param name="index">The index, from 0 to the count of the items.</param>
    /// <returns>The key.</returns>
    TKey KeyAt(int index);

    /// <summary>Finds the index of the item with a key.</summary>
    /// <param name="key">The key.</param>
    /// <param name="index">The index; -1 when no item has the key.</param>
    /// <returns>Whether an item has the key.</returns>
    bool TryIndexOf(TKey key, out int index);
}
