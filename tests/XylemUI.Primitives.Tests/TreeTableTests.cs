using System.Numerics;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The tree with columns (row B4, design §13.1, "The tree with columns") over a headless window of 800 × 600: the shown nodes as the
// table's rows, the cells of the columns' range, the expander column's indent and disclosure, the tree's keys on the rows, the roles,
// Tab, the widths the header and the rows share, and the steady state. The tree table is 400 × 300 between two focusable 50 × 20
// boxes; its roots are a, b, and c, a's children a1 to a3, a1's a1x and a1y, and b's b0 to b29. Its columns 0 to 9 are 100 wide, with
// headers and cells 20 high; the expander's part is a 20 × 20 disclosure after an indent of 10 for each level below the first.
public sealed class TreeTableTests
{
    /// <summary>
    /// The rows are the shown nodes in the tree's order, each with the cells of the columns that show and of those within the cache
    /// extent, under the header's same columns; the expander column's cell starts with the expander's part, made from the row's level
    /// and open state, and the other columns' cells are the columns' own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table with a and a1 open, a cache extent of 100.
    ///
    /// Steps:
    /// - Read the rows made, the made columns of a1x and of the header, the level and open state each expander's part saw for a and a1x,
    ///   and the content of a1x's cells of columns 0 and 1.
    ///
    /// Expected:
    /// - a a1 a1x a1y a2 a3 b c. Columns 0 to 5 in a1x and in the header. a: level 1, open; a1x: level 3, closed. a1x's cell of column
    ///   0 holds the expander's part (its indent box 20 wide) and then the column's content; that of column 1 is the column's content
    ///   alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_TheShownNodes_WithTheCells_AndTheExpanderInTheFirstColumn()
    {
        await using Scene scene = await Scene.StartAsync(open: ["a", "a1"], options: new() { Virtual = new VirtualOptions { CacheExtent = 100 } });

        Assert.Equal("a a1 a1x a1y a2 a3 b c", scene.ShownText());
        Assert.Equal([0, 1, 2, 3, 4, 5], scene.MadeColumns("a1x"));
        Assert.Equal([0, 1, 2, 3, 4, 5], scene.MadeHeaders());
        Assert.Equal((1, true), scene.Expanders["a"].Seen());
        Assert.Equal((3, false), scene.Expanders["a1x"].Seen());
        UiTree tree = scene.App.Tree;
        NodeHandle first = scene.CellNode("a1x", 0);
        Assert.Equal(
            [scene.Expanders["a1x"].Made.Node, scene.Cell("a1x", 0).Node],
            [tree.Nodes.GetRef(first).FirstChild, tree.Nodes.GetRef(tree.Nodes.GetRef(first).FirstChild).NextSibling]
        );
        Assert.Equal(20, tree.GetRect(scene.Expanders["a1x"].Indent.Node).Width);
        Assert.Equal(scene.Cell("a1x", 1).Node, scene.CellNode("a1x", 1));
    }

    /// <summary>
    /// The expander column is the chosen one while a column has its key, else the first; a change of the columns that moves it makes
    /// the cells of the column it leaves and of the column it comes to again, and keeps the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree table whose expander column is 2.
    ///
    /// Steps:
    /// - Read whether a's cells of columns 0 and 2 hold the expander's part. Keep a's cell of column 1. Take column 2 out of the
    ///   columns; settle; read the same for column 0, and whether column 1's cell is the one kept. Put the columns back in another order,
    ///   2 first; settle; read column 2's cell and column 0's.
    ///
    /// Expected:
    /// - Column 0 no, column 2 yes. Without column 2: column 0 yes, column 1's cell kept. Back: column 2 yes, column 0 no.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ExpanderColumn_TheChosen_ElseTheFirst_CellsMadeAgainWhenItMoves()
    {
        await using Scene scene = await Scene.StartAsync(options: new() { ExpanderColumn = new(2) });
        IReadOnlyList<TableColumn<string, int>> all = scene.Columns.Get();

        bool firstBefore = scene.HoldsExpander("a", 0);
        bool chosen = scene.HoldsExpander("a", 2);
        NodeHandle kept = scene.Cell("a", 1).Node;
        scene.Columns.Set([.. all.Where(c => c.Key != 2)]);
        _ = scene.App.PumpAndSettle();
        bool firstWithout = scene.HoldsExpander("a", 0);
        bool keptCell = scene.Cell("a", 1).Node == kept && scene.App.Tree.Nodes.IsAlive(kept);
        scene.Columns.Set([all[2], .. all.Where(c => c.Key != 2)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((false, true), (firstBefore, chosen));
        Assert.Equal((true, true), (firstWithout, keptCell));
        Assert.Equal((true, false), (scene.HoldsExpander("a", 2), scene.HoldsExpander("a", 0)));
    }

    /// <summary>
    /// With no expander, a tree table's cells are the columns' own, the expander column's included, and the keys still open the
    /// nodes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table with no expander, a focused.
    ///
    /// Steps:
    /// - Right; read the open nodes, and whether a's cell of column 0 is a row's child.
    ///
    /// Expected:
    /// - {a}; the cell is the row's child, with nothing before it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NoExpander_TheColumnsOwnCells()
    {
        await using Scene scene = await Scene.StartAsync(expander: false);

        scene.Press(Key.Right);
        NodeHandle cell = scene.Cell("a", 0).Node;

        Assert.Equal("{a}", scene.OpenText());
        Assert.Equal(scene.RowOf("a"), scene.App.Tree.Nodes.GetRef(cell).Parent);
        Assert.Equal(cell, scene.App.Tree.Nodes.GetRef(scene.RowOf("a")).FirstChild);
    }

    /// <summary>
    /// A press on the expander's disclosure opens and closes the node and selects nothing; a press elsewhere in the row selects it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table, nothing focused in it.
    ///
    /// Steps:
    /// - Press and release the mouse on a's disclosure; read the open nodes and the selection. Again. Press on a's cell of column 1.
    ///
    /// Expected:
    /// - {a} and []; {} and []; a selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Disclosure_PressOpensAndCloses_SelectsNothing()
    {
        await using Scene scene = await Scene.StartAsync(focusFirst: false);

        scene.Click(scene.Expanders["a"].Part.Node);
        string opened = $"{scene.OpenText()} {scene.SelectionText()}";
        scene.Click(scene.Expanders["a"].Part.Node);
        string closed = $"{scene.OpenText()} {scene.SelectionText()}";
        scene.Click(scene.Cell("a", 1).Node);

        Assert.Equal("{a} []", opened);
        Assert.Equal("{} []", closed);
        Assert.Equal("[a]", scene.SelectionText());
    }

    /// <summary>
    /// The rows take a tree's keys (round 2's question 5, as Avalonia's TreeDataGrid's rows): the right arrow opens a closed node and
    /// moves to an open node's first child, the left arrow moves to the parent and closes an open node, <c>*</c> opens the siblings,
    /// and the arrows across scroll nothing, on a node with no children too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table, a focused.
    ///
    /// Steps:
    /// - Right, Right, Left, Left, Down, Down (c, no children), Right, Left; after each, read the focused row, the selection, the open
    ///   nodes, and the position across. Then * on c.
    ///
    /// Expected:
    /// - a {a} (the focus set by the test selected nothing); a1; a; a {}; b; c; Right and Left on c leave the position across at 0.
    ///   * opens a and b.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_TheTreesKeys_AndNoScrollAcross()
    {
        await using Scene scene = await Scene.StartAsync();

        string[] seen = scene.Keys(
            (Key.Right, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.Left, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Down, KeyModifiers.None),
            (Key.Right, KeyModifiers.None),
            (Key.Left, KeyModifiers.None)
        );
        scene.Star();

        Assert.Equal(["a [] {a} 0", "a1 [a1] {a} 0", "a [a] {a} 0", "a [a] {} 0", "b [b] {} 0", "c [c] {} 0", "c [c] {} 0", "c [c] {} 0"], seen);
        Assert.Equal("{a b}", scene.OpenText());
    }

    /// <summary>
    /// Assistive technology reads a tree grid of the shown rows' count and the columns' count, many selectable in an extended tree
    /// table, whose rows nest under their parents' rows as a tree's items do (round 2's question 11): each a row with its level, its
    /// place among its siblings, its open state, and its cells; a column header and a cell carry their column's index.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree table with a and a1 open, a1y selected.
    ///
    /// Steps:
    /// - Read the root's node, the outline of the tree table's rows, the nodes of a, a1, a1y, and b, the header of column 2, and
    ///   a1y's cell of column 3.
    ///
    /// Expected:
    /// - TreeGrid, multiselectable, 8 rows, 10 columns. The box of the rows, a RowGroup in the tree grid as in a table (row AX9), holds
    ///   the roots' count 3 and the roots a b c in its outline; a1 a2 a3 under a, a1x a1y under a1. a: row,
    ///   level 1, place 1, open, 3 children. a1y: row, level 3, place 2, selected, row index 4. b: level 1, place 2, closed. Column
    ///   header and cell of columns 3 and 4.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_TreeGridOfNestedRows_LevelsPlacesAndIndices()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, open: ["a", "a1"], focusFirst: false);
        scene.Selection.Select("a1y");
        _ = scene.App.PumpAndSettle();
        AccessibilityTree tree = scene.App.AccessibilityTree();

        AccessibilityNode grid = tree.Find(scene.Table.Node)!;
        AccessibilityNode a = tree.Find(scene.RowOf("a"))!;
        AccessibilityNode a1 = tree.Find(scene.RowOf("a1"))!;
        AccessibilityNode a1y = tree.Find(scene.RowOf("a1y"))!;
        AccessibilityNodeInfo bInfo = scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.RowOf("b")));
        AccessibilityNodeInfo aInfo = scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.RowOf("a")));
        AccessibilityNodeInfo a1yInfo = scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.RowOf("a1y")));
        AccessibilityNode header = tree.Find(scene.Header(2))!;
        AccessibilityNode cell = tree.Find(scene.CellNode("a1y", 3))!;

        Assert.Equal(
            (SemanticsRole.TreeGrid, AccessibilityStates.Multiselectable, 8, 10),
            (grid.Role, grid.States & AccessibilityStates.Multiselectable, grid.RowCount, grid.ColumnCount)
        );
        AccessibilityNode box = tree.Find(scene.Box)!;
        Assert.Equal((SemanticsRole.RowGroup, 3), (box.Role, box.SizeOfSet));
        Assert.Same(grid, box.Parent);
        Assert.Equal(["a", "b", "c"], box.Outline.Select(scene.NameOf));
        Assert.Equal(["a1", "a2", "a3"], a.Outline.Select(scene.NameOf));
        Assert.Equal(["a1x", "a1y"], a1.Outline.Select(scene.NameOf));
        Assert.Equal((SemanticsRole.Row, 1, 1, (bool?)true, 3), (a.Role, aInfo.Level, aInfo.PositionInSet, aInfo.IsExpanded, a.SizeOfSet));
        Assert.Equal(
            (SemanticsRole.Row, 3, 2, SemanticsStates.Selectable | SemanticsStates.Selected, 3),
            (a1y.Role, a1yInfo.Level, a1yInfo.PositionInSet, a1yInfo.States, a1y.RowIndex)
        );
        Assert.Equal((1, 2, (bool?)false), (bInfo.Level, bInfo.PositionInSet, bInfo.IsExpanded));
        Assert.Equal((SemanticsRole.ColumnHeader, 2), (header.Role, header.ColumnIndex));
        Assert.Equal((SemanticsRole.Cell, 3), (cell.Role, cell.ColumnIndex));
    }

    /// <summary>
    /// When a row is laid out and its open ancestors' rows are not, assistive technology reads each ancestor written from its text as
    /// a row of the tree grid, with its level and its children's count.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table with b open.
    ///
    /// Steps:
    /// - Scroll to 400 down (b's row is far above the rows made); read the tree table's first root in the outline.
    ///
    /// Expected:
    /// - No row of b; a row named "b", level 1, open, 30 children.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_UnmadeAncestor_ARowWrittenFromItsText()
    {
        await using Scene scene = await Scene.StartAsync(open: ["b"], focusFirst: false);

        scene.Scroll.ScrollTo(new Vector2(0, 400));
        _ = scene.App.PumpAndSettle();
        AccessibilityTree tree = scene.App.AccessibilityTree();
        AccessibilityNode ancestor = tree.Find(scene.Box)!.Outline[0];

        Assert.False(scene.HasRow("b"));
        Assert.Equal((SemanticsRole.Row, "b", 0, 30), (ancestor.Role, ancestor.Name, ancestor.Level, ancestor.SizeOfSet));
        Assert.Equal(AccessibilityStates.Expanded, ancestor.States & AccessibilityStates.Expanded);
    }

    /// <summary>
    /// A row is named as a table's row (design §13.1, "Table", "A row's name"): by <c>TableOptions.RowName</c> when it gives a name,
    /// through the row's opening and closing, else by the names of its made cells joined in the columns' order with ", ".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table with a open; then one whose options name a row "name " and its item.
    ///
    /// Steps:
    /// - In the first, name a1's made cells after the expander column's "a1." and the column; read a1's name. In the second, read
    ///   a's name; press a's disclosure; read a's name and whether it is open.
    ///
    /// Expected:
    /// - The cells' names joined with ", " from column 1; then "name a", and "name a" again, closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowName_TheOptionsName_ElseTheCellsNamesJoined()
    {
        string joined;
        string expected;
        await using (Scene scene = await Scene.StartAsync(open: ["a"], focusFirst: false))
        {
            int[] named = [.. scene.MadeColumns("a1").Where(column => column > 0)];
            foreach (int column in named)
            {
                _ = new Element(scene.App.Tree, scene.CellNode("a1", column)).Accessible(new AccessibilityInfo { Name = $"a1.{column}" });
            }

            _ = scene.App.PumpAndSettle();
            joined = scene.App.AccessibilityTree().Find(scene.RowOf("a1"))!.Name!;
            expected = string.Join(", ", named.Select(column => $"a1.{column}"));
        }

        await using Scene namedScene = await Scene.StartAsync(
            open: ["a"],
            focusFirst: false,
            options: new() { RowName = static item => $"name {item}" }
        );
        string? open = namedScene.App.AccessibilityTree().Find(namedScene.RowOf("a"))!.Name;
        namedScene.Click(namedScene.Expanders["a"].Part.Node);
        AccessibilityNodeInfo closed = namedScene.App.AccessibilityOf(new Element(namedScene.App.Tree, namedScene.RowOf("a")));

        Assert.StartsWith("a1.1, a1.2", expected, StringComparison.Ordinal);
        Assert.Equal(expected, joined);
        Assert.Equal(("name a", "name a", (bool?)false), (open, closed.Name, closed.IsExpanded));
    }

    /// <summary>
    /// Tab stops once in the header and once in the rows, as in a table; a drag of a header's edge changes the width of the column's
    /// cells in the rows, and the header follows the box across.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table with a open, the box before it focused.
    ///
    /// Steps:
    /// - Tab; read the focus. Tab; read it. Drag column 0's header edge 30 px right; settle; read a1's cell of column 0's width and
    ///   column 1's start. Scroll to 150 across; read the header's shift.
    ///
    /// Expected:
    /// - The header of column 0; row a. 130 wide; column 1 at 130. The header moved 150 to the left.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TabAndWidths_AsATable()
    {
        await using Scene scene = await Scene.StartAsync(open: ["a"], focusFirst: false);
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Tab);
        bool header = scene.App.Tree.MainWindow.Focus.Focused == scene.Header(0);
        scene.Press(Key.Tab);
        bool row = scene.App.Tree.MainWindow.Focus.Focused == scene.RowOf("a");
        Rect edge = scene.App.Frames.WindowBox(scene.Header(0));
        scene.App.Pointer.Move((int)(edge.X + edge.Width - 2), (int)edge.Y + 10);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move((int)(edge.X + edge.Width + 28), (int)edge.Y + 10);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        Rect cell = scene.App.Tree.GetRect(scene.CellNode("a1", 0));
        Rect next = scene.App.Tree.GetRect(scene.CellNode("a1", 1));
        scene.Scroll.ScrollTo(new Vector2(150, 0));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, true), (header, row));
        Assert.Equal((130f, 130f), (cell.Width, next.X));
        Assert.Equal(-150, scene.HeaderShift());
    }

    /// <summary>
    /// Typing finds a shown node by the text of textOf; a tree table whose options give their own TextOf is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single tree table with a open, a focused.
    ///
    /// Steps:
    /// - Type "a2"; read the focus. Start another tree table with TableOptions.TextOf.
    ///
    /// Expected:
    /// - a2 focused; an ArgumentException naming the options, whose message says that the rows are found by textOf.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Typing_ByTextOf_AndTheOptionsTextOfRefused()
    {
        await using (Scene scene = await Scene.StartAsync(open: ["a"]))
        {
            _ = scene.App.Input.Handle(new TextInput("a", scene.App.Time.Elapsed));
            _ = scene.App.Input.Handle(new TextInput("2", scene.App.Time.Elapsed));
            _ = scene.App.PumpAndSettle();
            Assert.Equal(scene.RowOf("a2"), scene.App.Tree.MainWindow.Focus.Focused);
        }

        ArgumentException? refused = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            try
            {
                return TreeTable(
                    Signal.Create<IReadOnlyList<string>>(["a"]),
                    s => s,
                    _ => Signal.Create<IReadOnlyList<string>>([]),
                    _ => false,
                    Signal.Create<IReadOnlySet<string>>(new HashSet<string>()),
                    Signal.Create<IReadOnlyList<TableColumn<string, int>>>([]),
                    new SelectionModel<string>(SelectionMode.Single),
                    s => s,
                    new TableOptions<string, string, int> { TextOf = s => s }
                );
            }
            catch (ArgumentException e)
            {
                refused = e;
                return Box();
            }
        });

        Assert.Equal(
            ("options", true),
            (refused?.ParamName, refused?.Message.StartsWith("A tree table finds its rows by the text of textOf", StringComparison.Ordinal))
        );
    }

    /// <summary>
    /// A list signal of roots and one of children replace only the rows of the nodes their splices change, as in a tree, and the tree
    /// grid's row count follows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree table whose roots are a list signal (a b c) and a's children a list signal, a open; a1's row kept.
    ///
    /// Steps:
    /// - Insert "n" into the roots at 1 and "a0" into a's children at 0; settle; read the rows, whether a1's row is the one kept, and the
    ///   row count.
    ///
    /// Expected:
    /// - a a0 a1 a2 a3 n b c; kept; 8 rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignals_ReplaceOnlyTheChangedRows()
    {
        await using Scene scene = await Scene.StartAsync(open: ["a"], spliced: true, focusFirst: false);
        NodeHandle a1 = scene.RowOf("a1");

        scene.SplicedRoots!.Splice(1, 0, ["n"]);
        scene.SplicedA!.Splice(0, 0, ["a0"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("a a0 a1 a2 a3 n b c", scene.ShownText());
        Assert.Equal(a1, scene.RowOf("a1"));
        Assert.Equal(8, scene.App.AccessibilityTree().Find(scene.Table.Node)!.RowCount);
    }

    /// <summary>
    /// Moving with the arrows among the rows made, the right arrow to an open node's first child and the left arrow back to its parent,
    /// and a scroll across within the range allocate nothing in the steady state. Opening and closing a node are left out: an opening
    /// makes the rows of the children and the leaves of the rows' lists (64 rows a leaf), and a closing drops them, so both allocate by
    /// design; the E2E scene <c>tree-table</c> measures them (docs/benchmarks/b4h-tree-table.md).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended tree table with a and a1 open, a focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Right (to a1), Down (a1x), Shift+Down (a1y),
    ///   Left (a1), Up (a) by the iteration's number, each settled. Then 1,000 of a scroll across to 40 or 44 by the iteration's
    ///   number, settled.
    ///
    /// Expected:
    /// - No allocation; a focused before the windows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_KeysAndScrollAcross_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(SelectionMode.Extended, open: ["a", "a1"]);

        void Step(int i)
        {
            (Key key, KeyModifiers modifiers) = (((i % 5) + 5) % 5) switch
            {
                0 => (Key.Right, KeyModifiers.None),
                1 => (Key.Down, KeyModifiers.None),
                2 => (Key.Down, KeyModifiers.Shift),
                3 => (Key.Left, KeyModifiers.None),
                _ => (Key.Up, KeyModifiers.None),
            };
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
        }

        ScrollState scroll = scene.Scroll;
        void Across(int i)
        {
            scroll.ScrollTo(new Vector2((i & 1) == 0 ? 44 : 40, 0));
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        string start = scene.FocusedText();
        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
        for (int i = 0; i < 100; i++)
        {
            Across(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Across);
        Assert.Equal("a", start);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<(string Row, int Column), Element> _cells = [];
        private readonly Dictionary<int, Element> _headers = [];

        private Scene(SelectionModel<string> selection) => Selection = selection;

        public HeadlessApp App { get; private set; } = null!;

        public IReadOnlySignal<IReadOnlyList<string>> Roots { get; private set; } = null!;

        public ListSignal<string, string>? SplicedRoots { get; private set; }

        public ListSignal<string, string>? SplicedA { get; private set; }

        public Dictionary<string, IReadOnlySignal<IReadOnlyList<string>>> Children { get; } = [];

        public Signal<IReadOnlySet<string>> Expanded { get; } = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());

        public Signal<IReadOnlyList<TableColumn<string, int>>> Columns { get; private set; } = null!;

        public SelectionModel<string> Selection { get; }

        public Dictionary<string, ExpanderPart> Expanders { get; } = [];

        public Element Table { get; private set; }

        public Element Before { get; private set; }

        public ScrollState Scroll => App.Tree.ScrollStateOf(Box)!;

        // The box of the rows: the root's second child.
        public NodeHandle Box => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Table.Node).FirstChild).NextSibling;

        public NodeHandle HeaderRow => App.Tree.Nodes.GetRef(App.Tree.Nodes.GetRef(Table.Node).FirstChild).FirstChild;

        public static async Task<Scene> StartAsync(
            SelectionMode mode = SelectionMode.Single,
            string[]? open = null,
            bool focusFirst = true,
            TableOptions<string, string, int>? options = null,
            bool spliced = false,
            bool expander = true
        )
        {
            var scene = new Scene(new SelectionModel<string>(mode));
            if (spliced)
            {
                scene.SplicedRoots = Signal.CreateList<string, string>(["a", "b", "c"], static s => s);
                scene.SplicedA = Signal.CreateList<string, string>(["a1", "a2", "a3"], static s => s);
                scene.Roots = scene.SplicedRoots;
                scene.Children["a"] = scene.SplicedA;
            }
            else
            {
                scene.Roots = Signal.Create<IReadOnlyList<string>>(["a", "b", "c"]);
                scene.Children["a"] = Signal.Create<IReadOnlyList<string>>(["a1", "a2", "a3"]);
            }

            scene.Children["a1"] = Signal.Create<IReadOnlyList<string>>(["a1x", "a1y"]);
            scene.Children["b"] = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 30).Select(i => $"b{i}")]);
            scene.Expanded.Set(new HashSet<string>(open ?? []));
            var list = new TableColumn<string, int>[10];
            for (int i = 0; i < list.Length; i++)
            {
                int column = i;
                list[i] = new TableColumn<string, int>(
                    column,
                    () => scene.MakeHeader(column),
                    item => scene.MakeCell(item.Get(), column),
                    Signal.Create(ColumnWidth.Fixed(100))
                );
            }

            scene.Columns = Signal.Create<IReadOnlyList<TableColumn<string, int>>>(list);
            options ??= new TableOptions<string, string, int>();
            if (expander)
            {
                options = options with { Expander = scene.MakeExpander };
            }

            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Elements.Box().Width(50).Height(20).Focusable();
                scene.Table = TreeTable(
                        scene.Roots,
                        s => s,
                        scene.ChildrenOf,
                        s => scene.Children.ContainsKey(s),
                        scene.Expanded,
                        scene.Columns,
                        scene.Selection,
                        s => s,
                        options
                    )
                    .Width(400)
                    .Height(300);
                return Column(scene.Before, scene.Table, Elements.Box().Width(50).Height(20).Focusable());
            });
            _ = scene.App.PumpAndSettle();
            if (focusFirst)
            {
                _ = scene.App.Focus(new Element(scene.App.Tree, scene.RowOf("a")));
                _ = scene.App.PumpAndSettle();
            }

            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        // The focused row, the selection, the open nodes, and the position across, after each key.
        public string[] Keys(params (Key Key, KeyModifiers Modifiers)[] keys)
        {
            var seen = new string[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                Press(keys[i].Key, keys[i].Modifiers);
                seen[i] = $"{FocusedText()} {SelectionText()} {OpenText()} {Scroll.Offset.Get().X}";
            }

            return seen;
        }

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

        // A press and a release of the mouse's left button at a node's center.
        public void Click(NodeHandle node)
        {
            Rect box = App.Frames.WindowBox(node);
            App.Pointer.Move((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2)));
            App.Pointer.Down();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        public string FocusedText()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            foreach ((string row, NodeHandle node) in MadeRows())
            {
                if (node == focused)
                {
                    return row;
                }
            }

            return "other";
        }

        public string SelectionText() => "[" + string.Join(' ', Selection.SelectedKeys(AllKeys(), s => s)) + "]";

        public string OpenText() => "{" + string.Join(' ', AllKeys().Where(Expanded.Get().Contains)) + "}";

        // The rows made, in the order of their positions.
        public string ShownText() => string.Join(' ', MadeRows().OrderBy(r => App.Frames.WindowBox(r.Node).Y).Select(r => r.Row));

        public bool HasRow(string item) => MadeColumns(item).Length > 0;

        // A row's node: the parent of its made cells' nodes.
        public NodeHandle RowOf(string item) => ParentOf(CellNode(item, MadeColumns(item)[0]));

        // The rows that have made cells, and their nodes.
        public IEnumerable<(string Row, NodeHandle Node)> MadeRows() =>
            [.. _cells.Where(pair => App.Tree.Nodes.IsAlive(pair.Value.Node)).Select(pair => pair.Key.Row).Distinct().Select(r => (r, RowOf(r)))];

        // The column's own content of a row's cell.
        public Element Cell(string row, int column) => _cells[(row, column)];

        // A row's cell of a column: the content, or the box that holds the expander's part and the content.
        public NodeHandle CellNode(string row, int column)
        {
            NodeHandle content = Cell(row, column).Node;
            NodeHandle parent = ParentOf(content);
            return
                Expanders.TryGetValue(row, out ExpanderPart? part)
                && App.Tree.Nodes.IsAlive(part.Part.Node)
                && ParentOf(ParentOf(part.Part.Node)) == parent
                ? parent
                : content;
        }

        // Whether a row's cell of a column starts with the expander's part.
        public bool HoldsExpander(string row, int column) => CellNode(row, column) != Cell(row, column).Node;

        public NodeHandle Header(int column) => App.Tree.Nodes.GetRef(_headers[column].Node).Parent;

        public int[] MadeColumns(string row) =>
            [.. _cells.Where(pair => pair.Key.Row == row && App.Tree.Nodes.IsAlive(pair.Value.Node)).Select(pair => pair.Key.Column).Order()];

        public int[] MadeHeaders() => [.. _headers.Where(pair => App.Tree.Nodes.IsAlive(pair.Value.Node)).Select(pair => pair.Key).Order()];

        public float HeaderShift() => App.Tree.Nodes.GetRef(HeaderRow).Visual?.Transform?.Translation.X ?? 0;

        public string NameOf(AccessibilityNode node) => MadeRows().FirstOrDefault(r => r.Node == node.Node).Row ?? node.Name ?? "?";

        private NodeHandle ParentOf(NodeHandle node) => App.Tree.Nodes.GetRef(node).Parent;

        private List<string> AllKeys()
        {
            List<string> keys = [];
            void Add(string key)
            {
                keys.Add(key);
                if (Children.TryGetValue(key, out IReadOnlySignal<IReadOnlyList<string>>? kids))
                {
                    foreach (string kid in kids.Get())
                    {
                        Add(kid);
                    }
                }
            }

            foreach (string root in Roots.Get())
            {
                Add(root);
            }

            return keys;
        }

        private IReadOnlySignal<IReadOnlyList<string>> ChildrenOf(string item) =>
            Children.TryGetValue(item, out IReadOnlySignal<IReadOnlyList<string>>? kids) ? kids : Signal.Create<IReadOnlyList<string>>([]);

        // No text: a text needs HarfBuzz, which the headless tests on Linux and macOS do not load.
        private Element MakeHeader(int column)
        {
            Element header = Elements.Box().Width(0).Height(20);
            _headers[column] = header;
            return header;
        }

        private Element MakeCell(string row, int column)
        {
            Element cell = Elements.Box().Height(20);
            _cells[(row, column)] = cell;
            return cell;
        }

        private Element MakeExpander(TreeRowLook<string> look)
        {
            Element indent = Elements.Box().Width(10 * (look.Level - 1)).Height(20);
            Element disclosure = Elements.Box().Width(20).Height(20).TreeDisclosure();
            Element made = Row(indent, disclosure);
            Expanders[look.Item.Get()] = new ExpanderPart(look, made, indent, disclosure);
            return made;
        }

        // What the expander made for a row: what it saw, the node it returned, its indent box, and its disclosure.
        public sealed class ExpanderPart(TreeRowLook<string> look, Element made, Element indent, Element disclosure)
        {
            public Element Made { get; } = made;

            public Element Indent { get; } = indent;

            public Element Part { get; } = disclosure;

            public (int Level, bool IsExpanded) Seen() => (look.Level, look.IsExpanded.Get());
        }
    }
}
