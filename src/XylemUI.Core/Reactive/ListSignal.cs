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

    // In the counted mode, whether an item is counted; only the keys of the items not counted are in the key table, and the index of
    // a counted item's key comes from the resolver (a list box's rows with group headers, design §13.1, question 21).
    private readonly Func<T, bool>? _counted;
    private readonly Func<TKey, int>? _resolve;

    // In the slot mode, the slot an item records its leaf in; no key is in the key table, no two keys are compared, and the index of
    // a key comes from the resolver (a tree's rows, which are its nodes, design §13.1, "ツリーの行").
    private readonly Func<T, ListSlot>? _slotOf;
    private IListSpliceListener[] _listeners = [];
    private int _listenerCount;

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
        var source = new SpanSource(items);
        if (!TryBuild(ref source, notify: false))
        {
            ThrowHelper.ThrowDuplicateListKey();
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ListSignal{T, TKey}"/> class, empty and in the counted mode: the branches also count
    /// the items <paramref name="counted"/> picks, the key table holds only the keys of the other items, and
    /// <see cref="IndexOf"/> asks <paramref name="resolve"/> for a key the table does not hold.
    /// </summary>
    /// <param name="key">Returns an item's key.</param>
    /// <param name="counted">Whether an item is counted.</param>
    /// <param name="resolve">Returns the index of a counted item's key, or -1.</param>
    internal ListSignal(Func<T, TKey> key, Func<T, bool> counted, Func<TKey, int> resolve)
    {
        _key = key;
        _counted = counted;
        _resolve = resolve;
        _root = new Leaf();
        _leafOf = new SegmentedHashMap<TKey, Leaf?>();
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ListSignal{T, TKey}"/> class, empty and in the slot mode: each item records its
    /// leaf in the slot <paramref name="slot"/> gives, which <see cref="IndexOfSlot"/> reads; the list keeps no key table and does not
    /// check that the keys differ, and <see cref="IndexOf"/> asks <paramref name="resolve"/>.
    /// </summary>
    /// <param name="key">Returns an item's key.</param>
    /// <param name="slot">Returns an item's slot, which no other item has.</param>
    /// <param name="resolve">Returns the index of a key, or -1.</param>
    internal ListSignal(Func<T, TKey> key, Func<T, ListSlot> slot, Func<TKey, int> resolve)
    {
        _key = key;
        _slotOf = slot;
        _resolve = resolve;
        _root = new Leaf();
        _leafOf = new SegmentedHashMap<TKey, Leaf?>();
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

            // A read at the leaf of the last read, or at the start of the next leaf, takes no walk from the root: reading in order is
            // in proportion to the count (design §3.4, the old overload given a list signal).
            Leaf? cached = _readLeaf;
            if (cached is not null)
            {
                int offset = index - _readStart;
                if ((uint)offset < (uint)cached.Count)
                {
                    return cached.Items[offset];
                }

                if (offset == cached.Count && NextLeaf(cached) is { } next)
                {
                    _readLeaf = next;
                    _readStart = index;
                    return next.Items[0];
                }
            }

            Leaf leaf = Find(index, out int at);
            _readLeaf = leaf;
            _readStart = index - at;
            return leaf.Items[at];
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
        if (IsNull(key))
        {
            return -1;
        }

        if (_slotOf is null && _leafOf.TryGetValue(key, out Leaf? leaf))
        {
            return leaf is not null ? IndexIn(leaf, key) : -1;
        }

        return _resolve?.Invoke(key) ?? -1;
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

        var source = new SpanSource(items);
        if (!TrySplice(start, removeCount, ref source))
        {
            ThrowHelper.ThrowDuplicateListKey();
        }
    }

    /// <summary>
    /// Replaces the <paramref name="removeCount"/> items from <paramref name="start"/> with the items <paramref name="source"/> gives,
    /// which go straight into the leaves in the order it gives them (design §3.4, "割り当て"). Otherwise as
    /// <see cref="Splice(int, int, ReadOnlySpan{T})"/>.
    /// </summary>
    /// <typeparam name="TSource">The type of the source.</typeparam>
    /// <param name="start">The index of the first item to remove, within the list.</param>
    /// <param name="removeCount">The number of items to remove, within the list.</param>
    /// <param name="source">Gives the items to insert.</param>
    /// <exception cref="InvalidOperationException">A key the source gives is already the key of another item.</exception>
    internal void SpliceFrom<TSource>(int start, int removeCount, ref TSource source)
        where TSource : IListSource<T>, allows ref struct
    {
        VerifyWrite();
        if (!TrySplice(start, removeCount, ref source))
        {
            ThrowHelper.ThrowDuplicateListKey();
        }
    }

    private bool TrySplice<TSource>(int start, int removeCount, ref TSource source)
        where TSource : IListSource<T>, allows ref struct
    {
        BeginWrite();
        bool batch = false;
        bool held = false;
        try
        {
            ForgetKeys(start, removeCount);
            bool staged;
            int count;
            try
            {
                staged = Stage(ref source, out count);
            }
            catch
            {
                RememberKeys(start, removeCount);
                throw;
            }

            if (!staged)
            {
                RememberKeys(start, removeCount);
                return false;
            }

            if (removeCount == 0 && count == 0)
            {
                return true;
            }

            // The parts that take the splice may set signals; their effects wait until the list is whole and its readers are marked.
            ReactiveRuntime.EnterBatch();
            batch = true;
            held = HoldWrite();
            NotifyRemoving(start, removeCount);
            RemoveRange(start, removeCount);
            InsertRange(start, count);
            NotifyInserted(start, count);
            NotifySpliced(start, removeCount, count);
            Changed();
            return true;
        }
        finally
        {
            _writing = false;
            ReleaseWrite(held);
            if (batch)
            {
                ReactiveRuntime.ExitBatch();
            }
        }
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
        ReactiveRuntime.EnterBatch();
        bool held = HoldWrite();
        try
        {
            var source = new SpanSource(items);
            if (!TryBuild(ref source, notify: true))
            {
                ThrowHelper.ThrowDuplicateListKey();
            }

            Changed();
        }
        finally
        {
            ReleaseWrite(held);
            ReactiveRuntime.ExitBatch();
        }
    }

    /// <summary>
    /// Gets the function that returns an item's key.
    /// </summary>
    internal Func<T, TKey> Key => _key;

    /// <summary>
    /// Gets the key of the item at an index, in time in proportion to the logarithm of the count.
    /// </summary>
    /// <param name="index">The index, less than <see cref="Count"/>.</param>
    /// <returns>The key.</returns>
    internal TKey KeyAt(int index)
    {
        Leaf leaf = Find(index, out int offset);
        return leaf.Keys[offset];
    }

    /// <summary>
    /// Returns a reader of the items and their keys from an index on, which walks the leaves and allocates nothing.
    /// </summary>
    /// <param name="index">The first item to read, less than <see cref="Count"/>.</param>
    /// <returns>The reader.</returns>
    internal Reader From(int index)
    {
        return Reader.At(this, index);
    }

    /// <summary>
    /// Adds a part that takes the splices where they happen.
    /// </summary>
    /// <param name="listener">The part.</param>
    internal void AddListener(IListSpliceListener listener)
    {
        if (_listenerCount == _listeners.Length)
        {
            Array.Resize(ref _listeners, Math.Max(2, _listenerCount * 2));
        }

        _listeners[_listenerCount++] = listener;
    }

    /// <summary>
    /// Removes a part that <see cref="AddListener"/> added.
    /// </summary>
    /// <param name="listener">The part.</param>
    internal void RemoveListener(IListSpliceListener listener)
    {
        int at = Array.IndexOf(_listeners, listener, 0, _listenerCount);
        if (at < 0)
        {
            return;
        }

        Array.Copy(_listeners, at + 1, _listeners, at, _listenerCount - at - 1);
        _listeners[--_listenerCount] = null!;
    }

    private void NotifyRemoving(int start, int count)
    {
        if (count == 0)
        {
            return;
        }

        for (int i = 0; i < _listenerCount; i++)
        {
            _listeners[i].Removing(start, count);
        }
    }

    private void NotifyInserted(int start, int count)
    {
        if (count == 0)
        {
            return;
        }

        for (int i = 0; i < _listenerCount; i++)
        {
            _listeners[i].Inserted(start, count);
        }
    }

    private void NotifySpliced(int start, int removed, int inserted)
    {
        for (int i = 0; i < _listenerCount; i++)
        {
            _listeners[i].Spliced(start, removed, inserted);
        }
    }

    // Whether a key is a null reference: a value type's key is never null, and its test boxes nothing even in a build without
    // optimization, where the JIT boxes the key for a plain null test.
    private static bool IsNull(TKey key) => !typeof(TKey).IsValueType && key is null;

    private static void VerifyWrite()
    {
        UiThread.VerifyAccess();
        ReactiveRuntime.VerifyNotInLayout();
        if (ReactiveRuntime.Current is { } running && running is not Effect)
        {
            ThrowHelper.ThrowSetInsideComputed();
        }
    }

    // The rows that the listeners change before the readers are marked have this write as their reason too, when the developer tools
    // record the reasons.
    private static bool HoldWrite() => ReactiveRuntime.Changes is { } log && DevToolsSupport.IsSupported && log.Hold();

    private static void ReleaseWrite(bool held)
    {
        if (held && DevToolsSupport.IsSupported)
        {
            ReactiveRuntime.Changes?.Release(held);
        }
    }

    private void Changed()
    {
        Version++;
        ReactiveRuntime.AdvanceGlobalVersion();
        ReactiveRuntime.EnterBatch();
        try
        {
            MarkReadersOfWrite();
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // Gives the items of a span.
    private ref struct SpanSource(ReadOnlySpan<T> items) : IListSource<T>
    {
        private readonly ReadOnlySpan<T> _items = items;
        private int _next;

        public bool TryNext(out T item)
        {
            if (_next == _items.Length)
            {
                item = default!;
                return false;
            }

            item = _items[_next++];
            return true;
        }
    }

    /// <summary>
    /// Reads the items and their keys in order from an index on.
    /// </summary>
    internal struct Reader
    {
        private Leaf? _leaf;
        private int _offset;

        /// <summary>
        /// Returns a reader at an item of a list.
        /// </summary>
        /// <param name="list">The list.</param>
        /// <param name="index">The item's index, less than the count.</param>
        /// <returns>The reader.</returns>
        internal static Reader At(ListSignal<T, TKey> list, int index) => new() { _leaf = list.Find(index, out int offset), _offset = offset };

        /// <summary>
        /// Reads the next item and its key.
        /// </summary>
        /// <param name="item">The item.</param>
        /// <returns>The item's key.</returns>
        internal TKey Next(out T item)
        {
            Leaf leaf = _leaf!;
            item = leaf.Items[_offset];
            TKey key = leaf.Keys[_offset];
            if (++_offset == leaf.Count)
            {
                _leaf = NextLeaf(leaf);
                _offset = 0;
            }

            return key;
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
