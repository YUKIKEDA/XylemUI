using System.Runtime.CompilerServices;

namespace XylemUI;

/// <summary>
/// The summary that a <see cref="SummedTree{TItem, TSummary, TOps}"/> keeps for each node: how it sums a leaf's items, how it adds
/// two summaries, and the item that an insertion of a number of items puts in. The default summary is the sum of no items.
/// </summary>
/// <typeparam name="TItem">The type of an item.</typeparam>
/// <typeparam name="TSummary">The type of a summary.</typeparam>
internal interface ITreeSummary<TItem, TSummary>
    where TSummary : struct, IEquatable<TSummary>
{
    /// <summary>
    /// Gets the item that <see cref="SummedTree{TItem, TSummary, TOps}.Insert(int, int)"/> puts in.
    /// </summary>
    static abstract TItem Empty { get; }

    /// <summary>
    /// Returns the summary of a leaf's items.
    /// </summary>
    /// <param name="items">The items.</param>
    /// <returns>The summary.</returns>
    static abstract TSummary Of(ReadOnlySpan<TItem> items);

    /// <summary>
    /// Returns the summary of two runs of items, one after the other.
    /// </summary>
    /// <param name="a">The first run's summary.</param>
    /// <param name="b">The second run's summary.</param>
    /// <returns>The summary.</returns>
    static abstract TSummary Add(in TSummary a, in TSummary b);
}

/// <summary>
/// A B+ tree of items by index whose branches hold the number of items and a summary of each child, the shape of zed's
/// <c>SumTree</c> changed in place (design §3.4, "並びの一部の差し替え", questions 5 and 25): a splice costs in proportion to the
/// items it changes and the logarithm of the count, and no array of it reaches the large object heap. The reads walk the nodes
/// from the root (<see cref="Root"/>); <see cref="LengthTree"/> and the lines of a grid of tiles (<see cref="TileLines"/>) do.
/// </summary>
/// <typeparam name="TItem">The type of an item.</typeparam>
/// <typeparam name="TSummary">The type of a summary.</typeparam>
/// <typeparam name="TOps">The summary's operations.</typeparam>
internal sealed class SummedTree<TItem, TSummary, TOps>
    where TSummary : struct, IEquatable<TSummary>
    where TOps : struct, ITreeSummary<TItem, TSummary>
{
    /// <summary>
    /// The most items a leaf holds.
    /// </summary>
    internal const int LeafCapacity = 64;

    /// <summary>
    /// The most children a branch holds.
    /// </summary>
    internal const int Fanout = 16;

    // The most items one insertion step puts in: the list of new leaves stays far below the large object heap.
    private const int MaxInsertStep = LeafCapacity * 1024;

    private readonly List<Node> _added = [];
    private readonly List<Node> _sequence = [];
    private readonly List<Node> _next = [];
    private readonly TItem[] _scratch = new TItem[LeafCapacity];
    private Node _root = new Leaf();

    /// <summary>
    /// Gets the root, from which the reads walk.
    /// </summary>
    internal Node Root => _root;

    /// <summary>
    /// Gets the number of items.
    /// </summary>
    internal int Count => _root.Count;

    /// <summary>
    /// Gets the summary of every item.
    /// </summary>
    internal TSummary Summary => _root.Summary;

    /// <summary>
    /// Removes every item.
    /// </summary>
    internal void Clear() => _root = new Leaf();

    /// <summary>
    /// Gets an item.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The item.</returns>
    internal TItem Get(int index)
    {
        Leaf leaf = Find(index, out int offset);
        return leaf.Items[offset];
    }

    /// <summary>
    /// Sets an item, and the summaries above it.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="item">The item.</param>
    internal void Set(int index, TItem item)
    {
        Leaf leaf = Find(index, out int offset);
        leaf.Items[offset] = item;
        Refresh(leaf);
    }

    /// <summary>
    /// Sums a leaf again after its items were written in place, and the branches above it.
    /// </summary>
    /// <param name="leaf">The leaf.</param>
    internal static void Refresh(Leaf leaf)
    {
        leaf.Sum();
        for (Branch? parent = leaf.Parent; parent is not null; parent = parent.Parent)
        {
            parent.Sum();
        }
    }

    /// <summary>
    /// Sums every node again after items were written in place across the tree, in proportion to the number of items.
    /// </summary>
    internal void SumAll() => SumAll(_root);

    /// <summary>
    /// Returns the leaf that holds an item, and the item's place in it; for the count, the last leaf and its count.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <param name="offset">The item's place in the leaf.</param>
    /// <returns>The leaf.</returns>
    internal Leaf Find(int index, out int offset)
    {
        Node node = _root;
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

    /// <summary>
    /// Returns the first leaf under a node.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The leaf.</returns>
    internal static Leaf FirstLeaf(Node node)
    {
        while (node is Branch branch)
        {
            node = branch.Children[0];
        }

        return (Leaf)node;
    }

    /// <summary>
    /// Returns the leaf after a leaf, or <see langword="null"/> after the last.
    /// </summary>
    /// <param name="leaf">The leaf.</param>
    /// <returns>The next leaf.</returns>
    internal static Leaf? NextLeaf(Leaf leaf)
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

    /// <summary>
    /// Inserts items of <see cref="ITreeSummary{TItem, TSummary}.Empty"/> before an index.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="count">The number of items.</param>
    internal void Insert(int index, int count)
    {
        for (int done = 0; done < count; )
        {
            int n = Math.Min(MaxInsertStep, count - done);
            InsertStep(index + done, n, default);
            done += n;
        }
    }

    /// <summary>
    /// Inserts items before an index.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="items">The items.</param>
    internal void Insert(int index, ReadOnlySpan<TItem> items)
    {
        for (int done = 0; done < items.Length; )
        {
            int n = Math.Min(MaxInsertStep, items.Length - done);
            InsertStep(index + done, n, items.Slice(done, n));
            done += n;
        }
    }

    /// <summary>
    /// Removes items.
    /// </summary>
    /// <param name="index">The first item to remove.</param>
    /// <param name="count">The number of items.</param>
    internal void Remove(int index, int count)
    {
        if (count == 0)
        {
            return;
        }

        RemoveFrom(_root, index, index + count);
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

    /// <summary>
    /// Checks the tree's shape and its summaries.
    /// </summary>
    /// <returns>A description of the first broken rule, or <see langword="null"/>.</returns>
    internal string? Violation()
    {
        string? violation = null;
        DepthOf(_root, ref violation);
        return violation;
    }

    private static void SumAll(Node node)
    {
        if (node is Leaf leaf)
        {
            leaf.Sum();
            return;
        }

        var branch = (Branch)node;
        for (int i = 0; i < branch.Size; i++)
        {
            SumAll(branch.Children[i]);
        }

        branch.Sum();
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

    // Inserts `count` items before an index: the source's, or with an empty source the empty item.
    private void InsertStep(int index, int count, ReadOnlySpan<TItem> source)
    {
        Leaf leaf = Find(index, out int offset);
        int total = leaf.Count + count;
        if (total <= LeafCapacity)
        {
            Array.Copy(leaf.Items, offset, leaf.Items, offset + count, leaf.Count - offset);
            if (source.IsEmpty)
            {
                Array.Fill(leaf.Items, TOps.Empty, offset, count);
            }
            else
            {
                source.CopyTo(leaf.Items.AsSpan(offset, count));
            }

            leaf.Count = total;
            leaf.Sum();
            RefreshUp(leaf);
            return;
        }

        int held = leaf.Count;
        Array.Copy(leaf.Items, _scratch, held);
        int chunks = ChunksOf(total, LeafCapacity);
        _added.Clear();
        int at = 0;
        for (int c = 0; c < chunks; c++)
        {
            Leaf target = c == 0 ? leaf : new Leaf();
            target.Count = ChunkSize(total, chunks, c);
            for (int j = 0; j < target.Count; j++, at++)
            {
                target.Items[j] =
                    at < offset ? _scratch[at]
                    : at < offset + count ? (source.IsEmpty ? TOps.Empty : source[at - offset])
                    : _scratch[at - count];
            }

            target.Sum();
            if (c > 0)
            {
                _added.Add(target);
            }
        }

        if (RuntimeHelpers.IsReferenceOrContainsReferences<TItem>())
        {
            Array.Clear(_scratch);
        }

        InsertAfter(leaf, _added);
    }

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

    private static void RemoveFrom(Node node, int start, int end)
    {
        if (node is Leaf leaf)
        {
            Array.Copy(leaf.Items, end, leaf.Items, start, leaf.Count - end);
            leaf.Count -= end - start;
            if (RuntimeHelpers.IsReferenceOrContainsReferences<TItem>())
            {
                Array.Clear(leaf.Items, leaf.Count, end - start);
            }

            leaf.Sum();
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

    private static void Rebalance(Branch branch)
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

    private static void MergeLeaves(Branch parent, int left)
    {
        var a = (Leaf)parent.Children[left];
        var b = (Leaf)parent.Children[left + 1];
        int total = a.Count + b.Count;
        if (total <= LeafCapacity)
        {
            Array.Copy(b.Items, 0, a.Items, a.Count, b.Count);
            a.Count = total;
            a.Sum();
            parent.RemoveAt(left + 1);
            parent.SetSummary(left);
            return;
        }

        int wanted = total / 2;
        if (a.Count < wanted)
        {
            int moved = wanted - a.Count;
            Array.Copy(b.Items, 0, a.Items, a.Count, moved);
            Array.Copy(b.Items, moved, b.Items, 0, b.Count - moved);
            a.Count += moved;
            b.Count -= moved;
            if (RuntimeHelpers.IsReferenceOrContainsReferences<TItem>())
            {
                Array.Clear(b.Items, b.Count, moved);
            }
        }
        else
        {
            int moved = a.Count - wanted;
            Array.Copy(b.Items, 0, b.Items, moved, b.Count);
            Array.Copy(a.Items, wanted, b.Items, 0, moved);
            a.Count = wanted;
            b.Count += moved;
            if (RuntimeHelpers.IsReferenceOrContainsReferences<TItem>())
            {
                Array.Clear(a.Items, wanted, moved);
            }
        }

        a.Sum();
        b.Sum();
        parent.SetSummary(left);
        parent.SetSummary(left + 1);
    }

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
            if (leaf.Count > LeafCapacity || (leaf.Count == 0 && leaf != _root))
            {
                violation ??= "a leaf is empty or over its capacity";
            }

            if (!leaf.Summary.Equals(TOps.Of(leaf.Items.AsSpan(0, leaf.Count))))
            {
                violation ??= "a leaf's summary is stale";
            }

            return 0;
        }

        var branch = (Branch)node;
        int depth = -1;
        for (int i = 0; i < branch.Size; i++)
        {
            Node child = branch.Children[i];
            if (child.Parent != branch)
            {
                violation ??= "a child does not point to its parent";
            }

            if (branch.Counts[i] != child.Count || !branch.Summaries[i].Equals(child.Summary))
            {
                violation ??= "a branch's summary of a child is stale";
            }

            int childDepth = DepthOf(child, ref violation);
            if (depth >= 0 && childDepth != depth)
            {
                violation ??= "the leaves are not all at one depth";
            }

            depth = childDepth;
        }

        if (branch.Size == 0)
        {
            violation ??= "a branch has no child";
        }

        return depth + 1;
    }

    /// <summary>
    /// A node: a leaf or a branch, with its number of items and their summary.
    /// </summary>
    internal abstract class Node
    {
        /// <summary>
        /// The branch above, or <see langword="null"/> for the root.
        /// </summary>
        public Branch? Parent;

        /// <summary>
        /// The number of items under the node.
        /// </summary>
        public int Count;

        /// <summary>
        /// The summary of the items under the node.
        /// </summary>
        public TSummary Summary;

        /// <summary>
        /// Gets a value indicating whether the node holds less than half of what it can.
        /// </summary>
        public abstract bool IsSmall { get; }
    }

    /// <summary>
    /// A leaf: up to <see cref="LeafCapacity"/> items.
    /// </summary>
    internal sealed class Leaf : Node
    {
        /// <summary>
        /// The items, the first <see cref="Node.Count"/> of them.
        /// </summary>
        public readonly TItem[] Items = new TItem[LeafCapacity];

        /// <inheritdoc/>
        public override bool IsSmall => Count < LeafCapacity / 2;

        /// <summary>
        /// Sums the items.
        /// </summary>
        public void Sum() => Summary = TOps.Of(Items.AsSpan(0, Count));
    }

    /// <summary>
    /// A branch: up to <see cref="Fanout"/> children, with the number of items and the summary of each.
    /// </summary>
    internal sealed class Branch : Node
    {
        /// <summary>
        /// The children, the first <see cref="Size"/> of them.
        /// </summary>
        public readonly Node[] Children = new Node[Fanout];

        /// <summary>
        /// The number of items under each child.
        /// </summary>
        public readonly int[] Counts = new int[Fanout];

        /// <summary>
        /// The summary of each child.
        /// </summary>
        public readonly TSummary[] Summaries = new TSummary[Fanout];

        /// <summary>
        /// The number of children.
        /// </summary>
        public int Size;

        /// <inheritdoc/>
        public override bool IsSmall => Size < Fanout / 2;

        /// <summary>
        /// Returns a child's place.
        /// </summary>
        /// <param name="child">The child.</param>
        /// <returns>The place, or -1.</returns>
        public int IndexOf(Node child) => Array.IndexOf(Children, child, 0, Size);

        /// <summary>
        /// Sums the children's summaries.
        /// </summary>
        public void Sum()
        {
            int count = 0;
            TSummary summary = default;
            for (int i = 0; i < Size; i++)
            {
                SetSummary(i);
                count += Counts[i];
                summary = TOps.Add(in summary, in Summaries[i]);
            }

            Count = count;
            Summary = summary;
        }

        /// <summary>
        /// Copies a child's number and summary.
        /// </summary>
        /// <param name="i">The child's place.</param>
        public void SetSummary(int i)
        {
            Node child = Children[i];
            Counts[i] = child.Count;
            Summaries[i] = child.Summary;
        }

        /// <summary>
        /// Takes a child out.
        /// </summary>
        /// <param name="i">The child's place.</param>
        public void RemoveAt(int i)
        {
            int after = Size - i - 1;
            Array.Copy(Children, i + 1, Children, i, after);
            Array.Copy(Counts, i + 1, Counts, i, after);
            Array.Copy(Summaries, i + 1, Summaries, i, after);
            Size--;
            Children[Size] = null!;
        }
    }
}
