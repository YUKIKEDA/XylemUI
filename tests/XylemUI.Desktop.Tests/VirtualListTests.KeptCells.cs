using System.Numerics;
using XylemUI.Testing.XUnit;

namespace XylemUI.Desktop.Tests;

// The cells a row keeps after their column leaves the columns' range (row V2D's first implementation PR, design §3.4, "2 軸の仮想化の残り",
// the owner's answer of Issue #2021, comment 8087788586): a cell with the focus, the pointer's capture, or a drag's source, or whose
// KeepAlive signal is true, stays, as a list's row does.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// A cell with the focus stays after its column leaves the range, neither laid out nor drawn, and is the same node when the
    /// column comes back; it goes when the focus leaves it outside the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/> (400 wide, columns 100 wide, cache 250), whose
    ///   cells of row 0 are focusable; settled; the focus on the cell of row 0 and column 1, whose node is read.
    ///
    /// Steps:
    /// - Scroll to 2,000 across; settle; read the range, row 0's cells, the kept cell's node and rectangle, and the place of the cell of
    ///   column 20 in its row. Scroll back to 0; settle; read the node and its place. Scroll to 2,000 again; settle; move the focus to
    ///   the cell of row 0 and column 20; settle; look for the cell of column 1.
    ///
    /// Expected:
    /// - Columns 17 to 26; 11 cells in row 0 (the range's 10 and the kept one); the same node, with an empty rectangle; the cell of
    ///   column 20 at x 2,000 in its row. Back at 0: the same node, at x 100 in its row. After the focus moved: no cell of column 1, and
    ///   10 cells in row 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_AFocusedCellOutsideTheRange_StaysAndComesBackTheSameNode()
    {
        var table = new TableScene(decorate: static (row, _, cell) => row == 0 ? cell.Focusable() : cell);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.Find("c0_1")));
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find("c0_1").Node;

        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        IndexRange away = table.Columns.Range.Get();
        int cellsAway = CellsOf(app, "row0");
        NodeHandle keptAway = app.Find("c0_1").Node;
        Rect rectAway = app.Tree.Nodes.GetRef(keptAway).Layout.Rect;
        float column20 = app.Tree.Nodes.GetRef(app.Find("c0_20").Node).Layout.Rect.X;
        table.State.Scroll.ScrollTo(Vector2.Zero);
        _ = app.PumpAndSettle();
        NodeHandle back = app.Find("c0_1").Node;
        float backX = app.Tree.Nodes.GetRef(back).Layout.Rect.X;
        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(app.Find("c0_20")));
        _ = app.PumpAndSettle();

        Assert.Equal(new IndexRange(17, 27), away);
        Assert.Equal(11, cellsAway);
        Assert.Equal(node, keptAway);
        Assert.Equal(default, rectAway);
        Assert.Equal(2_000, column20);
        Assert.Equal(node, back);
        Assert.Equal(100, backX);
        Assert.Empty(app.FindAll("c0_1"));
        Assert.Equal(10, CellsOf(app, "row0"));
    }

    /// <summary>
    /// A cell whose KeepAlive signal is true stays outside the range; the frame after the signal turns false takes it out, and the
    /// column's cell is made anew when it comes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, whose cell of row 0 and column 1 is kept by a
    ///   signal that is true; settled; its node read.
    ///
    /// Steps:
    /// - Scroll to 2,000 across; settle; look for the cell. Set the signal false; settle; look for it and count row 0's cells. Scroll
    ///   back to 0; settle; read the cell's node.
    ///
    /// Expected:
    /// - The same node outside the range; none after the signal turned false, with 10 cells in row 0; back at 0, a new node.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_AKeptCellGoes_WhenItsSignalTurnsFalse()
    {
        Signal<bool> keep = Signal.Create(true);
        var table = new TableScene(decorate: (row, column, cell) => row == 0 && column == 1 ? cell.KeepAlive(keep) : cell);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find("c0_1").Node;

        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        NodeHandle away = app.Find("c0_1").Node;
        keep.Set(false);
        _ = app.PumpAndSettle();
        int found = app.FindAll("c0_1").Count;
        int cells = CellsOf(app, "row0");
        table.State.Scroll.ScrollTo(Vector2.Zero);
        _ = app.PumpAndSettle();

        Assert.Equal(node, away);
        Assert.Equal(0, found);
        Assert.Equal(10, cells);
        Assert.NotEqual(node, app.Find("c0_1").Node);
    }

    /// <summary>
    /// A cell that holds the pointer's capture stays outside the range while the button is down, and goes after its release, which
    /// asks for a frame for that.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, whose cell of row 0 and column 1 captures the
    ///   pointer on a press; settled; its node read.
    ///
    /// Steps:
    /// - Press on the cell and hold; scroll to 2,000 across; settle; read the cell's node. Release; read whether a frame is asked for;
    ///   settle; look for the cell.
    ///
    /// Expected:
    /// - The same node while the button is down; a frame asked for; none after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_ACellHoldingTheCapture_StaysUntilTheRelease()
    {
        var table = new TableScene(
            decorate: static (row, column, cell) =>
                row == 0 && column == 1 ? cell.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(cell)) : cell
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find("c0_1").Node;
        (int x, int y) = app.CenterOf(app.Find("c0_1"));

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        NodeHandle held = app.Find("c0_1").Node;
        app.Pointer.Up();
        bool asked = app.Frames.IsFrameRequested;
        _ = app.PumpAndSettle();

        Assert.Equal(node, held);
        Assert.True(asked);
        Assert.Empty(app.FindAll("c0_1"));
    }

    /// <summary>
    /// The release of a capture while no row keeps a cell outside the range asks for no frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_ACellHoldingTheCapture_StaysUntilTheRelease"/>, settled, at the position 0.
    ///
    /// Steps:
    /// - Press on the cell of row 0 and column 1; settle; release; read whether a frame is asked for.
    ///
    /// Expected:
    /// - None.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_AReleaseWithNoKeptCell_AsksForNoFrame()
    {
        var table = new TableScene(
            decorate: static (row, column, cell) =>
                row == 0 && column == 1 ? cell.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => e.Capture(cell)) : cell
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        (int x, int y) = app.CenterOf(app.Find("c0_1"));

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        _ = app.PumpAndSettle();
        app.Pointer.Up();
        bool asked = app.Frames.IsFrameRequested;
        _ = app.PumpAndSettle();

        Assert.False(asked);
    }

    /// <summary>
    /// A cell that is the source of a drag stays outside the range while the drag goes on, also when the pointer's capture left it,
    /// and goes after the drag ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, whose cell of row 0 and column 1 is a drag
    ///   source; settled; its node read.
    ///
    /// Steps:
    /// - Press on the cell, move 10 px right, so that a drag starts; release the pointer's capture, which the source took, as a
    ///   handler's <c>PointerEvent.Capture(null)</c> does; scroll to 2,000 across; settle; read whether a drag goes on and the cell's
    ///   node. Release; settle; look for the cell.
    ///
    /// Expected:
    /// - A drag goes on, and the same node; none after the release.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_ACellThatIsADragsSource_StaysUntilTheDragEnds()
    {
        var table = new TableScene(decorate: static (row, column, cell) => row == 0 && column == 1 ? cell.DragSource(() => "c0_1") : cell);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        NodeHandle node = app.Find("c0_1").Node;
        (int x, int y) = app.CenterOf(app.Find("c0_1"));

        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Move(x + 10, y);
        app.Input.CapturePointer(0, default);
        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        bool dragging = app.Input.Dragging;
        NodeHandle held = app.Find("c0_1").Node;
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.True(dragging);
        Assert.Equal(node, held);
        Assert.Empty(app.FindAll("c0_1"));
    }

    /// <summary>
    /// A scroll across within the range, while a row keeps a cell outside it, makes nothing and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_AKeptCellGoes_WhenItsSignalTurnsFalse"/>, its signal true, settled and scrolled to 2,040
    ///   across, so that the cell of row 0 and column 1 is kept outside the range; the cells made counted.
    ///
    /// Steps:
    /// - 20 wheels of 4 px right or left by turns, each settled; then 1,000 such iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>.
    ///
    /// Expected:
    /// - The kept cell is still there and no cell was made; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Columns_ScrollAcrossWithAKeptCell_AllocatesNothing()
    {
        Signal<bool> keep = Signal.Create(true);
        var table = new TableScene(decorate: (row, column, cell) => row == 0 && column == 1 ? cell.KeepAlive(keep) : cell);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        _ = app.PumpAndSettle();
        table.State.Scroll.ScrollTo(new Vector2(2_040, 0));
        _ = app.PumpAndSettle();
        int made = table.Made;
        void Step(int index) => Wheel(app, new Vector2(index % 2 == 0 ? 4 : -4, 0));

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.Single(app.FindAll("c0_1"));
        Assert.Equal(made, table.Made);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }
}
