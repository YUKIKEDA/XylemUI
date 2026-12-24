using System.Numerics;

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
    /// <param name="tree">The tree, whose accessibility tree is made.</param>
    /// <param name="role">The role.</param>
    /// <param name="name">The name, or <see langword="null"/> for any.</param>
    /// <returns>The nodes; empty when none matches.</returns>
    public static List<Element> FindByRole(UiTree tree, SemanticsRole role, string? name)
    {
        var found = new List<Element>();
        CollectByRole(tree, tree.Accessibility.Root!, role, name, found);
        return found;
    }

    /// <summary>
    /// Returns the center of a node's box in the window's physical pixels: its drawn box (its layout box with the drawn size of
    /// design §5.0 put on it, as a scroll bar's thumb has), moved by the scroll positions of the scroll containers it is in,
    /// except the container of a pinned child, which stays in place, and by the shift of a row that stays at a virtualized list's
    /// start, as the frame draws them. Transforms are not applied.
    /// </summary>
    /// <param name="tree">The tree.</param>
    /// <param name="node">The node.</param>
    /// <param name="scale">The window's scale.</param>
    /// <returns>The point.</returns>
    public static (int X, int Y) CenterOf(UiTree tree, NodeHandle node, float scale)
    {
        Rect rect = tree.DrawnRectOf(node);
        var point = new Vector2(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2)) + tree.StuckShiftOf(node);
        for (NodeHandle parent = tree.Nodes.GetRef(node).Parent; !parent.IsNone; parent = tree.Nodes.GetRef(parent).Parent)
        {
            Rect box = tree.Nodes.GetRef(parent).Layout.Rect;
            point -= tree.ScrollOffsetOf(parent);
            point += new Vector2(box.X, box.Y) + tree.StuckShiftOf(parent);
        }

        return ((int)MathF.Round(point.X * scale), (int)MathF.Round(point.Y * scale));
    }

    // The window's tree, then each open popup's, back to front (Popups).
    private static void CollectAll(UiTree tree, NodeHandle root, string key, bool byText, List<Element> found)
    {
        Collect(tree, root, key, byText, found);
        IReadOnlyList<PopupHandle> open = tree.Popups.Opened;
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

    private static void CollectByRole(UiTree tree, AccessibilityNode node, SemanticsRole role, string? name, List<Element> found)
    {
        // A node written for a virtualized list's item with no row has no element of its own (design §4.4.1, "A flattened tree").
        if (node.Role == role && (name is null || node.Name == name) && node.ChildKey is null && !tree.Accessibility.IsHidden(node))
        {
            found.Add(new Element(tree, node.Node));
        }

        foreach (AccessibilityNode child in node.Children)
        {
            CollectByRole(tree, child, role, name, found);
        }

        if (node.OutlineCount > 0)
        {
            foreach (AccessibilityNode item in node.Outline)
            {
                CollectByRole(tree, item, role, name, found);
            }
        }
    }
}
