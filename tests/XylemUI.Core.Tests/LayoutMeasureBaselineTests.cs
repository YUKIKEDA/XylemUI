using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// A measuring run writes nothing on the nodes but their measurement caches (design §2.4.1), also when the container aligns its
// items by their baselines (Issue #1161).
[Collection(UiThreadGroup.Name)]
public sealed class LayoutMeasureBaselineTests(UiThreadFixture ui)
{
    private static readonly LayoutStyle BaselineRow = new()
    {
        Algorithm = new LayoutAlgorithm.Flex(new FlexProps { AlignItems = new ItemAlignment(AlignItemsKeyword.Baseline) }),
    };

    private static readonly LayoutStyle BaselineGrid = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(
            new GridProps { Columns = [Track.Fr(1), Track.Fr(1)], AlignItems = new ItemAlignment(AlignItemsKeyword.Baseline) }
        ),
    };

    /// <summary>
    /// Measuring a row that aligns its items by their baselines leaves the items' rectangles and dirty flags as they were (Issue
    /// #1161).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 200 wide holding a row that aligns its items by their baselines; its two items grow, each as wide as it is given
    ///   and 10 wide at its content's size, with a baseline at 8. Laid out: each item is 100 wide. Then the second item is marked
    ///   dirty.
    ///
    /// Steps:
    /// - Measure the row under a max-content width.
    ///
    /// Expected:
    /// - The first item's rectangle is the same, and the second is still dirty.
    /// </remarks>
    [Fact]
    public void MeasuringABaselineRow_LeavesItsItemsAsTheyWere() =>
        ui.Invoke(() => MeasuringLeavesTheItems(BaselineRow, new LayoutStyle { FlexGrow = 1 }));

    /// <summary>
    /// Measuring a grid that aligns its items by their baselines leaves the items' rectangles and dirty flags as they were (Issue
    /// #1161).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 200 wide holding a grid of two 1fr columns that aligns its items by their baselines; its two items are each as
    ///   wide as they are given and 10 wide at their content's size, with a baseline at 8. Laid out: each item is 100 wide. Then the
    ///   second item is marked dirty.
    ///
    /// Steps:
    /// - Measure the grid under a max-content width.
    ///
    /// Expected:
    /// - The first item's rectangle is the same, and the second is still dirty.
    /// </remarks>
    [Fact]
    public void MeasuringABaselineGrid_LeavesItsItemsAsTheyWere() => ui.Invoke(() => MeasuringLeavesTheItems(BaselineGrid, new LayoutStyle()));

    private static void MeasuringLeavesTheItems(LayoutStyle container, LayoutStyle item)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(Column());
        NodeHandle box = Box(tree, root, container);
        NodeHandle first = Item(tree, box, item);
        NodeHandle second = Item(tree, box, item);
        LayOut(tree, root, 200, 100);
        Rect before = tree.GetRect(first);
        Assert.Equal(100, before.Width);
        Invalidation.Invalidate(tree, second, ChangeKind.TextContent);

        var measuring = new LayoutInput(
            OptionalSize.None,
            true,
            true,
            new OptionalSize(200, 100),
            new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MaxContent),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );
        _ = LayoutEngine.LayoutChild(tree, box, in measuring, commit: false);

        Assert.Equal((before, false), (tree.GetRect(first), IsLayoutClean(tree, second)));
    }

    // An item as wide as its known width or its definite space, 10 at its content's size, 20 high, with a baseline at 8.
    private static NodeHandle Item(UiTree tree, NodeHandle parent, LayoutStyle style)
    {
        NodeHandle node = tree.CreateNode(style, static (known, available) =>
            new MeasureResult(new Size(Maybe.Or(known.Width, available.Width.IsDefinite ? available.Width.Value : 10), 20), 8)
        );
        tree.AppendChild(parent, node);
        return node;
    }
}
