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

    /// <summary>
    /// A node that loses its role while the node above it takes its children again gives its own children to the node above, in a
    /// window with an owner.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group "above" holding a box "middle", which holds the button "low", and a button "other"; another button
    ///   owned by a group; the tree made.
    ///
    /// Steps:
    /// - Set middle's role to None and above's name to another in one update; settle. Walk the tree, and compare it with one made
    ///   from scratch.
    ///
    /// Expected:
    /// - "low" is under above; every node met once; the trees the same. While middle's node was kept to the end of the update,
    ///   it took "low" back after above had it, and removed it from the tree with itself.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RoleTakenAway_AsTheNodeAboveIsMadeAgain_KeepsTheChildren()
    {
        Element above = default;
        Element middle = default;
        Element low = default;
        Element owner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Named("owner", SemanticsRole.Group);
            low = Named("low", SemanticsRole.Button);
            middle = Box(low).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "middle" });
            above = Column(middle, Named("other", SemanticsRole.Button))
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "above" });
            return Column(owner, above, Named("owned", SemanticsRole.Button).AccessibleOwner(Signal.Create(owner)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        app.Tree.SetAccessibility(middle.Node, new AccessibilityInfo { Role = SemanticsRole.None });
        app.Tree.SetAccessibility(above.Node, new AccessibilityInfo { Role = SemanticsRole.Group, Name = "above again" });
        _ = app.PumpAndSettle();

        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);
        Assert.Equal("low other", Text(tree.Find(above.Node)!));
    }

    /// <summary>
    /// A row removed from below an owner, while the node above the owner is made again too, leaves the tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group "above" holding a group "owner" of the rows of a signal's list, 0 and 1, each a button; a button "x" after above that
    ///   the group owns; the tree made.
    ///
    /// Steps:
    /// - Set the list to row 1 alone and above's name to another in one update; settle. Walk the tree, and compare it with one made
    ///   from scratch.
    ///
    /// Expected:
    /// - "row 1" and "x" are under the owner; every node met once; the trees the same. Before the fix, above placed the owner's
    ///   children from their nodes of the UI tree, row 0's among them, which was gone: an invariant ended the process.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowRemoved_BelowAnOwner_AsTheNodeAboveIsMadeAgain_LeavesTheTree()
    {
        Signal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([0, 1]);
        Element above = default;
        Element owner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Column()
                .For(rows, static i => i, static i => Named($"row {i.Get()}", SemanticsRole.Button))
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "owner" });
            above = Box(owner).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "above" });
            return Column(above, Named("x", SemanticsRole.Button).AccessibleOwner(Signal.Create(owner)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        rows.Set([1]);
        app.Tree.SetAccessibility(above.Node, new AccessibilityInfo { Role = SemanticsRole.Group, Name = "above again" });
        _ = app.PumpAndSettle();

        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);
        Assert.Equal("row 1 x", Text(tree.Find(owner.Node)!));
    }

    /// <summary>
    /// After random changes of roles, owners, hidden and excluded boxes, texts, and the rows of a list built again, several before each
    /// update, each node is in the tree once, and what the Platform was handed is that tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 3 boxes with the role Group, each holding a text, a button, and a box with no role that holds a box with the role
    ///   Group with two buttons; a column of the rows of a signal's list, each a box with a button. Every box, button, and text of the
    ///   3 boxes has a signal of its owner, empty. The tree made, and a bridge that keeps for each node the children it had when the
    ///   Platform was last told of it, as AccessKit does. The seed of the random choices is the case's.
    ///
    /// Steps:
    /// - 150 times: make 1 to 4 changes, each on a random node: a role (None, none given, Group, Button, Image), an owner (any node, or
    ///   none), hidden or shown, left out or taken in, a text, or other rows; settle; walk the tree, and compare it with what the
    ///   bridge keeps.
    ///
    /// Expected:
    /// - Each time, every node is met once with an id the tree finds, and the bridge's nodes and their children are the tree's:
    ///   AccessKit ends the process on a tree that breaks either.
    /// </remarks>
    /// <param name="seed">The seed of the random choices.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task RandomRolesOwnersAndRebuilds_LeaveEachNodeOnceAsThePlatformHasIt(int seed)
    {
        var random = new Random(seed);
        var nodes = new List<Element>();
        var owners = new List<Signal<Element>>();
        var texts = new List<Signal<string>>();
        Signal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([0, 1, 2]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var outer = new Element[3];
            for (int i = 0; i < outer.Length; i++)
            {
                Signal<string> text = Signal.Create($"text {i}");
                texts.Add(text);
                Element deep = Owned(Column(Owned(Named($"d{i}a", SemanticsRole.Button)), Owned(Named($"d{i}b", SemanticsRole.Button))));
                _ = deep.Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
                outer[i] = Owned(Column(Owned(Elements.Text(() => text.Get())), Owned(Named($"b{i}", SemanticsRole.Button)), Owned(Box(deep))));
                _ = outer[i].Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
            }

            Element list = Column().For(rows, static i => i, static i => Box(Named($"row {i.Get()}", SemanticsRole.Button)));
            nodes.Add(list);
            return Column([.. outer, list]);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var mirror = new Mirror(tree);
        tree.Bridge = mirror;
        for (int step = 0; step < 150; step++)
        {
            int changes = random.Next(1, 5);
            for (int c = 0; c < changes; c++)
            {
                NodeHandle node = nodes[random.Next(nodes.Count)].Node;
                switch (random.Next(8))
                {
                    case 0:
                    case 1:
                        SemanticsRole? role = random.Next(5) switch
                        {
                            0 => SemanticsRole.None,
                            1 => null,
                            2 => SemanticsRole.Button,
                            3 => SemanticsRole.Image,
                            _ => SemanticsRole.Group,
                        };
                        app.Tree.SetAccessibility(node, new AccessibilityInfo { Role = role });
                        break;
                    case 2:
                    case 3:
                        owners[random.Next(owners.Count)].Set(random.Next(3) == 0 ? default : nodes[random.Next(nodes.Count)]);
                        break;
                    case 4:
                        LayoutStyle style = app.Tree.Nodes.GetRef(node).Layout.Style;
                        app.Tree.SetStyle(node, style with { Hidden = !style.Hidden });
                        break;
                    case 5:
                        app.Tree.SetAccessibility(node, new AccessibilityInfo { Excluded = random.Next(2) == 0 });
                        break;
                    case 6:
                        texts[random.Next(texts.Count)].Set(random.Next(2) == 0 ? string.Empty : $"text {step}");
                        break;
                    default:
                        rows.Set([.. Enumerable.Range(random.Next(4), random.Next(4)).OrderBy(_ => random.Next())]);
                        break;
                }
            }

            _ = app.PumpAndSettle();
            AssertEachNodeOnce(tree);
            mirror.AssertIsTheTree();
        }

        Element Owned(Element element)
        {
            Signal<Element> owner = Signal.Create<Element>(default);
            owners.Add(owner);
            nodes.Add(element);
            return element.AccessibleOwner(owner);
        }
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

    // The tree as the Platform has it: for each node, the children it had when the Platform was last told of the node.
    private sealed class Mirror : IAccessibilityBridge
    {
        private readonly AccessibilityTree _tree;
        private readonly Dictionary<AccessibilityNodeId, AccessibilityNodeId[]> _children = [];

        public Mirror(AccessibilityTree tree)
        {
            _tree = tree;
            Take(tree.Root!);
        }

        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes)
        {
            foreach (AccessibilityChange change in changes)
            {
                _ = _children.Remove(change.Id);
            }

            foreach (AccessibilityChange change in changes)
            {
                if (_tree.Find(change.Id) is { } node)
                {
                    _children[change.Id] = IdsOf(node);
                }
            }
        }

        public void AssertIsTheTree()
        {
            int met = 0;
            Check(_tree.Root!);
            Assert.Equal(met, _children.Count);

            void Check(AccessibilityNode node)
            {
                met++;
                Assert.True(_children.TryGetValue(node.Id, out AccessibilityNodeId[]? told), $"{node.Name} was not told.");
                Assert.Equal(IdsOf(node), told);
                foreach (AccessibilityNode child in node.Children)
                {
                    Check(child);
                }
            }
        }

        private static AccessibilityNodeId[] IdsOf(AccessibilityNode node) => [.. node.Children.Select(child => child.Id)];

        private void Take(AccessibilityNode node)
        {
            _children[node.Id] = IdsOf(node);
            foreach (AccessibilityNode child in node.Children)
            {
                Take(child);
            }
        }
    }
}
