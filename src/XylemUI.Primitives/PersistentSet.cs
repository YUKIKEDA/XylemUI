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

    private PersistentSet(Node root, int count, IEqualityComparer<T> comparer, PersistentSet<T>? origin, T changed)
    {
        _root = root;
        Count = count;
        Comparer = comparer;
        Origin = origin;
        Changed = changed;
    }

    /// <inheritdoc/>
    public int Count { get; }

    /// <summary>
    /// Gets the equality the set finds its keys by.
    /// </summary>
    public IEqualityComparer<T> Comparer { get; }

    /// <summary>
    /// Gets the set this one was made from by one change, or <see langword="null"/> when it was made otherwise or its reader let it
    /// go (<see cref="ForgetOrigin"/>).
    /// </summary>
    public PersistentSet<T>? Origin { get; private set; }

    /// <summary>
    /// Gets the key this set changed from <see cref="Origin"/>.
    /// </summary>
    public T Changed { get; }

    /// <summary>
    /// Returns an empty set.
    /// </summary>
    /// <param name="comparer">The equality the set finds its keys by, or <see langword="null"/> for the key type's own.</param>
    /// <returns>The set.</returns>
    public static PersistentSet<T> Empty(IEqualityComparer<T>? comparer) =>
        new(new Node(0, 0, [], []), 0, comparer ?? EqualityComparer<T>.Default, null, default!);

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

        PersistentSet<T> result = Empty((set as HashSet<T>)?.Comparer);
        Node root = result._root;
        int count = 0;
        foreach (T key in set)
        {
            Node next = root.With(key, result.Comparer.GetHashCode(key), 0, result.Comparer);
            if (next != root)
            {
                count++;
                root = next;
            }
        }

        return new PersistentSet<T>(root, count, result.Comparer, null, default!);
    }

    /// <summary>
    /// Returns a set with a key added, which remembers this set; this set when it holds the key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The set.</returns>
    public PersistentSet<T> With(T key)
    {
        Node root = _root.With(key, Comparer.GetHashCode(key), 0, Comparer);
        return root == _root ? this : new PersistentSet<T>(root, Count + 1, Comparer, this, key);
    }

    /// <summary>
    /// Returns a set without a key, which remembers this set; this set when it does not hold the key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The set.</returns>
    public PersistentSet<T> Without(T key)
    {
        Node? root = _root.Without(key, Comparer.GetHashCode(key), 0, Comparer);
        return root == _root ? this : new PersistentSet<T>(root ?? new Node(0, 0, [], []), Count - 1, Comparer, this, key);
    }

    /// <summary>
    /// Lets the set this one was made from go, once a reader has read the change: a long chain of sets would otherwise stay alive.
    /// </summary>
    public void ForgetOrigin() => Origin = null;

    /// <inheritdoc/>
    public bool Contains(T item) => _root.Contains(item, Comparer.GetHashCode(item), 0, Comparer);

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        var nodes = new Stack<Node>();
        nodes.Push(_root);
        while (nodes.Count > 0)
        {
            Node node = nodes.Pop();
            foreach (T key in node.Keys)
            {
                yield return key;
            }

            foreach (Node child in node.Children)
            {
                nodes.Push(child);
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

    // A node of the trie: the keys whose hash ends here, and the children for the hashes that go on, each found by a bit of its own
    // in a map. Past the last shift, a node holds the keys of one hash with no map.
    private sealed class Node(uint keyMap, uint childMap, T[] keys, Node[] children)
    {
        public readonly uint KeyMap = keyMap;
        public readonly uint ChildMap = childMap;
        public readonly T[] Keys = keys;
        public readonly Node[] Children = children;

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

        public Node With(T key, int hash, int shift, IEqualityComparer<T> comparer)
        {
            if (shift > MaxShift)
            {
                return IndexOfKey(Keys, key, comparer) >= 0 ? this : new Node(0, 0, [.. Keys, key], []);
            }

            uint bit = Bit(hash, shift);
            if ((KeyMap & bit) != 0)
            {
                int at = Index(KeyMap, bit);
                T held = Keys[at];
                if (comparer.Equals(held, key))
                {
                    return this;
                }

                // Two keys share this place: both go down into a new child.
                Node child = Pair(held, comparer.GetHashCode(held), key, hash, shift + Bits, comparer);
                int childAt = Index(ChildMap, bit);
                return new Node(KeyMap & ~bit, ChildMap | bit, Removed(Keys, at), Inserted(Children, childAt, child));
            }

            if ((ChildMap & bit) != 0)
            {
                int at = Index(ChildMap, bit);
                Node child = Children[at];
                Node next = child.With(key, hash, shift + Bits, comparer);
                return next == child ? this : new Node(KeyMap, ChildMap, Keys, Replaced(Children, at, next));
            }

            return new Node(KeyMap | bit, ChildMap, Inserted(Keys, Index(KeyMap, bit), key), Children);
        }

        // The node without the key: this node when it lacks it, or null when it is left empty.
        public Node? Without(T key, int hash, int shift, IEqualityComparer<T> comparer)
        {
            if (shift > MaxShift)
            {
                int index = IndexOfKey(Keys, key, comparer);
                return index < 0 ? this
                    : Keys.Length == 1 ? null
                    : new Node(0, 0, Removed(Keys, index), []);
            }

            uint bit = Bit(hash, shift);
            if ((KeyMap & bit) != 0)
            {
                int at = Index(KeyMap, bit);
                if (!comparer.Equals(Keys[at], key))
                {
                    return this;
                }

                return Keys.Length == 1 && Children.Length == 0 ? null : new Node(KeyMap & ~bit, ChildMap, Removed(Keys, at), Children);
            }

            if ((ChildMap & bit) == 0)
            {
                return this;
            }

            int childAt = Index(ChildMap, bit);
            Node child = Children[childAt];
            Node? next = child.Without(key, hash, shift + Bits, comparer);
            if (next == child)
            {
                return this;
            }

            if (next is null)
            {
                return Keys.Length == 0 && Children.Length == 1 ? null : new Node(KeyMap, ChildMap & ~bit, Keys, Removed(Children, childAt));
            }

            // A child left with one key and no children gives the key back to this node, so that the trie stays as shallow as its keys.
            if (next.Children.Length == 0 && next.Keys.Length == 1 && shift + Bits <= MaxShift)
            {
                return new Node(KeyMap | bit, ChildMap & ~bit, Inserted(Keys, Index(KeyMap, bit), next.Keys[0]), Removed(Children, childAt));
            }

            return new Node(KeyMap, ChildMap, Keys, Replaced(Children, childAt, next));
        }

        private static Node Pair(T a, int hashA, T b, int hashB, int shift, IEqualityComparer<T> comparer)
        {
            if (shift > MaxShift)
            {
                return new Node(0, 0, [a, b], []);
            }

            uint bitA = Bit(hashA, shift);
            uint bitB = Bit(hashB, shift);
            if (bitA == bitB)
            {
                return new Node(0, bitA, [], [Pair(a, hashA, b, hashB, shift + Bits, comparer)]);
            }

            return new Node(bitA | bitB, 0, bitA < bitB ? [a, b] : [b, a], []);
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

        private static uint Bit(int hash, int shift) => 1u << ((hash >>> shift) & Mask);

        private static int Index(uint map, uint bit) => System.Numerics.BitOperations.PopCount(map & (bit - 1));

        private static TItem[] Inserted<TItem>(TItem[] items, int at, TItem item)
        {
            var next = new TItem[items.Length + 1];
            Array.Copy(items, next, at);
            next[at] = item;
            Array.Copy(items, at, next, at + 1, items.Length - at);
            return next;
        }

        private static TItem[] Removed<TItem>(TItem[] items, int at)
        {
            var next = new TItem[items.Length - 1];
            Array.Copy(items, next, at);
            Array.Copy(items, at + 1, next, at, items.Length - at - 1);
            return next;
        }

        private static TItem[] Replaced<TItem>(TItem[] items, int at, TItem item)
        {
            var next = (TItem[])items.Clone();
            next[at] = item;
            return next;
        }
    }
}
