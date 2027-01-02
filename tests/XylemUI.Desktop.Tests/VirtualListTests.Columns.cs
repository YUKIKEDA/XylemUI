using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// The virtualized columns of a table's rows (row B4's second implementation PR, design §13.1, "列の仮想化", the owner's answers to
// the questions of PR #1393): the columns find one range from the list's position across, and each row and the header make the cells
// of that range, keyed by the column's key.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// The rows and the header make the cells of the range only, each at its column's start and as wide as the column, and a row is
    /// as wide as all the columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of 1,000 rows 20 high and 100 columns 100 wide, in a box 400 x 300 that scrolls along both axes; a header row with the
    ///   same columns above it, with no height of its own and a box 24 high in each cell; the cache extent is 250.
    ///
    /// Steps:
    /// - Settle; read the range, the cells of row 0 and of the header, the box of the cell of row 0 and column 3, row 0's width, and
    ///   the largest position.
    ///
    /// Expected:
    /// - Columns 0 to 6 (to 650, the viewport's 400 and the cache's 250); 7 cells in row 0 and in the header; the cell at x 300 (and
    ///   y 24, under the header) and 100 wide, as tall as the row; the header 24 high, as its tallest cell; the row 10,000 wide; the
    ///   largest position across 9,600.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns()
    {
        var table = new TableScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();

        Rect cell = RectOf(app, "c0_3");

        Assert.Equal(new IndexRange(0, 7), table.Columns.Range.Get());
        Assert.Equal(7, CellsOf(app, "row0"));
        Assert.Equal(7, CellsOf(app, "header"));
        Assert.Equal((300f, 24f, 100f, 20f), (cell.X, cell.Y, cell.Width, cell.Height));
        Assert.Equal(24, RectOf(app, "header").Height);
        Assert.Equal(10_000, RectOf(app, "row0").Width);
        Assert.Equal(9_600, table.State.Scroll.MaxOffset.Get().X);
    }

    /// <summary>
    /// A scroll across that keeps the range writes no range, makes and lays out nothing, and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, settled, scrolled to 40 across; the cells made
    ///   counted; the tree's layout runs counted; an effect counts its reads of the range.
    ///
    /// Steps:
    /// - Wheel 4 px right, settle; wheel 4 px left, settle. Then 1,000 iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>: wheel 4 px right or left by the iteration's number, and settle.
    ///
    /// Expected:
    /// - The position moved and came back; no cell made, no layout run, no new read of the range; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_ScrollAcrossWithinTheRange_DoesNothingAndAllocatesNothing()
    {
        var table = new TableScene();
        int reads = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element built = table.Build();
            _ = Effect.Create(() =>
            {
                _ = table.Columns.Range.Get();
                reads++;
            });
            return built;
        });
        table.State.Scroll.ScrollTo(new Vector2(40, 0));
        _ = app.PumpAndSettle();
        int made = table.Made;
        int readsBefore = reads;
        int runs = 0;
        app.Tree.LayoutRunHook = _ => runs++;
        void Step(int index) => Wheel(app, new Vector2(index % 2 == 0 ? 4 : -4, 0));

        Step(0);
        float moved = table.State.Scroll.Offset.Get().X;
        Step(1);

        Assert.Equal(44, moved);
        Assert.Equal(40, table.State.Scroll.Offset.Get().X);
        Assert.Equal(made, table.Made);
        Assert.Equal(0, runs);
        Assert.Equal(readsBefore, reads);
        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// A scroll across a column's edge makes only the cells of the columns that come in, keeps the nodes of the cells that stay, and
    /// takes out those that leave.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, settled; the rows made counted (with the
    ///   header); the cells made counted.
    ///
    /// Steps:
    /// - Read the node of the cell of row 0 and column 3. Scroll to 110 across; settle; read the range, the cells made since, and the
    ///   node. Scroll to 400; settle; read the range, the cells made since, the node, whether row 0 has the cell of column 0, and the
    ///   box of its cell of column 10.
    ///
    /// Expected:
    /// - Columns 0 to 7, one cell made for each row (column 7), the same node. Columns 1 to 10, three cells made for each row (8 to 10),
    ///   the same node, no cell of column 0, the cell of column 10 at x 1,000 in its row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_ScrollAcrossAnEdge_MakesOnlyTheNewCells()
    {
        var table = new TableScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        NodeHandle kept = app.Find("c0_3").Node;
        int rows = CountRows(app);
        int made = table.Made;

        table.State.Scroll.ScrollTo(new Vector2(110, 0));
        _ = app.PumpAndSettle();
        IndexRange first = table.Columns.Range.Get();
        int firstMade = table.Made - made;
        NodeHandle firstNode = app.Find("c0_3").Node;
        made = table.Made;
        table.State.Scroll.ScrollTo(new Vector2(400, 0));
        _ = app.PumpAndSettle();

        Assert.Equal(new IndexRange(0, 8), first);
        Assert.Equal(rows, firstMade);
        Assert.Equal(kept, firstNode);
        Assert.Equal(new IndexRange(1, 11), table.Columns.Range.Get());
        Assert.Equal(3 * rows, table.Made - made);
        Assert.Equal(kept, app.Find("c0_3").Node);
        Assert.Empty(app.FindAll("c0_0"));
        Assert.Equal(1_000, app.Tree.Nodes.GetRef(app.Find("c0_10").Node).Layout.Rect.X);
    }

    /// <summary>
    /// A column's new width moves the cells after it, sizes its own cells, and narrows the row; the range follows, and only the cells
    /// of the column that comes in are made. A frame of a width's change that keeps the range allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, settled; the rows counted (with the header);
    ///   the cells made counted.
    ///
    /// Steps:
    /// - Set column 0's width to 50; settle; read the cell of row 0 and column 3, the header's cell of column 3, the cell of row 0 and
    ///   column 0, row 0's width, the position of column 3, the total width, the range, and the cells made since. Set the width to
    ///   40, which keeps the range; settle; read the cell of row 0 and column 3, and the range. Then 1,000
    ///   iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set column 0's width to 120 or 130 by the iteration's
    ///   number, which keeps the range, and settle.
    ///
    /// Expected:
    /// - Both cells at x 250; the cell of column 0 50 wide; the row 9,950 wide; 250 and 9,950; columns 0 to 7 (to 650); one cell made
    ///   for each row. Then the cell at x 240 and columns 0 to 7: the rows are laid out again with no new range. 0 bytes in every
    ///   window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_WidthChange_MovesTheCellsAfterIt()
    {
        var table = new TableScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        int rows = CountRows(app);
        int made = table.Made;

        table.Columns.SetWidth(0, 50);
        _ = app.PumpAndSettle();

        Assert.Equal(250, RectOf(app, "c0_3").X);
        Assert.Equal(250, RectOf(app, "h3").X);
        Assert.Equal(50, RectOf(app, "c0_0").Width);
        Assert.Equal(9_950, RectOf(app, "row0").Width);
        Assert.Equal((250f, 9_950f), (table.Columns.PositionOf(3), table.Columns.TotalWidth));
        Assert.Equal(new IndexRange(0, 8), table.Columns.Range.Get());
        Assert.Equal(rows, table.Made - made);

        table.Columns.SetWidth(0, 40);
        _ = app.PumpAndSettle();

        Assert.Equal(240, RectOf(app, "c0_3").X);
        Assert.Equal(new IndexRange(0, 8), table.Columns.Range.Get());
        void Step(int index)
        {
            table.Columns.SetWidth(0, index % 2 == 0 ? 120 : 130);
            _ = app.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// The columns give the widest content of the cells made in each column, after the layout, and nothing for a column with no cell
    /// made; a reader runs again when a cell's content widens, when the row of the widest cell goes, and when the range moves on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, each cell holding a box 50 wide, the cell of
    ///   row 2 and column 2 a box as wide as a signal (180); an effect reads column 2's widest content.
    ///
    /// Steps:
    /// - Settle; read columns 0, 2, and 50. Set the signal to 220; settle; read column 2 and the effect's last value. Keep rows 0 and
    ///   1 only, which makes no row; settle; read column 2 and the effect's last value. Scroll to 400 across, then to 500, which
    ///   moves the range from columns 1 to 10 to columns 2 to 11 with as many cells, each of the same width; settle each time; read
    ///   columns 1 and 2.
    ///
    /// Expected:
    /// - 50, 180, and not a number; then 220, which the effect read; then 50, which the effect read; then not a number and 50.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_MeasuredWidth_IsTheWidestCellMade()
    {
        Signal<float> wide = Signal.Create(180f);
        var table = new TableScene(wide);
        float seen = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element built = table.Build();
            _ = Effect.Create(() => seen = table.Columns.MeasuredWidth(2));
            return built;
        });
        _ = app.PumpAndSettle();
        (float, float, float) first = (table.Columns.MeasuredWidth(0), table.Columns.MeasuredWidth(2), table.Columns.MeasuredWidth(50));

        wide.Set(220);
        _ = app.PumpAndSettle();

        Assert.Equal(50, first.Item1);
        Assert.Equal(180, first.Item2);
        Assert.True(float.IsNaN(first.Item3));
        Assert.Equal((220f, 220f), (table.Columns.MeasuredWidth(2), seen));

        table.KeepRows(2);
        _ = app.PumpAndSettle();

        Assert.Equal((50f, 50f), (table.Columns.MeasuredWidth(2), seen));

        table.State.Scroll.ScrollTo(new Vector2(400, 0));
        _ = app.PumpAndSettle();
        table.State.Scroll.ScrollTo(new Vector2(500, 0));
        _ = app.PumpAndSettle();

        Assert.True(float.IsNaN(table.Columns.MeasuredWidth(1)));
        Assert.Equal(50, table.Columns.MeasuredWidth(2));
    }

    /// <summary>
    /// The columns' range uses the list's cache extent (the owner's answer 4 of PR #1393), which the list writes after the columns
    /// are made, and follows a new length the list writes with no other change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/> with a cache extent of 600, the columns made
    ///   before the list.
    ///
    /// Steps:
    /// - Settle; read the range and the cells of row 0. Scroll to 1,000 across; settle; read the range. Write a cache extent of 0 to
    ///   the list's state, as a list bound again with other options does; settle; read the range.
    ///
    /// Expected:
    /// - Columns 0 to 10 (to 1,000, the viewport's 400 and the cache's 600) and 11 cells; then columns 4 to 20 (from 400 to 2,000);
    ///   then columns 10 to 14 (from 1,000 to 1,400).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_Range_UsesTheListsCacheExtent()
    {
        var table = new TableScene(cache: 600);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        IndexRange first = table.Columns.Range.Get();
        int cells = CellsOf(app, "row0");

        table.State.Scroll.ScrollTo(new Vector2(1_000, 0));
        _ = app.PumpAndSettle();

        IndexRange second = table.Columns.Range.Get();
        table.State.SetCacheExtent(0);
        _ = app.PumpAndSettle();

        Assert.Equal((new IndexRange(0, 11), 11), (first, cells));
        Assert.Equal(new IndexRange(4, 21), second);
        Assert.Equal(new IndexRange(10, 15), table.Columns.Range.Get());
    }

    /// <summary>
    /// A hidden cell measures 0 for its column, as a hidden element's desired size is, and the cells after it measure for their own
    /// columns; a column whose cells are all hidden measures 0, not "no cell made" (the owner's decision of Issue #1095).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_MeasuredWidth_IsTheWidestCellMade"/> with no header and rows 0 to 2 only, row 2 the last row
    ///   made; the cell of row 2 and column 2 a box 180 wide.
    ///
    /// Steps:
    /// - Settle; hide the cell of row 2 and column 1; settle; read columns 1 and 2. Hide the cells of rows 0 and 1 in column 1;
    ///   settle; read column 1.
    ///
    /// Expected:
    /// - 50, from rows 0 and 1; 180, from row 2. Then 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_HiddenCell_MeasuresZero()
    {
        var table = new TableScene(Signal.Create(180f), header: false);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        table.KeepRows(3);
        _ = app.PumpAndSettle();

        Hide(app, "c2_1");
        _ = app.PumpAndSettle();
        (float, float) some = (table.Columns.MeasuredWidth(1), table.Columns.MeasuredWidth(2));
        Hide(app, "c0_1");
        Hide(app, "c1_1");
        _ = app.PumpAndSettle();

        Assert.Equal((50f, 180f), some);
        Assert.Equal(0, table.Columns.MeasuredWidth(1));
    }

    /// <summary>
    /// The columns' range counts the list's position from its content box, where the rows start: the list's left padding is taken
    /// off (the owner's decision of Issue #1095), and a new padding finds the range again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, the list with a left padding of 300.
    ///
    /// Steps:
    /// - Settle; read the range, the cells of row 0, and the box of row 0's cell of column 0. Scroll to 1,000 across; settle; read
    ///   the range. Set the padding to 0; settle; read the range.
    ///
    /// Expected:
    /// - Columns 0 to 3 (to 350: the viewport's 400 and the cache's 250, less the padding), 4 cells, the cell at x 300. Then
    ///   columns 4 to 13 (from 450 to 1,350). Then columns 7 to 16 (from 750 to 1,650).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_Range_CountsFromTheContentBox()
    {
        Signal<float> padding = Signal.Create(300f);
        var table = new TableScene(padding: padding);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        IndexRange first = table.Columns.Range.Get();
        int cells = CellsOf(app, "row0");
        float cellX = RectOf(app, "c0_0").X;

        table.State.Scroll.ScrollTo(new Vector2(1_000, 0));
        _ = app.PumpAndSettle();
        IndexRange second = table.Columns.Range.Get();
        padding.Set(0);
        _ = app.PumpAndSettle();

        Assert.Equal((new IndexRange(0, 4), 4, 300f), (first, cells, cellX));
        Assert.Equal(new IndexRange(4, 14), second);
        Assert.Equal(new IndexRange(7, 17), table.Columns.Range.Get());
    }

    /// <summary>
    /// The columns check their arguments, and are made in a scope only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Columns with widths 10, 20, and 30, made in a scope.
    ///
    /// Steps:
    /// - Read the count and the positions of 0 and 3; set widths with a negative one and with NaN; set the width of column 3; read the
    ///   width of column -1 and the position of 4. Make columns with no current scope.
    ///
    /// Expected:
    /// - 3, 0, and 60; ArgumentOutOfRangeException for each of the five; InvalidOperationException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_CheckTheirArguments()
    {
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Box());
        VirtualColumns columns = null!;
        ScopeHandle scope = Scope.Create(() => columns = new VirtualColumns(new VirtualListState()));
        columns.SetWidths([10, 20, 30]);

        Assert.Equal((3, 0f, 60f), (columns.Count, columns.PositionOf(0), columns.PositionOf(3)));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => columns.SetWidths([10, -1]));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => columns.SetWidths([float.NaN]));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => columns.SetWidth(3, 10));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => columns.WidthOf(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => columns.PositionOf(4));
        _ = Assert.Throws<InvalidOperationException>(() => new VirtualColumns(new VirtualListState()));
        Scope.Dispose(scope);
    }

    /// <summary>
    /// With a left border and a left padding, the columns' range takes off the padding only: the list's position and viewport start
    /// at the padding box, inside the border.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_Range_CountsFromTheContentBox"/> with no cache extent, the list with a left border of 50 and
    ///   a left padding of 300; its viewport 350 wide.
    ///
    /// Steps:
    /// - Settle; read row 0's x in the list. Scroll to 1,000 across; settle; read the range.
    ///
    /// Expected:
    /// - 350, the border and the padding. Columns 7 to 10 (from 700 to 1,050: the position less the padding, and the viewport).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_Range_WithABorder_TakesOffThePaddingOnly()
    {
        var table = new TableScene(cache: 0, padding: Signal.Create(300f), borderLeft: 50);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        float rowX = app.Tree.Nodes.GetRef(app.Find("row0").Node).Layout.Rect.X;

        table.State.Scroll.ScrollTo(new Vector2(1_000, 0));
        _ = app.PumpAndSettle();

        Assert.Equal((350f, 350f), (rowX, table.State.Scroll.Viewport.Get().Width));
        Assert.Equal(new IndexRange(7, 11), table.Columns.Range.Get());
    }

    /// <summary>
    /// A scroll across that only drops a column (the range's end comes back while its start stays at 0) makes no cell and allocates
    /// nothing: the rows' windows of the range are not made anew.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, settled at 160 across (columns 0 to 8); the
    ///   cells made counted.
    ///
    /// Steps:
    /// - Scroll to 140; settle; read the range and the cells made. Then 1,000 iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>, each prepared by a scroll to 160 and a settle (which makes the cells of column 8):
    ///   scroll to 140, and settle.
    ///
    /// Expected:
    /// - Columns 0 to 7 and no cell made; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_ScrollThatOnlyDropsAColumn_AllocatesNothing()
    {
        var table = new TableScene();
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        table.State.Scroll.ScrollTo(new Vector2(160, 0));
        _ = app.PumpAndSettle();
        int made = table.Made;
        void Back(int index)
        {
            table.State.Scroll.ScrollTo(new Vector2(140, 0));
            _ = app.PumpAndSettle();
        }

        void Forth(int index)
        {
            table.State.Scroll.ScrollTo(new Vector2(160, 0));
            _ = app.PumpAndSettle();
        }

        Back(0);

        Assert.Equal(new IndexRange(0, 8), table.Columns.Range.Get());
        Assert.Equal(made, table.Made);
        for (int i = 0; i < 20; i++)
        {
            Forth(i);
            Back(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Forth, Back);
    }

    /// <summary>
    /// A frame whose layout keeps the list's padding writes the same start of the rows: no second layout pass, no new range, and no
    /// allocation, though the list's layout runs and notes the padding each time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_Range_CountsFromTheContentBox"/>, the list's left padding 300, settled; the cells made
    ///   counted; an effect counts its reads of the range.
    ///
    /// Steps:
    /// - Set column 0's width to 120, then 130, settling each time, which lays the rows and the list out and keeps the range; read the
    ///   layout passes of each frame. Then 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the
    ///   width to 120 or 130 by the iteration's number, and settle.
    ///
    /// Expected:
    /// - One layout pass in each frame; columns 0 to 3; no cell made; no new read of the range; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_LayoutWithTheSamePadding_RunsOnePassAndAllocatesNothing()
    {
        var table = new TableScene(padding: Signal.Create(300f));
        int reads = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element built = table.Build();
            _ = Effect.Create(() =>
            {
                _ = table.Columns.Range.Get();
                reads++;
            });
            return built;
        });
        _ = app.PumpAndSettle();
        int made = table.Made;
        int readsBefore = reads;
        int passes = 0;
        void Step(int index)
        {
            table.Columns.SetWidth(0, index % 2 == 0 ? 120 : 130);
            _ = app.PumpAndSettle();
        }

        Step(0);
        passes = Math.Max(passes, app.Frames.LayoutPasses);
        Step(1);
        passes = Math.Max(passes, app.Frames.LayoutPasses);

        Assert.Equal(1, passes);
        Assert.Equal(new IndexRange(0, 4), table.Columns.Range.Get());
        Assert.Equal(made, table.Made);
        Assert.Equal(readsBefore, reads);
        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    private static void Hide(HeadlessApp app, string id)
    {
        NodeHandle node = app.Find(id).Node;
        app.Tree.SetStyle(node, app.Tree.Nodes.GetRef(node).Layout.Style with { Hidden = true });
    }

    private static Rect RectOf(HeadlessApp app, string id) => app.Frames.WindowBox(app.Find(id).Node);

    private static int CellsOf(HeadlessApp app, string id) => ChildrenOf(app, app.Find(id).Node);

    // The rows of the list's box, made now, and the header.
    private static int CountRows(HeadlessApp app) => ChildrenOf(app, app.Tree.Nodes.GetRef(app.Find("row0").Node).Parent) + 1;

    private static int ChildrenOf(HeadlessApp app, NodeHandle node)
    {
        int count = 0;
        for (NodeHandle child = app.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = app.Tree.Nodes.GetRef(child).NextSibling)
        {
            count++;
        }

        return count;
    }

    // A header as tall as its cells' boxes (24), unless left out, and 1,000 rows 20 high (the list's cache extent 250, its left
    // padding 0, and its left border 0 unless given), each with a cell for each of 100 columns 100 wide, the rows in
    // a box 400 x 300 that scrolls along both axes. A cell of row r and column c has the test ID "c{r}_{c}", the header's "h{c}"; the cells made are counted.
    private sealed class TableScene(
        Signal<float>? wide = null,
        float cache = 250,
        Signal<float>? padding = null,
        bool header = true,
        float borderLeft = 0,
        Func<int, int, Element, Element>? decorate = null,
        Func<int, Element?>? heading = null
    )
    {
        private readonly Signal<IReadOnlyList<int>> _columns = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
        private readonly Signal<IReadOnlyList<int>> _rows = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);

        public VirtualListState State { get; } = new();

        public VirtualColumns Columns { get; private set; } = null!;

        public int Made { get; private set; }

        public void KeepRows(int count) => _rows.Set([.. Enumerable.Range(0, count)]);

        public Element Build()
        {
            Columns = new VirtualColumns(State);
            Columns.SetWidths([.. Enumerable.Repeat(100f, 100)]);
            Element headerRow = Box().TestId("header").VirtualCells(Columns, _columns, static c => c, column => HeaderCell(column.Get()));
            Element list = Box()
                .Width(400)
                .Height(300)
                .Overflow(Overflow.Scroll, Overflow.Scroll)
                .VirtualFor(
                    _rows,
                    static r => r,
                    row =>
                    {
                        int r = row.Get();
                        return Box()
                            .Height(20)
                            .TestId($"row{r}")
                            .VirtualCells(
                                Columns,
                                _columns,
                                static c => c,
                                column => Decorate(r, column.Get(), Cell($"c{r}_{column.Get()}", r == 2 && column.Get() == 2 ? wide : null))
                            );
                    },
                    State,
                    new VirtualOptions { Axis = ScrollAxis.Vertical, CacheExtent = cache }
                );
            if (padding is not null)
            {
                _ = Effect.Create(() => list.Padding(padding.Get(), 0, 0, 0));
            }

            if (borderLeft > 0)
            {
                _ = list.Border(new BorderWidths(borderLeft, 0, 0, 0), new Paint(Color.FromRgb(0x808080)));
            }

            return header ? Column(headerRow, list) : Column(list);
        }

        // A row's cell as the test changes it: focusable, or kept by a signal.
        private Element Decorate(int row, int column, Element cell) => decorate is null ? cell : decorate(row, column, cell);

        // A header's cell holds a box 24 high, which the header's height comes from.
        private Element HeaderCell(string id)
        {
            Made++;
            return Box(Box().Height(24)).TestId(id);
        }

        // A header's cell that holds the heading the test gives for its column, 24 high.
        private Element HeaderCell(int column) =>
            heading?.Invoke(column) is { } child ? Box(child.Height(24)).TestId($"h{column}") : HeaderCell($"h{column}");

        private Element Cell(string id, Signal<float>? width)
        {
            Made++;
            if (wide is null)
            {
                return Box().TestId(id);
            }

            Element content = Box().Height(10).Width(50);
            if (width is not null)
            {
                _ = Effect.Create(() => content.Width(width.Get()));
            }

            return Box(content).TestId(id);
        }
    }
}
