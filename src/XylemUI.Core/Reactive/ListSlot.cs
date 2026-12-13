namespace XylemUI;

/// <summary>
/// The place an item of a list signal in the slot mode records its leaf in, so that the list finds the item's index without a key
/// table (design §13.1, "ツリーの行"): a tree's node is its row's slot.
/// </summary>
internal class ListSlot
{
    /// <summary>
    /// Gets or sets the leaf the item is in, or <see langword="null"/> when the item is in no list.
    /// </summary>
    internal object? Leaf { get; set; }
}
