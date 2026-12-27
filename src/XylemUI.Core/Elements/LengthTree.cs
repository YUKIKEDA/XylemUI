using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// The lengths of a virtualized list's rows by index, NaN for a row not measured, in a B+ tree whose branches hold the sum of the
/// measured lengths and the number of measured rows of each child: the second summary tree of design §3.4, "並びの一部の差し替え"
/// (question 25). A splice costs in proportion to the rows it changes and the logarithm of the count; a read allocates nothing. The
/// tree's shape is <see cref="SummedTree{TItem, TSummary, TOps}"/>'s, which the lines of a grid of tiles share.
/// </summary>
internal sealed class LengthTree
{
    private readonly SummedTree<float, LengthSum, LengthSum> _tree = new();

    /// <summary>
    /// Gets the number of rows.
    /// </summary>
    internal int Count => _tree.Count;

    /// <summary>
    /// Gets the sum of the measured lengths.
    /// </summary>
    internal double MeasuredLength => _tree.Summary.Length;

    /// <summary>
    /// Gets the number of measured rows.
    /// </summary>
    internal int MeasuredRows => _tree.Summary.Measured;

    /// <summary>
    /// Replaces every row with <paramref name="count"/> rows not measured.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    internal void Reset(int count)
    {
        _tree.Clear();
        _tree.Insert(0, count);
    }

    /// <summary>
    /// Gets a row's length.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <returns>The length, or NaN when the row is not measured.</returns>
    internal float Get(int index) => _tree.Get(index);

    /// <summary>
    /// Sets a row's length.
    /// </summary>
    /// <param name="index">The row's index.</param>
    /// <param name="length">The length, or NaN for a row not measured.</param>
    internal void Set(int index, float length) => _tree.Set(index, length);

    /// <summary>
    /// Sets every row's length.
    /// </summary>
    /// <param name="lengths">The lengths, as many as the rows.</param>
    internal void SetAll(ReadOnlySpan<float> lengths)
    {
        SummedTree<float, LengthSum, LengthSum>.Leaf? leaf = SummedTree<float, LengthSum, LengthSum>.FirstLeaf(_tree.Root);
        for (int start = 0; leaf is not null; leaf = SummedTree<float, LengthSum, LengthSum>.NextLeaf(leaf))
        {
            lengths.Slice(start, leaf.Count).CopyTo(leaf.Items);
            start += leaf.Count;
        }

        _tree.SumAll();
    }

    /// <summary>
    /// Finds the first row not measured, in the logarithm of the count.
    /// </summary>
    /// <returns>The row's index, or -1 when every row is measured.</returns>
    internal int FirstUnmeasured()
    {
        SummedTree<float, LengthSum, LengthSum>.Node node = _tree.Root;
        if (node.Summary.Measured == node.Count)
        {
            return -1;
        }

        int index = 0;
        while (node is SummedTree<float, LengthSum, LengthSum>.Branch branch)
        {
            int i = 0;
            while (branch.Summaries[i].Measured == branch.Counts[i])
            {
                index += branch.Counts[i];
                i++;
            }

            node = branch.Children[i];
        }

        return index + Array.FindIndex(((SummedTree<float, LengthSum, LengthSum>.Leaf)node).Items, float.IsNaN);
    }

    /// <summary>
    /// Gets the sum of the measured lengths of the rows before an index, and their number.
    /// </summary>
    /// <param name="index">The index; the count for every row.</param>
    /// <returns>The sum and the number.</returns>
    internal (double Length, int Rows) SumBefore(int index)
    {
        SummedTree<float, LengthSum, LengthSum>.Node root = _tree.Root;
        if (index >= root.Count)
        {
            return (root.Summary.Length, root.Summary.Measured);
        }

        double length = 0;
        int measured = 0;
        int rest = index;
        SummedTree<float, LengthSum, LengthSum>.Node node = root;
        while (node is SummedTree<float, LengthSum, LengthSum>.Branch branch)
        {
            int i = 0;
            while (rest >= branch.Counts[i])
            {
                rest -= branch.Counts[i];
                length += branch.Summaries[i].Length;
                measured += branch.Summaries[i].Measured;
                i++;
            }

            node = branch.Children[i];
        }

        float[] lengths = ((SummedTree<float, LengthSum, LengthSum>.Leaf)node).Items;
        for (int j = 0; j < rest; j++)
        {
            float value = lengths[j];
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
        SummedTree<float, LengthSum, LengthSum>.Node node = _tree.Root;
        while (node is SummedTree<float, LengthSum, LengthSum>.Branch branch)
        {
            int i = 0;
            while (rest >= branch.Counts[i])
            {
                rest -= branch.Counts[i];
                length += branch.Summaries[i].Length;
                measured += branch.Summaries[i].Measured;
                i++;
            }

            node = branch.Children[i];
        }

        var leaf = (SummedTree<float, LengthSum, LengthSum>.Leaf)node;
        float[] lengths = leaf.Items;
        for (int j = 0; j < rest; j++)
        {
            float value = lengths[j];
            if (!float.IsNaN(value))
            {
                length += value;
                measured++;
            }
        }

        if (rest + 1 < leaf.Count)
        {
            float value = lengths[rest];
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
        if (_tree.Count == 0)
        {
            return 0;
        }

        double start = 0;
        int index = 0;
        SummedTree<float, LengthSum, LengthSum>.Node node = _tree.Root;
        while (node is SummedTree<float, LengthSum, LengthSum>.Branch branch)
        {
            int last = branch.Size - 1;
            int i = 0;
            for (; i < last; i++)
            {
                int count = branch.Counts[i];
                double extent = branch.Summaries[i].Length + ((count - branch.Summaries[i].Measured) * estimate) + (count * gap);
                if (position < start + extent)
                {
                    break;
                }

                start += extent;
                index += count;
            }

            node = branch.Children[i];
        }

        var leaf = (SummedTree<float, LengthSum, LengthSum>.Leaf)node;
        float[] lengths = leaf.Items;
        for (int j = 0; j < leaf.Count - 1; j++)
        {
            float value = lengths[j];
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
        if (index >= _tree.Count)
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
    internal void Insert(int index, int count) => _tree.Insert(index, count);

    /// <summary>
    /// Removes rows.
    /// </summary>
    /// <param name="index">The first row to remove.</param>
    /// <param name="count">The number of rows.</param>
    internal void Remove(int index, int count) => _tree.Remove(index, count);

    /// <summary>
    /// Checks the tree's shape and its summaries.
    /// </summary>
    /// <returns>A description of the first broken rule, or <see langword="null"/>.</returns>
    internal string? Violation() => _tree.Violation();

    /// <summary>
    /// Reads the lengths in order from a row on.
    /// </summary>
    internal struct Reader
    {
        private SummedTree<float, LengthSum, LengthSum>.Leaf? _leaf;
        private int _offset;

        /// <summary>
        /// Returns a reader at a row of a tree.
        /// </summary>
        /// <param name="tree">The tree.</param>
        /// <param name="index">The row's index, less than the count.</param>
        /// <returns>The reader.</returns>
        internal static Reader At(LengthTree tree, int index) => new() { _leaf = tree._tree.Find(index, out int offset), _offset = offset };

        /// <summary>
        /// Reads the length of the next row.
        /// </summary>
        /// <returns>The length, or NaN when the row is not measured.</returns>
        internal float Next()
        {
            SummedTree<float, LengthSum, LengthSum>.Leaf leaf = _leaf!;
            float value = leaf.Items[_offset];
            if (++_offset == leaf.Count)
            {
                _leaf = SummedTree<float, LengthSum, LengthSum>.NextLeaf(leaf);
                _offset = 0;
            }

            return value;
        }
    }
}

/// <summary>
/// The summary of a run of rows' lengths (<see cref="LengthTree"/>): the sum of the measured lengths and the number of rows measured.
/// </summary>
/// <param name="Length">The sum of the measured lengths.</param>
/// <param name="Measured">The number of rows measured.</param>
internal readonly record struct LengthSum(double Length, int Measured) : ITreeSummary<float, LengthSum>
{
    /// <inheritdoc/>
    public static float Empty => float.NaN;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "LengthSum";
        }

        var text = RecordText.Begin("LengthSum");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <inheritdoc/>
    public static LengthSum Of(ReadOnlySpan<float> items)
    {
        double length = 0;
        int measured = 0;
        foreach (float value in items)
        {
            if (!float.IsNaN(value))
            {
                length += value;
                measured++;
            }
        }

        return new LengthSum(length, measured);
    }

    /// <inheritdoc/>
    public static LengthSum Add(in LengthSum a, in LengthSum b) => new(a.Length + b.Length, a.Measured + b.Measured);
}
