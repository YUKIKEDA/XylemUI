using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The editing and the keys of a data grid whose first columns are frozen (row DG1d, design §3.4, "先頭の列の固定", and §13.1, "編集
// できる表") over a headless window of 800 × 600. The grid is 400 × 300 at (0, 0); its rows are "r0" to "r9" under headers 20 high, and
// its ten columns, keys 0 to 9, are 100 wide and hold text that edits; the first two are frozen, so that the other columns scroll from
// x 200 to 400. Each column refuses an empty text with "Required".
public sealed class DataGridFrozenTests
{
    /// <summary>
    /// F2 on a frozen cell of a grid scrolled across edits it where it is drawn, and the grid does not scroll back to where the
    /// cell's row starts; Enter takes the value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 1) current, the grid scrolled to 300 across.
    ///
    /// Steps:
    /// - F2; read the position across and the box of the editor; type "!"; Enter; read the value and the position.
    ///
    /// Expected:
    /// - 300; the editor is between x 100 and 200; the value with "!" at its end, still 300.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F2_OnAFrozenCell_EditsItWhereItIsDrawn_AndScrollsNothing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 1);
        scene.ScrollAcross(300);

        scene.Press(Key.F2);
        float editing = scene.Scroll.OffsetValue.X;
        Rect editor = scene.FocusedBox();
        scene.Type("!");
        scene.Press(Key.Enter);

        Assert.Equal(300, editing);
        Assert.InRange(editor.X, 100, 199);
        Assert.Equal(("r0.1!", 300f), (scene.Values[("r0", 1)], scene.Scroll.OffsetValue.X));
    }

    /// <summary>
    /// F2 on a cell that the frozen columns cover, which the user scrolled away, scrolls it to where they end, and not to the start
    /// of the viewport, which they cover.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 3) current, the grid scrolled to 250 across: column 3 would be drawn from x 50, under the frozen columns.
    ///
    /// Steps:
    /// - F2; read the position across and the box of the editor.
    ///
    /// Expected:
    /// - The editor is between x 200 and 300, after a scroll to 100 or a little past it (the editor's inset in its cell).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F2_OnACellUnderTheFrozenColumns_ScrollsItPastThem()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 3);
        scene.ScrollAcross(250);

        scene.Press(Key.F2);

        Assert.InRange(scene.Scroll.OffsetValue.X, 90, 120);
        Assert.InRange(scene.FocusedBox().X, 200, 299);
    }

    /// <summary>
    /// Tab from the last frozen cell commits it and edits the first cell that scrolls, which shows right after the frozen columns;
    /// Shift+Tab goes back to the frozen cell and scrolls nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 1) current, the grid scrolled to 300 across.
    ///
    /// Steps:
    /// - F2; Tab; read the current cell, the position across, and the editor's box. Scroll to 300; Shift+Tab; read them.
    ///
    /// Expected:
    /// - (r0, 2), 0, the editor between x 200 and 300; then (r0, 1), 300, between x 100 and 200.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_AcrossTheEdge_EditsTheNextCellPastTheFrozenOnes()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 1);
        scene.ScrollAcross(300);

        scene.Press(Key.F2);
        scene.Press(Key.Tab);
        (DataGridCellKey<string, int>? Cell, float X) next = (scene.Current.Peek(), scene.Scroll.OffsetValue.X);
        Rect nextBox = scene.FocusedBox();
        scene.ScrollAcross(300);
        scene.Press(Key.Tab, KeyModifiers.Shift);

        Assert.Equal((new DataGridCellKey<string, int>("r0", 2), 0f), next);
        Assert.InRange(nextBox.X, 200, 299);
        Assert.Equal((new DataGridCellKey<string, int>("r0", 1), 300f), (scene.Current.Peek(), scene.Scroll.OffsetValue.X));
        Assert.InRange(scene.FocusedBox().X, 100, 199);
    }

    /// <summary>
    /// The arrows cross the edge of the frozen columns: Right from the last frozen cell shows the first column that scrolls, and
    /// Left from it into the frozen cell leaves the position across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 1) current, the grid scrolled to 300 across.
    ///
    /// Steps:
    /// - Right; read the current cell and the position. Scroll to 300; Left; read them.
    ///
    /// Expected:
    /// - (r0, 2) at 0; (r0, 1) at 300.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_AcrossTheEdge_ShowTheCell()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 1);
        scene.ScrollAcross(300);

        scene.Press(Key.Right);
        (DataGridCellKey<string, int>? Cell, float X) right = (scene.Current.Peek(), scene.Scroll.OffsetValue.X);
        scene.ScrollAcross(300);
        scene.Press(Key.Left);

        Assert.Equal((new DataGridCellKey<string, int>("r0", 2), 0f), right);
        Assert.Equal((new DataGridCellKey<string, int>("r0", 1), 300f), (scene.Current.Peek(), scene.Scroll.OffsetValue.X));
    }

    /// <summary>
    /// A press on a frozen cell of a grid scrolled across makes that cell current, not the cell of the column that the scroll took
    /// under it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid scrolled to 300 across.
    ///
    /// Steps:
    /// - Click at (150, 30), in r0's frozen cell of column 1; read the current cell and the position. Click at (250, 30).
    ///
    /// Expected:
    /// - (r0, 1) at 300; then (r0, 5), which the scroll put there.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_OnAFrozenCell_TakesThatCell()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollAcross(300);

        scene.ClickAt(150, 30);
        (DataGridCellKey<string, int>? Cell, float X) frozen = (scene.Current.Peek(), scene.Scroll.OffsetValue.X);
        scene.ClickAt(250, 30);

        Assert.Equal((new DataGridCellKey<string, int>("r0", 1), 300f), frozen);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 5), scene.Current.Peek());
    }

    /// <summary>
    /// The reason a frozen cell's value is refused shows at the editor where it is drawn.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 1) current, the grid scrolled to 300 across.
    ///
    /// Steps:
    /// - F2; Ctrl+A and Backspace; Enter; read the popup's anchor and the position across.
    ///
    /// Expected:
    /// - One popup, which overlaps x 100 to 200; 300 still.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RefusedValue_InAFrozenCell_ShowsItsReasonThere()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 1);
        scene.ScrollAcross(300);

        scene.Press(Key.F2);
        scene.Press(Key.A, KeyModifiers.Control);
        scene.Press(Key.Back);
        scene.Press(Key.Enter);

        Element reason = Assert.Single(scene.App.Popups);
        Rect box = scene.App.Frames.WindowBox(reason.Node);
        Assert.True(box.X < 200 && box.X + box.Width > 100, $"The reason is at {box}.");
        Assert.Equal(300, scene.Scroll.OffsetValue.X);
    }

    /// <summary>
    /// A drag of a frozen header's edge, in a grid scrolled across, changes that column's width, and the grid does not scroll.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid scrolled to 300 across.
    ///
    /// Steps:
    /// - Press at (199, 10), on the end of column 1's header; move 40 right; release; settle; read column 1's width and the position.
    ///
    /// Expected:
    /// - 140; 300 still.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_OfAFrozenHeadersEdge_ChangesItsWidth()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollAcross(300);

        scene.App.Pointer.Move(199, 10);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(239, 10);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(ColumnWidth.Fixed(140), scene.Widths[1].Peek());
        Assert.Equal(300, scene.Scroll.OffsetValue.X);
    }

    /// <summary>
    /// The first columns of the list are the frozen ones: when the app takes a frozen column out, the next one is frozen in its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid scrolled to 300 across.
    ///
    /// Steps:
    /// - Set the list without its first column; settle; click at (50, 30) and at (150, 30), and read the current cell after each.
    ///
    /// Expected:
    /// - (r0, 1) and (r0, 2).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AFrozenColumnTakenOut_TheNextIsFrozen()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollAcross(300);

        scene.Columns.Set([.. scene.Columns.Peek().Skip(1)]);
        _ = scene.App.PumpAndSettle();
        scene.ClickAt(50, 30);
        DataGridCellKey<string, int>? first = scene.Current.Peek();
        scene.ClickAt(150, 30);

        Assert.Equal(new DataGridCellKey<string, int>("r0", 1), first);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), scene.Current.Peek());
    }

    /// <summary>
    /// The app changes the number of frozen columns of a grid that shows (the owner's answer, Issue #1822's comment 8285150033): the
    /// position across, the current cell, and an editing with its typed text stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, (r0, 6) current and in editing, "!" typed at the end of its text, the grid scrolled to 400 across.
    ///
    /// Steps:
    /// - For each number 1, 0, 3, and 2: set it; settle; read the position, the current cell, whether the same node has the focus, and
    ///   the cell at (50, 50) by assistive technology's column number. Then Enter; read the value.
    ///
    /// Expected:
    /// - 400, (r0, 6), and the same node each time; the column at the start is 0 while columns are frozen and 4 with 0; "r0.6!".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FrozenCount_Changed_KeepsThePositionTheCellAndTheEditing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 6);
        scene.ScrollAcross(400);
        scene.Press(Key.F2);
        scene.Type("!");
        NodeHandle editor = scene.App.Tree.Focus.Focused;

        foreach ((int count, int atStart) in ((int, int)[])[(1, 0), (0, 4), (3, 0), (2, 0)])
        {
            scene.Frozen.Set(count);
            _ = scene.App.PumpAndSettle();
            Assert.Equal((400f, new DataGridCellKey<string, int>("r0", 6)), (scene.Scroll.OffsetValue.X, scene.Current.Peek()!.Value));
            Assert.Equal(editor, scene.App.Tree.Focus.Focused);
            Assert.Equal(atStart, scene.ColumnAt(50));
        }

        scene.Press(Key.Enter);
        Assert.Equal("r0.6!", scene.Values[("r0", 6)]);
    }

    /// <summary>
    /// More frozen columns than the grid has freeze them all, which are as wide as the view or wider here, so that the whole row
    /// scrolls; fewer columns than the number, narrower than the view, freeze.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid scrolled to 300 across.
    ///
    /// Steps:
    /// - Set the number 50; settle; read the column at x 50 and the position. Set the list of the first three columns; settle; read
    ///   the column at x 50.
    ///
    /// Expected:
    /// - Column 3 at 300; then column 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FrozenCount_PastTheColumns_FreezesThemAll()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollAcross(300);

        scene.Frozen.Set(50);
        _ = scene.App.PumpAndSettle();
        (int Column, float X) all = (scene.ColumnAt(50), scene.Scroll.OffsetValue.X);
        scene.Columns.Set([.. scene.Columns.Peek().Take(3)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((3, 300f), all);
        Assert.Equal(0, scene.ColumnAt(50));
    }

    /// <summary>
    /// A scroll across after the number of frozen columns changed allocates nothing in a frame that keeps the columns made.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid scrolled to 300 across; the number of frozen columns changed from 2 to 1 and settled.
    ///
    /// Steps:
    /// - Scroll by 1 between 300 and 301, settled each time, 1,000 times in the windows of
    ///   <c>PerformanceAssert.DoesNotAllocate</c>.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollAcross_AfterTheNumberChanged_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollAcross(300);
        scene.Frozen.Set(1);
        _ = scene.App.PumpAndSettle();

        _ = PerformanceAssert.DoesNotAllocate(
            1_000,
            i =>
            {
                scene.Scroll.ScrollTo(new System.Numerics.Vector2(300 + (i & 1), 0));
                _ = scene.App.PumpAndSettle();
            }
        );
    }

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Signal<IReadOnlyList<IDataGridColumn<string, int>>> Columns { get; private set; } = null!;

        public Signal<int> Frozen { get; } = Signal.Create(2);

        public List<Signal<ColumnWidth>> Widths { get; } = [];

        public Dictionary<(string Row, int Column), string> Values { get; } = [];

        public ScrollState Scroll { get; private set; } = null!;

        public static async Task<Scene> StartAsync()
        {
            var scene = new Scene();
            string[] rows = [.. Enumerable.Range(0, 10).Select(i => $"r{i}")];
            var columns = new IDataGridColumn<string, int>[10];
            for (int i = 0; i < columns.Length; i++)
            {
                int column = i;
                foreach (string row in rows)
                {
                    scene.Values[(row, column)] = $"{row}.{column}";
                }

                scene.Widths.Add(Signal.Create(ColumnWidth.Fixed(100)));
                columns[i] = new DataGridColumn<string, int, string>(
                    column,
                    () => Box().Height(20),
                    row => scene.Values[(row, column)],
                    scene.Widths[i]
                )
                {
                    Commit = (row, value) =>
                    {
                        if (value.Length == 0)
                        {
                            return "Required";
                        }

                        scene.Values[(row, column)] = value;
                        return null;
                    },
                };
            }

            scene.Columns = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns);
            var options = new DataGridOptions<string, string, int> { CurrentCell = scene.Current, FrozenCount = scene.Frozen };
            scene.App = await HeadlessApp.StartAsync(() =>
                DataGrid(
                        Signal.Create<IReadOnlyList<string>>(rows),
                        s => s,
                        scene.Columns,
                        new SelectionModel<string>(SelectionMode.Single),
                        options
                    )
                    .Width(400)
                    .Height(300)
            );
            _ = scene.App.PumpAndSettle();
            scene.Scroll = scene.App.Tree.ScrollStateOf(scene.App.Tree.Nodes.GetRef(scene.RowOf("r0").Node).Parent)!;
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // Focuses the row and makes its cell of the column the current one.
        public void MakeCurrent(string row, int column)
        {
            _ = App.Focus(RowOf(row));
            _ = App.PumpAndSettle();
            Current.Set(new DataGridCellKey<string, int>(row, column));
            _ = App.PumpAndSettle();
        }

        public void ScrollAcross(float x)
        {
            Scroll.ScrollTo(new System.Numerics.Vector2(x, 0));
            _ = App.PumpAndSettle();
            Assert.Equal(x, Scroll.OffsetValue.X);
        }

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void Type(string text)
        {
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        public void ClickAt(int x, int y)
        {
            App.Pointer.Move(x, y);
            App.Pointer.Down();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        // Where the focused node is drawn: the editor, while a cell is edited.
        public Rect FocusedBox() => App.Frames.WindowBox(App.Tree.Focus.Focused);

        // The index of r1's column drawn at an x; the frozen ones, the first, are over the others.
        public int ColumnAt(float x) =>
            App.FindByRole(SemanticsRole.GridCell)
                .Where(c => App.AccessibilityOf(c).Bounds is var b && b.X <= x && x < b.X + b.Width && b.Y <= 50 && b.Y + b.Height > 50)
                .Min(c => App.AccessibilityOf(c).ColumnIndex) - 1;

        private Element RowOf(string row) =>
            App.FindByRole(SemanticsRole.Row)
                .First(r => App.AccessibilityOf(r).IsFocusable && App.AccessibilityOf(r).PositionInSet == int.Parse(row[1..]) + 1);
    }
}
