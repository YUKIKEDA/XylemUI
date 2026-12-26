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

    /// <summary>
    /// A wrapping container breaks its lines at a definite main size; a main size from its content breaks them at its maximum,
    /// or not at all (CSS Flexbox §9.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - F as above, wrapping, with the styles of the case; absolute in the 800 x 600 window, or in a block 50 wide for the cases
    ///   that start with "block". The items' outer lengths are 100, -10, and -4: 86 in all.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome):
    /// - A definite main size of 86 (a height of 86, the insets top 0 and bottom 514, left 0 and right 714) or a maximum of 50
    ///   breaks the line after A: B and C start a second line at -10 and -20.
    /// - An automatic height, a maximum of 200, an inset on one side only, and fit-content keep one line: C at 80.
    /// - In a block, a keyword minimum (min-content) with a maximum of 200 keeps one line: C at 80. With a maximum of 50, F is
    ///   100 high, broken at 50: the keyword minimum is the content's height laid out within the maximum, its largest item
    ///   (Issue #1820).
    /// </remarks>
    [Theory]
    [InlineData("column max-height 200", 86, 80)]
    [InlineData("column max-height 50", 50, -20)]
    [InlineData("column height 86", 86, -20)]
    [InlineData("column top and bottom", 86, -20)]
    [InlineData("column top", 86, 80)]
    [InlineData("column height fit-content", 86, 80)]
    [InlineData("row left and right", 86, -20)]
    [InlineData("block column min-content max-height 200", 86, 80)]
    [InlineData("block column min-content max-height 50", 100, -20)]
    public void WrappingContainer_BreaksAtADefiniteSizeOrItsMaximum(string scene, float expectedLength, float expectedStartOfC) =>
        ui.Invoke(() =>
        {
            bool row = scene.StartsWith("row", StringComparison.Ordinal);
            bool inBlock = scene.StartsWith("block", StringComparison.Ordinal);
            LayoutStyle style = new()
            {
                Algorithm = new LayoutAlgorithm.Flex(
                    new FlexProps { Direction = row ? FlexDirection.Row : FlexDirection.Column, Wrap = FlexWrap.Wrap }
                ),
                Position = inBlock ? Position.Relative : Position.Absolute,
                Width = inBlock ? Length.Px(50) : Length.Auto,
            };
            style = scene switch
            {
                "column max-height 200" => style with { MaxHeight = Length.Px(200) },
                "column max-height 50" => style with { MaxHeight = Length.Px(50) },
                "column height 86" => style with { Height = Length.Px(86) },
                "column top and bottom" => style with
                {
                    Inset = new(LengthPercentageAuto.Auto, LengthPercentageAuto.Px(0), LengthPercentageAuto.Auto, LengthPercentageAuto.Px(514)),
                },
                "column top" => style with
                {
                    Inset = new(LengthPercentageAuto.Auto, LengthPercentageAuto.Px(0), LengthPercentageAuto.Auto, LengthPercentageAuto.Auto),
                },
                "column height fit-content" => style with { Height = Length.FitContent },
                "row left and right" => style with
                {
                    Inset = new(LengthPercentageAuto.Px(0), LengthPercentageAuto.Auto, LengthPercentageAuto.Px(714), LengthPercentageAuto.Auto),
                },
                "block column min-content max-height 200" => style with { MinHeight = Length.MinContent, MaxHeight = Length.Px(200) },
                "block column min-content max-height 50" => style with { MinHeight = Length.MinContent, MaxHeight = Length.Px(50) },
                _ => throw new ArgumentOutOfRangeException(nameof(scene), scene, null),
            };
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(inBlock ? new LayoutStyle() : Row());
            NodeHandle f = Box(tree, root, style);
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
            Assert.Equal(expectedStartOfC, row ? item.X : item.Y);
        });

    /// <summary>
    /// Inside an absolute box whose height comes from its content, a percentage height has no definite basis and is automatic; with
    /// both vertical insets the height is definite and the percentage resolves against it (CSS Sizing 3 §4.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: row, window 800 x 600. Its child F: absolute at the origin, a column, or a block for the case that says so; with
    ///   "insets", top 0 and bottom 400. F holds a box 10 x 100 and a box 10 wide with a height of 50%.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome):
    /// - Column and block with an automatic height: F is 100 high and the 50% box is 0 high.
    /// - Column with the insets: F is 200 high and the 50% box is 100 high.
    /// </remarks>
    [Theory]
    [InlineData("column", 100, 0)]
    [InlineData("block", 100, 0)]
    [InlineData("column insets", 200, 100)]
    public void PercentHeight_InAnAbsoluteBoxSizedByItsContent_IsAutomatic(string scene, float expectedHeight, float expectedPercentHeight) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Row());
            NodeHandle f = Box(
                tree,
                root,
                new LayoutStyle
                {
                    Algorithm = scene == "block" ? LayoutAlgorithm.Block.Instance : LayoutAlgorithm.Flex.Column,
                    Position = Position.Absolute,
                    Inset =
                        scene == "column insets"
                            ? new(LengthPercentageAuto.Auto, LengthPercentageAuto.Px(0), LengthPercentageAuto.Auto, LengthPercentageAuto.Px(400))
                            : default,
                }
            );
            Box(tree, f, Fixed(10, 100));
            NodeHandle percent = Box(tree, f, new LayoutStyle { Width = Length.Px(10), Height = Length.Percent(0.5f) });

            LayOut(tree, root, 800, 600);

            Assert.Equal(expectedHeight, tree.GetRect(f).Height);
            Assert.Equal(expectedPercentHeight, tree.GetRect(percent).Height);
        });

    // A box `length` long along the main axis with a start margin.
    private static LayoutStyle Long(bool row, float length, float start) =>
        row
            ? new LayoutStyle { Width = Length.Px(length), Margin = EdgeInsets.Margin(start, 0, 0, 0) }
            : new LayoutStyle { Height = Length.Px(length), Margin = EdgeInsets.Margin(0, start, 0, 0) };
}
