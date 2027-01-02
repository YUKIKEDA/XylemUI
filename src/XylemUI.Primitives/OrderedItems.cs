using System.Collections;

namespace XylemUI.Primitives;

/// <summary>
/// The items of a list in another order, or some of them, which know their keys (design §13.1, "画面を止めない並べ替えと絞り込み"):
/// the index of each key among the items is made once for a list, and an order adds only two arrays of numbers to it, the item at
/// each place and the place of each item. No key is read and no index of keys is made for an order.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <typeparam name="TKey">The type of an item's key.</typeparam>
internal sealed class OrderedItems<T, TKey> : IReadOnlyList<T>, IKeyedItems<TKey>
    where TKey : notnull
{
    private readonly Source _source;

    // The index among the items of each place, and the place of each item, -1 for one that is left out; null in the items' own order.
    private readonly int[]? _order;
    private readonly int[]? _places;

    private OrderedItems(Source source, int[]? order)
    {
        _source = source;
        _order = order;
        if (order is null)
        {
            return;
        }

        int[] places = new int[source.Items.Count];
        Array.Fill(places, -1);
        for (int i = 0; i < order.Length; i++)
        {
            ref int place = ref places[order[i]];
            if (place >= 0)
            {
                throw Twice(source.Key(source.Items[order[i]]));
            }

            place = i;
        }

        _places = places;
    }

    /// <inheritdoc/>
    public int Count => _order?.Length ?? _source.Items.Count;

    /// <inheritdoc/>
    public T this[int index] => _source.Items[_order is null ? index : _order[index]];

    /// <inheritdoc/>
    public TKey KeyAt(int index) => _source.Key(this[index]);

    /// <inheritdoc/>
    public bool TryIndexOf(TKey key, out int index)
    {
        if (!_source.IndexOf.TryGetValue(key, out index))
        {
            index = -1;
            return false;
        }

        if (_places is not null)
        {
            index = _places[index];
        }

        return index >= 0;
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static InvalidOperationException Twice(TKey key) => new($"The items of a virtualized list have a key each; the key '{key}' comes twice.");

    /// <summary>
    /// Makes the orders of one list after another: the index of the keys is kept until the items change.
    /// </summary>
    /// <param name="key">The function that gives an item's key.</param>
    public sealed class Maker(Func<T, TKey> key)
    {
        private Source? _source;
        private ulong _version;

        // The items in their own order, the same list until the items change, so that its readers see no change.
        private OrderedItems<T, TKey>? _unordered;

        /// <summary>
        /// Returns the items in an order.
        /// </summary>
        /// <param name="items">The items, which do not change while their version stays.</param>
        /// <param name="version">The version of the items.</param>
        /// <param name="order">The index of the item at each place, or <see langword="null"/> for the items' own order.</param>
        /// <returns>The items in the order.</returns>
        /// <exception cref="InvalidOperationException">Two items have the same key, or the order has an item twice.</exception>
        public OrderedItems<T, TKey> Make(IReadOnlyList<T> items, ulong version, int[]? order)
        {
            if (_source is not { } source || !ReferenceEquals(source.Items, items) || _version != version)
            {
                var indexOf = new Dictionary<TKey, int>(items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    TKey one = key(items[i]);
                    if (!indexOf.TryAdd(one, i))
                    {
                        throw Twice(one);
                    }
                }

                source = new Source(items, key, indexOf);
                (_source, _version, _unordered) = (source, version, null);
            }

            return order is null ? _unordered ??= new OrderedItems<T, TKey>(source, null) : new OrderedItems<T, TKey>(source, order);
        }
    }

    private sealed class Source(IReadOnlyList<T> items, Func<T, TKey> key, Dictionary<TKey, int> indexOf)
    {
        public IReadOnlyList<T> Items { get; } = items;

        public Func<T, TKey> Key { get; } = key;

        public Dictionary<TKey, int> IndexOf { get; } = indexOf;
    }
}
