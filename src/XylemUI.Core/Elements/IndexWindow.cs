namespace XylemUI;

/// <summary>
/// The items a row makes nodes for, as a <c>For</c> reads them, by index and count: the items of a list at some of its indices, in
/// the indices' order. A table's row (<see cref="CellsHost"/>) gives the indices of its cells' columns; a strip of spans (<see
/// cref="SpansHost"/>) those of the items it makes. The host writes it again for a later window.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
internal sealed class IndexWindow<T> : IReadOnlyList<T>
{
    private IReadOnlyList<T> _items = [];
    private int[] _indices = [];
    private int _count;

    /// <inheritdoc/>
    public int Count => _count;

    /// <summary>
    /// Gets the list the indices are in.
    /// </summary>
    public IReadOnlyList<T> Items => _items;

    /// <inheritdoc/>
    public T this[int index] => (uint)index < (uint)_count ? _items[_indices[index]] : throw new ArgumentOutOfRangeException(nameof(index));

    /// <summary>
    /// Returns the item at a place of the window, with no check of the place.
    /// </summary>
    /// <param name="index">The place, from 0 to the count.</param>
    /// <returns>The item.</returns>
    public T ItemAt(int index) => _items[_indices[index]];

    /// <summary>
    /// Writes the window again: the list, and the indices of its items in the window's first places.
    /// </summary>
    /// <param name="items">The list.</param>
    /// <param name="indices">The indices, which the window keeps and does not copy.</param>
    /// <param name="count">The number of places.</param>
    public void Set(IReadOnlyList<T> items, int[] indices, int count)
    {
        _items = items;
        _indices = indices;
        _count = count;
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < _count; i++)
        {
            yield return _items[_indices[i]];
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
