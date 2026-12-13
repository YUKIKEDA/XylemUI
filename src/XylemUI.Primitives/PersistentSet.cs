using System.Collections;

namespace XylemUI.Primitives;

/// <summary>
/// A set that shares its structure with the set it was made from: a hash array mapped trie, whose change makes new nodes only on the
/// path to the key, in time in proportion to the logarithm of the count (design §13.1, "開いた節の集合", questions 6, 20, and 22). A
/// set made by <see cref="With"/> or <see cref="Without"/> remembers the set it was made from and the key it changed, so that a reader
/// that read the older set reads only the changed keys.
/// </summary>
/// <typeparam name="T">The type of the keys.</typeparam>
internal sealed class PersistentSet<T> : IReadOnlySet<T>
    where T : notnull
{
    private const int Bits = 5;
    private const int Mask = (1 << Bits) - 1;

    // Past this shift the hash has no bits left, and the keys of one hash share a node.
    private const int MaxShift = 30;

    private readonly Node _root;

    private PersistentSet(Node root, int count, IEqualityComparer<T> comparer, PersistentSet<T>? origin, T changed, List<T>? changes)
    {
        _root = root;
        Count = count;
        Comparer = comparer;
        Origin = origin;
        Changed = changed;
        Changes = changes;
    }

    /// <inheritdoc/>
    public int Count { get; }

    /// <summary>
    /// Gets the equality the set finds its keys by.
    /// </summary>
    public IEqualityComparer<T> Comparer { get; }

    /// <summary>
    /// Gets the set this one was made from, or <see langword="null"/> when it was made otherwise or its reader let it go
    /// (<see cref="ForgetOrigin"/>).
    /// </summary>
    public PersistentSet<T>? Origin { get; private set; }

    /// <summary>
    /// Gets the key this set changed from <see cref="Origin"/>, when <see cref="Changes"/> is <see langword="null"/>.
    /// </summary>
    public T Changed { get; }

    /// <summary>
    /// Gets the keys a <see cref="Builder"/> changed from <see cref="Origin"/>, oldest first, a key changed twice named twice; or
    /// <see langword="null"/> when the set changed only <see cref="Changed"/>.
    /// </summary>
    public IReadOnlyList<T>? Changes { get; }

    /// <summary>
    /// Returns an empty set.
    /// </summary>
    /// <param name="comparer">The equality the set finds its keys by, or <see langword="null"/> for the key type's own.</param>
    /// <returns>The set.</returns>
    public static PersistentSet<T> Empty(IEqualityComparer<T>? comparer) =>
        new(new Node(0, 0, [], [], null), 0, comparer ?? EqualityComparer<T>.Default, null, default!, null);

    /// <summary>
    /// Returns this set when it is a persistent set, or a persistent set of the keys of another set, with the comparer of a
    /// <see cref="HashSet{T}"/> and the key type's own equality otherwise; the copy costs in proportion to the count.
    /// </summary>
    /// <param name="set">The set.</param>
    /// <returns>The persistent set.</returns>
    public static PersistentSet<T> Of(IReadOnlySet<T> set)
    {
        if (set is PersistentSet<T> persistent)
        {
            return persistent;
        }

        var builder = new Builder(Empty((set as HashSet<T>)?.Comparer), remember: false);
        foreach (T key in set)
        {
            builder.Add(key);
        }

        return builder.ToSet();
    }

    /// <summary>
    /// Returns a set with a key added, which remembers this set; this set when it holds the key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The set.</returns>
    public PersistentSet<T> With(T key)
    {
        bool changed = false;
        Node root = _root.With(key, Comparer.GetHashCode(key), 0, Comparer, null, ref changed);
        return changed ? new PersistentSet<T>(root, Count + 1, Comparer, this, key, null) : this;
    }

    /// <summary>
    /// Returns a set without a key, which remembers this set; this set when it does not hold the key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The set.</returns>
    public PersistentSet<T> Without(T key)
    {
        bool changed = false;
        Node? root = _root.Without(key, Comparer.GetHashCode(key), 0, Comparer, null, ref changed);
        return changed ? new PersistentSet<T>(root ?? new Node(0, 0, [], [], null), Count - 1, Comparer, this, key, null) : this;
    }

    /// <summary>
    /// Returns a builder that changes many keys of this set in place, in nodes of its own, and then makes one set of them.
    /// </summary>
    /// <param name="remember">Whether each set the builder makes remembers the set before and the keys it changed.</param>
    /// <returns>The builder.</returns>
    public Builder ToBuilder(bool remember) => new(this, remember);

    /// <summary>
    /// Lets the set this one was made from go, once a reader has read the change: a long chain of sets would otherwise stay alive.
    /// </summary>
    public void ForgetOrigin() => Origin = null;

    /// <inheritdoc/>
    public bool Contains(T item) =>
        typeof(T).IsValueType && ReferenceEquals(Comparer, EqualityComparer<T>.Default)
            ? _root.ContainsByDefault(item)
            : _root.Contains(item, Comparer.GetHashCode(item), 0, Comparer);

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        var nodes = new Stack<(Node Node, int Shift)>();
        nodes.Push((_root, 0));
        while (nodes.Count > 0)
        {
            (Node node, int shift) = nodes.Pop();
            int keys = node.KeyCount(shift);
            for (int i = 0; i < keys; i++)
            {
                yield return node.Keys[i];
            }

            int children = node.ChildCount;
            for (int i = 0; i < children; i++)
            {
                nodes.Push((node.Children[i], shift + Bits));
            }
        }
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    public bool IsProperSubsetOf(IEnumerable<T> other)
    {
        HashSet<T> others = ToSet(other);
        return Count < others.Count && IsSubsetOf(others);
    }

    /// <inheritdoc/>
    public bool IsProperSupersetOf(IEnumerable<T> other)
    {
        HashSet<T> others = ToSet(other);
        return Count > others.Count && IsSupersetOf(others);
    }

    /// <inheritdoc/>
    public bool IsSubsetOf(IEnumerable<T> other)
    {
        HashSet<T> others = ToSet(other);
        foreach (T key in this)
        {
            if (!others.Contains(key))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public bool IsSupersetOf(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (T key in other)
        {
            if (!Contains(key))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public bool Overlaps(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (T key in other)
        {
            if (Contains(key))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public bool SetEquals(IEnumerable<T> other)
    {
        HashSet<T> others = ToSet(other);
        return others.Count == Count && IsSupersetOf(others);
    }

    private HashSet<T> ToSet(IEnumerable<T> other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new HashSet<T>(other, Comparer);
    }

    /// <summary>
    /// Changes many keys of a set in place: its nodes are copied once, the first time a change reaches them, and are then its own
    /// until it makes a set of them, so that a change of many keys does not copy the path to each key.
    /// </summary>
    internal sealed class Builder
    {
        private readonly bool _remember;
        private PersistentSet<T> _set;
        private Node _root;
        private int _count;
        private object _owner = new();
        private List<T>? _changes;
        private bool _dirty;

        /// <summary>
        /// Initializes a new instance of the <see cref="Builder"/> class.
        /// </summary>
        /// <param name="set">The set to start from.</param>
        /// <param name="remember">Whether each set made remembers the set before and the keys it changed.</param>
        public Builder(PersistentSet<T> set, bool remember)
        {
            _set = set;
            _root = set._root;
            _count = set.Count;
            _remember = remember;
        }

        /// <summary>
        /// Adds a key.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>Whether the key was not held.</returns>
        public bool Add(T key)
        {
            bool changed = false;
            _root = _root.With(key, _set.Comparer.GetHashCode(key), 0, _set.Comparer, _owner, ref changed);
            if (changed)
            {
                _count++;
                Note(key);
            }

            return changed;
        }

        /// <summary>
        /// Removes a key.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>Whether the key was held.</returns>
        public bool Remove(T key)
        {
            bool changed = false;
            _root = _root.Without(key, _set.Comparer.GetHashCode(key), 0, _set.Comparer, _owner, ref changed) ?? new Node(0, 0, [], [], null);
            if (changed)
            {
                _count--;
                Note(key);
            }

            return changed;
        }

        /// <summary>
        /// Makes a set of the keys: the set started from or made last when no key changed since. The builder's nodes become the set's,
        /// and a change after this copies them again.
        /// </summary>
        /// <returns>The set.</returns>
        public PersistentSet<T> ToSet()
        {
            if (!_dirty)
            {
                return _set;
            }

            _set = new PersistentSet<T>(_root, _count, _set.Comparer, _remember ? _set : null, default!, _changes);
            _changes = null;
            _dirty = false;
            _owner = new object();
            return _set;
        }

        private void Note(T key)
        {
            _dirty = true;
            if (_remember)
            {
                (_changes ??= []).Add(key);
            }
        }
    }

    // A node of the trie: the keys whose hash ends here, and the children for the hashes that go on, each found by a bit of its own
    // in a map; the arrays may be longer than the maps' counts. Past the last shift, a node holds the keys of one hash with no map, in an
    // array of their count. A node whose owner is a builder's is that builder's to change in place; a node an owner copies gets arrays
    // of its own.
    private sealed class Node(uint keyMap, uint childMap, T[] keys, Node[] children, object? owner)
    {
        public readonly object? Owner = owner;
        public uint KeyMap = keyMap;
        public uint ChildMap = childMap;
        public T[] Keys = keys;
        public Node[] Children = children;

        public int ChildCount => PopCount(ChildMap);

        public int KeyCount(int shift) => shift > MaxShift ? Keys.Length : PopCount(KeyMap);

        public bool Contains(T key, int hash, int shift, IEqualityComparer<T> comparer)
        {
            Node node = this;
            while (true)
            {
                if (shift > MaxShift)
                {
                    return IndexOfKey(node.Keys, key, comparer) >= 0;
                }

                uint bit = Bit(hash, shift);
                if ((node.KeyMap & bit) != 0)
                {
                    return comparer.Equals(node.Keys[Index(node.KeyMap, bit)], key);
                }

                if ((node.ChildMap & bit) == 0)
                {
                    return false;
                }

                node = node.Children[Index(node.ChildMap, bit)];
                shift += Bits;
            }
        }

        // Contains with the key type's own equality, called without an interface: a tree's checks ask it for each child of a node.
        public bool ContainsByDefault(T key)
        {
            Node node = this;
            int hash = EqualityComparer<T>.Default.GetHashCode(key);
            for (int shift = 0; ; shift += Bits)
            {
                if (shift > MaxShift)
                {
                    return node.Contains(key, hash, shift, EqualityComparer<T>.Default);
                }

                uint bit = Bit(hash, shift);
                if ((node.KeyMap & bit) != 0)
                {
                    return EqualityComparer<T>.Default.Equals(node.Keys[Index(node.KeyMap, bit)], key);
                }

                if ((node.ChildMap & bit) == 0)
                {
                    return false;
                }

                node = node.Children[Index(node.ChildMap, bit)];
            }
        }

        // The node with the key: this node when it holds it or changed in place, and a copy owned by the owner otherwise.
        public Node With(T key, int hash, int shift, IEqualityComparer<T> comparer, object? owner, ref bool changed)
        {
            if (shift > MaxShift)
            {
                if (IndexOfKey(Keys, key, comparer) >= 0)
                {
                    return this;
                }

                changed = true;
                return new Node(0, 0, [.. Keys, key], [], owner);
            }

            uint bit = Bit(hash, shift);
            int keyCount = PopCount(KeyMap);
            int childCount = PopCount(ChildMap);
            bool mine = owner is not null && ReferenceEquals(Owner, owner);
            if ((KeyMap & bit) != 0)
            {
                int at = Index(KeyMap, bit);
                T held = Keys[at];
                if (comparer.Equals(held, key))
                {
                    return this;
                }

                // Two keys share this place: both go down into a new child.
                changed = true;
                Node child = Pair(held, comparer.GetHashCode(held), key, hash, shift + Bits, owner);
                int childAt = Index(ChildMap, bit);
                if (mine)
                {
                    RemoveAt(Keys, keyCount, at);
                    Children = InsertAt(Children, childCount, childAt, child);
                    KeyMap &= ~bit;
                    ChildMap |= bit;
                    return this;
                }

                return new Node(KeyMap & ~bit, ChildMap | bit, Removed(Keys, keyCount, at), Inserted(Children, childCount, childAt, child), owner);
            }

            if ((ChildMap & bit) != 0)
            {
                int at = Index(ChildMap, bit);
                Node child = Children[at];
                Node next = child.With(key, hash, shift + Bits, comparer, owner, ref changed);
                if (next == child)
                {
                    return this;
                }

                if (mine)
                {
                    Children[at] = next;
                    return this;
                }

                return new Node(KeyMap, ChildMap, Share(Keys, keyCount, owner), Replaced(Children, childCount, at, next), owner);
            }

            changed = true;
            int keyAt = Index(KeyMap, bit);
            if (mine)
            {
                Keys = InsertAt(Keys, keyCount, keyAt, key);
                KeyMap |= bit;
                return this;
            }

            return new Node(KeyMap | bit, ChildMap, Inserted(Keys, keyCount, keyAt, key), Share(Children, childCount, owner), owner);
        }

        // The node without the key: this node when it lacks it or changed in place, null when it is left empty, and a copy owned by the
        // owner otherwise.
        public Node? Without(T key, int hash, int shift, IEqualityComparer<T> comparer, object? owner, ref bool changed)
        {
            if (shift > MaxShift)
            {
                int index = IndexOfKey(Keys, key, comparer);
                if (index < 0)
                {
                    return this;
                }

                changed = true;
                return Keys.Length == 1 ? null : new Node(0, 0, Removed(Keys, Keys.Length, index), [], owner);
            }

            uint bit = Bit(hash, shift);
            int keyCount = PopCount(KeyMap);
            int childCount = PopCount(ChildMap);
            bool mine = owner is not null && ReferenceEquals(Owner, owner);
            if ((KeyMap & bit) != 0)
            {
                int at = Index(KeyMap, bit);
                if (!comparer.Equals(Keys[at], key))
                {
                    return this;
                }

                changed = true;
                if (keyCount == 1 && childCount == 0)
                {
                    return null;
                }

                if (mine)
                {
                    RemoveAt(Keys, keyCount, at);
                    KeyMap &= ~bit;
                    return this;
                }

                return new Node(KeyMap & ~bit, ChildMap, Removed(Keys, keyCount, at), Share(Children, childCount, owner), owner);
            }

            if ((ChildMap & bit) == 0)
            {
                return this;
            }

            int childAt = Index(ChildMap, bit);
            Node child = Children[childAt];
            Node? next = child.Without(key, hash, shift + Bits, comparer, owner, ref changed);
            if (!changed)
            {
                return this;
            }

            if (next is null)
            {
                if (keyCount == 0 && childCount == 1)
                {
                    return null;
                }

                if (mine)
                {
                    RemoveAt(Children, childCount, childAt);
                    ChildMap &= ~bit;
                    return this;
                }

                return new Node(KeyMap, ChildMap & ~bit, Share(Keys, keyCount, owner), Removed(Children, childCount, childAt), owner);
            }

            // A child left with one key and no children gives the key back to this node, so that the trie stays as shallow as its keys.
            if (shift + Bits <= MaxShift && next.ChildMap == 0 && PopCount(next.KeyMap) == 1)
            {
                T moved = next.Keys[0];
                int keyAt = Index(KeyMap, bit);
                if (mine)
                {
                    RemoveAt(Children, childCount, childAt);
                    Keys = InsertAt(Keys, keyCount, keyAt, moved);
                    ChildMap &= ~bit;
                    KeyMap |= bit;
                    return this;
                }

                return new Node(KeyMap | bit, ChildMap & ~bit, Inserted(Keys, keyCount, keyAt, moved), Removed(Children, childCount, childAt), owner);
            }

            if (next == child)
            {
                return this;
            }

            if (mine)
            {
                Children[childAt] = next;
                return this;
            }

            return new Node(KeyMap, ChildMap, Share(Keys, keyCount, owner), Replaced(Children, childCount, childAt, next), owner);
        }

        private static Node Pair(T a, int hashA, T b, int hashB, int shift, object? owner)
        {
            if (shift > MaxShift)
            {
                return new Node(0, 0, [a, b], [], owner);
            }

            uint bitA = Bit(hashA, shift);
            uint bitB = Bit(hashB, shift);
            if (bitA == bitB)
            {
                return new Node(0, bitA, [], [Pair(a, hashA, b, hashB, shift + Bits, owner)], owner);
            }

            return new Node(bitA | bitB, 0, bitA < bitB ? [a, b] : [b, a], [], owner);
        }

        // The place of a key among the keys of one hash, with no delegate made.
        private static int IndexOfKey(T[] keys, T key, IEqualityComparer<T> comparer)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (comparer.Equals(keys[i], key))
                {
                    return i;
                }
            }

            return -1;
        }

        private static int PopCount(uint map) => System.Numerics.BitOperations.PopCount(map);

        private static uint Bit(int hash, int shift) => 1u << ((hash >>> shift) & Mask);

        private static int Index(uint map, uint bit) => PopCount(map & (bit - 1));

        // The items for a copy: the same array for a copy no builder owns, which no one changes in place, and an array of its own for a
        // builder's.
        private static TItem[] Share<TItem>(TItem[] items, int count, object? owner) => owner is null ? items : items.AsSpan(0, count).ToArray();

        private static TItem[] Inserted<TItem>(TItem[] items, int count, int at, TItem item)
        {
            var next = new TItem[count + 1];
            Array.Copy(items, next, at);
            next[at] = item;
            Array.Copy(items, at, next, at + 1, count - at);
            return next;
        }

        private static TItem[] Removed<TItem>(TItem[] items, int count, int at)
        {
            var next = new TItem[count - 1];
            Array.Copy(items, next, at);
            Array.Copy(items, at + 1, next, at, count - at - 1);
            return next;
        }

        private static TItem[] Replaced<TItem>(TItem[] items, int count, int at, TItem item)
        {
            TItem[] next = items.AsSpan(0, count).ToArray();
            next[at] = item;
            return next;
        }

        // Inserts in place, into a longer array when this one is full; a node holds at most one item for each of the 32 bits.
        private static TItem[] InsertAt<TItem>(TItem[] items, int count, int at, TItem item)
        {
            if (count == items.Length)
            {
                var grown = new TItem[Math.Min(Math.Max(count * 2, 2), 1 << Bits)];
                Array.Copy(items, grown, count);
                items = grown;
            }

            Array.Copy(items, at, items, at + 1, count - at);
            items[at] = item;
            return items;
        }

        private static void RemoveAt<TItem>(TItem[] items, int count, int at)
        {
            Array.Copy(items, at + 1, items, at, count - at - 1);
            items[count - 1] = default!;
        }
    }
}
