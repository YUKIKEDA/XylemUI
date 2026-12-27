namespace XylemUI;

/// <summary>
/// Sorts in place in O(n log n) with no allocation, for the frame path (Issue #2152): in NativeAOT, a sort of keys alone without a
/// comparer (<c>Span&lt;int&gt;.Sort()</c>, <c>Array.Sort(float[], int, int)</c>, <c>List&lt;int&gt;.Sort()</c>) allocated 48 bytes at
/// each call, where the JIT's allocated none; a sort with a <see cref="Comparison{T}"/> or with items allocated none in either. The
/// order of equal keys is not kept, as <see cref="Array.Sort{T}(T[])"/> does not keep it.
/// </summary>
internal static class HeapSort
{
    /// <summary>
    /// Sorts the keys, rising.
    /// </summary>
    /// <typeparam name="TKey">The type of a key.</typeparam>
    /// <param name="keys">The keys.</param>
    public static void Sort<TKey>(Span<TKey> keys)
        where TKey : struct, IComparable<TKey> => Sort(keys, Span<int>.Empty);

    /// <summary>
    /// Sorts the keys, rising, and moves each item with its key.
    /// </summary>
    /// <typeparam name="TKey">The type of a key.</typeparam>
    /// <param name="keys">The keys.</param>
    /// <param name="items">The items, one for each key, or none.</param>
    /// <exception cref="ArgumentException">There are items, and not as many as the keys.</exception>
    public static void Sort<TKey>(Span<TKey> keys, Span<int> items)
        where TKey : struct, IComparable<TKey>
    {
        bool withItems = !items.IsEmpty;
        if (withItems && items.Length != keys.Length)
        {
            throw new ArgumentException("A sort with items has one item for each key.", nameof(items));
        }

        for (int root = (keys.Length / 2) - 1; root >= 0; root--)
        {
            SiftDown(keys, items, withItems, root, keys.Length);
        }

        for (int end = keys.Length - 1; end > 0; end--)
        {
            (keys[0], keys[end]) = (keys[end], keys[0]);
            if (withItems)
            {
                (items[0], items[end]) = (items[end], items[0]);
            }

            SiftDown(keys, items, withItems, 0, end);
        }
    }

    // Moves the key at the root down the heap of the first count keys until neither child is larger.
    private static void SiftDown<TKey>(Span<TKey> keys, Span<int> items, bool withItems, int root, int count)
        where TKey : struct, IComparable<TKey>
    {
        while (true)
        {
            int child = (2 * root) + 1;
            if (child >= count)
            {
                return;
            }

            if (child + 1 < count && keys[child + 1].CompareTo(keys[child]) > 0)
            {
                child++;
            }

            if (keys[child].CompareTo(keys[root]) <= 0)
            {
                return;
            }

            (keys[root], keys[child]) = (keys[child], keys[root]);
            if (withItems)
            {
                (items[root], items[child]) = (items[child], items[root]);
            }

            root = child;
        }
    }
}
