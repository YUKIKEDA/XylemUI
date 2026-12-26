namespace XylemUI.Text;

/// <summary>
/// Makes trees of leaves: each call returns a tree that shares the nodes it did not have to make with the trees it was given.
/// </summary>
/// <remarks>
/// A tree given or returned may have a root with fewer than <see cref="RopeBranch.Fewest"/> children; no other branch does. A tree of no
/// text is <see cref="RopeLeaf.Empty"/>.
/// </remarks>
internal static class RopeTree
{
    /// <summary>
    /// Makes a tree of leaves.
    /// </summary>
    /// <param name="nodes">The leaves in order, none of them empty. The call uses the list for its own work.</param>
    /// <returns>The root.</returns>
    public static RopeNode Of(List<RopeNode> nodes)
    {
        while (nodes.Count > 1)
        {
            // As few parents as hold them all, with as many children each, or one more: at least half of the most.
            int parents = (nodes.Count + RopeBranch.Most - 1) / RopeBranch.Most;
            int from = 0;
            for (int i = 0; i < parents; i++)
            {
                int to = (int)((long)nodes.Count * (i + 1) / parents);
                var children = new RopeChild[to - from];
                for (int c = 0; c < children.Length; c++)
                {
                    children[c] = new RopeChild(nodes[from + c]);
                }

                nodes[i] = new RopeBranch(children);
                from = to;
            }

            nodes.RemoveRange(parents, nodes.Count - parents);
        }

        return nodes.Count == 0 ? RopeLeaf.Empty : nodes[0];
    }

    /// <summary>
    /// Puts another leaf in the place of one.
    /// </summary>
    /// <param name="node">The root.</param>
    /// <param name="start">The offset the leaf starts at.</param>
    /// <param name="leaf">The new leaf.</param>
    /// <returns>The new root.</returns>
    public static RopeNode With(RopeNode node, int start, RopeLeaf leaf)
    {
        if (node is not RopeBranch branch)
        {
            return leaf;
        }

        int breaks = 0;
        int i = branch.Find(ref start, ref breaks);
        RopeChild[] children = branch.Children.ToArray();
        children[i] = new RopeChild(With(children[i].Node, start, leaf));
        return new RopeBranch(children);
    }

    /// <summary>
    /// Makes the tree of the leaves before an offset.
    /// </summary>
    /// <param name="node">The root.</param>
    /// <param name="offset">The offset, between two leaves or at an end of the text.</param>
    /// <returns>The root of the leaves before it.</returns>
    public static RopeNode Before(RopeNode node, int offset)
    {
        if (offset == 0)
        {
            return RopeLeaf.Empty;
        }

        if (offset == node.Length)
        {
            return node;
        }

        var branch = (RopeBranch)node;
        int breaks = 0;
        int i = branch.Find(ref offset, ref breaks);
        return Join(Part(branch.Children[..i]), Before(branch.Children[i].Node, offset));
    }

    /// <summary>
    /// Makes the tree of the leaves after an offset.
    /// </summary>
    /// <param name="node">The root.</param>
    /// <param name="offset">The offset, between two leaves or at an end of the text.</param>
    /// <returns>The root of the leaves after it.</returns>
    public static RopeNode After(RopeNode node, int offset)
    {
        if (offset == node.Length)
        {
            return RopeLeaf.Empty;
        }

        if (offset == 0)
        {
            return node;
        }

        var branch = (RopeBranch)node;
        int breaks = 0;
        int i = branch.Find(ref offset, ref breaks);
        return Join(After(branch.Children[i].Node, offset), Part(branch.Children[(i + 1)..]));
    }

    /// <summary>
    /// Makes the tree of the leaves of two trees, one after the other.
    /// </summary>
    /// <param name="first">The root of the first.</param>
    /// <param name="second">The root of the second.</param>
    /// <returns>The root of both.</returns>
    public static RopeNode Join(RopeNode first, RopeNode second)
    {
        if (first.Length == 0)
        {
            return second;
        }

        if (second.Length == 0)
        {
            return first;
        }

        // The lower tree goes into the edge of the higher one, at its own height.
        if (first.Height > second.Height)
        {
            ReadOnlySpan<RopeChild> children = ((RopeBranch)first).Children;
            RopeNode last = Join(children[^1].Node, second);
            return last.Height < first.Height ? Pack(children[..^1], [new RopeChild(last)]) : Pack(children[..^1], ((RopeBranch)last).Children);
        }

        if (first.Height < second.Height)
        {
            ReadOnlySpan<RopeChild> children = ((RopeBranch)second).Children;
            RopeNode head = Join(first, children[0].Node);
            return head.Height < second.Height ? Pack([new RopeChild(head)], children[1..]) : Pack(((RopeBranch)head).Children, children[1..]);
        }

        return
            first is RopeBranch left
            && second is RopeBranch right
            && (left.Children.Length < RopeBranch.Fewest || right.Children.Length < RopeBranch.Fewest)
            ? Pack(left.Children, right.Children)
            : new RopeBranch([new RopeChild(first), new RopeChild(second)]);
    }

    // The tree of some neighboring children of a branch.
    private static RopeNode Part(ReadOnlySpan<RopeChild> children) =>
        children.Length switch
        {
            0 => RopeLeaf.Empty,
            1 => children[0].Node,
            _ => new RopeBranch(children.ToArray()),
        };

    // One branch of the children of two, or two branches below a new root when they are too many for one.
    private static RopeBranch Pack(ReadOnlySpan<RopeChild> first, ReadOnlySpan<RopeChild> second)
    {
        RopeChild[] all = [.. first, .. second];
        if (all.Length <= RopeBranch.Most)
        {
            return new RopeBranch(all);
        }

        int half = all.Length / 2;
        return new RopeBranch([new RopeChild(new RopeBranch(all[..half])), new RopeChild(new RopeBranch(all[half..]))]);
    }
}
