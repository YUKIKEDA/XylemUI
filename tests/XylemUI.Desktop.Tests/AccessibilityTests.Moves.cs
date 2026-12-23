using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A node of the accessibility tree is in one place, with an id the tree knows, whatever moves it (Issue #1177): a row of a list that
// nests its rows, a node that changes its owner, and the nodes written for the items of a list whose role changes. AccessKit ends the
// process on a child of two nodes and on a child it was not given.
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// A row of a list that nests its rows stays where the list puts it when the row names an owner: it is in the tree once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "owner" and a virtualized list of the role Tree with 10 rows of the role TreeItem, item 0 the parent of
    ///   items 1 and 5; row 5 has a signal of its owner, empty; the tree made.
    ///
    /// Steps:
    /// - Set the signal to the group; settle; set it to default; settle. After each, walk the tree, and compare it with one made
    ///   from scratch.
    ///
    /// Expected:
    /// - Each time, every node is met once, under its parent and with an id the tree finds; row 5 under row 0; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_OfARowOfAListThatNests_LeavesTheRowInOnePlace()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10)]);
        Signal<Element> owner = Signal.Create<Element>(default);
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            group = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "owner" });
            return Column(
                group,
                Box()
                    .Width(200)
                    .Height(300)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree, Name = "list" })
                    .VirtualFor(
                        items,
                        static i => i,
                        item =>
                        {
                            int index = item.Get();
                            Element row = Box()
                                .Height(20)
                                .TestId($"row{index}")
                                .Accessible(new AccessibilityInfo { Role = SemanticsRole.TreeItem, Name = $"n{index}" });
                            return index == 5 ? row.AccessibleOwner(owner) : row;
                        },
                        new VirtualListState(),
                        new VirtualOptions { AccessibleParent = ParentOfTen }
                    )
            );
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        NodeHandle row = app.Find("row5").Node;
        foreach (Element next in new[] { group, default })
        {
            owner.Set(next);
            _ = app.PumpAndSettle();

            AssertEachNodeOnce(tree);
            Assert.Equal("n0", tree.Find(row)!.Parent!.Name);
            AssertSameAsATreeMadeFromScratch(app);
        }
    }

    /// <summary>
    /// A list that nests its rows, whose role holds no children for a while, gives back the numbers of the nodes it wrote for items
    /// with no row, and writes new nodes when its role holds children again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A virtualized list of the role Tree, 300 high, of 100 rows 20 high, every item under item 0, scrolled so that row 0 is not
    ///   made: item 0's node is written from its information; the tree made.
    ///
    /// Steps:
    /// - Set the list's role to Image; settle; set it to Tree; settle. After each, walk the tree, and compare it with one made from
    ///   scratch.
    ///
    /// Expected:
    /// - Each time, every node is met once and with an id the tree finds; item 0's node has another number and another id than
    ///   before; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListThatNests_RoleWithNoChildrenAndBack_WritesItsItemsAgain()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        var state = new VirtualListState();
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            list = Box()
                .Width(200)
                .Height(300)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree })
                .VirtualFor(
                    items,
                    static i => i,
                    static item =>
                    {
                        int index = item.Get();
                        return Box().Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.TreeItem, Name = $"n{index}" });
                    },
                    state,
                    new VirtualOptions
                    {
                        AccessibleParent = static i => i == 0 ? -1 : 0,
                        AccessibleItem = static i => new AccessibilityInfo { Role = SemanticsRole.TreeItem, Name = $"n{i}" },
                    }
                )
        );
        _ = app.PumpAndSettle();
        state.Scroll.ScrollTo(new Vector2(0, 1_000));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode first = Assert.Single(tree.Find(list.Node)!.Outline);
        (int? number, AccessibilityNodeId id) = (first.ChildKey, first.Id);

        app.Tree.SetAccessibility(list.Node, new AccessibilityInfo { Role = SemanticsRole.Image });
        _ = app.PumpAndSettle();
        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);
        app.Tree.SetAccessibility(list.Node, new AccessibilityInfo { Role = SemanticsRole.Tree });
        _ = app.PumpAndSettle();
        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);

        AccessibilityNode again = Assert.Single(tree.Find(list.Node)!.Outline);
        Assert.NotNull(number);
        Assert.NotEqual((number, id), (again.ChildKey, again.Id));
        Assert.NotEqual(number, again.ChildKey);
    }

    /// <summary>
    /// A node that changes its owner keeps its id, whichever of the two owners is nearer the window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the group "a", the group "outer" holding the group "deep", and the button "x" owned by a signal holding a; the
    ///   tree made.
    ///
    /// Steps:
    /// - Set the signal to deep, a, deep, outer, deep, default, and a in turn; settle after each. Read x's id and its parent, walk
    ///   the tree, and compare it with one made from scratch.
    ///
    /// Expected:
    /// - x under each owner, and under the window for default, with the id it began with; every node met once; the trees the same.
    ///   Before the fix, an update that took x from an owner before the other owner took it removed x and made it again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_NearerOrDeeper_KeepsTheId()
    {
        Element a = default;
        Element outer = default;
        Element deep = default;
        Element x = default;
        Signal<Element> owner = Signal.Create<Element>(default);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            a = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "a" });
            deep = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "deep" });
            outer = Box(deep).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "outer" });
            x = Named("x", SemanticsRole.Button).AccessibleOwner(owner);
            owner.Set(a);
            return Column(a, outer, x);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNodeId id = tree.Find(x.Node)!.Id;
        var kept = new List<(string?, bool)>();
        foreach (Element next in new[] { deep, a, deep, outer, deep, default, a })
        {
            owner.Set(next);
            _ = app.PumpAndSettle();
            AccessibilityNode node = tree.Find(x.Node)!;
            kept.Add((node.Parent == tree.Root ? "window" : node.Parent!.Name, node.Id == id));
            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
        }

        Assert.Equal([("deep", true), ("a", true), ("deep", true), ("outer", true), ("deep", true), ("window", true), ("a", true)], kept);
    }

    // Walks the tree as the Platform does: each node is met once, under the parent it names, with an id the tree finds.
    private static void AssertEachNodeOnce(AccessibilityTree tree)
    {
        var met = new HashSet<AccessibilityNodeId>();
        Walk(tree.Root!);

        void Walk(AccessibilityNode node)
        {
            Assert.True(met.Add(node.Id), $"{node.Name} is met twice.");
            Assert.Same(node, tree.Find(node.Id));
            foreach (AccessibilityNode child in node.OutlineCount > 0 ? [.. node.Children, .. node.Outline] : node.Children)
            {
                Assert.Same(node, child.Parent);
                Walk(child);
            }
        }
    }
}
