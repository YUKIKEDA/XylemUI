using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// A flex container with no main size, absolutely positioned in a window of a definite size, takes its shrink-to-fit size: under
// an available space wider than its max-content size, that size (CSS Position §3.5.1 and css-flexbox §9.9.1). The numbers are
// Chrome for Testing 160.0.8195.19's, from the Taffy scene intrinsic_sizing_main_size_row_negative_margin_multiple_items placed
// in an 800 x 600 box (Issue #1333).
[Collection(UiThreadGroup.Name)]
public sealed class LayoutAbsoluteFlexFitTests(UiThreadFixture ui)
{
    /// <summary>
    /// Negative margins take an item's outer size below its padding and border, under a definite space as under max-content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: row, window 800 x 600. Its child F: flex, absolute at the origin, no size, a row or a column, wrapping or not, with the gap of the case.
    ///   F holds three boxes along its main axis: A 100 long; B 0 long with a start margin of -10; C with no size, a start margin
    ///   of -10, a start padding of 5, and an end border of 1 (6 long).
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome):
    /// - Without gaps F is 100 - 10 + 0 - 10 + 6 = 86 long; with a gap of 4 it is 94. A wrapping row is at least as long as its
    ///   longest item, A: 100.
    /// - C starts at 100 - 10 + 0 - 10 = 80 (88 with the gaps) and is 6 long.
    /// </remarks>
    [Theory]
    [InlineData(true, false, 0, 86, 80)]
    [InlineData(true, false, 4, 94, 88)]
    [InlineData(true, true, 0, 100, 80)]
    [InlineData(false, false, 0, 86, 80)]
    [InlineData(false, false, 4, 94, 88)]
    [InlineData(false, true, 0, 86, 80)]
    public void NegativeMargins_InADefiniteSpace_ShrinkTheContainerToItsContent(
        bool row,
        bool wrap,
        float gap,
        float expectedLength,
        float expectedStartOfC
    ) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Row());
            NodeHandle f = Box(
                tree,
                root,
                new LayoutStyle
                {
                    Algorithm = new LayoutAlgorithm.Flex(
                        new FlexProps
                        {
                            Direction = row ? FlexDirection.Row : FlexDirection.Column,
                            Wrap = wrap ? FlexWrap.Wrap : FlexWrap.NoWrap,
                            ColumnGap = LengthPercentage.Px(gap),
                            RowGap = LengthPercentage.Px(gap),
                        }
                    ),
                    Position = Position.Absolute,
                }
            );
            Box(tree, f, Long(row, 100, start: 0));
            Box(tree, f, Long(row, 0, start: -10));
            NodeHandle c = Box(
                tree,
                f,
                new LayoutStyle
                {
                    Margin = row ? EdgeInsets.Margin(-10, 0, 0, 0) : EdgeInsets.Margin(0, -10, 0, 0),
                    Padding = row ? EdgeInsets.Px(5, 0, 0, 0) : EdgeInsets.Px(0, 5, 0, 0),
                    Border = row ? EdgeInsets.Px(0, 0, 1, 0) : EdgeInsets.Px(0, 0, 0, 1),
                }
            );

            LayOut(tree, root, 800, 600);

            Rect container = tree.GetRect(f);
            Rect item = tree.GetRect(c);
            Assert.Equal(expectedLength, row ? container.Width : container.Height);
            Assert.Equal((expectedStartOfC, 6f), row ? (item.X, item.Width) : (item.Y, item.Height));
        });

    // A box `length` long along the main axis with a start margin.
    private static LayoutStyle Long(bool row, float length, float start) =>
        row
            ? new LayoutStyle { Width = Length.Px(length), Margin = EdgeInsets.Margin(start, 0, 0, 0) }
            : new LayoutStyle { Height = Length.Px(length), Margin = EdgeInsets.Margin(0, start, 0, 0) };
}
