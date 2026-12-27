namespace XylemUI;

/// <summary>
/// Finds the nodes of a window by test ID, text, or role, and where they are drawn: the one search of the test harness (design
/// §12.5, "The keys") and of the developer tools (design §12.6), so that a step tried in a running app is written in a test as it is.
/// </summary>
internal static class TreeSearch
{
    /// <summary>
    /// Finds the nodes whose test ID is <paramref name="key"/>, or, when no node has that ID, the text leaves whose text is
    /// <paramref name="key"/>, in preorder: the window's tree first, then each open popup's, back to front.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="root">The root of the window's own tree.</param>
    /// <param name="key">The test ID or the text.</param>
    /// <returns>The nodes; empty when none matches.</returns>
    public static List<Element> FindAll(UiTree tree, NodeHandle root, string key)
    {
        var found = new List<Element>();
        if (tree.TestIdCount > 0)
        {
            CollectAll(tree, root, key, byText: false, found);
        }

        if (found.Count == 0)
        {
            CollectAll(tree, root, key, byText: true, found);
        }

        return found;
    }

    /// <summary>
    /// Finds the nodes of the accessibility tree, brought up to date before, that have a role, and a name when one is given, in the
    /// tree's preorder. What a modal popup hides is left out.
    /// </summary>
    /// <param name="window">The window, whose accessibility tree is made.</param>
    /// <param name="role">The role.</param>
    /// <param name="name">The name, or <see langword="null"/> for any.</param>
    /// <returns>The nodes; empty when none matches.</returns>
    public static List<Element> FindByRole(UiWindow window, SemanticsRole role, string? name)
    {
        var found = new List<Element>();
        CollectByRole(window, window.Accessibility.Root!, role, name, found);
        return found;
    }

    /// <summary>
    /// Returns the center of a node's box as the frame draws it, in the window's physical pixels: <see cref="UiTree.WindowBoxOf"/>'s,
    /// with the scroll positions and the transforms of the nodes it is in. The rectangle around a transformed box has the box's center.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <param name="scale">The window's scale.</param>
    /// <returns>The point.</returns>
    public static (int X, int Y) CenterOf(UiTree tree, NodeHandle node, float scale)
    {
        Rect box = tree.WindowBoxOf(node);
        return ((int)MathF.Round((box.X + (box.Width / 2)) * scale), (int)MathF.Round((box.Y + (box.Height / 2)) * scale));
    }

    // The window's tree, then each open popup's, back to front (Popups).
    private static void CollectAll(UiTree tree, NodeHandle root, string key, bool byText, List<Element> found)
    {
        Collect(tree, root, key, byText, found);
        IReadOnlyList<PopupHandle> open = tree.WindowOfPart(root).Popups.Opened;
        for (int i = 0; i < open.Count; i++)
        {
            Collect(tree, open[i].Root, key, byText, found);
        }
    }

    // The nodes under a node, in preorder, whose test ID (byText false) or text (byText true) is the key.
    private static void Collect(UiTree tree, NodeHandle node, string key, bool byText, List<Element> found)
    {
        ref UiNode n = ref tree.Nodes.GetRef(node);
        bool match = byText ? n.Text is { } leaf && leaf.Text.SequenceEqual(key) : tree.TestIdOf(node) == key;
        if (match)
        {
            found.Add(new Element(tree, node));
        }

        for (NodeHandle child = n.FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            Collect(tree, child, key, byText, found);
        }
    }

    private static void CollectByRole(UiWindow window, AccessibilityNode node, SemanticsRole role, string? name, List<Element> found)
    {
        // A node written for a virtualized list's item with no row has no element of its own (design §4.4.1, "A flattened tree").
        if (node.Role == role && (name is null || node.Name == name) && node.ChildKey is null && !window.Accessibility.IsHidden(node))
        {
            found.Add(new Element(window.Tree, node.Node));
        }

        foreach (AccessibilityNode child in node.Children)
        {
            CollectByRole(window, child, role, name, found);
        }

        if (node.OutlineCount > 0)
        {
            foreach (AccessibilityNode item in node.Outline)
            {
                CollectByRole(window, item, role, name, found);
            }
        }
    }
}
