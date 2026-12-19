using System.Numerics;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A virtualized list whose box also scrolls across (row B4's second implementation PR, design §3.4, "行 B4 で広げること"): the axis the
// options name is virtualized, and the other scrolls with each row as long across as the box's content box or as its content asks.
public sealed partial class VirtualListTests
{
    /// <summary>
    /// Each row is as wide as the box's content box or as its content asks, whichever is wider, and the box scrolls across as far as
    /// the widest row laid out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 200 x 300 that scrolls along both axes and virtualizes the vertical one, with 1,000 rows 20 high: row 1 is 800 wide
    ///   by its style, each third row holds a box 500 wide, and the others are empty.
    ///
    /// Steps:
    /// - Settle; read the widths of rows 0, 1, and 2, and the state's largest position.
    ///
    /// Expected:
    /// - 500, 800, and 200; the largest position across is 600 (800 − 200), and down 19,700 (20,000 − 300).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CrossAxis_RowIsTheWiderOfTheBoxAndItsContent()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 1_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => WideList(items, state));
        _ = app.PumpAndSettle();

        float Width(string id) => app.Tree.Nodes.GetRef(app.Find(id).Node).Layout.Rect.Width;

        Assert.Equal((500f, 800f, 200f), (Width("row0"), Width("row1"), Width("row2")));
        Assert.Equal(new Vector2(600, 19_700), state.Scroll.MaxOffset.Get());
    }

    /// <summary>
    /// A scroll across runs no layout, keeps the rows and their boxes, and moves only the position across; a diagonal wheel over the
    /// list moves it along both axes, and a scroll across that keeps the rows allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The list of <see cref="CrossAxis_RowIsTheWiderOfTheBoxAndItsContent"/>, settled; the tree's layout runs counted.
    ///
    /// Steps:
    /// - Scroll to (100, 0); settle; read the runs, the rows, row 0's box, and the position. Wheel (20, 30) over the list; settle;
    ///   read the position. Then 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: wheel 4 px right or left
    ///   by the iteration's number, and settle.
    ///
    /// Expected:
    /// - No layout run, the rows and row 0's box as before, the position (100, 0); then (120, 30); 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CrossAxis_ScrollAcross_RunsNoLayoutAndAllocatesNothing()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 1_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => WideList(items, state));
        _ = app.PumpAndSettle();
        (int, int, int) rows = Rows(app);
        Rect box = app.Tree.Nodes.GetRef(app.Find("row0").Node).Layout.Rect;
        int runs = 0;
        app.Tree.LayoutRunHook = _ => runs++;

        state.Scroll.ScrollTo(new Vector2(100, 0));
        _ = app.PumpAndSettle();
        int runsAcross = runs;
        (int, int, int) rowsAcross = Rows(app);
        Rect boxAcross = app.Tree.Nodes.GetRef(app.Find("row0").Node).Layout.Rect;
        Vector2 across = state.Scroll.Offset.Get();
        Wheel(app, new Vector2(20, 30));
        Vector2 diagonal = state.Scroll.Offset.Get();
        void Step(int index) => Wheel(app, new Vector2(index % 2 == 0 ? 4 : -4, 0));
        for (int i = 0; i < 20; i++)
        {
            Step(i);
        }

        Assert.Equal(0, runsAcross);
        Assert.Equal(rows, rowsAcross);
        Assert.Equal(box, boxAcross);
        Assert.Equal(new Vector2(100, 0), across);
        Assert.Equal(new Vector2(120, 30), diagonal);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// With the horizontal axis named, the rows go to the right and each is as tall as the box's content box or as its content asks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box 300 x 200 that scrolls along both axes and virtualizes the horizontal one, with 1,000 rows 20 wide, each fourth holding
    ///   a box 500 high.
    ///
    /// Steps:
    /// - Settle; read the boxes of rows 4 and 5, and the state's largest position.
    ///
    /// Expected:
    /// - Row 4 at x 80, 500 high; row 5 at x 100, 200 high; the largest position (19,700, 300).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CrossAxis_HorizontalAxis_PutsTheRowsAcross()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 1_000);
        var state = new VirtualListState();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(300)
                .Height(200)
                .Overflow(Overflow.Scroll, Overflow.Scroll)
                .VirtualFor(
                    items,
                    static i => i,
                    item => (item.Get() % 4 == 0 ? Box(Box().Width(20).Height(500)) : Box()).Width(20).TestId($"row{item.Get()}"),
                    state,
                    new VirtualOptions { Axis = ScrollAxis.Horizontal }
                )
        );
        _ = app.PumpAndSettle();

        Rect four = app.Tree.Nodes.GetRef(app.Find("row4").Node).Layout.Rect;
        Rect five = app.Tree.Nodes.GetRef(app.Find("row5").Node).Layout.Rect;

        Assert.Equal((80f, 500f), (four.X, four.Height));
        Assert.Equal((100f, 200f), (five.X, five.Height));
        Assert.Equal(new Vector2(19_700, 300), state.Scroll.MaxOffset.Get());
    }

    /// <summary>
    /// A box that scrolls along both axes needs the axis to virtualize, and the axis named must be one the box scrolls along.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that scrolls along both axes; a box that scrolls only down.
    ///
    /// Steps:
    /// - Fill the first with no axis; fill the second with the horizontal axis named.
    ///
    /// Expected:
    /// - ArgumentException for each, naming the options' parameter.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CrossAxis_AxisMissingOrNotScrolled_Throws()
    {
        Signal<IReadOnlyList<int>> items = Items(0, 10);
        ArgumentException? none = null;
        ArgumentException? wrong = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            none = Assert.Throws<ArgumentException>(() =>
                Box().Overflow(Overflow.Scroll, Overflow.Scroll).VirtualFor(items, static i => i, _ => Box(), null, new VirtualOptions())
            );
            wrong = Assert.Throws<ArgumentException>(() =>
                Box()
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .VirtualFor(items, static i => i, _ => Box(), null, new VirtualOptions { Axis = ScrollAxis.Horizontal })
            );
            return Box();
        });

        Assert.Equal("options", none?.ParamName);
        Assert.Equal("options", wrong?.ParamName);
    }

    // A box 200 x 300 that scrolls along both axes and virtualizes the vertical one, with a row 20 high for each item: row 1 800 wide by
    // its style, each third row holding a box 500 wide, the others empty.
    private static Element WideList(Signal<IReadOnlyList<int>> items, VirtualListState state) =>
        Box()
            .Width(200)
            .Height(300)
            .Overflow(Overflow.Scroll, Overflow.Scroll)
            .VirtualFor(
                items,
                static i => i,
                item =>
                {
                    int i = item.Get();
                    Element row = Row(i % 3 == 0 ? [Box().Width(500).Height(20)] : []).Height(20).TestId($"row{i}");
                    return i == 1 ? row.Width(800) : row;
                },
                state,
                new VirtualOptions { Axis = ScrollAxis.Vertical }
            );

    // A mouse's wheel at (100, 150), then the frame it asks for.
    private static void Wheel(HeadlessApp app, Vector2 delta)
    {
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
                delta
            )
        );
        _ = app.PumpAndSettle();
    }
}
