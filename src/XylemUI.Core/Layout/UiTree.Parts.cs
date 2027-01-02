namespace XylemUI;

/// <content>
/// How the developer tools know a part again when it is made again (design §12.6, "選んだ部品の覚え方").
/// </content>
internal sealed partial class UiTree
{
    /// <summary>
    /// Gets or sets who is told of the parts that come and go: the developer tools, from the first value they try in the window.
    /// </summary>
    internal IPartWatcher? PartWatcher { get; set; }

    /// <summary>
    /// Returns the path to a node from its root.
    /// </summary>
    /// <param name="node">The node, which is alive.</param>
    /// <returns>The path, or <see langword="null"/> while the node hangs from no root.</returns>
    internal PartPath? PathOf(NodeHandle node)
    {
        var steps = new List<PartPath.Step>();
        NodeHandle at = node;
        while (true)
        {
            string? made = PlaceOf(at)?.Id;
            NodeHandle parent = Nodes.GetRef(at).Parent;
            if (HotReloadPlaces.RowOf(this, at) is { Key: { } key } row)
            {
                steps.Add(new PartPath.Step(made, 0, key, row.Copy, parent));
            }
            else
            {
                steps.Add(new PartPath.Step(made, parent.IsNone ? 0 : OrderOf(parent, at, made), null, 0, default));
            }

            if (parent.IsNone)
            {
                break;
            }

            at = parent;
        }

        if (!IsRoot(at))
        {
            return null;
        }

        steps.Reverse();
        return new PartPath(at, [.. steps]);
    }

    /// <summary>
    /// Finds the part a path leads to now.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>Its node; no node when there is none, or when its popup closed and cannot be told from the others.</returns>
    internal NodeHandle Find(PartPath path)
    {
        if (Nodes.IsAlive(path.Root) && IsRoot(path.Root))
        {
            return FindFrom(path.Root, path);
        }

        if (path.HasCall)
        {
            foreach (PopupHandle popup in MainWindow.Popups.Opened)
            {
                if (FindFrom(popup.Root, path) is { IsNone: false } node)
                {
                    return node;
                }
            }
        }

        return default;
    }

    /// <summary>
    /// Returns whether a node is in the tree, or in one of its popups: a node that was taken out is not, though it may come back.
    /// </summary>
    /// <param name="node">The node, which is alive.</param>
    /// <returns>Whether it is.</returns>
    internal bool HangsFromRoot(NodeHandle node)
    {
        while (Nodes.GetRef(node).Parent is { IsNone: false } parent)
        {
            node = parent;
        }

        return IsRoot(node);
    }

    /// <summary>
    /// Returns where a node is among those of the call that made it: the same for the same node of each part that one line makes.
    /// </summary>
    /// <param name="node">The node, which is alive.</param>
    /// <returns>The orders from the call's topmost node down to the node; empty for the topmost.</returns>
    internal int[] WithinCallOf(NodeHandle node)
    {
        var orders = new List<int>();
        ChangePlace? call = PlaceOf(node);
        for (
            NodeHandle at = node, parent = Nodes.GetRef(at).Parent;
            !parent.IsNone && ReferenceEquals(PlaceOf(parent), call);
            at = parent, parent = Nodes.GetRef(at).Parent
        )
        {
            int order = 0;
            for (NodeHandle child = Nodes.GetRef(parent).FirstChild; child != at; child = Nodes.GetRef(child).NextSibling)
            {
                order += ReferenceEquals(PlaceOf(child), call) ? 1 : 0;
            }

            orders.Add(order);
        }

        orders.Reverse();
        return [.. orders];
    }

    /// <summary>
    /// Tells the developer tools that a list has other items.
    /// </summary>
    /// <param name="list">The node that has the rows.</param>
    /// <param name="has">Returns whether an item has a key.</param>
    internal void TellItemsChanged(NodeHandle list, Func<object, bool> has) => PartWatcher?.ItemsChanged(list, has);

    private NodeHandle FindFrom(NodeHandle root, PartPath path)
    {
        if (PlaceOf(root)?.Id != path.Steps[0].Made)
        {
            return default;
        }

        NodeHandle at = root;
        for (int i = 1; i < path.Steps.Count && !at.IsNone; i++)
        {
            at = ChildAt(at, path.Steps[i]);
        }

        return at;
    }

    private NodeHandle ChildAt(NodeHandle parent, in PartPath.Step step)
    {
        int order = 0;
        for (NodeHandle child = Nodes.GetRef(parent).FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
        {
            string? made = PlaceOf(child)?.Id;
            bool isIt = HotReloadPlaces.RowOf(this, child) is { Key: { } key } row
                ? step.IsSame(new PartPath.Step(made, 0, key, row.Copy, parent))
                : made == step.Made && step.IsSame(new PartPath.Step(made, order++, null, 0, default));
            if (isIt)
            {
                return child;
            }
        }

        return default;
    }

    // Of a node with no parent. A popup's root is attached too; one that was taken out keeps its attachment and also its depth, by which it
    // is told from them.
    private bool IsRoot(NodeHandle node) => node == WindowOfPart(node).Root || (Nodes.GetRef(node).Depth == 0 && Nodes.GetRef(node).IsAttached);

    // The order of a node among the siblings that the same call made; rows are known by their keys, and are not counted.
    private int OrderOf(NodeHandle parent, NodeHandle node, string? made)
    {
        int order = 0;
        for (NodeHandle child = Nodes.GetRef(parent).FirstChild; child != node; child = Nodes.GetRef(child).NextSibling)
        {
            order += PlaceOf(child)?.Id == made && HotReloadPlaces.RowOf(this, child) is null ? 1 : 0;
        }

        return order;
    }
}
