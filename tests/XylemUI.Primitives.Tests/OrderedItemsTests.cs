using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The rows of a data grid as it orders them, which know their keys (design §13.1, "画面を止めない並べ替えと絞り込み").
public sealed class OrderedItemsTests
{
    private static readonly string[] Asked = ["a", "b", "c", "d", "x"];

    /// <summary>
    /// The items in an order give the item, the key, and the index of each key, and none for an item left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items a, b, c, and d, whose keys are themselves.
    ///
    /// Steps:
    /// - Make them in their own order, and in the order d, b. Read the items, the keys, and the index of each key and of x.
    ///
    /// Expected:
    /// - a b c d at 0 to 3; d and b at 0 and 1. No index, -1, for x, and in the second for a and c.
    /// </remarks>
    [Fact]
    public void Make_GivesTheItemsAndTheirIndices()
    {
        string[] items = ["a", "b", "c", "d"];
        var maker = new OrderedItems<string, string>.Maker(static i => i);

        OrderedItems<string, string> own = maker.Make(items, 0, null);
        OrderedItems<string, string> some = maker.Make(items, 0, [3, 1]);

        Assert.Equal(["a 0", "b 1", "c 2", "d 3", "x -1"], Read(own));
        Assert.Equal(["a", "b", "c", "d"], own);
        Assert.Equal(["a", "b", "c", "d"], Enumerable.Range(0, own.Count).Select(own.KeyAt));
        Assert.Equal(["a -1", "b 1", "c -1", "d 0", "x -1"], Read(some));
        Assert.Equal(["d", "b"], some);
        Assert.Equal(["d", "b"], Enumerable.Range(0, some.Count).Select(some.KeyAt));

        static string[] Read(OrderedItems<string, string> list) =>
            [
                .. Asked.Select(key =>
                {
                    bool found = list.TryIndexOf(key, out int index);
                    Assert.Equal(index >= 0, found);
                    return $"{key} {index}";
                }),
            ];
    }

    /// <summary>
    /// The items in their own order are the same list until the items or their version change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two arrays of the items a and b.
    ///
    /// Steps:
    /// - Make the first twice at version 1, with another order between; then at version 2; then the second array.
    ///
    /// Expected:
    /// - The first two are the same list; the others are each another.
    /// </remarks>
    [Fact]
    public void Make_OwnOrder_IsTheSameListUntilTheItemsChange()
    {
        string[] first = ["a", "b"];
        string[] second = ["a", "b"];
        var maker = new OrderedItems<string, string>.Maker(static i => i);

        OrderedItems<string, string> made = maker.Make(first, 1, null);
        _ = maker.Make(first, 1, [1, 0]);

        Assert.Same(made, maker.Make(first, 1, null));
        OrderedItems<string, string> later = maker.Make(first, 2, null);
        Assert.NotSame(made, later);
        Assert.NotSame(later, maker.Make(second, 2, null));
    }

    /// <summary>
    /// A key that comes twice, among the items or because an order has an item twice, throws and names the key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The items a and a; the items a and b.
    ///
    /// Steps:
    /// - Make the first in their own order, and the second in the order b, b.
    ///
    /// Expected:
    /// - Each throws InvalidOperationException: the key 'a', and the key 'b', comes twice.
    /// </remarks>
    [Fact]
    public void Make_KeyTwice_Throws()
    {
        var maker = new OrderedItems<string, string>.Maker(static i => i);

        InvalidOperationException items = Assert.Throws<InvalidOperationException>(() => maker.Make(["a", "a"], 0, null));
        InvalidOperationException order = Assert.Throws<InvalidOperationException>(() => maker.Make(["a", "b"], 0, [1, 1]));

        Assert.Contains("the key 'a' comes twice", items.Message, StringComparison.Ordinal);
        Assert.Contains("the key 'b' comes twice", order.Message, StringComparison.Ordinal);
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
    public async Task DataGrid_SortAndFilter_ReadNoKeyOfEachItem()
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
}
