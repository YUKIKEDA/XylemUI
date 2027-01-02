using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The sorting of a data grid's rows (design §13.1, "並べ替えの順", "複数の列での並べ替え", and "並べ替えの公開の形"), row DG1b, over a
// headless window of 800 × 600. The grid is 800 × 300 under a focusable 50 × 20 box; its rows are "r0" to "r5",
// 20 high, under headers 20 high, and each column is 90 wide. The columns, by key: 0 Name (text, editable, the type's order); 1 a
// column that only shows a box the scene makes, to find the rows by; 2 Age (int); 3 Tag (text) that cannot sort; 4 Name again with a
// comparer that ignores case. The names are "b", "B", "a", "c", "a", "A" and the ages 3, 1, 2, 1, 3, 2, in the rows' order. The cells
// and editors hold text, so the tests are here and not in XylemUI.Primitives.Tests (testing rule).
public sealed class DataGridSortTests
{
    /// <summary>
    /// A press on a header sorts the rows by its column, rising, by the text's code units with equal rows in the items' order; a
    /// second press turns the direction; the header tells assistive technology the direction, and the app's signal holds the sort.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, unsorted.
    ///
    /// Steps:
    /// - Press Name's header; read the rows' order, the header's sort direction, and the signal. Press it again; read the order and
    ///   the direction.
    ///
    /// Expected:
    /// - r5 (A), r1 (B), r2 (a), r4 (a), r0 (b), r3 (c); ascending; [(0, Ascending)]. The reverse but the equal rows in the items'
    ///   order: r3, r0, r2, r4, r1, r5; descending.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressOnAHeader_SortsRising_ThenTurns()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Click(scene.Header(0));
        string[] rising = scene.Order();
        SemanticsSortDirection risingMark = scene.SortOf(0);
        DataGridSort<int>[] written = [.. scene.Sort.Get()];
        scene.Click(scene.Header(0));

        Assert.Equal(["r5", "r1", "r2", "r4", "r0", "r3"], rising);
        Assert.Equal(SemanticsSortDirection.Ascending, risingMark);
        Assert.Equal([new DataGridSort<int>(0, SortDirection.Ascending)], written);
        Assert.Equal(["r3", "r0", "r2", "r4", "r1", "r5"], scene.Order());
        Assert.Equal(SemanticsSortDirection.Descending, scene.SortOf(0));
    }

    /// <summary>
    /// Shift with a press adds the column after the sorted ones, and a press without Shift sorts by its column alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, unsorted.
    ///
    /// Steps:
    /// - Press Age's header; Shift and press Name's; read the order and the signal. Press Name's without Shift; read the signal and
    ///   Age's direction.
    ///
    /// Expected:
    /// - Age 1 (r1 B, r3 c), 2 (r5 A, r2 a), 3 (r4 a, r0 b): r1, r3, r5, r2, r4, r0; [(2, Ascending), (0, Ascending)]. Then
    ///   [(0, Descending)], as Name was sorted rising, and none on Age.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShiftPress_AddsTheColumn_AndAPressAlonePutsItInTheirPlace()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Click(scene.Header(2));
        scene.Click(scene.Header(0), KeyModifiers.Shift);
        string[] both = scene.Order();
        DataGridSort<int>[] written = [.. scene.Sort.Get()];
        scene.Click(scene.Header(0));

        Assert.Equal(["r1", "r3", "r5", "r2", "r4", "r0"], both);
        Assert.Equal([new DataGridSort<int>(2, SortDirection.Ascending), new DataGridSort<int>(0, SortDirection.Ascending)], written);
        Assert.Equal([new DataGridSort<int>(0, SortDirection.Descending)], scene.Sort.Get());
        Assert.Equal(SemanticsSortDirection.None, scene.SortOf(2));
    }

    /// <summary>
    /// Enter and Space on a focused header sort as a press does, and Shift with them adds the column.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Age's header has the focus.
    ///
    /// Steps:
    /// - Enter; read the signal. Space; read it. Right, Right to Name; Shift+Space; read it.
    ///
    /// Expected:
    /// - [(2, Ascending)]; [(2, Descending)]; [(2, Descending), (4, Ascending)].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EnterAndSpace_OnAHeader_Sort()
    {
        await using Scene scene = await Scene.StartAsync();
        _ = scene.App.Focus(scene.Header(2));
        _ = scene.App.PumpAndSettle();

        scene.Press(Key.Enter);
        DataGridSort<int>[] first = [.. scene.Sort.Get()];
        scene.Press(Key.Space);
        DataGridSort<int>[] turned = [.. scene.Sort.Get()];
        scene.Press(Key.Right);
        scene.Press(Key.Right);
        scene.Press(Key.Space, KeyModifiers.Shift);

        Assert.Equal([new DataGridSort<int>(2, SortDirection.Ascending)], first);
        Assert.Equal([new DataGridSort<int>(2, SortDirection.Descending)], turned);
        Assert.Equal([new DataGridSort<int>(2, SortDirection.Descending), new DataGridSort<int>(4, SortDirection.Ascending)], scene.Sort.Get());
    }

    /// <summary>
    /// A column that cannot sort sorts nothing, by a press or by Enter; the column's comparer orders its rows; and a sort the app
    /// writes, with a column the grid does not have, sorts by the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, unsorted.
    ///
    /// Steps:
    /// - Press Tag's header; focus it and press Enter; read the signal. Press the second Name's header; read the order. Write
    ///   [(9, Ascending), (2, Descending)]; read the order.
    ///
    /// Expected:
    /// - Empty. Case ignored, equal rows in the items' order: r2 (a), r4 (a), r5 (A), r0 (b), r1 (B), r3 (c). By Age falling: r0, r4,
    ///   r2, r5, r1, r3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task CanSortAndComparer_AndAWrittenSortPassesOverAMissingColumn()
    {
        await using Scene scene = await Scene.StartAsync();

        scene.Click(scene.Header(3));
        _ = scene.App.Focus(scene.Header(3));
        scene.Press(Key.Enter);
        int none = scene.Sort.Get().Count;
        scene.Click(scene.Header(4));
        string[] folded = scene.Order();
        scene.Sort.Set([new DataGridSort<int>(9, SortDirection.Ascending), new DataGridSort<int>(2, SortDirection.Descending)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(0, none);
        Assert.Equal(["r2", "r4", "r5", "r0", "r1", "r3"], folded);
        Assert.Equal(["r0", "r4", "r2", "r5", "r1", "r3"], scene.Order());
    }

    /// <summary>
    /// A value committed in a sorted column puts its row at its place; a press on a header while a cell edits commits first, and a
    /// value the column refuses keeps the order and the editing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sorted by Name rising.
    ///
    /// Steps:
    /// - Make (r5, 0) current; F2; type "z"; Enter; read the order. F2 on r2; type "zz"; press Age's header; read the signal and r2's
    ///   name. F2 on r1; type "bad"; press Name's header; read the signal and r1's name.
    ///
    /// Expected:
    /// - r5 last: r1, r2, r4, r0, r3, r5. [(2, Ascending)], and "zz". [(2, Ascending)] unchanged, and "B".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Commit_PlacesTheRowAgain_AndASortCommitsFirst()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Click(scene.Header(0));

        scene.MakeCurrent("r5", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("z");
        scene.Press(Key.Enter);
        string[] placed = scene.Order();
        scene.MakeCurrent("r2", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("zz");
        scene.Click(scene.Header(2));
        DataGridSort<int>[] sorted = [.. scene.Sort.Get()];
        scene.MakeCurrent("r1", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("bad");
        scene.Click(scene.Header(0));

        Assert.Equal(["r1", "r2", "r4", "r0", "r3", "r5"], placed);
        Assert.Equal([new DataGridSort<int>(2, SortDirection.Ascending)], sorted);
        Assert.Equal("zz", scene.Names["r2"]);
        Assert.Equal([new DataGridSort<int>(2, SortDirection.Ascending)], scene.Sort.Get());
        Assert.Equal("B", scene.Names["r1"]);
    }

    /// <summary>
    /// The column menu's "Clear sort" takes its column out of the sort and leaves the others; a column the app takes out of its list
    /// leaves the sort, and a column that only moves keeps it (the owner's decision on Issue #1822's comment 8088158030).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Sorted by Age, then Name.
    ///
    /// Steps:
    /// - Dispatch datagrid::ClearSort to Name's header; read the signal. Shift and press Name's header again; move Age to the end of
    ///   the columns; read the signal. Take Age out; read the signal and the order.
    ///
    /// Expected:
    /// - [(2, Ascending)]. [(2, Ascending), (0, Ascending)] unchanged. [(0, Ascending)], and the rows by Name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ClearSort_AndAColumnThatLeaves_UndoTheirSort()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.Click(scene.Header(2));
        scene.Click(scene.Header(0), KeyModifiers.Shift);

        _ = scene.Header(0).Dispatch(new DataGridActions.ClearSort());
        _ = scene.App.PumpAndSettle();
        DataGridSort<int>[] cleared = [.. scene.Sort.Get()];
        scene.Click(scene.Header(0), KeyModifiers.Shift);
        scene.Columns.Set([.. scene.Columns.Get().Where(column => column.Key != 2), scene.Columns.Get().First(column => column.Key == 2)]);
        _ = scene.App.PumpAndSettle();
        DataGridSort<int>[] moved = [.. scene.Sort.Get()];
        scene.Columns.Set([.. scene.Columns.Get().Where(column => column.Key != 2)]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new DataGridSort<int>(2, SortDirection.Ascending)], cleared);
        Assert.Equal([new DataGridSort<int>(2, SortDirection.Ascending), new DataGridSort<int>(0, SortDirection.Ascending)], moved);
        Assert.Equal([new DataGridSort<int>(0, SortDirection.Ascending)], scene.Sort.Get());
        Assert.Equal(["r5", "r1", "r2", "r4", "r0", "r3"], scene.Order());
    }

    /// <summary>
    /// The app's SortRows orders the rows in the grid's place, and an index it leaves out hides its row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A SortRows that returns the indexes from the last to the first but the second, and records the sort it is given.
    ///
    /// Steps:
    /// - Press Age's header; read the order and the sort SortRows was given.
    ///
    /// Expected:
    /// - r5, r4, r3, r2, r0; [(2, Ascending)].
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SortRows_OrdersTheRowsInTheGridsPlace()
    {
        DataGridSort<int>[] given = [];
        await using Scene scene = await Scene.StartAsync(
            (_, sort) =>
            {
                given = [.. sort];
                return [5, 4, 3, 2, 0];
            }
        );

        scene.Click(scene.Header(2));

        Assert.Equal(["r5", "r4", "r3", "r2", "r0"], scene.Order());
        Assert.Equal([new DataGridSort<int>(2, SortDirection.Ascending)], given);
    }

    /// <summary>
    /// A grid of a list signal sorts as the other does; while it sorts, an item the app inserts goes to its place, and when the sort
    /// is cleared the rows are in the list's order, with later splices following the list.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid over a list signal of the six rows.
    ///
    /// Steps:
    /// - Press Name's header; insert r6 (named "a") at the start of the list; read the order. Clear the sort with the signal; read
    ///   the order. Remove r0 from the list; read the order.
    ///
    /// Expected:
    /// - r5, r1, r6 (inserted first, so before r2 and r4 among the equal), r2, r4, r0, r3. r6, r0, r1, r2, r3, r4, r5. r6, r1, r2, r3,
    ///   r4, r5.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSignalGrid_SortsAndFollowsTheSplices()
    {
        await using Scene scene = await Scene.StartAsync(spliced: true);

        scene.Click(scene.Header(0));
        scene.Names["r6"] = "a";
        (scene.Ages["r6"], scene.Tags["r6"]) = (0, "t");
        scene.List!.Splice(0, 0, ["r6"]);
        _ = scene.App.PumpAndSettle();
        string[] sorted = scene.Order();
        scene.Sort.Set([]);
        _ = scene.App.PumpAndSettle();
        string[] unsorted = scene.Order();
        scene.List.Splice(1, 1, []);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["r5", "r1", "r6", "r2", "r4", "r0", "r3"], sorted);
        Assert.Equal(["r6", "r0", "r1", "r2", "r3", "r4", "r5"], unsorted);
        Assert.Equal(["r6", "r1", "r2", "r3", "r4", "r5"], scene.Order());
    }

    /// <summary>
    /// A sort and a filter of a data grid read no key of each item: the index of the keys is the one made for the items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid of the numbers 0 to 999, keyed by themselves, drawn; ten rows show. The grid counts the calls of its key function.
    ///
    /// Steps:
    /// - Sort falling, and draw; then leave the even numbers, and draw; then give other items, and draw.
    ///
    /// Expected:
    /// - Fewer than 200 calls for the sort and for the filter, those of the rows made; for the other items at least their number, and fewer than twice it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SortAndFilter_ReadNoKeyOfEachItem()
    {
        var items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 1_000)]);
        var sort = Signal.Create<IReadOnlyList<DataGridSort<int>>>([]);
        var condition = Signal.Create<Func<int, bool>?>(null);
        int calls = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            DataGrid(
                    items,
                    i =>
                    {
                        calls++;
                        return i;
                    },
                    Signal.Create<IReadOnlyList<IDataGridColumn<int, int>>>([
                        new DataGridColumn<int, int, int>(0, static () => Box().Height(20), static i => i, Signal.Create(ColumnWidth.Fixed(100))),
                    ]),
                    new SelectionModel<int>(SelectionMode.Single),
                    new DataGridOptions<int, int, int>
                    {
                        Sort = sort,
                        RowFilter = condition,
                        Cell = static cell => Row(cell.Content).Height(20),
                    }
                )
                .Width(200)
                .Height(200)
        );
        _ = app.PumpAndSettle();

        Assert.InRange(Calls(() => sort.Set([new DataGridSort<int>(0, SortDirection.Descending)])), 0, 199);
        Assert.InRange(Calls(() => condition.Set(static i => i % 2 == 0)), 0, 199);
        Assert.InRange(Calls(() => items.Set([.. Enumerable.Range(0, 1_000)])), 1_000, 1_999);

        int Calls(Action act)
        {
            calls = 0;
            act();
            _ = app.PumpAndSettle();
            return calls;
        }
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _markers = [];
        private readonly Dictionary<int, Element> _headers = [];

        public HeadlessApp App { get; private set; } = null!;

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Signal<IReadOnlyList<DataGridSort<int>>> Sort { get; } = Signal.Create<IReadOnlyList<DataGridSort<int>>>([]);

        public Dictionary<string, string> Names { get; } = [];

        public Dictionary<string, int> Ages { get; } = [];

        public Dictionary<string, string> Tags { get; } = [];

        public ListSignal<string, string>? List { get; private set; }

        public Signal<IReadOnlyList<IDataGridColumn<string, int>>> Columns { get; } = Signal.Create<IReadOnlyList<IDataGridColumn<string, int>>>([]);

        public static async Task<Scene> StartAsync(
            Func<IReadOnlyList<string>, IReadOnlyList<DataGridSort<int>>, IReadOnlyList<int>>? sortRows = null,
            bool spliced = false
        )
        {
            var scene = new Scene();
            string[] names = ["b", "B", "a", "c", "a", "A"];
            int[] ages = [3, 1, 2, 1, 3, 2];
            List<string> rows = [.. Enumerable.Range(0, 6).Select(i => $"r{i}")];
            for (int i = 0; i < rows.Count; i++)
            {
                (scene.Names[rows[i]], scene.Ages[rows[i]], scene.Tags[rows[i]]) = (names[i], ages[i], "t" + i);
            }

            scene.Columns.Set([
                new DataGridColumn<string, int, string>(0, () => scene.MakeHeader(0), row => scene.Names[row], Width())
                {
                    Commit = (row, value) =>
                    {
                        if (value == "bad")
                        {
                            return "Bad";
                        }

                        scene.Names[row] = value;
                        return null;
                    },
                },
                new TableColumn<string, int>(1, () => scene.MakeHeader(1), item => scene.MakeMarker(item.Get()), Width()),
                new DataGridColumn<string, int, int>(2, () => scene.MakeHeader(2), row => scene.Ages[row], Width()),
                new DataGridColumn<string, int, string>(3, () => scene.MakeHeader(3), row => scene.Tags[row], Width()) { CanSort = false },
                new DataGridColumn<string, int, string>(4, () => scene.MakeHeader(4), row => scene.Names[row], Width())
                {
                    Comparer = StringComparer.OrdinalIgnoreCase,
                },
            ]);
            var options = new DataGridOptions<string, string, int>
            {
                CurrentCell = scene.Current,
                Sort = scene.Sort,
                SortRows = sortRows,
            };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                var selection = new SelectionModel<string>(SelectionMode.Single);
                Element grid = spliced
                    ? DataGrid(scene.List = Signal.CreateList<string, string>([.. rows], s => s), scene.Columns, selection, options)
                    : DataGrid(Signal.Create<IReadOnlyList<string>>(rows), s => s, scene.Columns, selection, options);
                return Column(Box().Width(50).Height(20).Focusable(), grid.Width(800).Height(300));
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            _ = App.PumpAndSettle();
        }

        public void Click(Element element, KeyModifiers modifiers = KeyModifiers.None)
        {
            App.Pointer.Click(element, modifiers);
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

        // The rows the grid shows, from the top.
        public string[] Order() =>
            [
                .. _markers
                    .Where(pair => App.Tree.Nodes.IsAlive(pair.Value.Node))
                    .OrderBy(pair => App.AccessibilityOf(new Element(App.Tree, RowOf(pair.Key))).RowIndex)
                    .Select(pair => pair.Key),
            ];

        // A column's header cell: the nearest node with the role ColumnHeader above its content.
        public Element Header(int column)
        {
            for (NodeHandle at = _headers[column].Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.ColumnHeader })
                {
                    return new Element(App.Tree, at);
                }
            }
        }

        public SemanticsSortDirection SortOf(int column) => App.AccessibilityOf(Header(column)).SortDirection;

        private static Signal<ColumnWidth> Width() => Signal.Create(ColumnWidth.Fixed(90));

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

        private Element MakeHeader(int column) => _headers[column] = Box().Height(20).Width(10);

        private Element MakeMarker(string row) => _markers[row] = Box().Height(20);
    }
}
