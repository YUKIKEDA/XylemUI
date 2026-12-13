namespace XylemUI;

/// <summary>
/// The lengths of a virtualized list's rows by index, NaN for a row not measured, in a B+ tree whose branches hold the sum of the
/// measured lengths and the number of measured rows of each child: the second summary tree of design §3.4, "並びの一部の差し替え"
/// (question 25). A splice costs in proportion to the rows it changes and the logarithm of the count; a read allocates nothing.
/// </summary>
internal sealed class LengthTree
{
    private const int LeafCapacity = 64;
    private const int Fanout = 16;

    // The most rows one insertion step puts in: the list of new leaves stays far below the large object heap.
    private const int MaxInsertStep = LeafCapacity * 1024;

    private readonly List<Node> _added = [];
    private readonly List<Node> _sequence = [];
    private readonly List<Node> _next = [];
    private readonly float[] _scratch = new float[LeafCapacity];
    private Node _root = new Leaf();

    /// <summary>
    /// Gets the number of rows.
    /// </summary>
    internal int Count => _root.Count;

    /// <summary>
    /// Gets the sum of the measured lengths.
    /// </summary>
    internal double MeasuredLength => _root.Length;

    /// <summary>
    /// Gets the number of measured rows.
    /// </summary>
    internal int MeasuredRows => _root.Measured;

    /// <summary>
    /// Replaces every row with <paramref name="count"/> rows not measured.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    internal void Reset(int count)
    {
        _root = new Leaf();
        Insert(0, count);
    }

    /// <summary>
    /// Gets a row's length.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <returns>The length, or NaN when the row is not measured.</returns>
    internal float Get(int index)
    {
        Leaf leaf = Find(index, out int offset);
        return leaf.Lengths[offset];
    }

    /// <summary>
    /// Sets a row's length.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <param name="length">The length, or NaN for a row not measured.</param>
    internal void Set(int index, float length)
    {
        Leaf leaf = Find(index, out int offset);
        leaf.Lengths[offset] = length;
        leaf.Sum();
        RefreshUp(leaf);
    }

    /// <summary>
    /// Gets the sum of the measured lengths of the rows before an index, and their number.
    /// </summary>
    /// <param name="index">The index; the count for every row.</param>
    /// <returns>The sum and the number.</returns>
    internal (double Length, int Rows) SumBefore(int index)
    {
        if (index >= _root.Count)
        {
            return (_root.Length, _root.Measured);
        }

        double length = 0;
        int measured = 0;
        int rest = index;
        Node node = _root;
        while (node is Branch branch)
        {
            int i = 0;
            while (rest >= branch.Counts[i])
            {
                rest -= branch.Counts[i];
                length += branch.Lengths[i];
                measured += branch.MeasuredCounts[i];
                i++;
            }

            node = branch.Children[i];
        }

        var leaf = (Leaf)node;
        for (int j = 0; j < rest; j++)
        {
            float value = leaf.Lengths[j];
            if (!float.IsNaN(value))
            {
                length += value;
                measured++;
            }
        }

        return (length, measured);
    }

    /// <summary>
    /// Gets the sums of <see cref="SumBefore"/> for an index and for the next index in one walk, when both are in one leaf. The second
    /// is the same number SumBefore gives for the next index, as the leaf's lengths are added in the same order.
    /// </summary>
    /// <param name="index">The index; less than the count less 1.</param>
    /// <param name="next">The sum and the number before the next index.</param>
    /// <returns>The sum and the number before the index.</returns>
    internal (double Length, int Rows) SumBeforeTwo(int index, out (double Length, int Rows) next)
    {
        double length = 0;
        int measured = 0;
        int rest = index;
        Node node = _root;
        while (node is Branch branch)
        {
            int i = 0;
            while (rest >= branch.Counts[i])
            {
                rest -= branch.Counts[i];
                length += branch.Lengths[i];
                measured += branch.MeasuredCounts[i];
                i++;
            }

            node = branch.Children[i];
        }

        var leaf = (Leaf)node;
        for (int j = 0; j < rest; j++)
        {
            float value = leaf.Lengths[j];
            if (!float.IsNaN(value))
            {
                length += value;
                measured++;
            }
        }

        if (rest + 1 < leaf.Count)
        {
            float value = leaf.Lengths[rest];
            next = float.IsNaN(value) ? (length, measured) : (length + value, measured + 1);
        }
        else
        {
            // The next index is the first of the next leaf, whose sum the walk adds from the branches' sums.
            next = SumBefore(index + 1);
        }

        return (length, measured);
    }

    /// <summary>
    /// Finds the row at a position: the last row that starts at or before it, where a row not measured takes the estimate and every
    /// row is followed by the gap.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <param name="estimate">The length of a row not measured.</param>
    /// <param name="gap">The gap after each row.</param>
    /// <returns>The row's index, 0 for a position before the first row, and the last row's for one after it.</returns>
    internal int IndexAt(double position, double estimate, double gap)
    {
        if (_root.Count == 0)
        {
            return 0;
        }

        double start = 0;
        int index = 0;
        Node node = _root;
        while (node is Branch branch)
        {
            int last = branch.Size - 1;
            int i = 0;
            for (; i < last; i++)
            {
                int count = branch.Counts[i];
                double extent = branch.Lengths[i] + ((count - branch.MeasuredCounts[i]) * estimate) + (count * gap);
                if (position < start + extent)
                {
                    break;
                }

                start += extent;
                index += count;
            }

            node = branch.Children[i];
        }

        var leaf = (Leaf)node;
        for (int j = 0; j < leaf.Count - 1; j++)
        {
            float value = leaf.Lengths[j];
            start += (float.IsNaN(value) ? estimate : value) + gap;
            if (position < start)
            {
                return index + j;
            }
        }

        return index + leaf.Count - 1;
    }

    /// <summary>
    /// Returns a reader of the lengths from an index on, which walks the leaves and allocates nothing.
    /// </summary>
    /// <param name="index">The first row to read.</param>
    /// <returns>The reader.</returns>
    internal Reader From(int index)
    {
        if (index >= _root.Count)
        {
            return default;
        }

        return Reader.At(this, index);
    }

    /// <summary>
    /// Inserts rows not measured before an index.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="count">The number of rows.</param>
    internal void Insert(int index, int count)
    {
        for (int done = 0; done < count; )
        {
            int n = Math.Min(MaxInsertStep, count - done);
            InsertStep(index + done, n);
            done += n;
        }
    }

    /// <summary>
    /// Removes rows.
    /// </summary>
    /// <param name="index">The first row to remove.</param>
    /// <param name="count">The number of rows.</param>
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

    private Leaf Find(int index, out int offset)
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

    private void InsertStep(int index, int count)
    {
        Leaf leaf = Find(index, out int offset);
        int total = leaf.Count + count;
        if (total <= LeafCapacity)
        {
            Array.Copy(leaf.Lengths, offset, leaf.Lengths, offset + count, leaf.Count - offset);
            Array.Fill(leaf.Lengths, float.NaN, offset, count);
            leaf.Count = total;
            leaf.Sum();
            RefreshUp(leaf);
            return;
        }

        int held = leaf.Count;
        Array.Copy(leaf.Lengths, _scratch, held);
        int chunks = ChunksOf(total, LeafCapacity);
        _added.Clear();
        int at = 0;
        for (int c = 0; c < chunks; c++)
        {
            Leaf target = c == 0 ? leaf : new Leaf();
            target.Count = ChunkSize(total, chunks, c);
            for (int j = 0; j < target.Count; j++, at++)
            {
                target.Lengths[j] =
                    at < offset ? _scratch[at]
                    : at < offset + count ? float.NaN
                    : _scratch[at - count];
            }

            target.Sum();
            if (c > 0)
            {
                _added.Add(target);
            }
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
            Array.Copy(leaf.Lengths, end, leaf.Lengths, start, leaf.Count - end);
            leaf.Count -= end - start;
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
            Array.Copy(b.Lengths, 0, a.Lengths, a.Count, b.Count);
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
            Array.Copy(b.Lengths, 0, a.Lengths, a.Count, moved);
            Array.Copy(b.Lengths, moved, b.Lengths, 0, b.Count - moved);
            a.Count += moved;
            b.Count -= moved;
        }
        else
        {
            int moved = a.Count - wanted;
            Array.Copy(b.Lengths, 0, b.Lengths, moved, b.Count);
            Array.Copy(a.Lengths, wanted, b.Lengths, 0, moved);
            a.Count = wanted;
            b.Count += moved;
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

            if (branch.Counts[i] != child.Count || branch.Lengths[i] != child.Length || branch.MeasuredCounts[i] != child.Measured)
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
    /// Reads the lengths in order from a row on.
    /// </summary>
    internal struct Reader
    {
        private Leaf? _leaf;
        private int _offset;

        /// <summary>
        /// Returns a reader at a row of a tree.
        /// </summary>
        /// <param name="tree">The tree.</param>
        /// <param name="index">The row's index, less than the count.</param>
        /// <returns>The reader.</returns>
        internal static Reader At(LengthTree tree, int index) => new() { _leaf = tree.Find(index, out int offset), _offset = offset };

        /// <summary>
        /// Reads the length of the next row.
        /// </summary>
        /// <returns>The length, or NaN when the row is not measured.</returns>
        internal float Next()
        {
            Leaf leaf = _leaf!;
            float value = leaf.Lengths[_offset];
            if (++_offset == leaf.Count)
            {
                _leaf = NextLeaf(leaf);
                _offset = 0;
            }

            return value;
        }
    }

    private abstract class Node
    {
        public Branch? Parent;
        public int Count;
        public double Length;
        public int Measured;

        public abstract bool IsSmall { get; }
    }

    private sealed class Leaf : Node
    {
        public readonly float[] Lengths = new float[LeafCapacity];

        public override bool IsSmall => Count < LeafCapacity / 2;

        public void Sum()
        {
            double length = 0;
            int measured = 0;
            for (int j = 0; j < Count; j++)
            {
                float value = Lengths[j];
                if (!float.IsNaN(value))
                {
                    length += value;
                    measured++;
                }
            }

            Length = length;
            Measured = measured;
        }
    }

    private sealed class Branch : Node
    {
        public readonly Node[] Children = new Node[Fanout];
        public readonly int[] Counts = new int[Fanout];
        public readonly double[] Lengths = new double[Fanout];
        public readonly int[] MeasuredCounts = new int[Fanout];
        public int Size;

        public override bool IsSmall => Size < Fanout / 2;

        public int IndexOf(Node child) => Array.IndexOf(Children, child, 0, Size);

        public void Sum()
        {
            int count = 0;
            double length = 0;
            int measured = 0;
            for (int i = 0; i < Size; i++)
            {
                SetSummary(i);
                count += Counts[i];
                length += Lengths[i];
                measured += MeasuredCounts[i];
            }

            Count = count;
            Length = length;
            Measured = measured;
        }

        public void SetSummary(int i)
        {
            Node child = Children[i];
            Counts[i] = child.Count;
            Lengths[i] = child.Length;
            MeasuredCounts[i] = child.Measured;
        }

        public void RemoveAt(int i)
        {
            int after = Size - i - 1;
            Array.Copy(Children, i + 1, Children, i, after);
            Array.Copy(Counts, i + 1, Counts, i, after);
            Array.Copy(Lengths, i + 1, Lengths, i, after);
            Array.Copy(MeasuredCounts, i + 1, MeasuredCounts, i, after);
            Size--;
            Children[Size] = null!;
        }
    }
}
