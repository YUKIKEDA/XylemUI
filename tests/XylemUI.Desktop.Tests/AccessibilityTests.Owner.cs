using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The owner of a node in the accessibility tree (design §13.1, "列をまたぐ a11y の入れ子", question 46; ARIA's aria-owns): a node's node,
// or its subtree's nodes, go under the owner's node, after its own children; a node whose owner cannot hold them stays under the node
// above it; and the row of a virtualized list that the list keeps outside its range for them.
public sealed partial class AccessibilityTests
{
    /// <summary>
    /// The nodes of a box with no role that an owner owns are the owner's children, after its own, and not the window's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "owner" holding the button "own", then a box with no role holding the buttons "x1" and "x2", owned by
    ///   the group; the tree made.
    ///
    /// Steps:
    /// - Read the group's and the window's children; compare the tree with one made from scratch.
    ///
    /// Expected:
    /// - The group holds own, x1, and x2; the window holds the group alone; the trees the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_PutsTheNodesUnderTheOwner_AfterItsOwnChildren()
    {
        Element owner = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Box(Named("own", SemanticsRole.Button)).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "owner" });
            Element owned = Row(Named("x1", SemanticsRole.Button), Named("x2", SemanticsRole.Button)).AccessibleOwner(Signal.Create(owner));
            return Column(owner, owned);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        Assert.Equal(["own", "x1", "x2"], NamesOf(tree.Find(owner.Node)!));
        Assert.Equal(["owner"], NamesOf(tree.MainWindow.Root!));
        AssertSameAsATreeMadeFromScratch(app);
    }

    /// <summary>
    /// A new owner in the signal takes the nodes with their ids; <c>default</c> puts them back under the node above, after the
    /// window's other children as the UI tree orders them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the groups "a" and "b", then the button "x" owned by a signal holding a; the tree made.
    ///
    /// Steps:
    /// - Set the signal to b; settle; read a's, b's, and the window's children and x's id; set it to default; settle; read them
    ///   again. Compare the tree with one made from scratch after each.
    ///
    /// Expected:
    /// - b holds x, a nothing, the window a and b, x's id kept; then the window holds a, b, and x, which kept its id again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_SignalChanged_MovesTheNodes_DefaultPutsThemBack()
    {
        Element a = default;
        Element b = default;
        Element x = default;
        Signal<Element> owner = Signal.Create<Element>(default);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            a = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "a" });
            b = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "b" });
            x = Named("x", SemanticsRole.Button).AccessibleOwner(owner);
            owner.Set(a);
            return Column(a, b, x);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNodeId id = tree.Find(x.Node)!.Id;

        owner.Set(b);
        _ = app.PumpAndSettle();
        (string, string, string, bool) toB = (
            Text(tree.Find(a.Node)!),
            Text(tree.Find(b.Node)!),
            Text(tree.MainWindow.Root!),
            tree.Find(x.Node)!.Id == id
        );
        AssertSameAsATreeMadeFromScratch(app);
        owner.Set(default);
        _ = app.PumpAndSettle();

        Assert.Equal((string.Empty, "x", "a b", true), toB);
        Assert.Equal(("a b x", true), (Text(tree.MainWindow.Root!), tree.Find(x.Node)!.Id == id));
        AssertSameAsATreeMadeFromScratch(app);
    }

    /// <summary>
    /// An owner that cannot hold the nodes leaves them under the node above: one hidden, one inside the node owned, one whose role
    /// holds no children, two nodes that own each other, and one removed; an owner shown again takes them back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the group "a" that a signal hides, the image "pic", the button "x" owned by a signal holding a, and the groups
    ///   "p" (holding the button "q") and "r" (holding the button "s"), p owned by s and r by q; the tree made.
    ///
    /// Steps:
    /// - Hide a; settle; read the window's children; show a; settle; read a's children. Set x's owner to x's own node, to the image,
    ///   and to the removed group "gone" in turn, reading the window's children after each. Compare the tree with one made from
    ///   scratch after each step.
    ///
    /// Expected:
    /// - p and r in the window's children each time, each holding its own button; hidden, x is the window's; shown, a's; then the
    ///   window's for the node itself, the image, and the removed group, which leaves the window's children.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_OwnerThatCannotHold_LeavesTheNodesAbove()
    {
        Element a = default;
        Element x = default;
        Element picture = default;
        Element q = default;
        Element s = default;
        Element gone = default;
        var hidden = Signal.Create(Visibility.Visible);
        var show = Signal.Create(true);
        Signal<Element> owner = Signal.Create<Element>(default);
        Signal<Element> ownerOfP = Signal.Create<Element>(default);
        Signal<Element> ownerOfR = Signal.Create<Element>(default);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            a = Box().Width(20).Height(20).Visibility(hidden).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "a" });
            picture = Named("pic", SemanticsRole.Image);
            x = Named("x", SemanticsRole.Button).AccessibleOwner(owner);
            q = Named("q", SemanticsRole.Button);
            s = Named("s", SemanticsRole.Button);
            Element p = Box(q).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "p" }).AccessibleOwner(ownerOfP);
            Element r = Box(s).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "r" }).AccessibleOwner(ownerOfR);
            Element maybe = Show(show, () =>
                gone = Box().Width(5).Height(5).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "gone" })
            );
            owner.Set(a);
            ownerOfP.Set(s);
            ownerOfR.Set(q);
            return Column(a, picture, x, p, r, maybe);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        var seen = new List<string>();
        void Read(string step, NodeHandle holder)
        {
            _ = app.PumpAndSettle();
            seen.Add($"{step}: {Text(tree.Find(holder)!)}");
            AssertSameAsATreeMadeFromScratch(app);
        }

        NodeHandle window = app.Tree.MainWindow.Root;
        Read("start", window);
        hidden.Set(Visibility.Hidden);
        Read("hidden", window);
        hidden.Set(Visibility.Visible);
        Read("shown", a.Node);
        owner.Set(x);
        Read("itself", window);
        owner.Set(picture);
        Read("image", window);
        owner.Set(gone);
        show.Set(false);
        Read("removed", window);

        Assert.Equal(
            [
                "start: a pic p r gone",
                "hidden: pic x p r gone",
                "shown: x",
                "itself: a pic x p r gone",
                "image: a pic x p r gone",
                "removed: a pic x p r",
            ],
            seen
        );
        Assert.Equal(("q", "s"), (Text(tree.Find(q.Node)!.Parent!), Text(tree.Find(s.Node)!.Parent!)));
    }

    /// <summary>
    /// An owner of a virtualized list holds its count and its rows, each at its place, and the row the list keeps outside its range
    /// (<see cref="VirtualOptions.KeptIndex"/>) is made there, not laid out, and in the accessibility tree; a row it no longer keeps
    /// goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of the group "owner" and a box 100 high with no role, holding a virtualized list of 100 buttons 20 high, owned by
    ///   the group, that keeps the row of an index a signal holds: 80, outside the range; the tree made.
    ///
    /// Steps:
    /// - Read the owner's count, row 3's parent and place, and row 80's state; set the kept index to -1; settle; read whether row 80
    ///   is made.
    ///
    /// Expected:
    /// - The owner holds 100; row 3 is its child, 4th; row 80 made, not laid out, the owner's child, 81st; the tree the same as one
    ///   made from scratch. Then row 80 is gone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_OfAVirtualizedList_HoldsItsCount_AndTheRowKeptOutsideTheRange()
    {
        var kept = Signal.Create(80);
        Element owner = default;
        Element list = default;
        var rows = new Dictionary<int, Element>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            owner = Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "owner" });
            list = Box()
                .Width(200)
                .Height(100)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.None })
                .VirtualFor(
                    Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]),
                    static i => i,
                    item => rows[item.Get()] = Named($"row {item.Get()}", SemanticsRole.Button).Width(200),
                    new VirtualListState(),
                    new VirtualOptions { KeptIndex = () => kept.Peek() }
                )
                .AccessibleOwner(Signal.Create(owner));
            return Column(owner, list);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        IVirtualHost host = app.Tree.VirtualHostOf(list.Node)!;
        Element row80 = rows[80];

        (int, bool, int) third = (
            tree.Find(owner.Node)!.SizeOfSet,
            tree.Find(rows[3].Node)!.Parent!.Node == owner.Node,
            tree.Find(rows[3].Node)!.PositionInSet
        );
        (bool, bool, bool, int) eightieth = (
            app.Tree.Nodes.IsAlive(row80.Node),
            host.LaysOut(row80.Node, out _),
            tree.Find(row80.Node)?.Parent?.Node == owner.Node,
            tree.Find(row80.Node)?.PositionInSet ?? -2
        );
        AssertSameAsATreeMadeFromScratch(app);
        kept.Set(-1);
        app.Tree.MainWindow.NoteWork();
        _ = app.PumpAndSettle();

        // The places count from 0, as AccessKit counts them.
        Assert.Equal((100, true, 3), third);
        Assert.Equal((true, false, true, 80), eightieth);
        Assert.False(app.Tree.Nodes.IsAlive(row80.Node));
        AssertSameAsATreeMadeFromScratch(app);
    }

    /// <summary>
    /// A scroll container with an owner inside it does not clip its children, since the nodes owned are not where the owner is; it
    /// clips them again when the owner owns nothing (design §4.4.1, the column view's box, Issue #1434).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a group "box" 50 × 50 that scrolls down, holding the group "p", and the button "x" owned by a signal holding p;
    ///   the tree made.
    ///
    /// Steps:
    /// - Read whether box clips its children; set the signal to default; settle; read it again. Compare the tree with one made from
    ///   scratch after each.
    ///
    /// Expected:
    /// - box does not clip while p owns x, and clips once x is back under the window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AccessibleOwner_InsideAScrollContainer_KeepsItFromClipping()
    {
        Element box = default;
        Signal<Element> owner = Signal.Create<Element>(default);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element p = Named("p", SemanticsRole.Group);
            box = Box(p)
                .Width(50)
                .Height(50)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "box" });
            Element x = Named("x", SemanticsRole.Button).AccessibleOwner(owner);
            owner.Set(p);
            return Column(box, x);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        bool owning = (tree.Find(box.Node)!.States & AccessibilityStates.ClipsChildren) != 0;
        AssertSameAsATreeMadeFromScratch(app);
        owner.Set(default);
        _ = app.PumpAndSettle();

        Assert.Equal((false, true), (owning, (tree.Find(box.Node)!.States & AccessibilityStates.ClipsChildren) != 0));
        Assert.Equal("box x", Text(tree.MainWindow.Root!));
        AssertSameAsATreeMadeFromScratch(app);
    }

    // A box 20 × 20 with a role and a name, no text: the tree's nodes are named without HarfBuzz's shaping.
    private static Element Named(string name, SemanticsRole role) =>
        Box().Width(20).Height(20).Accessible(new AccessibilityInfo { Role = role, Name = name });

    private static string[] NamesOf(AccessibilityNode node) => [.. node.Children.Select(c => c.Name ?? c.Role.ToString())];

    private static string Text(AccessibilityNode node) => string.Join(' ', NamesOf(node));
}
