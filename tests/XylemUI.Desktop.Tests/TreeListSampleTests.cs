using TreeList;
using XylemUI.Testing.XUnit;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The tree of samples/TreeList as a screen reader reads it and as its keys move the focus (issues #1445 and #1446, the NVDA check
/// of 2026-12-19): the sample's own root function, headless.
/// </summary>
public sealed class TreeListSampleTests
{
    /// <summary>
    /// Each item's place and count are those among its siblings, the count read from the nearest node above that holds one as
    /// AccessKit reads it (design §4.4.1, "数は入れ物に"), and a node with children reports whether it is open, as WinUI's
    /// TreeViewItemAutomationPeer does (ExpandCollapseState, GetPositionInSetCore, and GetSizeOfSetCore).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root: 1,000 roots, each with children 1 and 5 of its ten, which have 2 to 4 and 6 to 9; all open.
    ///
    /// Steps:
    /// - Settle; read the tree's node and the nodes of items 0, 1, 4, 5, 7, and 10: the level, the place, the open state, the parent
    ///   node's name, and the count of the nearest node above that holds one.
    ///
    /// Expected:
    /// - The tree "Items" holds 1,000. Item 0: level 1, 1 of 1,000, open. Item 1: level 2, 1 of 2, open, under item 0. Item 4: level
    ///   3, 3 of 3, a leaf, under item 1. Item 5: level 2, 2 of 2, open. Item 7: level 3, 2 of 4, a leaf, under item 5. Item 10: 2 of
    ///   1,000.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Items_PlaceAndCountAmongSiblings_AndOpenState()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(TreeListApp.Root);
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        Element box = Assert.Single(app.FindByRole(SemanticsRole.Tree, "Items"));
        (int, int, int, bool?, string?) Read(string name)
        {
            Element item = Assert.Single(app.FindByRole(SemanticsRole.TreeItem, name));
            AccessibilityNodeInfo info = app.AccessibilityOf(item);
            AccessibilityNode node = tree.Find(item.Node)!;
            AccessibilityNode? holder = node.Parent;
            while (holder is not null && holder.SizeOfSet < 0)
            {
                holder = holder.Parent;
            }

            return (info.Level, info.PositionInSet, holder?.SizeOfSet ?? 0, info.IsExpanded, node.Parent?.Name);
        }

        Assert.Equal(1_000, app.AccessibilityOf(box).SizeOfSet);
        Assert.Equal((1, 1, 1_000, (bool?)true, "Items"), Read("Item 0"));
        Assert.Equal((2, 1, 2, (bool?)true, "Item 0"), Read("Item 1"));
        Assert.Equal((3, 3, 3, (bool?)null, "Item 1"), Read("Item 4"));
        Assert.Equal((2, 2, 2, (bool?)true, "Item 0"), Read("Item 5"));
        Assert.Equal((3, 2, 4, (bool?)null, "Item 5"), Read("Item 7"));
        Assert.Equal((1, 2, 1_000, (bool?)true, "Items"), Read("Item 10"));
    }

    /// <summary>
    /// The arrows, Home, and End move the focus among the rows as WinUI's TreeView does (TreeViewItem::HandleExpandCollapse; design
    /// §13.1's table of keys): Down and Up to the next and the previous row, Right on an open node to its first child, Left on an
    /// open node closes it and on another goes to its parent, Right on a closed node opens it, and Home and End to the first and the
    /// last row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The sample's root, settled, with the focus on item 0's row.
    ///
    /// Steps:
    /// - Press Down, Up, Right, Left (on item 1), Left, Right (on item 0, open), Right (on item 1, closed), End, and Home; after each,
    ///   settle and read the focused node's name and, while item 1's node is in the accessibility tree, its open state.
    ///
    /// Expected:
    /// - Item 1 open; item 0; item 1; item 1 closed; item 0; item 1; item 1 open again; item 9999, far from item 1, whose node has
    ///   left; item 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveTheFocus_AsWinUIsTreeView()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(TreeListApp.Root);
        _ = app.PumpAndSettle();
        _ = app.Focus(Assert.Single(app.FindByRole(SemanticsRole.TreeItem, "Item 0")));
        _ = app.PumpAndSettle();

        var read = new List<string>();
        foreach (Key key in (Key[])[Key.Down, Key.Up, Key.Right, Key.Left, Key.Left, Key.Right, Key.Right, Key.End, Key.Home])
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            string? focused = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused)).Name;
            IReadOnlyList<Element> one = app.FindByRole(SemanticsRole.TreeItem, "Item 1");
            read.Add(one.Count == 0 ? $"{focused}" : $"{focused} {app.AccessibilityOf(one[0]).IsExpanded}");
        }

        Assert.Equal(
            ["Item 1 True", "Item 0 True", "Item 1 True", "Item 1 False", "Item 0 False", "Item 1 False", "Item 1 True", "Item 9999", "Item 0 True"],
            read
        );
    }
}
