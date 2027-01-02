using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// A data grid whose rows are in groups (row DG1e, design §13.1, "行のグループの形"; Issue #2361) over a headless window of 800 × 600.
// A row is "city/name", and its group is the city: Osaka/Sato, Tokyo/Abe, Osaka/Kato, Tokyo/Baba, Nagoya/Ito, so that Osaka's rows
// are apart in the items. The grid is 400 × 300 with two columns 100 wide, rows 20 high; every group is open unless a test closes it.
public sealed class DataGridGroupsTests
{
    /// <summary>
    /// The lines are each group's header, then its rows, the groups in the order their keys first come in the items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, every group open.
    ///
    /// Steps:
    /// - Read the names of the lines' nodes in their order.
    ///
    /// Expected:
    /// - Osaka, Osaka/Sato, Osaka/Kato, Tokyo, Tokyo/Abe, Tokyo/Baba, Nagoya, Nagoya/Ito.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Lines_AreHeadersThenTheirRows_InTheItemsOrderOfTheKeys()
    {
        await using Scene scene = await Scene.StartAsync();

        Assert.Equal(["Osaka", "Osaka/Sato", "Osaka/Kato", "Tokyo", "Tokyo/Abe", "Tokyo/Baba", "Nagoya", "Nagoya/Ito"], scene.LineNames());
    }

    /// <summary>
    /// A closed group shows its header only, and its selected rows leave the selection; opening it again does not select them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid with Osaka/Kato and Tokyo/Abe selected.
    ///
    /// Steps:
    /// - Close Osaka; read the lines and the selection. Open Osaka again; read the selection.
    ///
    /// Expected:
    /// - Osaka, Tokyo, Tokyo/Abe, Tokyo/Baba, Nagoya, Nagoya/Ito; Tokyo/Abe alone is selected, before and after Osaka opens again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosedGroup_ShowsItsHeader_AndItsRowsLeaveTheSelection()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);
        scene.Selection.ReplaceWith("Osaka/Kato");
        scene.Selection.Select("Tokyo/Abe");
        _ = scene.App.PumpAndSettle();

        scene.SetClosed("Osaka");
        string[] lines = scene.LineNames();
        string[] closed = scene.SelectedKeys();
        scene.SetClosed();

        Assert.Equal(["Osaka", "Tokyo", "Tokyo/Abe", "Tokyo/Baba", "Nagoya", "Nagoya/Ito"], lines);
        Assert.Equal(["Tokyo/Abe"], closed);
        Assert.Equal(["Tokyo/Abe"], scene.SelectedKeys());
    }

    /// <summary>
    /// Ctrl+A selects the rows that show, not the rows of a closed group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid; Tokyo is closed; Osaka/Sato has the focus.
    ///
    /// Steps:
    /// - Press Ctrl+A.
    ///
    /// Expected:
    /// - Osaka/Sato, Osaka/Kato, and Nagoya/Ito are selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SelectAll_SelectsTheRowsThatShow()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended);
        scene.SetClosed("Tokyo");
        scene.Click("Osaka/Sato");

        scene.Press(Key.A, KeyModifiers.Control);

        Assert.Equal(["Osaka/Sato", "Osaka/Kato", "Nagoya/Ito"], scene.SelectedKeys());
    }

    /// <summary>
    /// The arrows along the rows stop at a header on their way, as at a tree's node: up from a group's first row, and down from a
    /// group's last row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid; Tokyo/Abe, the first row of Tokyo, has the focus.
    ///
    /// Steps:
    /// - Press the up arrow; read the focused node's name. Click Tokyo/Baba, the last row of Tokyo; press the down arrow; read it.
    ///
    /// Expected:
    /// - Tokyo, then Nagoya.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_StopAtAHeaderOnTheirWay()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Click("Tokyo/Abe");

        scene.Press(Key.Up);
        string up = scene.FocusedName();
        scene.Click("Tokyo/Baba");
        scene.Press(Key.Down);

        Assert.Equal(("Tokyo", "Nagoya"), (up, scene.FocusedName()));
    }

    /// <summary>
    /// Ctrl+Home goes to the first line, a header, and Ctrl+End to the last line, a closed group's header.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid; Nagoya is closed; Tokyo/Abe has the focus.
    ///
    /// Steps:
    /// - Press Ctrl+Home; read the focused node's name. Click Tokyo/Abe; press Ctrl+End; read it.
    ///
    /// Expected:
    /// - Osaka, then Nagoya.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ControlHomeAndEnd_GoToTheFirstAndTheLastLine()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.SetClosed("Nagoya");
        scene.Click("Tokyo/Abe");

        scene.Press(Key.Home, KeyModifiers.Control);
        string home = scene.FocusedName();
        scene.Click("Tokyo/Abe");
        scene.Press(Key.End, KeyModifiers.Control);

        Assert.Equal(("Osaka", "Nagoya"), (home, scene.FocusedName()));
    }

    /// <summary>
    /// On a header, the left arrow closes its group, the right arrow opens it and then goes to its first row, Enter and Space toggle
    /// it, and * opens every group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, every group open; Tokyo's header has the focus.
    ///
    /// Steps:
    /// - Press the left arrow, the right arrow, and the right arrow again; Up; Enter; Space. Write AllCollapsed; focus Osaka's header;
    ///   type *.
    ///
    /// Expected:
    /// - Tokyo closes, opens, and Tokyo/Abe's row takes the focus; back on the header, Enter closes Tokyo and Space opens it; * writes
    ///   AllExpanded.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeaderKeys_OpenCloseToggle_AndExpandAll()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Click("Tokyo/Abe");
        scene.Press(Key.Up);

        scene.Press(Key.Left);
        bool closedByLeft = !scene.State.Peek().IsExpanded("Tokyo");
        scene.Press(Key.Right);
        bool openedByRight = scene.State.Peek().IsExpanded("Tokyo");
        scene.Press(Key.Right);
        string down = scene.FocusedName();
        scene.Press(Key.Up);
        scene.Press(Key.Enter);
        bool closedByEnter = !scene.State.Peek().IsExpanded("Tokyo");
        scene.Press(Key.Space);
        bool openedBySpace = scene.State.Peek().IsExpanded("Tokyo");
        scene.State.Set(DataGridGroupState<string>.AllCollapsed);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.Home, KeyModifiers.Control);
        scene.Star();

        Assert.Equal((true, true, "Tokyo/Abe, Tokyo/Abe", true, true), (closedByLeft, openedByRight, down, closedByEnter, openedBySpace));
        Assert.Same(DataGridGroupState<string>.AllExpanded, scene.State.Peek());
    }

    /// <summary>
    /// While a header is the current line, the grid has no current cell; the down arrow goes to the group's first row at the column
    /// the grid kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid; Tokyo/Abe has the focus, at the second column.
    ///
    /// Steps:
    /// - Press Up; read the current cell. Press Down; read it.
    ///
    /// Expected:
    /// - None on Tokyo's header; then Tokyo/Abe at the second column.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CurrentCell_IsNoneOnAHeader_AndComesBackAtItsColumn()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Click("Tokyo/Abe");
        scene.Press(Key.Right);

        scene.Press(Key.Up);
        DataGridCellKey<string, int>? onHeader = scene.Current.Get();
        scene.Press(Key.Down);

        Assert.Null(onHeader);
        Assert.Equal(new DataGridCellKey<string, int>("Tokyo/Abe", 1), scene.Current.Get());
    }

    /// <summary>
    /// When the group of the current row closes, its header becomes the current line and takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid; Tokyo/Baba has the focus.
    ///
    /// Steps:
    /// - Close Tokyo through the state; read the focused node's name and the current cell.
    ///
    /// Expected:
    /// - Tokyo, and no current cell.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClosingTheCurrentRowsGroup_MakesItsHeaderCurrent()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Click("Tokyo/Baba");

        scene.SetClosed("Tokyo");

        Assert.Equal("Tokyo", scene.FocusedName());
        Assert.Null(scene.Current.Get());
    }

    /// <summary>
    /// A toggle splices the rows it shows or hides, and leaves the selection, the current cell, the scroll position, and the lines
    /// as a grid that makes its lines again for the same toggle leaves them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two extended grids side by side, 200 high, over the same 60 rows in 6 groups, every group open. The first grid's toggles
    ///   write only the open groups; the second's also write the items again as a new list of the same rows, which makes its lines
    ///   again.
    ///
    /// Steps:
    /// - 80 steps from a fixed seed, each on both grids: toggle a group; select a row that shows, or add one to the selection; make a
    ///   row that shows the current cell; or scroll to a place. After each, read both grids' selections, current cells, scroll
    ///   offsets, and lines.
    ///
    /// Expected:
    /// - After each step, the two grids' selections, current cells, scroll offsets, and lines are the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Toggle_InPlace_LeavesWhatARebuildLeaves()
    {
        await using PairScene scene = await PairScene.StartAsync();
        var random = new Random(2361);
        var closed = new HashSet<string>();
        for (int step = 0; step < 80; step++)
        {
            switch (random.Next(4))
            {
                case 0:
                    string city = PairScene.Cities[random.Next(PairScene.Cities.Length)];
                    _ = closed.Add(city) || closed.Remove(city);
                    scene.SetClosed([.. closed]);
                    break;
                case 1:
                    string[] shown = [.. scene.Rows.Where(r => !closed.Contains(PairScene.CityOf(r)))];
                    if (shown.Length > 0)
                    {
                        string row = shown[random.Next(shown.Length)];
                        bool add = random.Next(2) == 0;
                        scene.Both(selection =>
                        {
                            if (add)
                            {
                                selection.Select(row);
                            }
                            else
                            {
                                selection.ReplaceWith(row);
                            }
                        });
                    }

                    break;
                case 2:
                    string[] open = [.. scene.Rows.Where(r => !closed.Contains(PairScene.CityOf(r)))];
                    if (open.Length > 0)
                    {
                        scene.SetCurrent(open[random.Next(open.Length)], random.Next(2));
                    }

                    break;
                default:
                    scene.ScrollTo(random.Next(0, 1200));
                    break;
            }

            Assert.Equal(scene.Selected(0), scene.Selected(1));
            Assert.Equal(scene.Current[0].Get(), scene.Current[1].Get());
            Assert.Equal(scene.Scroll(0), scene.Scroll(1));
            Assert.Equal(scene.LineKeys(0), scene.LineKeys(1));
        }
    }

    /// <summary>
    /// With no state of the app's, the grid keeps its own, every group open at first, which the headers' keys write; the text of a
    /// header is the groups' Text, which names it too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with groups whose State is none and whose Text adds "!" to the city.
    ///
    /// Steps:
    /// - Read the lines. Click Tokyo/Abe; press the up arrow to Tokyo's header, then the left arrow; read the lines.
    ///
    /// Expected:
    /// - Osaka!, Osaka/Sato, Osaka/Kato, Tokyo!, Tokyo/Abe, Tokyo/Baba, Nagoya!, Nagoya/Ito; then the same without Tokyo's rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OwnState_StartsOpen_AndTheHeadersTextIsTheGroups()
    {
        await using Scene scene = await Scene.StartAsync(groups: g => g with { State = null, Text = static city => city + "!" });
        string[] open = scene.LineNames();
        scene.Click("Tokyo/Abe");

        scene.Press(Key.Up);
        scene.Press(Key.Left);

        Assert.Equal(["Osaka!", "Osaka/Sato", "Osaka/Kato", "Tokyo!", "Tokyo/Abe", "Tokyo/Baba", "Nagoya!", "Nagoya/Ito"], open);
        Assert.Equal(["Osaka!", "Osaka/Sato", "Osaka/Kato", "Tokyo!", "Nagoya!", "Nagoya/Ito"], scene.LineNames());
    }

    /// <summary>
    /// The groups' Header makes a header's content from its look: the key, the text, the count of its rows, and whether it is open;
    /// the grid makes it again when the group opens or closes, or its count changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid with a Header that writes "text:count:expanded".
    ///
    /// Steps:
    /// - Read Tokyo's header's name. Close Tokyo; read it. Open it, and take Tokyo/Baba out of the rows; read it.
    ///
    /// Expected:
    /// - Tokyo:2:True, then Tokyo:2:False, then Tokyo:1:True.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Header_IsMadeFromTheLook_AndAgainWhenItChanges()
    {
        await using Scene scene = await Scene.StartAsync(groups: static g =>
            g with
            {
                Header = static look => Elements.Text($"{look.Text}:{look.Count}:{look.Expanded}"),
            }
        );
        string open = scene.HeaderName("Tokyo");
        scene.SetClosed("Tokyo");
        string closed = scene.HeaderName("Tokyo");

        scene.SetClosed();
        scene.Items.Set(["Osaka/Sato", "Tokyo/Abe", "Osaka/Kato", "Nagoya/Ito"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("Tokyo:2:True", "Tokyo:2:False", "Tokyo:1:True"), (open, closed, scene.HeaderName("Tokyo")));
    }

    /// <summary>
    /// The grid over a list signal of the rows puts them in the same groups as over a signal of a list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid over a list signal of the rows, every group open.
    ///
    /// Steps:
    /// - Read the lines. Close Osaka; read them.
    ///
    /// Expected:
    /// - Osaka, Osaka/Sato, Osaka/Kato, Tokyo, Tokyo/Abe, Tokyo/Baba, Nagoya, Nagoya/Ito; then the same without Osaka's rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignal_PutsTheRowsInTheSameGroups()
    {
        await using Scene scene = await Scene.StartAsync(listSignal: true);
        string[] open = scene.LineNames();

        scene.SetClosed("Osaka");

        Assert.Equal(["Osaka", "Osaka/Sato", "Osaka/Kato", "Tokyo", "Tokyo/Abe", "Tokyo/Baba", "Nagoya", "Nagoya/Ito"], open);
        Assert.Equal(["Osaka", "Tokyo", "Tokyo/Abe", "Tokyo/Baba", "Nagoya", "Nagoya/Ito"], scene.LineNames());
    }

    /// <summary>
    /// The groups cannot be none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a grid with no groups, in each form.
    ///
    /// Expected:
    /// - Both throw ArgumentNullException for groups.
    /// </remarks>
    [UiFact]
    public void Groups_CannotBeNone()
    {
        var columns = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>([]);
        var selection = new SelectionModel<string>(SelectionMode.Single);

        ArgumentNullException signal = Assert.Throws<ArgumentNullException>(() =>
            DataGrid(Signal.Create<IReadOnlyList<string>>([]), static s => s, columns, selection, (DataGridGroups<string, string>)null!)
        );
        ArgumentNullException list = Assert.Throws<ArgumentNullException>(() =>
            DataGrid(Signal.CreateList<string, string>([], static s => s), columns, selection, (DataGridGroups<string, string>)null!)
        );

        Assert.Equal(("groups", "groups"), (signal.ParamName, list.ParamName));
    }

    /// <summary>
    /// A group's header stays at the start of the rows while its rows scroll under it; with StickyHeaders off, it scrolls away with
    /// them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two grids of 30 rows of Osaka and 30 of Tokyo: one with the default groups, one with StickyHeaders off.
    ///
    /// Steps:
    /// - Scroll each grid's rows to 100; read Osaka's header's top against the rows' viewport's top.
    ///
    /// Expected:
    /// - 0 in the first; −100 in the second.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Header_StaysAtTheStart_UnlessStickyHeadersIsOff()
    {
        string[] rows = [.. Enumerable.Range(0, 30).Select(static i => $"Osaka/{i}"), .. Enumerable.Range(0, 30).Select(static i => $"Tokyo/{i}")];
        float stuck;
        await using (Scene scene = await Scene.StartAsync(rows: rows))
        {
            stuck = scene.HeaderTopAfterScroll("Osaka", "Osaka/0", 100);
        }

        await using Scene plain = await Scene.StartAsync(groups: static g => g with { StickyHeaders = false }, rows: rows);

        Assert.Equal((0f, -100f), (stuck, plain.HeaderTopAfterScroll("Osaka", "Osaka/0", 100)));
    }

    /// <summary>
    /// Ctrl+C on a header with no row selected copies nothing: a header has no current cell. On a row it copies the current cell.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, whose first column copies the row's text; the clipboard is empty.
    ///
    /// Steps:
    /// - Click Tokyo/Abe; press the up arrow to Tokyo's header; clear the selection; press Ctrl+C; read the clipboard. Press the down
    ///   arrow; clear the selection; press Ctrl+C; read it.
    ///
    /// Expected:
    /// - Nothing, then Tokyo/Abe.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CopyOnAHeader_WithNoRowSelected_CopiesNothing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Click("Tokyo/Abe");
        scene.Press(Key.Up);
        scene.Selection.Clear();
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.C, KeyModifiers.Control);
        string? onHeader = scene.App.Clipboard.Text;
        scene.Press(Key.Down);
        scene.Selection.Clear();
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.C, KeyModifiers.Control);

        Assert.Equal((null, "Tokyo/Abe"), (onHeader, scene.App.Clipboard.Text));
    }

    private sealed class PairScene : IAsyncDisposable
    {
        private readonly Signal<IReadOnlyList<string>>[] _items = new Signal<IReadOnlyList<string>>[2];
        private readonly Signal<DataGridGroupState<string>>[] _open = new Signal<DataGridGroupState<string>>[2];
        private readonly SelectionModel<string>[] _selections = [new(SelectionMode.Extended), new(SelectionMode.Extended)];
        private readonly Element[] _grids = new Element[2];

        private PairScene()
        {
            for (int i = 0; i < 2; i++)
            {
                _items[i] = Signal.Create<IReadOnlyList<string>>([.. Rows]);
                _open[i] = Signal.Create(DataGridGroupState<string>.AllExpanded);
            }
        }

        public static string[] Cities { get; } = ["Osaka", "Tokyo", "Nagoya", "Sapporo", "Fukuoka", "Kobe"];

        // Sixty rows whose cities come mixed, so that each group gathers rows from all over the list.
        public IReadOnlyList<string> Rows { get; } = [.. Enumerable.Range(0, 60).Select(i => $"{Cities[(i * 7) % 6]}/{i:D2}")];

        public Signal<DataGridCellKey<string, int>?>[] Current { get; } =
        [Signal.Create<DataGridCellKey<string, int>?>(null), Signal.Create<DataGridCellKey<string, int>?>(null)];

        public HeadlessApp App { get; private set; } = null!;

        public static string CityOf(string row) => row[..row.IndexOf('/', StringComparison.Ordinal)];

        public static async Task<PairScene> StartAsync()
        {
            var scene = new PairScene();
            scene.App = await HeadlessApp.StartAsync(() => Row(scene.MakeGrid(0), scene.MakeGrid(1)));
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // The first grid writes the open groups alone; the second writes the items again too, which makes its lines again.
        public void SetClosed(string[] closed)
        {
            var set = new HashSet<string>(closed);
            _open[0].Set(new DataGridGroupState<string>(true, set));
            ReactiveRuntime.Batch(() =>
            {
                _open[1].Set(new DataGridGroupState<string>(true, set));
                _items[1].Set([.. Rows]);
            });
            _ = App.PumpAndSettle();
        }

        public void Both(Action<SelectionModel<string>> change)
        {
            change(_selections[0]);
            change(_selections[1]);
            _ = App.PumpAndSettle();
        }

        public void SetCurrent(string row, int column)
        {
            Current[0].Set(new DataGridCellKey<string, int>(row, column));
            Current[1].Set(new DataGridCellKey<string, int>(row, column));
            _ = App.PumpAndSettle();
        }

        public void ScrollTo(float y)
        {
            _ = ScrollOf(0).SetOffset(new System.Numerics.Vector2(0, y));
            _ = ScrollOf(1).SetOffset(new System.Numerics.Vector2(0, y));
            _ = App.PumpAndSettle();
        }

        public string[] Selected(int grid) => [.. _selections[grid].SelectedKeys(Rows, s => s)];

        public float Scroll(int grid) => ScrollOf(grid).Offset.Get().Y;

        // The keys of the lines the grid has made, top to bottom: each header's city, and each row's name.
        public string[] LineKeys(int grid)
        {
            var names = new SortedDictionary<float, string>();
            Walk(App.AccessibilityTree().Find(_grids[grid].Node)!, names);
            return [.. names.Values];
        }

        private static void Walk(AccessibilityNode node, SortedDictionary<float, string> names)
        {
            if (node.Role == SemanticsRole.Row)
            {
                names[node.Bounds.Y] = (node.Name ?? string.Empty).Split([',', ' '])[0];
                return;
            }

            if (node.Name is { } name && Cities.Contains(name))
            {
                names[node.Bounds.Y] = name;
            }

            foreach (AccessibilityNode child in node.Children)
            {
                Walk(child, names);
            }
        }

        private ScrollState ScrollOf(int grid) => FindScroll(_grids[grid].Node) ?? throw new InvalidOperationException("No rows scroll.");

        private ScrollState? FindScroll(NodeHandle node)
        {
            if (App.Tree.ScrollStateOf(node) is { } state)
            {
                return state;
            }

            for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (FindScroll(child) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        private Element MakeGrid(int grid)
        {
            var columns = new TableColumn<string, int>[2];
            for (int i = 0; i < columns.Length; i++)
            {
                columns[i] = new TableColumn<string, int>(
                    i,
                    () => Box().Height(20),
                    item => Box(Elements.Text(() => item.Get())).Height(20),
                    Signal.Create(ColumnWidth.Fixed(100))
                );
            }

            _grids[grid] = DataGrid(
                    _items[grid],
                    s => s,
                    Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                    _selections[grid],
                    new DataGridGroups<string, string>(CityOf) { State = _open[grid] },
                    new DataGridOptions<string, string, int> { CurrentCell = Current[grid] }
                )
                .Width(300)
                .Height(200);
            return _grids[grid];
        }
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _cells = [];
        private readonly Signal<DataGridGroupState<string>> _open = Signal.Create(DataGridGroupState<string>.AllExpanded);

        private Scene(SelectionModel<string> selection, IReadOnlyList<string>? rows)
        {
            Selection = selection;
            Rows = rows ?? ["Osaka/Sato", "Tokyo/Abe", "Osaka/Kato", "Tokyo/Baba", "Nagoya/Ito"];
        }

        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; }

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public IReadOnlyList<string> Rows { get; }

        public Signal<IReadOnlyList<string>> Items { get; private set; } = null!;

        // The grid over the rows, with the groups the function makes from the test's (the city, and the scene's state); over a list
        // signal of the rows when listSignal is set.
        public static async Task<Scene> StartAsync(
            SelectionMode mode = SelectionMode.Single,
            Func<DataGridGroups<string, string>, DataGridGroups<string, string>>? groups = null,
            bool listSignal = false,
            IReadOnlyList<string>? rows = null
        )
        {
            var scene = new Scene(new SelectionModel<string>(mode), rows);
            var columns = new TableColumn<string, int>[2];
            for (int i = 0; i < columns.Length; i++)
            {
                int column = i;
                columns[i] = new TableColumn<string, int>(
                    column,
                    () => Box().Height(20),
                    item => scene.MakeCell(item.Get(), column),
                    Signal.Create(ColumnWidth.Fixed(100))
                )
                {
                    CopyText = column == 0 ? static s => s : null,
                };
            }

            scene.Items = Signal.Create(scene.Rows);
            var made = new DataGridGroups<string, string>(static s => s[..s.IndexOf('/', StringComparison.Ordinal)]) { State = scene._open };
            DataGridGroups<string, string> given = groups is null ? made : groups(made);
            var shown = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns);
            var options = new DataGridOptions<string, string, int> { CurrentCell = scene.Current };
            scene.App = await HeadlessApp.StartAsync(() =>
                (
                    listSignal
                        ? DataGrid(Signal.CreateList<string, string>([.. scene.Rows], static s => s), shown, scene.Selection, given, options)
                        : DataGrid(scene.Items, s => s, shown, scene.Selection, given, options)
                )
                    .Width(400)
                    .Height(300)
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public Signal<DataGridGroupState<string>> State => _open;

        public void SetClosed(params string[] cities)
        {
            _open.Set(new DataGridGroupState<string>(true, new HashSet<string>(cities)));
            _ = App.PumpAndSettle();
        }

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void Click(string row)
        {
            App.Pointer.Click(_cells[row]);
            _ = App.PumpAndSettle();
        }

        public string[] SelectedKeys() => [.. Selection.SelectedKeys(Rows, s => s)];

        // Types * as Windows sends it: the key with its character, and its text only when no handler stopped the key (design §4.9).
        public void Star()
        {
            if (
                !App.Input.Handle(
                    new KeyInput(KeyEventKind.Down, Key.Multiply, PhysicalKey.None, new System.Text.Rune('*'), default, false, TimeSpan.Zero)
                )
            )
            {
                _ = App.Input.Handle(new TextInput("*", App.Time.Elapsed));
            }

            _ = App.Input.Handle(new KeyInput(KeyEventKind.Up, Key.Multiply, PhysicalKey.None, default, default, false, TimeSpan.Zero));
            _ = App.PumpAndSettle();
        }

        // The name of a group's header, found by the start of its name.
        public string HeaderName(string city) => Find(App.AccessibilityTree().Root!, city)?.Name ?? string.Empty;

        // Scrolls the grid's rows to the offset and reads the top of the group's header against the rows' viewport's top.
        public float HeaderTopAfterScroll(string city, string row, float offset)
        {
            NodeHandle rows = App.Tree.Nodes.GetRef(_cells[row].Node).Parent;
            while (App.Tree.ScrollStateOf(rows) is null)
            {
                rows = App.Tree.Nodes.GetRef(rows).Parent;
            }

            App.Tree.ScrollStateOf(rows)!.ScrollTo(new System.Numerics.Vector2(0, offset));
            _ = App.PumpAndSettle();
            AccessibilityNode header = Find(App.AccessibilityTree().Root!, city)!;
            return App.Frames.WindowBox(header.Node).Y - App.Frames.WindowBox(rows).Y;
        }

        private static AccessibilityNode? Find(AccessibilityNode node, string city)
        {
            if (node.Role != SemanticsRole.Row && node.Name is { } name && (name == city || name.StartsWith(city + ":", StringComparison.Ordinal)))
            {
                return node;
            }

            foreach (AccessibilityNode child in node.Children)
            {
                if (Find(child, city) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        public string FocusedName() => App.AccessibilityTree().Find(App.Tree.MainWindow.Focus.Focused)?.Name ?? string.Empty;

        // The names of the lines, top to bottom: each header's (a city), and each row's first cell's text.
        public string[] LineNames()
        {
            var names = new SortedDictionary<float, string>();
            Walk(App.AccessibilityTree().Root!, names);
            return [.. names.Values];
        }

        private static void Walk(AccessibilityNode node, SortedDictionary<float, string> names)
        {
            if (node.Role == SemanticsRole.Row)
            {
                names[node.Bounds.Y] = (node.Name ?? string.Empty).Split([',', ' '])[0];
                return;
            }

            if (node.Name is "Osaka" or "Tokyo" or "Nagoya" or "Osaka!" or "Tokyo!" or "Nagoya!")
            {
                names[node.Bounds.Y] = node.Name;
            }

            foreach (AccessibilityNode child in node.Children)
            {
                Walk(child, names);
            }
        }

        private Element MakeCell(string row, int column)
        {
            Element cell = Box(Elements.Text(row)).Height(20);
            if (column == 0)
            {
                _cells[row] = cell;
            }

            return cell;
        }
    }
}
