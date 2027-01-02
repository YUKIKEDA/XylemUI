using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A child of a table's cell that stays at the visible start of its column (row SC11's first implementation PR, design §3.4,
// "項目の中の子を、見えている始まりの端に留める"): the heading of a day, a group, or a person over the columns of a schedule.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// A child of a cell marked to stay does not move while the column's start shows, stays at the viewport's start after it, and
    /// leaves with the column's end, in a row of the list and in a header row outside the list's box; a press where it is drawn goes
    /// to it, and its box for assistive technology is where it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, its header moved by the list's position across;
    ///   the cell of column 3 (300 to 400) in row 0 and in the header holds a title 50 wide marked to stay, a group for assistive
    ///   technology that logs its presses.
    ///
    /// Steps:
    /// - Settle; scroll across to 0, 300, 330, 332, and 380, settling each time; read both titles' x in the window, and for assistive
    ///   technology. At 332, which makes no cell, click the center of each.
    ///
    /// Expected:
    /// - x 300, 0, 0, 0, and -30 (the title's end at the column's end, 20) for both titles in both boxes; each press logged by the title
    ///   clicked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CellPins_Child_StaysAtTheVisibleStart_WhereItIsHitAndRead()
    {
        var log = new List<string>();
        Element Group(string id) =>
            Title(id)
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = id })
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add(id));
        TableScene table = PinnedTable(Group);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => WithMovingHeader(table));
        _ = app.PumpAndSettle();

        var places = new List<(float, float, float, float)>();
        foreach (float at in (float[])[0, 300, 330, 332, 380])
        {
            table.State.Scroll.ScrollTo(new Vector2(at, 0));
            _ = app.PumpAndSettle();
            places.Add((RectOf(app, "row").X, ReadX(app, "row"), RectOf(app, "head").X, ReadX(app, "head")));
            if (at == 332)
            {
                app.Pointer.Click(app.Find("row"));
                app.Pointer.Click(app.Find("head"));
                _ = app.PumpAndSettle();
            }
        }

        Assert.Equal([(300, 300, 300, 300), (0, 0, 0, 0), (0, 0, 0, 0), (0, 0, 0, 0), (-30, -30, -30, -30)], places);
        Assert.Equal(["row", "head"], log);
    }

    /// <summary>
    /// The box for assistive technology of a text inside a marked child with no node of its own follows the child, also after a jump
    /// that makes the cell with the child moved already, and back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="CellPins_Child_StaysAtTheVisibleStart_WhereItIsHitAndRead"/>; each title is a box with no role that
    ///   holds a group.
    ///
    /// Steps:
    /// - Scroll to 5,000 across, where column 3 has no cell; settle. Jump to 340; settle; then to 290, which makes no cell; settle; then to
    ///   320; settle. Read the groups' x for assistive technology at the last three.
    ///
    /// Expected:
    /// - 0, 10, and 0 for both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CellPins_ANodeInsideTheChild_IsReadWhereItIsDrawn_AfterAJumpAndBack()
    {
        TableScene table = PinnedTable(static id => Box(Inner(id)).Width(50));
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => WithMovingHeader(table));
        _ = app.PumpAndSettle();
        table.State.Scroll.ScrollTo(new Vector2(5_000, 0));
        _ = app.PumpAndSettle();
        int away = app.FindAll("row").Count;

        var places = new List<(float, float)>();
        foreach (float at in (float[])[340, 290, 320])
        {
            table.State.Scroll.ScrollTo(new Vector2(at, 0));
            _ = app.PumpAndSettle();
            places.Add((ReadX(app, "row"), ReadX(app, "head")));
        }

        Assert.Equal(0, away);
        Assert.Equal([(0, 0), (10, 10), (0, 0)], places);
    }

    /// <summary>
    /// The same jump over a strip of spans (<see cref="Spans_APinnedChild_StaysAtTheVisibleStart_WhereItIsHitAndRead"/>): the box for
    /// assistive technology of a node inside a marked child of an item made with the child moved already follows the child back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The strips of <see cref="Spans_APinnedChild_StaysAtTheVisibleStart_WhereItIsHitAndRead"/>, the title a box with no role that
    ///   holds a group.
    ///
    /// Steps:
    /// - Scroll to 5,000 across, where strip 0 has no item; settle. Jump to 340; settle; then to 290, which makes no item of strip 0;
    ///   settle; then to 320; settle. Read the group's x for assistive technology at the last three.
    ///
    /// Expected:
    /// - 0, 10, and 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Spans_ANodeInsideAPinnedChild_IsReadWhereItIsDrawn_AfterAJumpAndBack()
    {
        var scene = new SpanScene(
            items: static row => row == 0 ? 1 : 1_000,
            place: static (r, i) => r == 0 ? new SpanPlace(300, 200) : new SpanPlace(i * 100, 50),
            title: static () => Box(Inner("title")).Width(50).PinToSpanStart()
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(scene.Build);
        _ = app.PumpAndSettle();
        scene.State.Scroll.ScrollTo(new Vector2(5_000, 0));
        _ = app.PumpAndSettle();
        int away = app.FindAll("title").Count;

        var places = new List<float>();
        foreach (float at in (float[])[340, 290, 320])
        {
            scene.State.Scroll.ScrollTo(new Vector2(at, 0));
            _ = app.PumpAndSettle();
            places.Add(ReadX(app, "title"));
        }

        Assert.Equal(0, away);
        Assert.Equal([0, 10, 0], places);
    }

    /// <summary>
    /// With frozen columns, a marked child of another column stays at the frozen columns' end, one of a frozen column does not move
    /// in its cell, and both are read where they are drawn when a frozen column's width or their number changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="CellPins_Child_StaysAtTheVisibleStart_WhereItIsHitAndRead"/>, its first column frozen; column 0 in row
    ///   0 and in the header holds such a title too, "rowFirst" and "headFirst".
    ///
    /// Steps:
    /// - Settle; scroll to 230 across; settle; read the four titles' x in the window and for assistive technology. Set column 0's
    ///   width to 120; settle; read. Freeze no column; settle; read those of column 3.
    ///
    /// Expected:
    /// - Column 3's titles at 100 (the cell at 70), column 0's at 0. At the width 120, 120 (the cell at 90) and 0. With no column frozen,
    ///   90, the cell's start, which shows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CellPins_WithAFrozenColumn_StayAtItsEnd_AndAFrozenCellsChildStays()
    {
        TableScene table = PinnedTable(
            static id => Title(id).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = id }),
            first: true
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => WithMovingHeader(table));
        table.Columns.FrozenCount = 1;
        _ = app.PumpAndSettle();
        (float, float)[] Read(params string[] ids) => [.. ids.Select(id => (RectOf(app, id).X, ReadX(app, id)))];

        table.State.Scroll.ScrollTo(new Vector2(230, 0));
        _ = app.PumpAndSettle();
        (float, float)[] frozen = Read("row", "head", "rowFirst", "headFirst");
        table.Columns.SetWidth(0, 120);
        _ = app.PumpAndSettle();
        (float, float)[] wider = Read("row", "head", "rowFirst", "headFirst");
        table.Columns.FrozenCount = 0;
        _ = app.PumpAndSettle();

        Assert.Equal([(100, 100), (100, 100), (0, 0), (0, 0)], frozen);
        Assert.Equal([(120, 120), (120, 120), (0, 0), (0, 0)], wider);
        Assert.Equal([(90, 90), (90, 90)], Read("row", "head"));
    }

    /// <summary>
    /// The box for assistive technology of a node inside a frozen cell with no node of its own stays where it is drawn while the rows
    /// scroll across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="Columns_RowsMakeTheCellsOfTheRange_AtTheirColumns"/>, its first column frozen; its cell in row 0, a box
    ///   with no role, holds a group.
    ///
    /// Steps:
    /// - Scroll to 2,000, and then to 2,004 across, which makes no cell, settling each time; read the group's x for assistive technology.
    ///
    /// Expected:
    /// - 0 both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Frozen_ANodeInsideACellWithNone_IsReadWhereItIsDrawn()
    {
        var table = new TableScene(decorate: static (row, column, cell) => row == 0 && column == 0 ? Box(Inner("name")) : cell);
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        table.Columns.FrozenCount = 1;
        _ = app.PumpAndSettle();

        table.State.Scroll.ScrollTo(new Vector2(2_000, 0));
        _ = app.PumpAndSettle();
        float away = ReadX(app, "name");
        table.State.Scroll.ScrollTo(new Vector2(2_004, 0));
        _ = app.PumpAndSettle();

        Assert.Equal((0f, 0f), (away, ReadX(app, "name")));
    }

    /// <summary>
    /// With a left padding of the list and a padding of the row, a marked child of a row's cell stays at the viewport's start, which is
    /// before the rows' start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="CellPins_Child_StaysAtTheVisibleStart_WhereItIsHitAndRead"/> with no header, its list with a left padding
    ///   of 40, and row 0 with one of 10.
    ///
    /// Steps:
    /// - Settle; scroll to 350 and to 370 across, settling each time; read the title's x.
    ///
    /// Expected:
    /// - 0 (column 3 starts at 350 in the list's content) and 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CellPins_WithPaddings_StayAtTheViewportsStart()
    {
        var table = new TableScene(padding: Signal.Create(40f), header: false, decorate: static (row, column, cell) =>
            row == 0 && column == 3 ? Box(Title("row").PinToSpanStart()) : cell
        );
        await using HeadlessApp app = await HeadlessApp.StartAsync(table.Build);
        NodeHandle row = app.Find("row0").Node;
        LayoutStyle style = app.Tree.WrittenStyleOf(row);
        LengthPercentage none = LengthPercentage.Px(0);
        app.Tree.SetStyle(row, style with { Padding = new EdgeInsets<LengthPercentage>(LengthPercentage.Px(10), none, none, none) });
        _ = app.PumpAndSettle();

        table.State.Scroll.ScrollTo(new Vector2(350, 0));
        _ = app.PumpAndSettle();
        float start = RectOf(app, "row").X;
        table.State.Scroll.ScrollTo(new Vector2(370, 0));
        _ = app.PumpAndSettle();

        Assert.Equal((0f, 0f), (start, RectOf(app, "row").X));
    }

    /// <summary>
    /// A scroll across within the range that moves marked children of cells lays nothing out and allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of <see cref="CellPins_Child_StaysAtTheVisibleStart_WhereItIsHitAndRead"/>, scrolled to 320 across and settled; the
    ///   tree's layout runs counted.
    ///
    /// Steps:
    /// - 20 wheels of 4 px right or left by turns, each settled; then 1,000 such iterations in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>.
    ///
    /// Expected:
    /// - No layout run; both titles at x 0; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CellPins_ScrollAcross_LaysNothingOutAndAllocatesNothing()
    {
        TableScene table = PinnedTable(Title);
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => WithMovingHeader(table));
        _ = app.PumpAndSettle();
        table.State.Scroll.ScrollTo(new Vector2(320, 0));
        _ = app.PumpAndSettle();
        int runs = 0;
        app.Tree.LayoutRunHook = _ => runs++;
        void Step(int index) => Wheel(app, new Vector2(index % 2 == 0 ? 4 : -4, 0));

        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.Equal(0, runs);
        Assert.Equal((0f, 0f), (RectOf(app, "row").X, RectOf(app, "head").X));
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    private static Element Title(string id) => Box().Width(50).Height(10).TestId(id);

    private static Element Inner(string id) =>
        Box().Height(10).TestId(id).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = id });

    private static float ReadX(HeadlessApp app, string id) => app.AccessibilityOf(app.Find(id)).Bounds.X;

    // The table whose cell of column 3, and of column 0 when asked, holds a title marked to stay, in row 0 ("row", "rowFirst") and in the
    // header ("head", "headFirst").
    private static TableScene PinnedTable(Func<string, Element> title, bool first = false)
    {
        Element? Of(string id, int column) =>
            column == 3 ? title(id).PinToSpanStart()
            : first && column == 0 ? title(id + "First").PinToSpanStart()
            : null;
        return new TableScene(
            decorate: (row, column, cell) => row == 0 && Of("row", column) is { } child ? Box(child) : cell,
            heading: column => Of("head", column)
        );
    }

    // The table with its header row moved by the list's position across, as a table moves it, in a box as wide as the list that cuts it.
    private static Element WithMovingHeader(TableScene table)
    {
        Element built = table.Build();
        UiTree tree = built.Tree!;
        NodeHandle header = tree.Nodes.GetRef(built.Node).FirstChild;
        _ = Effect.Create(() => tree.SetTransform(header, Matrix3x2.CreateTranslation(-table.State.Scroll.Offset.Get().X, 0)));
        return built;
    }
}
