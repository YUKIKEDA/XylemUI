using BenchmarkDotNet.Attributes;

namespace XylemUI.Benchmarks;

// Two forms of the structure that keeps a ListSignal's keys in order with the measured length of each row (row P02e3, design §3.4,
// "並びの一部の差し替え", question 5 of the Grill), beside the flat arrays VirtualBlock keeps today:
// - SummaryTree (A): a B+ tree in the form of zed's SumTree. Leaves hold up to 64 (key, length) entries; branches hold up to 16
//   children and keep each child's summary (rows, sum of the measured lengths, rows measured). Each node points to its parent,
//   and a hash maps each key to its leaf.
// - BlockList (B): the form of WinUI's indexed_list (dxaml/xcp/inc/indexed_list.h). Blocks of up to 64 entries, a directory of
//   the index each block starts at, a hash from each key to its block. Each block keeps its sums, and a Fenwick tree over the
//   blocks gives the sums before a block; it is rebuilt when blocks are added or removed.
// - FlatList (C): today's form, for the scroll queries only: the lengths by index and two Fenwick trees over the rows
//   (VirtualBlock.RebuildLengths, SumBefore, PositionOf, IndexAt). A splice rebuilds it, in time proportional to the rows.
// A length is NaN for a row not measured; such a row takes the average of the measured rows, as VirtualBlock's estimate does.
// The three are prototypes that live here only. ListStructureCheck compares them after random splices before any case runs.

// Splices and key lookups on (A) and (B): one row, or a range of 10,000 rows, inserted in the middle and removed again, and the
// index of the key in the middle.
[MemoryDiagnoser]
public class ListStructureSpliceBenchmarks
{
    private const int RangeLength = 10_000;

    private SummaryTree _tree = null!;
    private BlockList _blocks = null!;
    private int[] _one = [];
    private int[] _range = [];
    private int _middleKey;

    [Params(100_000, 1_000_000)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        ListStructureCheck.Run();
        (int[] keys, float[] lengths) = ListStructureRows.Create(Rows);
        _tree = new SummaryTree(keys, lengths);
        _blocks = new BlockList(keys, lengths);
        _one = [Rows];
        _range = new int[RangeLength];
        for (int i = 0; i < RangeLength; i++)
        {
            _range[i] = Rows + 1 + i;
        }

        _middleKey = keys[Rows / 2];
    }

    [Benchmark]
    public int TreeInsertRemoveOne()
    {
        _tree.InsertRange(Rows / 2, _one);
        _tree.RemoveRange(Rows / 2, 1);
        return _tree.Count;
    }

    [Benchmark]
    public int BlocksInsertRemoveOne()
    {
        _blocks.InsertRange(Rows / 2, _one);
        _blocks.RemoveRange(Rows / 2, 1);
        return _blocks.Count;
    }

    [Benchmark]
    public int TreeInsertRemoveRange()
    {
        _tree.InsertRange(Rows / 2, _range);
        _tree.RemoveRange(Rows / 2, RangeLength);
        return _tree.Count;
    }

    [Benchmark]
    public int BlocksInsertRemoveRange()
    {
        _blocks.InsertRange(Rows / 2, _range);
        _blocks.RemoveRange(Rows / 2, RangeLength);
        return _blocks.Count;
    }

    [Benchmark]
    public int TreeIndexOf() => _tree.IndexOf(_middleKey);

    [Benchmark]
    public int BlocksIndexOf() => _blocks.IndexOf(_middleKey);
}

// One scroll frame's queries, as VirtualBlock makes them for a viewport of 800 pixels over rows of 20: the index at the
// viewport's start in the middle of the list, then the position of each of the 41 rows from there.
[MemoryDiagnoser]
public class ListStructureScrollBenchmarks
{
    private const int VisibleRows = 41;

    private SummaryTree _tree = null!;
    private BlockList _blocks = null!;
    private FlatList _flat = null!;
    private double _position;

    [Params(10_000, 100_000, 1_000_000)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        ListStructureCheck.Run();
        (int[] keys, float[] lengths) = ListStructureRows.Create(Rows);
        _tree = new SummaryTree(keys, lengths);
        _blocks = new BlockList(keys, lengths);
        _flat = new FlatList(keys, lengths);

        // Seven pixels into the row in the middle, so that the viewport does not start on a row's edge.
        _position = _flat.PositionOf(Rows / 2) + 7;
    }

    [Benchmark(Baseline = true)]
    public double FlatScrollFrame()
    {
        int first = _flat.IndexAt(_position);
        double sum = 0;
        for (int i = first; i < first + VisibleRows && i < _flat.Count; i++)
        {
            sum += _flat.PositionOf(i);
        }

        return sum;
    }

    [Benchmark]
    public double TreeScrollFrame()
    {
        int first = _tree.IndexAt(_position);
        double sum = 0;
        for (int i = first; i < first + VisibleRows && i < _tree.Count; i++)
        {
            sum += _tree.PositionOf(i);
        }

        return sum;
    }

    [Benchmark]
    public double BlocksScrollFrame()
    {
        int first = _blocks.IndexAt(_position);
        double sum = 0;
        for (int i = first; i < first + VisibleRows && i < _blocks.Count; i++)
        {
            sum += _blocks.PositionOf(i);
        }

        return sum;
    }
}

// The rows of a case: keys 0 to rows - 1 in order; every even row measured at 20 pixels, every odd row not measured.
internal static class ListStructureRows
{
    public static (int[] Keys, float[] Lengths) Create(int rows)
    {
        var keys = new int[rows];
        var lengths = new float[rows];
        for (int i = 0; i < rows; i++)
        {
            keys[i] = i;
            lengths[i] = i % 2 == 0 ? 20 : float.NaN;
        }

        return (keys, lengths);
    }
}

// Splits a count of entries into the fewest chunks of at most a capacity, the sizes as even as they can be.
internal static class Chunks
{
    public static int Of(int total, int capacity) => (total + capacity - 1) / capacity;

    public static int Size(int total, int chunks, int chunk) => (total / chunks) + (chunk < total % chunks ? 1 : 0);
}

// (A) The B+ tree with summaries.
internal sealed class SummaryTree
{
    public const int LeafCapacity = 64;
    public const int Fanout = 16;

    private readonly Dictionary<int, Leaf> _leafOf;
    private readonly int[] _scratchKeys = new int[LeafCapacity];
    private readonly float[] _scratchLengths = new float[LeafCapacity];
    private readonly List<Node> _nodes = [];
    private readonly List<Node> _sequence = [];
    private readonly List<Node> _next = [];
    private Node _root;

    public SummaryTree(int[] keys, float[] lengths)
    {
        _leafOf = new Dictionary<int, Leaf>(keys.Length);
        int leaves = Math.Max(1, Chunks.Of(keys.Length, LeafCapacity));
        var level = new List<Node>(leaves);
        int at = 0;
        for (int c = 0; c < leaves; c++)
        {
            var leaf = new Leaf { Count = keys.Length == 0 ? 0 : Chunks.Size(keys.Length, leaves, c) };
            for (int j = 0; j < leaf.Count; j++, at++)
            {
                leaf.Keys[j] = keys[at];
                leaf.Lengths[j] = lengths[at];
                _leafOf.Add(keys[at], leaf);
            }

            leaf.Sum();
            level.Add(leaf);
        }

        while (level.Count > 1)
        {
            level = Group(level);
        }

        _root = level[0];
    }

    public int Count => _root.Count;

    public void InsertRange(int index, ReadOnlySpan<int> keys)
    {
        if (keys.Length == 0)
        {
            return;
        }

        Leaf leaf = Find(index, out int offset);
        int total = leaf.Count + keys.Length;
        if (total <= LeafCapacity)
        {
            Array.Copy(leaf.Keys, offset, leaf.Keys, offset + keys.Length, leaf.Count - offset);
            Array.Copy(leaf.Lengths, offset, leaf.Lengths, offset + keys.Length, leaf.Count - offset);
            for (int i = 0; i < keys.Length; i++)
            {
                leaf.Keys[offset + i] = keys[i];
                leaf.Lengths[offset + i] = float.NaN;
                _leafOf.Add(keys[i], leaf);
            }

            leaf.Count = total;
            leaf.Sum();
            RefreshUp(leaf);
            return;
        }

        // The leaf's entries, then the new keys in their place, spread over the fewest leaves; the first is the leaf itself.
        int held = leaf.Count;
        Array.Copy(leaf.Keys, _scratchKeys, held);
        Array.Copy(leaf.Lengths, _scratchLengths, held);
        int chunks = Chunks.Of(total, LeafCapacity);
        _nodes.Clear();
        int at = 0;
        for (int c = 0; c < chunks; c++)
        {
            Leaf target = c == 0 ? leaf : new Leaf();
            target.Count = Chunks.Size(total, chunks, c);
            for (int j = 0; j < target.Count; j++, at++)
            {
                int key;
                float length;
                if (at < offset)
                {
                    key = _scratchKeys[at];
                    length = _scratchLengths[at];
                }
                else if (at < offset + keys.Length)
                {
                    key = keys[at - offset];
                    length = float.NaN;
                }
                else
                {
                    key = _scratchKeys[at - keys.Length];
                    length = _scratchLengths[at - keys.Length];
                }

                target.Keys[j] = key;
                target.Lengths[j] = length;
                _leafOf[key] = target;
            }

            target.Sum();
            if (c > 0)
            {
                _nodes.Add(target);
            }
        }

        InsertAfter(leaf, _nodes);
    }

    public void RemoveRange(int index, int count)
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

    public int IndexOf(int key)
    {
        if (!_leafOf.TryGetValue(key, out Leaf? leaf))
        {
            return -1;
        }

        int index = leaf.Keys.AsSpan(0, leaf.Count).IndexOf(key);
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

    public double PositionOf(int index)
    {
        double estimate = Estimate;
        if (index >= _root.Count)
        {
            return _root.Length + ((_root.Count - _root.Measured) * estimate);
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

        return length + ((index - measured) * estimate);
    }

    public int IndexAt(double position)
    {
        if (_root.Count == 0)
        {
            return 0;
        }

        double estimate = Estimate;
        double start = 0;
        int index = 0;
        Node node = _root;
        while (node is Branch branch)
        {
            int last = branch.Size - 1;
            int i = 0;
            for (; i < last; i++)
            {
                double extent = branch.Lengths[i] + ((branch.Counts[i] - branch.MeasuredCounts[i]) * estimate);
                if (position < start + extent)
                {
                    break;
                }

                start += extent;
                index += branch.Counts[i];
            }

            node = branch.Children[i];
        }

        var leaf = (Leaf)node;
        for (int j = 0; j < leaf.Count - 1; j++)
        {
            float value = leaf.Lengths[j];
            start += float.IsNaN(value) ? estimate : value;
            if (position < start)
            {
                return index + j;
            }
        }

        return index + leaf.Count - 1;
    }

    // Checks the tree's shape and summaries; returns a description of the first broken rule, or null.
    public string? Violation()
    {
        string? violation = null;
        Depth(_root, ref violation);
        if (violation is null && _leafOf.Count != _root.Count)
        {
            violation = "the hash does not hold one entry per row";
        }

        return violation;
    }

    private double Estimate => _root.Measured > 0 ? _root.Length / _root.Measured : 0;

    private int Depth(Node node, ref string? violation)
    {
        if (node is Leaf leaf)
        {
            for (int j = 0; j < leaf.Count; j++)
            {
                if (!_leafOf.TryGetValue(leaf.Keys[j], out Leaf? owner) || owner != leaf)
                {
                    violation ??= "a key's hash entry does not name its leaf";
                }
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

            int childDepth = Depth(child, ref violation);
            if (depth >= 0 && childDepth != depth)
            {
                violation ??= "the leaves are not all at one depth";
            }

            depth = childDepth;
            count += child.Count;
        }

        if (count != branch.Count || branch.Size == 0)
        {
            violation ??= "a branch's count is not its children's";
        }

        return depth + 1;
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

    // Puts new nodes after a node of the same depth, splitting the parent and the nodes above it when they overflow.
    private void InsertAfter(Node after, List<Node> added)
    {
        while (true)
        {
            Branch? parent = after.Parent;
            if (parent is null)
            {
                _next.Clear();
                _next.Add(after);
                _next.AddRange(added);
                List<Node> level = _next;
                while (level.Count > 1)
                {
                    level = Group(level);
                }

                _root = level[0];
                _root.Parent = null;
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

            int chunks = Chunks.Of(total, Fanout);
            _next.Clear();
            int k = 0;
            for (int c = 0; c < chunks; c++)
            {
                Branch target = c == 0 ? parent : new Branch();
                target.Size = Chunks.Size(total, chunks, c);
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
            after = parent;
        }
    }

    // Groups nodes of one depth into branches of the depth above.
    private static List<Node> Group(List<Node> nodes)
    {
        int chunks = Chunks.Of(nodes.Count, Fanout);
        var level = new List<Node>(chunks);
        int k = 0;
        for (int c = 0; c < chunks; c++)
        {
            var branch = new Branch { Size = Chunks.Size(nodes.Count, chunks, c) };
            for (int j = 0; j < branch.Size; j++, k++)
            {
                branch.Children[j] = nodes[k];
                nodes[k].Parent = branch;
            }

            branch.Sum();
            level.Add(branch);
        }

        return level;
    }

    private static void RefreshUp(Node node)
    {
        for (Branch? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            parent.Sum();
        }
    }

    // Removes the rows [start, end) of a node's own rows, then merges the children left below half their capacity.
    private void RemoveFrom(Node node, int start, int end)
    {
        if (node is Leaf leaf)
        {
            for (int j = start; j < end; j++)
            {
                _leafOf.Remove(leaf.Keys[j]);
            }

            Array.Copy(leaf.Keys, end, leaf.Keys, start, leaf.Count - end);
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
                ForgetKeys(branch.Children[i]);
                branch.RemoveAt(i);
            }
            else
            {
                RemoveFrom(branch.Children[i], Math.Max(start, childStart) - childStart, Math.Min(end, childEnd) - childStart);
                branch.Counts[i] = branch.Children[i].Count;
                i++;
            }

            childStart = childEnd;
        }

        Rebalance(branch);
        branch.Sum();
    }

    private void ForgetKeys(Node node)
    {
        if (node is Leaf leaf)
        {
            for (int j = 0; j < leaf.Count; j++)
            {
                _leafOf.Remove(leaf.Keys[j]);
            }

            return;
        }

        var branch = (Branch)node;
        for (int i = 0; i < branch.Size; i++)
        {
            ForgetKeys(branch.Children[i]);
        }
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
                a.Keys[a.Count + j] = b.Keys[j];
                a.Lengths[a.Count + j] = b.Lengths[j];
                _leafOf[b.Keys[j]] = a;
            }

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
            for (int j = 0; j < moved; j++)
            {
                a.Keys[a.Count + j] = b.Keys[j];
                a.Lengths[a.Count + j] = b.Lengths[j];
                _leafOf[b.Keys[j]] = a;
            }

            Array.Copy(b.Keys, moved, b.Keys, 0, b.Count - moved);
            Array.Copy(b.Lengths, moved, b.Lengths, 0, b.Count - moved);
            a.Count += moved;
            b.Count -= moved;
        }
        else
        {
            int moved = a.Count - wanted;
            Array.Copy(b.Keys, 0, b.Keys, moved, b.Count);
            Array.Copy(b.Lengths, 0, b.Lengths, moved, b.Count);
            for (int j = 0; j < moved; j++)
            {
                b.Keys[j] = a.Keys[wanted + j];
                b.Lengths[j] = a.Lengths[wanted + j];
                _leafOf[b.Keys[j]] = b;
            }

            a.Count = wanted;
            b.Count += moved;
        }

        a.Sum();
        b.Sum();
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
        public readonly int[] Keys = new int[LeafCapacity];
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

        // Reads each child's summary into the cache, and the branch's own from them.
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

// (B) The form of WinUI's indexed_list, with the sums of the lengths per block and a Fenwick tree over the blocks.
internal sealed class BlockList
{
    public const int BlockCapacity = 64;

    private readonly Dictionary<int, Block> _blockOf;
    private readonly int[] _scratchKeys = new int[BlockCapacity];
    private readonly float[] _scratchLengths = new float[BlockCapacity];
    private Block[] _blocks = [];
    private int[] _start = [];
    private double[] _treeLength = [];
    private int[] _treeMeasured = [];
    private int _blockCount;
    private int _count;
    private double _totalLength;
    private int _totalMeasured;

    public BlockList(int[] keys, float[] lengths)
    {
        _blockOf = new Dictionary<int, Block>(keys.Length);
        int blocks = Chunks.Of(keys.Length, BlockCapacity);
        Reserve(blocks);
        int at = 0;
        for (int c = 0; c < blocks; c++)
        {
            var block = new Block { Count = Chunks.Size(keys.Length, blocks, c) };
            for (int j = 0; j < block.Count; j++, at++)
            {
                block.Keys[j] = keys[at];
                block.Lengths[j] = lengths[at];
                _blockOf.Add(keys[at], block);
            }

            block.Sum();
            _blocks[c] = block;
        }

        _blockCount = blocks;
        _count = keys.Length;
        RebuildDirectory(0);
        RebuildTree();
    }

    public int Count => _count;

    public void InsertRange(int index, ReadOnlySpan<int> keys)
    {
        int added = keys.Length;
        if (added == 0)
        {
            return;
        }

        if (_blockCount == 0)
        {
            Reserve(1);
            _blocks[0] = new Block();
            _start[0] = 0;
            _blockCount = 1;
        }

        int b;
        int offset;
        if (index == _count)
        {
            b = _blockCount - 1;
            offset = _blocks[b].Count;
        }
        else
        {
            b = FindBlock(index);
            offset = index - _start[b];
        }

        // Rows put before the first row of a block go to the end of the block before it when they fit there (indexed_list's
        // insert does this for one item).
        if (offset == 0 && b > 0 && _blocks[b - 1].Count + added <= BlockCapacity)
        {
            b--;
            offset = _blocks[b].Count;
        }

        Block block = _blocks[b];
        int total = block.Count + added;
        if (total <= BlockCapacity)
        {
            Array.Copy(block.Keys, offset, block.Keys, offset + added, block.Count - offset);
            Array.Copy(block.Lengths, offset, block.Lengths, offset + added, block.Count - offset);
            for (int i = 0; i < added; i++)
            {
                block.Keys[offset + i] = keys[i];
                block.Lengths[offset + i] = float.NaN;
                _blockOf.Add(keys[i], block);
            }

            block.Count = total;
            for (int i = b + 1; i < _blockCount; i++)
            {
                _start[i] += added;
            }

            _count += added;

            // The rows put in are not measured, so the sums of the lengths do not change.
            return;
        }

        int held = block.Count;
        Array.Copy(block.Keys, _scratchKeys, held);
        Array.Copy(block.Lengths, _scratchLengths, held);
        int chunks = Chunks.Of(total, BlockCapacity);
        Reserve(_blockCount + chunks - 1);
        Array.Copy(_blocks, b + 1, _blocks, b + chunks, _blockCount - b - 1);
        _blockCount += chunks - 1;
        int at = 0;
        for (int c = 0; c < chunks; c++)
        {
            Block target = c == 0 ? block : new Block();
            target.Count = Chunks.Size(total, chunks, c);
            for (int j = 0; j < target.Count; j++, at++)
            {
                int key;
                float length;
                if (at < offset)
                {
                    key = _scratchKeys[at];
                    length = _scratchLengths[at];
                }
                else if (at < offset + added)
                {
                    key = keys[at - offset];
                    length = float.NaN;
                }
                else
                {
                    key = _scratchKeys[at - added];
                    length = _scratchLengths[at - added];
                }

                target.Keys[j] = key;
                target.Lengths[j] = length;
                _blockOf[key] = target;
            }

            target.Sum();
            _blocks[b + c] = target;
        }

        _count += added;
        RebuildDirectory(b);
        RebuildTree();
    }

    public void RemoveRange(int index, int count)
    {
        if (count == 0)
        {
            return;
        }

        int end = index + count;
        int first = FindBlock(index);
        int last = FindBlock(end - 1);
        int blocksBefore = _blockCount;
        Block head = _blocks[first];
        double oldLength = head.Length;
        int oldMeasured = head.Measured;
        if (first == last)
        {
            RemoveEntries(head, index - _start[first], end - _start[first]);
        }
        else
        {
            RemoveEntries(head, index - _start[first], head.Count);
            for (int b = first + 1; b < last; b++)
            {
                RemoveEntries(_blocks[b], 0, _blocks[b].Count);
            }

            RemoveEntries(_blocks[last], 0, end - _start[last]);
        }

        // Drop the emptied blocks.
        int write = first;
        for (int b = first; b <= last; b++)
        {
            if (_blocks[b].Count > 0)
            {
                _blocks[write++] = _blocks[b];
            }
        }

        int dropped = last + 1 - write;
        if (dropped > 0)
        {
            Array.Copy(_blocks, last + 1, _blocks, write, _blockCount - last - 1);
            _blockCount -= dropped;
            Array.Clear(_blocks, _blockCount, dropped);
        }

        // Merge neighbors that hold half a block or less together, as indexed_list's restore_block_sizes does.
        int low = Math.Max(0, first - 1);
        for (int b = Math.Min(_blockCount - 2, write); b >= low; b--)
        {
            if (_blocks[b].Count + _blocks[b + 1].Count <= BlockCapacity / 2)
            {
                Block into = _blocks[b];
                Block from = _blocks[b + 1];
                for (int j = 0; j < from.Count; j++)
                {
                    into.Keys[into.Count + j] = from.Keys[j];
                    into.Lengths[into.Count + j] = from.Lengths[j];
                    _blockOf[from.Keys[j]] = into;
                }

                into.Count += from.Count;
                into.Sum();
                Array.Copy(_blocks, b + 2, _blocks, b + 1, _blockCount - b - 2);
                _blockCount--;
                _blocks[_blockCount] = null!;
            }
        }

        _count -= count;
        RebuildDirectory(low);
        if (_blockCount != blocksBefore)
        {
            RebuildTree();
        }
        else
        {
            // The same blocks: only the first and the last changed, and they are first and first + 1 or the same block.
            AddToTree(first, head.Length - oldLength, head.Measured - oldMeasured);
            if (last != first)
            {
                RebuildTree();
            }
        }
    }

    public int IndexOf(int key)
    {
        if (!_blockOf.TryGetValue(key, out Block? block))
        {
            return -1;
        }

        return _start[block.Position] + block.Keys.AsSpan(0, block.Count).IndexOf(key);
    }

    public double PositionOf(int index)
    {
        double estimate = Estimate;
        if (index >= _count)
        {
            return _totalLength + ((_count - _totalMeasured) * estimate);
        }

        int b = FindBlock(index);
        double length = 0;
        int measured = 0;
        for (int i = b; i > 0; i -= i & -i)
        {
            length += _treeLength[i];
            measured += _treeMeasured[i];
        }

        Block block = _blocks[b];
        int offset = index - _start[b];
        for (int j = 0; j < offset; j++)
        {
            float value = block.Lengths[j];
            if (!float.IsNaN(value))
            {
                length += value;
                measured++;
            }
        }

        return length + ((index - measured) * estimate);
    }

    public int IndexAt(double position)
    {
        if (_count == 0)
        {
            return 0;
        }

        // Descend the Fenwick tree to the last block whose start is at or before the position; the directory gives the rows
        // before each block.
        double estimate = Estimate;
        int b = 0;
        double length = 0;
        int measured = 0;
        for (int step = 1 << (31 - int.LeadingZeroCount(_blockCount)); step > 0; step >>= 1)
        {
            int next = b + step;
            if (next > _blockCount)
            {
                continue;
            }

            double nextLength = length + _treeLength[next];
            int nextMeasured = measured + _treeMeasured[next];
            int rows = next < _blockCount ? _start[next] : _count;
            if (nextLength + ((rows - nextMeasured) * estimate) <= position)
            {
                b = next;
                length = nextLength;
                measured = nextMeasured;
            }
        }

        if (b >= _blockCount)
        {
            return _count - 1;
        }

        Block block = _blocks[b];
        double start = length + ((_start[b] - measured) * estimate);
        for (int j = 0; j < block.Count - 1; j++)
        {
            float value = block.Lengths[j];
            start += float.IsNaN(value) ? estimate : value;
            if (position < start)
            {
                return _start[b] + j;
            }
        }

        return _start[b] + block.Count - 1;
    }

    // Checks the directory, the positions, and the hash; returns a description of the first broken rule, or null.
    public string? Violation()
    {
        int rows = 0;
        for (int b = 0; b < _blockCount; b++)
        {
            Block block = _blocks[b];
            if (block.Position != b || _start[b] != rows || block.Count == 0 || block.Count > BlockCapacity)
            {
                return "a block's position, start, or size is wrong";
            }

            for (int j = 0; j < block.Count; j++)
            {
                if (!_blockOf.TryGetValue(block.Keys[j], out Block? owner) || owner != block)
                {
                    return "a key's hash entry does not name its block";
                }
            }

            rows += block.Count;
        }

        return rows != _count || _blockOf.Count != _count ? "the rows do not add up" : null;
    }

    private double Estimate => _totalMeasured > 0 ? _totalLength / _totalMeasured : 0;

    // The last block that starts at or before an index.
    private int FindBlock(int index)
    {
        int low = 0;
        int high = _blockCount - 1;
        while (low < high)
        {
            int middle = (low + high + 1) >> 1;
            if (_start[middle] <= index)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    private void RemoveEntries(Block block, int start, int end)
    {
        for (int j = start; j < end; j++)
        {
            _blockOf.Remove(block.Keys[j]);
        }

        Array.Copy(block.Keys, end, block.Keys, start, block.Count - end);
        Array.Copy(block.Lengths, end, block.Lengths, start, block.Count - end);
        block.Count -= end - start;
        block.Sum();
    }

    private void Reserve(int blocks)
    {
        if (_blocks.Length >= blocks)
        {
            return;
        }

        int capacity = Math.Max(blocks, _blocks.Length * 2);
        Array.Resize(ref _blocks, capacity);
        Array.Resize(ref _start, capacity);
        _treeLength = new double[capacity + 1];
        _treeMeasured = new int[capacity + 1];
    }

    private void RebuildDirectory(int from)
    {
        int rows = from == 0 ? 0 : _start[from - 1] + _blocks[from - 1].Count;
        for (int b = from; b < _blockCount; b++)
        {
            _start[b] = rows;
            _blocks[b].Position = b;
            rows += _blocks[b].Count;
        }
    }

    // The Fenwick tree over the blocks, in time proportional to the blocks.
    private void RebuildTree()
    {
        _totalLength = 0;
        _totalMeasured = 0;
        for (int b = 0; b < _blockCount; b++)
        {
            _treeLength[b + 1] = _blocks[b].Length;
            _treeMeasured[b + 1] = _blocks[b].Measured;
            _totalLength += _blocks[b].Length;
            _totalMeasured += _blocks[b].Measured;
        }

        for (int i = 1; i <= _blockCount; i++)
        {
            int parent = i + (i & -i);
            if (parent <= _blockCount)
            {
                _treeLength[parent] += _treeLength[i];
                _treeMeasured[parent] += _treeMeasured[i];
            }
        }
    }

    private void AddToTree(int block, double length, int measured)
    {
        for (int i = block + 1; i <= _blockCount; i += i & -i)
        {
            _treeLength[i] += length;
            _treeMeasured[i] += measured;
        }

        _totalLength += length;
        _totalMeasured += measured;
    }

    private sealed class Block
    {
        public readonly int[] Keys = new int[BlockCapacity];
        public readonly float[] Lengths = new float[BlockCapacity];
        public int Count;
        public int Position;
        public double Length;
        public int Measured;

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
}

// (C) Today's form for the scroll queries, as VirtualBlock keeps it: the lengths by index and two Fenwick trees over the rows.
internal sealed class FlatList
{
    private readonly float[] _extents;
    private readonly double[] _lengthTree;
    private readonly int[] _countTree;
    private readonly double _measuredTotal;
    private readonly int _measuredRows;

    public FlatList(int[] keys, float[] lengths)
    {
        Count = keys.Length;
        _extents = new float[Count];
        _lengthTree = new double[Count + 1];
        _countTree = new int[Count + 1];
        for (int i = 0; i < Count; i++)
        {
            _extents[i] = lengths[i];
            if (!float.IsNaN(lengths[i]))
            {
                _lengthTree[i + 1] += lengths[i];
                _countTree[i + 1]++;
                _measuredTotal += lengths[i];
                _measuredRows++;
            }
        }

        for (int i = 1; i <= Count; i++)
        {
            int parent = i + (i & -i);
            if (parent <= Count)
            {
                _lengthTree[parent] += _lengthTree[i];
                _countTree[parent] += _countTree[i];
            }
        }
    }

    public int Count { get; }

    private double Estimate => _measuredRows > 0 ? _measuredTotal / _measuredRows : 0;

    public double PositionOf(int index)
    {
        double length = 0;
        int rows = 0;
        for (int i = Math.Min(index, Count); i > 0; i -= i & -i)
        {
            length += _lengthTree[i];
            rows += _countTree[i];
        }

        return length + ((index - rows) * Estimate);
    }

    public double LengthOf(int index) => float.IsNaN(_extents[index]) ? Estimate : _extents[index];

    public int IndexAt(double position)
    {
        if (Count == 0)
        {
            return 0;
        }

        int low = 0;
        int high = Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) >> 1;
            if (PositionOf(middle) <= position)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}

// Applies random splices to (A) and (B) and to a plain list, and checks that IndexOf, PositionOf, and IndexAt of the three forms
// agree with the plain list. Throws when they do not, so that no case runs on a wrong prototype.
internal static class ListStructureCheck
{
    private static bool _done;

    public static void Run()
    {
        if (_done)
        {
            return;
        }

        var random = new Random(1277);
        const int Rows = 20_000;
        var keys = new List<int>(Rows);
        var measured = new Dictionary<int, float>();
        var lengths = new float[Rows];
        for (int i = 0; i < Rows; i++)
        {
            keys.Add(i);
            lengths[i] = i % 2 == 0 ? 10 + random.Next(21) : float.NaN;
            if (!float.IsNaN(lengths[i]))
            {
                measured[i] = lengths[i];
            }
        }

        var tree = new SummaryTree([.. keys], lengths);
        var blocks = new BlockList([.. keys], lengths);
        int nextKey = Rows;
        int[] sizes = [1, 3, 64, 65, 700, 5_000];
        Compare(keys, measured, tree, blocks, -1);
        for (int step = 1; step <= 400; step++)
        {
            int size = sizes[random.Next(sizes.Length)];
            if (random.Next(2) == 0 && keys.Count > 0)
            {
                int index = random.Next(keys.Count);
                int count = Math.Min(size, keys.Count - index);
                foreach (int key in keys.GetRange(index, count))
                {
                    measured.Remove(key);
                }

                keys.RemoveRange(index, count);
                tree.RemoveRange(index, count);
                blocks.RemoveRange(index, count);
            }
            else
            {
                int index = random.Next(keys.Count + 1);
                var added = new int[size];
                for (int i = 0; i < size; i++)
                {
                    added[i] = nextKey++;
                }

                keys.InsertRange(index, added);
                tree.InsertRange(index, added);
                blocks.InsertRange(index, added);
            }

            if (step % 20 == 0)
            {
                Compare(keys, measured, tree, blocks, nextKey - 1);
            }
        }

        _done = true;
    }

    private static void Compare(List<int> keys, Dictionary<int, float> measured, SummaryTree tree, BlockList blocks, int goneKey)
    {
        string? violation = tree.Violation() ?? blocks.Violation();
        if (violation is not null)
        {
            throw new InvalidOperationException("A prototype broke its own rules: " + violation + ".");
        }

        var lengths = new float[keys.Count];
        for (int i = 0; i < keys.Count; i++)
        {
            lengths[i] = measured.TryGetValue(keys[i], out float length) ? length : float.NaN;
        }

        var flat = new FlatList([.. keys], lengths);
        if (tree.Count != keys.Count || blocks.Count != keys.Count)
        {
            throw new InvalidOperationException("A prototype holds another number of rows than the plain list.");
        }

        for (int i = 0; i <= keys.Count; i++)
        {
            double expected = flat.PositionOf(i);
            double tolerance = 1e-9 * Math.Max(1, expected);
            if (Math.Abs(tree.PositionOf(i) - expected) > tolerance || Math.Abs(blocks.PositionOf(i) - expected) > tolerance)
            {
                throw new InvalidOperationException("PositionOf differs from the plain list's at index " + i + ".");
            }

            if (i == keys.Count)
            {
                break;
            }

            if (tree.IndexOf(keys[i]) != i || blocks.IndexOf(keys[i]) != i)
            {
                throw new InvalidOperationException("IndexOf differs from the plain list's at index " + i + ".");
            }

            // Half way into the row, away from its edges, so that the order of the sums cannot move the answer.
            double length = flat.LengthOf(i);
            if (length > 0 && i % 7 == 0)
            {
                double position = expected + (length / 2);
                if (tree.IndexAt(position) != i || blocks.IndexAt(position) != i || flat.IndexAt(position) != i)
                {
                    throw new InvalidOperationException("IndexAt differs from the plain list's at index " + i + ".");
                }
            }
        }

        if (goneKey >= 0 && !keys.Contains(goneKey) && (tree.IndexOf(goneKey) != -1 || blocks.IndexOf(goneKey) != -1))
        {
            throw new InvalidOperationException("IndexOf found a key the list does not hold.");
        }
    }
}
