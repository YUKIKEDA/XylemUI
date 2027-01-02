using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The data grid (row DG1, design §13.1, "編集できる表") over a headless window of 800 × 600: its roles, the current cell that the
// focused row tells assistive technology as its active descendant, the keys along a row and to the first and the last row, a press
// on a cell, and the app's reads and writes of the current cell. The grid is 400 × 300 between two focusable 50 × 20 boxes, at y 20;
// its rows are "r0" to "r99", 20 high, and its columns 0 to 19 are 100 wide, with headers 20 high.
public sealed class DataGridTests
{
    /// <summary>
    /// The grid is a grid of the rows' count and the columns' count, whose rows are in the box of the rows, a row group that holds
    /// their count (row AX9), and each cell a grid's cell with its column's index from 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid.
    ///
    /// Steps:
    /// - Read the information of the grid, r1, r1's parent, and r1's cell of column 3.
    ///
    /// Expected:
    /// - Grid, multiselectable, 100 rows, 20 columns. Row, row 2, in a RowGroup of 100 in the grid. GridCell, column 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_GridRowsAndGridCells()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);
        AccessibilityTree tree = scene.App.AccessibilityTree();

        AccessibilityNode grid = tree.Find(scene.Grid.Node)!;
        AccessibilityNode row = tree.Find(scene.RowOf("r1"))!;
        AccessibilityNode cell = tree.Find(scene.Cell("r1", 3).Node)!;

        Assert.Equal(
            (SemanticsRole.Grid, AccessibilityStates.Multiselectable, 100, 20),
            (grid.Role, grid.States & AccessibilityStates.Multiselectable, grid.RowCount, grid.ColumnCount)
        );
        Assert.Equal((SemanticsRole.Row, 1), (row.Role, row.RowIndex));
        AccessibilityNode rows = row.Parent!;
        Assert.Equal((SemanticsRole.RowGroup, 100), (rows.Role, rows.SizeOfSet));
        Assert.Same(grid, rows.Parent);
        Assert.Equal((SemanticsRole.GridCell, 3), (cell.Role, cell.ColumnIndex));
    }

    /// <summary>
    /// Before any row takes the focus there is no current cell; the focus that comes to a row makes the row's first cell current,
    /// which the row tells as its active descendant, and the other rows tell none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid.
    ///
    /// Steps:
    /// - Read the current cell. Focus r2; settle; read it, and the active descendants of r2 and r3.
    ///
    /// Expected:
    /// - None. (r2, 0); r2's cell of column 0; none for r3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CurrentCell_FollowsTheFocusedRow_AsItsActiveDescendant()
    {
        await using Scene scene = await Scene.StartAsync();
        DataGridCellKey<string, int>? before = scene.Current.Get();

        _ = scene.App.Focus(scene.RowElement("r2"));
        _ = scene.App.PumpAndSettle();

        Assert.Null(before);
        Assert.Equal(new DataGridCellKey<string, int>("r2", 0), scene.Current.Get());
        Assert.Equal(scene.Cell("r2", 0).Node, scene.ActiveOf("r2"));
        Assert.True(scene.ActiveOf("r3").IsNone);
    }

    /// <summary>
    /// The left and the right arrows move the current cell along its row and stop at the ends, leaving the focus on the row and the
    /// selection as it is; the row's active descendant follows the cell.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid, r0 focused, nothing selected.
    ///
    /// Steps:
    /// - Left; read the current cell. Right, Right; read it, the focus, the selection, and r0's active descendant.
    ///
    /// Expected:
    /// - (r0, 0). (r0, 2); r0 focused; nothing selected; r0's cell of column 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ArrowsAcross_MoveTheCellAlongTheRow_AndLeaveTheSelection()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Left);
        DataGridCellKey<string, int>? first = scene.Current.Get();
        scene.Press(Key.Right);
        scene.Press(Key.Right);

        Assert.Equal(new DataGridCellKey<string, int>("r0", 0), first);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), scene.Current.Get());
        Assert.Equal(scene.RowOf("r0"), scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(0, scene.Selection.Count);
        Assert.Equal(scene.Cell("r0", 2).Node, scene.ActiveOf("r0"));
    }

    /// <summary>
    /// A press and a move from row to row leave the position across of a grid while the current column shows; a key brings the
    /// current column back into the view when it does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, the current cell (r0, 5), the grid scrolled to 250 across, where column 5 shows.
    ///
    /// Steps:
    /// - Down; read the current cell and the position across. Click (r2, 5); read them. Scroll to 1,000, past column 5; settle; Down;
    ///   read them.
    ///
    /// Expected:
    /// - (r1, 5) at 250; (r2, 5) at 250; (r3, 5) at 500, the column's start.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowToRow_KeepsThePositionAcross_OrShowsTheCurrentColumn()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 5));
        _ = scene.App.PumpAndSettle();
        scene.Scroll.ScrollTo(new System.Numerics.Vector2(250, 0));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Down);
        (DataGridCellKey<string, int>? Cell, float X) down = (scene.Current.Peek(), scene.Scroll.OffsetValue.X);
        scene.Click(scene.Cell("r2", 5));
        (DataGridCellKey<string, int>? Cell, float X) pressed = (scene.Current.Peek(), scene.Scroll.OffsetValue.X);
        scene.Scroll.ScrollTo(new System.Numerics.Vector2(1_000, 0));
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Down);

        Assert.Equal((new DataGridCellKey<string, int>("r1", 5), 250f), down);
        Assert.Equal((new DataGridCellKey<string, int>("r2", 5), 250f), pressed);
        Assert.Equal((new DataGridCellKey<string, int>("r3", 5), 500f), (scene.Current.Peek(), scene.Scroll.OffsetValue.X));
    }

    /// <summary>
    /// Each key that moves from row to row leaves the position across while the current column shows, and brings the column into the
    /// view when it does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - r0 focused, then the current cell (r50, 5), the grid scrolled to 250 across, where column 5 shows.
    ///
    /// Steps:
    /// - The key; read the current cell and the position across. Scroll to 1,000, past column 5; settle; the key again; read them.
    ///
    /// Expected:
    /// - Another row each time, in column 5; at 250, then at 500, the column's start.
    /// </remarks>
    /// <param name="key">The key.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Key.Up)]
    [InlineData(Key.Down)]
    [InlineData(Key.PageUp)]
    [InlineData(Key.PageDown)]
    public async Task EachKeyToAnotherRow_KeepsThePositionAcross_OrShowsTheCurrentColumn(Key key)
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();
        scene.Current.Set(new DataGridCellKey<string, int>("r50", 5));
        _ = scene.App.PumpAndSettle();
        scene.Scroll.ScrollTo(scene.Scroll.OffsetValue with { X = 250 });
        _ = scene.App.PumpAndSettle();

        scene.Press(key);
        (DataGridCellKey<string, int> shown, float keeps) = (scene.Current.Peek()!.Value, scene.Scroll.OffsetValue.X);
        scene.Scroll.ScrollTo(scene.Scroll.OffsetValue with { X = 1_000 });
        _ = scene.App.PumpAndSettle();
        scene.Press(key);
        (DataGridCellKey<string, int> hidden, float reveals) = (scene.Current.Peek()!.Value, scene.Scroll.OffsetValue.X);

        Assert.Equal((5, 250f), (shown.Column, keeps));
        Assert.Equal((5, 500f), (hidden.Column, reveals));
        Assert.Equal(3, new[] { "r50", shown.Row, hidden.Row }.Distinct().Count());
    }

    /// <summary>
    /// The grid's FrozenCount freezes its first columns as a table's does (design §3.4, "先頭の列の固定"): a frozen cell made current
    /// stays where it is drawn, with no scroll.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid with two columns frozen, r0 focused; the box for assistive technology of r0's active descendant, its cell of
    ///   column 0, read.
    ///
    /// Steps:
    /// - End; Home; read the current cell, the position across, and the box of r0's active descendant.
    ///
    /// Expected:
    /// - (r0, 0); 1,600 still, where End took it; the same box.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FrozenCount_FreezesTheFirstColumns_AndAFrozenCurrentCellScrollsNothing()
    {
        await using Scene scene = await Scene.StartAsync(options: new() { FrozenCount = Signal.Create(2) });
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();
        Rect start = scene.BoxOfActive("r0");

        scene.Press(Key.End);
        scene.Press(Key.Home);

        Assert.Equal(new DataGridCellKey<string, int>("r0", 0), scene.Current.Get());
        Assert.Equal(1600, scene.Scroll.Offset.Get().X);
        Assert.Equal(start, scene.BoxOfActive("r0"));
    }

    /// <summary>
    /// End moves the current cell to the row's last column, scrolling it into view, Right there stays, and the row's active
    /// descendant is the cell the scroll made; Home moves to the first column; Control and the arrows across do the same.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid, r0 focused.
    ///
    /// Steps:
    /// - End; read the current cell, the position across, and r0's active descendant. Right; read the cell. Home; read the cell and the
    ///   position. Control+Right; read the cell. Control+Left; read it.
    ///
    /// Expected:
    /// - (r0, 19); 1,600 (the last column's end, 2,000, less the 400 of the viewport); r0's cell of column 19. (r0, 19). (r0, 0); 0.
    ///   (r0, 19). (r0, 0).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HomeAndEnd_MoveToTheEndsOfTheRow()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.End);
        DataGridCellKey<string, int>? end = scene.Current.Get();
        float across = scene.Scroll.Offset.Get().X;
        NodeHandle active = scene.ActiveOf("r0");
        NodeHandle lastCell = scene.Cell("r0", 19).Node;
        scene.Press(Key.Right);
        DataGridCellKey<string, int>? stay = scene.Current.Get();
        scene.Press(Key.Home);
        DataGridCellKey<string, int>? home = scene.Current.Get();
        float back = scene.Scroll.Offset.Get().X;
        scene.Press(Key.Right, KeyModifiers.Control);
        DataGridCellKey<string, int>? last = scene.Current.Get();
        scene.Press(Key.Left, KeyModifiers.Control);

        Assert.Equal(new DataGridCellKey<string, int>("r0", 19), end);
        Assert.Equal(1600, across);
        Assert.Equal(lastCell, active);
        Assert.Equal(end, stay);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 0), home);
        Assert.Equal(0, back);
        Assert.Equal(end, last);
        Assert.Equal(home, scene.Current.Get());
    }

    /// <summary>
    /// Up and Down keep the current column and select as a list's keys do; Control and End move to the last row's last cell, and
    /// Control and Home to the first row's first cell, selecting the row reached; Control, Shift, and End select the range there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid, r0 focused.
    ///
    /// Steps:
    /// - Right, Right, Down; read the current cell and the selection. Control+End; read them, and the focus. Control+Home; read the
    ///   cell and the selection. Control+Shift+End; read the number selected.
    ///
    /// Expected:
    /// - (r1, 2); r1. (r99, 19); r99; r99 focused. (r0, 0); r0. 100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlHomeAndEnd_MoveToTheFirstAndTheLastRow()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Right);
        scene.Press(Key.Right);
        scene.Press(Key.Down);
        DataGridCellKey<string, int>? down = scene.Current.Get();
        string[] downSelected = scene.SelectedKeys();
        scene.Press(Key.End, KeyModifiers.Control);
        DataGridCellKey<string, int>? end = scene.Current.Get();
        string[] endSelected = scene.SelectedKeys();
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        NodeHandle lastRow = scene.RowOf("r99");
        scene.Press(Key.Home, KeyModifiers.Control);
        DataGridCellKey<string, int>? home = scene.Current.Get();
        string[] homeSelected = scene.SelectedKeys();
        scene.Press(Key.End, KeyModifiers.Control | KeyModifiers.Shift);

        Assert.Equal(new DataGridCellKey<string, int>("r1", 2), down);
        Assert.Equal(["r1"], downSelected);
        Assert.Equal(new DataGridCellKey<string, int>("r99", 19), end);
        Assert.Equal(["r99"], endSelected);
        Assert.Equal(lastRow, focused);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 0), home);
        Assert.Equal(["r0"], homeSelected);
        Assert.Equal(100, scene.Selection.Count);
    }

    /// <summary>
    /// A press on a cell makes it the current cell, on the current row and on another.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid, r0 focused.
    ///
    /// Steps:
    /// - Press r0's cell of column 2; read the current cell. Press r3's cell of column 1; read it and the focus.
    ///
    /// Expected:
    /// - (r0, 2). (r3, 1); r3 focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_MakesTheCellCurrent()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Click(scene.Cell("r0", 2));
        DataGridCellKey<string, int>? same = scene.Current.Get();
        scene.Click(scene.Cell("r3", 1));
        NodeHandle row = scene.RowOf("r3");

        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), same);
        Assert.Equal(new DataGridCellKey<string, int>("r3", 1), scene.Current.Get());
        Assert.Equal(row, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A cell the app writes becomes the current cell, scrolled into view: its row takes the focus while the grid holds it, and is
    /// only scrolled to while the focus is elsewhere.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid, r0 focused.
    ///
    /// Steps:
    /// - Write (r50, 10); settle; read the focus, the position across, and r50's active descendant. Focus the box before the grid;
    ///   write (r80, 3); settle; read the focus, the current cell, and whether r80 is made.
    ///
    /// Expected:
    /// - r50 focused; 700 (column 10's end, 1,100, less 400); r50's cell of column 10. The box before; (r80, 3); made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppWrite_MovesTheCurrentCell_AndScrollsItIntoView()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Current.Set(new DataGridCellKey<string, int>("r50", 10));
        _ = scene.App.PumpAndSettle();
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        NodeHandle row = scene.RowOf("r50");
        float across = scene.Scroll.Offset.Get().X;
        NodeHandle active = scene.ActiveOf("r50");
        NodeHandle cell = scene.Cell("r50", 10).Node;
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();
        scene.Current.Set(new DataGridCellKey<string, int>("r80", 3));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(row, focused);
        Assert.Equal(700, across);
        Assert.Equal(cell, active);
        Assert.Equal(scene.Before.Node, scene.App.Tree.MainWindow.Focus.Focused);
        Assert.Equal(new DataGridCellKey<string, int>("r80", 3), scene.Current.Get());
        Assert.True(scene.IsMade("r80"));
    }

    /// <summary>
    /// A cell the grid cannot make current, of a row no item has or of a column the grid does not have, is written back to the
    /// current one; a column that leaves the columns gives way to the next column that is still shown.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid, r0 focused, Right pressed twice.
    ///
    /// Steps:
    /// - Write (x, 1); settle; read the current cell. Write (r0, 40); settle; read it. Take column 2 out of the columns; settle; read it.
    ///
    /// Expected:
    /// - (r0, 2). (r0, 2). (r0, 3).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CellNotThere_IsWrittenBack_AndAGoneColumnGivesWayToTheNext()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Right);
        scene.Press(Key.Right);

        scene.Current.Set(new DataGridCellKey<string, int>("x", 1));
        _ = scene.App.PumpAndSettle();
        DataGridCellKey<string, int>? noRow = scene.Current.Get();
        scene.Current.Set(new DataGridCellKey<string, int>("r0", 40));
        _ = scene.App.PumpAndSettle();
        DataGridCellKey<string, int>? noColumn = scene.Current.Get();
        scene.Columns.Set([.. scene.Columns.Get().Where(column => column.Key != 2)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), noRow);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 2), noColumn);
        Assert.Equal(new DataGridCellKey<string, int>("r0", 3), scene.Current.Get());
    }

    /// <summary>
    /// The look of a cell is told whether the cell is current and whether the last column meets the box's end, one signal for the
    /// grid, and the cell it makes is the grid's cell.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid of 20 columns wider than its box, whose look wraps each cell's content in a box and keeps the signals of
    ///   whether it is current and whether the end meets the box's; r0 focused.
    ///
    /// Steps:
    /// - Right; read the signals of r0's cells of columns 0 and 1, and the role of the look of r0's cell of column 1.
    ///
    /// Expected:
    /// - False, true; one signal of the end for both cells, false, as the columns go past the box; GridCell.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Look_IsToldWhetherTheCellIsCurrent()
    {
        var current = new Dictionary<NodeHandle, IReadOnlySignal<bool>>();
        var looks = new Dictionary<NodeHandle, Element>();
        var ends = new Dictionary<NodeHandle, IReadOnlySignal<bool>>();
        await using Scene scene = await Scene.StartAsync(
            options: new()
            {
                Cell = look =>
                {
                    Element cell = Box(look.Content);
                    current[look.Content.Node] = look.IsCurrent;
                    ends[look.Content.Node] = look.MeetsEnd;
                    looks[look.Content.Node] = cell;
                    return cell;
                },
            }
        );
        _ = scene.App.Focus(scene.RowElement("r0"));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Right);

        Assert.False(current[scene.Cell("r0", 0).Node].Get());
        Assert.True(current[scene.Cell("r0", 1).Node].Get());
        Assert.Same(ends[scene.Cell("r0", 0).Node], ends[scene.Cell("r0", 1).Node]);
        Assert.False(ends[scene.Cell("r0", 0).Node].Get());
        Assert.Equal(SemanticsRole.GridCell, scene.App.AccessibilityTree().Find(looks[scene.Cell("r0", 1).Node].Node)!.Role);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<(string Row, int Column), Element> _cells = [];

        private Scene(SelectionModel<string> selection) => Selection = selection;

        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; }

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Signal<IReadOnlyList<TableColumn<string, int>>> Columns { get; private set; } = null!;

        public IReadOnlyList<string> Rows { get; } = [.. Enumerable.Range(0, 100).Select(i => $"r{i}")];

        public Element Grid { get; private set; }

        public Element Before { get; private set; }

        // The rows' scroll box, found from the first row at the start, while it is made.
        public ScrollState Scroll { get; private set; } = null!;

        public static async Task<Scene> StartAsync(SelectionMode mode = SelectionMode.Single, DataGridOptions<string, string, int>? options = null)
        {
            var scene = new Scene(new SelectionModel<string>(mode));
            var list = new TableColumn<string, int>[20];
            for (int i = 0; i < list.Length; i++)
            {
                int column = i;
                list[i] = new TableColumn<string, int>(
                    column,
                    () => Box().Height(20),
                    item => scene.MakeCell(item.Get(), column),
                    Signal.Create(ColumnWidth.Fixed(100))
                );
            }

            scene.Columns = Signal.Create<IReadOnlyList<TableColumn<string, int>>>(list);
            DataGridOptions<string, string, int> made = (options ?? new DataGridOptions<string, string, int>()) with { CurrentCell = scene.Current };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.Grid = DataGrid(Signal.Create(scene.Rows), s => s, scene.Columns, scene.Selection, made).Width(400).Height(300);
                return Column(scene.Before, scene.Grid, Box().Width(50).Height(20).Focusable());
            });
            _ = scene.App.PumpAndSettle();
            scene.Scroll = scene.App.Tree.ScrollStateOf(scene.App.Tree.Nodes.GetRef(scene.RowOf("r0")).Parent)!;
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void Click(Element element)
        {
            App.Pointer.Click(element);
            _ = App.PumpAndSettle();
        }

        public string[] SelectedKeys() => [.. Selection.SelectedKeys(Rows, s => s)];

        public Element Cell(string row, int column) => _cells[(row, column)];

        // A row's node: the parent of its made cells, or of the looks around them.
        public NodeHandle RowOf(string row)
        {
            NodeHandle cell = _cells.First(pair => pair.Key.Row == row && App.Tree.Nodes.IsAlive(pair.Value.Node)).Value.Node;
            for (NodeHandle at = cell; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.Row })
                {
                    return at;
                }
            }
        }

        public Element RowElement(string row) => new(App.Tree, RowOf(row));

        public bool IsMade(string row) => _cells.Any(pair => pair.Key.Row == row && App.Tree.Nodes.IsAlive(pair.Value.Node));

        // The node a row tells as its active descendant; none when it tells none.
        public NodeHandle ActiveOf(string row) => App.AccessibilityOf(RowElement(row)).ActiveDescendant.Node;

        // The box for assistive technology of the cell a row tells as its active descendant.
        public Rect BoxOfActive(string row) => App.AccessibilityOf(new Element(App.Tree, ActiveOf(row))).Bounds;

        private Element MakeCell(string row, int column)
        {
            Element cell = Box().Width(100).Height(20);
            _cells[(row, column)] = cell;
            return cell;
        }
    }
}
