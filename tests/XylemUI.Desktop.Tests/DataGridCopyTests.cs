using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The copy of a data grid's rows (row DG1f, design §13.1, "表のコピー"; the owner's decisions on Issue #2331) over a headless window,
// in English of the United States. The rows are "r0" to "r9", and the columns: 0 the row's name, 1 an int, 2 a double that may be
// null, 3 a decimal, 4 a day, 5 a day and time, 6 a bool, 7 a double with a Format, 8 a table's column, which has no value.
// The app's locales make the tree's text language, and an editor holds text, so the tests are here and not in
// XylemUI.Primitives.Tests, which CI runs on Linux and macOS without HarfBuzz (testing rule).
public sealed class DataGridCopyTests
{
    private const string FirstRow = "r0\t1,234\t1,234.56789\t0.1234567891234567891234567891\t12/26/2026\t12/26/2026, 2:30\u202FPM\tTrue\t2.5 kg\t";

    /// <summary>
    /// Control+C and Control+Insert copy the selected rows in the order they show, whatever order they were selected in, as lines of
    /// cells with tabs between, and put no HTML on the clipboard.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid; r2 and then r0 selected, r0 focused.
    ///
    /// Steps:
    /// - Press the keys.
    ///
    /// Expected:
    /// - r0's and r2's lines, with CR LF between and none at the end: whole numbers with the locale's grouping, every digit of a double
    ///   and a decimal, the dates as the cells show them, True, the column's Format, and an empty cell for the table's column and for
    ///   the null of r2. No HTML.
    /// </remarks>
    /// <param name="key">The key pressed with Control.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Key.C)]
    [InlineData(Key.Insert)]
    public async Task SelectedRows_CopyInShownOrder(Key key)
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Selection.Toggle("r2");
        scene.Selection.Toggle("r0");
        scene.FocusRow("r0");

        scene.Press(key, KeyModifiers.Control);

        Assert.Equal(FirstRow + "\r\n" + FirstRow.Replace("r0", "r2").Replace("1,234.56789", string.Empty), scene.App.Clipboard.Text);
        Assert.Null(scene.App.Clipboard.Html);
    }

    /// <summary>
    /// With no row selected, the copy gives the current cell's text alone, also in a grid whose rows cannot be selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid of the given mode with nothing selected, r1 focused, its column 3 current.
    ///
    /// Steps:
    /// - Press Control+C.
    ///
    /// Expected:
    /// - The decimal with every digit.
    /// </remarks>
    /// <param name="mode">How many rows the selection holds.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(SelectionMode.Extended)]
    [InlineData(SelectionMode.None)]
    public async Task NoRowSelected_CopiesTheCurrentCell(SelectionMode mode)
    {
        await using Scene scene = await Scene.StartAsync(mode);
        scene.FocusRow("r1");
        for (int i = 0; i < 3; i++)
        {
            scene.Press(Key.Right);
        }

        scene.Press(Key.C, KeyModifiers.Control);

        Assert.Equal(new DataGridCellKey<string, int>("r1", 3), scene.Current.Get());
        Assert.Equal("0.1234567891234567891234567891", scene.App.Clipboard.Text);
    }

    /// <summary>
    /// Selecting all and leaving one out copies every other row, also those out of view, and in the new order once the app sorted them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of 10 rows, of which the height shows 3; all selected but r1; r0 focused.
    ///
    /// Steps:
    /// - Press Control+C. Turn the app's list of rows around; press it again.
    ///
    /// Expected:
    /// - The lines of r0 and r2 to r9; then those of r9 to r2 and r0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllButOneSelected_CopiesTheRowsOutOfViewToo()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.FocusRow("r0");
        scene.Selection.SelectAll();
        scene.Selection.Toggle("r1");
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.C, KeyModifiers.Control);
        string[] before = Names();
        scene.Rows.Set([.. scene.Rows.Peek().Reverse()]);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.C, KeyModifiers.Control);

        Assert.Equal(["r0", "r2", "r3", "r4", "r5", "r6", "r7", "r8", "r9"], before);
        Assert.Equal(["r9", "r8", "r7", "r6", "r5", "r4", "r3", "r2", "r0"], Names());

        string[] Names() => [.. scene.App.Clipboard.Text!.Split("\r\n").Select(line => line.Split('\t')[0])];
    }

    /// <summary>
    /// A grid that sorts its rows itself copies the selected ones in the order they show, and the current cell of the row it is in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid of 10 rows, sorted by the name, falling; r1, r8, and r3 selected, in this order; r8 focused, in column 0.
    ///
    /// Steps:
    /// - Press Control+C. Sort rising; press it again. Clear the selection; press it again.
    ///
    /// Expected:
    /// - The lines of r8, r3, and r1; then those of r1, r3, and r8; then "r1", as the current cell keeps its place in the grid, the second row.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SortedByTheGrid_CopiesInTheOrderShown()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Sort.Set([new DataGridSort<int>(0, SortDirection.Descending)]);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.Row).First(row => scene.App.AccessibilityTree().Find(row.Node)!.RowIndex == 1));
        scene.Current.Set(new DataGridCellKey<string, int>("r8", 0));
        scene.Selection.Clear();
        foreach (string row in (string[])["r1", "r8", "r3"])
        {
            scene.Selection.Toggle(row);
        }

        _ = scene.App.PumpAndSettle();
        scene.Press(Key.C, KeyModifiers.Control);
        string[] falling = Names();
        scene.Sort.Set([new DataGridSort<int>(0, SortDirection.Ascending)]);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.C, KeyModifiers.Control);
        string[] rising = Names();
        DataGridCellKey<string, int>? current = scene.Current.Get();
        scene.Selection.Clear();
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.C, KeyModifiers.Control);

        Assert.Equal(["r8", "r3", "r1"], falling);
        Assert.Equal(["r1", "r3", "r8"], rising);
        Assert.Equal((new DataGridCellKey<string, int>("r1", 0), "r1"), (current, scene.App.Clipboard.Text));

        string[] Names() => [.. scene.App.Clipboard.Text!.Split("\r\n").Select(line => line.Split('\t')[0])];
    }

    /// <summary>
    /// A cell's text goes between quotation marks only where it holds a tab or a line break or starts with a quotation mark, and then
    /// its own quotation marks are doubled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid whose first column's text for r0 is the given one through CopyText, and whose second has none; r0 selected.
    ///
    /// Steps:
    /// - Press Control+C.
    ///
    /// Expected:
    /// - The given text, then the empty cells of the rest of the row.
    /// </remarks>
    /// <param name="cell">The cell's text.</param>
    /// <param name="copied">The text on the clipboard for it.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("plain, with a \"word\" in it", "plain, with a \"word\" in it")]
    [InlineData("a\tb", "\"a\tb\"")]
    [InlineData("a\nb", "\"a\nb\"")]
    [InlineData("a\rb", "\"a\rb\"")]
    [InlineData("\"", "\"\"\"\"")]
    [InlineData("\"a\" b", "\"\"\"a\"\" b\"")]
    [InlineData("a \"b\"\r\n\"", "\"a \"\"b\"\"\r\n\"\"\"")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public async Task CellText_IsQuotedOnlyWhereItMustBe(string? cell, string copied)
    {
        IDataGridColumn<string, int>[] columns =
        [
            new TableColumn<string, int>(0, () => Box(), _ => Box().Height(20), Scene.Width()) { CopyText = _ => cell },
            new DataGridColumn<string, int, string?>(1, () => Box(), _ => null, Scene.Width()),
        ];
        await using Scene scene = await Scene.StartAsync(columns: columns);
        scene.Selection.Toggle("r0");
        scene.FocusRow("r0");

        scene.Press(Key.C, KeyModifiers.Control);

        Assert.Equal(copied + "\t", scene.App.Clipboard.Text);
    }

    /// <summary>
    /// CopyText wins over a column's value and its Format, the columns go in the order the grid shows them, and one taken out is not copied.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Columns 1, with a Format and a CopyText, and 0, with the row's name; r3 selected.
    ///
    /// Steps:
    /// - Press Control+C. Turn the columns around; press it again. Take column 1 out; press it again.
    ///
    /// Expected:
    /// - CopyText's text, then the name. The name, then CopyText's text. The name alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CopyText_WinsOverFormat_InTheColumnsOrder()
    {
        var number = new DataGridColumn<string, int, int>(1, () => Box(), _ => 7, Scene.Width())
        {
            Format = _ => "shown",
            CopyText = row => row + "!",
        };
        var name = new DataGridColumn<string, int, string>(0, () => Box(), row => row, Scene.Width());
        await using Scene scene = await Scene.StartAsync(columns: [number, name]);
        scene.Selection.Toggle("r3");
        scene.FocusRow("r3");

        scene.Press(Key.C, KeyModifiers.Control);
        string? before = scene.App.Clipboard.Text;
        scene.Columns.Set([name, number]);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.C, KeyModifiers.Control);
        string? turned = scene.App.Clipboard.Text;
        scene.Columns.Set([name]);
        _ = scene.App.PumpAndSettle();
        scene.Press(Key.C, KeyModifiers.Control);

        Assert.Equal(("r3!\tr3", "r3\tr3!", "r3"), (before, turned, scene.App.Clipboard.Text));
    }

    /// <summary>
    /// While a cell is in editing, Control+C is its text field's, and copies the field's selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid with r0 selected and its column of the name, which edits, in editing, with all its text selected.
    ///
    /// Steps:
    /// - Select the last character from the keyboard; press Control+C.
    ///
    /// Expected:
    /// - "0", and not r0's line.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Editing_CopiesTheEditorsText()
    {
        var name = new DataGridColumn<string, int, string>(0, () => Box(), row => row, Scene.Width()) { Commit = (_, _) => null };
        await using Scene scene = await Scene.StartAsync(columns: [name]);
        scene.Selection.Toggle("r0");
        scene.FocusRow("r0");

        scene.Press(Key.F2);
        scene.Press(Key.Left, KeyModifiers.Shift);
        scene.Press(Key.C, KeyModifiers.Control);

        Assert.Equal("0", scene.App.Clipboard.Text);
    }

    /// <summary>
    /// The grid can take text::Copy when a row is selected or a cell is current, and the question runs again when that changes; it takes
    /// none of the text's other actions, and a clipboard that another program holds keeps its text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An extended grid with nothing selected and no cell current; "kept" on the clipboard; a computed value that asks whether the
    ///   grid's rows can take Copy.
    ///
    /// Steps:
    /// - Read it. Select r0; read it; ask for Cut and SelectAll. Let the clipboard fail; focus r0; press Control+C.
    ///
    /// Expected:
    /// - False. True; false and false. "kept".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanCopy_FollowsTheSelection_AndAFailedCopyChangesNothing()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.App.Clipboard.Text = "kept";
        Element row = scene.RowElement("r0");
        Computed<bool> can = null!;
        ScopeHandle scope = Scope.Create(() => can = Computed.Create(() => row.CanDispatch(new TextActions.Copy(), row)));

        bool before = can.Get();
        scene.Selection.Toggle("r0");
        bool after = can.Get();
        bool others = row.CanDispatch(new TextActions.Cut(), row) || row.CanDispatch(new TextActions.SelectAll(), row);
        scene.App.Clipboard.Fails = true;
        scene.FocusRow("r0");
        scene.Press(Key.C, KeyModifiers.Control);
        scene.App.Clipboard.Fails = false;

        Scope.Dispose(scope);
        Assert.Equal((false, true, false), (before, after, others));
        Assert.Equal("kept", scene.App.Clipboard.Text);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(SelectionModel<string> selection) => Selection = selection;

        public HeadlessApp App { get; private set; } = null!;

        public SelectionModel<string> Selection { get; }

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Signal<IReadOnlyList<DataGridSort<int>>> Sort { get; } = Signal.Create<IReadOnlyList<DataGridSort<int>>>([]);

        public Signal<IReadOnlyList<string>> Rows { get; } = Signal.Create<IReadOnlyList<string>>([.. Enumerable.Range(0, 10).Select(i => $"r{i}")]);

        public Signal<IReadOnlyList<IDataGridColumn<string, int>>> Columns { get; private set; } = null!;

        public static async Task<Scene> StartAsync(SelectionMode mode = SelectionMode.Extended, IDataGridColumn<string, int>[]? columns = null)
        {
            var scene = new Scene(new SelectionModel<string>(mode));
            scene.Columns = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>(columns ?? All());
            scene.App = await HeadlessApp.StartAsync(
                () =>
                    DataGrid(
                            scene.Rows,
                            s => s,
                            scene.Columns,
                            scene.Selection,
                            new DataGridOptions<string, string, int> { CurrentCell = scene.Current, Sort = scene.Sort }
                        )
                        .Width(900)
                        .Height(80),
                new HeadlessOptions { SupportedLocales = [CldrLocales.En], SystemLocales = ["en-US"] }
            );
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public static Signal<ColumnWidth> Width() => Signal.Create(ColumnWidth.Fixed(90));

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void FocusRow(string row)
        {
            _ = App.Focus(RowElement(row));
            _ = App.PumpAndSettle();
        }

        // The n-th row made, which is the row's number while the grid is at its start.
        public Element RowElement(string row) =>
            App.FindByRole(SemanticsRole.Row).First(element => App.AccessibilityTree().Find(element.Node)!.RowIndex == RowNumber(row));

        private static int RowNumber(string row) => int.Parse(row.AsSpan(1), CultureInfo.InvariantCulture);

        private static IDataGridColumn<string, int>[] All() =>
            [
                new DataGridColumn<string, int, string>(0, () => Box(), row => row, Width()),
                new DataGridColumn<string, int, int>(1, () => Box(), _ => 1234, Width()),
                new DataGridColumn<string, int, double?>(2, () => Box(), row => row == "r2" ? null : 1234.56789, Width()),
                new DataGridColumn<string, int, decimal>(3, () => Box(), _ => 0.1234567891234567891234567891m, Width()),
                new DataGridColumn<string, int, DateOnly>(4, () => Box(), _ => new DateOnly(2026, 12, 26), Width()),
                new DataGridColumn<string, int, DateTime>(5, () => Box(), _ => new DateTime(2026, 12, 26, 14, 30, 0), Width()),
                new DataGridColumn<string, int, bool>(6, () => Box(), _ => true, Width()),
                new DataGridColumn<string, int, double>(7, () => Box(), _ => 2.5, Width())
                {
                    Format = x => x.ToString(CultureInfo.InvariantCulture) + " kg",
                },
                new TableColumn<string, int>(8, () => Box(), _ => Box().Height(20), Width()),
            ];
    }
}
