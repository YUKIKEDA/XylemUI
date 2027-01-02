using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// A data grid's row details (row DG1i, design §13.1, "行の詳細"; the owner's answers on Issue #1822's comments 8088014817,
// 8088157657 and 8116220848) over a headless window of 800 × 600. The grid is 400 × 300 between two focusable 50 × 20 boxes; its
// rows are "r0" to "r49", 20 high, and its columns 0 to 4 are 100 wide, with headers 20 high; a cell of column 0 holds a focusable
// box 10 × 10. A row's details are a column 30 high that holds a focusable box 60 × 10.
public sealed class DataGridRowDetailsTests
{
    /// <summary>
    /// By default only the selected row shows its details, below its cells and in its height, and the rows below move down by
    /// them; the details are made again each time they show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid with details and the default visibility.
    ///
    /// Steps:
    /// - Read whether r1 has details. Select r1; read r1's height, where r2 starts, and whether the details are below r1's cells.
    ///   Select r2; read whether r1's details live and r1's height. Select r1 again; read how many times r1's details were made.
    ///
    /// Expected:
    /// - None. 50; 50 below r1's start; below. Gone; 20. Twice.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WhenSelected_ShowsTheSelectedRowsDetails_InItsHeight_MadeEachTime()
    {
        await using Scene scene = await Scene.StartAsync();
        bool before = scene.HasDetails("r1");

        scene.Select("r1");
        Rect row = scene.BoxOf(scene.RowOf("r1"));
        Rect next = scene.BoxOf(scene.RowOf("r2"));
        Rect details = scene.BoxOf(scene.Details["r1"].Node);
        Rect cell = scene.BoxOf(scene.Cell("r1", 0).Node);
        Element first = scene.Details["r1"];
        scene.Select("r2");
        bool lives = scene.App.Tree.Nodes.IsAlive(first.Node);
        float after = scene.BoxOf(scene.RowOf("r1")).Height;
        scene.Select("r1");

        Assert.False(before);
        Assert.Equal(50, row.Height);
        Assert.Equal(row.Y + 50, next.Y);
        Assert.Equal(cell.Y + cell.Height, details.Y);
        Assert.False(lives);
        Assert.Equal(20, after);
        Assert.Equal(2, scene.Made["r1"]);
    }

    /// <summary>
    /// Visible shows every row's details; Collapsed shows only the rows the app opens, selected or not, and follows the app's writes
    /// of the set; WhenSelected shows the opened rows besides the selected one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three grids: Visible; Collapsed with r2 open and r0 selected; WhenSelected with r4 open and r0 selected.
    ///
    /// Steps:
    /// - Read which of r0 to r4 have details in each; in the second, write r3 alone open and read them again.
    ///
    /// Expected:
    /// - All five. r2 alone, then r3 alone. r0 and r4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Visibility_AndOpenRows_ChooseTheRowsThatShowDetails()
    {
        string[] visible;
        await using (Scene scene = await Scene.StartAsync(visibility: DataGridRowDetailsVisibility.Visible))
        {
            visible = scene.RowsWithDetails();
        }

        var open = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "r2" });
        string[] collapsed;
        string[] written;
        await using (Scene scene = await Scene.StartAsync(visibility: DataGridRowDetailsVisibility.Collapsed, open: open))
        {
            scene.Select("r0");
            collapsed = scene.RowsWithDetails();
            open.Set(new HashSet<string> { "r3" });
            _ = scene.App.PumpAndSettle();
            written = scene.RowsWithDetails();
        }

        string[] both;
        await using (Scene scene = await Scene.StartAsync(open: Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "r4" })))
        {
            scene.Select("r0");
            both = scene.RowsWithDetails();
        }

        Assert.Equal(["r0", "r1", "r2", "r3", "r4"], visible);
        Assert.Equal(["r2"], collapsed);
        Assert.Equal(["r3"], written);
        Assert.Equal(["r0", "r4"], both);
    }

    /// <summary>
    /// Assistive technology reads the shown details as a group named "Details", the row's child after its cells, and reads no
    /// group for a row whose details are hidden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid with details, r1 selected.
    ///
    /// Steps:
    /// - Read r1's and r2's children in the accessibility tree.
    ///
    /// Expected:
    /// - r1: the five cells, then a Group named "Details" that holds the details. r2: the five cells alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ShownDetailsAreAGroupAfterTheCells()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Select("r1");
        AccessibilityTree tree = scene.App.AccessibilityTree();

        SemanticsRole[] shown = [.. tree.Find(scene.RowOf("r1"))!.Children.Select(child => child.Role)];
        SemanticsRole[] hidden = [.. tree.Find(scene.RowOf("r2"))!.Children.Select(child => child.Role)];
        NodeHandle group = tree.Find(scene.RowOf("r1"))!.Children[^1].Node;

        Assert.Equal([.. Enumerable.Repeat(SemanticsRole.GridCell, 5), SemanticsRole.Group], shown);
        Assert.Equal(Enumerable.Repeat(SemanticsRole.GridCell, 5), hidden);
        Assert.Equal("Details", scene.App.AccessibilityOf(new Element(scene.App.Tree, group)).Name);
        Assert.True(scene.App.Tree.IsInSubtree(scene.Details["r1"].Node, group));
    }

    /// <summary>
    /// Tab from the row goes to the parts of its current cell, then to those of its details, then out of the grid; Shift+Tab comes
    /// back the same way.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid with details, r1 selected and focused, the current cell (r1, 0).
    ///
    /// Steps:
    /// - Tab three times, reading the focus after each. Shift+Tab three times, reading it after each.
    ///
    /// Expected:
    /// - r1's cell's part, r1's details' part, the box after the grid. r1's details' part, r1's cell's part, r1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_GoesFromTheRowToItsCellThenItsDetails_ThenOut()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Select("r1");
        _ = scene.App.Focus(scene.RowElement("r1"));
        _ = scene.App.PumpAndSettle();

        NodeHandle[] forward = [scene.Tab(), scene.Tab(), scene.Tab()];
        NodeHandle[] back = [scene.Tab(back: true), scene.Tab(back: true), scene.Tab(back: true)];

        Assert.Equal([scene.CellParts["r1"].Node, scene.Parts["r1"].Node, scene.After.Node], forward);
        Assert.Equal([scene.Parts["r1"].Node, scene.CellParts["r1"].Node, scene.RowOf("r1")], back);
    }

    /// <summary>
    /// While several rows show their details, Tab stops only in the row it stops at: the parts of the other rows' details and cells
    /// are passed, whether Visible shows them all or the app opens them; Shift+Tab into the grid comes to the row's details.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two grids: Visible, r1 focused; Collapsed with r0, r2 and r3 open, r2 focused.
    ///
    /// Steps:
    /// - In each, Tab three times, reading the focus after each; Shift+Tab, reading it.
    ///
    /// Expected:
    /// - The focused row's cell's part, its details' part, the box after the grid; the focused row's details' part.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ManyRowsShowDetails_TabStopsOnlyInTheFocusedRow()
    {
        (NodeHandle[] Forward, NodeHandle Back, NodeHandle[] Expected) visible;
        await using (Scene scene = await Scene.StartAsync(visibility: DataGridRowDetailsVisibility.Visible))
        {
            visible = TabAround(scene, "r1");
        }

        (NodeHandle[] Forward, NodeHandle Back, NodeHandle[] Expected) open;
        var rows = Signal.Create<IReadOnlySet<string>>(new HashSet<string> { "r0", "r2", "r3" });
        await using (Scene scene = await Scene.StartAsync(visibility: DataGridRowDetailsVisibility.Collapsed, open: rows))
        {
            open = TabAround(scene, "r2");
        }

        Assert.Equal(visible.Expected, visible.Forward);
        Assert.Equal(visible.Expected[1], visible.Back);
        Assert.Equal(open.Expected, open.Forward);
        Assert.Equal(open.Expected[1], open.Back);
    }

    /// <summary>
    /// A press on a part in another row's details focuses it, and that row becomes the one Tab stops in; a press on a part in a cell
    /// of another row does the same, its cell becoming the current one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid with every row's details shown, r1 focused.
    ///
    /// Steps:
    /// - Press the part in r3's details; read the focus; Tab; read it; Shift+Tab twice; read it after each. Press the part in r5's
    ///   cell; read the current cell; Tab; read the focus.
    ///
    /// Expected:
    /// - r3's details' part; the box after the grid; r3's details' part, r3's cell's part. (r5, 0); r5's details' part.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnAPartInAnotherRow_MakesItTheRowTabStopsIn()
    {
        await using Scene scene = await Scene.StartAsync(visibility: DataGridRowDetailsVisibility.Visible);
        _ = scene.App.Focus(scene.RowElement("r1"));
        _ = scene.App.PumpAndSettle();

        scene.App.Pointer.Click(scene.Parts["r3"]);
        _ = scene.App.PumpAndSettle();
        NodeHandle pressed = scene.App.Tree.MainWindow.Focus.Focused;
        NodeHandle[] around = [scene.Tab(), scene.Tab(back: true), scene.Tab(back: true)];
        scene.App.Pointer.Click(scene.CellParts["r5"]);
        _ = scene.App.PumpAndSettle();
        DataGridCellKey<string, int>? current = scene.Current.Get();
        NodeHandle next = scene.Tab();

        Assert.Equal(scene.Parts["r3"].Node, pressed);
        Assert.Equal([scene.After.Node, scene.Parts["r3"].Node, scene.CellParts["r3"].Node], around);
        Assert.Equal(new DataGridCellKey<string, int>("r5", 0), current);
        Assert.Equal(scene.Parts["r5"].Node, next);
    }

    /// <summary>
    /// Tab into the grid while the row it stops at is scrolled out of the rows made comes, after the header's stop, to that row, and
    /// on to its parts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid with details, r1 selected and focused; then the box before the grid focused and the rows scrolled to the
    ///   end, which leaves r1 unmade.
    ///
    /// Steps:
    /// - Read whether r1 is made. Tab four times, reading the focus after each.
    ///
    /// Expected:
    /// - Not made. The header's stop, which is none of the next three; r1, r1's cell's part, r1's details' part.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowScrolledOut_TabComesBackToItAndItsParts()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Select("r1");
        _ = scene.App.Focus(scene.RowElement("r1"));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Before);
        scene.Scroll.ScrollTo(new Vector2(0, 10_000));
        _ = scene.App.PumpAndSettle();
        bool made = scene.IsMade("r1");

        NodeHandle header = scene.Tab();
        NodeHandle row = scene.Tab();
        NodeHandle[] parts = [scene.Tab(), scene.Tab()];

        Assert.False(made);
        Assert.DoesNotContain(header, (NodeHandle[])[row, .. parts]);
        Assert.Equal(scene.RowOf("r1"), row);
        Assert.Equal([scene.CellParts["r1"].Node, scene.Parts["r1"].Node], parts);
    }

    /// <summary>
    /// The keys of a part in the details are its own: the arrows move neither the current cell nor the focused row, and a press in
    /// the details makes no cell current, wherever it is across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single grid with details, r1 selected and focused, the current cell (r1, 0); then the part in r1's details focused.
    ///
    /// Steps:
    /// - Right; Down; read the current cell, the focus, and the selection. Press r1's details under column 2; read the current cell.
    ///
    /// Expected:
    /// - (r1, 0); the part; r1. (r1, 0).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task KeysAndPressesInTheDetails_LeaveTheCurrentCellAndTheRow()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Select("r1");
        _ = scene.App.Focus(scene.RowElement("r1"));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Parts["r1"]);
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Right);
        scene.Press(Key.Down);
        DataGridCellKey<string, int>? keyed = scene.Current.Get();
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        string[] selected = [.. scene.Selection.SelectedKeys(scene.Rows, s => s)];
        Rect details = scene.BoxOf(scene.Details["r1"].Node);
        scene.App.Pointer.Click((int)(details.X + 250), (int)(details.Y + 25));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DataGridCellKey<string, int>("r1", 0), keyed);
        Assert.Equal(scene.Parts["r1"].Node, focused);
        Assert.Equal(["r1"], selected);
        Assert.Equal(new DataGridCellKey<string, int>("r1", 0), scene.Current.Get());
    }

    /// <summary>
    /// Frozen details stay at the start of the view while the rows scroll across, as wide as the view; details that are not frozen
    /// move with the row, as wide as its cells.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two single grids with details, r1 selected: frozen, and not.
    ///
    /// Steps:
    /// - Scroll 60 across; read the box of r1's details' holder, the grid's box, and the viewport, in each.
    ///
    /// Expected:
    /// - Frozen: at the grid's start, the viewport's width. Not frozen: 60 before the grid's start, 500 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowDetailsFrozen_KeepsTheDetailsInTheView_WhileTheRowsScrollAcross()
    {
        (Rect Holder, Rect Grid, float Viewport) frozen;
        await using (Scene scene = await Scene.StartAsync(frozen: true))
        {
            frozen = ScrolledDetails(scene);
        }

        (Rect Holder, Rect Grid, float Viewport) moving;
        await using (Scene scene = await Scene.StartAsync())
        {
            moving = ScrolledDetails(scene);
        }

        Assert.Equal((frozen.Grid.X, frozen.Viewport), (frozen.Holder.X, frozen.Holder.Width));
        Assert.Equal((moving.Grid.X - 60, 500f), (moving.Holder.X, moving.Holder.Width));
    }

    /// <summary>
    /// A row's look is given the details to hold in its Details, and a grid with no details gives none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two single grids with a look of a row that holds its cells and its details in a column: with details, and without.
    ///
    /// Steps:
    /// - Select r1; read the Details r1's look was given, and in the first whether r1's details are under it.
    ///
    /// Expected:
    /// - A node that holds r1's details. None.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowLook_IsGivenTheDetails()
    {
        var given = new Dictionary<string, Element>();
        DataGridOptions<string, string, int> looked = new()
        {
            Row = look =>
            {
                given[look.Item.Get()] = look.Details;
                return look.Details.IsNone ? Column(look.Cells) : Column(look.Cells, look.Details);
            },
        };
        bool holds;
        await using (Scene scene = await Scene.StartAsync(options: looked))
        {
            scene.Select("r1");
            holds = scene.App.Tree.IsInSubtree(scene.Details["r1"].Node, given["r1"].Node);
        }

        given.Clear();
        await using (Scene scene = await Scene.StartAsync(options: looked, details: false))
        {
            scene.Select("r1");
        }

        Assert.True(holds);
        Assert.True(given["r1"].IsNone);
    }

    // Focuses a row, then tabs three times and back once: the focus after each, and what the three should be.
    private static (NodeHandle[] Forward, NodeHandle Back, NodeHandle[] Expected) TabAround(Scene scene, string row)
    {
        _ = scene.App.Focus(scene.RowElement(row));
        _ = scene.App.PumpAndSettle();
        NodeHandle[] forward = [scene.Tab(), scene.Tab(), scene.Tab()];
        NodeHandle back = scene.Tab(back: true);
        return (forward, back, [scene.CellParts[row].Node, scene.Parts[row].Node, scene.After.Node]);
    }

    // Scrolls a grid with r1 selected 60 across, and reads the window box of r1's details' holder, the grid's, and the viewport's
    // width.
    private static (Rect Holder, Rect Grid, float Viewport) ScrolledDetails(Scene scene)
    {
        scene.Select("r1");
        scene.Scroll.ScrollTo(new Vector2(60, 0));
        _ = scene.App.PumpAndSettle();
        NodeHandle holder = scene.App.Tree.Nodes.GetRef(scene.Details["r1"].Node).Parent;
        return (scene.BoxOf(holder), scene.BoxOf(scene.Grid.Node), scene.Scroll.Viewport.Get().Width);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<(string Row, int Column), Element> _cells = [];

        private Scene(SelectionModel<string> selection) => Selection = selection;

        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; }

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public IReadOnlyList<string> Rows { get; } = [.. Enumerable.Range(0, 50).Select(i => $"r{i}")];

        // The details made last for each row, the focusable part in them, and how many times each row's were made.
        public Dictionary<string, Element> Details { get; } = [];

        public Dictionary<string, Element> Parts { get; } = [];

        // The focusable part in each row's cell of column 0, made last.
        public Dictionary<string, Element> CellParts { get; } = [];

        public Dictionary<string, int> Made { get; } = [];

        public Element Grid { get; private set; }

        public Element Before { get; private set; }

        public Element After { get; private set; }

        public ScrollState Scroll { get; private set; } = null!;

        public static async Task<Scene> StartAsync(
            DataGridRowDetailsVisibility visibility = DataGridRowDetailsVisibility.WhenSelected,
            IReadOnlySignal<IReadOnlySet<string>>? open = null,
            bool frozen = false,
            DataGridOptions<string, string, int>? options = null,
            bool details = true
        )
        {
            var scene = new Scene(new SelectionModel<string>(SelectionMode.Single));
            var list = new TableColumn<string, int>[5];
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

            DataGridOptions<string, string, int> made = (options ?? new DataGridOptions<string, string, int>()) with
            {
                CurrentCell = scene.Current,
                RowDetails = details ? scene.MakeDetails : null,
                RowDetailsVisibility = visibility,
                OpenRowDetails = open,
                RowDetailsFrozen = frozen,
            };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene.Grid = DataGrid(
                        Signal.Create(scene.Rows),
                        s => s,
                        Signal.Create<IReadOnlyList<TableColumn<string, int>>>(list),
                        scene.Selection,
                        made
                    )
                    .Width(400)
                    .Height(300);
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(scene.Before, scene.Grid, scene.After);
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

        public void Select(string row)
        {
            Selection.ReplaceWith(row);
            _ = App.PumpAndSettle();
        }

        public Element Cell(string row, int column) => _cells[(row, column)];

        // Tab, or Shift+Tab, and the node that has the focus after it.
        public NodeHandle Tab(bool back = false)
        {
            Press(Key.Tab, back ? KeyModifiers.Shift : KeyModifiers.None);
            return App.Tree.MainWindow.Focus.Focused;
        }

        public bool IsMade(string row) => App.Tree.Nodes.IsAlive(_cells[(row, 0)].Node);

        public Rect BoxOf(NodeHandle node) => App.Frames.WindowBox(node);

        public bool HasDetails(string row) => Details.TryGetValue(row, out Element made) && App.Tree.Nodes.IsAlive(made.Node);

        // The rows r0 to r4 whose details are shown.
        public string[] RowsWithDetails() => [.. Rows.Take(5).Where(HasDetails)];

        // A row's node: the nearest node above its first cell that assistive technology reads as a row.
        public NodeHandle RowOf(string row)
        {
            for (NodeHandle at = _cells[(row, 0)].Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.Row })
                {
                    return at;
                }
            }
        }

        public Element RowElement(string row) => new(App.Tree, RowOf(row));

        private Element MakeCell(string row, int column)
        {
            Element cell;
            if (column == 0)
            {
                Element part = Box().Width(10).Height(10).Focusable();
                CellParts[row] = part;
                cell = Box(part).Width(100).Height(20);
            }
            else
            {
                cell = Box().Width(100).Height(20);
            }

            _cells[(row, column)] = cell;
            return cell;
        }

        private Element MakeDetails(TableRowLook<string> look)
        {
            string row = look.Item.Get();
            Element part = Box().Width(60).Height(10).Focusable();
            Element made = Column(part).Height(30);
            Details[row] = made;
            Parts[row] = part;
            Made[row] = Made.GetValueOrDefault(row) + 1;
            return made;
        }
    }
}
