using System.Globalization;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// A wrapping flex container that is itself a flex item breaks its lines at the main size it was flexed to, even when that size is
// not definite (CSS Flexbox §9.8); a percentage of that size stays automatic. Blink lays the item out with the flexed size as a
// fixed block size whose initial size is indefinite (flex_layout_algorithm.cc, BuildSpaceForLayout; constraint_space.h, case 4 of
// the block sizes). The numbers are Chrome for Testing 160.0.8195.19's (Issue #1782).
[Collection(UiThreadGroup.Name)]
public sealed class LayoutNestedWrapTests(UiThreadFixture ui)
{
    /// <summary>
    /// A wrapping column inside a column breaks at its flexed height, whether or not the outer column's height is definite.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: a block, window 800 x 600. Its child W: a block 50 wide. In W, O: a wrapping column, with the style of the case.
    ///   In O, I: a wrapping column, with the style of the case. I holds three boxes that do not shrink, along the column: A 100
    ///   high; B 0 high with a top margin of -10; C with no height, a top margin of -10, a top padding of 5, and a bottom border of
    ///   1 (6 high). Their outer heights add up to 86.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome):
    /// - O and I have the height of the case: 86 with automatic heights, 60 with I's maximum of 60; with O 200 high, I is 86.
    /// - I is 50 wide and breaks after A: A at (0, 0), 25 x 100; B at (25, -10), 25 x 0; C at (25, -20), 25 x 6.
    /// </remarks>
    [Theory]
    [InlineData("automatic", 86, 86)]
    [InlineData("inner max-height 60", 60, 60)]
    [InlineData("outer height 200", 200, 86)]
    public void WrappingColumn_InAColumn_BreaksAtItsFlexedHeight(string scene, float expectedOuterHeight, float expectedInnerHeight) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle w = Box(tree, root, new LayoutStyle { Width = Length.Px(50) });
            NodeHandle outer = Box(tree, w, WrappingColumn() with { Height = scene == "outer height 200" ? Length.Px(200) : Length.Auto });
            NodeHandle inner = Box(
                tree,
                outer,
                WrappingColumn() with
                {
                    FlexShrink = 0,
                    MaxHeight = scene == "inner max-height 60" ? Length.Px(60) : Length.Auto,
                }
            );
            NodeHandle a = Box(tree, inner, new LayoutStyle { Height = Length.Px(100), FlexShrink = 0 });
            NodeHandle b = Box(
                tree,
                inner,
                new LayoutStyle
                {
                    Height = Length.Px(0),
                    Margin = EdgeInsets.Margin(0, -10, 0, 0),
                    FlexShrink = 0,
                }
            );
            NodeHandle c = Box(
                tree,
                inner,
                new LayoutStyle
                {
                    Margin = EdgeInsets.Margin(0, -10, 0, 0),
                    Padding = EdgeInsets.Px(0, 5, 0, 0),
                    Border = EdgeInsets.Px(0, 0, 0, 1),
                    FlexShrink = 0,
                }
            );

            LayOut(tree, root, 800, 600);

            Assert.Equal(expectedOuterHeight, tree.GetRect(outer).Height);
            Assert.Equal(new Rect(0, 0, 50, expectedInnerHeight), tree.GetRect(inner));
            Assert.Equal(new Rect(0, 0, 25, 100), tree.GetRect(a));
            Assert.Equal(new Rect(25, -10, 25, 0), tree.GetRect(b));
            Assert.Equal(new Rect(25, -20, 25, 6), tree.GetRect(c));
        });

    /// <summary>
    /// A wrapping column shrunk by its column's maximum breaks at the shrunk height, and a percentage height inside it, of a height
    /// that is not definite, is automatic (CSS Flexbox §9.8, CSS Sizing 3 §4.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: a block, window 800 x 600. Its child W: a block 50 wide. In W, O: a wrapping column; for the "shrunk" cases its
    ///   maximum height is 60. In O, I: a wrapping column; for the "shrunk" cases it shrinks and has a minimum height of 0, else it
    ///   does not shrink. I holds the boxes of the case, none of which shrink: "40" is a box 40 high, "50%" a box 10 wide with a
    ///   height of 50%, "100" a box 100 high.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome), the boxes' rectangles in I as x, y, width, height:
    /// - "shrunk 40 40": I is 60 high and breaks after the first box: (0, 0, 25, 40), (25, 0, 25, 40).
    /// - "shrunk 40 50% 40": I is 60 high; the 50% box is 0 high and stays on the first line, which is 30 wide (its 10 and half of
    ///   the 40 left over): (0, 0, 30, 40), (0, 40, 10, 0), (30, 0, 20, 40).
    /// - "100 50%": I is 100 high, on one line: (0, 0, 50, 100), (0, 100, 10, 0).
    /// </remarks>
    [Theory]
    [InlineData("shrunk 40 40", 60, new float[] { 0, 0, 25, 40, 25, 0, 25, 40 })]
    [InlineData("shrunk 40 50% 40", 60, new float[] { 0, 0, 30, 40, 0, 40, 10, 0, 30, 0, 20, 40 })]
    [InlineData("100 50%", 100, new float[] { 0, 0, 50, 100, 0, 100, 10, 0 })]
    public void WrappingColumn_ShrunkOrWithAPercentage_BreaksAtItsFlexedHeight(string scene, float expectedInnerHeight, float[] expectedRects) =>
        ui.Invoke(() =>
        {
            bool shrunk = scene.StartsWith("shrunk", StringComparison.Ordinal);
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle w = Box(tree, root, new LayoutStyle { Width = Length.Px(50) });
            NodeHandle outer = Box(tree, w, WrappingColumn() with { MaxHeight = shrunk ? Length.Px(60) : Length.Auto });
            NodeHandle inner = Box(
                tree,
                outer,
                WrappingColumn() with
                {
                    FlexShrink = shrunk ? 1 : 0,
                    MinHeight = shrunk ? Length.Px(0) : Length.Auto,
                }
            );
            string[] boxes = scene.Split(' ')[(shrunk ? 1 : 0)..];
            var handles = new NodeHandle[boxes.Length];
            for (int i = 0; i < boxes.Length; i++)
            {
                LayoutStyle style =
                    boxes[i] == "50%"
                        ? new LayoutStyle { Width = Length.Px(10), Height = Length.Percent(0.5f) }
                        : new LayoutStyle { Height = Length.Px(float.Parse(boxes[i], CultureInfo.InvariantCulture)) };
                handles[i] = Box(tree, inner, style with { FlexShrink = 0 });
            }

            LayOut(tree, root, 800, 600);

            Assert.Equal(new Rect(0, 0, 50, expectedInnerHeight), tree.GetRect(inner));
            Assert.Equal(expectedRects.Length / 4, handles.Length);
            for (int i = 0; i < handles.Length; i++)
            {
                var expected = new Rect(expectedRects[4 * i], expectedRects[(4 * i) + 1], expectedRects[(4 * i) + 2], expectedRects[(4 * i) + 3]);
                Assert.Equal(expected, tree.GetRect(handles[i]));
            }
        });

    /// <summary>
    /// A wrapping column with a definite flex basis breaks at its flexed height, which its automatic minimum raises, and a
    /// percentage height inside it resolves against that height (CSS Flexbox §9.8, the definite basis).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: a block, window 800 x 600. Its child W: a block 50 wide. In W, O: a wrapping column. In O, I: a wrapping column with
    ///   a flex basis of 40 that does not shrink. I holds a box 30 high, a box 30 high, and a box 10 wide with a height of 50%, none
    ///   of which shrink.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome):
    /// - I is 50 x 60 and breaks after the second box: (0, 0, 20, 30), (0, 30, 20, 30), and the 50% box at (20, 0), 10 x 30.
    /// </remarks>
    [Fact]
    public void WrappingColumn_WithADefiniteBasis_ResolvesAPercentageAgainstItsFlexedHeight() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle w = Box(tree, root, new LayoutStyle { Width = Length.Px(50) });
            NodeHandle outer = Box(tree, w, WrappingColumn());
            NodeHandle inner = Box(tree, outer, WrappingColumn() with { FlexBasis = Length.Px(40), FlexShrink = 0 });
            NodeHandle a = Box(tree, inner, new LayoutStyle { Height = Length.Px(30), FlexShrink = 0 });
            NodeHandle b = Box(tree, inner, new LayoutStyle { Height = Length.Px(30), FlexShrink = 0 });
            NodeHandle percent = Box(
                tree,
                inner,
                new LayoutStyle
                {
                    Width = Length.Px(10),
                    Height = Length.Percent(0.5f),
                    FlexShrink = 0,
                }
            );

            LayOut(tree, root, 800, 600);

            Assert.Equal(new Rect(0, 0, 50, 60), tree.GetRect(inner));
            Assert.Equal(new Rect(0, 0, 20, 30), tree.GetRect(a));
            Assert.Equal(new Rect(0, 30, 20, 30), tree.GetRect(b));
            Assert.Equal(new Rect(20, 0, 10, 30), tree.GetRect(percent));
        });

    /// <summary>
    /// A wrapping row inside an absolute row of automatic width breaks at the width it shrank to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: a block, window 800 x 600. Its child W: a block 300 wide and 40 high. In W, O: a wrapping row, absolute at W's
    ///   origin, with an automatic width and a maximum width of 50. In O, I: a wrapping row that shrinks, with a minimum width of 0.
    ///   I holds two boxes 30 x 10 that do not shrink.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome):
    /// - O and I are 50 x 20; I breaks after the first box: (0, 0, 30, 10), (0, 10, 30, 10).
    /// </remarks>
    [Fact]
    public void WrappingRow_InAnAbsoluteRowOfAutomaticWidth_BreaksAtItsShrunkWidth() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle w = Box(
                tree,
                root,
                new LayoutStyle
                {
                    Width = Length.Px(300),
                    Height = Length.Px(40),
                    Position = Position.Relative,
                }
            );
            NodeHandle outer = Box(
                tree,
                w,
                WrappingRow() with
                {
                    Position = Position.Absolute,
                    Inset = new(LengthPercentageAuto.Px(0), LengthPercentageAuto.Px(0), LengthPercentageAuto.Auto, LengthPercentageAuto.Auto),
                    MaxWidth = Length.Px(50),
                }
            );
            NodeHandle inner = Box(tree, outer, WrappingRow() with { MinWidth = Length.Px(0) });
            NodeHandle a = Box(tree, inner, Fixed(30, 10) with { FlexShrink = 0 });
            NodeHandle b = Box(tree, inner, Fixed(30, 10) with { FlexShrink = 0 });

            LayOut(tree, root, 800, 600);

            Assert.Equal(new Rect(0, 0, 50, 20), tree.GetRect(outer));
            Assert.Equal(new Rect(0, 0, 50, 20), tree.GetRect(inner));
            Assert.Equal(new Rect(0, 0, 30, 10), tree.GetRect(a));
            Assert.Equal(new Rect(0, 10, 30, 10), tree.GetRect(b));
        });

    /// <summary>
    /// A wrapping column of automatic height in a row is as high as its content, and keeps one line, when the row does not stretch
    /// it: its height comes from its own content, not from the row (CSS Flexbox §9.3, §9.4). Stretched, it breaks at the row's
    /// line height, as an imposed height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: a block, window 800 x 600. Its child W: a block 300 wide. In W, R: a row 300 wide that does not wrap, aligned as the
    ///   case says; for "flex-start, row 60 high" it is 60 high. In R, I: a wrapping column 50 wide that does not shrink, holding
    ///   the three boxes of WrappingColumn_InAColumn_BreaksAtItsFlexedHeight (A 100 high; B 0 high with a top margin of -10; C
    ///   6 high with a top margin of -10), none of which shrink. Their outer heights add up to 86.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected (Chrome for Testing 160.0.8195.19):
    /// - I is at (0, 0), 50 x 86, in every case.
    /// - "flex-start" and "flex-start, row 60 high": one line. A at (0, 0), 50 x 100; B at (0, 90), 50 x 0; C at (0, 80), 50 x 6.
    /// - "stretch": I breaks after A, as in a column. A at (0, 0), 25 x 100; B at (25, -10), 25 x 0; C at (25, -20), 25 x 6.
    /// </remarks>
    [Theory]
    [InlineData("flex-start")]
    [InlineData("flex-start, row 60 high")]
    [InlineData("stretch")]
    public void WrappingColumn_InARow_BreaksOnlyWhenStretched(string scene) =>
        ui.Invoke(() =>
        {
            bool stretch = scene == "stretch";
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle w = Box(tree, root, new LayoutStyle { Width = Length.Px(300) });
            NodeHandle row = Box(
                tree,
                w,
                new LayoutStyle
                {
                    Algorithm = new LayoutAlgorithm.Flex(
                        new FlexProps
                        {
                            Direction = FlexDirection.Row,
                            AlignItems = new ItemAlignment(stretch ? AlignItemsKeyword.Stretch : AlignItemsKeyword.FlexStart),
                        }
                    ),
                    Width = Length.Px(300),
                    Height = scene == "flex-start, row 60 high" ? Length.Px(60) : Length.Auto,
                }
            );
            NodeHandle inner = Box(tree, row, WrappingColumn() with { Width = Length.Px(50), FlexShrink = 0 });
            NodeHandle a = Box(tree, inner, new LayoutStyle { Height = Length.Px(100), FlexShrink = 0 });
            NodeHandle b = Box(
                tree,
                inner,
                new LayoutStyle
                {
                    Height = Length.Px(0),
                    Margin = EdgeInsets.Margin(0, -10, 0, 0),
                    FlexShrink = 0,
                }
            );
            NodeHandle c = Box(
                tree,
                inner,
                new LayoutStyle
                {
                    Margin = EdgeInsets.Margin(0, -10, 0, 0),
                    Padding = EdgeInsets.Px(0, 5, 0, 0),
                    Border = EdgeInsets.Px(0, 0, 0, 1),
                    FlexShrink = 0,
                }
            );

            LayOut(tree, root, 800, 600);

            Assert.Equal(new Rect(0, 0, 50, 86), tree.GetRect(inner));
            if (stretch)
            {
                Assert.Equal(new Rect(0, 0, 25, 100), tree.GetRect(a));
                Assert.Equal(new Rect(25, -10, 25, 0), tree.GetRect(b));
                Assert.Equal(new Rect(25, -20, 25, 6), tree.GetRect(c));
            }
            else
            {
                Assert.Equal(new Rect(0, 0, 50, 100), tree.GetRect(a));
                Assert.Equal(new Rect(0, 90, 50, 0), tree.GetRect(b));
                Assert.Equal(new Rect(0, 80, 50, 6), tree.GetRect(c));
            }
        });

    private static LayoutStyle WrappingColumn() =>
        new() { Algorithm = new LayoutAlgorithm.Flex(new FlexProps { Direction = FlexDirection.Column, Wrap = FlexWrap.Wrap }) };

    private static LayoutStyle WrappingRow() =>
        new() { Algorithm = new LayoutAlgorithm.Flex(new FlexProps { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap }) };
}
