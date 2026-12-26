namespace XylemUI.Text;

/// <summary>
/// Reads the tree of a <see cref="TextBuffer"/>. The callers check their arguments. Nothing here allocates.
/// </summary>
internal static class RopeReader
{
    /// <summary>
    /// Finds the leaf an offset is in: an offset between two leaves is at the start of the second.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="offset">The offset, 0 to the length of the text.</param>
    /// <param name="start">The offset the leaf starts at.</param>
    /// <param name="breaks">The number of line ends before the leaf.</param>
    /// <returns>The leaf.</returns>
    public static RopeLeaf Leaf(RopeNode root, int offset, out int start, out int breaks)
    {
        int rest = offset;
        breaks = 0;
        RopeNode node = root;
        while (node is RopeBranch branch)
        {
            node = branch.Children[branch.Find(ref rest, ref breaks)].Node;
        }

        start = offset - rest;
        return (RopeLeaf)node;
    }

    /// <summary>
    /// Gets a code unit of the text.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="offset">The offset of the code unit.</param>
    /// <returns>The code unit.</returns>
    public static char At(RopeNode root, int offset)
    {
        RopeLeaf leaf = Leaf(root, offset, out int start, out _);
        return leaf.Text[offset - start];
    }

    /// <summary>
    /// Gets the line an offset is in.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="offset">The offset, 0 to the length of the text.</param>
    /// <returns>The line, from 0.</returns>
    public static int LineAt(RopeNode root, int offset)
    {
        RopeLeaf leaf = Leaf(root, offset, out int start, out int breaks);
        ReadOnlySpan<char> text = leaf.Text;
        int at = offset - start;
        breaks += RopeLeaf.CountBreaks(text[..at]);

        // The CR before the offset is not a line's end when its LF comes after the offset.
        return at > 0 && at < text.Length && text[at - 1] == '\r' && text[at] == '\n' ? breaks - 1 : breaks;
    }

    /// <summary>
    /// Gets the offset a line starts at.
    /// </summary>
    /// <param name="root">The root.</param>
    /// <param name="line">The line, from 0 to the number of line ends.</param>
    /// <returns>The offset.</returns>
    public static int LineStart(RopeNode root, int line)
    {
        if (line == 0)
        {
            return 0;
        }

        // The line starts after the line-th line end of the text, which is in one leaf.
        int start = 0;
        int rest = line;
        RopeNode node = root;
        while (node is RopeBranch branch)
        {
            ReadOnlySpan<RopeChild> children = branch.Children;
            int i = 0;
            for (; rest > children[i].Breaks; i++)
            {
                rest -= children[i].Breaks;
                start += children[i].Length;
            }

            node = children[i].Node;
        }

        ReadOnlySpan<char> text = ((RopeLeaf)node).Text;
        int at = 0;
        for (; rest > 0; rest--)
        {
            at += text[at..].IndexOfAny('\r', '\n') + 1;
            if (text[at - 1] == '\r' && at < text.Length && text[at] == '\n')
            {
                at++;
            }
        }

        return start + at;
    }

    /// <summary>
    /// Copies a part of the text.
    /// </summary>
    /// <param name="node">The root.</param>
    /// <param name="start">The offset of the part.</param>
    /// <param name="destination">Where it goes; its length is the length of the part.</param>
    public static void CopyTo(RopeNode node, int start, Span<char> destination)
    {
        if (node is RopeLeaf leaf)
        {
            leaf.Text.Slice(start, destination.Length).CopyTo(destination);
            return;
        }

        foreach (ref readonly RopeChild child in ((RopeBranch)node).Children)
        {
            if (destination.IsEmpty)
            {
                return;
            }

            if (start < child.Length)
            {
                int length = Math.Min(child.Length - start, destination.Length);
                CopyTo(child.Node, start, destination[..length]);
                destination = destination[length..];
                start = 0;
            }
            else
            {
                start -= child.Length;
            }
        }
    }
}
