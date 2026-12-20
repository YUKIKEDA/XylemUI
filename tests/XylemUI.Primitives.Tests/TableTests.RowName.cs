using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;

namespace XylemUI.Primitives.Tests;

// The name of a table's row (design §13.1, "Table", Issue #1460): WinUI's TableView's rule. A name given to the row wins; else the
// names of the row's made cells, in their columns' order, joined with PrimitiveStrings.TableCellSeparator, the empty ones left out.
// The header row is no node (the owner's decision on PR #1475), so it joins none. The cells here are named by the app's
// information, read from signals.
public sealed partial class TableTests
{
    /// <summary>
    /// A row's name joins the names of its made cells in their columns' order with ", ", and the header row has no node to name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table, each cell named "row.column", each header named "Hn".
    ///
    /// Steps:
    /// - Read r1's name and the header row's node. Scroll to 450 across; settle; read r1's name again.
    ///
    /// Expected:
    /// - r1's name is the names of its made cells, from column 0, joined with ", "; the header row has no node. After the scroll,
    ///   the names of the cells made then.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowName_JoinsTheMadeCellsNames_InTheColumnsOrder()
    {
        await using Scene scene = await Scene.StartAsync(cellName: static (row, column) => Signal.Create<string?>($"{row}.{column}"));
        AccessibilityTree tree = scene.App.AccessibilityTree();
        foreach (int column in scene.MadeHeaders())
        {
            _ = new Element(scene.App.Tree, scene.Header(column)).Accessible(new AccessibilityInfo { Name = $"H{column}" });
        }

        _ = scene.App.PumpAndSettle();

        string? first = tree.Find(scene.RowOf("r1"))!.Name;
        AccessibilityNode? header = tree.Find(scene.HeaderRow);
        string expected = Joined(scene, "r1", ", ");
        scene.Scroll.ScrollTo(new System.Numerics.Vector2(450, 0));
        _ = scene.App.PumpAndSettle();

        Assert.StartsWith("r1.0, r1.1, ", expected, StringComparison.Ordinal);
        Assert.Equal(expected, first);
        Assert.Null(header);
        Assert.Equal(Joined(scene, "r1", ", "), tree.Find(scene.RowOf("r1"))!.Name);
        Assert.DoesNotContain("r1.0", tree.Find(scene.RowOf("r1"))!.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// A cell with no name, or with an empty name, is left out of its row's name, and a row whose cells have none has no name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with three columns: column 1 of r1 has no name, of r2 an empty name; r3's cells have none.
    ///
    /// Steps:
    /// - Read the names of r1, r2, and r3.
    ///
    /// Expected:
    /// - "r1.0, r1.2", "r2.0, r2.2", and none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowName_LeavesOutTheCellsWithNoName()
    {
        await using Scene scene = await Scene.StartAsync(columns: 3, cellName: static (row, column) =>
            Signal.Create(
                row == "r3" ? null
                : column != 1 ? $"{row}.{column}"
                : row == "r2" ? string.Empty
                : null
            )
        );
        AccessibilityTree tree = scene.App.AccessibilityTree();

        Assert.Equal(
            ("r1.0, r1.2", "r2.0, r2.2", (string?)null),
            (tree.Find(scene.RowOf("r1"))!.Name, tree.Find(scene.RowOf("r2"))!.Name, tree.Find(scene.RowOf("r3"))!.Name)
        );
    }

    /// <summary>
    /// A row's name follows a change of a cell's name, a column taken out of the columns, and a cell hidden.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with three columns, each cell named "row.column" by a signal.
    ///
    /// Steps:
    /// - Read r1's name. Set the name of r1's cell of column 1 to "changed"; read it. Take column 1 out of the columns; read it.
    ///   Hide r1's cell of column 2; read it.
    ///
    /// Expected:
    /// - "r1.0, r1.1, r1.2", then "r1.0, changed, r1.2", then "r1.0, r1.2", then "r1.0".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowName_FollowsACellsNameAColumnTakenOutAndACellHidden()
    {
        var names = new Dictionary<(string, int), Signal<string?>>();
        await using Scene scene = await Scene.StartAsync(columns: 3, cellName: (row, column) =>
        {
            if (!names.TryGetValue((row, column), out Signal<string?>? name))
            {
                name = Signal.Create<string?>($"{row}.{column}");
                names[(row, column)] = name;
            }

            return name;
        });
        AccessibilityTree tree = scene.App.AccessibilityTree();
        var seen = new List<string?> { tree.Find(scene.RowOf("r1"))!.Name };

        names[("r1", 1)].Set("changed");
        _ = scene.App.PumpAndSettle();
        seen.Add(tree.Find(scene.RowOf("r1"))!.Name);
        scene.Columns.Set([scene.Columns.Peek()[0], scene.Columns.Peek()[2]]);
        _ = scene.App.PumpAndSettle();
        seen.Add(tree.Find(scene.RowOf("r1"))!.Name);
        scene.App.Tree.SetVisibility(scene.Cell("r1", 2).Node, Visibility.Hidden);
        _ = scene.App.PumpAndSettle();
        seen.Add(tree.Find(scene.RowOf("r1"))!.Name);

        Assert.Equal(["r1.0, r1.1, r1.2", "r1.0, changed, r1.2", "r1.0, r1.2", "r1.0"], seen);
    }

    /// <summary>
    /// A name the app gives a row wins over its cells' names, and the cells' names come back when the app's name goes; a write of
    /// the row that changes no name keeps the string it had.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single table with three columns, each cell named "row.column".
    ///
    /// Steps:
    /// - Read r1's name. Select r1, which writes the row again; read it. Give r1 the app's name "First"; read it. Take the app's
    ///   name away; read it.
    ///
    /// Expected:
    /// - "r1.0, r1.1, r1.2", the same string after the selection; "First"; "r1.0, r1.1, r1.2".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowName_ANameGivenToTheRowWins()
    {
        await using Scene scene = await Scene.StartAsync(columns: 3, cellName: static (row, column) => Signal.Create<string?>($"{row}.{column}"));
        AccessibilityTree tree = scene.App.AccessibilityTree();
        string? joined = tree.Find(scene.RowOf("r1"))!.Name;

        scene.Selection.Select("r1");
        _ = scene.App.PumpAndSettle();
        string? selected = tree.Find(scene.RowOf("r1"))!.Name;
        _ = scene.RowElement("r1").Accessible(new AccessibilityInfo { Name = "First" });
        _ = scene.App.PumpAndSettle();
        string? named = tree.Find(scene.RowOf("r1"))!.Name;
        _ = scene.RowElement("r1").Accessible(new AccessibilityInfo());
        _ = scene.App.PumpAndSettle();

        Assert.Equal("r1.0, r1.1, r1.2", joined);
        Assert.Same(joined, selected);
        Assert.True((tree.Find(scene.RowOf("r1"))!.States & AccessibilityStates.Selected) != 0);
        Assert.Equal("First", named);
        Assert.Equal("r1.0, r1.1, r1.2", tree.Find(scene.RowOf("r1"))!.Name);
    }

    /// <summary>
    /// The options' RowName names a row from its item and wins over its cells' names, selected or not, and follows a signal it
    /// reads; a row it gives no name or an empty name joins its cells' names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A single table with three columns, each cell named "row.column"; the options' RowName gives r2 an empty name, r3 none, and
    ///   the others the word of a signal, "Row", and the item.
    ///
    /// Steps:
    /// - Read the names of r1, r2, and r3. Select r1; read its name. Set the word to "Line"; read r1's name.
    ///
    /// Expected:
    /// - "Row r1", "r2.0, r2.1, r2.2", "r3.0, r3.1, r3.2"; "Row r1", selected; "Line r1".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowName_TheOptionsNameWinsOverTheCells()
    {
        Signal<string> word = Signal.Create("Row");
        await using Scene scene = await Scene.StartAsync(
            columns: 3,
            cellName: static (row, column) => Signal.Create<string?>($"{row}.{column}"),
            options: new()
            {
                RowName = item =>
                    item == "r2" ? string.Empty
                    : item == "r3" ? null
                    : $"{word.Get()} {item}",
            }
        );
        AccessibilityTree tree = scene.App.AccessibilityTree();
        string?[] first = [tree.Find(scene.RowOf("r1"))!.Name, tree.Find(scene.RowOf("r2"))!.Name, tree.Find(scene.RowOf("r3"))!.Name];

        scene.Selection.Select("r1");
        _ = scene.App.PumpAndSettle();
        AccessibilityNode selected = tree.Find(scene.RowOf("r1"))!;
        (string?, bool) afterSelect = (selected.Name, (selected.States & AccessibilityStates.Selected) != 0);
        word.Set("Line");
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["Row r1", "r2.0, r2.1, r2.2", "r3.0, r3.1, r3.2"], first);
        Assert.Equal(("Row r1", true), afterSelect);
        Assert.Equal("Line r1", tree.Find(scene.RowOf("r1"))!.Name);
    }

    /// <summary>
    /// The text between the cells' names is the primitives' TableCellSeparator in the window's strings.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table with three columns, each cell named "row.column", under an override of the primitives' strings whose
    ///   TableCellSeparator is " | ".
    ///
    /// Steps:
    /// - Read r1's name.
    ///
    /// Expected:
    /// - "r1.0 | r1.1 | r1.2".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowName_TakesTheSeparatorOfTheStrings()
    {
        await using Scene scene = await Scene.StartAsync(
            columns: 3,
            cellName: static (row, column) => Signal.Create<string?>($"{row}.{column}"),
            strings: static tables => new Bars(tables)
        );

        Assert.Equal("r1.0 | r1.1 | r1.2", scene.App.AccessibilityTree().Find(scene.RowOf("r1"))!.Name);
    }

    // The names of a row's made cells, in their columns' order, joined.
    private static string Joined(Scene scene, string row, string separator) =>
        string.Join(separator, scene.MadeColumns(row).Select(column => $"{row}.{column}"));

    private sealed class Bars(LocaleData tables) : PrimitiveStringsEn(tables)
    {
        public override string TableCellSeparator => " | ";
    }
}
