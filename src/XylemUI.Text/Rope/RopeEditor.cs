using System.Diagnostics;

namespace XylemUI.Text;

/// <summary>
/// Cuts a text into the leaves of a tree, and changes a part of one: it makes the leaves the change touches and the branches above them
/// again, and shares the rest.
/// </summary>
/// <remarks>
/// A leaf has at least a quarter of the most code units, unless it is the whole text: a leaf cut in two has about half, so that the next
/// few changes at its edge neither join it with a neighbor nor cut it again.
/// </remarks>
internal sealed class RopeEditor
{
    private readonly int _most;
    private readonly int _fewest;

    /// <summary>
    /// Initializes a new instance of the <see cref="RopeEditor"/> class.
    /// </summary>
    /// <param name="chunk">The most UTF-16 code units of a leaf, at least 4.</param>
    public RopeEditor(int chunk)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(chunk, 4);
        _most = chunk;
        _fewest = chunk / 4;
    }

    /// <summary>
    /// Makes the tree of a text.
    /// </summary>
    /// <param name="text">The text, which is copied.</param>
    /// <returns>The root.</returns>
    public RopeNode Make(ReadOnlySpan<char> text) => RopeTree.Of(Cut(new Joined(RopeLeaf.Empty, 0, 0, 0, 0, text)));

    /// <summary>
    /// Makes the tree of a text with another text in the place of a part of it.
    /// </summary>
    /// <param name="root">The root of the text.</param>
    /// <param name="start">The offset of the part.</param>
    /// <param name="length">The length of the part.</param>
    /// <param name="text">The text to put in, which is copied.</param>
    /// <returns>The root of the new text.</returns>
    public RopeNode Replace(RopeNode root, int start, int length, ReadOnlySpan<char> text)
    {
        // The leaves the part touches, from their first offset to their last, are made again.
        int end = start + length;
        RopeLeaf leaf = RopeReader.Leaf(root, start, out int from, out _);
        int to = from + leaf.Length;
        if (end > to)
        {
            RopeLeaf last = RopeReader.Leaf(root, end - 1, out int lastStart, out _);
            to = lastStart + last.Length;
        }

        // With a neighbor too, while they are too short for a leaf, or while a pair would be cut by the edge between them.
        var joined = new Joined(root, from, start, end, to, text);
        while (true)
        {
            if (from > 0 && (joined.Length < _fewest || IsPair(RopeReader.At(root, from - 1), joined[0])))
            {
                _ = RopeReader.Leaf(root, from - 1, out from, out _);
            }
            else if (to < root.Length && (joined.Length < _fewest || IsPair(joined[joined.Length - 1], RopeReader.At(root, to))))
            {
                to += RopeReader.Leaf(root, to, out _, out _).Length;
            }
            else
            {
                break;
            }

            joined = new Joined(root, from, start, end, to, text);
        }

        if (joined.Length > 0 && joined.Length <= _most && to - from == RopeReader.Leaf(root, from, out _, out _).Length)
        {
            return RopeTree.With(root, from, MakeLeaf(in joined, 0, joined.Length));
        }

        return RopeTree.Join(RopeTree.Join(RopeTree.Before(root, from), RopeTree.Of(Cut(in joined))), RopeTree.After(root, to));
    }

    // Whether a line end or a character is made of these two code units.
    private static bool IsPair(char first, char second) =>
        (first == '\r' && second == '\n') || (char.IsHighSurrogate(first) && char.IsLowSurrogate(second));

    private static RopeLeaf MakeLeaf(in Joined text, int start, int length)
    {
        char[] chunk = GC.AllocateUninitializedArray<char>(length);
        text.CopyTo(start, chunk);
        return new RopeLeaf(chunk);
    }

    // As few leaves as hold the text, of about the same length, with no edge inside a pair.
    private List<RopeNode> Cut(in Joined text)
    {
        int most = _most;
        int left = Count(text.Length);
        var leaves = new List<RopeNode>(left);
        for (int start = 0; start < text.Length; left--)
        {
            int rest = text.Length - start;

            // An edge moved back out of a pair may leave more than the leaves left hold.
            left = Math.Max(left, Count(rest));
            int length = (int)(((long)rest + left - 1) / left);
            if (length < rest && IsPair(text[start + length - 1], text[start + length]))
            {
                length--;
            }

            Debug.Assert(length > 0, "A leaf holds at least one pair.");
            leaves.Add(MakeLeaf(in text, start, length));
            start += length;
        }

        return leaves;

        int Count(int length) => (int)(((long)length + most - 1) / most);
    }

    // The text of the leaves from "from" to "to" of a tree, with another text in the place of "start" to "end".
    private readonly ref struct Joined(RopeNode root, int from, int start, int end, int to, ReadOnlySpan<char> text)
    {
        private readonly ReadOnlySpan<char> _text = text;
        private readonly int _before = start - from;

        public int Length => _before + _text.Length + (to - end);

        public char this[int index] =>
            index < _before ? RopeReader.At(root, from + index)
            : index - _before < _text.Length ? _text[index - _before]
            : RopeReader.At(root, end + index - _before - _text.Length);

        public void CopyTo(int index, Span<char> destination)
        {
            if (index < _before)
            {
                int length = Math.Min(_before - index, destination.Length);
                RopeReader.CopyTo(root, from + index, destination[..length]);
                destination = destination[length..];
                index += length;
                if (destination.IsEmpty)
                {
                    return;
                }
            }

            index -= _before;
            if (index < _text.Length)
            {
                int length = Math.Min(_text.Length - index, destination.Length);
                _text.Slice(index, length).CopyTo(destination);
                destination = destination[length..];
                index += length;
            }

            if (!destination.IsEmpty)
            {
                RopeReader.CopyTo(root, end + index - _text.Length, destination);
            }
        }
    }
}
