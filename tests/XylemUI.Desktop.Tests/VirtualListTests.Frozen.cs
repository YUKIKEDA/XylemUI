using System.Numerics;
using XylemUI.Testing.XUnit;

namespace XylemUI.Desktop.Tests;

// The columns a table freezes at the start of its rows (row V2D's second implementation PR, design §3.4, "先頭の列の固定", the owner's
// answers of Issue #2021, comments 8087788939, 8087789248, 8087840075, and 8087951431): their cells are always made, and the draw and
// the hit test move them by the scroll across, with no layout; while they are as wide as the viewport or wider, nothing is frozen.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// The frozen columns' cells stay where they are in the window while the rows scroll across, and a scroll within the range lays
    /// nothing out; the other cells move, and the range starts past the frozen columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/> (columns 100 wide, cache 250), its first 2 columns
    ///   frozen; settled; the window boxes of the cells of row 0 and columns 0 and 1 read.
    ///
    /// Steps:
    /// - Scroll to 2,000 across; settle; read the range, the frozen number, and the two boxes. Wheel 4 px right; read the layout passes
    ///   of that frame, the two boxes again, and the box of the cell of column 22 before and after.
    ///
    /// Expected:
    /// - The range starts at 2 or later; 2 columns frozen; the same two boxes after each scroll; no layout pass for the wheel; the cell
    ///   of column 22 4 px further left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frozen_CellsStayInTheWindow_AndAScrollWithinTheRangeLaysNothingOut()
    {
        var table = new TableScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        table.Columns.FrozenCount = 2;
        _ = app.PumpAndSettle();
        Rect first = app.Tree.WindowBoxOf(app.Find("c0_0").Node);
        Rect second = app.Tree.WindowBoxOf(app.Find("c0_1").Node);

        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        IndexRange range = table.Columns.Range.Get();
        int frozen = table.Columns.Frozen.Get();
        Rect firstAway = app.Tree.WindowBoxOf(app.Find("c0_0").Node);
        Rect secondAway = app.Tree.WindowBoxOf(app.Find("c0_1").Node);
        Rect moving = app.Tree.WindowBoxOf(app.Find("c0_22").Node);
        Wheel(app, new Vector2(4, 0));
        int passes = app.Frames.LayoutPasses;
        Rect firstWheeled = app.Tree.WindowBoxOf(app.Find("c0_0").Node);
        Rect movedOn = app.Tree.WindowBoxOf(app.Find("c0_22").Node);

        Assert.True(range.Start >= 2, $"The range starts at {range.Start}.");
        Assert.Equal(2, frozen);
        Assert.Equal(first, firstAway);
        Assert.Equal(second, secondAway);
        Assert.Equal(first, firstWheeled);
        Assert.Equal(0, passes);
        Assert.Equal(moving.X - 4, movedOn.X);
    }

    /// <summary>
    /// The focus that comes to a frozen cell does not scroll the rows across, as the cell shows where it is; one that comes to another
    /// cell past the viewport does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, whose cells of row 0 take the focus, its first 2
    ///   columns frozen, scrolled to 2,000 across; settled.
    ///
    /// Steps:
    /// - Focus the cell of column 1; settle; read the position. Focus the last cell made in the range, and do the same.
    ///
    /// Expected:
    /// - 2,000; then further.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frozen_TheFocusInACell_DoesNotScrollAcross()
    {
        var table = new TableScene(decorate: static (row, _, cell) => row == 0 ? cell.Focusable() : cell);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        table.Columns.FrozenCount = 2;
        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();

        _ = app.Tree.MainWindow.Focus.Focus(app.Find("c0_1").Node);
        _ = app.PumpAndSettle();
        float frozen = table.State.Scroll.OffsetValue.X;
        IndexRange range = table.Columns.Range.Get();
        _ = app.Tree.MainWindow.Focus.Focus(app.Find($"c0_{range.End - 1}").Node);
        _ = app.PumpAndSettle();

        Assert.Equal(2_000, frozen);
        Assert.True(table.State.Scroll.OffsetValue.X > 2_000, $"The position is {table.State.Scroll.OffsetValue.X}.");
    }

    /// <summary>
    /// Frozen columns exactly as wide as the viewport freeze nothing, and one pixel narrower they freeze; the position across stays
    /// the same when that changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, scrolled to 500 across and settled; its viewport's
    ///   width read.
    ///
    /// Steps:
    /// - Make the first two columns as wide as the viewport together; freeze them; settle; read the frozen number and the position. Make
    ///   the second 1 px narrower; settle; read them again.
    ///
    /// Expected:
    /// - 0 frozen, position 500; then 2 frozen, position 500.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frozen_AsWideAsTheViewport_FreezesNothing_AndOnePixelNarrowerFreezes()
    {
        var table = new TableScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        table.State.Scroll.ScrollTo(new Vector2(500, 0));
        _ = app.PumpAndSettle();
        float viewport = table.State.Scroll.ViewportValue.Width;

        table.Columns.SetWidth(1, viewport - 100);
        table.Columns.FrozenCount = 2;
        _ = app.PumpAndSettle();
        (int Frozen, float X) equal = (table.Columns.Frozen.Get(), table.State.Scroll.OffsetValue.X);
        table.Columns.SetWidth(1, viewport - 101);
        _ = app.PumpAndSettle();
        (int Frozen, float X) narrower = (table.Columns.Frozen.Get(), table.State.Scroll.OffsetValue.X);

        Assert.Equal((0, 500f), equal);
        Assert.Equal((2, 500f), narrower);
    }

    /// <summary>
    /// A press where a frozen cell is drawn goes to it, not to the scrolled cell under it; its node of the accessibility tree is where
    /// it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, whose cells of row 0 log their presses and are
    ///   groups for assistive technology, its first 2 columns frozen; settled; the box of the cell of column 0 for assistive technology
    ///   read.
    ///
    /// Steps:
    /// - Scroll to 2,000 across; settle; read that box again. Scroll to 2,004 across, within the range, which makes no cell; settle;
    ///   read the box again; click the cell's center.
    ///
    /// Expected:
    /// - The same box both times; the press logged by the cell of column 0 alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frozen_APressAndTheAccessibilityTree_FindTheCellWhereItIsDrawn()
    {
        var log = new List<string>();
        var table = new TableScene(
            decorate: (row, column, cell) =>
                row == 0
                    ? cell.Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = $"c{column}" })
                        .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add($"c0_{column}"))
                    : cell
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        table.Columns.FrozenCount = 2;
        _ = app.PumpAndSettle();
        Rect bounds = app.AccessibilityOf(app.Find("c0_0")).Bounds;

        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        Rect away = app.AccessibilityOf(app.Find("c0_0")).Bounds;
        table.State.Scroll.ScrollTo(new Vector2(2_004, 0));
        _ = app.PumpAndSettle();
        Rect within = app.AccessibilityOf(app.Find("c0_0")).Bounds;
        app.Pointer.Click(app.Find("c0_0"));
        _ = app.PumpAndSettle();

        Assert.Equal((bounds, bounds), (away, within));
        Assert.Equal(["c0_0"], log);
    }

    /// <summary>
    /// A scroll across within the range of a table with frozen columns makes nothing and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, its first 2 columns frozen, scrolled to 2,040
    ///   across and settled; the cells made counted.
    ///
    /// Steps:
    /// - 20 wheels of 4 px right or left by turns, each settled; then 1,000 such iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>.
    ///
    /// Expected:
    /// - No cell was made; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frozen_ScrollAcross_AllocatesNothing()
    {
        var table = new TableScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        table.Columns.FrozenCount = 2;
        table.State.Scroll.ScrollTo(new Vector2(2_040, 0));
        _ = app.PumpAndSettle();
        int made = table.Made;
        void Step(int index) => Wheel(app, new Vector2(index % 2 == 0 ? 4 : -4, 0));

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.Equal(made, table.Made);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }
}
