namespace XylemUI.Primitives;

public static partial class Primitive
{
    /// <summary>
    /// Reads the box the last layout gave a node, in its parent's coordinates (design §13.1, "テーマ"): a theme reads the tabs of a
    /// strip, which share their parent, to slide the selected tab's indicator from the tab selected before (row B3's Q2).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <param name="box">The node's border box; the empty box when the node is not alive.</param>
    /// <returns>Whether the node is alive and was laid out with a size above 0 both ways.</returns>
    internal static bool TryLaidOutBox(Element element, out Rect box)
    {
        if (element.Tree is not { } tree || !tree.Nodes.IsAlive(element.Node))
        {
            box = default;
            return false;
        }

        box = tree.Nodes.GetRef(element.Node).Layout.Rect;
        return box.Width > 0 && box.Height > 0;
    }
}
