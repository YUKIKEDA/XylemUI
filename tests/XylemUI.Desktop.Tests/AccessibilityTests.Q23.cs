using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// Row Q23 (Issue #1236, design §4.4.1, "How it changes"): a node mark takes again only the part of the owner's children that the
// marked node's subtree gives; the owner's other children are not walked, and a part that changed is replaced in its place.
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// A change of a text below a window whose rows have no role makes again the text's node alone whole, not the window's, and
    /// leaves the tree as one made from scratch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 columns with no role, each holding a text "label N" and a text that reads a signal; the first signal "Short",
    ///   the others "x"; the tree made.
    ///
    /// Steps:
    /// - Record what the tree hands the Platform. Set the first signal to ""; settle; read the nodes the update made again whole and
    ///   compare the tree with one made from scratch. Set it to "Short" again; settle; read and compare again.
    ///
    /// Expected:
    /// - One node made whole each time, the changed text's own; the trees the same; the window's node never handed on as changed.
    ///   Before the fix, the window's node was made whole too, which walks the 100 rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextChange_BelowRowsWithNoRole_MakesNoNodeWholeButTheText()
    {
        var shown = new Signal<string>[100];
        Element first = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var rows = new Element[shown.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                Signal<string> value = shown[i] = Signal.Create(i == 0 ? "Short" : "x");
                Element message = Elements.Text(() => value.Get());
                first = i == 0 ? message : first;
                rows[i] = Column(Elements.Text($"label {i}"), message);
            }

            return Column(rows);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var bridge = new Recorder();
        tree.Bridge = bridge;
        AccessibilityNodeId window = tree.MainWindow.Root!.Id;

        shown[0].Set(string.Empty);
        _ = app.PumpAndSettle();
        int emptied = tree.LastMadeWhole;
        string? emptiedName = tree.Find(first.Node)?.Name;
        AssertSameAsATreeMadeFromScratch(app);
        shown[0].Set("Short");
        _ = app.PumpAndSettle();
        int filled = tree.LastMadeWhole;
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal((1, (string?)null, 1, "Short"), (emptied, emptiedName, filled, tree.Find(first.Node)?.Name));
        Assert.DoesNotContain(bridge.Changes, change => change.Id == window);
    }

    /// <summary>
    /// After random changes below boxes with no role (hidden and shown, given a role and none, left out and taken in, a text changed,
    /// a width changed), several before each update, the tree kept by the updates is the tree made from scratch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 4 boxes with no role, each (columns) holding a text, a box with no role holding two texts, and a button; the tree made.
    ///   The seed of the random choices is the case's.
    ///
    /// Steps:
    /// - 80 times: make 1 to 3 changes, each on a random box or text: hide or show a box, give a box the role Group or no role, leave
    ///   a box out of the tree or take it in, write "", "a", or "bb" to a text, or give a box another width; settle; compare the tree
    ///   with one made from scratch. Count the updates that took parts again without making the window whole.
    ///
    /// Expected:
    /// - The two trees are the same after each step; some updates take parts and replace them, without making the window whole.
    /// </remarks>
    /// <param name="seed">The seed of the random choices.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task RandomChangesBelowBoxesWithNoRole_LeaveTheTreeAsOneMadeFromScratch(int seed)
    {
        var random = new Random(seed);
        var boxes = new List<Element>();
        var texts = new List<Signal<string>>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            var outer = new Element[4];
            for (int i = 0; i < outer.Length; i++)
            {
                Element inner = Column(TextOf($"inner {i} a"), TextOf($"inner {i} b"));
                boxes.Add(inner);
                Element box = Column(TextOf($"text {i}"), inner, Button($"button {i}", () => { }));
                boxes.Add(box);
                outer[i] = box;
            }

            return Column(outer);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        int partsOnly = 0;
        for (int step = 0; step < 80; step++)
        {
            int changes = random.Next(1, 4);
            for (int c = 0; c < changes; c++)
            {
                Element box = boxes[random.Next(boxes.Count)];
                LayoutStyle style = app.Tree.Nodes.GetRef(box.Node).Layout.Style;
                switch (random.Next(5))
                {
                    case 0:
                        app.Tree.SetStyle(box.Node, style with { Hidden = !style.Hidden });
                        break;
                    case 1:
                        app.Tree.SetAccessibility(box.Node, new AccessibilityInfo { Role = random.Next(2) == 0 ? SemanticsRole.Group : null });
                        break;
                    case 2:
                        app.Tree.SetAccessibility(box.Node, new AccessibilityInfo { Excluded = random.Next(2) == 0 });
                        break;
                    case 3:
                        texts[random.Next(texts.Count)]
                            .Set(
                                random.Next(3) switch
                                {
                                    0 => string.Empty,
                                    1 => "a",
                                    _ => "bb",
                                }
                            );
                        break;
                    default:
                        _ = box.Width(random.Next(2) == 0 ? 120 : 160);
                        break;
                }
            }

            _ = app.PumpAndSettle();
            if (tree.LastRefreshed > tree.LastMadeWhole)
            {
                partsOnly++;
            }

            AssertSameAsATreeMadeFromScratch(app);
        }

        Assert.True(partsOnly > 0);

        Element TextOf(string text)
        {
            Signal<string> value = Signal.Create(text);
            texts.Add(value);
            return Elements.Text(() => value.Get());
        }
    }

    /// <summary>
    /// A part that comes into the tree where it held no node goes between its neighbours, before the first child of the owner after
    /// it, past a hidden box between them; at the end of the owner's children when nothing follows; and a box shown below a window
    /// with a popup open makes the window whole, its children in place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a", a box with no role holding a text "middle" hidden, a box with no role holding a button "skipped"
    ///   hidden, a button "b", and a box with no role holding a text "last" hidden, each hidden box in a box 100 x 30 with no role,
    ///   so that showing it moves no other node; a button "menu" whose popup holds an item "item";
    ///   the tree made.
    ///
    /// Steps:
    /// - Show the middle box; settle; read the window's children and the nodes made whole; compare with a tree made from scratch.
    ///   Show the last box; settle; read and compare. Hide both; open the popup; settle. Show the last box; settle; read and compare.
    ///
    /// Expected:
    /// - "a", "middle", "b", "menu", with no node made whole; then "last" after "menu", with no node made whole; then, with the popup
    ///   open, "last" before the popup's node, the window made whole; the trees the same each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PartThatComesIn_GoesInItsPlace()
    {
        var open = Signal.Create(false);
        Element middle = default;
        Element skipped = default;
        Element last = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Button("a", () => { }),
                Box(middle = Box(Elements.Text("middle"))).Width(100).Height(30),
                Box(skipped = Box(Button("skipped", () => { }))).Width(100).Height(30),
                Button("b", () => { }),
                Button("menu", () => open.Set(true)).Menu(open, () => Column(MenuItem(Elements.Text("item"), () => { }))),
                Box(last = Box(Elements.Text("last"))).Width(100).Height(30)
            )
        );
        SetHidden(middle, true);
        SetHidden(skipped, true);
        SetHidden(last, true);
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        SetHidden(middle, false);
        _ = app.PumpAndSettle();
        (string, int) shownMiddle = (Names(), tree.LastMadeWhole);
        AssertSameAsATreeMadeFromScratch(app);
        SetHidden(last, false);
        _ = app.PumpAndSettle();
        (string, int) shownLast = (Names(), tree.LastMadeWhole);
        AssertSameAsATreeMadeFromScratch(app);
        SetHidden(middle, true);
        SetHidden(last, true);
        open.Set(true);
        _ = app.PumpAndSettle();
        SetHidden(last, false);
        _ = app.PumpAndSettle();
        int withPopup = tree.LastMadeWhole;
        string names = Names();
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal(("a middle b menu", 0), shownMiddle);
        Assert.Equal(("a middle b menu last", 0), shownLast);
        Assert.Equal(1, withPopup);
        Assert.StartsWith("a b menu last ", names, StringComparison.Ordinal);

        void SetHidden(Element box, bool hidden) =>
            app.Tree.SetStyle(box.Node, app.Tree.Nodes.GetRef(box.Node).Layout.Style with { Hidden = hidden });

        string Names() => string.Join(' ', tree.MainWindow.Root!.Children.Select(c => c.Name ?? c.Role.ToString()));
    }

    /// <summary>
    /// A text that changes in a row that a virtualized list keeps alive outside its range gives no node, as in the tree made from
    /// scratch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A virtualized list of 1,000 boxes with no role, 20 high, in a box 100 high that scrolls; each box holds a text "row N"; row
    ///   0's text reads a signal, and a signal keeps row 0 alive; the tree made.
    ///
    /// Steps:
    /// - Scroll the list to 4,000; settle. Set row 0's signal to "changed"; settle; look for the text's node; compare the tree with one
    ///   made from scratch.
    ///
    /// Expected:
    /// - No node for the text; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextChange_InARowKeptOutsideTheRange_GivesNoNode()
    {
        IReadOnlySignal<bool> keep = Signal.Create(true);
        var label = Signal.Create("row 0");
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        var state = new VirtualListState();
        Element first = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    item =>
                    {
                        int index = item.Get();
                        if (index != 0)
                        {
                            return Box(Elements.Text($"row {index}")).Height(20);
                        }

                        first = Elements.Text(() => label.Get());
                        return Box(first).Height(20).KeepAlive(keep);
                    },
                    state
                )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        state.Scroll.ScrollTo(new Vector2(0, 4_000));
        _ = app.PumpAndSettle();

        label.Set("changed");
        _ = app.PumpAndSettle();

        Assert.Null(app.AccessibilityTree().Find(first.Node));
        AssertSameAsATreeMadeFromScratch(app);
    }

    /// <summary>
    /// A text that is shown below a box given a role in the same update comes in under the box's new node, which takes the box's
    /// place: no node is made for it below the window and taken away again, and no node is made whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a", a box with no role, 100 by 30, holding a hidden box with no role that holds a text "inside", and a
    ///   button "b"; the tree made.
    ///
    /// Steps:
    /// - Record what the tree hands the Platform. Give the outer box the role Group, then show the inner box; settle. Read the nodes
    ///   made whole, the window's children, and the changes handed on; compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - No node made whole; the window's children "a", the group, "b"; two nodes added (the group and the text) and none removed;
    ///   the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextShown_BelowABoxGivenARole_ComesInUnderTheBoxsNode()
    {
        Element box = default;
        Element inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Button("a", () => { }), box = Box(inner = Box(Elements.Text("inside"))).Width(100).Height(30), Button("b", () => { }))
        );
        app.Tree.SetStyle(inner.Node, app.Tree.Nodes.GetRef(inner.Node).Layout.Style with { Hidden = true });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var bridge = new Recorder();
        tree.Bridge = bridge;

        app.Tree.SetAccessibility(box.Node, new AccessibilityInfo { Role = SemanticsRole.Group });
        app.Tree.SetStyle(inner.Node, app.Tree.Nodes.GetRef(inner.Node).Layout.Style with { Hidden = false });
        _ = app.PumpAndSettle();
        int whole = tree.LastMadeWhole;
        string names = string.Join(' ', tree.MainWindow.Root!.Children.Select(c => c.Name ?? c.Role.ToString()));
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal(0, whole);
        Assert.Equal("a Group b", names);
        Assert.Equal(2, bridge.Changes.Count(c => c.Kind == AccessibilityChangeKind.Added));
        Assert.DoesNotContain(bridge.Changes, c => c.Kind == AccessibilityChangeKind.Removed);
    }

    /// <summary>
    /// A text that changes below a node whose role holds no children (Image) gives it no child: the node is made whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box of the role Image named "picture", holding a column with no role that holds a text reading a signal "a"; the tree made.
    ///
    /// Steps:
    /// - Set the signal to "bb"; settle. Read the image's children and the nodes made whole; compare the tree with one made from
    ///   scratch.
    ///
    /// Expected:
    /// - No child; one node made whole; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextChange_BelowANodeThatHoldsNoChildren_GivesItNoChild()
    {
        var content = Signal.Create("a");
        Element image = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                image = Box(Column(Elements.Text(() => content.Get())))
                    .Width(50)
                    .Height(20)
                    .Accessible(new AccessibilityInfo { Role = SemanticsRole.Image, Name = "picture" })
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        content.Set("bb");
        _ = app.PumpAndSettle();
        int children = tree.Find(image.Node)!.Children.Count;
        int whole = tree.LastMadeWhole;
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal((0, 1), (children, whole));
    }

    /// <summary>
    /// A row that grows in a virtualized list that nests its rows makes the list's node whole: the rows' nodes stand under the nodes
    /// of their parent items, which the list's function places, not under the list in the order of the UI tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A virtualized list of the role Tree, 200 by 300, that scrolls, of 10 rows 20 high of the role TreeItem named "nN"; item 0 is
    ///   the parent of items 1 and 5, item 1 of items 2 to 4, item 5 of items 6 to 9; the tree made.
    ///
    /// Steps:
    /// - Make row 6 30 high, which moves rows 7 to 9; settle. Read the nodes made whole, the parent and the box of rows 6 and 7's
    ///   nodes; make a tree from scratch and read the same of its rows 6 and 7; compare the two trees.
    ///
    /// Expected:
    /// - Five nodes made whole: rows 6 to 9, each marked with a node of its own, and the list. Rows 6 and 7 stand under row 5's node
    ///   with the boxes of the tree made from scratch; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowThatGrows_InAListThatNestsItsRows_MakesTheListWhole()
    {
        Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 10)]);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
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
                        return Box()
                            .Height(20)
                            .TestId($"row{index}")
                            .Accessible(new AccessibilityInfo { Role = SemanticsRole.TreeItem, Name = $"n{index}" });
                    },
                    new VirtualListState(),
                    new VirtualOptions { AccessibleParent = ParentOfTen }
                )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        NodeHandle row6 = app.Find("row6").Node;
        NodeHandle row7 = app.Find("row7").Node;

        app.Tree.SetStyle(row6, app.Tree.Nodes.GetRef(row6).Layout.Style with { Height = Length.Px(30) });
        _ = app.PumpAndSettle();
        int whole = tree.LastMadeWhole;
        var made = new AccessibilityTree(app.Tree.MainWindow);
        made.Start();

        Assert.Equal(5, whole);
        Assert.Equal(Read(made), Read(tree));
        Assert.Equal("n5", tree.Find(row6)!.Parent!.Name);
        AssertSameAsATreeMadeFromScratch(app);

        (string?, Rect, string?, Rect) Read(AccessibilityTree from) =>
            (from.Find(row6)!.Parent!.Name, from.Find(row6)!.Bounds, from.Find(row7)!.Parent!.Name, from.Find(row7)!.Bounds);
    }

    // The parent of an item of ten: 0 is a root, 1 and 5 are its children, 2 to 4 are 1's, 6 to 9 are 5's.
    private static int ParentOfTen(int index) =>
        index switch
        {
            0 => -1,
            1 or 5 => 0,
            < 5 => 1,
            _ => 5,
        };

    /// <summary>
    /// A text that changes below a box with no role in a popup whose content has no role makes the window's node whole: the path
    /// from the text does not reach the window's node of the UI tree, and the popup's nodes come after the tree's in its children.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a" and a box 50 by 20 whose popup, open, is a column with no role holding a column with no role that
    ///   holds a text reading a signal "one"; the tree made.
    ///
    /// Steps:
    /// - Set the signal to "two"; settle. Read the nodes made whole, the window's children, and the text's name; compare the tree
    ///   with one made from scratch.
    ///
    /// Expected:
    /// - Two nodes made whole: the text's own and the window's; the window's children "a" then "two"; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextChange_InAPopupsContentWithNoRole_MakesTheWindowWhole()
    {
        var open = Signal.Create(true);
        var content = Signal.Create("one");
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                Button("a", () => { }),
                Box().Width(50).Height(20).Popup(open, () => Column(Column(Elements.Text(() => content.Get()))), new PopupOptions())
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        content.Set("two");
        _ = app.PumpAndSettle();
        int whole = tree.LastMadeWhole;
        string names = string.Join(' ', tree.MainWindow.Root!.Children.Select(c => c.Name ?? c.Role.ToString()));
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal((2, "a two"), (whole, names));
    }

    /// <summary>
    /// A text that changes below a group in the same update that leaves the box above the group out of the tree gives no node: the
    /// group's node goes when the window's part is taken, and the group's part, queued by the text's mark, is not taken.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a" and a column with no role holding a box of the role Group, which holds a column with no role that
    ///   holds a text reading a signal "one"; the tree made.
    ///
    /// Steps:
    /// - Record what the tree hands the Platform. Set the signal to "two" and leave the outer column out of the tree
    ///   (AccessibilityInfo.Excluded), which moves no box, so that the group itself is not marked; settle. Look for the nodes of the
    ///   group and the text; read the changes handed on; compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - No node for the group or the text; no node added; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextChange_BelowAGroupLeftOutInTheSameUpdate_GivesNoNode()
    {
        var content = Signal.Create("one");
        Element outer = default;
        Element group = default;
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            text = Elements.Text(() => content.Get());
            group = Box(Column(text)).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
            outer = Column(group);
            return Column(Button("a", () => { }), outer);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var bridge = new Recorder();
        tree.Bridge = bridge;

        content.Set("two");
        app.Tree.SetAccessibility(outer.Node, new AccessibilityInfo { Excluded = true });
        _ = app.PumpAndSettle();

        Assert.Null(tree.Find(group.Node));
        Assert.Null(tree.Find(text.Node));
        Assert.DoesNotContain(bridge.Changes, c => c.Kind == AccessibilityChangeKind.Added);
        AssertSameAsATreeMadeFromScratch(app);
    }

    /// <summary>
    /// A text that is marked and then taken out of the tree before the update gives no part: its mark is passed over, and the box it
    /// leaves makes its node's owner, the window, whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a" and a column with no role holding a button "b" and a text "one", the last, so that taking the text
    ///   out moves no other node; the tree made.
    ///
    /// Steps:
    /// - Give the text the description "gone", which marks it; take the text out of the tree and free it; settle. Read the nodes
    ///   made whole and the window's children; compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - The window made whole, one node; its children "a" and "b"; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MarkedText_TakenAwayBeforeTheUpdate_MakesTheWindowWhole()
    {
        Element text = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Button("a", () => { }), Column(Button("b", () => { }), text = Elements.Text("one")))
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        app.Tree.SetAccessibility(text.Node, new AccessibilityInfo { Description = "gone" });
        app.Tree.Remove(text.Node);
        _ = app.PumpAndSettle();
        int whole = tree.LastMadeWhole;
        string names = string.Join(' ', tree.MainWindow.Root!.Children.Select(c => c.Name ?? c.Role.ToString()));
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal((1, "a b"), (whole, names));
    }

    /// <summary>
    /// A change of width that moves the boxes of nested boxes with no role, and so marks each, takes one part of the window's
    /// children, the outer box's: the parts of the boxes below it are in its subtree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a" and a column with no role 120 wide, holding a column with no role, holding a column with no role,
    ///   holding a text "deep"; the tree made.
    ///
    /// Steps:
    /// - Make the outer column 160 wide; settle. Read the parts taken and the nodes made whole; compare the tree with one made from
    ///   scratch.
    ///
    /// Expected:
    /// - One part taken; one node made whole, the text's own; the trees the same. Before the fix, each of the three columns and the
    ///   text gave a part of its own, and each walked its subtree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WidthChange_OfNestedBoxesWithNoRole_TakesTheOuterBoxsPartAlone()
    {
        Element outer = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(Button("a", () => { }), outer = Column(Column(Column(Elements.Text("deep")))).Width(120))
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        _ = outer.Width(160);
        _ = app.PumpAndSettle();
        (int, int) taken = (tree.LastPartsTaken, tree.LastMadeWhole);
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal((1, 1), taken);
    }

    /// <summary>
    /// A text that changes below a group that its own mark makes again whole, in the same update, queues no part of the group's
    /// children: the group takes all of them again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a" and a box of the role Group, which holds a column with no role that holds a text reading a signal
    ///   "one"; the tree made.
    ///
    /// Steps:
    /// - Give the group the description "d", which marks it first; set the signal to "two", which marks the text; settle. Read the
    ///   parts queued and the nodes made whole; compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - One part queued, the window's, which the group's mark gives; two nodes made whole, the group and the text's own; the trees
    ///   the same. A part queued for the group too would make two.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TextChange_BelowAGroupMadeWholeInTheSameUpdate_QueuesNoPartOfTheGroup()
    {
        var content = Signal.Create("one");
        Element group = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            group = Box(Column(Elements.Text(() => content.Get()))).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group });
            return Column(Button("a", () => { }), group);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        app.Tree.SetAccessibility(group.Node, new AccessibilityInfo { Role = SemanticsRole.Group, Description = "d" });
        content.Set("two");
        _ = app.PumpAndSettle();
        (int, int) queued = (tree.LastPartsQueued, tree.LastMadeWhole);
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal((1, 2), queued);
    }

    /// <summary>
    /// A part whose first child stays and that gains a child after it keeps the owner's next child, which stands after the part in
    /// the owner's list: the old part is read from the list only as far as the nodes found stand in it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a button "a", a column with no role 100 by 100 holding a button "x" and a hidden box with no role that holds a
    ///   text "inside", and a button "z"; the tree made. The column's fixed height keeps "z" in place when the box is shown, so that
    ///   "z" is not marked.
    ///
    /// Steps:
    /// - Make the column 120 wide, which marks it, and show the box; settle. Read the window's children; compare the tree with one
    ///   made from scratch.
    ///
    /// Expected:
    /// - The window's children "a", "x", "inside", "z"; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ChildShown_AfterTheFirstOfAPart_KeepsTheOwnersNextChild()
    {
        Element column = default;
        Element inner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            inner = Box(Elements.Text("inside"));
            column = Column(Button("x", () => { }), inner).Width(100).Height(100);
            return Column(Button("a", () => { }), column, Button("z", () => { }));
        });
        app.Tree.SetStyle(inner.Node, app.Tree.Nodes.GetRef(inner.Node).Layout.Style with { Hidden = true });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        _ = column.Width(120);
        app.Tree.SetStyle(inner.Node, app.Tree.Nodes.GetRef(inner.Node).Layout.Style with { Hidden = false });
        _ = app.PumpAndSettle();
        string names = string.Join(' ', tree.MainWindow.Root!.Children.Select(c => c.Name ?? c.Role.ToString()));
        AssertSameAsATreeMadeFromScratch(app);

        Assert.Equal("a x inside z", names);
    }

    /// <summary>
    /// A description of one part is its text: the error message's name while the node is invalid, and the app's description
    /// alone, which is that string; one made of two parts is a string of its own (Issue #1236). A message's name built from its text
    /// is in its node's buffer (design §4.4.1, "The buffer of a name"), so the description is a string of the same text, not the
    /// name's string; <see cref="Description_OfOneBuiltName_ThatDoesNotChange_AllocatesNothing_AndIsNoUpdate"/> checks that it is
    /// made only when it changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a text "Short" that is a box's error message, the box of the role Edit and invalid, and a box of the role Edit
    ///   whose app description is "help"; a column with no role of the texts "x" and "y", and a box of the role Edit described by it;
    ///   the tree made.
    ///
    /// Steps:
    /// - Read the first box's description and the message's name; read the second box's and the third box's descriptions. Give the first box the
    ///   description "help" too; settle; read its description.
    ///
    /// Expected:
    /// - The first description is the message's name, "Short"; the second is the app's "help", the same string; the third is
    ///   "x y", the leaves' text; then the first is "Short help".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Description_OfOneStringThereAlready_IsThatString()
    {
        const string Help = "help";
        Element message = default;
        Element invalid = default;
        Element described = default;
        Element leaves = default;
        Element fromLeaves = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            message = Elements.Text("Short");
            invalid = Box()
                .Width(50)
                .Height(10)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Edit, States = SemanticsStates.Invalid })
                .ErrorMessage(message);
            described = Box()
                .Width(50)
                .Height(10)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Edit, Description = Help })
                .ErrorMessage(message);
            leaves = Column(Elements.Text("x"), Elements.Text("y"));
            fromLeaves = Box().Width(50).Height(10).Accessible(new AccessibilityInfo { Role = SemanticsRole.Edit }).DescribedBy(leaves);
            return Column(message, invalid, described, leaves, fromLeaves);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        string? error = tree.Find(invalid.Node)?.Description;
        string? name = tree.Find(message.Node)?.Name;
        string? help = tree.Find(described.Node)?.Description;
        string? texts = tree.Find(fromLeaves.Node)?.Description;

        app.Tree.SetAccessibility(
            invalid.Node,
            new AccessibilityInfo
            {
                Role = SemanticsRole.Edit,
                States = SemanticsStates.Invalid,
                Description = Help,
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal(("Short", "Short"), (error, name));
        Assert.Same(Help, help);
        Assert.Equal("x y", texts);
        Assert.Equal("Short help", tree.Find(invalid.Node)?.Description);
    }

    /// <summary>
    /// A description of one error message whose name is built from its text, rewritten with no change, allocates nothing and is no
    /// update, before and after the message's name is read, which makes it a string of the same text (row Q23, Issue #1236; design
    /// §4.4.1, "The buffer of a name").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text "Short" that is the error message of an edit box marked invalid; the tree made; a recorder of the changes.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, after 20 to warm up: give the box the same app
    ///   information again, which rewrites its node, and run the accessibility stage. Count the changes. Read the message's name;
    ///   do the same again.
    ///
    /// Expected:
    /// - No allocation and no change in either run; the message's name and the box's description are "Short".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Description_OfOneBuiltName_ThatDoesNotChange_AllocatesNothing_AndIsNoUpdate()
    {
        var info = new AccessibilityInfo { Role = SemanticsRole.Edit, States = SemanticsStates.Invalid };
        Element message = default;
        Element invalid = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            message = Elements.Text("Short");
            invalid = Box().Width(50).Height(10).Accessible(info).ErrorMessage(message);
            return Column(message, invalid);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var bridge = new Recorder();
        tree.Bridge = bridge;
        void Step(int i)
        {
            app.Tree.SetAccessibility(invalid.Node, info);
            app.Tree.MainWindow.UpdateAccessibility();
        }

        int Run()
        {
            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            bridge.Changes.Clear();
            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
            int changes = bridge.Changes.Count;
            bridge.Changes.Clear();
            return changes;
        }

        int unread = Run();
        string? name = tree.Find(message.Node)?.Name;
        int read = Run();
        tree.Bridge = null;
        _ = app.PumpAndSettle();

        Assert.Equal((0, 0, "Short", "Short"), (unread, read, name, tree.Find(invalid.Node)?.Description));
    }
}
