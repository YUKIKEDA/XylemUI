namespace XylemUI.Text;

/// <summary>
/// A node of the tree that holds the text of a <see cref="TextBuffer"/>: a <see cref="RopeLeaf"/> with a chunk of the text, or a
/// <see cref="RopeBranch"/> with nodes of the height below it. No node changes once made, so that trees share theirs.
/// </summary>
/// <param name="length">The number of UTF-16 code units below the node.</param>
/// <param name="breaks">The number of line ends below the node.</param>
/// <param name="height">The levels below the node: 0 for a leaf.</param>
internal abstract class RopeNode(int length, int breaks, int height)
{
    /// <summary>
    /// Gets the number of UTF-16 code units below the node.
    /// </summary>
    public int Length { get; } = length;

    /// <summary>
    /// Gets the number of line ends below the node. A CR LF is never in two leaves, so that each leaf counts its own.
    /// </summary>
    public int Breaks { get; } = breaks;

    /// <summary>
    /// Gets the levels below the node: 0 for a leaf. All leaves of a tree are at one depth.
    /// </summary>
    public int Height { get; } = height;
}
