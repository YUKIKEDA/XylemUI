namespace XylemUI.Text;

/// <summary>
/// A child of a <see cref="RopeBranch"/>, with its counts beside it, so that a search of the branch does not read the children it passes.
/// </summary>
/// <param name="node">The child.</param>
internal readonly struct RopeChild(RopeNode node)
{
    /// <summary>
    /// The child.
    /// </summary>
    public readonly RopeNode Node = node;

    /// <summary>
    /// The number of UTF-16 code units below the child.
    /// </summary>
    public readonly int Length = node.Length;

    /// <summary>
    /// The number of line ends below the child.
    /// </summary>
    public readonly int Breaks = node.Breaks;
}
