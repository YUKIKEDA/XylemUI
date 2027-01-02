using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// Where a data grid stays when a sort or a filter orders its rows again (the owner's decision on Issue #1822's comment 8287837275,
// design §13.1, "並べ替えの公開の形"), rows DG1b and DG1c, over a headless window of 800 × 600. The grid is 800 × 300 under a
// focusable 50 × 20 box; its rows are "r0" to "r99", 20 high, under headers 20 high, so that 14 rows show; each column is 90 wide.
// The columns, by key: 0 Name (text, editable), 1 a column that only shows a box the scene makes, to find the rows by, 2 Index (the
// row's number), and 3 Reverse (99 less the number), whose rising sort turns the rows around. The cells and editors hold text, so
// the tests are here and not in XylemUI.Primitives.Tests (testing rule).
public sealed class DataGridSortPlaceTests
{
    /// <summary>
    /// A sort keeps the grid's scroll position, at the top, in the middle, and at the end: the rows inside change, and the grid does
    /// not follow the row that was at the top.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, unsorted, scrolled to the offset.
    ///
    /// Steps:
    /// - Read the place of the row at the top. Press Reverse's header; read the offset and the place of the row now at that index.
    ///
    /// Expected:
    /// - The offset as before; the row 99 less the top's number at the top's place.
    /// </remarks>
    /// <param name="offset">The offset before the sort: the top, the middle, the end (100 × 20 less the 280 of the rows' room).</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(800)]
    [InlineData(1720)]
    public async Task Sort_KeepsTheScrollPosition_AtTheTopMiddleAndEnd(int offset)
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollTo(offset);
        int top = offset / 20;
        float place = scene.PlaceOf($"r{top}");

        scene.Click(scene.Header(3));

        Assert.Equal(offset, scene.Offset);
        Assert.Equal(place, scene.PlaceOf($"r{99 - top}"));
    }

    /// <summary>
    /// After a sort, the current cell is at the same row number and column, on the row that came there, and the focus in the rows goes
    /// with it, whether the row is in view or scrolled out, with no scroll; the focus elsewhere stays there. The selection stays with
    /// its row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, unsorted.
    ///
    /// Steps:
    /// - Scroll to 400 (rows 20 to 33); select r25 and make (r25, 2) current with the focus; the app sorts by Reverse; read the
    ///   current cell, the focus, the offset, and the selection.
    /// - Again: (r2, 2) current with the focus, then scrolled to 1000; sort; read the current cell, the focus, and the offset.
    /// - Again: (r25, 2) current at 400, the focus on the box before the grid; sort; read the current cell and the focus.
    ///
    /// Expected:
    /// - (r74, 2), r74's row focused, 400, r25 selected.
    /// - (r97, 2), r97's row focused, 1000.
    /// - (r74, 2), the box before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sort_KeepsTheCurrentCellAtItsRowNumber_InViewOrOut()
    {
        DataGridSortPlace inView;
        await using (Scene scene = await Scene.StartAsync())
        {
            scene.ScrollTo(400);
            scene.Selection.ReplaceWith("r25");
            scene.MakeCurrent("r25", 2);
            scene.SortByReverse();
            inView = scene.Read("r74");
            Assert.True(scene.Selection.IsSelected("r25"));
        }

        DataGridSortPlace outOfView;
        await using (Scene scene = await Scene.StartAsync())
        {
            scene.MakeCurrent("r2", 2);
            scene.ScrollTo(1000);
            scene.SortByReverse();
            outOfView = scene.Read("r97");
        }

        DataGridSortPlace unfocused;
        await using (Scene scene = await Scene.StartAsync())
        {
            scene.ScrollTo(400);
            scene.MakeCurrent("r25", 2);
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.PumpAndSettle();
            scene.SortByReverse();
            unfocused = scene.Read("r74");
            Assert.Equal(scene.Before.Node, scene.App.Tree.MainWindow.Focus.Focused);
        }

        Assert.Equal(new DataGridSortPlace(new DataGridCellKey<string, int>("r74", 2), true, 400), inView);
        Assert.Equal(new DataGridSortPlace(new DataGridCellKey<string, int>("r97", 2), true, 1000), outOfView);
        Assert.Equal(new DataGridSortPlace(new DataGridCellKey<string, int>("r74", 2), false, 400), unfocused);
    }

    /// <summary>
    /// A press on a header while a cell edits commits the editing first, and the current cell then stays at its row number.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, unsorted, scrolled to 400.
    ///
    /// Steps:
    /// - Make (r25, 0) current; F2; type "zz"; press Reverse's header; read r25's name, the current cell, and the offset.
    ///
    /// Expected:
    /// - "zz"; (r74, 0); 400.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sort_CommitsTheEditingFirst_ThenKeepsTheCurrentCellAtItsRowNumber()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollTo(400);
        scene.MakeCurrent("r25", 0);
        scene.Press(Key.F2);
        scene.ReplaceText("zz");

        scene.Click(scene.Header(3));

        Assert.Equal("zz", scene.Names["r25"]);
        Assert.Equal(new DataGridCellKey<string, int>("r74", 0), scene.Current.Get());
        Assert.Equal(400, scene.Offset);
    }

    /// <summary>
    /// A filter the app writes keeps the grid's scroll position as a sort does, and the current cell at the same row number and column,
    /// on the row that came there, with the focus; the selected row that still shows stays selected.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The grid, unsorted and not filtered.
    ///
    /// Steps:
    /// - Scroll to 400 (rows 20 to 33); select r25 and make (r25, 2) current with the focus; the app writes a filter that hides the
    ///   Index texts "0" to "9"; read the current cell, the focus, the offset, and the selection.
    ///
    /// Expected:
    /// - (r35, 2), r35's row focused, 400, r25 selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Filter_KeepsTheScrollPosition_AndTheCurrentCellAtItsRowNumber()
    {
        await using Scene scene = await Scene.StartAsync();
        scene.ScrollTo(400);
        scene.Selection.ReplaceWith("r25");
        scene.MakeCurrent("r25", 2);

        scene.Filter.Set([new DataGridFilter<int>(2, new HashSet<string>(Enumerable.Range(0, 10).Select(i => $"{i}"), StringComparer.Ordinal))]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DataGridSortPlace(new DataGridCellKey<string, int>("r35", 2), true, 400), scene.Read("r35"));
        Assert.True(scene.Selection.IsSelected("r25"));
    }

    // The current cell after a sort, whether the row the test expects holds the focus, and the offset.
    private readonly record struct DataGridSortPlace(DataGridCellKey<string, int>? Current, bool Focused, float Offset);

    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<string, Element> _markers = [];
        private readonly Dictionary<int, Element> _headers = [];
        private Element _grid;

        public HeadlessApp App { get; private set; } = null!;

        public Element Before { get; private set; }

        public Signal<DataGridCellKey<string, int>?> Current { get; } = Signal.Create<DataGridCellKey<string, int>?>(null);

        public Signal<IReadOnlyList<DataGridSort<int>>> Sort { get; } = Signal.Create<IReadOnlyList<DataGridSort<int>>>([]);

        public Signal<IReadOnlyList<DataGridFilter<int>>> Filter { get; } = Signal.Create<IReadOnlyList<DataGridFilter<int>>>([]);

        public SelectionModel<string> Selection { get; } = new(SelectionMode.Single);

        public Dictionary<string, string> Names { get; } = [];

        public float Offset => ScrollOf(_grid.Node)!.OffsetValue.Y;

        public static async Task<Scene> StartAsync()
        {
            var scene = new Scene();
            List<string> rows = [.. Enumerable.Range(0, 100).Select(i => $"r{i}")];
            foreach (string row in rows)
            {
                scene.Names[row] = "n" + row;
            }

            IReadOnlyList<IDataGridColumn<string, int>> columns =
            [
                new DataGridColumn<string, int, string>(0, () => scene.MakeHeader(0), row => scene.Names[row], Width())
                {
                    Commit = (row, value) =>
                    {
                        scene.Names[row] = value;
                        return null;
                    },
                },
                new TableColumn<string, int>(1, () => scene.MakeHeader(1), item => scene.MakeMarker(item.Get()), Width()),
                new DataGridColumn<string, int, int>(2, () => scene.MakeHeader(2), Number, Width()),
                new DataGridColumn<string, int, int>(3, () => scene.MakeHeader(3), row => 99 - Number(row), Width()),
            ];
            var options = new DataGridOptions<string, string, int>
            {
                CurrentCell = scene.Current,
                Sort = scene.Sort,
                Filter = scene.Filter,
            };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                scene._grid = DataGrid(Signal.Create<IReadOnlyList<string>>(rows), s => s, Signal.Create(columns), scene.Selection, options)
                    .Width(800)
                    .Height(300);
                return Column(scene.Before, scene._grid);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        public void ScrollTo(float y)
        {
            ScrollOf(_grid.Node)!.ScrollTo(new Vector2(0, y));
            _ = App.PumpAndSettle();
        }

        public void SortByReverse()
        {
            Sort.Set([new DataGridSort<int>(3, SortDirection.Ascending)]);
            _ = App.PumpAndSettle();
        }

        // The current cell, whether the row's node holds the focus, and the offset.
        public DataGridSortPlace Read(string focused) => new(Current.Get(), App.Tree.MainWindow.Focus.Focused == RowOf(focused), Offset);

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

        // The top of a made row's marker in the window.
        public float PlaceOf(string row) => App.Tree.WindowBoxOf(_markers[row].Node).Y;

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

        private static int Number(string row) => int.Parse(row.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture);

        private static Signal<ColumnWidth> Width() => Signal.Create(ColumnWidth.Fixed(90));

        // A row's node: the nearest node with the role Row above its marker; none when the row is not made.
        private NodeHandle RowOf(string row)
        {
            if (!_markers.TryGetValue(row, out Element marker) || !App.Tree.Nodes.IsAlive(marker.Node))
            {
                return default;
            }

            for (NodeHandle at = marker.Node; ; at = App.Tree.Nodes.GetRef(at).Parent)
            {
                if (App.AccessibilityTree().Find(at) is { Role: SemanticsRole.Row })
                {
                    return at;
                }
            }
        }

        // The first node under a node, depth first, that scrolls: the grid's rows.
        private ScrollState? ScrollOf(NodeHandle node)
        {
            if (App.Tree.ScrollStateOf(node) is { } state)
            {
                return state;
            }

            for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                if (ScrollOf(child) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        private Element MakeHeader(int column) => _headers[column] = Box().Height(20).Width(10);

        private Element MakeMarker(string row) => _markers[row] = Box().Height(20);
    }
}
