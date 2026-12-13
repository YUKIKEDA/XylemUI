namespace XylemUI;

/// <summary>
/// Gives the items a <see cref="ListSignal{T, TKey}"/> inserts one at a time, so that a part of Core or Primitives writes them into
/// the list's leaves in the order it collects them, with no array of its own (design §3.4, "並びの一部の差し替え", "割り当て").
/// </summary>
/// <typeparam name="T">The type of the items.</typeparam>
internal interface IListSource<T>
{
    /// <summary>
    /// Gives the next item.
    /// </summary>
    /// <param name="item">The item, when there is one.</param>
    /// <returns><see langword="true"/> when there is a next item.</returns>
    bool TryNext(out T item);
}
