using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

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

        scene.SetOpen(city => city != "Osaka");
        string[] lines = scene.LineNames();
        string[] closed = scene.SelectedKeys();
        scene.SetOpen(_ => true);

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
        scene.SetOpen(city => city != "Tokyo");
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
        scene.SetOpen(city => city != "Nagoya");
        scene.Click("Tokyo/Abe");

        scene.Press(Key.Home, KeyModifiers.Control);
        string home = scene.FocusedName();
        scene.Click("Tokyo/Abe");
        scene.Press(Key.End, KeyModifiers.Control);

        Assert.Equal(("Osaka", "Nagoya"), (home, scene.FocusedName()));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _cells = [];
        private readonly Signal<Func<string, bool>> _open = Signal.Create<Func<string, bool>>(static _ => true);

        private Scene(SelectionModel<string> selection) => Selection = selection;

        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; }

        public IReadOnlyList<string> Rows { get; } = ["Osaka/Sato", "Tokyo/Abe", "Osaka/Kato", "Tokyo/Baba", "Nagoya/Ito"];

        public static async Task<Scene> StartAsync(SelectionMode mode = SelectionMode.Single)
        {
            var scene = new Scene(new SelectionModel<string>(mode));
            var columns = new TableColumn<string, int>[2];
            for (int i = 0; i < columns.Length; i++)
            {
                int column = i;
                columns[i] = new TableColumn<string, int>(
                    column,
                    () => Box().Height(20),
                    item => scene.MakeCell(item.Get(), column),
                    Signal.Create(ColumnWidth.Fixed(100))
                );
            }

            scene.App = await HeadlessApp.StartAsync(() =>
                GroupedDataGrid(
                        Signal.Create(scene.Rows),
                        s => s,
                        Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns),
                        scene.Selection,
                        static s => s[..s.IndexOf('/', StringComparison.Ordinal)],
                        scene._open
                    )
                    .Width(400)
                    .Height(300)
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void SetOpen(Func<string, bool> open)
        {
            _open.Set(open);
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

            if (node.Name is "Osaka" or "Tokyo" or "Nagoya")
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
