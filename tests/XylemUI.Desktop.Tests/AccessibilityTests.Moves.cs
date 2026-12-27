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
    /// A row of a list that nests its rows goes under the owner it names, with the rows of the items below its own, and comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "owner" and a virtualized list of the role Tree with 10 rows of the role TreeItem, item 0 the parent of
    ///   items 1 and 5; row 1 has a signal of its owner, empty; the tree made.
    ///
    /// Steps:
    /// - Set the signal to the group; settle; set it to default; settle. After each, walk the tree, read the names below the owner and
    ///   row 1's parent, and compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - Each time, every node is met once, under its parent and with an id the tree finds, row 1's the one it began with; the trees
    ///   the same. Row 1 under the group, with the items below it; then under row 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_OfARowOfAListThatNests_TakesTheItemsBelowItToo()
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
                            return index == 1 ? row.AccessibleOwner(owner) : row;
                        },
                        new VirtualListState(),
                        new VirtualOptions { AccessibleParent = ParentOfTen }
                    )
            );
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        NodeHandle row = app.Find("row1").Node;
        AccessibilityNodeId id = tree.Find(row)!.Id;
        string below = Below(row);
        var parents = new List<string?>();
        foreach (Element next in new[] { group, default })
        {
            owner.Set(next);
            _ = app.PumpAndSettle();

            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
            Assert.Equal((id, below), (tree.Find(row)!.Id, Below(row)));
            parents.Add(tree.Find(row)!.Parent!.Name);
        }

        Assert.Equal("n2 n3 n4", below);
        Assert.Equal(["owner", "n0"], parents);

        string Below(NodeHandle node) => string.Join(' ', tree.Find(node)!.Outline.Select(item => item.Name));
    }

    /// <summary>
    /// The items below a row that an owner holds leave the tree with their rows when the row leaves in the same update.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "owner" and a virtualized list of the role Tree with three rows, each the parent of the next; row 0 owned
    ///   by the group. The tree made, and a bridge that keeps what the Platform was last told of each node.
    ///
    /// Steps:
    /// - Take the items 0 and 2 away, so that item 1 is the list's only one; settle; walk the tree, and compare it with what the bridge
    ///   keeps and with a tree made from scratch.
    ///
    /// Expected:
    /// - Row 1 under the list, and no node of row 0 or row 2: the Platform was told that they left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NestedRowOwned_Freed_TakesTheItemsBelowItsOwnOutToo()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([0, 1, 2]);
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element group = Named("owner", SemanticsRole.Group);
            list = Box()
                .Width(200)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree, Name = "list" })
                .VirtualFor(
                    items,
                    static i => i,
                    item =>
                    {
                        int key = item.Get();
                        Element row = Named($"n{key}", SemanticsRole.TreeItem);
                        return key == 0 ? row.AccessibleOwner(Signal.Create(group)) : row;
                    },
                    new VirtualListState(),
                    new VirtualOptions { AccessibleParent = static i => i - 1 }
                );
            return Column(group, list);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var mirror = new Mirror(tree);
        tree.Bridge = mirror;

        items.Set([1]);
        _ = app.PumpAndSettle();

        AssertEachNodeOnce(tree);
        mirror.AssertIsTheTree();
        AssertSameAsATreeMadeFromScratch(app);
        Assert.Equal(["n1"], tree.Find(list.Node)!.Outline.Select(item => item.Name));
    }

    /// <summary>
    /// A row of a list that nests its rows whose owner is the row of an item below its own stays where the list puts it: no chain of
    /// nodes leads back to itself.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A virtualized list of the role Tree with 10 rows of the role TreeItem, item 0 the parent of item 1, and item 1 the parent of
    ///   item 2; rows 0 and 2 each with a signal of its owner, empty; the tree made.
    ///
    /// Steps:
    /// - Set row 0's owner to row 2; settle. Set row 0's owner to row 1 and row 2's to row 0; settle. Set both to default; settle. After
    ///   each, walk the tree, read the parents of rows 0 and 2, and compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - Each time, every node is met once; the trees the same. Row 0 is under the list; row 2 under row 1, under row 0, and under
    ///   row 1 again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_OfANestedRow_BelowTheRow_IsNotTaken()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10)]);
        Signal<Element>[] owners = [Signal.Create<Element>(default), default!, Signal.Create<Element>(default)];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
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
                        return index is 0 or 2 ? row.AccessibleOwner(owners[index]) : row;
                    },
                    new VirtualListState(),
                    new VirtualOptions { AccessibleParent = ParentOfTen }
                )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        Element[] rows = [app.Find("row0"), app.Find("row1"), app.Find("row2")];
        var parents = new List<(string?, string?)>();
        foreach ((Element ofFirst, Element ofThird) in new[] { (rows[2], default(Element)), (rows[1], rows[0]), (default, default) })
        {
            owners[0].Set(ofFirst);
            owners[2].Set(ofThird);
            _ = app.PumpAndSettle();
            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
            parents.Add((tree.Find(rows[0].Node)!.Parent!.Name, tree.Find(rows[2].Node)!.Parent!.Name));
        }

        Assert.Equal([("list", "n1"), ("list", "n0"), ("list", "n1")], parents);
    }

    /// <summary>
    /// After random changes of the owners of the rows of a list that nests them, its scroll position, its items, and the roles of the
    /// owners and the list, several before each update, each node is in the tree once, what the Platform was handed is that tree, and
    /// the tree is the one made from scratch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the groups "a" and "b", b holding a group "c", and a virtualized list of the role Tree, 100 high, of 30 rows 20 high,
    ///   where item i is under item (i - 1) / 3; each of the first 12 rows has a signal of its owner, empty. The items with no row have
    ///   their information from the list. The tree made, and a bridge that keeps the children each node had when the Platform was last
    ///   told of it. The seed of the random choices is the case's.
    ///
    /// Steps:
    /// - 150 times: make 1 to 3 changes: an owner (a, b, c, a row that is made, or none), the scroll position, the items (some of the
    ///   30, in order), a group hidden or shown, a group's role (Group or None), or the list's (Tree or Image); settle; walk the tree;
    ///   compare it with what the bridge keeps and with a tree made from scratch.
    ///
    /// Expected:
    /// - Each time, every node is met once with an id the tree finds, the bridge's nodes and their children are the tree's, and the
    ///   trees are the same.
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
    public async Task RandomOwnersOfNestedRows_LeaveTheTreeAsOneMadeFromScratch(int seed)
    {
        var random = new Random(seed);
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 30)]);
        Signal<Element>[] owners = [.. Enumerable.Range(0, 12).Select(_ => Signal.Create<Element>(default))];
        var made = new Dictionary<int, Element>();
        var state = new VirtualListState();
        Element[] groups = [];
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element c = Named("c", SemanticsRole.Group);
            groups = [Named("a", SemanticsRole.Group), Box(c).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "b" }), c];
            list = Box()
                .Width(200)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree, Name = "list" })
                .VirtualFor(
                    items,
                    static i => i,
                    item =>
                    {
                        int key = item.Get();
                        Element row = Box().Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.TreeItem, Name = $"n{key}" });
                        made[key] = row;
                        return key < owners.Length ? row.AccessibleOwner(owners[key]) : row;
                    },
                    state,
                    new VirtualOptions
                    {
                        AccessibleParent = static i => i == 0 ? -1 : (i - 1) / 3,
                        AccessibleItem = static i => new AccessibilityInfo { Role = SemanticsRole.TreeItem, Name = $"item {i}" },
                    }
                );
            return Column(groups[0], groups[1], list);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var mirror = new Mirror(tree);
        tree.Bridge = mirror;
        for (int step = 0; step < 150; step++)
        {
            int changes = random.Next(1, 4);
            for (int c = 0; c < changes; c++)
            {
                NodeHandle group = groups[random.Next(groups.Length)].Node;
                switch (random.Next(9))
                {
                    case 0:
                    case 1:
                    case 2:
                        owners[random.Next(owners.Length)]
                            .Set(
                                random.Next(6) switch
                                {
                                    0 => default,
                                    1 or 2 when made.TryGetValue(random.Next(30), out Element row) && app.Tree.Nodes.IsAlive(row.Node) => row,
                                    _ => groups[random.Next(groups.Length)],
                                }
                            );
                        break;
                    case 3:
                    case 4:
                        state.Scroll.ScrollTo(new Vector2(0, random.Next(4) * 40));
                        break;
                    case 5:
                        items.Set([.. Enumerable.Range(0, 30).Where(_ => random.Next(5) > 0)]);
                        break;
                    case 6:
                        LayoutStyle style = app.Tree.Nodes.GetRef(group).Layout.Style;
                        app.Tree.SetStyle(group, style with { Hidden = !style.Hidden });
                        break;
                    case 7:
                        app.Tree.SetAccessibility(
                            group,
                            new AccessibilityInfo { Role = random.Next(3) == 0 ? SemanticsRole.None : SemanticsRole.Group }
                        );
                        break;
                    default:
                        app.Tree.SetAccessibility(
                            list.Node,
                            new AccessibilityInfo { Role = random.Next(3) == 0 ? SemanticsRole.Image : SemanticsRole.Tree }
                        );
                        break;
                }
            }

            _ = app.PumpAndSettle();
            AssertEachNodeOnce(tree);
            mirror.AssertIsTheTree();
            AssertSameAsATreeMadeFromScratch(app);
        }
    }

    /// <summary>
    /// A list that nests its rows inside a row of another such list has its rows under its own node, and the outer list its rows too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A virtualized list of the role Tree with the items 0 to 2 of a signal, item 0 the parent of the others; each row a TreeItem 40
    ///   high that holds a virtualized list of the role Tree with two rows, the first the parent of the second.
    ///
    /// Steps:
    /// - Make the tree; read each row's parent. Set the items to 0 to 3; settle; read them again. Walk the tree and compare it with one
    ///   made from scratch each time.
    ///
    /// Expected:
    /// - The outer rows 1 to 3 are under row 0; each inner list is under its row, its first row under it, and its second under the first.
    ///   Before the fix, making a row's own list emptied the rows the outer list was going through, which threw.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListThatNests_InARowOfAListThatNests_PlacesTheRowsOfBoth()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([0, 1, 2]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Tree("outer", 200, items, index =>
                Item($"n{index}", 40, Tree($"inner{index}", 40, Signal.Create<IReadOnlyList<int>>([0, 1]), inner => Item($"n{index}.{inner}", 20)))
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AssertPlaces(3);

        items.Set([0, 1, 2, 3]);
        _ = app.PumpAndSettle();
        AssertPlaces(4);

        void AssertPlaces(int count)
        {
            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
            for (int i = 0; i < count; i++)
            {
                Assert.Equal(
                    (i == 0 ? "outer" : "n0", $"n{i}", $"inner{i}", $"n{i}.0"),
                    (Above($"n{i}"), Above($"inner{i}"), Above($"n{i}.0"), Above($"n{i}.1"))
                );
            }
        }

        string? Above(string id) => tree.Find(app.Find(id).Node)!.Parent!.Name;

        static Element Tree(string name, float height, Signal<IReadOnlyList<int>> items, Func<int, Element> row) =>
            Box()
                .Width(200)
                .Height(height)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .TestId(name)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree, Name = name })
                .VirtualFor(
                    items,
                    static i => i,
                    item => row(item.Get()),
                    new VirtualListState(),
                    new VirtualOptions { AccessibleParent = static i => i == 0 ? -1 : 0 }
                );

        static Element Item(string name, float height, Element? child = null) =>
            (child is { } held ? Box(held) : Box())
                .Height(height)
                .TestId(name)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.TreeItem, Name = name });
    }

    /// <summary>
    /// A row of a list that nests its rows whose own box is another such list holds the items of its own list, then the items below it
    /// in the list it is a row of.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "owner" and a virtualized list of the role Tree with the items 0 to 2 of a signal, item 0 the parent of the
    ///   others; each row a TreeItem 40 high whose box is a virtualized list of three rows 20 high, the first two at the top and the
    ///   third under the second; row 1 has a signal of its owner, empty. The tree made, and a bridge that keeps what the Platform was
    ///   last told of each node.
    ///
    /// Steps:
    /// - Read what row 0 and its own row 1 hold, and the boxes in the window; read the boxes again after the first scroll. Then,
    ///   settling after each: scroll row 0's list by 20; add item 3; give row 1 the group as its owner, and take it back; take row 0's
    ///   own rows but the first away, and put them back; set the outer list's role to Image and back; take the items 0 and 2 away.
    ///   After each, walk the tree, and compare it with what the bridge keeps and with a tree made from scratch.
    ///
    /// Expected:
    /// - Row 0 holds "n0.0 n0.1 n1 n2" and its row 1 "n0.2". In the window, rows 1 and 2 are 40 and 80 below the outer list's top
    ///   before and after the scroll, which moves "n0.1" from 20 below that top to it. With item 3, "n3" comes after them, and with
    ///   row 1 at the group, no "n1". With one own row, "n0.0 n1 n2 n3". Item 1, left with item 3, is under the list. Each time, every
    ///   node is met once and the trees are the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListThatNests_AsTheBoxOfANestedRow_ComesBeforeTheItemsBelowTheRow()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([0, 1, 2]);
        Signal<IReadOnlyList<int>>[] inner = [.. Enumerable.Range(0, 4).Select(_ => Signal.Create<IReadOnlyList<int>>([0, 1, 2]))];
        VirtualListState[] states = [.. Enumerable.Range(0, 4).Select(_ => new VirtualListState())];
        Signal<Element> ownerOfOne = Signal.Create<Element>(default);
        Element group = default;
        Element outer = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            group = Named("owner", SemanticsRole.Group);
            outer = List(
                "outer",
                SemanticsRole.Tree,
                200,
                items,
                new VirtualListState(),
                static i => i == 0 ? -1 : 0,
                index =>
                {
                    Element row = List(
                        $"n{index}",
                        SemanticsRole.TreeItem,
                        40,
                        inner[index],
                        states[index],
                        static i => i == 2 ? 1 : -1,
                        item => Named($"n{index}.{item}", SemanticsRole.TreeItem).TestId($"n{index}.{item}")
                    );
                    return index == 1 ? row.AccessibleOwner(ownerOfOne) : row;
                }
            );
            return Column(group, outer);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var mirror = new Mirror(tree);
        tree.Bridge = mirror;

        Assert.Equal(("n0.0 n0.1 n1 n2", "n0.2"), (Below("n0"), Below("n0.1")));
        AssertTree();

        // The box of row 1 in the window, 40 below the outer list's top, which does not move with row 0's own rows.
        float top = InWindow("outer").Y;
        Assert.Equal((top + 40, top + 80, top + 20), (InWindow("n1").Y, InWindow("n2").Y, InWindow("n0.1").Y));

        states[0].Scroll.ScrollTo(new Vector2(0, 20));
        Settle();
        Assert.Equal("n1 n2", string.Join(' ', Below("n0").Split(' ').TakeLast(2)));
        Assert.Equal((top + 40, top + 80, top), (InWindow("n1").Y, InWindow("n2").Y, InWindow("n0.1").Y));

        states[0].Scroll.ScrollTo(Vector2.Zero);
        items.Set([0, 1, 2, 3]);
        Settle();
        Assert.Equal("n0.0 n0.1 n1 n2 n3", Below("n0"));

        ownerOfOne.Set(group);
        Settle();
        Assert.Equal(("n0.0 n0.1 n2 n3", "n1.0 n1.1", "n1"), (Below("n0"), Below("n1"), Text(tree.Find(group.Node)!)));

        ownerOfOne.Set(default);
        Settle();
        Assert.Equal("n0.0 n0.1 n1 n2 n3", Below("n0"));

        inner[0].Set([0]);
        Settle();
        Assert.Equal("n0.0 n1 n2 n3", Below("n0"));

        inner[0].Set([0, 1, 2]);
        Settle();
        Assert.Equal("n0.0 n0.1 n1 n2 n3", Below("n0"));

        app.Tree.SetAccessibility(outer.Node, new AccessibilityInfo { Role = SemanticsRole.Image, Name = "outer" });
        Settle();
        Assert.Equal(0, tree.Find(outer.Node)!.OutlineCount);

        app.Tree.SetAccessibility(outer.Node, new AccessibilityInfo { Role = SemanticsRole.Tree, Name = "outer" });
        Settle();
        Assert.Equal("n0.0 n0.1 n1 n2 n3", Below("n0"));

        items.Set([1, 3]);
        Settle();
        Assert.Equal(("n1", "n1.0 n1.1 n3"), (Below("outer"), Below("n1")));

        void Settle()
        {
            _ = app.PumpAndSettle();
            AssertTree();
        }

        void AssertTree()
        {
            AssertEachNodeOnce(tree);
            mirror.AssertIsTheTree();
            AssertSameAsATreeMadeFromScratch(app);
        }

        Rect InWindow(string id) => app.AccessibilityOf(app.Find(id)).Bounds;

        string Below(string id) => string.Join(' ', tree.Find(app.Find(id).Node)!.Outline.Select(item => item.Name));

        static Element List(
            string name,
            SemanticsRole role,
            float height,
            Signal<IReadOnlyList<int>> items,
            VirtualListState state,
            Func<int, int> parentOf,
            Func<int, Element> row
        ) =>
            Box()
                .Width(200)
                .Height(height)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .TestId(name)
                .Accessible(new AccessibilityInfo { Role = role, Name = name })
                .VirtualFor(items, static i => i, item => row(item.Get()), state, new VirtualOptions { AccessibleParent = parentOf });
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
            kept.Add((node.Parent == tree.MainWindow.Root ? "window" : node.Parent!.Name, node.Id == id));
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
    /// A node an owner holds that loses its role gives its own children to the owner's node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group "owner"; a group "x" that holds the button "low", owned by the group; the tree made.
    ///
    /// Steps:
    /// - Set x's role to None; settle; read the owner's children. Set it to Group again; settle; read them. Compare the tree with one
    ///   made from scratch each time.
    ///
    /// Expected:
    /// - "low", then "x"; the trees the same. Before the fix, x's node stayed with the role None: its part was taken again from the
    ///   node above it in the UI tree, not from its owner.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RoleTakenAway_FromANodeOwned_GivesItsChildrenToTheOwner()
    {
        Element owner = default;
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Named("owner", SemanticsRole.Group);
            x = Box(Named("low", SemanticsRole.Button)).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "x" });
            return Column(owner, x.AccessibleOwner(Signal.Create(owner)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        app.Tree.SetAccessibility(x.Node, new AccessibilityInfo { Role = SemanticsRole.None });
        _ = app.PumpAndSettle();
        string without = Text(tree.Find(owner.Node)!);
        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);
        app.Tree.SetAccessibility(x.Node, new AccessibilityInfo { Role = SemanticsRole.Group, Name = "x" });
        _ = app.PumpAndSettle();
        string with = Text(tree.Find(owner.Node)!);
        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal(("low", "x"), (without, with));
    }

    /// <summary>
    /// A node an owner holds, moved in the window by a node above it, has its box again in the owner's coordinates.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "owner" and a group 200 high; the second holds a box 20 high, and below it a box that holds the button
    ///   "x", owned by the first group; the tree made.
    ///
    /// Steps:
    /// - Set the box's height to 50; settle; read x's box, and compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - x's top is 30 lower than before; the trees the same. Before the fix, only the second group's children were placed again, and x,
    ///   which is not one of them, kept its old box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NodeOwned_MovedByANodeAbove_HasItsBoxAgain()
    {
        Element owner = default;
        Element box = default;
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Named("owner", SemanticsRole.Group);
            box = Box().Width(20).Height(20);
            x = Named("x", SemanticsRole.Button);
            var group = new AccessibilityInfo { Role = SemanticsRole.Group, Name = "group" };
            return Column(owner, Column(box, Box(x.AccessibleOwner(Signal.Create(owner)))).Height(200).Accessible(group));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        double before = tree.Find(x.Node)!.Bounds.Y;

        _ = box.Height(50);
        _ = app.PumpAndSettle();

        AssertSameAsATreeMadeFromScratch(app);
        Assert.Equal(before + 30, tree.Find(x.Node)!.Bounds.Y);
    }

    /// <summary>
    /// The nodes an owner holds are in the order of the UI tree, whatever the order they took the owner in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "owner" and the buttons "x" and "y", each with a signal of its owner that holds the group; the tree made.
    ///
    /// Steps:
    /// - Set x's signal to none; settle; set it to the group again; settle. Read the owner's children, and compare the tree with one
    ///   made from scratch.
    ///
    /// Expected:
    /// - "x y"; the trees the same. Before the fix, "y x": the order was the one the nodes took the owner in.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NodesOwned_AreInTheOrderOfTheUiTree()
    {
        Signal<Element> ownerOfX = Signal.Create<Element>(default);
        Element owner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Named("owner", SemanticsRole.Group);
            ownerOfX.Set(owner);
            return Column(
                owner,
                Named("x", SemanticsRole.Button).AccessibleOwner(ownerOfX),
                Named("y", SemanticsRole.Button).AccessibleOwner(Signal.Create(owner))
            );
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        ownerOfX.Set(default);
        _ = app.PumpAndSettle();
        ownerOfX.Set(owner);
        _ = app.PumpAndSettle();

        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);
        Assert.Equal("x y", Text(tree.Find(owner.Node)!));
    }

    /// <summary>
    /// A node an owner holds that is freed leaves the owner's node, though nothing else of the owner changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group "owner"; beside it the rows of a signal's list, 0 and 1, each a button owned by the group; the tree made.
    ///
    /// Steps:
    /// - Set the list to row 1 alone; settle. Walk the tree, and compare it with one made from scratch.
    ///
    /// Expected:
    /// - "row 1" is under the owner alone; every node met once; the trees the same. Before the fix, row 0's node stayed under the owner:
    ///   the change marked the node above the row in the UI tree, not the owner.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NodeOwned_Freed_LeavesTheOwner()
    {
        Signal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([0, 1]);
        Element owner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Named("owner", SemanticsRole.Group);
            Signal<Element> ownerOfRows = Signal.Create(owner);
            return Column(owner, Column().For(rows, static i => i, i => Named($"row {i.Get()}", SemanticsRole.Button).AccessibleOwner(ownerOfRows)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        rows.Set([1]);
        _ = app.PumpAndSettle();

        AssertEachNodeOnce(tree);
        AssertSameAsATreeMadeFromScratch(app);
        Assert.Equal("row 1", Text(tree.Find(owner.Node)!));
    }

    /// <summary>
    /// A node keeps its id when its owner leaves the tree, and when the owner comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group "owner" and a button "x" owned by the group; the tree made.
    ///
    /// Steps:
    /// - Hide the owner; settle; read x's id and its parent. Show it; settle; read them. Compare the tree with one made from scratch
    ///   each time.
    ///
    /// Expected:
    /// - The id x began with, both times; x under the window, then under the owner; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerTakenAwayAndBack_KeepsTheIdOfTheNodeOwned()
    {
        Element owner = default;
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Named("owner", SemanticsRole.Group);
            x = Named("x", SemanticsRole.Button);
            return Column(owner, x.AccessibleOwner(Signal.Create(owner)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNodeId id = tree.Find(x.Node)!.Id;

        foreach (bool hidden in new[] { true, false })
        {
            LayoutStyle style = app.Tree.Nodes.GetRef(owner.Node).Layout.Style;
            app.Tree.SetStyle(owner.Node, style with { Hidden = hidden });
            _ = app.PumpAndSettle();

            AssertEachNodeOnce(tree);
            AssertSameAsATreeMadeFromScratch(app);
            Assert.Equal((id, hidden ? tree.MainWindow.Root : tree.Find(owner.Node)), (tree.Find(x.Node)!.Id, tree.Find(x.Node)!.Parent));
        }
    }

    /// <summary>
    /// A change away from the nodes owned and their owners does not read which owner takes each: the number of nodes owned adds no work
    /// to it. A change above one of them does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group "owner", ten buttons it owns in a box, and a text of a fixed size after them; the tree made.
    ///
    /// Steps:
    /// - Change the text, and settle, twice; count the updates that read the owners. Hide the box; settle; count again. Compare the
    ///   tree with one made from scratch each time.
    ///
    /// Expected:
    /// - None for the second change of the text (the first follows the making of the tree, which has the owners read again); one more
    ///   for the box. The trees are the same. Before the fix, each update read them all.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ChangeAwayFromTheNodesOwned_DoesNotReadTheirOwners()
    {
        Signal<string> text = Signal.Create("a");
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element owner = Named("owner", SemanticsRole.Group);
            Signal<Element> ownerOfAll = Signal.Create(owner);
            box = Column([.. Enumerable.Range(0, 10).Select(i => Named($"x{i}", SemanticsRole.Button).AccessibleOwner(ownerOfAll))]);
            return Column(owner, box, Box(Elements.Text(() => text.Get()).Width(50).Height(20)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        // The first change finds the nodes around those owned.
        Set("b");

        int before = tree.OwnersRead;
        Set("c");
        Assert.Equal(before, tree.OwnersRead);

        LayoutStyle style = app.Tree.Nodes.GetRef(box.Node).Layout.Style;
        app.Tree.SetStyle(box.Node, style with { Hidden = true });
        _ = app.PumpAndSettle();
        Assert.Equal(before + 1, tree.OwnersRead);
        AssertSameAsATreeMadeFromScratch(app);

        void Set(string value)
        {
            text.Set(value);
            _ = app.PumpAndSettle();
            AssertSameAsATreeMadeFromScratch(app);
        }
    }

    /// <summary>
    /// An owner put into the tree after the nodes it owns named it takes them, though only its new parent is marked.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "x" owned by a group "owner" in a box that is a row of a signal's list, empty at first; a text after them; the tree
    ///   made, and the text changed twice, so that the nodes around x are known.
    ///
    /// Steps:
    /// - Put the row in; settle. Take it out; settle. Compare the tree with one made from scratch each time.
    ///
    /// Expected:
    /// - x under the owner, then under the window; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerPutInAfterItsNode_TakesTheNode()
    {
        Signal<IReadOnlyList<int>> rows = Signal.Create<IReadOnlyList<int>>([]);
        Signal<Element> ownerOfX = Signal.Create<Element>(default);
        Signal<string> text = Signal.Create("a");
        Element x = default;
        Element owner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            x = Named("x", SemanticsRole.Button).AccessibleOwner(ownerOfX);
            Element list = Column()
                .For(
                    rows,
                    static i => i,
                    _ =>
                    {
                        owner = Named("owner", SemanticsRole.Group);
                        ownerOfX.Set(owner);
                        return Box(owner);
                    }
                );
            return Column(x, list, Box(Elements.Text(() => text.Get()).Width(50).Height(20)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        foreach (string value in new[] { "b", "c" })
        {
            text.Set(value);
            _ = app.PumpAndSettle();
        }

        rows.Set([0]);
        _ = app.PumpAndSettle();
        AssertSameAsATreeMadeFromScratch(app);
        Assert.Same(tree.Find(owner.Node), tree.Find(x.Node)!.Parent);

        rows.Set([]);
        _ = app.PumpAndSettle();
        AssertSameAsATreeMadeFromScratch(app);
        Assert.Same(tree.MainWindow.Root, tree.Find(x.Node)!.Parent);
    }

    /// <summary>
    /// A box that holds an owner takes the nodes owned back when it is put under another parent, and a move of that parent alone, which
    /// marks nothing else, gives the nodes owned their boxes again: the nodes around the owner are those it has now, not those it had.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box "a" and a group "b"; in a, a group "box" that holds a group "owner", so that b's own node does not hold the owner's; a
    ///   button "x" the owner owns; a text after them; the tree made.
    ///
    /// Steps:
    /// - Take the box out of a; settle; change the text; settle. Put the box into b; settle; read x's parent. Move b by a
    ///   transform; settle; read x's box. Leave b out (AccessibilityInfo.Excluded); settle; read x's parent. Compare the tree with one made
    ///   from scratch each time.
    ///
    /// Expected:
    /// - x under the owner, its box 30 to the left of where it was in the owner's coordinates, then under the window; the trees the
    ///   same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerPutUnderAnotherParent_TakesTheNodeAndFollowsThatParent()
    {
        Signal<string> text = Signal.Create("one");
        Element a = default;
        Element b = default;
        Element box = default;
        Element owner = default;
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Named("owner", SemanticsRole.Group);
            box = Column(owner).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "box" });
            a = Box(box);
            b = Named("b", SemanticsRole.Group);
            x = Named("x", SemanticsRole.Button).AccessibleOwner(Signal.Create(owner));
            return Column(a, b, x, Box(Elements.Text(() => text.Get()).Width(50).Height(20)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        app.Tree.DetachChildren(a.Node);
        Settle();
        text.Set("two");
        Settle();

        app.Tree.AppendChild(b.Node, box.Node);
        Settle();
        Assert.Same(tree.Find(owner.Node), tree.Find(x.Node)!.Parent);

        Rect before = tree.Find(x.Node)!.Bounds;
        app.Tree.SetTransform(b.Node, Matrix3x2.CreateTranslation(30, 0));
        Settle();
        Assert.Equal(before with { X = before.X - 30 }, tree.Find(x.Node)!.Bounds);

        app.Tree.SetAccessibility(b.Node, new AccessibilityInfo { Excluded = true });
        Settle();
        Assert.Same(tree.MainWindow.Root, tree.Find(x.Node)!.Parent);

        void Settle()
        {
            _ = app.PumpAndSettle();
            AssertSameAsATreeMadeFromScratch(app);
        }
    }

    /// <summary>
    /// An owner that becomes a combo box the user types in, whose node holds no others, lets the node it owns go in the same update, and
    /// takes it again when it is one no more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A combo box "owner" that a part makes, and a button "x" it owns; the tree made.
    ///
    /// Steps:
    /// - Give the part's information the state Editable; settle; read x's parent. Take the state away; settle; read it again. Compare the
    ///   tree with one made from scratch each time.
    ///
    /// Expected:
    /// - x under the window, then under the owner; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnerThatBecomesEditable_LetsTheNodeGoAtOnce()
    {
        Element owner = default;
        Element x = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Box().Width(50).Height(20);
            Make(AccessibilityStates.None);
            x = Named("x", SemanticsRole.Button);
            return Column(owner, x.AccessibleOwner(Signal.Create(owner)));
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        foreach (AccessibilityStates states in new[] { AccessibilityStates.Editable, AccessibilityStates.None })
        {
            Make(states);
            _ = app.PumpAndSettle();

            AssertSameAsATreeMadeFromScratch(app);
            Assert.Same(states == AccessibilityStates.None ? tree.Find(owner.Node) : tree.MainWindow.Root, tree.Find(x.Node)!.Parent);
        }

        void Make(AccessibilityStates states) =>
            owner.Tree!.SetPartAccessibility(
                owner.Node,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.ComboBox,
                    Name = "owner",
                    PartStates = states,
                }
            );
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
    /// update, each node is in the tree once, what the Platform was handed is that tree, and the tree is the one made from scratch.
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
    ///   none), hidden or shown, left out or taken in, a text, or other rows; or, one time in three, none of these; and always the text
    ///   of a box that no owner is near; settle; walk the tree, and compare it with what the bridge keeps and with a tree made from
    ///   scratch.
    ///
    /// Expected:
    /// - Each time, every node is met once with an id the tree finds, and the bridge's nodes and their children are the tree's:
    ///   AccessKit ends the process on a tree that breaks either. The trees are the same.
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
        Signal<string> free = Signal.Create("free");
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
            return Column([.. outer, list, Box(Elements.Text(() => free.Get()).Width(50).Height(20))]);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var mirror = new Mirror(tree);
        tree.Bridge = mirror;
        for (int step = 0; step < 150; step++)
        {
            // Some steps change only a text no owner reaches, so that the next ones start from owners not read again.
            bool away = random.Next(3) == 0;
            free.Set($"free {step}");
            int changes = away ? 0 : random.Next(1, 5);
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
            AssertSameAsATreeMadeFromScratch(app);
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
        Walk(tree.MainWindow.Root!);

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
            Take(tree.MainWindow.Root!);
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
            Check(_tree.MainWindow.Root!);
            Assert.Equal(met, _children.Count);

            void Check(AccessibilityNode node)
            {
                met++;
                Assert.True(_children.TryGetValue(node.Id, out AccessibilityNodeId[]? told), $"{node.Name} was not told.");
                Assert.Equal(IdsOf(node), told);
                foreach (AccessibilityNode child in ChildrenOf(node))
                {
                    Check(child);
                }
            }
        }

        private static AccessibilityNodeId[] IdsOf(AccessibilityNode node) => [.. ChildrenOf(node).Select(child => child.Id)];

        private static IEnumerable<AccessibilityNode> ChildrenOf(AccessibilityNode node) =>
            node.OutlineCount > 0 ? node.Children.Concat(node.Outline) : node.Children;

        private void Take(AccessibilityNode node)
        {
            _children[node.Id] = IdsOf(node);
            foreach (AccessibilityNode child in ChildrenOf(node))
            {
                Take(child);
            }
        }
    }
}
