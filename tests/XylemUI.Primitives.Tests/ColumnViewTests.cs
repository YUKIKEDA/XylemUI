using System.Globalization;
using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The column view (row B4, implementation PR 9, design §13.1, "The list and data group", "Column view") over a headless window of
// 800 × 600: the columns the path shows, the keys across the columns, the path a gone key cuts, Tab, typing, and the roles. The roots
// are a, b, and c; a has a1, a2, and a3, a1 has a1x and a1y, b has b0 to b29, and c has none. Each row is a 200 × 20 box with no text,
// and each column is 200 wide in a view of 400 × 200, between two focusable 50 × 20 boxes.
public sealed class ColumnViewTests
{
    /// <summary>
    /// The first column holds the roots, and each node of the path with children shows them in the next column; a shorter path shows
    /// fewer columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1.
    ///
    /// Steps:
    /// - Read the columns; write the path b; read them again; write the path c; read them again.
    ///
    /// Expected:
    /// - a b c | a1 a2 a3 | a1x a1y; then a b c | b0 ... (the rows made); then a b c alone, since c has no children.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_FollowThePath_AChildlessNodeShowsNone()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);

        string first = scene.ColumnsText();
        scene.Path.Set(["b"]);
        _ = scene.App.PumpAndSettle();
        string second = scene.ColumnsText();
        scene.Path.Set(["c"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a b c | a1 a2 a3 | a1x a1y", first);
        Assert.StartsWith("a b c | b0 b1 b2", second, StringComparison.Ordinal);
        Assert.Equal("a b c", scene.ColumnsText());
    }

    /// <summary>
    /// A key is unique only among its siblings: when the path goes from one node to a node of the same key under another parent, the
    /// next column shows the new node's children, not the ones of the node of the same key before (Issue #1595).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The roots a and b; a has a.x, whose child is a.x.1; b has b.x, whose child is b.x.2. An item's key is its last part (a, x,
    ///   1), so that a.x and b.x have the same key x. The path a, x.
    ///
    /// Steps:
    /// - Read the rows column by column; write the path b, x; read them again.
    ///
    /// Expected:
    /// - a b | a.x | a.x.1; then a b | b.x | b.x.2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_TheSameKeyUnderAnotherParent_ShowsItsOwnChildren()
    {
        var children = new Dictionary<string, Signal<IReadOnlyList<string>>>
        {
            ["a"] = Signal.Create<IReadOnlyList<string>>(["a.x"]),
            ["b"] = Signal.Create<IReadOnlyList<string>>(["b.x"]),
            ["a.x"] = Signal.Create<IReadOnlyList<string>>(["a.x.1"]),
            ["b.x"] = Signal.Create<IReadOnlyList<string>>(["b.x.2"]),
        };
        var path = Signal.Create<IReadOnlyList<string>>(["a", "x"]);
        var rows = new Dictionary<string, Element>();
        static string Last(string item) => item[(item.LastIndexOf('.') + 1)..];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ColumnView(
                    Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                    Last,
                    s => children[s],
                    children.ContainsKey,
                    path,
                    Last,
                    look => rows[look.Item.Get()] = Box().Width(100).Height(20),
                    new ColumnViewOptions<string> { ColumnWidth = 100 }
                )
                .Width(400)
                .Height(200)
        );
        _ = app.PumpAndSettle();

        string Columns() =>
            string.Join(
                " | ",
                rows.Where(r => app.Tree.Nodes.IsAlive(r.Value.Node))
                    .GroupBy(r => app.Frames.WindowBox(r.Value.Node).X)
                    .OrderBy(g => g.Key)
                    .Select(g => string.Join(' ', g.OrderBy(r => app.Frames.WindowBox(r.Value.Node).Y).Select(r => r.Key)))
            );

        string before = Columns();
        path.Set(["b", "x"]);
        _ = app.PumpAndSettle();

        Assert.Equal(("a b | a.x | a.x.1", "a b | b.x | b.x.2"), (before, Columns()));
    }

    /// <summary>
    /// A row's IsPathEnd is true while its node is the path's last alone, and follows the path; a column is 220 wide when neither the
    /// app nor a theme gives its width (design §13.1, "列で階層を見せる一覧の値").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Roots a and b, a holding a.x, a.x holding a.x.1; the path a, x; the options with no width.
    ///
    /// Steps:
    /// - Settle; read the rows' IsPathEnd and the second column's start; write the path a.
    ///
    /// Expected:
    /// - a false, b false, a.x true, a.x.1 false; the second column at x 220; after the write, a true and a.x false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task IsPathEnd_IsTheLastNodesAlone_AndTheWidthDefaultsTo220()
    {
        var children = new Dictionary<string, Signal<IReadOnlyList<string>>>
        {
            ["a"] = Signal.Create<IReadOnlyList<string>>(["a.x"]),
            ["a.x"] = Signal.Create<IReadOnlyList<string>>(["a.x.1"]),
        };
        var path = Signal.Create<IReadOnlyList<string>>(["a", "x"]);
        var ends = new Dictionary<string, IReadOnlySignal<bool>>();
        var rows = new Dictionary<string, Element>();
        static string Last(string item) => item[(item.LastIndexOf('.') + 1)..];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ColumnView(
                    Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                    Last,
                    s => children.TryGetValue(s, out Signal<IReadOnlyList<string>>? kids) ? kids : Signal.Create<IReadOnlyList<string>>([]),
                    children.ContainsKey,
                    path,
                    Last,
                    look =>
                    {
                        ends[look.Item.Get()] = look.IsPathEnd!;
                        return rows[look.Item.Get()] = Box().Width(20).Height(20);
                    }
                )
                .Width(800)
                .Height(200)
        );
        _ = app.PumpAndSettle();
        bool[] before = [ends["a"].Get(), ends["b"].Get(), ends["a.x"].Get(), ends["a.x.1"].Get()];
        float second = app.Frames.WindowBox(rows["a.x"].Node).X - app.Frames.WindowBox(rows["a"].Node).X;

        path.Set(["a"]);
        _ = app.PumpAndSettle();

        Assert.Equal([false, false, true, false], before);
        Assert.Equal(220f, second);
        Assert.Equal((true, false), (ends["a"].Get(), ends["a.x"].Get()));
    }

    /// <summary>
    /// The arrows along a column select the node reached and show its children after it; the right arrow moves to the first child and
    /// adds it to the path; the left arrow moves to the parent and takes the child off the path; the right arrow on a node with no
    /// children does nothing (the answer to question 44 asked on Issue #1323, (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty path, a focused.
    ///
    /// Steps:
    /// - Down, Right, Down, Left, Left, End, Right; read the focused row and the path after each.
    ///
    /// Expected:
    /// - b [b]; b0 [b b0]; b1 [b b1]; b [b]; b [b]; c [c]; c [c].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_MoveAlongAndAcrossColumns_ThePathFollows()
    {
        await using Scene scene = await Scene.StartAsync([], focus: "a");

        string[] seen = scene.Keys(Key.Down, Key.Right, Key.Down, Key.Left, Key.Left, Key.End, Key.Right);

        Assert.Equal(["b [b]", "b0 [b b0]", "b1 [b b1]", "b [b]", "b [b]", "c [c]", "c [c]"], seen);
    }

    /// <summary>
    /// A path with a key after a node with no children is cut after the node, where no column follows to cut it (question 47 (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path c, z: c has no children.
    ///
    /// Steps:
    /// - Read the path.
    ///
    /// Expected:
    /// - c.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Path_KeyAfterAChildlessNode_IsCut()
    {
        await using Scene scene = await Scene.StartAsync(["c", "z"]);

        Assert.Equal(["c"], scene.Path.Peek());
    }

    /// <summary>
    /// When the app writes a shorter path, a column past it lets its node go: no row there stays selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1.
    ///
    /// Steps:
    /// - Write the path a; read a1's information.
    ///
    /// Expected:
    /// - a1 is not selected, and the path stays a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Path_WrittenShorter_LetsTheColumnsNodeGo()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);

        scene.Path.Set(["a"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(SemanticsStates.None, scene.App.AccessibilityOf(scene.Row("a1")).States & SemanticsStates.Selected);
        Assert.Equal(["a"], scene.Path.Peek());
    }

    /// <summary>
    /// A path whose key is not a child of the node before it is cut there and written back; so is a path whose node goes from its
    /// parent's children (the answer to question 47 asked on Issue #1323, (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1, a1x.
    ///
    /// Steps:
    /// - Write the path a, zz, a1x; read it; write a, a1, a1x; take a1 out of a's children; read the path and the columns.
    ///
    /// Expected:
    /// - [a]; then [a] and the columns a b c | a2 a3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Path_KeyNotAChild_IsCutAndWrittenBack()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1", "a1x"]);

        scene.Path.Set(["a", "zz", "a1x"]);
        _ = scene.App.PumpAndSettle();
        string cut = scene.PathText();
        scene.Path.Set(["a", "a1", "a1x"]);
        _ = scene.App.PumpAndSettle();
        scene.Children["a"].Set(["a2", "a3"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("[a]", cut);
        Assert.Equal("[a]", scene.PathText());
        Assert.Equal("a b c | a2 a3", scene.ColumnsText());
    }

    /// <summary>
    /// Tab stops once in the view: at the path's last node when no row was focused, and at the row focused last after; Shift+Tab comes
    /// back to it (the answer to question 49 asked on Issue #1323, (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1; the box before the view focused.
    ///
    /// Steps:
    /// - Tab, Tab; Shift+Tab; Left; Tab, Shift+Tab.
    ///
    /// Expected:
    /// - a1, the box after, a1; a; the box after, a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnceInTheView_AtTheRowFocusedLast()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        string[] seen = scene.Keys(
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.Shift),
            (Key.Left, KeyModifiers.None),
            (Key.Tab, KeyModifiers.None),
            (Key.Tab, KeyModifiers.Shift)
        );

        Assert.Equal(["a1 [a a1]", "after [a a1]", "a1 [a a1]", "a [a]", "after [a]", "a [a]"], seen);
    }

    /// <summary>
    /// Once a row was focused, Tab stops in its column also after the app writes a longer path (question 49 (a): the column focused
    /// last comes before the path's last node).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a; a focused, in the first column.
    ///
    /// Steps:
    /// - Focus the box before the view; write the path a, a1; Tab.
    ///
    /// Expected:
    /// - a, in the first column, not a1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_AfterTheAppWritesThePath_StopsInTheColumnFocusedLast()
    {
        await using Scene scene = await Scene.StartAsync(["a"], focus: "a");
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();
        scene.Path.Set(["a", "a1"]);
        _ = scene.App.PumpAndSettle();

        string[] seen = scene.Keys(Key.Tab);

        Assert.Equal(["a [a a1]"], seen);
    }

    /// <summary>
    /// Before any row was focused, Tab stops in the column of the path's last node, also after the app writes the path anew (the review
    /// of PR #1341, B4; question 49 (a)).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An empty path; the box before the view focused.
    ///
    /// Steps:
    /// - Write the path a, a1; Tab.
    ///
    /// Expected:
    /// - a1, in the second column.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_NoRowFocusedYet_StopsAtThePathsLastNode()
    {
        await using Scene scene = await Scene.StartAsync([]);
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();
        scene.Path.Set(["a", "a1"]);
        _ = scene.App.PumpAndSettle();

        string[] seen = scene.Keys(Key.Tab);

        Assert.Equal(["a1 [a a1]"], seen);
    }

    /// <summary>
    /// An arrow along a column of nodes with no children allocates the new path's array alone (question 51 (a), the exception Issue
    /// #1323 records).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path b, b5; b5 focused; 50 steps of Down and Up run first.
    ///
    /// Steps:
    /// - End a background GC in progress; press Down and Up 1,000 times in turn, reading the bytes the thread allocated.
    ///
    /// Expected:
    /// - 40 bytes a step: an array of two string references.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowInAColumn_AllocatesThePathAlone()
    {
        await using Scene scene = await Scene.StartAsync(["b", "b5"], focus: "b5");
        void Step(int i)
        {
            _ = scene.App.Keyboard.Press(i % 2 == 0 ? Key.Down : Key.Up, KeyModifiers.None);
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 50; i++)
        {
            Step(i);
        }

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            Step(i);
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(40.0, bytes / 1_000.0, 1.0);
    }

    /// <summary>
    /// Typing finds a node in the focused column only, and selects it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1; a1 focused.
    ///
    /// Steps:
    /// - Type "a3"; wait 2 s; type "b".
    ///
    /// Expected:
    /// - a3 [a a3]; then a3 [a a3]: b is in the first column, not the focused one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_FindsInTheFocusedColumn()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"], focus: "a1");

        scene.Type("a3");
        string first = scene.State();
        scene.App.Time.Advance(TimeSpan.FromSeconds(2));
        scene.Type("b");

        Assert.Equal("a3 [a a3]", first);
        Assert.Equal("a3 [a a3]", scene.State());
    }

    /// <summary>
    /// Assistive technology reads a tree whose rows are its items, with their level (the column's number), their place among their
    /// siblings, whether they are on the path, and whether they open and are open; each column's items are the children of the node
    /// chosen in the column before, which holds their count, and the roots are the tree's, which holds theirs (design §13.1,
    /// "列をまたぐ a11y の入れ子", question 46; Issue #1445).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1.
    ///
    /// Steps:
    /// - Read the view's role, count, and clipping, and a's, a2's, a1's, a1y's, and b's information and parents.
    ///
    /// Expected:
    /// - Tree, 3 items, not clipping its children, so that AccessKit keeps a column scrolled out with the columns it holds (design
    ///   §4.4.1, Issue #1434); a: level 1, 1 of 3 under the tree, selected, open, holding 3; a2: level 2, 2 of 3 under a, not selected,
    ///   closed (no children: not expandable); a1: level 2 under a, selected, open, holding 2; a1y: level 3, 2 of 2 under a1; b:
    ///   under the tree, expandable, closed, holding none. Before the nesting, every item was the tree's child and no node held a
    ///   count.
    /// - The tree kept by the updates is the one made from scratch.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_EachColumnsItems_AreTheChildrenOfThePathsNode()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);

        AccessibilityTree tree = scene.App.AccessibilityTree();
        AccessibilityNode box = tree.Find(scene.Box.Node)!;
        AccessibilityNodeInfo a = scene.App.AccessibilityOf(scene.Row("a"));
        AccessibilityNodeInfo a2 = scene.App.AccessibilityOf(scene.Row("a2"));
        AccessibilityNodeInfo a1 = scene.App.AccessibilityOf(scene.Row("a1"));
        AccessibilityNodeInfo a1y = scene.App.AccessibilityOf(scene.Row("a1y"));
        AccessibilityNodeInfo b = scene.App.AccessibilityOf(scene.Row("b"));

        Assert.Equal((SemanticsRole.Tree, 3, AccessibilityStates.None), (box.Role, box.SizeOfSet, box.States & AccessibilityStates.ClipsChildren));
        Assert.Equal(
            (SemanticsRole.TreeItem, 1, 1, SemanticsStates.Selected, (bool?)true, 3, "box"),
            (a.Role, a.Level, a.PositionInSet, a.States & SemanticsStates.Selected, a.IsExpanded, a.SizeOfSet, scene.ParentOf("a"))
        );
        Assert.Equal(
            (2, 2, SemanticsStates.None, (bool?)null, "a"),
            (a2.Level, a2.PositionInSet, a2.States & SemanticsStates.Selected, a2.IsExpanded, scene.ParentOf("a2"))
        );
        Assert.Equal(
            (2, SemanticsStates.Selected, (bool?)true, 2, "a"),
            (a1.Level, a1.States & SemanticsStates.Selected, a1.IsExpanded, a1.SizeOfSet, scene.ParentOf("a1"))
        );
        Assert.Equal((3, 2, "a1"), (a1y.Level, a1y.PositionInSet, scene.ParentOf("a1y")));
        Assert.Equal(((bool?)false, 0, "box"), (b.IsExpanded, b.SizeOfSet, scene.ParentOf("b")));
        scene.AssertSameAsATreeMadeFromScratch();
    }

    /// <summary>
    /// A new path moves the nesting: the next column's items go under the node chosen now, and the node chosen before holds none;
    /// a shorter path leaves the last node with no children in the tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a, a1; the accessibility tree made.
    ///
    /// Steps:
    /// - Write the path b; read b0's and b29's parents and the children's counts; write the path a; read again.
    ///
    /// Expected:
    /// - b0 under b, 1 of 30, b holding 30; a holding nothing, closed; then a1 under a again, a holding 3, b holding nothing; each time
    ///   the tree the same as one made from scratch.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ANewPath_MovesTheNesting()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);
        _ = scene.App.AccessibilityTree();

        scene.Path.Set(["b"]);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.AccessibilityTree();
        (string, int, int, int, bool?) atB = (
            scene.ParentOf("b0"),
            scene.App.AccessibilityOf(scene.Row("b0")).PositionInSet,
            scene.App.AccessibilityOf(scene.Row("b")).SizeOfSet,
            scene.App.AccessibilityOf(scene.Row("a")).SizeOfSet,
            scene.App.AccessibilityOf(scene.Row("a")).IsExpanded
        );
        scene.AssertSameAsATreeMadeFromScratch();
        scene.Path.Set(["a"]);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.AccessibilityTree();

        Assert.Equal(("b", 1, 30, 0, (bool?)false), atB);
        Assert.Equal(
            ("a", 3, 0),
            (scene.ParentOf("a1"), scene.App.AccessibilityOf(scene.Row("a")).SizeOfSet, scene.App.AccessibilityOf(scene.Row("b")).SizeOfSet)
        );
        scene.AssertSameAsATreeMadeFromScratch();
    }

    /// <summary>
    /// The path's node keeps its row made outside its column's range, so that the next column's items have a node to go under: a row
    /// the column never laid out is made for it, and the row does not go when the column scrolls away from it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The roots a, b, c, r0 to r29, and z, whose children are z1 and z2; the path z, its row 33 rows down a column 200 high, past
    ///   the range of the rows the column makes (the view's 10 and 250 of cache after them).
    ///
    /// Steps:
    /// - Read whether z's row is made and laid out, and z1's parent; write the path a; read whether z's row is still made; write the
    ///   path z again; scroll the first column to its end and back to its start; read z's row and z1's parent.
    ///
    /// Expected:
    /// - z's row made, not laid out, in the accessibility tree; z1 under z, z holding 2. With the path a, z's row is gone. After the
    ///   scrolls, z's row is still made and z1 still under it; each time the tree the same as one made from scratch.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PathsNode_OutsideItsColumnsRange_KeepsItsRowForTheNesting()
    {
        await using Scene scene = await Scene.StartAsync([]);
        scene.Children["z"] = Signal.Create<IReadOnlyList<string>>(["z1", "z2"]);
        scene.Roots.Set(["a", "b", "c", .. Enumerable.Range(0, 30).Select(i => $"r{i}"), "z"]);
        scene.Path.Set(["z"]);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.AccessibilityTree();

        Element z = scene.Row("z");
        (bool, bool, string, int) kept = (
            scene.App.Tree.Nodes.IsAlive(z.Node),
            scene.App.Tree.VirtualHostOf(scene.App.Tree.Nodes.GetRef(z.Node).Parent)!.LaysOut(z.Node, out _),
            scene.ParentOf("z1"),
            scene.App.AccessibilityOf(z).SizeOfSet
        );
        scene.AssertSameAsATreeMadeFromScratch();
        scene.Path.Set(["a"]);
        _ = scene.App.PumpAndSettle();
        bool goneWithThePath = !scene.App.Tree.Nodes.IsAlive(z.Node);
        scene.Path.Set(["z"]);
        _ = scene.App.PumpAndSettle();
        NodeHandle firstList = scene.App.Tree.Nodes.GetRef(scene.Row("a").Node).Parent;
        scene.App.Tree.ScrollStateOf(firstList)!.ScrollTo(new Vector2(0, 10_000));
        _ = scene.App.PumpAndSettle();
        scene.App.Tree.ScrollStateOf(firstList)!.ScrollTo(Vector2.Zero);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.AccessibilityTree();

        Assert.Equal((true, false, "z", 2), kept);
        Assert.True(goneWithThePath);
        Assert.Equal(("z", 2), (scene.ParentOf("z1"), scene.App.AccessibilityOf(scene.Row("z")).SizeOfSet));
        scene.AssertSameAsATreeMadeFromScratch();
    }

    /// <summary>
    /// A column's items keep their place in the window under their owner: the box assistive technology reads, summed from the boxes
    /// and offsets of the nodes above as AccessKit sums them, is where the row is drawn, also after a column and the view scroll.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The roots a, b, c, and r0 to r19; a's children a1 to a20; the path a, a1; the accessibility tree made.
    ///
    /// Steps:
    /// - Read a's, a1's, a5's, and a1y's boxes as AccessKit places them; scroll the first and the second column down by 100 and the
    ///   view across by 50; read them again.
    ///
    /// Expected:
    /// - Each time, each box's place is the row's drawn place in the window, within half a pixel; the tree the same as one made from
    ///   scratch. Before, a scrolled column's items were placed as if it had not scrolled, and a1y, whose owner a1 moved with its box
    ///   the same under a, kept its old place.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_OwnedItems_ArePlacedWhereTheirRowsAreDrawn()
    {
        await using Scene scene = await Scene.StartAsync(["a", "a1"]);
        scene.Roots.Set(["a", "b", "c", .. Enumerable.Range(0, 20).Select(i => $"r{i}")]);
        scene.Children["a"].Set(["a1", .. Enumerable.Range(2, 19).Select(i => $"a{i}")]);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.AccessibilityTree();
        string[] rows = ["a", "a1", "a5", "a1y"];
        string[] before = [.. rows.Select(scene.PlaceText)];

        HeadlessApp app = scene.App;
        app.Tree.ScrollStateOf(app.Tree.Nodes.GetRef(scene.Row("a").Node).Parent)!.ScrollTo(new Vector2(0, 100));
        app.Tree.ScrollStateOf(app.Tree.Nodes.GetRef(scene.Row("a1").Node).Parent)!.ScrollTo(new Vector2(0, 100));
        _ = app.PumpAndSettle();
        app.Tree.ScrollStateOf(scene.Box.Node)!.ScrollTo(new Vector2(50, 0));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        string[] after = [.. rows.Select(scene.PlaceText)];

        Assert.Equal([.. rows.Select(r => $"{r} at the drawn place")], before);
        Assert.Equal([.. rows.Select(r => $"{r} at the drawn place")], after);
        scene.AssertSameAsATreeMadeFromScratch();
    }

    /// <summary>
    /// Moving in a column with assistive technology reading allocates the path's array alone, the nesting included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path b, b5; b5 focused; the accessibility tree made, read after each step.
    ///
    /// Steps:
    /// - Warm up with 50 steps; end a background GC in progress; press Down and Up 1,000 times in turn, reading the accessibility
    ///   tree after each, and the bytes the thread allocated.
    ///
    /// Expected:
    /// - 40 bytes a step: an array of two string references, as with no accessibility tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ArrowInAColumnWithTheTree_AllocatesThePathAlone()
    {
        await using Scene scene = await Scene.StartAsync(["b", "b5"], focus: "b5");
        _ = scene.App.AccessibilityTree();
        void Step(int i)
        {
            _ = scene.App.Keyboard.Press(i % 2 == 0 ? Key.Down : Key.Up, KeyModifiers.None);
            _ = scene.App.PumpAndSettle();
            _ = scene.App.AccessibilityTree();
        }

        for (int i = 0; i < 50; i++)
        {
            Step(i);
        }

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            Step(i);
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(40.0, bytes / 1_000.0, 1.0);
    }

    /// <summary>
    /// A column that comes after the last one the view shows is scrolled into view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a (two columns fill the view of 400).
    ///
    /// Steps:
    /// - Write the path a, a1; read the third column's box.
    ///
    /// Expected:
    /// - The view scrolled by 200: the third column's left edge is at the view's 200.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NewColumn_PastTheView_IsScrolledIntoView()
    {
        await using Scene scene = await Scene.StartAsync(["a"]);

        scene.Path.Set(["a", "a1"]);
        _ = scene.App.PumpAndSettle();

        Rect view = scene.App.Frames.WindowBox(scene.Box.Node);
        Rect third = scene.App.Frames.WindowBox(scene.Row("a1x").Node);
        Assert.Equal(view.X + 200, third.X, 0.5f);
    }

    /// <summary>
    /// A node with no children at the end of the path shows the preview after it, made from its item, and the preview's item follows
    /// the path; a node with children, or one before the path's end, shows none (the answer to question 45 asked on Issue #1323).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view with a preview that records its item's value; the path c.
    ///
    /// Steps:
    /// - Read the previews made and the value shown; write the path a, a2; read them; write the path a; read the previews alive.
    ///
    /// Expected:
    /// - One preview of c, at the second column's place; then one more of a2, the first gone; then none alive.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Preview_AfterAChildlessNodeEndingThePath_FollowsIt()
    {
        List<(IReadOnlySignal<string> Item, Element Box)> previews = [];
        var options = new ColumnViewOptions<string>
        {
            ColumnWidth = 200,
            Preview = item =>
            {
                Element box = Box().Width(50).Height(20);
                previews.Add((item, box));
                return box;
            },
        };
        await using Scene scene = await Scene.StartAsync(["c"], options: options);

        Rect view = scene.App.Frames.WindowBox(scene.Box.Node);
        (int count, string first, float x) = (previews.Count, previews[0].Item.Get(), scene.App.Frames.WindowBox(previews[0].Box.Node).X);
        scene.Path.Set(["a", "a2"]);
        _ = scene.App.PumpAndSettle();
        (int second, string shown) = (previews.Count, previews[^1].Item.Get());
        scene.Path.Set(["a"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, "c", view.X + 200), (count, first, x));
        Assert.Equal((2, "a2"), (second, shown));
        Assert.DoesNotContain(previews, p => scene.App.Tree.Nodes.IsAlive(p.Box.Node));
    }

    /// <summary>
    /// A drag of a column's grip, at its right edge, sets the column's width, 100 at least, with no scroll of the view, and a column
    /// made again at that depth keeps it (the answer to question 48 asked on Issue #1323).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The path a; two columns of 200 fill the view.
    ///
    /// Steps:
    /// - Drag the first column's grip 40 to the right; drag it 300 to the left; drag the second column's grip 40 to the right; write
    ///   the path b, which makes the second column again for b's children.
    ///
    /// Expected:
    /// - The first column 240 wide with the view not scrolled, then 100; the second column, made again, 240.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Grip_DragSetsTheWidth_AtLeast100_KeptByDepth()
    {
        await using Scene scene = await Scene.StartAsync(["a"]);
        float left = scene.App.Frames.WindowBox(scene.Box.Node).X;

        scene.Drag((int)left + 197, 100, 40);
        (float wider, float x) = (scene.ColumnOf("a").Width, scene.ColumnOf("a").X - left);
        scene.Drag((int)left + 237, 100, -300);
        float narrowest = scene.ColumnOf("a").Width;
        scene.Drag((int)left + 297, 100, 40);
        scene.Path.Set(["b"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((240, 0), (wider, x));
        Assert.Equal(100, narrowest);
        Assert.Equal((100, 240), (scene.ColumnOf("b").Width, scene.ColumnOf("b0").Width));
    }

    /// <summary>
    /// The view puts a horizontal bar over its box that scrolls across, and passes its options' bars to each column's list box for
    /// its vertical bar (design §13.1, "The parts that take scroll bars"): by the OS's setting by default, never with
    /// <see cref="ScrollBarVisibility.Never"/>, and always with <see cref="ScrollBarVisibility.Always"/>, each keeping its room; the
    /// box scrolls across with no bar too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The OS's setting hiding scroll bars: with the default options' bars, with bars that never show, and with bars that always
    ///   show. The roots a, b, c, and r0 to r19 (460 high, past the first column); a's children a1 to a20 (400 high, past the
    ///   second column); the path a, a1: three columns, 600 across in the view of 400, scrolled to 200 to show the third. Only those
    ///   three overflow: a bar is in the accessibility tree while its box overflows.
    ///
    /// Steps:
    /// - Read the scroll bars in the accessibility tree, each with its orientation and its parent; read the box of the row a.
    /// - Turn the wheel 50 back across (to the left) over the view; settle; read the box's position.
    ///
    /// Expected:
    /// - Default: a horizontal bar, a child of the view's box, and a vertical one in each of the first two columns, a child of the
    ///   column's list (in the accessibility tree the second column's bar is under a, which owns the column); the row 194 × 20 (the hidden bars lie over the content; the column's grip takes 6). Never: no bar; the row
    ///   the same. Always: the same bars; the row 182 wide (the vertical bar's 12 kept at the column's right).
    /// - In each case the box at 150: with no bar too, the box scrolls across.
    /// </remarks>
    /// <param name="visibility">The visibility the options give, or <see langword="null"/> for the default bars.</param>
    /// <param name="bars">Whether bars are expected in the accessibility tree.</param>
    /// <param name="rowWidth">The row a's width expected.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(null, true, 194f)]
    [InlineData(ScrollBarVisibility.Never, false, 194f)]
    [InlineData(ScrollBarVisibility.Always, true, 182f)]
    public async Task ScrollBars_AcrossOnTheBox_AndDownInEachColumn_AsTheOptionsSay(ScrollBarVisibility? visibility, bool bars, float rowWidth)
    {
        var options = new ColumnViewOptions<string>
        {
            ColumnWidth = 200,
            ScrollBars = visibility is { } v ? new ScrollBarOptions { Visibility = v } : null,
        };
        await using Scene scene = await Scene.StartAsync(["a", "a1"], options: options);
        scene.Roots.Set(["a", "b", "c", .. Enumerable.Range(0, 20).Select(i => $"r{i}")]);
        scene.Children["a"].Set([.. Enumerable.Range(1, 20).Select(i => $"a{i}")]);
        _ = scene.App.PumpAndSettle();

        (SemanticsOrientation, NodeHandle)[] found =
        [
            .. scene.App.FindByRole(SemanticsRole.ScrollBar).Select(b => (scene.App.AccessibilityOf(b).Orientation, Parent(b))),
        ];
        float width = scene.App.Tree.GetRect(scene.Row("a").Node).Width;
        Rect view = scene.App.Frames.WindowBox(scene.Box.Node);
        scene.App.Input.Handle(
            new PointerInput(
                PointerInputKind.Wheel,
                (int)view.X + 100,
                (int)view.Y + 50,
                PointerButton.None,
                PointerButtons.None,
                KeyModifiers.None,
                0,
                scene.App.Time.Elapsed,
                PointerType.Mouse,
                Delta: new Vector2(-50, 0)
            )
        );
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            bars
                ?
                [
                    (SemanticsOrientation.Horizontal, scene.Box.Node),
                    .. new[] { Parent(scene.Row("a")), Parent(scene.Row("a1")) }
                        .OrderBy(p => p.Index)
                        .Select(p => (SemanticsOrientation.Vertical, p)),
                ]
                : [],
            found.OrderBy(f => f.Item1).ThenBy(f => f.Item2.Index)
        );
        Assert.Equal(rowWidth, width);
        Assert.Equal(150, scene.App.Tree.ScrollOffsetOf(scene.Box.Node).X);

        NodeHandle Parent(Element e) => scene.App.Tree.Nodes.GetRef(e.Node).Parent;
    }

    /// <summary>
    /// The horizontal bar keeps its room at the bottom of the view's box when it always shows, and a press on its track scrolls the
    /// columns across by a page of 0.8 times the view's width, held at the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Bars that always show; the path a, a1: three columns of 200, 600 in all, in the view of 400, scrolled to 200 to show the
    ///   third (the thumb at the track's right two thirds).
    ///
    /// Steps:
    /// - Read the first column's height. Press the track at the view's left, 6 above its bottom, and release it; settle.
    ///
    /// Expected:
    /// - The column 188 high (the bar's 12 kept below); the position 0 (200 less a page of 320, held at 0).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollBars_PressOnTheTrackAcross_ScrollsThePage()
    {
        var options = new ColumnViewOptions<string>
        {
            ColumnWidth = 200,
            ScrollBars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Always },
        };
        await using Scene scene = await Scene.StartAsync(["a", "a1"], options: options);
        Rect view = scene.App.Frames.WindowBox(scene.Box.Node);
        (float before, float height) = (scene.App.Tree.ScrollOffsetOf(scene.Box.Node).X, scene.ColumnOf("a").Height);

        scene.App.Pointer.Move((int)view.X + 20, (int)(view.Y + view.Height) - 6);
        scene.App.Pointer.Down();
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((200, 188), (before, height));
        Assert.Equal(0, scene.App.Tree.ScrollOffsetOf(scene.Box.Node).X);
    }

    /// <summary>
    /// A wheel across the view with its bars allocates nothing in the steady state, with the accessibility tree made: the horizontal
    /// bar's thumb moves and its range is read again on each frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Bars that always show; the path a, a1 (600 across in the view of 400), scrolled to 100; the accessibility tree is made.
    ///
    /// Steps:
    /// - Warm up 100 steps; then 1,000 steps in the measuring helper: a wheel of 7 right or left over the rows by the step's index, a
    ///   settle, and the accessibility tree brought up to date. Read the position.
    ///
    /// Expected:
    /// - No allocation; the position is 100 or 107.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_WheelAcrossWithTheBars_AllocatesNothing()
    {
        var options = new ColumnViewOptions<string>
        {
            ColumnWidth = 200,
            ScrollBars = new ScrollBarOptions { Visibility = ScrollBarVisibility.Always },
        };
        await using Scene scene = await Scene.StartAsync(["a", "a1"], options: options);
        HeadlessApp app = scene.App;
        app.Tree.ScrollStateOf(scene.Box.Node)!.ScrollTo(new Vector2(100, 0));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Rect view = app.Frames.WindowBox(scene.Box.Node);

        void Step(int i)
        {
            app.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    (int)view.X + 100,
                    (int)view.Y + 50,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    app.Time.Elapsed,
                    PointerType.Mouse,
                    Delta: new Vector2((i & 1) == 0 ? 7 : -7, 0)
                )
            );
            _ = app.PumpAndSettle();
            _ = app.AccessibilityTree();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

        Assert.InRange(app.Tree.ScrollOffsetOf(scene.Box.Node).X, 100, 107);
    }

    /// <summary>
    /// The options' width must be null or a finite number above 0, and is null by default (design §13.1, "列で階層を見せる一覧の値":
    /// null is a theme's width, or 220 without one).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with 0, NaN, and infinity; read the defaults' width.
    ///
    /// Expected:
    /// - Each throws ArgumentOutOfRangeException; the defaults' width is null.
    /// </remarks>
    [Fact]
    public void Options_WidthNotAboveZeroOrNotFinite_Throws()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ColumnViewOptions<string> { ColumnWidth = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ColumnViewOptions<string> { ColumnWidth = float.NaN });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ColumnViewOptions<string> { ColumnWidth = float.PositiveInfinity });
        Assert.Null(new ColumnViewOptions<string>().ColumnWidth);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _rows = [];
        private readonly Dictionary<NodeHandle, string> _names = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Roots { get; } = Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]);

        public Dictionary<string, Signal<IReadOnlyList<string>>> Children { get; } = [];

        public Signal<IReadOnlyList<string>> Path { get; } = Signal.Create<IReadOnlyList<string>>([]);

        public Element Box { get; private set; }

        public Element Before { get; private set; }

        public Element After { get; private set; }

        public static async Task<Scene> StartAsync(string[] path, string? focus = null, ColumnViewOptions<string>? options = null)
        {
            var scene = new Scene();
            scene.Children["a"] = Signal.Create<IReadOnlyList<string>>(["a1", "a2", "a3"]);
            scene.Children["a1"] = Signal.Create<IReadOnlyList<string>>(["a1x", "a1y"]);
            scene.Children["b"] = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 30).Select(i => $"b{i}")]);
            scene.Path.Set(path);
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.Box = ColumnView(
                        scene.Roots,
                        s => s,
                        s => scene.Children.TryGetValue(s, out Signal<IReadOnlyList<string>>? kids) ? kids : Signal.Create<IReadOnlyList<string>>([]),
                        scene.Children.ContainsKey,
                        scene.Path,
                        s => s,
                        scene.MakeRow,
                        options ?? new ColumnViewOptions<string> { ColumnWidth = 200 }
                    )
                    .Width(400)
                    .Height(200);
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(scene.Before, scene.Box, scene.After);
            });
            _ = scene.App.PumpAndSettle();
            if (focus is not null)
            {
                _ = scene.App.Focus(scene.Row(focus));
                _ = scene.App.PumpAndSettle();
            }

            return scene;
        }

        public string[] Keys(params Key[] keys) => Keys([.. keys.Select(k => (k, KeyModifiers.None))]);

        // The focused row and the path after each key.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                _ = App.Keyboard.Press(keys[i].Key, keys[i].Modifiers);
                _ = App.PumpAndSettle();
                seen[i] = State();
            }

            return seen;
        }

        // The box of the column of a node's row (the row's list, then the column with its grip).
        public Rect ColumnOf(string node)
        {
            NodeHandle list = App.Tree.Nodes.GetRef(Row(node).Node).Parent;
            return App.Frames.WindowBox(App.Tree.Nodes.GetRef(list).Parent);
        }

        // A press of the left button at a point, a move by a distance across, and the release.
        public void Drag(int x, int y, int by)
        {
            App.Pointer.Move(x, y);
            App.Pointer.Down();
            _ = App.PumpAndSettle();
            App.Pointer.Move(x + by, y);
            _ = App.PumpAndSettle();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        // Types each character one frame after the one before, within the time typing finds by: a settle would run the hide timer
        // of a scroll bar shown when the path changed the columns, and the 2 s it waits would end the typed text.
        public void Type(string text)
        {
            foreach (char c in text)
            {
                _ = App.Input.Handle(new TextInput(c.ToString(), App.Time.Elapsed));
                App.Pump(TimeSpan.FromMilliseconds(16));
            }
        }

        public string State() => $"{FocusedText()} {PathText()}";

        public string FocusedText()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused == After.Node ? "after"
                : focused == Before.Node ? "before"
                : _names.TryGetValue(focused, out string? name) ? name
                : "other";
        }

        public string PathText() => "[" + string.Join(' ', Path.Get()) + "]";

        // The rows made, column by column from the left, each in the order of its positions.
        public string ColumnsText() =>
            string.Join(
                " | ",
                _rows
                    .Where(r => App.Tree.Nodes.IsAlive(r.Value.Node) && Visible(r.Value))
                    .GroupBy(r => App.Frames.WindowBox(r.Value.Node).X)
                    .OrderBy(g => g.Key)
                    .Select(g => string.Join(' ', g.OrderBy(r => App.Frames.WindowBox(r.Value.Node).Y).Select(r => r.Key)))
            );

        public Element Row(string item) => _rows[item];

        // The row whose node is the parent of a row's node in the accessibility tree, "box" for the view's, "none" for no node.
        public string ParentOf(string item)
        {
            AccessibilityNode? parent = App.AccessibilityTree().Find(Row(item).Node)?.Parent;
            return parent is null ? "none"
                : parent.Node == Box.Node ? "box"
                : _names.TryGetValue(parent.Node, out string? name) ? name
                : "other";
        }

        // Whether a row's node is placed where the row is drawn: its box summed with the boxes and children's offsets of the nodes
        // above, as AccessKit sums the transforms (Win32Accessibility.SetPlace), against the row's box in the window.
        public string PlaceText(string item)
        {
            AccessibilityNode node = App.AccessibilityTree().Find(Row(item).Node)!;
            var at = new Vector2(node.Bounds.X, node.Bounds.Y);
            for (AccessibilityNode? above = node.Parent; above?.Parent is not null; above = above.Parent)
            {
                at += new Vector2(above.Bounds.X, above.Bounds.Y) + above.ChildOffset;
            }

            Rect drawn = App.Frames.WindowBox(Row(item).Node);
            return Math.Abs(at.X - drawn.X) <= 0.5f && Math.Abs(at.Y - drawn.Y) <= 0.5f
                ? $"{item} at the drawn place"
                : $"{item} at {at}, drawn at {drawn}";
        }

        // The tree the updates kept is the tree made from scratch: the same nodes under the same parents, with the same values.
        public void AssertSameAsATreeMadeFromScratch()
        {
            var made = new AccessibilityTree(App.Tree.MainWindow);
            made.Start();
            Assert.Equal(ShapeOf(made), ShapeOf(App.AccessibilityTree()));
        }

        private List<string> ShapeOf(AccessibilityTree tree)
        {
            var lines = new List<string>();
            Add(tree.MainWindow.Root!, 0);
            return lines;

            void Add(AccessibilityNode node, int depth)
            {
                string name = _names.TryGetValue(node.Node, out string? n) ? n : node.Node.ToString();
                lines.Add(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{new string(' ', depth * 2)}{name} {node.Role} states={node.States} bounds={node.Bounds} offset={node.ChildOffset} place={node.PositionInSet} count={node.SizeOfSet} level={node.Level}"
                    )
                );
                foreach (AccessibilityNode child in node.Children)
                {
                    Add(child, depth + 1);
                }
            }
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // A row is in a column the view shows while its node is below the view's box.
        private bool Visible(Element row)
        {
            for (NodeHandle at = row.Node; !at.IsNone; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == Box.Node)
                {
                    return true;
                }
            }

            return false;
        }

        // No text: a text needs HarfBuzz, which the headless tests on Linux and macOS do not load.
        private Element MakeRow(TreeRowLook<string> look)
        {
            string name = look.Item.Get();
            Element row = Box().Width(200).Height(20);
            _rows[name] = row;
            _names[row.Node] = name;
            return row;
        }
    }
}
