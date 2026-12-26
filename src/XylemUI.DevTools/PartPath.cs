namespace XylemUI;

/// <summary>
/// How the tools find a part again after its node is gone (design §12.6, "選んだ部品の覚え方"): the line that made it and its place among
/// its siblings that the same line made, and the same of each node it is in, so that a part whose parent was made again is found too.
/// </summary>
internal sealed class PartPath
{
    // From the root down to the part.
    private readonly List<(NodeHandle Node, ChangePlace? Place, int Order)> _steps = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="PartPath"/> class.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The part's node, which is alive.</param>
    public PartPath(UiTree tree, NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            ChangePlace? place = tree.PlaceOf(at);
            _steps.Add((at, place, OrderOf(tree, at, place)));
        }

        _steps.Reverse();
    }

    /// <summary>
    /// Finds the part.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <returns>Its node, or the one that has its place now; no node when there is none.</returns>
    public NodeHandle Find(UiTree tree)
    {
        int step = _steps.FindLastIndex(known => tree.Nodes.IsAlive(known.Node));
        if (step < 0)
        {
            return default;
        }

        NodeHandle at = _steps[step].Node;
        while (++step < _steps.Count)
        {
            at = ChildAt(tree, at, _steps[step].Place, _steps[step].Order);
            if (at.IsNone)
            {
                return default;
            }
        }

        return at;
    }

    private static int OrderOf(UiTree tree, NodeHandle node, ChangePlace? place)
    {
        int order = 0;
        NodeHandle parent = tree.Nodes.GetRef(node).Parent;
        if (parent.IsNone)
        {
            return order;
        }

        for (NodeHandle child = tree.Nodes.GetRef(parent).FirstChild; child != node; child = tree.Nodes.GetRef(child).NextSibling)
        {
            order += Equals(tree.PlaceOf(child), place) ? 1 : 0;
        }

        return order;
    }

    private static NodeHandle ChildAt(UiTree tree, NodeHandle parent, ChangePlace? place, int order)
    {
        for (NodeHandle child = tree.Nodes.GetRef(parent).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (Equals(tree.PlaceOf(child), place) && order-- == 0)
            {
                return child;
            }
        }

        return default;
    }
}
