using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The places of the items of a menu or a radio group among those that show (design §4.4.1, "Level, place, and count").
/// </content>
public static partial class Primitive
{
    // Gives each item of a set its place among the items that show, and the set their number, now and each time a node in the
    // set is put in, taken out, hidden, shown, or left out of the accessibility tree; not for a change outside the set, such as a list
    // that scrolls, and not when another item is chosen, which moves none.
    private static void TrackPlaces(UiTree tree, NodeHandle set) =>
        _ = Effect.Create(() =>
        {
            tree.TrackItems(set);
            PlaceItems(tree, set);
        });

    // Gives each item of a set its place among the items that show, in the order of the tree, and the set their number. A separator
    // and a hidden item are not counted (WinUI's MenuFlyoutPresenter_Partial.cpp, lines 1091 to 1200, for a menu), a disabled one is.
    // What an item holds is its content, and a set inside the set has items of its own: neither is walked.
    private static void PlaceItems(UiTree tree, NodeHandle set)
    {
        if (!tree.Nodes.IsAlive(set))
        {
            return;
        }

        int count = 0;
        NodeHandle node = NextInSubtree(tree, set, set);
        while (!node.IsNone)
        {
            bool shown = !tree.Nodes.GetRef(node).HidesSubtree && !tree.IsAccessibilityExcluded(node);
            SemanticsRole? role = shown ? tree.PartAccessibilityOf(node)?.Role : null;
            bool item = role is SemanticsRole.MenuItem or SemanticsRole.MenuItemCheckBox or SemanticsRole.MenuItemRadio or SemanticsRole.RadioButton;
            if (item)
            {
                tree.SetAccessibilityPlace(node, ++count, count: 0);
            }

            bool passed = item || !shown || role is SemanticsRole.Menu or SemanticsRole.MenuBar or SemanticsRole.RadioGroup;
            node = passed ? NextAfter(tree, node, set) : NextInSubtree(tree, node, set);
        }

        tree.SetAccessibilityPlace(set, place: 0, count);
    }
}
