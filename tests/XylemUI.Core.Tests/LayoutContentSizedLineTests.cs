using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// A flex container of one line whose main size comes from its items, in a definite space (Issue #1716): its items' minimums and
// maximums bound what they add to it, also for an item measured by a function, which does not apply them itself. The pages in
// Fixtures/XylemUI give Chrome's results for items with content.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutContentSizedLineTests(UiThreadFixture ui)
{
    /// <summary>
    /// A row in a start-aligned column takes the maximum width of its item measured by a function, with the item's margin.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 300 wide aligning its items at the start, holding a row with no width that holds one item: measured 100 × 10,
    ///   with a maximum width of 50 and a left margin of <paramref name="margin"/>.
    ///
    /// Steps:
    /// - Lay the column out at 300 × 100; read the row's and the item's widths.
    ///
    /// Expected:
    /// - The row is 50 + <paramref name="margin"/> wide and the item 50, as Chrome makes the same with a block item (the pages
    ///   flex_row_content_width_item_max_margin_0 and _20). Before Issue #1716 the row was 100 + <paramref name="margin"/>.
    /// </remarks>
    /// <param name="margin">The item's left margin.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(20f)]
    public void Row_ItemMeasuredUnderAMaximum_TakesTheMaximum(float margin) =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle row, NodeHandle item) = Scene(new LayoutStyle { MaxWidth = Length.Px(50), Margin = LeftMargin(margin) }, 100);
            Assert.Equal((50 + margin, 50f), (tree.GetRect(row).Width, tree.GetRect(item).Width));
        });

    /// <summary>
    /// A row in a start-aligned column takes the minimum width of its item measured by a function.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 300 wide aligning its items at the start, holding a row with no width that holds one item: measured 30 × 10,
    ///   with a minimum width of 80.
    ///
    /// Steps:
    /// - Lay the column out at 300 × 100; read the row's and the item's widths.
    ///
    /// Expected:
    /// - Both are 80, as Chrome makes the same with a block item (the page flex_row_content_width_item_min). This held before
    ///   Issue #1716 too, as the old sum took the larger of an item's base and its minimum.
    /// </remarks>
    [Fact]
    public void Row_ItemMeasuredUnderAMinimum_TakesTheMinimum() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle row, NodeHandle item) = Scene(new LayoutStyle { MinWidth = Length.Px(80) }, 30);
            Assert.Equal((80f, 80f), (tree.GetRect(row).Width, tree.GetRect(item).Width));
        });

    private static EdgeInsets<LengthPercentageAuto> LeftMargin(float margin) =>
        new(LengthPercentageAuto.Px(margin), LengthPercentageAuto.Px(0), LengthPercentageAuto.Px(0), LengthPercentageAuto.Px(0));

    private static (UiTree Tree, NodeHandle Row, NodeHandle Item) Scene(LayoutStyle itemStyle, float width)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(
            new LayoutStyle
            {
                Algorithm = new LayoutAlgorithm.Flex(
                    new FlexProps { Direction = FlexDirection.Column, AlignItems = new ItemAlignment(AlignItemsKeyword.FlexStart) }
                ),
            }
        );
        NodeHandle row = tree.CreateNode(new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
        tree.AppendChild(root, row);
        NodeHandle item = tree.CreateNode(itemStyle, (_, _) => new MeasureResult(new Size(width, 10), float.NaN));
        tree.AppendChild(row, item);
        LayOut(tree, root, 300, 100);
        return (tree, row, item);
    }
}
