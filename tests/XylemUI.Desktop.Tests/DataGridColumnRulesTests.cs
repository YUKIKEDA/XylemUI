using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// Which cells of a data grid edit by their row (design §13.1, "行ごとに直せるか") and what happens when the app takes a column out of
// its list (design §13.1, "列を隠す"), row DG1g, over a headless window of 800 × 600 in the "en" locale. The grid is 800 × 300 under a
// focusable 50 × 20 box; its rows are "r0" to "r9", 20 high, under headers 20 high, and each column is 90 wide. The columns, by key: 0
// Name (text) whose CanEdit refuses r1; 1 a column that only shows a box the scene makes, to find the rows by; 2 Note (text) whose
// CanEdit refuses r0 and whose commit refuses "bad" with "Bad"; 3 Done (bool) whose CanEdit refuses r1. The app keeps the values in
// dictionaries, which the commits write. The cells and editors hold text, so the tests are here and not in XylemUI.Primitives.Tests,
// which CI runs without HarfBuzz (testing rule).
public sealed class DataGridColumnRulesTests
{
    /// <summary>
    /// A cell its column's CanEdit refuses is read-only: F2 starts no editing there, and does on a row it allows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r1, 0) is current.
    ///
    /// Steps:
    /// - F2; read whether an editor has the focus. Make (r0, 0) current; F2; read it again.
    ///
    /// Expected:
    /// - No editor on r1; an editor on r0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanEdit_RefusedRow_StartsNoEditing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r1", 0);

        scene.Press(Key.F2);
        bool refused = scene.EditorHasFocus("r1");
        scene.MakeCurrent("r0", 0);
        scene.Press(Key.F2);

        Assert.False(refused);
        Assert.True(scene.EditorHasFocus("r0"));
    }

    /// <summary>
    /// Tab from an editing cell goes to the next cell that edits, passing the cells CanEdit refuses and the check box's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r0, 0) is current.
    ///
    /// Steps:
    /// - F2; Tab; read the current cell and whether r1's editor has the focus.
    ///
    /// Expected:
    /// - (r1, 2), past (r0, 2), (r0, 3), and (r1, 0); r1's editor has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanEdit_TabPassesTheRefusedCells()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r0", 0);

        scene.Press(Key.F2);
        scene.Press(Key.Tab);

        Assert.Equal(new DataGridCellKey<string, int>("r1", 2), scene.Current.Get());
        Assert.True(scene.EditorHasFocus("r1"));
    }

    /// <summary>
    /// Space on the current cell of a check box turns it only on a row CanEdit allows; on a refused row it selects the row, as on a
    /// column that only shows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Done is false on every row; (r1, 3) is current; then no row is selected.
    ///
    /// Steps:
    /// - Space; read whether r1 is selected; make (r0, 3) current, with no row selected; Space; read whether r0 is selected, and
    ///   r1's and r0's Done.
    ///
    /// Expected:
    /// - r1 selected, r0 not; r1 false; r0 true.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanEdit_RefusedRowsCheckBox_DoesNotTurn()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r1", 3);
        scene.Selection.Clear();

        scene.Press(Key.Space);
        bool selected = scene.Selection.IsSelected("r1");
        scene.MakeCurrent("r0", 3);
        scene.Selection.Clear();
        scene.Press(Key.Space);

        Assert.Equal((true, false), (selected, scene.Selection.IsSelected("r0")));
        Assert.False(scene.Done["r1"]);
        Assert.True(scene.Done["r0"]);
    }

    /// <summary>
    /// Assistive technology's click on the box of a check box's cell does what a press does: it turns the value only on a row CanEdit
    /// allows, and the box of a refused row keeps showing the app's value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Done is false on every row.
    ///
    /// Steps:
    /// - Assistive technology's click on the box of (r1, 3), then on that of (r0, 3); read r1's and r0's Done, and whether each box
    ///   reads as checked.
    ///
    /// Expected:
    /// - r1 false and not checked; r0 true and checked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanEdit_RefusedRowsCheckBox_DoesNotTurnByAssistiveTechnology()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.ClickOfAssistiveTechnology(scene.CheckBoxOf("r1"));
        scene.ClickOfAssistiveTechnology(scene.CheckBoxOf("r0"));

        Assert.Equal((false, false), (scene.Done["r1"], scene.Checked(scene.CheckBoxOf("r1"))));
        Assert.Equal((true, true), (scene.Done["r0"], scene.Checked(scene.CheckBoxOf("r0"))));
    }

    /// <summary>
    /// When the app takes the current cell's column out of its list, the current cell goes to the column after it, or with none the
    /// one before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r2, 2) is current.
    ///
    /// Steps:
    /// - Take column 2 out; read the current cell. Take column 3 out; read it again.
    ///
    /// Expected:
    /// - (r2, 3); then (r2, 1).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RemovedColumn_CurrentCellGoesToTheNextColumn_ElseThePrevious()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r2", 2);

        scene.Remove(2);
        DataGridCellKey<string, int>? next = scene.Current.Get();
        scene.Remove(3);

        Assert.Equal(new DataGridCellKey<string, int>("r2", 3), next);
        Assert.Equal(new DataGridCellKey<string, int>("r2", 1), scene.Current.Get());
    }

    /// <summary>
    /// When the app takes the editing cell's column out, the typed value is committed first, and the current cell goes on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r2, 0) is current; its Name is "n2".
    ///
    /// Steps:
    /// - F2; replace the text with "x"; take column 0 out; read r2's Name, the current cell, and whether an editor has the focus.
    ///
    /// Expected:
    /// - "x"; (r2, 1); no editor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RemovedColumn_WhileEditing_CommitsTheValue()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r2", 0);

        scene.Press(Key.F2);
        scene.ReplaceText("x");
        scene.Remove(0);

        Assert.Equal("x", scene.Names["r2"]);
        Assert.Equal(new DataGridCellKey<string, int>("r2", 1), scene.Current.Get());
        Assert.False(scene.EditorHasFocus("r2"));
    }

    /// <summary>
    /// When the app takes the editing cell's column out and the column refuses the typed value, the value is dropped and the editing
    /// ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - (r2, 2) is current; its Note is "t2".
    ///
    /// Steps:
    /// - F2; replace the text with "bad"; take column 2 out; read r2's Note, the current cell, and whether an editor has the focus.
    ///
    /// Expected:
    /// - "t2"; (r2, 3); no editor.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RemovedColumn_WhileEditing_DropsARefusedValue()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.MakeCurrent("r2", 2);

        scene.Press(Key.F2);
        scene.ReplaceText("bad");
        scene.Remove(2);

        Assert.Equal("t2", scene.Notes["r2"]);
        Assert.Equal(new DataGridCellKey<string, int>("r2", 3), scene.Current.Get());
        Assert.False(scene.EditorHasFocus("r2"));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _markers = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public SelectionModel<string> Selection { get; } = new(SelectionMode.Single);

        public Dictionary<string, string> Names { get; } = [];

        public Dictionary<string, string> Notes { get; } = [];

        public Dictionary<string, bool> Done { get; } = [];

        public Signal<IReadOnlyList<IDataGridColumn<string, int>>> Columns { get; } = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>([]);

        public static async Task<Scene> StartAsync()
        {
            var scene = new Scene();
            List<string> rows = [.. Enumerable.Range(0, 10).Select(i => $"r{i}")];
            foreach (string row in rows)
            {
                (scene.Names[row], scene.Notes[row], scene.Done[row]) = ("n" + row[1..], "t" + row[1..], false);
            }

            scene.Columns.Set([
                new DataGridColumn<string, int, string>(0, () => Box().Height(20), row => scene.Names[row], Width())
                {
                    Commit = (row, value) =>
                    {
                        scene.Names[row] = value;
                        return null;
                    },
                    CanEdit = row => row != "r1",
                },
                new TableColumn<string, int>(1, () => Box().Height(20), item => scene.MakeMarker(item.Get()), Width()),
                new DataGridColumn<string, int, string>(2, () => Box().Height(20), row => scene.Notes[row], Width())
                {
                    Commit = (row, value) =>
                    {
                        if (value == "bad")
                        {
                            return "Bad";
                        }

                        scene.Notes[row] = value;
                        return null;
                    },
                    CanEdit = row => row != "r0",
                },
                new DataGridColumn<string, int, bool>(3, () => Box().Height(20), row => scene.Done[row], Width())
                {
                    Commit = (row, value) =>
                    {
                        scene.Done[row] = value;
                        return null;
                    },
                    CanEdit = row => row != "r1",
                },
            ]);
            var options = new DataGridOptions<string, string, int> { CurrentCell = scene.Current };
            scene.App = await HeadlessApp.StartAsync(() =>
                Column(
                    Box().Width(50).Height(20).Focusable(),
                    DataGrid(Signal.Create<IReadOnlyList<string>>(rows), s => s, scene.Columns, scene.Selection, options).Width(800).Height(300)
                )
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void ReplaceText(string text)
        {
            _ = App.Keyboard.Press(Key.A, KeyModifiers.Control);
            _ = App.Keyboard.Press(Key.Back);
            _ = App.Keyboard.Type(text);
            _ = App.PumpAndSettle();
        }

        // The row's focus and a current cell of its, with no editing.
        public void MakeCurrent(string row, int column)
        {
            _ = App.Focus(new Element(App.Tree, RowOf(row)));
            _ = App.PumpAndSettle();
            Current.Set(new DataGridCellKey<string, int>(row, column));
            _ = App.PumpAndSettle();
        }

        // Takes a column out of the app's list, as an app hides it.
        public void Remove(int key)
        {
            Columns.Set([.. Columns.Peek().Where(column => column.Key != key)]);
            _ = App.PumpAndSettle();
        }

        // Whether the focus is in the row and not on the row itself: on its editor.
        public bool EditorHasFocus(string row)
        {
            NodeHandle rowNode = RowOf(row);
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused != rowNode && Within(focused, rowNode);
        }

        // The check box of a row's cell of column 3: the node under the row with the role CheckBox.
        public NodeHandle CheckBoxOf(string row)
        {
            AccessibilityTree tree = App.AccessibilityTree();
            var pending = new Stack<NodeHandle>([RowOf(row)]);
            while (pending.TryPop(out NodeHandle node))
            {
                if (tree.Find(node) is { Role: SemanticsRole.CheckBox })
                {
                    return node;
                }

                for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
                {
                    pending.Push(child);
                }
            }

            throw new InvalidOperationException($"No check box in {row}.");
        }

        // Whether a check box reads as checked to assistive technology.
        public bool Checked(NodeHandle box) => App.AccessibilityOf(new Element(App.Tree, box)).States.HasFlag(SemanticsStates.Checked);

        public void ClickOfAssistiveTechnology(NodeHandle node)
        {
            App.Input.ClickFromKey(node, TimeSpan.Zero);
            _ = App.PumpAndSettle();
        }

        // A row's node: the nearest node with the role Row above its marker.
        private NodeHandle RowOf(string row)
        {
            for (NodeHandle at = _markers[row].Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.Row })
                {
                    return at;
                }
            }
        }

        private bool Within(NodeHandle node, NodeHandle ancestor)
        {
            for (NodeHandle at = node; !at.IsNone && App.Tree.Nodes.IsAlive(at); at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
        }

        private Element MakeMarker(string row)
        {
            Element marker = Box().Width(90).Height(20);
            _markers[row] = marker;
            return marker;
        }

        private static Signal<ColumnWidth> Width() => Signal.Create(ColumnWidth.Fixed(90));
    }
}
