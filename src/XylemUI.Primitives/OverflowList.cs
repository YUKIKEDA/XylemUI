using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The overflow list (design §13.1, "そのほかの組", "「+N」の一覧").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes the node a button that opens a list in a <see cref="Flyout"/> while the signal is true (design §13.1, "そのほかの組",
    /// "「+N」の一覧"): the items that a row of parts did not show, such as the people behind an avatar group's "+N". The node takes
    /// the focus; a press, Enter, Space, and its access text's key open the list, and close it when it is open. The list is the
    /// flyout's: it keeps Tab in it, and Esc, a press outside it, and the window's deactivation close it and give the focus back to
    /// the button. Each item takes the focus, the first when the list opens, or the list's box itself when it has no item; the up and
    /// the down arrows, Home, and End move the focus among the items and stop at the ends, and Tab stops at one item, the last that
    /// had the focus (<see cref="OverflowListActions"/>, <see cref="PrimitiveKeyBindings.OverflowListContext"/>). Assistive technology reads the
    /// button as a button that opens and closes, named by <see cref="OverflowListOptions.Name"/> or else by its content; the list's
    /// box as a dialog named "Overflow" in the window's language; the node <paramref name="items"/> makes as a list; and each of that
    /// node's children it has when made, and has given no role of its own, as an item of the list. The items are found once, when
    /// the list is made: a child added to the list later is no item, takes no place, and is not reached by the keys. It has no look.
    /// </summary>
    /// <param name="button">The node that becomes the button.</param>
    /// <param name="isOpen">Whether the list is open, written both ways.</param>
    /// <param name="items">Makes the list: a node of the same window with no parent whose children are the items, made each time it
    /// opens.</param>
    /// <param name="options">The button's name, where the list goes, and how it moves; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">The node is no node, or there is no current scope.</exception>
    public static Element OverflowList(this Element button, Signal<bool> isOpen, Func<Element> items, OverflowListOptions? options = null) =>
        OverflowList(button, isOpen, items, options, dress: null);

    /// <summary>
    /// Makes an overflow list and gives the list's box to <paramref name="dress"/> each time it is made, for a theme's look around the
    /// list (see <see cref="OverflowList(Element, Signal{bool}, Func{Element}, OverflowListOptions?)"/>).
    /// </summary>
    /// <param name="button">The node that becomes the button.</param>
    /// <param name="isOpen">Whether the list is open.</param>
    /// <param name="items">Makes the list.</param>
    /// <param name="options">The button's name, where the list goes, and how it moves.</param>
    /// <param name="dress">Takes the list's box; <see langword="null"/> for none.</param>
    /// <returns>The same node.</returns>
    internal static Element OverflowList(
        this Element button,
        Signal<bool> isOpen,
        Func<Element> items,
        OverflowListOptions? options,
        Action<Element>? dress
    )
    {
        ArgumentNullException.ThrowIfNull(isOpen);
        ArgumentNullException.ThrowIfNull(items);
        UiTree tree = button.TreeOrThrow();
        RequireScope(nameof(OverflowList));
        OverflowListOptions settings = options ?? new OverflowListOptions();
        NodeHandle node = button.Node;
        tree.SetPartAccessibility(node, settings.Name is { } name ? Roles.Button with { Name = name } : Roles.Button);

        // Fluent v9's trigger toggles its popover on a click (react-popover's usePopoverTrigger.ts lines 45 to 49): a press on the
        // button while the list is open is taken by the flyout, which closes, so the click here only opens it.
        _ = button.Focusable().OnClick(() => isOpen.Set(!isOpen.Peek()));
        RegisterHost(tree, node, ButtonHost.Instance);

        // Fluent v9 names the surface itself, not by its trigger (useAvatarGroupPopover.tsx line 137, aria-label "Overflow").
        _ = OpenFlyout(
            tree,
            node,
            default,
            isOpen,
            () => MarkOverflowList(tree, items()),
            settings.Placement,
            settings.Motion,
            label: static text => text.OverflowListLabel,
            dress: dress
        );
        return WithButtonKeys(button, acceptsEnter: true);
    }

    // The list and its items (useAvatarGroupPopover.tsx lines 128 to 133, the content's role list; AvatarGroupItem's li): a child that
    // has a role of its own, the app's or a part's, such as a scroll bar the theme put in the list, keeps it. The items carry their places and the list their
    // count, which a browser counts for Fluent's li and AccessKit reads on the container (PR #1453). Each item takes the focus: the flyout focuses
    // the first when it opens, and from then on the item with the focus is the list's one Tab stop (design §13.1, "「+N」の一覧",
    // Issue #1462's question 1).
    private static Element MarkOverflowList(UiTree tree, Element list)
    {
        NodeHandle node = list.Node;
        var items = new List<NodeHandle>();
        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (tree.AccessibilityInfoOf(child)?.Role is null)
            {
                items.Add(child);
                tree.SetPartAccessibility(child, Roles.ListItem with { PositionInSet = items.Count });
                _ = new Element(tree, child).Focusable();
            }
        }

        tree.SetPartAccessibility(node, new AccessibilityInfo { Role = SemanticsRole.List, SizeOfSet = items.Count });
        var keys = new OverflowListKeys(tree, [.. items]);
        return list.PartKeyContext(PrimitiveKeyBindings.OverflowListContext)
            .OnActionsOf<OverflowListAction>(keys.Act)
            .On(FocusEventKind.FocusIn, EventPhase.Bubble, keys.FocusIn);
    }

    // The keys of one list's items: the arrows, Home, and End move the focus among them and stop at the ends, where the key goes on to
    // the ancestors (Issue #1462's question 3; WinUI's ListView, ListViewBase_Partial_Interaction.cpp lines 3385 to 3389). The Tab
    // stop follows the focus, so that the list stays one stop and Tab comes back to the item that had the focus.
    private sealed class OverflowListKeys(UiTree tree, NodeHandle[] items)
    {
        public void Act(in ActionEvent<OverflowListAction> e)
        {
            int at = Array.IndexOf(items, tree.WindowOfPart(e.CurrentNode).Focus.Focused);
            int to =
                at < 0
                    ? -1
                    : e.Action.Step switch
                    {
                        OverflowListStep.Previous => at - 1,
                        OverflowListStep.Next => at + 1,
                        OverflowListStep.First => 0,
                        _ => items.Length - 1,
                    };
            if (to < 0 || to >= items.Length)
            {
                e.Propagate();
                return;
            }

            _ = tree.WindowOfPart(e.CurrentNode).Focus.Focus(items[to]);
        }

        public void FocusIn(in FocusEvent e)
        {
            if (Array.IndexOf(items, e.TargetNode) < 0)
            {
                return;
            }

            foreach (NodeHandle item in items)
            {
                tree.SetTabStop(item, item == e.TargetNode);
            }
        }
    }
}
