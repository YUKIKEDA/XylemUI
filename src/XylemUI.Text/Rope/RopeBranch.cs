namespace XylemUI.Text;

/// <summary>
/// A node of the tree of a <see cref="TextBuffer"/> with 2 to <see cref="Most"/> children, all of one height; at least
/// <see cref="Fewest"/>, unless it is the root.
/// </summary>
/// <param name="children">The children in the order of the text, an array the branch owns.</param>
internal sealed class RopeBranch(RopeChild[] children)
    : RopeNode(Sum(children, static child => child.Length), Sum(children, static child => child.Breaks), children[0].Node.Height + 1)
{
    /// <summary>
    /// The most children of a branch.
    /// </summary>
    public const int Most = 16;

    /// <summary>
    /// The fewest children of a branch that is not the root.
    /// </summary>
    public const int Fewest = Most / 2;

    private readonly RopeChild[] _children = children;

    /// <summary>
    /// Gets the children in the order of the text.
    /// </summary>
    public ReadOnlySpan<RopeChild> Children => _children;

    /// <summary>
    /// Finds the child an offset is in, and makes the offset one of the child's: an offset between two children is at the start of the
    /// second, and the end of the text is in the last.
    /// </summary>
    /// <param name="offset">The offset in the branch; the offset in the child after the call.</param>
    /// <param name="breaks">The number of line ends before the child is added to it.</param>
    /// <returns>The index of the child.</returns>
    public int Find(ref int offset, ref int breaks)
    {
        ReadOnlySpan<RopeChild> children = _children;
        int i = 0;
        for (; i < children.Length - 1 && offset >= children[i].Length; i++)
        {
            offset -= children[i].Length;
            breaks += children[i].Breaks;
        }

        return i;
    }

    private static int Sum(RopeChild[] children, Func<RopeChild, int> count)
    {
        int sum = 0;
        foreach (RopeChild child in children)
        {
            sum += count(child);
        }

        return sum;
    }
}
