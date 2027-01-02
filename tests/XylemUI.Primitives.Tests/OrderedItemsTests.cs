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
}
