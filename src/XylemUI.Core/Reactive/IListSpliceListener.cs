namespace XylemUI;

/// <summary>
/// A part of Core or Primitives that takes the splices of a <see cref="ListSignal{T, TKey}"/> where they happen, before the effects
/// that read the list run (design §3.4, "並びの一部の差し替え", "当てる時").
/// </summary>
internal interface IListSpliceListener
{
    /// <summary>
    /// Called before items are removed, while the list still holds them; the key table may already be without their keys.
    /// </summary>
    /// <param name="start">The index of the first item removed.</param>
    /// <param name="count">The number of items removed.</param>
    void Removing(int start, int count);

    /// <summary>
    /// Called after items are inserted.
    /// </summary>
    /// <param name="start">The index of the first item inserted.</param>
    /// <param name="count">The number of items inserted.</param>
    void Inserted(int start, int count);

    /// <summary>
    /// Called after each change that removed or inserted items, once the list holds the new items: a part that maps the change as a
    /// whole takes it here.
    /// </summary>
    /// <param name="start">The index of the first item removed and inserted.</param>
    /// <param name="removed">The number of items removed.</param>
    /// <param name="inserted">The number of items inserted.</param>
    void Spliced(int start, int removed, int inserted) { }
}
