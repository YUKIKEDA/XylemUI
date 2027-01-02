using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The looks of a table's and a tree table's rows, cells, header cells, and header (design §13.1, "Table", "The table's looks") over
// a headless window of 800 × 600. The cells hold text, which the row's name joins, so the tests are here and not in
// XylemUI.Primitives.Tests, which CI runs on Linux and macOS without HarfBuzz (testing rule). The table is 400 × 300; its rows are "r0" to "r99", 20 high, and its columns 0 to 9 are 100 wide,
// with headers 20 high. Each look wraps what it receives in a box of its own, which the test keeps by the row's or the column's key.
public sealed class TableLooksTests
{
    /// <summary>
    /// The element a row's look returns is the row: it holds the row's cells and takes the focus, the pseudo-state Selected, and the
    /// role Row; the look sees whether the row is selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single table with the four looks.
    ///
    /// Steps:
    /// - Read r0's look's node: whether it is the parent of r0's cells, its role, and its pseudo-state. Select r0; settle; read the
    ///   pseudo-state, the role's selected state, and what the look saw. Focus r0's look; read the focus, the node's name, and how
    ///   many times the row's look ran.
    ///
    /// Expected:
    /// - The parent of the cells; Row; not selected. Selected, Selected, true. The look's node focused, named by the made cells'
    ///   names in the columns' order ("r0.0, r0.1, r0.2", ...), and the look ran once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Row_TheLooksElementIsTheRow_AndSeesTheSelection()
    {
        await using Scene scene = await Scene.StartAsync();
        Element row = scene.Rows["r0"];

        bool holds = scene.Parent(scene.CellsOf["r0"]) == row.Node;
        SemanticsRole role = scene.App.AccessibilityTree().Find(row.Node)!.Role;
        bool before = scene.IsSelectedPseudo(row.Node);
        scene.Selection.Select("r0");
        _ = scene.App.PumpAndSettle();
        bool after = scene.IsSelectedPseudo(row.Node);
        AccessibilityStates states = scene.App.AccessibilityTree().Find(row.Node)!.States;
        _ = scene.App.Focus(row);
        _ = scene.App.PumpAndSettle();
        string? name = scene.App.AccessibilityTree().Find(row.Node)!.Name;

        Assert.True(holds);
        Assert.StartsWith("r0.0, r0.1, r0.2", name, StringComparison.Ordinal);
        Assert.Equal(1, scene.RowCalls["r0"]);
        Assert.Equal(SemanticsRole.Row, role);
        Assert.False(before);
        Assert.True(after);
        Assert.Equal(AccessibilityStates.Selected, states & AccessibilityStates.Selected);
        Assert.True(scene.SeenSelected["r0"].Get());
        Assert.Equal(row.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The element a cell's look returns holds the column's content and is the cell, with the column's index; the look sees no lead in
    /// a table, and whether its column is the last, which follows the columns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the four looks, scrolled to the end across (columns 5 to 9 made in r0).
    ///
    /// Steps:
    /// - Read r0's cells of columns 8 and 9: the parent of their content, the role and the column index of the look's node, whether
    ///   it saw a lead, and IsLast. Remove column 9 from the columns; settle; read column 8's IsLast.
    ///
    /// Expected:
    /// - Each content's parent is its look's node, a Cell of the column indices 8 and 9; no lead; IsLast false for 8 and true for 9. Then true
    ///   for 8.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cell_TheLooksElementIsTheCell_AndSeesTheLastColumn()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Scroll.ScrollTo(new Vector2(600, 0));
        _ = scene.App.PumpAndSettle();
        AccessibilityTree tree = scene.App.AccessibilityTree();
        Element eight = scene.Cells[("r0", 8)];
        Element nine = scene.Cells[("r0", 9)];

        (NodeHandle, SemanticsRole, int) Read(Element look, int column) =>
            (scene.Parent(scene.Contents[("r0", column)]), tree.Find(look.Node)!.Role, tree.Find(look.Node)!.ColumnIndex);

        var readEight = Read(eight, 8);
        var readNine = Read(nine, 9);
        bool lastBefore = scene.CellLooks[("r0", 8)].IsLast.Get();
        bool nineLast = scene.CellLooks[("r0", 9)].IsLast.Get();
        scene.Columns.Set([.. scene.Columns.Get().Take(9)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((eight.Node, SemanticsRole.Cell, 8), readEight);
        Assert.Equal((nine.Node, SemanticsRole.Cell, 9), readNine);
        Assert.Null(scene.CellLooks[("r0", 8)].Lead);
        Assert.False(lastBefore);
        Assert.True(nineLast);
        Assert.True(scene.CellLooks[("r0", 8)].IsLast.Get());
    }

    /// <summary>
    /// The element a header's look returns holds the content and the grip and is the column header, which takes the focus and the
    /// column's menu; the grip is pressed while a press on it lasts; the header row's look holds the box of the headers.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the four looks.
    ///
    /// Steps:
    /// - Read column 0's header look: the parent of the content and of the grip, its role and index, IsLast. Read whether the header
    ///   row's look holds the box of the headers. Focus the header; read the focus. Shift+F10; Esc; read the columns whose menu
    ///   opened. Press column 0's grip at (97, 10); read its pressed state; release; read it.
    ///
    /// Expected:
    /// - Both parents the look's node, a ColumnHeader of index 0, not last. The header row's look the box's parent. The look's node
    ///   focused. Column 0's menu opened once. Pressed, then not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeaderCell_TheLooksElementIsTheHeader_AndTheGripIsPressed()
    {
        await using Scene scene = await Scene.StartAsync();
        Element header = scene.Headers[0];
        TableHeaderLook look = scene.HeaderLooks[0];
        AccessibilityNode node = scene.App.AccessibilityTree().Find(header.Node)!;

        bool holds = scene.Parent(look.Content.Node) == header.Node && scene.Parent(look.Grip.Node) == header.Node;
        bool rowHolds = scene.Parent(scene.HeaderBox.Node) == scene.HeaderRowLook.Node;
        _ = scene.App.Focus(header);
        _ = scene.App.PumpAndSettle();
        NodeHandle focused = scene.App.Tree.MainWindow.Focus.Focused;
        _ = scene.App.Keyboard.Press(Key.F10, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(97, 10);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        bool pressed = scene.IsPressed(look.Grip.Node);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.True(holds);
        Assert.Equal((SemanticsRole.ColumnHeader, 0), (node.Role, node.ColumnIndex));
        Assert.False(look.IsLast.Get());
        Assert.True(rowHolds);
        Assert.Equal(header.Node, focused);
        Assert.Equal([0], scene.Menus);
        Assert.True(pressed);
        Assert.False(scene.IsPressed(look.Grip.Node));
    }

    /// <summary>
    /// In a tree table, the row's look is the row, which opens and closes the node by the keys and has its expandable and expanded
    /// states, and the expander column's cell look sees the expander's part as its lead, apart from the content; the other cells see
    /// none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table of roots a (with child a1) and b, two columns 100 wide, the four looks, and an expander of a 20 × 20 box.
    ///
    /// Steps:
    /// - Read a's cell look of column 0 and of column 1, and whether a's row look holds its cells. Focus a's row look; read its
    ///   state; Right; settle; read its state, the open nodes, and a1's row; Left; settle; read the open nodes.
    ///
    /// Expected:
    /// - Column 0's lead is the expander's part, column 1's none; the row look holds the cells. Expandable, then also expanded, a
    ///   open, and a1's row made by its look; then a closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TreeTable_RowLookIsTheRow_AndTheExpanderIsTheLead()
    {
        var expanders = new Dictionary<string, Element>();
        var rows = new Dictionary<string, Element>();
        var cells = new Dictionary<(string, int), TableCellLook>();
        var contentOf = new Dictionary<NodeHandle, (string, int)>();
        var cellsOf = new Dictionary<string, NodeHandle>();
        Signal<IReadOnlySet<string>> expanded = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        var selection = new SelectionModel<string>(SelectionMode.Single);
        IReadOnlySignal<IReadOnlyList<string>> none = Signal.Create<IReadOnlyList<string>>([]);
        IReadOnlySignal<IReadOnlyList<string>> a1 = Signal.Create<IReadOnlyList<string>>(["a1"]);
        Signal<IReadOnlyList<TableColumn<string, int>>> columns = Signal.Create<IReadOnlyList<TableColumn<string, int>>>([
            .. Enumerable
                .Range(0, 2)
                .Select(i => new TableColumn<string, int>(
                    i,
                    () => Box(),
                    item =>
                    {
                        Element content = Box().Height(20);
                        contentOf[content.Node] = (item.Get(), i);
                        return content;
                    },
                    Signal.Create(ColumnWidth.Fixed(100))
                )),
        ]);
        var options = new TableOptions<string, string, int>
        {
            Expander = look =>
            {
                Element part = Box().Width(20).Height(20).TreeDisclosure();
                expanders[look.Item.Get()] = part;
                return part;
            },
            Row = look =>
            {
                Element row = Box(look.Cells);
                rows[look.Item.Get()] = row;
                cellsOf[look.Item.Get()] = look.Cells.Node;
                return row;
            },
            Cell = look =>
            {
                Element cell = look.Lead is { } lead ? Row(lead, look.Content) : Box(look.Content);
                cells[contentOf[look.Content.Node]] = look;
                return cell;
            },
        };
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            TreeTable(
                    Signal.Create<IReadOnlyList<string>>(["a", "b"]),
                    s => s,
                    s => s == "a" ? a1 : none,
                    s => s == "a",
                    expanded,
                    columns,
                    selection,
                    s => s,
                    options
                )
                .Width(400)
                .Height(300)
        );
        _ = app.PumpAndSettle();

        TableCellLook first = cells[("a", 0)];
        TableCellLook second = cells[("a", 1)];
        bool holds = app.Tree.Nodes.GetRef(cellsOf["a"]).Parent == rows["a"].Node;
        _ = app.Focus(rows["a"]);
        _ = app.PumpAndSettle();
        AccessibilityStates closed = app.AccessibilityTree().Find(rows["a"].Node)!.States;
        _ = app.Keyboard.Press(Key.Right);
        _ = app.PumpAndSettle();
        AccessibilityStates open = app.AccessibilityTree().Find(rows["a"].Node)!.States;
        bool a1Made = rows.ContainsKey("a1") && app.Tree.Nodes.IsAlive(rows["a1"].Node);
        bool opened = expanded.Get().Contains("a");
        _ = app.Keyboard.Press(Key.Left);
        _ = app.PumpAndSettle();

        Assert.Equal(expanders["a"].Node, first.Lead?.Node);
        Assert.Null(second.Lead);
        Assert.True(holds);
        const AccessibilityStates openable = AccessibilityStates.Expandable | AccessibilityStates.Expanded;
        Assert.Equal((AccessibilityStates.Expandable, openable), (closed & openable, open & openable));
        Assert.True(opened);
        Assert.True(a1Made);
        Assert.DoesNotContain("a", expanded.Get());
    }

    /// <summary>
    /// A row's look reads the row's index as a signal: an item inserted before the rows made moves each made row's index by one, so
    /// that the parity flips, by a new list of the items and by a splice; the same items again notify no row; items removed before a
    /// made row move its index back; no row is being made outside a look, so that nothing asks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the four looks, whose row look reads its index and counts the runs of an effect on it; once with a signal
    ///   of the items, once with a list signal.
    ///
    /// Steps:
    /// - Read r0's and r5's indices and runs. Insert "new" at 0 (a new list, or a splice); settle; read them again. Set the same items
    ///   again (a new list of the same keys, in the case of the signal); settle; read the runs. Remove the first two items ("new"
    ///   and r0); settle; read r5's index and runs. Ask for an index outside a look.
    ///
    /// Expected:
    /// - 0 and 5, one run each. 1 and 6, two runs each. Still two runs. r5 at 4, with three runs. No index outside a look.
    /// </remarks>
    /// <param name="spliced">Whether the items are a list signal, which a splice changes.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RowIndex_InsertBefore_MovesTheMadeRows_AndTheSameItemsNotifyNone(bool spliced)
    {
        await using Scene scene = await Scene.StartAsync(spliced);
        (int, int, int, int) Read() => (scene.IndexOf["r0"].Get(), scene.IndexRuns["r0"], scene.IndexOf["r5"].Get(), scene.IndexRuns["r5"]);

        var before = Read();
        if (spliced)
        {
            scene.Spliced!.Splice(0, 0, ["new"]);
        }
        else
        {
            scene.Items.Set([.. scene.Items.Get().Prepend("new")]);
        }

        _ = scene.App.PumpAndSettle();
        var after = Read();
        if (!spliced)
        {
            scene.Items.Set([.. scene.Items.Get()]);
            _ = scene.App.PumpAndSettle();
        }

        (int, int) runs = (scene.IndexRuns["r0"], scene.IndexRuns["r5"]);
        if (spliced)
        {
            scene.Spliced!.Splice(0, 2, []);
        }
        else
        {
            scene.Items.Set([.. scene.Items.Get().Skip(2)]);
        }

        _ = scene.App.PumpAndSettle();
        int r5 = scene.IndexOf["r5"].Get();

        Assert.Equal((0, 1, 5, 1), before);
        Assert.Equal((1, 2, 6, 2), after);
        Assert.Equal((2, 2), runs);
        Assert.Equal((4, 3), (r5, scene.IndexRuns["r5"]));
        Assert.Null(VirtualRowIndex.Ask());
    }

    /// <summary>
    /// Only a row whose look asks for its index holds a signal of it: a table whose row look does not ask makes none, and one that
    /// asks makes one for each made row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the four looks; once with a row look that does not call <c>RowIndex</c>, once with one that does.
    ///
    /// Steps:
    /// - Settle; read the number of made rows and of those with a signal of the index, from the table's virtualized list.
    ///
    /// Expected:
    /// - Made rows in both; none with a signal when the look does not ask, all of them when it does.
    /// </remarks>
    /// <param name="ask">Whether the row look calls <c>RowIndex</c>.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RowIndex_OnlyARowThatAsks_HoldsASignal(bool ask)
    {
        await using Scene scene = await Scene.StartAsync(ask: ask);
        (int made, int withIndex) = scene.IndexSignals;

        Assert.True(made > 0);
        Assert.Equal(ask ? made : 0, withIndex);
    }

    /// <summary>
    /// With the four looks, a scroll down and across whose rows and columns stay the same allocates nothing: a look runs only when the
    /// table makes a row, a cell, or a header (design §13.1, "Table", "The table's looks").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the four looks, scrolled to (40, 40); warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: scroll 4 px down or up by the iteration's
    ///   number, and settle; at 40 the end of r15 meets the box's bottom and at 44 no row's does, so each step tells two rows or
    ///   one. The same across.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_ScrollDownAndAcross_WithTheLooks_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync();
        ScrollState scroll = scene.Scroll;
        scroll.ScrollTo(new Vector2(40, 40));
        _ = scene.App.PumpAndSettle();
        void Down(int i)
        {
            scroll.ScrollTo(new Vector2(40, i % 2 == 0 ? 44 : 40));
            _ = scene.App.PumpAndSettle();
        }

        void Across(int i)
        {
            scroll.ScrollTo(new Vector2(i % 2 == 0 ? 44 : 40, 40));
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 20; i++)
        {
            Down(i);
            Across(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Down);
        _ = PerformanceAssert.DoesNotAllocate(1_000, Across);
    }

    /// <summary>
    /// A row's MeetsBottom is true for the one row whose end meets the bottom of the rows' box, and a cell's and a header's MeetsEnd
    /// while the last column's end meets the box's end across, as WinUI's table reads them from the bounds after the layout
    /// (TableView.cpp lines 1742 to 1803 and 1847 to 2010; Issue #1751). They follow the scroll position, the columns' widths, and
    /// the number of rows, are false while the box keeps room for its scroll bars, and a change tells only the rows it changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the four looks; its box is 280 high under the header of 20, and 400 wide; the scroll bars hide.
    ///
    /// Steps:
    /// - Settle; read r13's and r12's MeetsBottom and r0 0's MeetsEnd. Scroll to (600, 10); read r13's, MeetsEnd, and how many
    ///   times r5's effect has run. Scroll to the largest position; read r99's. Scroll to (0, 0); set the columns' widths to 30,
    ///   then column 9's to 130; read MeetsEnd after each. Keep only r0 to r4; read r4's. Keep the 100 rows again; let the OS show
    ///   the scroll bars; read r13's and MeetsEnd.
    ///
    /// Expected:
    /// - true, false, false. false, true, r5's once (r13 left, and r5 was not told). true. false, true. false. false, false.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EdgeSignals_FollowTheScrollTheWidthsAndTheRows()
    {
        await using Scene scene = await Scene.StartAsync();
        ScrollState scroll = scene.Scroll;
        IReadOnlySignal<bool> end = scene.CellLooks[("r0", 0)].MeetsEnd;
        (bool r13, bool r12, bool endAtStart) = (scene.Bottom["r13"].Get(), scene.Bottom["r12"].Get(), end.Get());
        scroll.ScrollTo(new Vector2(600, 10));
        _ = scene.App.PumpAndSettle();
        (bool between, bool endScrolled) = (scene.Bottom["r13"].Get(), end.Get());
        int r5Runs = scene.BottomRuns["r5"];
        scroll.ScrollTo(scroll.MaxOffset.Get());
        _ = scene.App.PumpAndSettle();
        bool last = scene.Bottom["r99"].Get();
        scroll.ScrollTo(Vector2.Zero);
        _ = scene.App.PumpAndSettle();
        foreach (TableColumn<string, int> column in scene.Columns.Peek())
        {
            column.Width.Set(ColumnWidth.Fixed(30));
        }

        _ = scene.App.PumpAndSettle();
        bool narrow = end.Get();
        scene.Columns.Peek()[9].Width.Set(ColumnWidth.Fixed(130));
        _ = scene.App.PumpAndSettle();
        bool fills = end.Get();
        IReadOnlyList<string> all = scene.Items.Peek();
        scene.Items.Set([.. all.Take(5)]);
        _ = scene.App.PumpAndSettle();
        bool few = scene.Bottom["r4"].Get();
        scene.Items.Set(all);
        _ = scene.App.PumpAndSettle();
        scene.App.SetAutoHideScrollBars(false);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false, false), (r13, r12, endAtStart));
        Assert.Equal((false, true), (between, endScrolled));
        Assert.True(last);
        Assert.Equal((false, true), (narrow, fills));
        Assert.False(few);
        Assert.Equal((false, false), (scene.Bottom["r13"].Get(), scene.CellLooks[("r0", 9)].MeetsEnd.Get()));
        Assert.Equal(1, r5Runs);
    }

    /// <summary>
    /// A reorder that keeps the number of rows and their heights moves MeetsBottom to the row that now ends at the box's bottom: the
    /// row at the bottom is found again when the items change, not only when the scroll, the viewport, or the visible range does
    /// (Issue #1751, the review of PR #1794 at 326f4c96).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with the four looks; its box is 280 high under the header of 20, so that r13's end meets its bottom.
    ///
    /// Steps:
    /// - Settle; swap r12 and r13 in the items; settle; read r12's and r13's MeetsBottom. Swap them back; settle; read them again.
    ///
    /// Expected:
    /// - r12 true and r13 false after the swap; r12 false and r13 true after the swap back.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MeetsBottom_FollowsAReorderOfTheSameRows()
    {
        await using Scene scene = await Scene.StartAsync();
        IReadOnlyList<string> all = scene.Items.Peek();
        string[] swapped = [.. all];
        (swapped[12], swapped[13]) = (swapped[13], swapped[12]);
        scene.Items.Set(swapped);
        _ = scene.App.PumpAndSettle();
        (bool r12, bool r13) = (scene.Bottom["r12"].Get(), scene.Bottom["r13"].Get());
        scene.Items.Set(all);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, false), (r12, r13));
        Assert.Equal((false, true), (scene.Bottom["r12"].Get(), scene.Bottom["r13"].Get()));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<NodeHandle, int> _headerColumn = [];

        private Scene() { }

        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; } = new(SelectionMode.Single);

        public Signal<IReadOnlyList<TableColumn<string, int>>> Columns { get; private set; } = null!;

        // The looks' elements and what the looks saw, by the row's key or the column's.
        public Dictionary<string, Element> Rows { get; } = [];

        public Dictionary<string, NodeHandle> CellsOf { get; } = [];

        public Dictionary<string, IReadOnlySignal<bool>> SeenSelected { get; } = [];

        public Dictionary<(string Row, int Column), Element> Cells { get; } = [];

        public Dictionary<(string Row, int Column), TableCellLook> CellLooks { get; } = [];

        public Dictionary<(string Row, int Column), NodeHandle> Contents { get; } = [];

        public Dictionary<int, Element> Headers { get; } = [];

        public Dictionary<string, IReadOnlySignal<int>> IndexOf { get; } = [];

        public Dictionary<string, int> IndexRuns { get; } = [];

        public Dictionary<string, int> RowCalls { get; } = [];

        // The made rows' TableRowLook.MeetsBottom, and how many times an effect that reads it ran.
        public Dictionary<string, IReadOnlySignal<bool>> Bottom { get; } = [];

        public Dictionary<string, int> BottomRuns { get; } = [];

        public List<int> Menus { get; } = [];

        // The made rows of the table's virtualized list, and how many of them hold a signal of their index.
        public (int Made, int WithIndex) IndexSignals =>
            ((VirtualBlock<string, string>)App.Tree.VirtualHostOf(Parent(Rows["r0"].Node))!).IndexSignals;

        public Signal<IReadOnlyList<string>> Items { get; private set; } = null!;

        public ListSignal<string, string>? Spliced { get; private set; }

        public Dictionary<int, TableHeaderLook> HeaderLooks { get; } = [];

        public Element HeaderRowLook { get; private set; }

        public Element HeaderBox { get; private set; }

        public ScrollState Scroll => App.Tree.ScrollStateOf(App.Tree.Nodes.GetRef(Rows["r0"].Node).Parent)!;

        public static async Task<Scene> StartAsync(bool spliced = false, bool ask = true)
        {
            var scene = new Scene();
            var list = new TableColumn<string, int>[10];
            for (int i = 0; i < 10; i++)
            {
                int column = i;
                list[i] = new TableColumn<string, int>(
                    column,
                    () =>
                    {
                        Element content = Box().Height(20);
                        scene._headerColumn[content.Node] = column;
                        return content;
                    },
                    item =>
                    {
                        Element content = Box(Elements.Text(() => $"{item.Get()}.{column}")).Height(20);
                        scene.Contents[(item.Get(), column)] = content.Node;
                        return content;
                    },
                    Signal.Create(ColumnWidth.Fixed(100))
                );
            }

            scene.Columns = Signal.Create<IReadOnlyList<TableColumn<string, int>>>(list);
            var options = new TableOptions<string, string, int>
            {
                ColumnMenu = column =>
                {
                    scene.Menus.Add(column);
                    return Box().Width(100).Height(20);
                },
                Row = look =>
                {
                    Element row = Box(look.Cells);
                    string key = look.Item.Get();
                    (scene.Rows[key], scene.CellsOf[key], scene.SeenSelected[key]) = (row, look.Cells.Node, look.IsSelected);
                    scene.RowCalls[key] = scene.RowCalls.GetValueOrDefault(key) + 1;
                    IReadOnlySignal<bool> bottom = look.MeetsBottom;
                    scene.Bottom[key] = bottom;
                    _ = Effect.Create(() =>
                    {
                        _ = bottom.Get();
                        scene.BottomRuns[key] = scene.BottomRuns.GetValueOrDefault(key) + 1;
                    });
                    if (!ask)
                    {
                        return row;
                    }

                    IReadOnlySignal<int> index = look.RowIndex();
                    scene.IndexOf[key] = index;
                    _ = Effect.Create(() =>
                    {
                        _ = index.Get();
                        scene.IndexRuns[key] = scene.IndexRuns.GetValueOrDefault(key) + 1;
                    });
                    return row;
                },
                Cell = look =>
                {
                    Element cell = Box(look.Content);
                    (string row, int column) = scene.KeyOf(look.Content.Node);
                    (scene.Cells[(row, column)], scene.CellLooks[(row, column)]) = (cell, look);
                    return cell;
                },
                HeaderCell = look =>
                {
                    Element header = Row(look.Content, look.Grip);
                    int column = scene._headerColumn[look.Content.Node];
                    (scene.Headers[column], scene.HeaderLooks[column]) = (header, look);
                    return header;
                },
                HeaderRow = box =>
                {
                    scene.HeaderBox = box;
                    scene.HeaderRowLook = Box(box);
                    return scene.HeaderRowLook;
                },
            };
            string[] rows = [.. Enumerable.Range(0, 100).Select(i => $"r{i}")];
            scene.Items = Signal.Create<IReadOnlyList<string>>(rows);
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                if (spliced)
                {
                    scene.Spliced = Signal.CreateList<string, string>(rows, static s => s);
                    return Table(scene.Spliced, scene.Columns, scene.Selection, options).Width(400).Height(300);
                }

                return Table(scene.Items, s => s, scene.Columns, scene.Selection, options).Width(400).Height(300);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public NodeHandle Parent(NodeHandle node) => App.Tree.Nodes.GetRef(node).Parent;

        public bool IsSelectedPseudo(NodeHandle node) => (App.Tree.Nodes.GetRef(node).Pseudo & PseudoState.Selected) != 0;

        public bool IsPressed(NodeHandle node) => (App.Tree.Nodes.GetRef(node).Pseudo & PseudoState.Pressed) != 0;

        private (string Row, int Column) KeyOf(NodeHandle content) => Contents.First(pair => pair.Value == content).Key;
    }
}
