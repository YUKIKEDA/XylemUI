using System.Globalization;
using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The height of the parts whose content scrolls, in a column (Issue #1988): each has 100 items of 20, more than the column holds.
/// </summary>
public sealed class PartsInAColumnTests
{
    private static readonly string[] Names = [.. Enumerable.Range(0, 100).Select(static i => i.ToString(CultureInfo.InvariantCulture))];

    /// <summary>
    /// In a column with a height, a part takes the height that is left, and its content scrolls; also when it grows from nothing.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 x 300 with a box 20 high and the part.
    ///
    /// Steps:
    /// - Read the part's height, and scroll what scrolls in it to its end. Do the same with FlexGrow(1) and FlexBasis(0).
    ///
    /// Expected:
    /// - 280 both times, and an offset above 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("ListBox")]
    [InlineData("GridView")]
    [InlineData("Tree")]
    [InlineData("ColumnView")]
    [InlineData("Table")]
    [InlineData("TreeTable")]
    [InlineData("DataGrid")]
    [InlineData("PropertyGrid")]
    [InlineData("PropertyGrid without the search")]
    [InlineData("EmojiPicker")]
    [InlineData("Transfer")]
    [InlineData("TabOverview")]
    [InlineData("NavigationView")]
    public async Task ColumnWithAHeight_ThePartTakesTheRest_AndScrolls(string part)
    {
        var seen = new List<string>();
        foreach (bool grows in new[] { false, true })
        {
            Element made = default;
            await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                made = Make(part, static () => { });
                if (grows)
                {
                    _ = made.FlexGrow(1).FlexBasis(0);
                }

                return Box(Column(Box().Height(20).FlexShrink(0), made).Width(400).Height(300));
            });
            _ = app.PumpAndSettle();

            float height = app.Tree.GetRect(made.Node).Height;
            ScrollState? scroll = ScrollsDown(app.Tree, made.Node);
            scroll?.ScrollTo(new Vector2(0, 100_000));
            _ = app.PumpAndSettle();
            seen.Add($"{height} {scroll?.Offset.Get().Y > 0}");
        }

        Assert.Equal(["280 True", "280 True"], seen);
    }

    /// <summary>
    /// In a column with a height, a navigation view with its items on top takes the height that is left, however tall its page is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 x 300 with a box 20 high and the view, whose page is 2,000 high.
    ///
    /// Steps:
    /// - Read the view's height.
    ///
    /// Expected:
    /// - 280.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnWithAHeight_ANavigationViewWithItemsOnTop_TakesTheRest()
    {
        Element made = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            made = Make("NavigationView with the items on top", static () => { });
            return Box(Column(Box().Height(20).FlexShrink(0), made).Width(400).Height(300));
        });
        _ = app.PumpAndSettle();

        Assert.Equal(280, app.Tree.GetRect(made.Node).Height);
    }

    /// <summary>
    /// In a column with no height, a table is as high as its content, and makes the rows that show once.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <remarks>
    /// Preconditions:
    /// - A column of 400 with no height, in a window 600 high, with the part.
    ///
    /// Steps:
    /// - Read the part's height and the cells it made.
    ///
    /// Expected:
    /// - 2,020: the header's 20 and the rows' 2,000; and 42 cells, one for each of the 29 rows under the header in the window and of the
    ///   13 that the cache of 250 after them reaches.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("Table")]
    [InlineData("TreeTable")]
    [InlineData("DataGrid")]
    public async Task ColumnWithNoHeight_ATableIsAsHighAsItsContent(string part)
    {
        Element made = default;
        int cells = 0;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            made = Make(part, () => cells++);
            return Row(Column(made).Width(400)).AlignItems(AlignItems.FlexStart);
        });
        _ = app.PumpAndSettle();

        Assert.Equal((2_020f, 42), (app.Tree.GetRect(made.Node).Height, cells));
    }

    private static Element Make(string part, Action cellMade)
    {
        Signal<IReadOnlyList<string>> items = Signal.Create<IReadOnlyList<string>>(Names);
        var selection = new SelectionModel<string>(SelectionMode.Single);
        Signal<IReadOnlyList<TableColumn<string, int>>> columns = Signal.Create<IReadOnlyList<TableColumn<string, int>>>([
            new(0, static () => Box().Height(20), _ => Cell(cellMade), Signal.Create(ColumnWidth.Fixed(100))),
        ]);
        IReadOnlySignal<IReadOnlyList<string>> none = Signal.Create<IReadOnlyList<string>>([]);
        Signal<IReadOnlySet<string>> set = Signal.Create<IReadOnlySet<string>>(new HashSet<string>());
        return part switch
        {
            "ListBox" => ListBox(items, Key, selection, static _ => Item()),
            "GridView" => GridView(items, Key, selection, static _ => Item(), new TileLayout { MinTileExtent = 100, TileExtent = 20 }),
            "Tree" => Tree(items, Key, _ => none, static _ => false, set, selection, Key, static _ => Item()),
            "ColumnView" => ColumnView(
                items,
                Key,
                _ => none,
                static _ => false,
                Signal.Create<IReadOnlyList<string>>([]),
                Key,
                static _ => Item(),
                new ColumnViewOptions<string> { ColumnWidth = 100 }
            ),
            "Table" => Table(items, Key, columns, selection),
            "TreeTable" => TreeTable(items, Key, _ => none, static _ => false, set, columns, selection, Key),
            "DataGrid" => DataGrid(items, Key, columns, selection),
            "PropertyGrid" => PropertyGrid(Properties(), static p => p.Name),
            "PropertyGrid without the search" => PropertyGrid(Properties(), static p => p.Name, new PropertyGridOptions { Search = false }),
            "EmojiPicker" => EmojiPicker(static _ => { }),
            "Transfer" => Transfer(items, Key, set, Key, static _ => Item(), static (_, press) => Button(Item(), press)),
            "TabOverview" => TabOverview(
                items,
                Key,
                Signal.Create("0"),
                Signal.Create(false),
                Key,
                static look => Box(look.Thumbnail),
                ListBox(items, Key, selection, static _ => Item())
            ),
            "NavigationView" => NavigationView(
                items,
                Key,
                _ => none,
                static _ => false,
                Signal.Create<string?>("0"),
                static _ => Item(),
                static _ => Box(),
                new NavigationViewOptions<string, string> { Mode = NavigationViewMode.Left }
            ),
            "NavigationView with the items on top" => NavigationView(
                Signal.Create<IReadOnlyList<string>>(["0"]),
                Key,
                _ => none,
                static _ => false,
                Signal.Create<string?>("0"),
                static _ => Item(),
                static _ => Box().Height(2_000),
                new NavigationViewOptions<string, string> { Mode = NavigationViewMode.Top }
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(part), part, null),
        };
    }

    private static Signal<IReadOnlyList<PropertyItem>> Properties() =>
        Signal.Create<IReadOnlyList<PropertyItem>>([.. Names.Select(static n => new PropertyItem(n, "All", Item))]);

    private static string Key(string name) => name;

    private static Element Item() => Box().Width(40).Height(20);

    private static Element Cell(Action made)
    {
        made();
        return Item();
    }

    // The first box at a node or under it that can scroll down.
    private static ScrollState? ScrollsDown(UiTree tree, Handle<UiNode> node)
    {
        if (tree.ScrollStateOf(node) is { } state && state.MaxOffset.Get().Y > 0)
        {
            return state;
        }

        for (Handle<UiNode> child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (ScrollsDown(tree, child) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
