namespace XylemUI;

// The B+ tree that holds the items and their keys in leaves, with the count of each child in its branch (design §3.4,
// "並びの一部の差し替え", questions 5, 24, and 25).
public sealed partial class ListSignal<T, TKey>
{
    private const int LeafCapacity = 64;
    private const int Fanout = 16;

    // The most items one insertion step puts in: the list of new leaves stays far below the large object heap.
    private const int MaxInsertStep = LeafCapacity * 1024;

    // Items and keys are staged in chunks of 512: a chunk stays below the large object heap for items of up to 160 bytes, and the list
    // of chunks for a million items is 16 KB.
    private const int StageShift = 9;

    // Shared by every list of the closed type: only the UI thread writes a list, and no write runs inside another, which _writing
    // makes sure of (a part that takes a splice writes no list of the same type while the splice runs).
    private static readonly List<Node> _added = [];
    private static readonly List<Node> _sequence = [];
    private static readonly List<Node> _next = [];
    private static readonly T[] _scratchItems = new T[LeafCapacity];
    private static readonly TKey[] _scratchKeys = new TKey[LeafCapacity];
    private static TKey[][] _staged = [];
    private static T[][] _stagedItems = [];
    private static bool _writing;

    private Node _root;

    // The leaf of the last read by index and the index of its first item; null after a change of the tree.
    private Leaf? _readLeaf;
    private int _readStart;

    // A key maps to its leaf; to null while an insertion has checked it and not yet put it in a leaf.
    private SegmentedHashMap<TKey, Leaf?> _leafOf;

    /// <summary>
    /// Checks the tree's shape, its counts, and its key table.
    /// </summary>
    /// <returns>A description of the first broken rule, or <see langword="null"/>.</returns>
    internal string? Violation()
    {
        string? violation = null;
        DepthOf(_root, ref violation);
        if (violation is null && _leafOf.Count != (_slotOf is not null ? 0 : _root.Count - (_counted is null ? 0 : _root.Counted)))
        {
            violation = "the key table does not hold one entry per item";
        }

        return violation;
    }

    /// <summary>
    /// Gets the length of the longest array the key table holds, in bytes.
    /// </summary>
    /// <returns>The length in bytes.</returns>
    internal int LargestKeyTableArrayBytes() => _leafOf.LargestArrayBytes();

    /// <summary>
    /// Returns the index of the item whose slot is a slot, in the slot mode, in time in proportion to the logarithm of the count.
    /// </summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The index, or -1 when no item has the slot.</returns>
    internal int IndexOfSlot(ListSlot slot)
    {
        if (slot.Leaf is not Leaf leaf)
        {
            return -1;
        }

        int offset = 0;
        while (!ReferenceEquals(_slotOf!(leaf.Items[offset]), slot))
        {
            offset++;
        }

        return IndexUp(leaf, offset);
    }

    /// <summary>
    /// Gets the number of the counted items, in the counted mode.
    /// </summary>
    internal int CountedTotal => _root.Counted;

    /// <summary>
    /// Returns whether the key table holds a key, also one an insertion has checked and not yet put in a leaf.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the table holds it.</returns>
    internal bool HoldsKey(TKey key) => _leafOf.TryGetValue(key, out _);

    /// <summary>
    /// Returns the number of counted items before an index, in time in proportion to the logarithm of the count.
    /// </summary>
    /// <param name="index">The index, at most <see cref="Count"/>.</param>
    /// <returns>The number of counted items before it.</returns>
    internal int CountedBefore(int index)
    {
        if (index >= _root.Count)
        {
            return _root.Counted;
        }

        Node node = _root;
        int counted = 0;
        while (node is Branch branch)
        {
            int i = 0;
            while (i < branch.Size - 1 && index >= branch.Counts[i])
            {
                index -= branch.Counts[i];
                counted += branch.CountedOf[i];
                i++;
            }

            node = branch.Children[i];
        }

        var leaf = (Leaf)node;
        for (int j = 0; j < index; j++)
        {
            if (_counted!(leaf.Items[j]))
            {
                counted++;
            }
        }

        return counted;
    }

    /// <summary>
    /// Returns the index of the counted item with a number, in time in proportion to the logarithm of the count.
    /// </summary>
    /// <param name="number">The number of counted items before it.</param>
    /// <returns>The index, or -1 when there are not so many counted items.</returns>
    internal int IndexOfCounted(int number) => IndexOfNth(number, counted: true);

    /// <summary>
    /// Returns the index of the item not counted with a number, in time in proportion to the logarithm of the count.
    /// </summary>
    /// <param name="number">The number of items not counted before it.</param>
    /// <returns>The index, or -1 when there are not so many items not counted.</returns>
    internal int IndexOfUncounted(int number) => IndexOfNth(number, counted: false);

    private int IndexOfNth(int number, bool counted)
    {
        int total = counted ? _root.Counted : _root.Count - _root.Counted;
        if ((uint)number >= (uint)total)
        {
            return -1;
        }

        Node node = _root;
        int index = 0;
        while (node is Branch branch)
        {
            int i = 0;
            while (i < branch.Size - 1)
            {
                int n = counted ? branch.CountedOf[i] : branch.Counts[i] - branch.CountedOf[i];
                if (number < n)
                {
                    break;
                }

                number -= n;
                index += branch.Counts[i];
                i++;
            }

            node = branch.Children[i];
        }

        var leaf = (Leaf)node;
        for (int j = 0; j < leaf.Count; j++)
        {
            if (_counted!(leaf.Items[j]) == counted && number-- == 0)
            {
                return index + j;
            }
        }

        return -1;
    }

    // Whether an item's key is in the key table: every item's, in the counted mode those of the items not counted, and in the slot
    // mode none.
    private bool Hashed(T item) => _slotOf is null && (_counted is null || !_counted(item));

    // Records the leaf an item is in: in its slot, or in the key table.
    private void Place(T item, TKey key, Leaf leaf)
    {
        if (_slotOf is not null)
        {
            _slotOf(item).Leaf = leaf;
        }
        else if (Hashed(item))
        {
            _leafOf.SetExisting(key, leaf);
        }
    }

    private void Recount(Leaf leaf)
    {
        if (_counted is null)
        {
            leaf.Counted = leaf.Count;
            return;
        }

        int counted = 0;
        for (int j = 0; j < leaf.Count; j++)
        {
            if (_counted(leaf.Items[j]))
            {
                counted++;
            }
        }

        leaf.Counted = counted;
    }

    private static Leaf FirstLeaf(Node node)
    {
        while (node is Branch branch)
        {
            node = branch.Children[0];
        }

        return (Leaf)node;
    }

    private static Leaf? NextLeaf(Leaf leaf)
    {
        Node node = leaf;
        for (Branch? parent = node.Parent; parent is not null; node = parent, parent = parent.Parent)
        {
            int at = parent.IndexOf(node);
            if (at + 1 < parent.Size)
            {
                return FirstLeaf(parent.Children[at + 1]);
            }
        }

        return null;
    }

    private static TKey StagedKey(int index) => _staged[index >> StageShift][index & ((1 << StageShift) - 1)];

    private static T StagedItem(int index) => _stagedItems[index >> StageShift][index & ((1 << StageShift) - 1)];

    // Groups nodes of one depth into branches of the depth above.
    private static List<Node> Group(List<Node> nodes, List<Node> into)
    {
        into.Clear();
        int chunks = ChunksOf(nodes.Count, Fanout);
        int k = 0;
        for (int c = 0; c < chunks; c++)
        {
            var branch = new Branch { Size = ChunkSize(nodes.Count, chunks, c) };
            for (int j = 0; j < branch.Size; j++, k++)
            {
                branch.Children[j] = nodes[k];
                nodes[k].Parent = branch;
            }

            branch.Sum();
            into.Add(branch);
        }

        return into;
    }

    private static void RefreshUp(Node node)
    {
        for (Branch? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            parent.Sum();
        }
    }

    private static int ChunksOf(int total, int capacity) => (total + capacity - 1) / capacity;

    private static int ChunkSize(int total, int chunks, int chunk) => (total / chunks) + (chunk < total % chunks ? 1 : 0);

    private static Leaf Find(Node root, int index, out int offset)
    {
        Node node = root;
        while (node is Branch branch)
        {
            int i = 0;
            while (i < branch.Size - 1 && index >= branch.Counts[i])
            {
                index -= branch.Counts[i];
                i++;
            }

            node = branch.Children[i];
        }

        offset = index;
        return (Leaf)node;
    }

    private Leaf Find(int index, out int offset) => Find(_root, index, out offset);

    private static int IndexIn(Leaf leaf, TKey key)
    {
        int index = 0;
        EqualityComparer<TKey> comparer = EqualityComparer<TKey>.Default;
        while (!comparer.Equals(leaf.Keys[index], key))
        {
            index++;
        }

        return IndexUp(leaf, index);
    }

    // The index of the item at an offset in a leaf: the offset and the counts of the subtrees before the leaf's path.
    private static int IndexUp(Leaf leaf, int index)
    {
        Node node = leaf;
        for (Branch? parent = node.Parent; parent is not null; node = parent, parent = parent.Parent)
        {
            for (int i = 0; parent.Children[i] != node; i++)
            {
                index += parent.Counts[i];
            }
        }

        return index;
    }

    // Takes the keys of the items [start, start + count) out of the key table; the leaves keep them.
    private void ForgetKeys(int start, int count)
    {
        if (count == 0)
        {
            return;
        }

        Leaf? leaf = Find(start, out int offset);
        while (count > 0 && leaf is not null)
        {
            int n = Math.Min(leaf.Count - offset, count);
            for (int j = offset; j < offset + n; j++)
            {
                if (_slotOf is not null)
                {
                    _slotOf(leaf.Items[j]).Leaf = null;
                }
                else if (Hashed(leaf.Items[j]))
                {
                    _leafOf.Remove(leaf.Keys[j]);
                }
            }

            count -= n;
            leaf = NextLeaf(leaf);
            offset = 0;
        }
    }

    // Puts back the keys that ForgetKeys took out.
    private void RememberKeys(int start, int count)
    {
        if (count == 0)
        {
            return;
        }

        Leaf? leaf = Find(start, out int offset);
        while (count > 0 && leaf is not null)
        {
            int n = Math.Min(leaf.Count - offset, count);
            for (int j = offset; j < offset + n; j++)
            {
                if (_slotOf is not null)
                {
                    _slotOf(leaf.Items[j]).Leaf = leaf;
                }
                else if (Hashed(leaf.Items[j]))
                {
                    _leafOf.TryAdd(leaf.Keys[j], leaf);
                }
            }

            count -= n;
            leaf = NextLeaf(leaf);
            offset = 0;
        }
    }

    // Takes the items from the source, computes their keys once, keeps both for the insertion, and enters the keys into the key
    // table with no leaf. When a key is already there, takes out the keys it entered and returns false; when the source or the key
    // function throws, takes them out and lets the exception go on.
    private bool Stage<TSource>(ref TSource source, out int count)
        where TSource : IListSource<T>, allows ref struct
    {
        count = 0;
        try
        {
            return TryStage(ref source, ref count);
        }
        catch
        {
            Unstage(count);
            throw;
        }
    }

    private bool TryStage<TSource>(ref TSource source, ref int count)
        where TSource : IListSource<T>, allows ref struct
    {
        while (source.TryNext(out T item))
        {
            int chunk = count >> StageShift;
            if (chunk == _staged.Length)
            {
                int length = Math.Max(4, _staged.Length * 2);
                TKey[][] keys = new TKey[length][];
                T[][] items = new T[length][];
                Array.Copy(_staged, keys, _staged.Length);
                Array.Copy(_stagedItems, items, _stagedItems.Length);
                for (int c = _staged.Length; c < length; c++)
                {
                    keys[c] = new TKey[1 << StageShift];
                    items[c] = new T[1 << StageShift];
                }

                (_staged, _stagedItems) = (keys, items);
            }

            TKey key = _key(item);
            if (IsNull(key) || (Hashed(item) && !_leafOf.TryAdd(key, null)))
            {
                Unstage(count);
                count = 0;
                return false;
            }

            int at = count & ((1 << StageShift) - 1);
            _stagedItems[chunk][at] = item;
            _staged[chunk][at] = key;
            count++;
        }

        return true;
    }

    // Takes the keys of the staged items out of the key table, and clears them.
    private void Unstage(int count)
    {
        for (int j = 0; j < count; j++)
        {
            if (Hashed(StagedItem(j)))
            {
                _leafOf.Remove(StagedKey(j));
            }
        }

        ClearStaged(count);
    }

    private static void ClearStaged(int count)
    {
        for (int c = 0; c < ChunksOf(count, 1 << StageShift); c++)
        {
            Array.Clear(_staged[c]);
            Array.Clear(_stagedItems[c]);
        }
    }

    // Replaces the tree and the key table with new ones that hold the source's items; when two keys are equal, keeps the old ones and
    // returns false.
    private bool TryBuild<TSource>(ref TSource source, bool notify)
        where TSource : IListSource<T>, allows ref struct
    {
        BeginWrite();
        SegmentedHashMap<TKey, Leaf?> previous = _leafOf;
        try
        {
            _leafOf = new SegmentedHashMap<TKey, Leaf?>();
            bool staged;
            int count;
            try
            {
                staged = Stage(ref source, out count);
            }
            catch
            {
                _leafOf = previous;
                throw;
            }

            if (!staged)
            {
                _leafOf = previous;
                return false;
            }

            int removed = _root.Count;
            if (notify)
            {
                NotifyRemoving(0, removed);
            }

            if (_slotOf is not null)
            {
                ForgetKeys(0, removed);
            }

            _root = new Leaf();
            _readLeaf = null;
            InsertRange(0, count);
            if (notify)
            {
                NotifyInserted(0, count);
                NotifySpliced(0, removed, count);
            }

            return true;
        }
        finally
        {
            _writing = false;
        }
    }

    // Starts a write of a list of the closed type, which no other write may be inside of: they share the staged items.
    private static void BeginWrite()
    {
        if (_writing)
        {
            throw new InvalidOperationException("A list signal was written while another list signal of its type was being written.");
        }

        _writing = true;
    }

    // Puts the staged items before the item at an index.
    private void InsertRange(int index, int count)
    {
        _readLeaf = null;
        for (int done = 0; done < count; )
        {
            int n = Math.Min(MaxInsertStep, count - done);
            InsertStep(index + done, n, done);
            done += n;
        }

        ClearStaged(count);
    }

    private void InsertStep(int index, int length, int stagedStart)
    {
        Leaf leaf = Find(index, out int offset);
        int total = leaf.Count + length;
        if (total <= LeafCapacity)
        {
            Array.Copy(leaf.Items, offset, leaf.Items, offset + length, leaf.Count - offset);
            Array.Copy(leaf.Keys, offset, leaf.Keys, offset + length, leaf.Count - offset);
            for (int i = 0; i < length; i++)
            {
                T item = StagedItem(stagedStart + i);
                TKey key = StagedKey(stagedStart + i);
                leaf.Items[offset + i] = item;
                leaf.Keys[offset + i] = key;
                Place(item, key, leaf);
            }

            leaf.Count = total;
            Recount(leaf);
            RefreshUp(leaf);
            return;
        }

        // The leaf's entries, with the new items in their place, spread over the fewest leaves; the first is the leaf itself.
        int held = leaf.Count;
        Array.Copy(leaf.Items, _scratchItems, held);
        Array.Copy(leaf.Keys, _scratchKeys, held);
        int chunks = ChunksOf(total, LeafCapacity);
        _added.Clear();
        int at = 0;
        for (int c = 0; c < chunks; c++)
        {
            Leaf target = c == 0 ? leaf : new Leaf();
            target.Count = ChunkSize(total, chunks, c);
            for (int j = 0; j < target.Count; j++, at++)
            {
                T item;
                TKey key;
                if (at < offset)
                {
                    item = _scratchItems[at];
                    key = _scratchKeys[at];
                }
                else if (at < offset + length)
                {
                    item = StagedItem(stagedStart + at - offset);
                    key = StagedKey(stagedStart + at - offset);
                }
                else
                {
                    item = _scratchItems[at - length];
                    key = _scratchKeys[at - length];
                }

                target.Items[j] = item;
                target.Keys[j] = key;
                if (c > 0 || at >= offset)
                {
                    Place(item, key, target);
                }
            }

            Recount(target);

            if (c == 0)
            {
                Array.Clear(leaf.Items, leaf.Count, LeafCapacity - leaf.Count);
                Array.Clear(leaf.Keys, leaf.Count, LeafCapacity - leaf.Count);
            }
            else
            {
                _added.Add(target);
            }
        }

        Array.Clear(_scratchItems);
        Array.Clear(_scratchKeys);
        InsertAfter(leaf, _added);
    }

    // Puts new nodes after a node of the same depth, splitting the parent and the nodes above it when they overflow.
    private void InsertAfter(Node after, List<Node> added)
    {
        while (true)
        {
            Branch? parent = after.Parent;
            if (parent is null)
            {
                _sequence.Clear();
                _sequence.Add(after);
                _sequence.AddRange(added);
                List<Node> level = _sequence;
                List<Node> other = _next;
                while (level.Count > 1)
                {
                    List<Node> grouped = Group(level, other);
                    other = level;
                    level = grouped;
                }

                _root = level[0];
                _root.Parent = null;
                _sequence.Clear();
                _next.Clear();
                added.Clear();
                return;
            }

            int at = parent.IndexOf(after) + 1;
            int total = parent.Size + added.Count;
            if (total <= Fanout)
            {
                Array.Copy(parent.Children, at, parent.Children, at + added.Count, parent.Size - at);
                for (int i = 0; i < added.Count; i++)
                {
                    parent.Children[at + i] = added[i];
                    added[i].Parent = parent;
                }

                parent.Size = total;
                parent.Sum();
                RefreshUp(parent);
                added.Clear();
                return;
            }

            _sequence.Clear();
            for (int i = 0; i < at; i++)
            {
                _sequence.Add(parent.Children[i]);
            }

            _sequence.AddRange(added);
            for (int i = at; i < parent.Size; i++)
            {
                _sequence.Add(parent.Children[i]);
            }

            int chunks = ChunksOf(total, Fanout);
            _next.Clear();
            int k = 0;
            for (int c = 0; c < chunks; c++)
            {
                Branch target = c == 0 ? parent : new Branch();
                target.Size = ChunkSize(total, chunks, c);
                for (int j = 0; j < target.Size; j++, k++)
                {
                    target.Children[j] = _sequence[k];
                    _sequence[k].Parent = target;
                }

                Array.Clear(target.Children, target.Size, Fanout - target.Size);
                target.Sum();
                if (c > 0)
                {
                    _next.Add(target);
                }
            }

            added.Clear();
            added.AddRange(_next);
            _sequence.Clear();
            _next.Clear();
            after = parent;
        }
    }

    // Removes the items [start, start + count); their keys are already out of the key table.
    private void RemoveRange(int start, int count)
    {
        _readLeaf = null;
        if (count == 0)
        {
            return;
        }

        RemoveFrom(_root, start, start + count);
        while (_root is Branch { Size: 1 } single)
        {
            _root = single.Children[0];
            _root.Parent = null;
        }

        if (_root is Branch { Size: 0 })
        {
            _root = new Leaf();
        }
    }

    // Removes the items [start, end) of a node's own items, then merges the children left below half their capacity.
    private void RemoveFrom(Node node, int start, int end)
    {
        if (node is Leaf leaf)
        {
            Array.Copy(leaf.Items, end, leaf.Items, start, leaf.Count - end);
            Array.Copy(leaf.Keys, end, leaf.Keys, start, leaf.Count - end);
            int count = leaf.Count - (end - start);
            Array.Clear(leaf.Items, count, leaf.Count - count);
            Array.Clear(leaf.Keys, count, leaf.Count - count);
            leaf.Count = count;
            Recount(leaf);
            return;
        }

        var branch = (Branch)node;
        int childStart = 0;
        int i = 0;
        while (i < branch.Size && childStart < end)
        {
            int childCount = branch.Counts[i];
            int childEnd = childStart + childCount;
            if (childEnd <= start)
            {
                i++;
            }
            else if (start <= childStart && childEnd <= end)
            {
                branch.RemoveAt(i);
            }
            else
            {
                RemoveFrom(branch.Children[i], Math.Max(start, childStart) - childStart, Math.Min(end, childEnd) - childStart);
                branch.SetSummary(i);
                i++;
            }

            childStart = childEnd;
        }

        Rebalance(branch);
        branch.Sum();
    }

    private void Rebalance(Branch branch)
    {
        int i = 0;
        while (i < branch.Size && branch.Size > 1)
        {
            Node child = branch.Children[i];
            if (!child.IsSmall)
            {
                i++;
                continue;
            }

            int left = i + 1 < branch.Size ? i : i - 1;
            if (child is Leaf)
            {
                MergeLeaves(branch, left);
            }
            else
            {
                MergeBranches(branch, left);
            }

            i = left;
        }
    }

    // Puts the entries of two neighboring leaves into the first when they fit, or spreads them evenly over both.
    private void MergeLeaves(Branch parent, int left)
    {
        var a = (Leaf)parent.Children[left];
        var b = (Leaf)parent.Children[left + 1];
        int total = a.Count + b.Count;
        if (total <= LeafCapacity)
        {
            for (int j = 0; j < b.Count; j++)
            {
                a.Items[a.Count + j] = b.Items[j];
                a.Keys[a.Count + j] = b.Keys[j];
                Place(b.Items[j], b.Keys[j], a);
            }

            a.Count = total;
            Recount(a);
            parent.RemoveAt(left + 1);
            parent.SetSummary(left);
            return;
        }

        int wanted = total / 2;
        if (a.Count < wanted)
        {
            int moved = wanted - a.Count;
            for (int j = 0; j < moved; j++)
            {
                a.Items[a.Count + j] = b.Items[j];
                a.Keys[a.Count + j] = b.Keys[j];
                Place(b.Items[j], b.Keys[j], a);
            }

            Array.Copy(b.Items, moved, b.Items, 0, b.Count - moved);
            Array.Copy(b.Keys, moved, b.Keys, 0, b.Count - moved);
            Array.Clear(b.Items, b.Count - moved, moved);
            Array.Clear(b.Keys, b.Count - moved, moved);
            a.Count += moved;
            b.Count -= moved;
        }
        else
        {
            int moved = a.Count - wanted;
            Array.Copy(b.Items, 0, b.Items, moved, b.Count);
            Array.Copy(b.Keys, 0, b.Keys, moved, b.Count);
            for (int j = 0; j < moved; j++)
            {
                b.Items[j] = a.Items[wanted + j];
                b.Keys[j] = a.Keys[wanted + j];
                Place(b.Items[j], b.Keys[j], b);
            }

            Array.Clear(a.Items, wanted, moved);
            Array.Clear(a.Keys, wanted, moved);
            a.Count = wanted;
            b.Count += moved;
        }

        Recount(a);
        Recount(b);
        parent.SetSummary(left);
        parent.SetSummary(left + 1);
    }

    // The same for two neighboring branches and their children.
    private static void MergeBranches(Branch parent, int left)
    {
        var a = (Branch)parent.Children[left];
        var b = (Branch)parent.Children[left + 1];
        int total = a.Size + b.Size;
        int wanted = total <= Fanout ? total : total / 2;
        if (a.Size < wanted)
        {
            int moved = wanted - a.Size;
            for (int j = 0; j < moved; j++)
            {
                a.Children[a.Size + j] = b.Children[j];
                b.Children[j].Parent = a;
            }

            Array.Copy(b.Children, moved, b.Children, 0, b.Size - moved);
            Array.Clear(b.Children, b.Size - moved, moved);
            a.Size += moved;
            b.Size -= moved;
        }
        else
        {
            int moved = a.Size - wanted;
            Array.Copy(b.Children, 0, b.Children, moved, b.Size);
            for (int j = 0; j < moved; j++)
            {
                b.Children[j] = a.Children[wanted + j];
                b.Children[j].Parent = b;
            }

            Array.Clear(a.Children, wanted, moved);
            a.Size = wanted;
            b.Size += moved;
        }

        a.Sum();
        parent.SetSummary(left);
        if (b.Size == 0)
        {
            parent.RemoveAt(left + 1);
        }
        else
        {
            b.Sum();
            parent.SetSummary(left + 1);
        }
    }

    private int DepthOf(Node node, ref string? violation)
    {
        if (node is Leaf leaf)
        {
            int counted = 0;
            for (int j = 0; j < leaf.Count; j++)
            {
                if (_slotOf is not null)
                {
                    if (_slotOf(leaf.Items[j]).Leaf != leaf)
                    {
                        violation ??= "an item's slot does not name its leaf";
                    }
                }
                else if (!Hashed(leaf.Items[j]))
                {
                    counted++;
                }
                else if (!_leafOf.TryGetValue(leaf.Keys[j], out Leaf? owner) || owner != leaf)
                {
                    violation ??= "a key's table entry does not name its leaf";
                }
            }

            if (leaf.Counted != (_counted is null ? leaf.Count : counted))
            {
                violation ??= "a leaf's count of counted items is stale";
            }

            if (leaf.Count > LeafCapacity || (leaf.Count == 0 && leaf != _root))
            {
                violation ??= "a leaf is empty or over its capacity";
            }

            return 0;
        }

        var branch = (Branch)node;
        int depth = -1;
        int count = 0;
        int countedTotal = 0;
        for (int i = 0; i < branch.Size; i++)
        {
            Node child = branch.Children[i];
            if (child.Parent != branch)
            {
                violation ??= "a child does not point to its parent";
            }

            if (branch.Counts[i] != child.Count || branch.CountedOf[i] != child.Counted)
            {
                violation ??= "a branch's count of a child is stale";
            }

            int childDepth = DepthOf(child, ref violation);
            if (depth >= 0 && childDepth != depth)
            {
                violation ??= "the leaves are not all at one depth";
            }

            depth = childDepth;
            count += child.Count;
            countedTotal += child.Counted;
        }

        if (count != branch.Count || countedTotal != branch.Counted || branch.Size == 0)
        {
            violation ??= "a branch's count is not its children's";
        }

        return depth + 1;
    }

    private abstract class Node
    {
        public Branch? Parent;
        public int Count;

        // The number of counted items: in the counted mode those the list's function picks, otherwise every item.
        public int Counted;

        public abstract bool IsSmall { get; }
    }

    private sealed class Leaf : Node
    {
        public readonly T[] Items = new T[LeafCapacity];
        public readonly TKey[] Keys = new TKey[LeafCapacity];

        public override bool IsSmall => Count < LeafCapacity / 2;
    }

    private sealed class Branch : Node
    {
        public readonly Node[] Children = new Node[Fanout];
        public readonly int[] Counts = new int[Fanout];
        public readonly int[] CountedOf = new int[Fanout];
        public int Size;

        public override bool IsSmall => Size < Fanout / 2;

        public int IndexOf(Node child) => Array.IndexOf(Children, child, 0, Size);

        // Reads each child's count into the cache, and the branch's own from them.
        public void Sum()
        {
            int count = 0;
            int counted = 0;
            for (int i = 0; i < Size; i++)
            {
                Counts[i] = Children[i].Count;
                CountedOf[i] = Children[i].Counted;
                count += Counts[i];
                counted += CountedOf[i];
            }

            Count = count;
            Counted = counted;
        }

        public void SetSummary(int i)
        {
            Counts[i] = Children[i].Count;
            CountedOf[i] = Children[i].Counted;
        }

        public void RemoveAt(int i)
        {
            int after = Size - i - 1;
            Array.Copy(Children, i + 1, Children, i, after);
            Array.Copy(Counts, i + 1, Counts, i, after);
            Array.Copy(CountedOf, i + 1, CountedOf, i, after);
            Size--;
            Children[Size] = null!;
        }
    }
}
