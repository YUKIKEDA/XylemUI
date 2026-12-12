using System.Collections;

namespace XylemUI;

/// <summary>
/// A list of items with a key each, that replaces a part of itself at a cost in proportion to the rows it changes, and runs again
/// the computed values and effects that read it (design §3.4, "並びの一部の差し替え").
/// </summary>
/// <typeparam name="T">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the keys: no two items of the list have equal keys.</typeparam>
/// <remarks>
/// <para>
/// <see cref="Get"/> returns this list itself, so a reader that asks whether the list changed by comparing references sees no
/// change. A <see cref="Computed{T}"/> that returns this list needs a comparer that never finds two values equal: the default
/// comparer finds the same reference equal and does not tell the readers.
/// </para>
/// <para>
/// An enumeration reads the leaves in order and allocates nothing. A change of the list ends it: the next
/// <see cref="Enumerator.MoveNext"/> throws <see cref="InvalidOperationException"/>.
/// </para>
/// </remarks>
public sealed partial class ListSignal<T, TKey> : ReactiveNode, IReadOnlySignal<IReadOnlyList<T>>, IReadOnlyList<T>
    where TKey : notnull
{
    private readonly Func<T, TKey> _key;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListSignal{T, TKey}"/> class.
    /// </summary>
    /// <param name="items">The first items.</param>
    /// <param name="key">Returns an item's key.</param>
    /// <exception cref="InvalidOperationException">Two of <paramref name="items"/> have equal keys.</exception>
    internal ListSignal(ReadOnlySpan<T> items, Func<T, TKey> key)
    {
        _key = key;
        _root = new Leaf();
        _leafOf = new SegmentedHashMap<TKey, Leaf?>();
        if (!TryBuild(items))
        {
            ThrowHelper.ThrowDuplicateListKey();
        }
    }

    /// <inheritdoc />
    internal override uint Depth => 0;

    /// <summary>
    /// Gets the number of items.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public int Count
    {
        get
        {
            UiThread.VerifyAccess();
            return _root.Count;
        }
    }

    /// <summary>
    /// Gets the item at an index, in time in proportion to the logarithm of the count.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or not less than <see cref="Count"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public T this[int index]
    {
        get
        {
            UiThread.VerifyAccess();
            if ((uint)index >= (uint)_root.Count)
            {
                ThrowHelper.ThrowIndexOutOfRange(nameof(index));
            }

            Leaf leaf = Find(index, out int offset);
            return leaf.Items[offset];
        }
    }

    /// <summary>
    /// Returns this list. Inside a computed value or an effect, the read is recorded, and a later change runs it again.
    /// </summary>
    /// <returns>This list.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public IReadOnlyList<T> Get()
    {
        UiThread.VerifyAccess();
        ReactiveRuntime.VerifyNotInLayout();
        TrackRead();
        return this;
    }

    /// <summary>
    /// Returns the index of the item with a key, in time in proportion to the logarithm of the count.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The index, or -1 when no item has the key.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public int IndexOf(TKey key)
    {
        UiThread.VerifyAccess();
        if (key is null)
        {
            return -1;
        }

        return _leafOf.TryGetValue(key, out Leaf? leaf) && leaf is not null ? IndexIn(leaf, key) : -1;
    }

    /// <summary>
    /// Returns an enumerator that reads the items in order and allocates nothing.
    /// </summary>
    /// <returns>The enumerator.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public Enumerator GetEnumerator()
    {
        UiThread.VerifyAccess();
        return new Enumerator(this);
    }

    /// <inheritdoc />
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Replaces the <paramref name="removeCount"/> items from <paramref name="start"/> with <paramref name="items"/>. The readers are
    /// marked dirty, and the effects run when the outermost batch ends (design §2.2.1); outside a batch, before this method returns.
    /// An empty range with no items does nothing.
    /// </summary>
    /// <param name="start">The index of the first item to remove, and of the first item inserted.</param>
    /// <param name="removeCount">The number of items to remove.</param>
    /// <param name="items">The items to insert.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="start"/> or <paramref name="removeCount"/> is negative, or the range ends after <see cref="Count"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread; a computed value is computing; or a key of <paramref name="items"/> equals another
    /// key of <paramref name="items"/>, or the key of an item outside the removed range. The list is then left unchanged.
    /// </exception>
    [UiThreadOnly]
    public void Splice(int start, int removeCount, ReadOnlySpan<T> items)
    {
        VerifyWrite();
        if (start < 0 || start > _root.Count)
        {
            ThrowHelper.ThrowIndexOutOfRange(nameof(start));
        }

        if (removeCount < 0 || removeCount > _root.Count - start)
        {
            ThrowHelper.ThrowIndexOutOfRange(nameof(removeCount));
        }

        if (removeCount == 0 && items.IsEmpty)
        {
            return;
        }

        ForgetKeys(start, removeCount);
        if (!StageKeys(items))
        {
            RememberKeys(start, removeCount);
            ThrowHelper.ThrowDuplicateListKey();
        }

        RemoveRange(start, removeCount);
        InsertRange(start, items);
        Changed();
    }

    /// <summary>
    /// Replaces every item with <paramref name="items"/>. The readers are marked dirty without comparing the items with the old ones;
    /// the effects run when the outermost batch ends (design §2.2.1); outside a batch, before this method returns.
    /// </summary>
    /// <param name="items">The new items.</param>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread; a computed value is computing; or two of <paramref name="items"/> have equal keys. The
    /// list is then left unchanged.
    /// </exception>
    [UiThreadOnly]
    public void Set(ReadOnlySpan<T> items)
    {
        VerifyWrite();
        if (!TryBuild(items))
        {
            ThrowHelper.ThrowDuplicateListKey();
        }

        Changed();
    }

    private static void VerifyWrite()
    {
        UiThread.VerifyAccess();
        ReactiveRuntime.VerifyNotInLayout();
        if (ReactiveRuntime.Current is { } running && running is not Effect)
        {
            ThrowHelper.ThrowSetInsideComputed();
        }
    }

    private void Changed()
    {
        Version++;
        ReactiveRuntime.AdvanceGlobalVersion();
        ReactiveRuntime.EnterBatch();
        try
        {
            MarkObserversDirty();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Reads the items of a <see cref="ListSignal{T, TKey}"/> in order, allocating nothing.
    /// </summary>
    public struct Enumerator : IEnumerator<T>
    {
        private readonly ListSignal<T, TKey> _list;
        private readonly ulong _version;
        private Leaf? _leaf;
        private int _offset;

        /// <summary>
        /// Initializes a new instance of the <see cref="Enumerator"/> struct, before the first item.
        /// </summary>
        /// <param name="list">The list.</param>
        internal Enumerator(ListSignal<T, TKey> list)
        {
            _list = list;
            _version = list.Version;
            _leaf = null;
            _offset = -1;
            Current = default!;
        }

        /// <summary>
        /// Gets the item at the enumerator's position.
        /// </summary>
        public T Current { get; private set; }

        /// <inheritdoc />
        readonly object? IEnumerator.Current => Current;

        /// <summary>
        /// Moves to the next item.
        /// </summary>
        /// <returns><see langword="true"/> when there is a next item.</returns>
        /// <exception cref="InvalidOperationException">The list changed after the enumerator was made.</exception>
        public bool MoveNext()
        {
            if (_list.Version != _version)
            {
                ThrowHelper.ThrowListChangedDuringEnumeration();
            }

            if (_leaf is null)
            {
                if (_offset >= 0 || _list._root.Count == 0)
                {
                    return false;
                }

                _leaf = FirstLeaf(_list._root);
                _offset = 0;
            }
            else if (++_offset == _leaf.Count)
            {
                _leaf = NextLeaf(_leaf);
                _offset = 0;
                if (_leaf is null)
                {
                    Current = default!;
                    return false;
                }
            }

            Current = _leaf.Items[_offset];
            return true;
        }

        /// <inheritdoc />
        public void Reset()
        {
            _leaf = null;
            _offset = -1;
            Current = default!;
        }

        /// <inheritdoc />
        public readonly void Dispose() { }
    }
}
