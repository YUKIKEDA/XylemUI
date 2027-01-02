using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The tree (row B4, implementation PR 6, design §13.1, "The list and data group", "Tree") over a headless window of 800 × 600: the
// flattening, the keys of APG's tree view, closing a node that holds the focus, the selection under closed nodes, the parts a row's look
// marks, the checks of three states, and the roles. Unless a test gives others, the roots are a, b, and c; a has a1, a2, and a3, a1 has
// a1x and a1y, b has b0 to b29, and c has none. Each row is a 200 × 20 box with no text, and the tree is 200 × 200 (ten rows show),
// between two focusable 50 × 20 boxes.
public sealed class TreeTests
{
    private const string Tree = PrimitiveKeyBindings.ListBoxContext + " && " + PrimitiveKeyBindings.TreeContext;

    /// <summary>
    /// The shown rows are the roots and, under each open node, its children in their order; a closed node's children are not shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tree with a and a1 open.
    ///
    /// Steps:
    /// - Read the rows in their order; close a by writing the set; read them again.
    ///
    /// Expected:
    /// - a a1 a1x a1y a2 a3 b c; then a b c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Flatten_OpenNodesShowTheirChildren_InTheirOrder()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["a", "a1"]);

        string first = scene.ShownText();
        scene.Expanded.Set(new HashSet<string> { "a1" });
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a a1 a1x a1y a2 a3 b c", first);
        Assert.Equal("a b c", scene.ShownText());
    }

    /// <summary>
    /// The right arrow opens a closed node with children and moves to an open node's first child; the left arrow closes an open node
    /// and moves to the parent of another; neither does anything on a leaf root (design §13.1, the table of the tree's keys).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree, a focused, nothing open.
    ///
    /// Steps:
    /// - Right, Right, Right, Right, Left, Left, Left, Left; End, Right, Left; read the focused row, the selection, and the open
    ///   nodes after each.
    ///
    /// Expected:
    /// - a [] {a}; a1 [a1] {a}; a1 [a1] {a a1}; a1x [a1x] {a a1}; a1 [a1] {a a1}; a1 [a1] {a}; a [a] {a}; a [a] {}; c [c] {};
    ///   c [c] {}; c [c] {}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_OpenCloseAndMove_AsApgTreeView()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single);

        string[] seen = scene.Keys(
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.End, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Left, KeyModifiers.None)
        );

        Assert.Equal(
            [
                "a [] {a}",
                "a1 [a1] {a}",
                "a1 [a1] {a a1}",
                "a1x [a1x] {a a1}",
                "a1 [a1] {a a1}",
                "a1 [a1] {a}",
                "a [a] {a}",
                "a [a] {}",
                "c [c] {}",
                "c [c] {}",
                "c [c] {}",
            ],
            seen
        );
    }

    /// <summary>
    /// The list's keys move among the shown rows: Down passes into an open node's children, and Shift with Down selects the range of
    /// shown rows only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree with a open and a1 closed, a focused.
    ///
    /// Steps:
    /// - Down, Down, Shift+Down, Shift+Down.
    ///
    /// Expected:
    /// - a1 [a1]; a2 [a2]; a3 [a2 a3]; b [a2 a3 b]: a1x and a1y, under the closed a1, are not in a range.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListKeys_MoveAmongShownRows_RangeTakesShownRowsOnly()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, open: ["a"]);
        scene.Selection.Select("a1x");
        _ = scene.App.PumpAndSettle();
        scene.Selection.Clear();
        _ = scene.App.PumpAndSettle();

        string[] seen = scene.Keys(
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.Shift),
            (Key.Down, KeyModifiers.Shift)
        );

        Assert.Equal(["a1 [a1] {a}", "a2 [a2] {a}", "a3 [a2 a3] {a}", "b [a2 a3 b] {a}"], seen);
    }

    /// <summary>
    /// <c>*</c>, typed with Shift or not, opens the focused node's siblings that have children, its own included, and leaves the
    /// leaves; it is not typed into the search.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with TextOf, a focused.
    ///
    /// Steps:
    /// - Type * as the key with Shift and its character; read the open nodes and the focused row. Close all by the set; type * with no
    ///   modifier (the number pad's); read them; type "c" at once; read the focused row.
    ///
    /// Expected:
    /// - {a b}, a; {a b}, a; c (the * did not start what is typed).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Star_OpensTheSiblings()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single);

        scene.Star(KeyModifiers.Shift, Key.D8);
        (string Open, string Focused) shifted = (scene.OpenText(), scene.FocusedText());
        scene.Expanded.Set(new HashSet<string>());
        _ = scene.App.PumpAndSettle();
        scene.Star(KeyModifiers.None, Key.Multiply);

        (string Open, string Focused) pad = (scene.OpenText(), scene.FocusedText());
        _ = scene.App.Input.Handle(new TextInput("c", scene.App.Time.Elapsed));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("{a b}", "a"), shifted);
        Assert.Equal(("{a b}", "a"), pad);
        Assert.Equal("c", scene.FocusedText());
    }

    /// <summary>
    /// A node whose key came before in the tree is left out, with the nodes below it, so that a key names one node and a tree whose
    /// node is its own descendant ends; the change is reported once (design §13.1, question 42), and a change with no key twice is not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree whose a2 has the child a (its own ancestor), and whose roots name c twice; a and a2 open.
    ///
    /// Steps:
    /// - Read the rows; take the reports. Set the roots to a, b, c; take the reports. Set a2's children to none; read the rows; take
    ///   the reports.
    ///
    /// Expected:
    /// - a a1 a2 a3 b c: the second a and the second c are left out; one InvalidOperationException reported. One again, for a under
    ///   a2. Then a a1 a2 a3 b c, and no report.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RepeatedKey_LeftOut()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["a", "a2"], focusFirst: false, more: [("a2", ["a"])]);
        _ = scene.App.TakeExceptions();
        scene.Roots.Set(["a", "b", "c", "c"]);
        _ = scene.App.PumpAndSettle();
        string shown = scene.ShownText();
        IReadOnlyList<ErrorReport> repeated = scene.App.TakeExceptions();
        scene.Roots.Set(["a", "b", "c"]);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<ErrorReport> again = scene.App.TakeExceptions();
        scene.Children["a2"].Set([]);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<ErrorReport> once = scene.App.TakeExceptions();

        Assert.Equal("a a1 a2 a3 b c", shown);
        Assert.IsType<InvalidOperationException>(Assert.Single(repeated).Exception);
        Assert.IsType<InvalidOperationException>(Assert.Single(again).Exception);
        Assert.Equal("a a1 a2 a3 b c", scene.ShownText());
        Assert.Empty(once);
    }

    /// <summary>
    /// <c>*</c> on a child opens its siblings under the same parent only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with a open and the children of a2 and a3, a2 focused.
    ///
    /// Steps:
    /// - Type *; read the open nodes.
    ///
    /// Expected:
    /// - {a a1 a2 a3}: b, a root, stays closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Star_OnAChild_OpensItsSiblingsOnly()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["a"], focus: "a2", more: [("a2", ["a2x"]), ("a3", ["a3x"])]);

        scene.Star(KeyModifiers.Shift, Key.D8);

        Assert.Equal("{a a1 a2 a3}", scene.OpenText());
    }

    /// <summary>
    /// <c>tree::ExpandSubtree</c> opens the focused node and every node below it with children; <c>tree::CollapseAll</c> closes every
    /// node. Neither has a key by default.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree, a focused; Ctrl+E bound to ExpandSubtree and Ctrl+W to CollapseAll in the tree's context.
    ///
    /// Steps:
    /// - Ctrl+E; read the open nodes and the rows. Ctrl+W; read them.
    ///
    /// Expected:
    /// - {a a1}, a a1 a1x a1y a2 a3 b c; {}, a b c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ExpandSubtree_AndCollapseAll()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single);
        _ = scene.App.Keymap.Bind("ctrl-e", new TreeActions.ExpandSubtree(), Tree);
        _ = scene.App.Keymap.Bind("ctrl-w", new TreeActions.CollapseAll(), Tree);

        _ = scene.App.Keyboard.Press(Key.E, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (string, string) opened = (scene.OpenText(), scene.ShownText());
        _ = scene.App.Keyboard.Press(Key.W, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("{a a1}", "a a1 a1x a1y a2 a3 b c"), opened);
        Assert.Equal(("{}", "a b c"), (scene.OpenText(), scene.ShownText()));
    }

    /// <summary>
    /// The tree reads a node's children when it first opens, once: a closed node's are not read, and opening it again reads nothing.
    /// A node that leaves the tree is a new node when it comes back: its children are read when it opens again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree, nothing open.
    ///
    /// Steps:
    /// - Read the calls of the children function; open a, close it, open it again by the set; read them. Close a, take it out of the
    ///   roots, put it back, and open it; read the calls.
    ///
    /// Expected:
    /// - None; a once; a twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Children_ReadOnceWhenFirstOpened()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, focusFirst: false);

        string before = scene.ReadText();
        foreach (string[] open in new[] { new[] { "a" }, [], ["a"] })
        {
            scene.Expanded.Set(new HashSet<string>(open));
            _ = scene.App.PumpAndSettle();
        }

        string once = scene.ReadText();
        scene.Expanded.Set(new HashSet<string>());
        foreach (string[] roots in new[] { new[] { "b", "c" }, ["a", "b", "c"] })
        {
            scene.Roots.Set(roots);
            _ = scene.App.PumpAndSettle();
        }

        scene.Expanded.Set(new HashSet<string> { "a" });
        _ = scene.App.PumpAndSettle();

        Assert.Equal(string.Empty, before);
        Assert.Equal("a", once);
        Assert.Equal("a a", scene.ReadText());
    }

    /// <summary>
    /// Opening and closing nodes whose children were read follows the difference of the set (design §13.1, round 3's question 5):
    /// the rows are those a whole reading gives, with an open node under a closed one hidden, a key not in the tree changing
    /// nothing, and no children read again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with a, a1, and b open, then closed again, so that their children are read.
    ///
    /// Steps:
    /// - Write the set {a1} (a1 open under a closed a); read the rows. Write {a1 x}; read the rows. Write {a a1}; read the rows. Write
    ///   {a}; read the rows. Write {b}; read the number of rows, scroll to the end, and read the last two; read the calls of the
    ///   children function.
    ///
    /// Expected:
    /// - a b c; a b c; a a1 a1x a1y a2 a3 b c; a a1 a2 a3 b c; 33 rows ending b29 c; a a1 b, each once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Opened_ReadNodes_FollowTheSetsDifference()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["a", "a1", "b"], focusFirst: false);
        scene.Expanded.Set(new HashSet<string>());
        _ = scene.App.PumpAndSettle();
        var shown = new List<string>();
        foreach (string[] open in new[] { new[] { "a1" }, ["a1", "x"], ["a", "a1"], ["a"] })
        {
            scene.Expanded.Set(new HashSet<string>(open));
            _ = scene.App.PumpAndSettle();
            shown.Add(scene.ShownText());
        }

        scene.Expanded.Set(new HashSet<string> { "b" });
        _ = scene.App.PumpAndSettle();
        int count = scene.App.Tree.VirtualHostOf(scene.Box.Node)!.Count;
        scene.ScrollTo(10_000);
        string[] end = scene.ShownText().Split(' ');

        Assert.Equal(["a b c", "a b c", "a a1 a1x a1y a2 a3 b c", "a a1 a2 a3 b c"], shown);
        Assert.Equal((33, "b29", "c"), (count, end[^2], end[^1]));
        Assert.Equal("a a1 b", scene.ReadText());
    }

    /// <summary>
    /// Closing a node that holds the focus moves the focus to the node, and the selection under it stays (design §13.1, round 1's
    /// question 12).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with a and a1 open, a1x focused and selected.
    ///
    /// Steps:
    /// - Close a by writing the set; read the focused row and the selection. Open a again; read whether a1x is selected.
    ///
    /// Expected:
    /// - a, [a1x] (a1x, under a closed node, is still selected); selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Collapse_FocusInside_MovesToTheNode_SelectionStays()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, open: ["a", "a1"], focus: "a1x");
        scene.Selection.Select("a1x");
        _ = scene.App.PumpAndSettle();

        scene.Expanded.Set(new HashSet<string> { "a1" });
        _ = scene.App.PumpAndSettle();
        string focused = scene.FocusedText();
        bool kept = scene.Selection.IsSelected("a1x");

        Assert.Equal("a", focused);
        Assert.True(kept);
        Assert.Equal(1, scene.Selection.Count);
    }

    /// <summary>
    /// A key leaves the selection when no node the tree has read has it, a node under a closed node included; a node under a closed
    /// node that is still there stays selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with a and a1 open, a1x and a1y selected; then a closed.
    ///
    /// Steps:
    /// - Take a1y out of a1's children; read the selection. Take a1 out of a's children; read it.
    ///
    /// Expected:
    /// - Only a1x selected; none selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task GoneKeys_LeaveTheSelection_UnderClosedNodesToo()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, open: ["a", "a1"], focusFirst: false);
        scene.Selection.Select("a1x");
        scene.Selection.Select("a1y");
        scene.Expanded.Set(new HashSet<string>());
        _ = scene.App.PumpAndSettle();

        scene.Children["a1"].Set(["a1x"]);
        _ = scene.App.PumpAndSettle();
        (bool, bool) first = (scene.Selection.IsSelected("a1x"), scene.Selection.IsSelected("a1y"));
        scene.Children["a"].Set(["a2", "a3"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false), first);
        Assert.Equal(0, scene.Selection.Count);
    }

    /// <summary>
    /// Control+A selects every node, those under closed nodes included, and the count is that of the nodes the tree has read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree with a open and a1 read before and closed now, a focused.
    ///
    /// Steps:
    /// - Ctrl+A; read the count and whether a1x (under the closed a1) and b0 (never read) are selected.
    ///
    /// Expected:
    /// - 8 (a, a1, a1x, a1y, a2, a3, b, c); both selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlA_SelectsEveryNode_CountOfTheNodesRead()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, open: ["a", "a1"]);
        scene.Expanded.Set(new HashSet<string> { "a" });
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(8, scene.Selection.Count);
        Assert.True(scene.Selection.IsSelected("a1x"));
        Assert.True(scene.Selection.IsSelected("b0"));
    }

    /// <summary>
    /// Typing finds the shown nodes only (APG; design §13.1, round 10).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with TextOf, a open, a1 closed but read, b focused.
    ///
    /// Steps:
    /// - Type "a1x"; read the focused row. Wait 2 s, type "a1"; read it.
    ///
    /// Expected:
    /// - b (a1x is under a closed node); a1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_FindsShownNodesOnly()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["a", "a1"], focus: "b");
        scene.Expanded.Set(new HashSet<string> { "a" });
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Input.Handle(new TextInput("a1x", scene.App.Time.Elapsed));
        _ = scene.App.PumpAndSettle();
        string first = scene.FocusedText();
        scene.App.Pump(TimeSpan.FromSeconds(2));
        _ = scene.App.Input.Handle(new TextInput("a1", scene.App.Time.Elapsed));
        _ = scene.App.PumpAndSettle();

        Assert.Equal("b", first);
        Assert.Equal("a1", scene.FocusedText());
    }

    /// <summary>
    /// Assistive technology reads a tree of nested items: each with its level, its place among its siblings, whether it opens and is
    /// open, and the count of a node's children on the node; the tree's node holds the roots' count and is multiselectable in an
    /// extended tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree with a, a1, and b open, a1y selected; b closed again, its children read.
    ///
    /// Steps:
    /// - Read the tree's node, and the information and node of a, a1, a1y, a2, b, and c.
    ///
    /// Expected:
    /// - Tree, multiselectable, 3 roots, a and b and c in its outline. a: level 1, place 1, open, 3 children (a1 a2 a3 in its outline).
    ///   a1: level 2, place 1, open, 2 children (a1x a1y). a1y: level 3, place 2, selectable and selected. a2 (no children): level 2,
    ///   place 2, selectable, no open state. b: level 1, place 2, closed, no count (its children are not shown). c: level 1, place 3, no open state.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_NestedItems_LevelPlaceCountAndOpenState()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, open: ["a", "a1", "b"], focusFirst: false);
        scene.Expanded.Set(new HashSet<string> { "a", "a1" });
        scene.Selection.Select("a1y");
        _ = scene.App.PumpAndSettle();
        AccessibilityTree tree = scene.App.AccessibilityTree();

        AccessibilityNode box = tree.Find(scene.Box.Node)!;
        AccessibilityNode a = tree.Find(scene.Row("a").Node)!;
        AccessibilityNode a1 = tree.Find(scene.Row("a1").Node)!;
        AccessibilityNodeInfo a1Info = scene.App.AccessibilityOf(scene.Row("a1"));
        AccessibilityNodeInfo a1y = scene.App.AccessibilityOf(scene.Row("a1y"));
        AccessibilityNodeInfo a2 = scene.App.AccessibilityOf(scene.Row("a2"));
        AccessibilityNodeInfo b = scene.App.AccessibilityOf(scene.Row("b"));
        AccessibilityNodeInfo c = scene.App.AccessibilityOf(scene.Row("c"));

        Assert.Equal(
            (SemanticsRole.Tree, AccessibilityStates.Multiselectable, 3),
            (box.Role, box.States & AccessibilityStates.Multiselectable, box.SizeOfSet)
        );
        Assert.Equal(["a", "b", "c"], box.Outline.Select(scene.NameOf));
        Assert.Equal((SemanticsRole.TreeItem, 0, 3), (a.Role, a.Level, a.SizeOfSet));
        Assert.Equal(["a1", "a2", "a3"], a.Outline.Select(scene.NameOf));
        Assert.Equal(["a1x", "a1y"], a1.Outline.Select(scene.NameOf));
        Assert.Equal((2, 1, 2, (bool?)true), (a1Info.Level, a1Info.PositionInSet, a1.SizeOfSet, a1Info.IsExpanded));
        Assert.Equal(
            (3, 2, SemanticsStates.Selectable | SemanticsStates.Selected, (bool?)null),
            (a1y.Level, a1y.PositionInSet, a1y.States, a1y.IsExpanded)
        );
        Assert.Equal((2, 2, SemanticsStates.Selectable, (bool?)null), (a2.Level, a2.PositionInSet, a2.States, a2.IsExpanded));
        Assert.Equal((1, 2, (bool?)false, -1), (b.Level, b.PositionInSet, b.IsExpanded, tree.Find(scene.Row("b").Node)!.SizeOfSet));
        Assert.Equal((1, 3, (bool?)null), (c.Level, c.PositionInSet, c.IsExpanded));
    }

    /// <summary>
    /// When a row is laid out and its open ancestors' rows are not, assistive technology reads each ancestor written from its text: a
    /// tree's item with its name, its level, open, and its children's count.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with b (30 children) and its first child b0 (30 children) open, b selected.
    ///
    /// Steps:
    /// - Scroll to 400 (b's and b0's rows are far above the rows made); read the tree's first outline node and its first.
    ///
    /// Expected:
    /// - No node of b's row or b0's; a tree's item named "b", level 1, open, selected, 30 children, place 2; under it one named "b0",
    ///   level 2, open, 30 children, place 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_UnmadeAncestor_WrittenFromItsText()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            open: ["b", "b0"],
            focusFirst: false,
            more: [("b0", [.. Enumerable.Range(0, 30).Select(i => $"b0-{i}")])]
        );
        scene.Selection.Select("b");
        _ = scene.App.PumpAndSettle();

        scene.ScrollTo(400);
        AccessibilityTree tree = scene.App.AccessibilityTree();
        AccessibilityNode ancestor = tree.Find(scene.Box.Node)!.Outline[0];
        AccessibilityNode child = ancestor.Outline[0];

        Assert.False(scene.HasRow("b") || scene.HasRow("b0"));
        Assert.Equal(
            (SemanticsRole.TreeItem, "b", 0, 30, 1),
            (ancestor.Role, ancestor.Name, ancestor.Level, ancestor.SizeOfSet, ancestor.PositionInSet)
        );
        Assert.Equal((SemanticsRole.TreeItem, "b0", 1, 30, 0), (child.Role, child.Name, child.Level, child.SizeOfSet, child.PositionInSet));
        Assert.Equal(
            AccessibilityStates.Expandable | AccessibilityStates.Expanded | AccessibilityStates.Selected,
            ancestor.States & (AccessibilityStates.Expandable | AccessibilityStates.Expanded | AccessibilityStates.Selected)
        );
    }

    /// <summary>
    /// A tree's items can be selected, and are Selectable, only when the tree has a selection mode: the items of a tree that selects
    /// nothing have no selected state, a made row and an ancestor written from its text alike (design §4.4.1, "The state that can be
    /// selected"; WinUI's ListViewBase_Partial_Selection.cpp lines 599 to 607).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree, then a tree that selects nothing, each with b (30 children) and its first child b0 (30 children) open.
    ///
    /// Steps:
    /// - Read row a's states; scroll to 400 (b's row is far above the rows made); read the first outline node's states.
    ///
    /// Expected:
    /// - Single: a Selectable; b's node Selectable. None: neither has Selectable or Selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ItemsAreSelectable_OnlyWhenTheTreeSelects()
    {
        var read = new List<(SemanticsStates Row, AccessibilityStates Ancestor)>();
        foreach (SelectionMode mode in new[] { SelectionMode.Single, SelectionMode.None })
        {
            await using Scene scene = await Scene.StartAsync(
                mode,
                open: ["b", "b0"],
                focusFirst: false,
                more: [("b0", [.. Enumerable.Range(0, 30).Select(i => $"b0-{i}")])]
            );
            SemanticsStates row = scene.App.AccessibilityOf(scene.Row("a")).States;
            scene.ScrollTo(400);
            AccessibilityNode ancestor = scene.App.AccessibilityTree().Find(scene.Box.Node)!.Outline[0];
            read.Add((row, ancestor.States & (AccessibilityStates.Selectable | AccessibilityStates.Selected)));
        }

        Assert.Equal([(SemanticsStates.Selectable, AccessibilityStates.Selectable), (SemanticsStates.None, AccessibilityStates.None)], read);
    }

    /// <summary>
    /// Assistive technology's Expand and Collapse on a row open and close its node.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree, nothing open.
    ///
    /// Steps:
    /// - Call the Expand handler of a's row; read the open nodes. Call its Collapse handler; read them.
    ///
    /// Expected:
    /// - {a}; {}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AssistiveExpandAndCollapse_OpenAndCloseTheNode()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, focusFirst: false);

        scene.App.Tree.AccessibilityHandlersOf(scene.Row("a").Node)!.Expand!();
        _ = scene.App.PumpAndSettle();
        string opened = scene.OpenText();
        scene.App.Tree.AccessibilityHandlersOf(scene.Row("a").Node)!.Collapse!();
        _ = scene.App.PumpAndSettle();

        Assert.Equal("{a}", opened);
        Assert.Equal("{}", scene.OpenText());
    }

    /// <summary>
    /// A press on the disclosure a row's look marks opens or closes its node and selects nothing: the mouse at the down, a touch at
    /// the click; the disclosure is left out of the accessibility tree. On a leaf the press is the row's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree whose rows have a 20 × 20 disclosure at their start, nothing open, nothing focused.
    ///
    /// Steps:
    /// - Press a's disclosure with the mouse; read the open nodes, the selection, and the focused row. Touch it down and up; read the
    ///   open nodes and the selection. Press c's disclosure; read the selection. Read the accessibility of a's disclosure.
    ///
    /// Expected:
    /// - {a}, [], a; {}, []; [c]; excluded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disclosure_PressOpensAndCloses_SelectsNothing()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, disclosures: true);

        scene.App.Pointer.Click(scene.Disclosure("a"));
        _ = scene.App.PumpAndSettle();
        (string, string, string) mouse = (scene.OpenText(), scene.SelectionText(), scene.FocusedText());
        Rect rect = scene.App.Frames.WindowBox(scene.Disclosure("a").Node);
        scene.Touch(PointerInputKind.Down, (int)rect.X + 5, (int)rect.Y + 5);
        string touchDown = scene.OpenText();
        scene.Touch(PointerInputKind.Up, (int)rect.X + 5, (int)rect.Y + 5);
        (string, string) touched = (scene.OpenText(), scene.SelectionText());
        scene.App.Pointer.Click(scene.Disclosure("c"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("{a}", "[]", "a"), mouse);
        Assert.Equal("{a}", touchDown);
        Assert.Equal(("{}", "[]"), touched);
        Assert.Equal("[c]", scene.SelectionText());
        Assert.Null(scene.App.AccessibilityTree().Find(scene.Disclosure("a").Node));
    }

    /// <summary>
    /// The mouse's left button opens a node at the down of a press on its disclosure, before the up; a right press on the disclosure
    /// is the row's, which selects it and focuses it (round 1's question 9); a pen opens or closes at the click, as a touch does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree whose rows have a 20 × 20 disclosure at their start, nothing open, nothing focused.
    ///
    /// Steps:
    /// - Mouse down on a's disclosure; read the open nodes; mouse up. Right down and up on b's disclosure; read the open nodes, the
    ///   selection, and the focused row. Pen down on a's disclosure; read the open nodes; pen up; read the open nodes and the
    ///   selection.
    ///
    /// Expected:
    /// - {a}. {a}, [b], b. {a}; {}, [b].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disclosure_MouseAtTheDown_RightPressIsTheRows_PenAtTheClick()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, focusFirst: false, disclosures: true);
        Rect a = scene.App.Frames.WindowBox(scene.Disclosure("a").Node);

        scene.Press(PointerInputKind.Down, (int)a.X + 5, (int)a.Y + 5, PointerType.Mouse, PointerButton.Left);
        string down = scene.OpenText();
        scene.Press(PointerInputKind.Up, (int)a.X + 5, (int)a.Y + 5, PointerType.Mouse, PointerButton.Left);
        Rect b = scene.App.Frames.WindowBox(scene.Disclosure("b").Node);
        scene.Press(PointerInputKind.Down, (int)b.X + 5, (int)b.Y + 5, PointerType.Mouse, PointerButton.Right);
        scene.Press(PointerInputKind.Up, (int)b.X + 5, (int)b.Y + 5, PointerType.Mouse, PointerButton.Right);
        (string, string, string) right = (scene.OpenText(), scene.SelectionText(), scene.FocusedText());
        scene.Press(PointerInputKind.Down, (int)a.X + 5, (int)a.Y + 5, PointerType.Pen, PointerButton.Left);
        string penDown = scene.OpenText();
        scene.Press(PointerInputKind.Up, (int)a.X + 5, (int)a.Y + 5, PointerType.Pen, PointerButton.Left);

        Assert.Equal("{a}", down);
        Assert.Equal(("{a}", "[b]", "b"), right);
        Assert.Equal("{a}", penDown);
        Assert.Equal(("{}", "[b]"), (scene.OpenText(), scene.SelectionText()));
    }

    /// <summary>
    /// A double click on a node with children opens or closes it when nothing invokes it, and invokes it when the tree has OnInvoke.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with no OnInvoke; another with OnInvoke.
    ///
    /// Steps:
    /// - Double click a, then double click it again; read the open nodes after each. In the other, double click a; read the open
    ///   nodes and the keys invoked.
    ///
    /// Expected:
    /// - {a}, {}; {}, [a].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DoubleClick_TogglesWithoutOnInvoke_InvokesWithIt()
    {
        string[] seen = new string[2];
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Single, focusFirst: false))
        {
            scene.DoubleClick("a");
            seen[0] = scene.OpenText();
            scene.DoubleClick("a");
            seen[1] = scene.OpenText();
        }

        List<string> invoked = [];
        await using Scene other = await Scene.StartAsync(
            SelectionMode.Single,
            focusFirst: false,
            options: new TreeOptions<string, string> { OnInvoke = invoked.Add }
        );
        other.DoubleClick("a");

        Assert.Equal(["{a}", "{}"], seen);
        Assert.Equal("{}", other.OpenText());
        Assert.Equal(["a"], invoked);
    }

    /// <summary>
    /// With linked checks, checking a node checks every node read below it, a child's change makes its ancestors mixed, and all the
    /// children checked make the parent checked; the set holds the checked nodes (design §13.1, round 1's question 13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with checks, a and a1 open, a focused.
    ///
    /// Steps:
    /// - Space on a; read the set and the checks of a, a1, a1x. Down, Down (a1x); Space; read the checks of a1x, a1, a and the set.
    ///   Space again on a1x; read the check of a.
    ///
    /// Expected:
    /// - {a a1 a1x a1y a2 a3}, all checked. a1x unchecked, a1 mixed, a mixed, {a1y a2 a3}. a checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_Linked_ParentSetsChildren_ChildrenSetAncestors()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, open: ["a", "a1"], checks: true);

        _ = scene.App.Keyboard.Press(Key.Space);
        _ = scene.App.PumpAndSettle();
        string all = scene.CheckedText();
        string states = scene.ChecksOf("a", "a1", "a1x");
        _ = scene.Keys((Key.Down, KeyModifiers.None), (Key.Down, KeyModifiers.None), (Key.Space, KeyModifiers.None));
        string mixed = scene.ChecksOf("a1x", "a1", "a");
        string after = scene.CheckedText();
        _ = scene.Keys((Key.Space, KeyModifiers.None));

        Assert.Equal("{a a1 a1x a1y a2 a3}", all);
        Assert.Equal("Checked Checked Checked", states);
        Assert.Equal("Unchecked Mixed Mixed", mixed);
        Assert.Equal("{a1y a2 a3}", after);
        Assert.Equal("Checked", scene.ChecksOf("a"));
        Assert.Equal("[]", scene.SelectionText());
    }

    /// <summary>
    /// Space on a mixed node, and assistive technology's click on its check box, check the node and every node read below it
    /// (design §13.1, question 43: WinUI's tree, where Space on a node that is not selected checks it).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with checks whose rows have a check box after a 20 × 20 disclosure, a and a1 open, a focused, only a1x
    ///   checked.
    ///
    /// Steps:
    /// - Read the checks of a and a1. Space; read the set and the checks of a and a1. Write the set {a1x} again; assistive
    ///   technology's click on a's check box; read the set.
    ///
    /// Expected:
    /// - Mixed Mixed. {a a1 a1x a1y a2 a3}, Checked Checked. {a a1 a1x a1y a2 a3}.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_MixedNode_SpaceAndClick_CheckEveryNodeRead()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, open: ["a", "a1"], checks: true, disclosures: true);
        scene.Checked!.Set(new HashSet<string> { "a1x" });
        _ = scene.App.PumpAndSettle();
        string before = scene.ChecksOf("a", "a1");

        _ = scene.Keys((Key.Space, KeyModifiers.None));
        string spaced = scene.CheckedText();
        string states = scene.ChecksOf("a", "a1");
        scene.Checked.Set(new HashSet<string> { "a1x" });
        _ = scene.App.PumpAndSettle();
        scene.App.Input.ClickFromKey(scene.CheckBox("a").Node, TimeSpan.Zero);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("Mixed Mixed", before);
        Assert.Equal("{a a1 a1x a1y a2 a3}", spaced);
        Assert.Equal("Checked Checked", states);
        Assert.Equal("{a a1 a1x a1y a2 a3}", scene.CheckedText());
    }

    /// <summary>
    /// Space toggles the check and selects nothing; Control and Space still select.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with checks, a focused.
    ///
    /// Steps:
    /// - Space; read the selection and the check of a. Ctrl+Space; read them.
    ///
    /// Expected:
    /// - [], Checked; [a], Checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Space_TogglesTheCheck_ControlSpaceSelects()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Multiple, checks: true);

        string[] seen = scene.Keys((Key.Space, KeyModifiers.None), (Key.Space, KeyModifiers.Control));

        Assert.Equal(["a [] {}", "a [a] {}"], seen);
        Assert.Equal("Checked", scene.ChecksOf("a"));
    }

    /// <summary>
    /// Without linked checks, each node's check is its own and is never mixed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with checks not linked, a open, a focused.
    ///
    /// Steps:
    /// - Space on a; Down; Space on a1; Space on a1 again; read the set and the checks of a and a1.
    ///
    /// Expected:
    /// - {a}, Checked Unchecked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_NotLinked_EachNodeItsOwn()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["a"], checks: true, linked: false);

        _ = scene.Keys((Key.Space, KeyModifiers.None), (Key.Down, KeyModifiers.None), (Key.Space, KeyModifiers.None), (Key.Space, KeyModifiers.None));

        Assert.Equal("{a}", scene.CheckedText());
        Assert.Equal("Checked Unchecked", scene.ChecksOf("a", "a1"));
    }

    /// <summary>
    /// The children of a checked node read for the first time take its check (design §13.1, round 3's question 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with checks, b checked by the set before its children were read.
    ///
    /// Steps:
    /// - Open b; read whether b0 and b29 are in the set and the check of b.
    ///
    /// Expected:
    /// - Both in the set; Checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_ChildrenReadLater_TakeTheParentsCheck()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, checks: true, focusFirst: false);
        scene.Checked!.Set(new HashSet<string> { "b" });
        _ = scene.App.PumpAndSettle();

        scene.Expanded.Set(new HashSet<string> { "b" });
        _ = scene.App.PumpAndSettle();

        Assert.True(scene.Checked.Get().Contains("b0") && scene.Checked.Get().Contains("b29"));
        Assert.Equal("Checked", scene.ChecksOf("b"));
    }

    /// <summary>
    /// The linked checks skip the nodes that cannot be chosen, as Ant Design's tree (rc-tree v5.13.1's conductUtil.ts): a toggle sets
    /// and clears only the descendants that can be chosen, through nodes that can, and a parent counts only its children that can be
    /// chosen; a node that cannot, or whose children all cannot, has its own key's check, and a checked node that cannot be chosen
    /// keeps its check when its parent is cleared.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with checks, a and a1 open, a focused: with a1 not enabled and nothing checked; with a1, a2, and a3 not
    ///   enabled and nothing checked; with a2 not enabled and a, a1, a1x, a1y, a2, and a3 checked.
    ///
    /// Steps:
    /// - Space on a; read the set and a's check.
    ///
    /// Expected:
    /// - {a a2 a3} and Checked (a1's children kept, as a1 is); {a} and Checked; {a2} and Unchecked.
    /// </remarks>
    /// <param name="disabled">The nodes that cannot be chosen.</param>
    /// <param name="before">The keys checked at the start.</param>
    /// <param name="after">The set after the toggle of a.</param>
    /// <param name="parent">a's check after the toggle.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("a1", "", "{a a2 a3}", "Checked")]
    [InlineData("a1 a2 a3", "", "{a}", "Checked")]
    [InlineData("a2", "a a1 a1x a1y a2 a3", "{a2}", "Unchecked")]
    public async Task Checks_Linked_SkipTheNodesThatCannotBeChosen(string disabled, string before, string after, string parent)
    {
        HashSet<string> off = [.. disabled.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Multiple,
            open: ["a", "a1"],
            checks: true,
            options: new TreeOptions<string, string> { IsEnabled = k => !off.Contains(k) }
        );
        scene.Checked!.Set(new HashSet<string>(before.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        _ = scene.App.PumpAndSettle();

        _ = scene.Keys((Key.Space, KeyModifiers.None));

        Assert.Equal(after, scene.CheckedText());
        Assert.Equal(parent, scene.ChecksOf("a"));
    }

    /// <summary>
    /// The children of a checked node read for the first time take its check only when they can be chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with checks, b5 not enabled, b checked by the set before its children were read.
    ///
    /// Steps:
    /// - Open b; read whether b0 and b5 are in the set and the check of b.
    ///
    /// Expected:
    /// - b0 in the set, b5 not; Checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_ChildrenReadLater_ThatCannotBeChosen_StayUnchecked()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            checks: true,
            focusFirst: false,
            options: new TreeOptions<string, string> { IsEnabled = static k => k != "b5" }
        );
        scene.Checked!.Set(new HashSet<string> { "b" });
        _ = scene.App.PumpAndSettle();

        scene.Expanded.Set(new HashSet<string> { "b" });
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false), (scene.Checked.Get().Contains("b0"), scene.Checked.Get().Contains("b5")));
        Assert.Equal("Checked", scene.ChecksOf("b"));
    }

    /// <summary>
    /// A checked node that cannot be chosen passes its check to none of its children read for the first time (rc-tree v5.13.1's
    /// conductUtil.ts, lines 47 to 53: only a node that can be chosen fills its children).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with checks, b not enabled, b checked by the set before its children were read.
    ///
    /// Steps:
    /// - Open b; read the set and the check of b.
    ///
    /// Expected:
    /// - {b}; Checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_ChildrenReadLater_UnderAParentThatCannotBeChosen_StayUnchecked()
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Single,
            checks: true,
            focusFirst: false,
            options: new TreeOptions<string, string> { IsEnabled = static k => k != "b" }
        );
        scene.Checked!.Set(new HashSet<string> { "b" });
        _ = scene.App.PumpAndSettle();

        scene.Expanded.Set(new HashSet<string> { "b" });
        _ = scene.App.PumpAndSettle();

        Assert.Equal("{b}", scene.CheckedText());
        Assert.Equal("Checked", scene.ChecksOf("b"));
    }

    /// <summary>
    /// A parent that cannot be chosen has its own key's check, whatever its children's: it does not count them (rc-tree v5.13.1's
    /// conductUtil.ts, lines 58 to 89, which skip such a parent).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with checks, a and a1 open, a not enabled: with a1, a1x, a1y, a2, and a3 checked and a not; with a checked
    ///   and none of its children.
    ///
    /// Steps:
    /// - Read a's check.
    ///
    /// Expected:
    /// - Unchecked; Checked.
    /// </remarks>
    /// <param name="before">The keys checked.</param>
    /// <param name="parent">a's check.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("a1 a1x a1y a2 a3", "Unchecked")]
    [InlineData("a", "Checked")]
    public async Task Checks_AParentThatCannotBeChosen_HasItsOwnKeysCheck(string before, string parent)
    {
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Multiple,
            open: ["a", "a1"],
            checks: true,
            options: new TreeOptions<string, string> { IsEnabled = static k => k != "a" }
        );
        scene.Checked!.Set(new HashSet<string>(before.Split(' ')));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(parent, scene.ChecksOf("a"));
    }

    // Closed, b open, closed: the open sets a test gives in turn.
    private static readonly string[][] ClosedOpenClosed =
    [
        [],
        ["b"],
        [],
    ];

    /// <summary>
    /// With linked checks, the tree follows whether each node can be chosen node by node: opening a node for the first time asks
    /// about its children once more than the rows made ask, and closing or opening a node read before asks no more than the rows do.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two single trees with checks, linked and not, whose functions of the nodes that can be chosen count their calls, with nothing
    ///   open and nothing checked.
    ///
    /// Steps:
    /// - In each, open b; read the calls since the start. Close b, open it again, close it; read the calls since b was opened.
    ///
    /// Expected:
    /// - The linked tree's calls at the open are the other's and 30 (b's children); after it, the same as the other's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_Linked_AskWhetherNodesCanBeChosen_NodeByNode()
    {
        (int Open, int After) linked = await CallsAsync(linked: true);
        (int Open, int After) unlinked = await CallsAsync(linked: false);

        Assert.Equal((unlinked.Open + 30, unlinked.After), linked);

        static async Task<(int Open, int After)> CallsAsync(bool linked)
        {
            int calls = 0;
            await using Scene scene = await Scene.StartAsync(
                SelectionMode.Single,
                checks: true,
                linked: linked,
                focusFirst: false,
                options: new TreeOptions<string, string>
                {
                    IsEnabled = _ =>
                    {
                        calls++;
                        return true;
                    },
                }
            );
            int start = calls;
            scene.Expanded.Set(new HashSet<string> { "b" });
            _ = scene.App.PumpAndSettle();
            int opened = calls;
            foreach (string[] open in ClosedOpenClosed)
            {
                scene.Expanded.Set(new HashSet<string>(open));
                _ = scene.App.PumpAndSettle();
            }

            return (opened - start, calls - opened);
        }
    }

    /// <summary>
    /// A parent's check follows a change of which children can be chosen, when the app's function reads a signal: the worked-out
    /// checks are not kept from before the change. The set is not written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A multiple tree with checks, a open, a1, a1x, and a1y checked, whose function of the nodes that can be chosen reads a signal
    ///   of the nodes that cannot, empty.
    ///
    /// Steps:
    /// - Read a's check; write {a2 a3} to the signal; read a's check and the set; write {} again; read a's check.
    ///
    /// Expected:
    /// - Mixed; Checked and {a1 a1x a1y}; Mixed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Checks_Linked_FollowTheNodesThatCanBeChosen()
    {
        var off = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        await using Scene scene = await Scene.StartAsync(
            SelectionMode.Multiple,
            open: ["a"],
            checks: true,
            options: new TreeOptions<string, string> { IsEnabled = k => !off.Get().Contains(k) }
        );
        scene.Checked!.Set(new HashSet<string> { "a1", "a1x", "a1y" });
        _ = scene.App.PumpAndSettle();
        string mixed = scene.ChecksOf("a");

        off.Set(new HashSet<string> { "a2", "a3" });
        _ = scene.App.PumpAndSettle();
        (string, string) changed = (scene.ChecksOf("a"), scene.CheckedText());
        off.Set(new HashSet<string>());
        _ = scene.App.PumpAndSettle();

        Assert.Equal("Mixed", mixed);
        Assert.Equal(("Checked", "{a1 a1x a1y}"), changed);
        Assert.Equal("Mixed", scene.ChecksOf("a"));
    }

    /// <summary>
    /// The check box a row's look marks is a check box to assistive technology, named by the item's text and mixed when the node is;
    /// its click toggles the check, and a press on it selects nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree with checks whose rows have a check box after a 20 × 20 disclosure, a open, a1 checked.
    ///
    /// Steps:
    /// - Read the information of a's check box. Assistive technology's click on a2's check box; read the set. Click a3's check box
    ///   with the mouse; read the set and the selection.
    ///
    /// Expected:
    /// - CheckBox "a", mixed. {a1 a2}. {a a1 a2 a3}, [].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CheckBox_Accessibility_AndClicks()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, open: ["a"], checks: true, disclosures: true, focusFirst: false);
        scene.Checked!.Set(new HashSet<string> { "a1" });
        _ = scene.App.PumpAndSettle();

        AccessibilityNodeInfo box = scene.App.AccessibilityOf(scene.CheckBox("a"));
        scene.App.Input.ClickFromKey(scene.CheckBox("a2").Node, TimeSpan.Zero);
        _ = scene.App.PumpAndSettle();
        string assistive = scene.CheckedText();
        scene.App.Pointer.Click(scene.CheckBox("a3"));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((SemanticsRole.CheckBox, "a", SemanticsStates.Mixed), (box.Role, box.Name, box.States));
        Assert.Equal("{a1 a2}", assistive);
        Assert.Equal("{a a1 a2 a3}", scene.CheckedText());
        Assert.Equal("[]", scene.SelectionText());
    }

    /// <summary>
    /// The marks are made in a tree's row only, and a check box in a tree that has checks only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scope with no tree's row; a tree with no checks whose look marks a check box.
    ///
    /// Steps:
    /// - Mark a disclosure and a check box outside a tree. Start the tree.
    ///
    /// Expected:
    /// - InvalidOperationException for each; the tree's start reports one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Marks_OutsideATreesRow_Throw()
    {
        Exception? disclosure = null;
        Exception? check = null;
        await using (
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                Element box = Box();
                disclosure = Record.Exception(() => box.TreeDisclosure());
                check = Record.Exception(() => box.TreeCheck());
                return box;
            })
        )
        {
            Assert.IsType<InvalidOperationException>(disclosure);
            Assert.IsType<InvalidOperationException>(check);
        }

        Exception? noChecks = await Record.ExceptionAsync(async () =>
        {
            await using Scene scene = await Scene.StartAsync(SelectionMode.Single, focusFirst: false, checkBoxWithoutChecks: true);
        });

        Assert.All(Assert.IsType<AggregateException>(noChecks).InnerExceptions, e => Assert.IsType<InvalidOperationException>(e));
    }

    /// <summary>
    /// With StickyAncestors, the open ancestors of the row at the viewport's start stay made over the rows while their descendants
    /// scroll; without it they are not made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two single trees with b open, one with StickyAncestors.
    ///
    /// Steps:
    /// - Scroll each to 400; read whether b's row is made, and where it is drawn in the sticky one.
    ///
    /// Expected:
    /// - Made, at the tree's top; not made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StickyAncestors_StayAtTheTop()
    {
        bool plain;
        await using (Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["b"], focusFirst: false))
        {
            scene.ScrollTo(400);
            plain = scene.HasRow("b");
        }

        await using Scene sticky = await Scene.StartAsync(
            SelectionMode.Single,
            open: ["b"],
            focusFirst: false,
            options: new TreeOptions<string, string> { StickyAncestors = true }
        );
        sticky.ScrollTo(400);

        Assert.False(plain);
        Assert.True(sticky.HasRow("b"));
        Assert.Equal(sticky.App.Tree.Nodes.GetRef(sticky.Box.Node).Layout.Rect.Y, sticky.App.Frames.WindowBox(sticky.Row("b").Node).Y);
    }

    /// <summary>
    /// A node that moves to another level gets a row of its own with its new level.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree with a and a1 open.
    ///
    /// Steps:
    /// - Move a2 from a's children to a1's in one batch, the roots unchanged (the node stays in the tree between the two writes);
    ///   read the level its row's look got, the level assistive technology reads, and whether the row is the one made before.
    /// - Move it to the roots in one batch; read the same.
    ///
    /// Expected:
    /// - 3, 3, and a new row; then 1, 1, and a new row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NodeMovedToAnotherLevel_GetsARowOfItsLevel()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Single, open: ["a", "a1"], focusFirst: false);
        NodeHandle first = scene.Row("a2").Node;

        ReactiveRuntime.Batch(() =>
        {
            scene.Children["a"].Set(["a1", "a3"]);
            scene.Children["a1"].Set(["a1x", "a1y", "a2"]);
        });
        _ = scene.App.PumpAndSettle();
        NodeHandle second = scene.Row("a2").Node;

        Assert.Equal(3, scene.LevelOf("a2"));
        Assert.Equal(3, scene.App.AccessibilityOf(scene.Row("a2")).Level);
        Assert.NotEqual(first, second);

        ReactiveRuntime.Batch(() =>
        {
            scene.Children["a1"].Set(["a1x", "a1y"]);
            scene.Roots.Set(["a", "a2", "b", "c"]);
        });
        _ = scene.App.PumpAndSettle();

        Assert.Equal(1, scene.LevelOf("a2"));
        Assert.Equal(1, scene.App.AccessibilityOf(scene.Row("a2")).Level);
        Assert.NotEqual(second, scene.Row("a2").Node);
    }

    /// <summary>
    /// Moving with the arrows among the rows made, the right arrow to an open node's first child and the left arrow back to its
    /// parent, and typing allocate nothing in the steady state (design §13.1, what the implementation PRs measure).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree with TextOf, a and a1 open, a focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Right (to a1), Down (a1x), Shift+Down (a1y),
    ///   Left (a1), Up (a) by the iteration's number, each settled; read the focused row. Then 1,000 of typing "a2" or "a1" by the
    ///   iteration's number and pumping 2 s.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_KeysAndTyping_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, open: ["a", "a1"]);

        void Step(int i)
        {
            (Key key, KeyModifiers modifiers) = (((i % 5) + 5) % 5) switch
            {
                0 => (Key.Right, KeyModifiers.None),
                1 => (Key.Down, KeyModifiers.None),
                2 => (Key.Down, KeyModifiers.Shift),
                3 => (Key.Left, KeyModifiers.None),
                _ => (Key.Up, KeyModifiers.None),
            };
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
        }

        void Typing(int i)
        {
            _ = scene.App.Input.Handle(new TextInput("a", scene.App.Time.Elapsed));
            _ = scene.App.Input.Handle(new TextInput((i & 1) == 0 ? "2" : "1", scene.App.Time.Elapsed));
            scene.App.Pump(TimeSpan.FromSeconds(2));
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        string start = scene.FocusedText();
        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        for (int i = 0; i < 100; i++)
        {
            Typing(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Typing);
        Assert.Equal("a", start);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<string, Element> _disclosures = [];
        private readonly Dictionary<string, Element> _checkBoxes = [];
        private readonly Dictionary<string, IReadOnlySignal<CheckState>> _checks = [];
        private readonly Dictionary<string, int> _levels = [];
        private readonly Dictionary<NodeHandle, string> _names = [];
        private readonly List<string> _read = [];
        private bool _disclosure;
        private bool _checkBoxWithoutChecks;

        private Scene(SelectionModel<string> selection) => Selection = selection;

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Roots { get; } = Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]);

        public Dictionary<string, Signal<IReadOnlyList<string>>> Children { get; } = [];

        public Signal<IReadOnlySet<string>> Expanded { get; } = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());

        public Signal<IReadOnlySet<string>>? Checked { get; private set; }

        public SelectionModel<string> Selection { get; }

        public Element Box { get; private set; }

        public static async Task<Scene> StartAsync(
            SelectionMode mode,
            string[]? open = null,
            bool focusFirst = true,
            string? focus = null,
            TreeOptions<string, string>? options = null,
            bool checks = false,
            bool linked = true,
            bool disclosures = false,
            bool checkBoxWithoutChecks = false,
            (string Parent, string[] Children)[]? more = null
        )
        {
            var scene = new Scene(new SelectionModel<string>(mode)) { _disclosure = disclosures, _checkBoxWithoutChecks = checkBoxWithoutChecks };
            scene.Children["a"] = Signal.Create<IReadOnlyList<string>>(["a1", "a2", "a3"]);
            scene.Children["a1"] = Signal.Create<IReadOnlyList<string>>(["a1x", "a1y"]);
            scene.Children["b"] = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 30).Select(i => $"b{i}")]);
            foreach ((string parent, string[] children) in more ?? [])
            {
                scene.Children[parent] = Signal.Create<IReadOnlyList<string>>(children);
            }

            scene.Expanded.Set(new HashSet<string>(open ?? []));
            options ??= new TreeOptions<string, string>();
            if (checks)
            {
                scene.Checked = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
                options = options with { Checked = scene.Checked, LinkChecks = linked };
            }

            scene.App = await HeadlessApp.StartAsync(() =>
            {
                Element before = Box().Width(50).Height(20).Focusable();
                scene.Box = Tree(
                        scene.Roots,
                        s => s,
                        scene.ChildrenOf,
                        s => scene.Children.ContainsKey(s),
                        scene.Expanded,
                        scene.Selection,
                        s => s,
                        scene.MakeRow,
                        options
                    )
                    .Width(200)
                    .Height(200);
                Element after = Box().Width(50).Height(20).Focusable();
                return Column(before, scene.Box, after);
            });
            _ = scene.App.PumpAndSettle();
            if (focusFirst)
            {
                _ = scene.App.Focus(scene.Row(focus ?? "a"));
                _ = scene.App.PumpAndSettle();
            }

            return scene;
        }

        // The focused row, the selection, and the open nodes, after each key.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i].Key, keys[i].Modifiers);
                _ = App.PumpAndSettle();
                seen[i] = $"{FocusedText()} {SelectionText()} {OpenText()}";
            }

            return seen;
        }

        // Types * as Windows sends it: the key, with its character, and the character's text only when no handler stopped the key
        // (a stopped key makes no WM_CHAR, design §4.9).
        public void Star(KeyModifiers modifiers, Key key)
        {
            if (!App.Input.Handle(new KeyInput(KeyEventKind.Down, key, PhysicalKey.None, new System.Text.Rune('*'), modifiers, false, TimeSpan.Zero)))
            {
                _ = App.Input.Handle(new TextInput("*", App.Time.Elapsed));
            }

            _ = App.Input.Handle(new KeyInput(KeyEventKind.Up, key, PhysicalKey.None, default, modifiers, false, TimeSpan.Zero));
            _ = App.PumpAndSettle();
        }

        public void DoubleClick(string item)
        {
            Rect box = App.Frames.WindowBox(Row(item).Node);
            int x = (int)(box.X + 100);
            int y = (int)(box.Y + 10);
            for (int click = 1; click <= 2; click++)
            {
                App.Input.Handle(
                    new PointerInput(
                        PointerInputKind.Down,
                        x,
                        y,
                        PointerButton.Left,
                        PointerButtons.Left,
                        KeyModifiers.None,
                        click,
                        TimeSpan.Zero,
                        PointerType.Mouse
                    )
                );
                App.Input.Handle(
                    new PointerInput(
                        PointerInputKind.Up,
                        x,
                        y,
                        PointerButton.Left,
                        PointerButtons.None,
                        KeyModifiers.None,
                        click,
                        TimeSpan.Zero,
                        PointerType.Mouse
                    )
                );
                _ = App.PumpAndSettle();
            }
        }

        public void Touch(PointerInputKind kind, int x, int y) => Press(kind, x, y, PointerType.Touch, PointerButton.Left);

        public void Press(PointerInputKind kind, int x, int y, PointerType type, PointerButton button)
        {
            PointerButtons held = button == PointerButton.Right ? PointerButtons.Right : PointerButtons.Left;
            App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    button,
                    kind == PointerInputKind.Down ? held : PointerButtons.None,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    type
                )
            );
            _ = App.PumpAndSettle();
        }

        public void ScrollTo(float offset)
        {
            App.Tree.ScrollStateOf(Box.Node)!.ScrollTo(new Vector2(0, offset));
            _ = App.PumpAndSettle();
        }

        public string FocusedText() => _names.TryGetValue(App.Tree.MainWindow.Focus.Focused, out string? name) ? name : "other";

        public string SelectionText() => "[" + string.Join(' ', Selection.SelectedKeys(AllKeys(), s => s)) + "]";

        public string OpenText() => "{" + string.Join(' ', AllKeys().Where(Expanded.Get().Contains)) + "}";

        public string CheckedText() => "{" + string.Join(' ', AllKeys().Where(Checked!.Get().Contains)) + "}";

        public string ChecksOf(params string[] items) => string.Join(' ', items.Select(i => _checks[i].Get().ToString()));

        // The rows made, in the order of their positions.
        public string ShownText() =>
            string.Join(
                ' ',
                _rows.Where(r => App.Tree.Nodes.IsAlive(r.Value.Node)).OrderBy(r => App.Frames.WindowBox(r.Value.Node).Y).Select(r => r.Key)
            );

        public string ReadText() => string.Join(' ', _read);

        public string NameOf(AccessibilityNode node) => _names.TryGetValue(node.Node, out string? name) ? name : node.Name ?? "?";

        public Element Row(string item) => _rows[item];

        public Element Disclosure(string item) => _disclosures[item];

        public Element CheckBox(string item) => _checkBoxes[item];

        public int LevelOf(string item) => _levels[item];

        public bool HasRow(string item) => _rows.TryGetValue(item, out Element row) && App.Tree.Nodes.IsAlive(row.Node);

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // Every key in a fixed order: the roots, each followed by its children's keys, depth first.
        private List<string> AllKeys()
        {
            List<string> keys = [];
            void Add(string key)
            {
                keys.Add(key);
                if (Children.TryGetValue(key, out Signal<IReadOnlyList<string>>? kids))
                {
                    foreach (string kid in kids.Get())
                    {
                        Add(kid);
                    }
                }
            }

            foreach (string root in Roots.Get())
            {
                Add(root);
            }

            return keys;
        }

        private IReadOnlySignal<IReadOnlyList<string>> ChildrenOf(string item)
        {
            _read.Add(item);
            return Children.TryGetValue(item, out Signal<IReadOnlyList<string>>? kids) ? kids : Signal.Create<IReadOnlyList<string>>([]);
        }

        // No text: a text needs HarfBuzz, which the headless tests on Linux and macOS do not load.
        private Element MakeRow(TreeRowLook<string> look)
        {
            string name = look.Item.Get();
            _levels[name] = look.Level;
            if (look.Check is { } check)
            {
                _checks[name] = check;
            }

            Element row;
            if (_disclosure || _checkBoxWithoutChecks)
            {
                Element disclosure = Box().Width(20).Height(20);
                Element checkBox = Box().Width(20).Height(20);
                if (_disclosure)
                {
                    _ = disclosure.TreeDisclosure();
                }

                if (look.Check is not null || _checkBoxWithoutChecks)
                {
                    _ = checkBox.TreeCheck();
                }

                _disclosures[name] = disclosure;
                _checkBoxes[name] = checkBox;
                row = Elements.Row(disclosure, checkBox).Width(200).Height(20);
            }
            else
            {
                row = Box().Width(200).Height(20);
            }

            _rows[name] = row;
            _names[row.Node] = name;
            return row;
        }
    }
}
