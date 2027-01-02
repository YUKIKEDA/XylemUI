using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// Virtualized lists whose rows loop (design §3.4, "回る一覧"; row B12's rolling columns): the positions and the rows that
// show them, the move back near the ends, the rest at the end of a drag, the box's length in rows, the room at the ends of a list
// that does not loop, an update of the items, the rows' one length, a row focused by its index, and the cost of a scroll that
// crosses rows.
public sealed partial class VirtualListTests
{
    // Where the fling test's list starts (11,940), and where the drag alone would come to rest (11,960).
    private static readonly float[] FlingStartAndDragRest = [11_940f, 11_960f];

    /// <summary>
    /// A list that loops has its items' count times 100 positions, position i showing item i mod n; its rows are made once, one
    /// copy of the items, and a scroll moves them without making any.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list that loops, of 12 items whose rows are 20 high, in a box 140 high (7 rows) that scrolls; the rows made counted.
    ///
    /// Steps:
    /// - Read the positions' count, the rows' count, and the rows made. Move to position 605 at the top; read the row at the top and
    ///   its position. Move to positions 611 and 600 at the top; read the rows made and the box's rows.
    ///
    /// Expected:
    /// - 1,200 positions and 12 rows, 12 made. Item 5's row at 605's place (12,100). After the other moves still 12 made, and the
    ///   box holds the 12 rows around the viewport's middle after 600 (12,070, position 603): positions 597 to 608.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_PositionsRepeatTheItems_RowsMadeOnce()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        int made = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => LoopList(items, state, new VirtualOptions { Loop = true }, () => made++));
        _ = app.PumpAndSettle();
        (int count, int rows, int first) = (state.Host!.Count, Rows(app).Count, made);

        state.ScrollToIndex(605, ScrollAlign.Top);
        _ = app.PumpAndSettle();
        string? top = app.Tree.TestIdOf(state.Host!.RowOf(605));
        float at = state.Scroll.Offset.Get().Y;
        state.ScrollToIndex(611, ScrollAlign.Top);
        _ = app.PumpAndSettle();
        state.ScrollToIndex(600, ScrollAlign.Top);
        _ = app.PumpAndSettle();

        Assert.Equal((1_200, 12, 12), (count, rows, first));
        Assert.Equal(("row5", 12_100f), (top, at));
        Assert.Equal(12, made);
        Assert.Equal((597, 608, 12), Rows(app));
    }

    /// <summary>
    /// Bringing a row into view in a list whose position is a value, which reuses its rows, leaves the list where it is, and scrolls
    /// the view around it so that the list shows (design §3.4, "行を使い回す列"; Issue #1934).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A view 200 high that scrolls, with a box 300 high over a list of 12 items that loops and reuses its rows, 140 high.
    ///
    /// Steps:
    /// - Move the list to position 605 at the top; bring its first row, above those that show, into view; settle; read the two
    ///   positions.
    ///
    /// Expected:
    /// - The list at 12,100 still; the view at 240, where the list's end is at the view's end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ReusedRows_BroughtIntoView_ShowTheListAndDoNotScrollIt()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        var outer = new ScrollState();
        var options = new VirtualOptions { Loop = true, RowsReused = static () => { } };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            ScrollView(Column(Box().Height(300).FlexShrink(0), LoopList(items, state, options).FlexShrink(0)), outer).Height(200)
        );
        _ = app.PumpAndSettle();
        state.ScrollToIndex(605, ScrollAlign.Top);
        _ = app.PumpAndSettle();

        app.Tree.MainWindow.Focus.BringIntoView(state.Host!.RowOf(604));
        _ = app.PumpAndSettle();

        Assert.Equal((12_100f, 240f), (state.Scroll.Offset.Get().Y, outer.Offset.Get().Y));
    }

    /// <summary>
    /// An update with as many items gives each row of the ring its slot's new item and makes no row; an update with another number of
    /// items makes the ring again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the test above, its rows' item signals kept in the order they are made.
    ///
    /// Steps:
    /// - Read the rows made and their items. Set the items to 100 to 111 and read them again. Set the items to 0 to 5 and read the
    ///   rows made and the box's rows. Set the items to 10 to 15 and read the items of the rows made last.
    ///
    /// Expected:
    /// - 12 rows showing 0 to 11; after the first update still 12 made, showing 100 to 111; after the second, 12 more made (two
    ///   copies of the 6 items fill the 9 rows the viewport needs) and 12 rows in the box; after the third, no more made, and the
    ///   new rows show 10 to 15 twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_Update_GivesTheRowsTheNewItems_OrMakesTheRingAgain()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        var values = new List<IReadOnlySignal<int>>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    item =>
                    {
                        values.Add(item);
                        return Box().Height(20);
                    },
                    state,
                    new VirtualOptions { Loop = true }
                )
        );
        _ = app.PumpAndSettle();
        int[] before = [.. values.Select(static v => v.Get())];

        items.Set([.. Enumerable.Range(100, 12)]);
        _ = app.PumpAndSettle();
        (int made, int[] after) = (values.Count, [.. values.Select(static v => v.Get())]);
        items.Set([.. Enumerable.Range(0, 6)]);
        _ = app.PumpAndSettle();
        (int remade, int rows) = (values.Count, Rows(app).Count);
        items.Set([.. Enumerable.Range(10, 6)]);
        _ = app.PumpAndSettle();

        Assert.Equal(Enumerable.Range(0, 12), before);
        Assert.Equal(12, made);
        Assert.Equal(Enumerable.Range(100, 12), after);
        Assert.Equal((24, 12, 24), (remade, rows, values.Count));
        Assert.Equal(Enumerable.Range(10, 6).Concat(Enumerable.Range(10, 6)), values.Skip(12).Select(static v => v.Get()));
    }

    /// <summary>
    /// An update whose items give a key twice is reported, and the list keeps the items before it: no row takes a new item and none
    /// is made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the first test, its rows' item signals kept in the order they are made; the reports the test takes
    ///   (HeadlessSession.TakeExceptions).
    ///
    /// Steps:
    /// - Set the items to 12 whose first two are 1; settle; read the reports, the rows made, and their items.
    ///
    /// Expected:
    /// - One <see cref="InvalidOperationException"/> reported; still 12 rows made, showing 0 to 11.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_KeyGivenTwice_IsReported_AndTheItemsStay()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var values = new List<IReadOnlySignal<int>>();
        var reported = new List<Exception>();
        try
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
                Box()
                    .Width(200)
                    .Height(140)
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(
                        items,
                        static i => i,
                        item =>
                        {
                            values.Add(item);
                            return Box().Height(20);
                        },
                        new VirtualListState(),
                        new VirtualOptions { Loop = true }
                    )
            );
            _ = app.PumpAndSettle();
            items.Set([1, 1, .. Enumerable.Range(2, 10)]);
            _ = app.PumpAndSettle();

            reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            Assert.IsType<InvalidOperationException>(Assert.Single(reported));
            Assert.Equal(Enumerable.Range(0, 12), values.Select(static v => v.Get()));
        }
        finally
        {
            reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
        }
    }

    /// <summary>
    /// The rows take one length, the first row's laid out, when they differ and no fixed length is given: the positions are spaced
    /// by it, and every row is laid out at it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list that loops, of 12 items whose first row is 20 high and the others 40, in a box 140 high that scrolls.
    ///
    /// Steps:
    /// - Settle; read the rows' length. Move to position 605 at the top; read the position and the height item 5's row was laid out
    ///   with.
    ///
    /// Expected:
    /// - 20; 12,100 (605 rows of 20); 20: item 5's row, 40 high by its own style, is laid out at the first row's length.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_RowsOfOtherLengths_TakeTheFirstRowsLength()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(items, static i => i, static item => Box().Height(item.Get() == 0 ? 20 : 40), state, new VirtualOptions { Loop = true })
        );
        _ = app.PumpAndSettle();
        float? extent = state.Host!.FixedExtent;
        state.ScrollToIndex(605, ScrollAlign.Top);
        _ = app.PumpAndSettle();

        float height = app.Tree.Nodes.GetRef(state.Host!.RowOf(605)).Layout.Rect.Height;

        Assert.Equal((20f, 12_100f, 20f), (extent, state.Scroll.Offset.Get().Y, height));
    }

    /// <summary>
    /// Near either end, a list that loops moves its position back to the middle by whole copies of the items, so the same items show
    /// where they were (as Avalonia's picker panel moves back by 50 cycles).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the test above.
    ///
    /// Steps:
    /// - Move to position 1,190 at the top, and to position 3 at the top; after each, read the item at the top and the position.
    ///
    /// Expected:
    /// - Item 2 (1,190 mod 12) at the top, at a position 588 rows (49 copies) less than 1,190's (23,800): 12,040 (602). Item 3 at
    ///   the top 588 rows more than 3's: 11,820 (591). The move back is the multiple of 12 rows nearest to the middle (600).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_NearTheEnds_MovesBackByWholeCopies()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => LoopList(items, state, new VirtualOptions { Loop = true }));
        _ = app.PumpAndSettle();

        state.ScrollToIndex(1_190, ScrollAlign.Top);
        _ = app.PumpAndSettle();
        (string? end, float endAt) = (TopRow(app, state), state.Scroll.Offset.Get().Y);
        state.ScrollToIndex(3, ScrollAlign.Top);
        _ = app.PumpAndSettle();

        Assert.Equal(("row2", 12_040f), (end, endAt));
        Assert.Equal(("row3", 11_820f), (TopRow(app, state), state.Scroll.Offset.Get().Y));
    }

    /// <summary>
    /// A touch drag that ends between rows comes to rest with the row at the middle centered; a list that does not loop does not
    /// move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the test above, its position 600 centered (11,940); a plain list of 100 rows 20 high in a box 140 high.
    ///
    /// Steps:
    /// - On each, drag a touch from (100, 100) up 32 px in steps of 4 px at one step a millisecond, hold it 200 ms, and lift it;
    ///   settle, and read the position.
    ///
    /// Expected:
    /// - The drag starts at the move that crosses the 18 px slop (20 px) and moves the lists by the 12 px after it. The loop: from
    ///   11,952 its middle (12,022) is in position 601 (12,020 to 12,040), which comes to rest centered, at 11,960. The plain list:
    ///   12, where the drag left it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_DragEnd_SnapsTheMiddleRow()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => LoopList(items, state, new VirtualOptions { Loop = true }));
        _ = app.PumpAndSettle();
        state.ScrollToIndex(600, ScrollAlign.Center);
        _ = app.PumpAndSettle();
        float start = state.Scroll.Offset.Get().Y;
        TouchDrag(app, 100, 100, -32);
        float snapped = state.Scroll.Offset.Get().Y;

        var plain = new VirtualListState();
        await using HeadlessApp other = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(Items(0, 100), static i => i, static item => Box().Height(20), plain)
        );
        _ = other.PumpAndSettle();
        TouchDrag(other, 100, 100, -32);

        Assert.Equal(11_940f, start);
        Assert.Equal(11_960f, snapped);
        Assert.Equal(12f, plain.Scroll.Offset.Get().Y);
    }

    /// <summary>
    /// A fling that ends between rows comes to rest with the row at the middle centered, as a drag does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the first test, its position 600 centered (11,940).
    ///
    /// Steps:
    /// - Drag a touch from (100, 100) up 64 px in steps of 16 px a millisecond and lift it at once, so that it flings; settle, and
    ///   read the position.
    ///
    /// Expected:
    /// - A multiple of 20 (a row's place less 60, with that row centered), neither 11,940, where it started, nor 11,960, where the
    ///   drag alone comes to rest: the fling went on past it, and moved back to the middle by whole rings if it neared an end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_FlingEnd_SnapsTheMiddleRow()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => LoopList(items, state, new VirtualOptions { Loop = true }));
        _ = app.PumpAndSettle();
        state.ScrollToIndex(600, ScrollAlign.Center);
        _ = app.PumpAndSettle();
        TouchDrag(app, 100, 100, -64, step: 16, hold: 0);
        float rest = state.Scroll.Offset.Get().Y;

        Assert.DoesNotContain(rest, FlingStartAndDragRest);
        Assert.Equal(0f, rest % 20f);
    }

    /// <summary>
    /// A list with viewport rows that does not loop (the year column) snaps too: a drag that ends between rows comes to rest with the
    /// row at the middle centered.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list that does not loop, of 10 items whose rows are 20 high, with 7 viewport rows (140 high, 60 of room at each end);
    ///   item 5 centered (100).
    ///
    /// Steps:
    /// - Drag a touch from (100, 100) up 32 px in steps of 4 px a millisecond, hold it 200 ms, and lift it; settle, and read the
    ///   position.
    ///
    /// Expected:
    /// - The drag moves the list by 12 px to 112, whose middle (182) is in item 6 (180 to 200); item 6 comes to rest centered, at
    ///   120.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ViewportRows_DragEnd_SnapsTheMiddleRow()
    {
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(Items(0, 10), static i => i, static item => Box().Height(20), state, new VirtualOptions { ViewportRows = 7 })
        );
        _ = app.PumpAndSettle();
        state.ScrollToIndex(5, ScrollAlign.Center);
        _ = app.PumpAndSettle();
        float start = state.Scroll.Offset.Get().Y;
        TouchDrag(app, 100, 100, -32);

        Assert.Equal((100f, 120f), (start, state.Scroll.Offset.Get().Y));
    }

    /// <summary>
    /// With a number of viewport rows, the box takes that many rows' length once a row is measured; a list that does not loop then
    /// has half of them of room before its first row and after its last, so that each can come to the middle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list that does not loop, of 10 items whose rows are 20 high, in a box with no height that scrolls, with 7 viewport rows.
    ///
    /// Steps:
    /// - Settle; read the box's height. Center item 0 and read the position; center item 9 and read the position and the most it
    ///   scrolls.
    ///
    /// Expected:
    /// - 140; 0 (three rows of room above item 0); 180 (item 9 at 240, less 60), which is also the most (16 rows less 7).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ViewportRows_SizeTheBox_AndLeaveRoomAtTheEnds()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10);
        var state = new VirtualListState();
        Element box = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = Box()
                .Width(200)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    static item => Box().Height(20).TestId($"row{item.Get()}"),
                    state,
                    new VirtualOptions { ViewportRows = 7 }
                )
        );
        _ = app.PumpAndSettle();
        float height = app.Tree.Nodes.GetRef(box.Node).Layout.Rect.Height;
        state.ScrollToIndex(0, ScrollAlign.Center);
        _ = app.PumpAndSettle();
        float first = state.Scroll.Offset.Get().Y;
        state.ScrollToIndex(9, ScrollAlign.Center);
        _ = app.PumpAndSettle();

        Assert.Equal((140f, 0f), (height, first));
        Assert.Equal((180f, 180f), (state.Scroll.Offset.Get().Y, state.Scroll.MaxOffset.Get().Y));
    }

    /// <summary>
    /// A list that loops takes no StickyParent and no AccessibleParent: the call throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a list that loops with a StickyParent, and one with an AccessibleParent.
    ///
    /// Expected:
    /// - ArgumentException for each; the app's root reports it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_WithStickyOrAccessibleParent_Throws()
    {
        var thrown = new List<Type>();
        foreach (
            VirtualOptions options in new[]
            {
                new VirtualOptions { Loop = true, StickyParent = static _ => -1 },
                new VirtualOptions { Loop = true, AccessibleParent = static _ => -1 },
            }
        )
        {
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                try
                {
                    return LoopList(Items(0, 12), new VirtualListState(), options);
                }
                catch (ArgumentException exception)
                {
                    thrown.Add(exception.GetType());
                    return Box();
                }
            });
        }

        Assert.Equal([typeof(ArgumentException), typeof(ArgumentException)], thrown);
    }

    /// <summary>
    /// A scroll of a list that loops by whole rows, which moves its rows around the ring, allocates nothing, with the accessibility
    /// tree made (design §13.1, "測るもの": the rolling column's scroll frame).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the first test, each row a box with a text, its position 600 at the top; the accessibility tree made; warmed up
    ///   with the iterations.
    ///
    /// Steps:
    /// - Move to the top position 601 and read the box's first row; move back and read it again. Then 1,000 iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>: move to the top position 601 or 600 by the iteration's number, and settle.
    ///
    /// Expected:
    /// - The box's first row differs after the move back (the ring's rows were moved round); 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_ScrollAcrossRowsWithTheTree_AllocatesNothing()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    static item => Box(Elements.Text(() => $"row {item.Get()}")).Height(20).TestId($"row{item.Get()}"),
                    state,
                    new VirtualOptions { Loop = true }
                )
        );
        _ = app.PumpAndSettle();
        state.ScrollToIndex(600, ScrollAlign.Top);
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        void Step(int index)
        {
            state.ScrollToIndex((index & 1) == 0 ? 601 : 600, ScrollAlign.Top);
            _ = app.PumpAndSettle();
        }

        Step(0);
        NodeHandle first = app.Tree.Nodes.GetRef(state.Scroll.Node).FirstChild;
        Step(1);
        bool moved = first != app.Tree.Nodes.GetRef(state.Scroll.Node).FirstChild;
        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        Assert.True(moved);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// A scroll near either end, which moves the position back to the middle by whole rings and moves every row, allocates nothing,
    /// with the accessibility tree made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of the test above, with the accessibility tree made; warmed up with the iterations.
    ///
    /// Steps:
    /// - Move to the top position 1,190 and read the position; then to 3. Then 1,000 iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>: move to the top position 1,190 or 3 by the iteration's number, and settle.
    ///
    /// Expected:
    /// - 12,040, moved back (as in the test of the move back); 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_MoveBackWithTheTree_AllocatesNothing()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    static item => Box(Elements.Text(() => $"row {item.Get()}")).Height(20).TestId($"row{item.Get()}"),
                    state,
                    new VirtualOptions { Loop = true }
                )
        );
        _ = app.PumpAndSettle();
        _ = app.AccessibilityTree();
        void Step(int index)
        {
            state.ScrollToIndex((index & 1) == 0 ? 1_190 : 3, ScrollAlign.Top);
            _ = app.PumpAndSettle();
        }

        Step(0);
        float back = state.Scroll.Offset.Get().Y;
        Step(1);
        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        Assert.Equal(12_040f, back);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// In a list that loops, a row whose root does not take the focus and whose parts are all no Tab stops gives the focus to its
    /// first part that takes it, as a list that does not loop does (design §13.1, "Focus and Tab"; §7.1, ".TabStop(false)").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A list that loops, of 12 items whose rows are 20 high and do not take the focus, each with a child that takes the focus but
    ///   is no Tab stop, in a box 140 high that scrolls.
    ///
    /// Steps:
    /// - Call FocusIndex(605, Top); read its result and the node with the focus.
    ///
    /// Expected:
    /// - True, child5 (position 605 shows item 5).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Loop_FocusIndex_RowWhosePartsAreNoTabStops_FocusesItsFirstPart()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 12);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(200)
                .Height(140)
                .Overflow(Overflow.Visible, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    static item => Column(Box().Height(10).Focusable().TabStop(false).TestId($"child{item.Get()}")).Height(20),
                    state,
                    new VirtualOptions { Loop = true }
                )
        );
        _ = app.PumpAndSettle();

        bool focused = state.FocusIndex(605, ScrollAlign.Top);
        string? child = app.Tree.TestIdOf(app.Tree.MainWindow.Focus.Focused);
        _ = app.PumpAndSettle();

        Assert.True(focused);
        Assert.Equal("child5", child);
    }

    private static Element LoopList(Signal<IReadOnlyList<int>> items, VirtualListState state, VirtualOptions options, Action? made = null) =>
        Box()
            .Width(200)
            .Height(140)
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .VirtualFor(
                items,
                static i => i,
                item =>
                {
                    made?.Invoke();
                    return Box().Height(20).TestId($"row{item.Get()}");
                },
                state,
                options
            );

    // The test id of the row at the top of the list's viewport.
    private static string? TopRow(HeadlessApp app, VirtualListState state) =>
        app.Tree.TestIdOf(state.Host!.RowOf(state.IndexAt(state.Scroll.Offset.Get().Y + 1)));

    // A touch's drag by a distance along y, in steps a millisecond apart (4 px by default), held before it lifts (200 ms by default,
    // so that it does not fling).
    private static void TouchDrag(HeadlessApp app, int x, int y, int distance, int step = 4, int hold = 200)
    {
        void Send(PointerInputKind kind, int at) =>
            app.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    at,
                    kind == PointerInputKind.Move ? PointerButton.None : PointerButton.Left,
                    kind == PointerInputKind.Up ? PointerButtons.None : PointerButtons.Left,
                    KeyModifiers.None,
                    kind == PointerInputKind.Move ? 0 : 1,
                    app.Time.Elapsed,
                    PointerType.Touch,
                    PointerId: 1
                )
            );

        Send(PointerInputKind.Down, y);
        step *= Math.Sign(distance);
        for (int moved = step; Math.Abs(moved) <= Math.Abs(distance); moved += step)
        {
            app.Time.Advance(TimeSpan.FromMilliseconds(1));
            Send(PointerInputKind.Move, y + moved);
            _ = app.PumpAndSettle();
        }

        app.Time.Advance(TimeSpan.FromMilliseconds(hold));
        Send(PointerInputKind.Up, y + distance);
        _ = app.PumpAndSettle();
    }
}
