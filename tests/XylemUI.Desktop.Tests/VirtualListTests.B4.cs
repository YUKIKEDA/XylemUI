using System.Numerics;
using System.Text;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The list's openings of row B4 (design §13.1, "The list and data group", the first implementation PR): a row focused by index, the
// positions of rows not made, the rows that stay at the viewport's start, and the accessibility tree of a flattened tree.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// A row outside the range is made and focused in the call that asks for it, and is scrolled to as ScrollToIndex scrolls.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10,000 focusable rows 20 high in a box 300 high, at the top.
    ///
    /// Steps:
    /// - Call FocusIndex(5,000) and read its result and the node with the focus before any frame; settle; read where row 5,000
    ///   shows. Call FocusIndex(10, Top); settle; read the focus and where row 10 shows.
    ///
    /// Expected:
    /// - True, with the focus on row 5,000 already; the row at 280 (its end at the viewport's end); then row 10 focused, at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusIndex_MakesARowOutsideTheRange_AndFocusesItAtOnce()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => List(items, state, focusable: true));
        _ = app.PumpAndSettle();

        bool focused = state.FocusIndex(5_000);
        string? before = app.Tree.TestIdOf(app.Tree.MainWindow.Focus.Focused);
        _ = app.PumpAndSettle();
        float shown = ShownAt(app, state, "row5000");
        bool again = state.FocusIndex(10, ScrollAlign.Top);
        _ = app.PumpAndSettle();

        Assert.True(focused);
        Assert.Equal("row5000", before);
        Assert.Equal(280, shown);
        Assert.True(again);
        Assert.Equal("row10", app.Tree.TestIdOf(app.Tree.MainWindow.Focus.Focused));
        Assert.Equal(0, ShownAt(app, state, "row10"));
    }

    /// <summary>
    /// A row with no node that takes the focus is scrolled to all the same, and the call says that no node took the focus. The row
    /// that the call made for the focus does not stay outside the range until the next frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10,000 rows 20 high that do not take the focus, in a box 300 high, at the top.
    ///
    /// Steps:
    /// - Call FocusIndex(5,000); before any frame, count the nodes of row 5,000; settle; read the result, the node with the focus, and
    ///   where row 5,000 shows.
    ///
    /// Expected:
    /// - No node of row 5,000 before the frame; false; no node has the focus; the row at 280.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusIndex_RowWithNothingToFocus_ScrollsAndReturnsFalse()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => List(items, state));
        _ = app.PumpAndSettle();

        bool focused = state.FocusIndex(5_000);
        int before = app.FindAll("row5000").Count;
        _ = app.PumpAndSettle();

        Assert.Equal(0, before);
        Assert.False(focused);
        Assert.True(app.Tree.MainWindow.Focus.Focused.IsNone);
        Assert.Equal(280, ShownAt(app, state, "row5000"));
    }

    /// <summary>
    /// The row's root takes the focus first even when Tab passes it, as a list box's row does (design §13.1, "Focus and Tab"); a
    /// row whose root does not take the focus gives it to its first node in the Tab order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 rows 20 high whose root takes the focus but is no Tab stop, each with a child that is a Tab stop; a second
    ///   list whose root does not take the focus, with the same child.
    ///
    /// Steps:
    /// - Call FocusIndex(5) on each; read its result and the node with the focus.
    ///
    /// Expected:
    /// - True, row5; true, child5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusIndex_FocusesTheRowsRoot_EvenWhenItIsNoTabStop()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 100);
        var state = new VirtualListState();
        var other = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(Nested(items, state, root: true), Nested(items, other, root: false)));
        _ = app.PumpAndSettle();

        bool focused = state.FocusIndex(5);
        string? root = app.Tree.TestIdOf(app.Tree.MainWindow.Focus.Focused);
        bool otherFocused = other.FocusIndex(5);
        string? child = app.Tree.TestIdOf(app.Tree.MainWindow.Focus.Focused);
        _ = app.PumpAndSettle();

        Assert.True(focused);
        Assert.Equal("row5", root);
        Assert.True(otherFocused);
        Assert.Equal("child5", child);
    }

    /// <summary>
    /// A row whose root does not take the focus and whose parts are all no Tab stops gives the focus to its first part that takes it
    /// (design §13.1, "Focus and Tab"; §7.1, ".TabStop(false)"), as the overflow of a row does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 rows 20 high whose root does not take the focus, each with a child that takes the focus but is no Tab stop.
    ///
    /// Steps:
    /// - Call FocusIndex(5); read its result and the node with the focus.
    ///
    /// Expected:
    /// - True, child5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusIndex_RowWhosePartsAreNoTabStops_FocusesItsFirstPart()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 100);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Nested(items, state, root: false, tabStop: false));
        _ = app.PumpAndSettle();

        bool focused = state.FocusIndex(5);
        string? child = app.Tree.TestIdOf(app.Tree.MainWindow.Focus.Focused);
        _ = app.PumpAndSettle();

        Assert.True(focused);
        Assert.Equal("child5", child);
    }

    /// <summary>
    /// The state's openings check their arguments, and a state that no list uses refuses them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 100 rows 20 high; an empty list; a state no list uses.
    ///
    /// Steps:
    /// - Call FocusIndex with -1 and 100, PositionOf with -1 and 101, and IndexAt with NaN and infinity on the list's state; IndexAt(0)
    ///   on the empty list's; each of the three on the unused state.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException for each of the six; -1 for the empty list; InvalidOperationException for each of the three.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Openings_CheckTheirArguments()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 100);
        Signal<IReadOnlyList<int>> none = Items(0, 0);
        var state = new VirtualListState();
        var empty = new VirtualListState();
        var unused = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(List(items, state), List(none, empty)));
        _ = app.PumpAndSettle();

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => state.FocusIndex(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => state.FocusIndex(100));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => state.PositionOf(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => state.PositionOf(101));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => state.IndexAt(float.NaN));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => state.IndexAt(float.PositiveInfinity));
        Assert.Equal(-1, empty.IndexAt(0));
        _ = Assert.Throws<InvalidOperationException>(() => unused.FocusIndex(0));
        _ = Assert.Throws<InvalidOperationException>(() => unused.PositionOf(0));
        _ = Assert.Throws<InvalidOperationException>(() => unused.IndexAt(0));
    }

    /// <summary>
    /// The position of a row not made is the lengths before it, measured where the rows were measured and estimated after them, and
    /// the row at a position is found from the same lengths.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10,000 rows in a box 300 high, each fifth 60 high and the others 20, with an estimated extent of 20, at the top:
    ///   the rows made at the top are measured (rows 0 to 19 take 560), the rows far after them are not.
    ///
    /// Steps:
    /// - Read PositionOf for 0, 20, 4,000, 5,000, and 10,000; IndexAt for -5, 59, 60, 559, 560, the position of 5,000, the same less
    ///   1, and one past the end.
    ///
    /// Expected:
    /// - Positions 0 and 560; 20,000 from 4,000 to 5,000 and 100,000 from 5,000 to 10,000 (rows of the estimate, 20); indices 0, 0,
    ///   1, 19, 20, 5,000, 4,999, and 9,999.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PositionOfAndIndexAt_EstimateRowsNotMade()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => MixedList(items, state, focusable: false));
        _ = app.PumpAndSettle();

        float far = state.PositionOf(5_000);

        Assert.Equal(
            [0f, 560f, 20_000f, 100_000f],
            [state.PositionOf(0), state.PositionOf(20), far - state.PositionOf(4_000), state.PositionOf(10_000) - far]
        );
        Assert.Equal(
            [0, 0, 1, 19, 20, 5_000, 4_999, 9_999],
            [
                state.IndexAt(-5),
                state.IndexAt(59),
                state.IndexAt(60),
                state.IndexAt(559),
                state.IndexAt(560),
                state.IndexAt(far),
                state.IndexAt(far - 1),
                state.IndexAt(300_000),
            ]
        );
    }

    /// <summary>
    /// The rows of a chain stay at the viewport's start, each under the one before, over the rows that scroll: they are drawn and hit
    /// there, and their boxes in the window are there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10,000 rows 20 high in a box 300 high, whose items form trees of ten (a root, its children 1 and 5, and their
    ///   children 2 to 4 and 6 to 9), each item's parent staying.
    ///
    /// Steps:
    /// - Scroll to 10,050 (row 502 at the top); read the rows hit at 5, 25, and 45 down, and the window boxes' tops of rows 500 and
    ///   501. Scroll to 10,105 (row 505 at the top); read the rows hit at 5 and 25.
    ///
    /// Expected:
    /// - At 10,050: rows 500, 501, and 504; tops 0 and 20. At 10,105: rows 500 and 505 (child 5 took child 1's place).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_ChainOfRows_StaysAtTheStart_OverTheOthers()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TreeList(items, state, TenParent));
        _ = app.PumpAndSettle();

        state.Scroll.ScrollTo(new Vector2(0, 10_050));
        _ = app.PumpAndSettle();
        string[] first = [HitAt(app, 5), HitAt(app, 25), HitAt(app, 45)];
        float[] tops = [app.Frames.WindowBox(app.Find("row500").Node).Y, app.Frames.WindowBox(app.Find("row501").Node).Y];
        state.Scroll.ScrollTo(new Vector2(0, 10_105));
        _ = app.PumpAndSettle();

        Assert.Equal(["row500", "row501", "row504"], first);
        Assert.Equal([0f, 20f], tops);
        Assert.Equal(["row500", "row505"], [HitAt(app, 5), HitAt(app, 25)]);
    }

    /// <summary>
    /// The next row that is not below a row that stays pushes it out: a row of the chain slides up under the row before it, and the
    /// root goes up with the next root.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The trees of ten of the test above.
    ///
    /// Steps:
    /// - Scroll to 10,070 (child 5 starts 30 down); read the rows hit at 15 and 25 and the top of row 501's window box. Scroll to
    ///   10,190 (root 510 starts 10 down); read the rows hit at 5 and 15 and the top of row 500's window box.
    ///
    /// Expected:
    /// - At 10,070: rows 500 and 501, top 10 (501 pushed up by 505, under 500). At 10,190: rows 500 and 510, top -10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_NextRowOfTheSameDepth_PushesTheRowOut()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TreeList(items, state, TenParent));
        _ = app.PumpAndSettle();

        state.Scroll.ScrollTo(new Vector2(0, 10_070));
        _ = app.PumpAndSettle();
        string[] child = [HitAt(app, 15), HitAt(app, 25)];
        float childTop = app.Frames.WindowBox(app.Find("row501").Node).Y;
        state.Scroll.ScrollTo(new Vector2(0, 10_190));
        _ = app.PumpAndSettle();

        Assert.Equal(["row500", "row501"], child);
        Assert.Equal(10, childTop);
        Assert.Equal(["row500", "row510"], [HitAt(app, 5), HitAt(app, 15)]);
        Assert.Equal(-10, app.Frames.WindowBox(app.Find("row500").Node).Y);
    }

    /// <summary>
    /// A parent scrolled into stays over its first rows, and a row pushed out ends the stack: no row of the next tree stays under it,
    /// also when the pushed row is longer than the row that pushes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10,000 rows in groups of 100 as in the test below; a list in the trees of ten of the tests above whose roots at
    ///   indices that are multiples of 20 are 60 high and the other rows 20.
    ///
    /// Steps:
    /// - Scroll the groups to 20,010 (header 1,000 starts 10 above the viewport, row 1,001 at 10); read the row hit at 15. Scroll the
    ///   trees to 230 (row 9 at the top; root 10 at 10, its child 11 at 30, and 11's child 12 at 50); read the rows hit at 5 and 65.
    ///
    /// Expected:
    /// - Row 1,000, which stays over row 1,001. Row 0, pushed up by root 10 to -50, and row 12 at its own place: child 11 does not
    ///   stay under row 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_ParentScrolledInto_Stays_AndAPushedRowEndsTheStack()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var groups = new VirtualListState();
        var trees = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Row(TreeList(items, groups, GroupParent).TestId("groups"), TreeList(items, trees, TenParent, tallRoots: true).TestId("trees"))
        );
        _ = app.PumpAndSettle();

        groups.Scroll.ScrollTo(new Vector2(0, 20_010));
        trees.Scroll.ScrollTo(new Vector2(0, 230));
        _ = app.PumpAndSettle();

        Assert.Equal("row1000", HitAt(app, 15));
        Assert.Equal(["row0", "row12"], [HitAt(app, 5, 300), HitAt(app, 65, 300)]);
    }

    /// <summary>
    /// A row that stays is made and laid out even when it is far outside the range, and is released when it no longer stays and is
    /// outside the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of 10,000 rows 20 high in a box 300 high, in groups of 100 whose first row is the header the others' parent.
    ///
    /// Steps:
    /// - Scroll to 20,600 (row 1,030 at the top; header 1,000 is 600 above, outside the cache extent); read whether row 1,000 is laid
    ///   out, the row hit at 5, and the header's shift. Scroll to 21,990; read the rows hit at 5 and 15. Scroll to 0; count the nodes
    ///   of row 1,000.
    ///
    /// Expected:
    /// - Laid out, hit, shift 600; at 21,990 rows 1,000 (pushed to -10) and 1,100; at 0 none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_RowOutsideTheRange_IsMadeAndLaidOut_AndReleasedAfter()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TreeList(items, state, GroupParent));
        _ = app.PumpAndSettle();

        state.Scroll.ScrollTo(new Vector2(0, 20_600));
        _ = app.PumpAndSettle();
        NodeHandle header = app.Find("row1000").Node;
        IVirtualHost host = app.Tree.VirtualHostOf(app.Tree.Nodes.GetRef(header).Parent)!;
        bool laidOut = host.LaysOut(header, out _);
        string hit = HitAt(app, 5);
        NodeHandle stuck = host.StickyRow(0, out float shift);
        state.Scroll.ScrollTo(new Vector2(0, 21_990));
        _ = app.PumpAndSettle();
        string[] pushed = [HitAt(app, 5), HitAt(app, 15)];
        state.Scroll.ScrollTo(Vector2.Zero);
        _ = app.PumpAndSettle();

        Assert.True(laidOut);
        Assert.Equal("row1000", hit);
        Assert.Equal((header, 600f), (stuck, shift));
        Assert.Equal(["row1000", "row1100"], pushed);
        Assert.Empty(app.FindAll("row1000"));
    }

    /// <summary>
    /// A move by index leaves room for the rows that stay over the row, a row focused under them comes out from under them, and a
    /// press on a row that stays focuses it and scrolls it to its own place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The groups of 100 of the test above.
    ///
    /// Steps:
    /// - Move to row 1,050 with Top; settle; read where it shows. Scroll to 25,000; move to row 1,050 with Nearest; settle; read
    ///   where it shows and the row hit at 5. Scroll to 20,600 (row 1,030 at the top, under header 1,000); focus row 1,030; settle;
    ///   read where it shows. Scroll to 20,600; press at 5 down; settle; read the focus and where row 1,000 shows.
    ///
    /// Expected:
    /// - At 20 (under header 1,000) both times, with row 1,000 hit at 5; row 1,030 at 20; then row 1,000 focused, at 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_MoveByIndex_LeavesRoomForTheRowsThatStay()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TreeList(items, state, GroupParent));
        _ = app.PumpAndSettle();

        state.ScrollToIndex(1_050, ScrollAlign.Top);
        _ = app.PumpAndSettle();
        float top = ShownAt(app, state, "row1050");
        state.Scroll.ScrollTo(new Vector2(0, 25_000));
        _ = app.PumpAndSettle();
        state.ScrollToIndex(1_050);
        _ = app.PumpAndSettle();
        float nearest = ShownAt(app, state, "row1050");
        string hit = HitAt(app, 5);
        state.Scroll.ScrollTo(new Vector2(0, 20_600));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.Find("row1030")));
        _ = app.PumpAndSettle();
        float under = ShownAt(app, state, "row1030");
        state.Scroll.ScrollTo(new Vector2(0, 20_600));
        _ = app.PumpAndSettle();
        app.Pointer.Click(100, 5);
        _ = app.PumpAndSettle();

        Assert.Equal((20f, 20f, "row1000", 20f), (top, nearest, hit, under));
        Assert.Equal("row1000", app.Tree.TestIdOf(app.Tree.MainWindow.Focus.Focused));
        Assert.Equal(0, ShownAt(app, state, "row1000"));
    }

    /// <summary>
    /// A wheel's scroll whose rows stay the same, with a row that stays at the start, delivered and drawn, allocates nothing (design
    /// §13.1, "The list and data group", measurement 4).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The groups of 100 of the test above, scrolled to 20,600 (header 1,000 stays); warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: wheel 4 px down or up by the iteration's number
    ///   over the list, and settle.
    ///
    /// Expected:
    /// - Row 1,000 is hit at 5 after the warm-up; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_WheelKeepingTheRows_AllocatesNothing()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => TreeList(items, state, GroupParent));
        _ = app.PumpAndSettle();
        state.Scroll.ScrollTo(new Vector2(0, 20_600));
        _ = app.PumpAndSettle();
        void Step(int index)
        {
            Wheel(app, index % 2 == 0 ? 4 : -4);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.Equal("row1000", HitAt(app, 5));
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// The rows' accessibility nodes nest as the app's parents say, and an item whose row is not made has a node written from the
    /// app's information, kept across frames; the list writes no place or count of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list of the role Tree, of 10,000 rows 20 high in a box 300 high, in the trees of ten above; each row a TreeItem named
    ///   "n" and its item with its level, the same information for an item whose row is not made, the same parents in the
    ///   accessibility tree. The accessibility tree is made.
    ///
    /// Steps:
    /// - At the top, read the outline of the list's node. Scroll to 10,375 (rows 506 to 546 made); read it again, the node of item
    ///   500, its box, and row 506's box in the window. Scroll to 10,315 (rows 503 to 543 made: rows 544 to 546 leave); read the node
    ///   of item 500 and the outline again. Scroll to 0; read the outline.
    ///
    /// Expected:
    /// - At the top, rows 0 to 27 nested in their trees. At 10,375, items 500 and 505 written without rows (marked *) above rows 506
    ///   to 509, then the rows from 510 nested; item 500 a TreeItem "n500" of level 1 whose box is the row's estimated place (0,
    ///   10,000, 200, 20); row 506's box the one the frames draw it in; the list with no count. At 10,315, the same node for item 500,
    ///   and the outline ending with row 541 over rows 542 and 543 alone. At 0, the outline of the top again, with no node written without a row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Outline_NestsTheRows_AndWritesTheParentsNotMade()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => list = OutlineList(items, state, withItems: true));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        string top = Outline(tree.Find(list.Node)!);

        state.Scroll.ScrollTo(new Vector2(0, 10_375));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode node = tree.Find(list.Node)!;
        string scrolled = Outline(node);
        AccessibilityNode item = node.Outline[0];
        Rect rowBox = app.AccessibilityOf(app.Find("row506")).Bounds;
        Rect drawn = app.Frames.WindowBox(app.Find("row506").Node);
        state.Scroll.ScrollTo(new Vector2(0, 10_315));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode same = tree.Find(list.Node)!.Outline[0];
        string shorter = Outline(tree.Find(list.Node)!);
        state.Scroll.ScrollTo(Vector2.Zero);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        Assert.Equal("n0(n1(n2 n3 n4) n5(n6 n7 n8 n9)) n10(n11(n12 n13 n14) n15(n16 n17 n18 n19)) n20(n21(n22 n23 n24) n25(n26 n27))", top);
        Assert.StartsWith("n500*(n505*(n506 n507 n508 n509)) n510(n511(n512 n513 n514) n515(n516 n517 n518 n519)) n520(", scrolled);
        Assert.EndsWith("n540(n541(n542 n543 n544) n545(n546))", scrolled);
        Assert.Equal((SemanticsRole.TreeItem, "n500", 0), (item.Role, item.Name, item.Level));
        Assert.Equal(new Rect(0, 10_000, 200, 20), item.Bounds);
        Assert.Equal(drawn, rowBox);
        Assert.Equal(-1, node.SizeOfSet);
        Assert.Same(item, same);
        Assert.EndsWith("n540(n541(n542 n543))", shorter);
        Assert.Equal(top, Outline(tree.Find(list.Node)!));
    }

    /// <summary>
    /// Without the app's information for an item whose row is not made, its node is a group with no name; a row that stays at the
    /// start keeps its one node, and its box moves with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the test above without the information for items whose rows are not made, the same parents staying at the
    ///   start. The accessibility tree is made.
    ///
    /// Steps:
    /// - Scroll to 10,375; read the outline. Scroll to 10,055 (rows 490 to 530 made; rows 500 and 501 stay); read the number of
    ///   nodes of row 500. Scroll to 10,065, which makes and drops no row; read row 500's box in the accessibility tree and in the
    ///   frames.
    ///
    /// Expected:
    /// - The outline starts with two unnamed groups ("Group*") over rows 506 to 509. At 10,055, one node for row 500; at 10,065, its
    ///   box at the top of the viewport, as drawn.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Outline_WithoutItemInformation_WritesGroups_AndStuckRowsHaveOneNode()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => list = OutlineList(items, state, withItems: false));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();

        state.Scroll.ScrollTo(new Vector2(0, 10_375));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        string scrolled = Outline(tree.Find(list.Node)!);
        state.Scroll.ScrollTo(new Vector2(0, 10_055));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        IReadOnlyList<Element> named = app.FindByRole(SemanticsRole.TreeItem, "n500");
        state.Scroll.ScrollTo(new Vector2(0, 10_065));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Rect box = app.AccessibilityOf(app.Find("row500")).Bounds;

        Assert.StartsWith("Group*(Group*(n506 n507 n508 n509)) n510(", scrolled);
        Assert.Single(named);
        Assert.Equal(app.Frames.WindowBox(app.Find("row500").Node), box);
        Assert.Equal(0, box.Y);
    }

    /// <summary>
    /// A row that stays is drawn once in a frame, over the rows: not also at its own place among them, where a row with see-through
    /// paint would show twice.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The trees of ten of the tests above; row 500 counts its draws.
    ///
    /// Steps:
    /// - Scroll to 10,002 (row 500, scrolled into, stays; its own place still shows 18 of it). Scroll by 5 to 10,007; read the draws
    ///   of row 500 and the frames presented in that scroll.
    ///
    /// Expected:
    /// - One draw for each frame presented, and at least one frame.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_RowThatStays_IsDrawnOncePerFrame()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        int draws = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(300)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    item =>
                    {
                        int index = item.Get();
                        Element row = Box().Height(20).TestId($"row{index}");
                        return index == 500 ? row.Draw((_, _) => draws++) : row;
                    },
                    state,
                    new VirtualOptions { StickyParent = TenParent }
                )
        );
        _ = app.PumpAndSettle();
        state.Scroll.ScrollTo(new Vector2(0, 10_002));
        _ = app.PumpAndSettle();

        draws = 0;
        int presents = app.PresentCount;
        state.Scroll.ScrollTo(new Vector2(0, 10_007));
        _ = app.PumpAndSettle();

        Assert.True(app.PresentCount > presents);
        Assert.Equal(app.PresentCount - presents, draws);
    }

    /// <summary>
    /// A row that stays moves in the accessibility tree when a row below it grows with no scroll: its own box in the list is the
    /// same, and only the row that pushes it moves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The trees of ten of the tests above, each row 20 high with a node of the accessibility tree; row 503 a column of a part 20
    ///   high and a part 10 high shown on a signal, not shown at first. The accessibility tree is made.
    ///
    /// Steps:
    /// - Scroll to 10,070 (child 5 starts 30 down and pushes row 501 up to 10). Show row 503's second part (row 503 is 30 high;
    ///   child 5 now starts 40 down); read row 501's box in the accessibility tree and in the frames.
    ///
    /// Expected:
    /// - Both at 20 down: row 501 is no longer pushed, and the accessibility tree follows the frames.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_RowBelowGrows_MovesTheStuckRowInTheAccessibilityTree()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        Signal<bool> more = Signal.Create(false);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(300)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    item =>
                    {
                        int index = item.Get();
                        Element row = index == 503 ? Column(Box().Height(20), Show(more, static () => Box().Height(10))) : Box().Height(20);
                        return row.TestId($"row{index}").Accessible(new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = $"n{index}" });
                    },
                    state,
                    new VirtualOptions { StickyParent = TenParent }
                )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        state.Scroll.ScrollTo(new Vector2(0, 10_070));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        more.Set(true);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Rect box = app.AccessibilityOf(app.Find("row501")).Bounds;

        Assert.Equal(20, box.Y);
        Assert.Equal(app.Frames.WindowBox(app.Find("row501").Node), box);
    }

    /// <summary>
    /// In a list that scrolls horizontally, the rows of a chain stay at the viewport's left over the rows that scroll, and a row pushed
    /// out slides left: they are drawn and hit there, and their boxes in the window and in the accessibility tree are there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 300 x 200 that scrolls horizontally, holding a list of 10,000 rows 20 wide in the trees of ten of the tests above, each
    ///   row with a node of the accessibility tree. The accessibility tree is made.
    ///
    /// Steps:
    /// - Scroll to 10,070 (child 5 starts 30 from the left and pushes row 501 left to 10); bring the accessibility tree up to date;
    ///   read the rows hit at 5 and 25 from the left, 100 down, and row 501's box in the window and in the accessibility tree.
    ///
    /// Expected:
    /// - Rows 500 and 501; both boxes at 10 from the left and 0 down.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sticky_HorizontalList_StaysAtTheLeft_AndIsPushedLeft()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(300)
                .Height(200)
                .Overflow(Overflow.Scroll, Overflow.Visible)
                .VirtualFor(
                    items,
                    static i => i,
                    static item =>
                    {
                        int index = item.Get();
                        return Box()
                            .Width(20)
                            .TestId($"row{index}")
                            .Focusable()
                            .Accessible(new AccessibilityInfo { Role = SemanticsRole.ListItem, Name = $"n{index}" });
                    },
                    state,
                    new VirtualOptions { StickyParent = TenParent }
                )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        state.Scroll.ScrollTo(new Vector2(10_070, 0));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        Rect window = app.Frames.WindowBox(app.Find("row501").Node);
        Rect box = app.AccessibilityOf(app.Find("row501")).Bounds;

        Assert.Equal(["row500", "row501"], [HitAt(app, 100, 5), HitAt(app, 100, 25)]);
        Assert.Equal((10f, 0f), (window.X, window.Y));
        Assert.Equal(window, box);
    }

    /// <summary>
    /// A wheel's scroll whose rows stay the same, over a list that nests its rows' accessibility nodes under nodes written for items
    /// with no row, allocates nothing with the accessibility tree made (design §13.1, "The list and data group", measurement 10).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the nesting tests, with the items' information; the accessibility tree is made; scrolled to 10,375 (items 500
    ///   and 505 written without rows); warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: wheel 4 px down or up by the iteration's number
    ///   over the list, settle, and bring the accessibility tree up to date.
    ///
    /// Expected:
    /// - Item 500's node is still written without a row after the warm-up; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Outline_WheelKeepingTheRows_AllocatesNothing()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => list = OutlineList(items, state, withItems: true));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        state.Scroll.ScrollTo(new Vector2(0, 10_375));
        _ = app.PumpAndSettle();
        void Step(int index)
        {
            Wheel(app, index % 2 == 0 ? 4 : -4);
            _ = app.PumpAndSettle();
            _ = app.AccessibilityTree();
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.StartsWith("n500*(", Outline(tree.Find(list.Node)!));
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// A scroll that swaps a row of a list that nests its rows' nodes, each row holding a node of its own, allocates the same in the
    /// accessibility stage of each frame: the buffer a row's node finds its children into is given back when the node is made, so it
    /// does not grow with the frames (Issue #1124).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the nesting tests, each row a TreeItem holding a box of the role Button "go N"; the accessibility tree made;
    ///   scrolled to 10,000.
    ///
    /// Steps:
    /// - 1,040 frames, the first 40 to warm up: scroll to 10,020 or 10,000 by the frame's number, which takes out one row and makes
    ///   another; materialize the rows and run the layout pass as a frame does; then count the bytes this thread allocates in the
    ///   accessibility stage (UpdateAccessibility), read the row nodes the stage made, and read how much of the buffer for the
    ///   children found is still taken after the stage (and after the tree was made).
    /// - The bytes are counted with GC.GetAllocatedBytesForCurrentThread, not PerformanceAssert: the steady state allocates the new
    ///   row's nodes in each frame.
    /// - End a background GC in progress (<see cref="PerformanceAssert.EndBackgroundGc"/>) before the first counted frame.
    ///
    /// Expected:
    /// - Each measured stage made one row's node, holding its button; every stage allocated the same bytes; none of the buffer is
    ///   taken after the tree is made or after any stage. A row's node made by the list's outline that kept its share of the buffer
    ///   raised what is taken by one each frame, and each time the buffer doubled, that frame allocated more.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Outline_ScrollSwappingARowWithANodeInside_AllocatesTheSameInEachFrame()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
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
                        Element go = Box()
                            .Width(20)
                            .Height(20)
                            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = $"go {index}" });
                        return Box(go).Height(20).Accessible(ItemInfo(index));
                    },
                    state,
                    new VirtualOptions { AccessibleParent = TenParent, AccessibleItem = static i => ItemInfos[i] }
                )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree accessibility = app.AccessibilityTree();
        state.Scroll.ScrollTo(new Vector2(0, 10_000));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        UiTree tree = app.Tree;
        var bytes = new long[1_000];
        int made = 0;
        int taken = accessibility.ChildrenScratchTaken;
        for (int i = -40; i < bytes.Length; i++)
        {
            state.Scroll.ScrollTo(new Vector2(0, (i & 1) == 0 ? 10_020 : 10_000));
            _ = tree.Materialize(0);
            LayoutEngine.RunLayoutPass(tree);
            for (int round = 1; round <= 8 && tree.Materialize(round); round++)
            {
                LayoutEngine.RunLayoutPass(tree);
            }

            NodeHandle first = tree.Nodes.GetRef(list.Node).FirstChild;
            NodeHandle last = tree.Nodes.GetRef(list.Node).LastChild;
            AccessibilityNode? before = accessibility.Find((i & 1) == 0 ? last : first);
            if (i == 0)
            {
                PerformanceAssert.EndBackgroundGc();
            }

            long start = GC.GetAllocatedBytesForCurrentThread();
            tree.MainWindow.UpdateAccessibility();
            long end = GC.GetAllocatedBytesForCurrentThread();
            taken = Math.Max(taken, accessibility.ChildrenScratchTaken);
            if (i >= 0)
            {
                bytes[i] = end - start;
                AccessibilityNode? after = accessibility.Find((i & 1) == 0 ? last : first);
                made += before is null && after is { Children.Count: 1 } ? 1 : 0;
            }
        }

        _ = app.PumpAndSettle();

        Assert.Equal((1_000, bytes.Max(), 0), (made, bytes.Min(), taken));
    }

    /// <summary>
    /// A node written for an item with no row keeps its number while it is in the tree, and the list forgets the number when the
    /// node leaves: the list holds the numbers of the nodes in the tree only, not one for each item scrolled past.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the nesting tests, with the items' information; the accessibility tree is made.
    ///
    /// Steps:
    /// - Scroll to 10,375 and read the number (<c>ChildKey</c>) of item 500's node; scroll to 10,385 and read it again. Scroll to 0
    ///   (the node leaves), back to 10,375, and read it again.
    ///
    /// Expected:
    /// - The same number at 10,375 and 10,385; another number after the node left and came back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Outline_NodeThatLeaves_GivesBackItsNumber()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => list = OutlineList(items, state, withItems: true));
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        int? NumberAt(float y)
        {
            state.Scroll.ScrollTo(new Vector2(0, y));
            _ = app.PumpAndSettle();
            _ = app.AccessibilityTree();
            return y == 0 ? null : tree.Find(list.Node)!.Outline[0].ChildKey;
        }

        int? first = NumberAt(10_375);
        int? kept = NumberAt(10_385);
        _ = NumberAt(0);
        int? again = NumberAt(10_375);

        Assert.NotNull(first);
        Assert.Equal(first, kept);
        Assert.NotNull(again);
        Assert.NotEqual(first, again);
    }

    /// <summary>
    /// A list that nests its rows writes the place its function gives on each item's node, and the count its function gives on each
    /// node that holds items, the list's own included (design §4.4.1, "The place and the count"); a node's own information wins, a
    /// value below 0 counts as none, and a list that does not nest its rows reads neither function.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the trees of ten above, with places and counts in the sibling sets (a root's place among the roots, 1,000 roots
    ///   under the list; a root holds 2, item 1 holds 3, item 5 holds 4); item 3's row gives its own place 9 and count 8, and item 4's
    ///   place is -5. A flat list of 100 rows in the same window gives the same functions with no AccessibleParent. The accessibility
    ///   tree is made.
    ///
    /// Steps:
    /// - Read the list's node and the nodes of rows 0, 2, 3, 4, 5, and 7. Scroll to 10,375; read the nodes written for items 500 and
    ///   505, which have no rows. Read the flat list's node and its row 7's node. Scroll to 0, and take the first ten items out, so
    ///   that the root 20 is the second root, still under the list with its row kept; read its node.
    ///
    /// Expected (places as AccessKit counts them, from 0; -1 for none):
    /// - The list holds 1,000. Row 0: place 0, holds 2; row 2: place 0, none; row 3: place 8, holds 8; row 4: no place; row 5: place
    ///   1, holds 4; row 7: place 1. Item 500: place 50, holds 2; item 505: place 1, holds 4. The flat list holds 100, and its row 7
    ///   has place 7. Root 20 then has place 1 and holds 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Outline_PlacesAndCounts_FromTheListsFunctions()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10_000);
        var state = new VirtualListState();
        Element list = default;
        Element flat = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            list = CountedList(items, state, nested: true);
            flat = CountedList(Items(0, 100), new VirtualListState(), nested: false);
            return Row(list, flat);
        });
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        (int, int) Read(int index)
        {
            AccessibilityNode node = tree.Find(app.Find($"row{index}").Node)!;
            return (node.PositionInSet, node.SizeOfSet);
        }

        int holds = tree.Find(list.Node)!.SizeOfSet;
        (int, int)[] rows = [Read(0), Read(2), Read(3), Read(4), Read(5), Read(7)];
        state.Scroll.ScrollTo(new Vector2(0, 10_375));
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        AccessibilityNode item500 = tree.Find(list.Node)!.Outline[0];
        AccessibilityNode item505 = item500.Outline[0];
        AccessibilityNode flatNode = tree.Find(flat.Node)!;
        AccessibilityNode flatRow = tree.Find(app.Find("flat7").Node)!;
        state.Scroll.ScrollTo(Vector2.Zero);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        items.Set([.. Enumerable.Range(10, 9_990)]);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        (int, int) moved = Read(20);

        Assert.Equal(1_000, holds);
        Assert.Equal([(0, 2), (0, -1), (8, 8), (-1, -1), (1, 4), (1, -1)], rows);
        Assert.Equal((true, 50, 2), (item500.ChildKey is not null, item500.PositionInSet, item500.SizeOfSet));
        Assert.Equal((1, 4), (item505.PositionInSet, item505.SizeOfSet));
        Assert.Equal((100, 7), (flatNode.SizeOfSet, flatRow.PositionInSet));
        Assert.Equal((1, 2), moved);
    }

    /// <summary>
    /// A change of the items that changes the count a row's node holds is written on that node though the row neither moves nor
    /// changes: the list's update reads its functions again for each row it keeps (design §4.4.1, "The place and the count").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list that nests its rows, of one tree of ten (items 0 to 9, rows 20 high); its count function gives item 5 the number of
    ///   its children among the items. The accessibility tree is made.
    ///
    /// Steps:
    /// - Read row 5's count. Take item 9 out (row 5 stays where it is); read row 5's count and the box of its node.
    ///
    /// Expected:
    /// - 4, then 3, with the same box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Outline_ItemsChange_WritesTheCountOfARowThatStays()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(300)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    static item =>
                    {
                        // A row's item is its index and never changes.
                        int index = item.Get();
                        return Box().Height(20).TestId($"row{index}").Accessible(ItemInfos[index]);
                    },
                    new VirtualListState(),
                    new VirtualOptions
                    {
                        AccessibleParent = TenParent,
                        AccessiblePlace = TenPlace,

                        // Item 5's children are those of items 6 to 9 that are in the list.
                        AccessibleCount = i => i == 5 ? items.Peek().Count - 6 : TenCount(i),
                    }
                )
        );
        _ = app.PumpAndSettle();
        AccessibilityTree tree = app.AccessibilityTree();
        AccessibilityNode row = tree.Find(app.Find("row5").Node)!;
        (int Count, Rect Box) before = (row.SizeOfSet, row.Bounds);
        items.Set([.. Enumerable.Range(0, 9)]);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();

        Assert.Equal(4, before.Count);
        Assert.Equal((3, before.Box), (row.SizeOfSet, row.Bounds));
    }

    // A list of the trees of ten, of the role Tree, whose rows are TreeItems with places and counts in their sibling sets from the
    // list's functions; item 3's row gives its own place and count, and item 4's place is below 0. With nested false, the rows are
    // not nested and their test IDs are "flat" and the item.
    private static Element CountedList(Signal<IReadOnlyList<int>> items, VirtualListState state, bool nested) =>
        Box()
            .Width(200)
            .Height(300)
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .Accessible(new AccessibilityInfo { Role = SemanticsRole.Tree })
            .VirtualFor(
                items,
                static i => i,
                item =>
                {
                    int index = item.Get();
                    return Box().Height(20).TestId(nested ? $"row{index}" : $"flat{index}").Accessible(index == 3 ? OwnCounts : ItemInfos[index]);
                },
                state,
                new VirtualOptions
                {
                    AccessibleParent = nested ? TenParent : null,
                    AccessiblePlace = TenPlace,
                    AccessibleCount = TenCount,
                }
            );

    private static readonly AccessibilityInfo OwnCounts = ItemInfo(3) with { PositionInSet = 9, SizeOfSet = 8 };

    // An item's place in its sibling set in the trees of ten, from 1; -5 for item 4.
    private static int TenPlace(int index) =>
        (index % 10) switch
        {
            0 => (index / 10) + 1,
            1 or 2 or 6 => 1,
            5 or 3 or 7 => 2,
            4 => -5,
            8 => 3,
            _ => 4,
        };

    // The number of items under an item in the trees of ten, or under the list (-1).
    private static int TenCount(int index) =>
        index < 0
            ? 1_000
            : (index % 10) switch
            {
                0 => 2,
                1 => 3,
                5 => 4,
                _ => 0,
            };

    // The parent of an item in trees of ten: each ten is a root (0), two children (1 and 5), and their children (2 to 4, 6 to 9).
    private static int TenParent(int index)
    {
        int root = index - (index % 10);
        return (index % 10) switch
        {
            0 => -1,
            1 or 5 => root,
            < 5 => root + 1,
            _ => root + 5,
        };
    }

    // The level of an item in the trees of ten, from 1.
    private static int TenLevel(int index) =>
        (index % 10) switch
        {
            0 => 1,
            1 or 5 => 2,
            _ => 3,
        };

    // The parent of an item in groups of 100: the group's first item, the header, or -1 for the header.
    private static int GroupParent(int index) => index % 100 == 0 ? -1 : index - (index % 100);

    // A box 200 x 300 that scrolls vertically, with a focusable row 20 high for each item whose test ID is "row" and the item (a row
    // with no input is not hit), each item's parent staying at the start; with tallRoots, each item whose index is a multiple of 20 is
    // 60 high.
    private static Element TreeList(Signal<IReadOnlyList<int>> items, VirtualListState state, Func<int, int> parent, bool tallRoots = false) =>
        Box()
            .Width(200)
            .Height(300)
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .VirtualFor(
                items,
                static i => i,
                item => Box().Height(tallRoots && item.Get() % 20 == 0 ? 60 : 20).TestId($"row{item.Get()}").Focusable(),
                state,
                new VirtualOptions { StickyParent = parent }
            );

    // The list of TreeList in the trees of ten, of the role Tree, whose rows are TreeItems named "n" and the item with their level,
    // nested in the accessibility tree; with the same information for items whose rows are not made (ItemInfos), or none.
    private static Element OutlineList(Signal<IReadOnlyList<int>> items, VirtualListState state, bool withItems) =>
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
                    return Box().Height(20).TestId($"row{index}").Accessible(ItemInfo(index));
                },
                state,
                new VirtualOptions
                {
                    StickyParent = TenParent,
                    AccessibleParent = TenParent,
                    AccessibleItem = withItems ? static i => ItemInfos[i] : null,
                }
            );

    // The information of each of the 10,000 items, made once, as an app that keeps it would: a function that made it at each call would
    // allocate its name in each frame that writes a node for an item with no row.
    private static readonly AccessibilityInfo[] ItemInfos = [.. Enumerable.Range(0, 10_000).Select(ItemInfo)];

    private static AccessibilityInfo ItemInfo(int index) =>
        new()
        {
            Role = SemanticsRole.TreeItem,
            Name = $"n{index}",
            Level = TenLevel(index),
        };

    // A node's outline: each node's name (or role), with a * when it has no row, and its own outline in parentheses.
    private static string Outline(AccessibilityNode node)
    {
        var text = new StringBuilder();
        for (int i = 0; i < node.OutlineCount; i++)
        {
            AccessibilityNode child = node.Outline[i];
            _ = text.Append(i == 0 ? string.Empty : " ").Append(child.Name ?? child.Role.ToString());
            _ = text.Append(child.ChildKey is null ? string.Empty : "*");
            if (child.OutlineCount > 0)
            {
                _ = text.Append('(').Append(Outline(child)).Append(')');
            }
        }

        return text.ToString();
    }

    // The test ID of the node the frames hit at a point, a distance down and 100 across unless given.
    private static string HitAt(HeadlessApp app, int y, int x = 100) => app.Tree.TestIdOf(app.Frames.List.HitTest(x, y)) ?? "none";

    // A wheel's scroll over the list, by a distance down.
    private static void Wheel(HeadlessApp app, float delta) =>
        app.Input.Handle(
            new PointerInput(
                PointerInputKind.Wheel,
                100,
                150,
                PointerButton.None,
                PointerButtons.None,
                KeyModifiers.None,
                0,
                TimeSpan.Zero,
                PointerType.Mouse,
                new Vector2(0, delta)
            )
        );

    // A list whose rows hold a child that takes the focus, a Tab stop unless tabStop is false; the row's root takes the focus without
    // being a Tab stop when root is true.
    private static Element Nested(Signal<IReadOnlyList<int>> items, VirtualListState state, bool root, bool tabStop = true) =>
        Box()
            .Width(200)
            .Height(100)
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .VirtualFor(
                items,
                static i => i,
                item =>
                {
                    Element row = Column(Box().Height(10).Focusable().TabStop(tabStop).TestId($"child{item.Get()}"))
                        .Height(20)
                        .TestId($"row{item.Get()}");
                    return root ? row.Focusable().TabStop(false) : row;
                },
                state
            );
}
