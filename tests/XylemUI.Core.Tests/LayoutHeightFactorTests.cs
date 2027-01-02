using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The height factor of the layout style (row L14, design §3.2): the height that comes from the content is multiplied by it, in
// the layout and in the measurements, with no clipping and the children where the algorithm placed them. The expected heights
// are the content's height times the factor; the expected children's places are those of the same tree at the factor 1.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutHeightFactorTests(UiThreadFixture ui)
{
    /// <summary>
    /// A new style's factor is 1, and a factor of 1 lays the tree out as a style without one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 200 holding a box (block) with a leaf of 100 x 80, and a leaf of 100 x 10 after the box.
    ///
    /// Steps:
    /// - Read a new style's factor; lay the tree out with the box's style as made, then with the factor written as 1.
    ///
    /// Expected:
    /// - The factor is 1; both layouts give the box 80 high and the next leaf at y 80.
    /// </remarks>
    [Fact]
    public void HeightFactor_Default_IsOneAndChangesNothing() =>
        ui.Invoke(() =>
        {
            Assert.Equal(1f, new LayoutStyle().HeightFactor);
            foreach (bool written in (bool[])[false, true])
            {
                var tree = new UiTree();
                (NodeHandle body, _, NodeHandle next) = Section(tree, written ? new LayoutStyle { HeightFactor = 1 } : new LayoutStyle());
                Assert.Equal(80, tree.GetRect(body).Height);
                Assert.Equal(80, tree.GetRect(next).Y);
            }
        });

    /// <summary>
    /// The factor multiplies the height the content gives; 0 gives a height of 0. The content keeps the place it has at 1: it is
    /// not clipped, and it starts at the box's top.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 200 holding a box (block) with a leaf of 100 x 80, and a leaf of 100 x 10 after the box.
    /// - The factors 0, 0.25, 0.5, and 0.999.
    ///
    /// Steps:
    /// - Lay the tree out with the box's factor; lay the same tree out at the factor 1 for the reference.
    ///
    /// Expected:
    /// - The box is 80 times the factor high and the next leaf starts there; the box's width is that of the reference.
    /// - The box's leaf has the reference's rectangle: at the box's top, 80 high, past the box's bottom.
    /// </remarks>
    /// <param name="factor">The factor.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.25f)]
    [InlineData(0.5f)]
    [InlineData(0.999f)]
    public void HeightFactor_OnABlock_ScalesTheContentHeightAndKeepsTheContent(float factor) =>
        ui.Invoke(() =>
        {
            var reference = new UiTree();
            (NodeHandle referenceBody, NodeHandle referenceContent, _) = Section(reference, new LayoutStyle());
            var tree = new UiTree();
            (NodeHandle body, NodeHandle content, NodeHandle next) = Section(tree, new LayoutStyle { HeightFactor = factor });

            Assert.Equal(80 * factor, tree.GetRect(body).Height);
            Assert.Equal(reference.GetRect(referenceBody).Width, tree.GetRect(body).Width);
            Assert.Equal(80 * factor, tree.GetRect(next).Y);
            Assert.Equal(reference.GetRect(referenceContent), tree.GetRect(content));
            Assert.Equal(0, tree.GetRect(content).Y);
        });

    /// <summary>
    /// A flex column with a factor lays its children out as at 1: the parent's height, given from the scaled measurement, does not
    /// shrink them, and the factor is applied once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 200 holding a box that is a flex column (flex shrink 1 on its children) with two leaves of 100 x 40,
    ///   and a leaf of 100 x 10 after the box. The factor 0.5.
    ///
    /// Steps:
    /// - Lay the tree out. Measure the box alone (a measuring run, 100 wide, the height max-content), as the column measures it
    ///   before it lays it out.
    ///
    /// Expected:
    /// - The box is 40 high (80 × 0.5, not 80 × 0.25) and the next leaf is at y 40.
    /// - The measured height is 40 too: the height the column measured is the height the layout gave.
    /// - The box's leaves are 40 high, at y 0 and 40.
    /// </remarks>
    [Fact]
    public void HeightFactor_OnAColumnInAColumn_KeepsTheChildrenAndScalesOnce() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle body = Box(tree, root, Column() with { HeightFactor = 0.5f });
            NodeHandle first = Leaf(tree, body, 100, 40);
            NodeHandle second = Leaf(tree, body, 100, 40);
            NodeHandle next = Leaf(tree, root, 100, 10);
            LayOut(tree, root, 100, 200);

            Assert.Equal(40, tree.GetRect(body).Height);
            Assert.Equal(40, tree.GetRect(next).Y);
            var measuring = new LayoutInput(
                new OptionalSize(100, float.NaN),
                true,
                false,
                new OptionalSize(100, 200),
                new AvailableSize(AvailableSpace.Definite(100), AvailableSpace.MaxContent),
                SizingMode.InherentSize,
                RequestedAxis.Vertical
            );
            Assert.Equal(40, LayoutEngine.LayoutChild(tree, body, in measuring, commit: false).Height);
            Assert.Equal(new Rect(0, 0, 100, 40), tree.GetRect(first));
            Assert.Equal(new Rect(0, 40, 100, 40), tree.GetRect(second));
        });

    /// <summary>
    /// The min-content and the max-content measurements of the height are multiplied too (Flutter's computeMinIntrinsicHeight and
    /// computeMaxIntrinsicHeight).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 200 holding a wrapper column whose height is min-content (one case) or max-content (the other), which
    ///   holds a box (block) with a leaf of 100 x 80. The factor 0.25.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected:
    /// - The wrapper, whose height is the box's measured height, is 20 high; the box is 20 high.
    /// </remarks>
    /// <param name="maxContent">Whether the wrapper's height is max-content rather than min-content.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeightFactor_InAContentMeasurement_ScalesTheMeasuredHeight(bool maxContent) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle wrapper = Box(tree, root, Column() with { Height = maxContent ? Length.MaxContent : Length.MinContent });
            NodeHandle body = Box(tree, wrapper, new LayoutStyle { HeightFactor = 0.25f });
            _ = Leaf(tree, body, 100, 80);
            LayOut(tree, root, 100, 200);

            Assert.Equal(20, tree.GetRect(wrapper).Height);
            Assert.Equal(20, tree.GetRect(body).Height);
        });

    /// <summary>
    /// The node's own minimum, maximum, and fixed height win over the factor, which applies only to a height from the content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 200 holding a box (block) with a leaf of 100 x 80.
    /// - Cases: a minimum of 30 at the factor 0; a maximum of 20 at 0.5; a fixed height of 50 at 0.5; a minimum of 10 at 0.5; a
    ///   minimum of 30 and a maximum of 20 at 0.5; a height of 25 % of the column's 200 at 0.5.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected:
    /// - The box is 30 (the minimum over 0), 10 (the content laid out within the maximum, 20, times 0.5), 50 (the fixed height),
    ///   40 (80 × 0.5 over the minimum), 30 (the minimum wins over the maximum, as design §3.2's min / max), and 50 (the
    ///   percentage of a definite height).
    /// </remarks>
    [Fact]
    public void HeightFactor_WithTheNodesOwnLimits_TheLimitsWin() =>
        ui.Invoke(() =>
        {
            Assert.Equal(30, BodyHeight(new LayoutStyle { MinHeight = Length.Px(30), HeightFactor = 0 }));
            Assert.Equal(10, BodyHeight(new LayoutStyle { MaxHeight = Length.Px(20), HeightFactor = 0.5f }));
            Assert.Equal(50, BodyHeight(new LayoutStyle { Height = Length.Px(50), HeightFactor = 0.5f }));
            Assert.Equal(40, BodyHeight(new LayoutStyle { MinHeight = Length.Px(10), HeightFactor = 0.5f }));
            Assert.Equal(
                30,
                BodyHeight(
                    new LayoutStyle
                    {
                        MinHeight = Length.Px(30),
                        MaxHeight = Length.Px(20),
                        HeightFactor = 0.5f,
                    }
                )
            );
            Assert.Equal(50, BodyHeight(new LayoutStyle { Height = Length.Percent(0.25f), HeightFactor = 0.5f }));

            static float BodyHeight(LayoutStyle style)
            {
                var tree = new UiTree();
                (NodeHandle body, _, _) = Section(tree, style);
                return tree.GetRect(body).Height;
            }
        });

    /// <summary>
    /// The content is laid out within the node's own maximum, and the factor scales that height: a box whose maximum is below its
    /// content opens over the whole range of the factor, and meets the layout at 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 400 holding a box (block, maximum height 50) with a leaf of 100 x 300; the factors 0.25, 0.5, 0.999,
    ///   and 1.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected:
    /// - The box is 50 times the factor high (not the least of 300 times the factor and 50).
    /// </remarks>
    /// <param name="factor">The factor.</param>
    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.5f)]
    [InlineData(0.999f)]
    [InlineData(1f)]
    public void HeightFactor_UnderTheNodesMaximum_ScalesTheHeightWithinIt(float factor) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle body = Box(tree, root, new LayoutStyle { MaxHeight = Length.Px(50), HeightFactor = factor });
            _ = Leaf(tree, body, 100, 300);
            LayOut(tree, root, 100, 400);

            Assert.Equal(50 * factor, tree.GetRect(body).Height);
        });

    /// <summary>
    /// The content is laid out within the node's own limits at every factor, so the children do not move between a factor just
    /// below 1 and 1: a column whose maximum shrinks its children, and a column whose minimum grows its child.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 400 holding a box that is a flex column. In one case its maximum height is 50 and it holds two leaves of
    ///   100 x 40 that shrink to nothing (minimum height 0); in the other its minimum height is 100 and it holds one leaf of
    ///   100 x 40 with flex grow 1.
    ///
    /// Steps:
    /// - Lay the tree out at the factors 0.999 and 1.
    ///
    /// Expected:
    /// - The shrinking leaves are 25 high, at y 0 and 25, at both factors; the box is 49.95 and 50 high.
    /// - The growing leaf is 100 high at both factors; the box is 100 high at both (the minimum wins over 100 × 0.999).
    /// </remarks>
    [Fact]
    public void HeightFactor_JustBelowOne_LaysTheChildrenOutAsAtOne() =>
        ui.Invoke(() =>
        {
            foreach (float factor in (ReadOnlySpan<float>)[0.999f, 1f])
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Column());
                NodeHandle shrinking = Box(tree, root, Column() with { MaxHeight = Length.Px(50), HeightFactor = factor });
                NodeHandle first = Leaf(tree, shrinking, 100, 40, new LayoutStyle { MinHeight = Length.Px(0) });
                NodeHandle second = Leaf(tree, shrinking, 100, 40, new LayoutStyle { MinHeight = Length.Px(0) });
                NodeHandle growing = Box(tree, root, Column() with { MinHeight = Length.Px(100), HeightFactor = factor });
                NodeHandle grown = Leaf(tree, growing, 100, 40, new LayoutStyle { FlexGrow = 1 });
                LayOut(tree, root, 100, 400);

                Assert.Equal(50 * factor, tree.GetRect(shrinking).Height);
                Assert.Equal(new Rect(0, 0, 100, 25), tree.GetRect(first));
                Assert.Equal(new Rect(0, 25, 100, 25), tree.GetRect(second));
                Assert.Equal(100, tree.GetRect(growing).Height);
                Assert.Equal(new Rect(0, 0, 100, 100), tree.GetRect(grown));
            }
        });

    /// <summary>
    /// A scaled height is never less than the box's padding and border, as every box's height, whatever the parent: a part that
    /// closes to 0 puts its padding on a box inside.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (block, padding 10 and border 5 on every side) with a leaf of 100 x 80, inside a column 100 wide in one case and a
    ///   block 100 wide in the other.
    ///
    /// Steps:
    /// - Lay each tree out in a window of 100 x 200 at the factors 0 and 0.5.
    ///
    /// Expected:
    /// - The box is 30 high at 0 (10 + 10 + 5 + 5) under both parents, and 55 high at 0.5 (80 + 30 = 110, times 0.5).
    /// </remarks>
    [Fact]
    public void HeightFactor_OnABoxWithPaddingAndBorder_KeepsThemUnderEveryParent() =>
        ui.Invoke(() =>
        {
            foreach (LayoutStyle parentStyle in (ReadOnlySpan<LayoutStyle>)[Column(), new LayoutStyle()])
            {
                Assert.Equal(30, Height(parentStyle, 0));
                Assert.Equal(55, Height(parentStyle, 0.5f));
            }

            static float Height(LayoutStyle parentStyle, float factor)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(parentStyle);
                NodeHandle body = Box(
                    tree,
                    root,
                    new LayoutStyle
                    {
                        Padding = EdgeInsets.All(10),
                        Border = EdgeInsets.All(5),
                        HeightFactor = factor,
                    }
                );
                _ = Leaf(tree, body, 100, 80);
                LayOut(tree, root, 100, 200);
                return tree.GetRect(body).Height;
            }
        });

    /// <summary>
    /// A height the aspect ratio gives from the width is the node's own and wins over the factor, whether the width is the
    /// style's or one the parent gave: a block's stretched width, and a column's stretched cross size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (aspect ratio 2, width and height auto, factor 0.5) with a leaf of 100 x 80, inside a block 100 wide in one case
    ///   and a column 100 wide in the other; a box with a style width of 100 and the same ratio and factor in a third.
    ///
    /// Steps:
    /// - Lay each tree out in a window of 100 x 200.
    ///
    /// Expected:
    /// - The box is 100 x 50 in all three: the ratio's height, not 50 × 0.5.
    /// </remarks>
    [Fact]
    public void HeightFactor_OnAnAspectRatioHeight_TheRatioWins() =>
        ui.Invoke(() =>
        {
            var ratio = new LayoutStyle { AspectRatio = 2, HeightFactor = 0.5f };
            Assert.Equal(50, Height(new LayoutStyle(), ratio));
            Assert.Equal(50, Height(Column(), ratio));
            Assert.Equal(50, Height(new LayoutStyle(), ratio with { Width = Length.Px(100) }));

            static float Height(LayoutStyle parentStyle, LayoutStyle style)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(parentStyle);
                NodeHandle body = Box(tree, root, style);
                _ = Leaf(tree, body, 100, 80);
                LayOut(tree, root, 100, 200);
                Assert.Equal(100, tree.GetRect(body).Width);
                return tree.GetRect(body).Height;
            }
        });

    /// <summary>
    /// The content is laid out as for an auto height, so a child's percentage height is auto even where the parent gives the node
    /// a height: the parent's height is the node's, but not the content's basis.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row 60 high (align-items stretch) holding a box (block) with a leaf of 50 x 80 whose height is 50 %; the factor 1 in one
    ///   case and 0.5 in the other.
    ///
    /// Steps:
    /// - Lay the tree out in a window of 100 x 200.
    ///
    /// Expected:
    /// - The box is 60 high at both factors. The leaf is 30 high (50 % of 60) at 1, and 80 high (auto) at 0.5.
    /// </remarks>
    [Fact]
    public void HeightFactor_UnderAHeightTheParentGives_AChildsPercentageIsAuto() =>
        ui.Invoke(() =>
        {
            Assert.Equal((60, 30), Heights(1));
            Assert.Equal((60, 80), Heights(0.5f));

            static (float Body, float Content) Heights(float factor)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Column());
                NodeHandle row = Box(tree, root, Row() with { Height = Length.Px(60) });
                NodeHandle body = Box(tree, row, new LayoutStyle { HeightFactor = factor });
                NodeHandle content = Leaf(tree, body, 50, 80, new LayoutStyle { Height = Length.Percent(0.5f) });
                LayOut(tree, root, 100, 200);
                return (tree.GetRect(body).Height, tree.GetRect(content).Height);
            }
        });

    /// <summary>
    /// A height the parent gives wins over the factor: a row that stretches the box to the line's height, and a row of a fixed
    /// height. The content stays at the box's top as at 1.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row (align-items stretch) holding a box (block, factor 0.5) with a leaf of 50 x 80, and a leaf of 50 x 100; the row's
    ///   height auto in one case and fixed at 60 in the other.
    ///
    /// Steps:
    /// - Lay the tree out in a window of 100 x 200.
    ///
    /// Expected:
    /// - The box takes the row's height: 100 (the other leaf's) and 60. Its leaf is at y 0 and 80 high in both.
    /// </remarks>
    [Fact]
    public void HeightFactor_UnderAHeightTheParentGives_TheParentWins() =>
        ui.Invoke(() =>
        {
            foreach ((Length rowHeight, float expected) in (ReadOnlySpan<(Length, float)>)[(Length.Auto, 100), (Length.Px(60), 60)])
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Column());
                NodeHandle row = Box(tree, root, Row() with { Height = rowHeight });
                NodeHandle body = Box(tree, row, new LayoutStyle { HeightFactor = 0.5f });
                NodeHandle content = Leaf(tree, body, 50, 80);
                _ = Leaf(tree, row, 50, 100);
                LayOut(tree, root, 100, 200);

                Assert.Equal(expected, tree.GetRect(body).Height);
                Assert.Equal(new Rect(0, 0, 50, 80), tree.GetRect(content));
            }
        });

    /// <summary>
    /// A stretch height is the node's own height where the parent has space to stretch it into, and wins over the factor; where
    /// there is none it is auto, and the factor scales the content's height as for an auto height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 200 holding a block of a fixed height 120 that holds a box (stretch height, factor 0.5) with a leaf of
    ///   100 x 80; the same with a column of auto height in place of the block (no definite space); and that tree with the box's
    ///   height auto, for the reference.
    ///
    /// Steps:
    /// - Lay each tree out.
    ///
    /// Expected:
    /// - Under the fixed block the box is 120 high. Under the auto column it is as high as the auto box of the reference, 40
    ///   (80 × 0.5).
    /// </remarks>
    [Fact]
    public void HeightFactor_OnAStretchHeight_WinsWhereThereIsSpaceAndScalesWhereThereIsNone() =>
        ui.Invoke(() =>
        {
            Assert.Equal(120, Height(new LayoutStyle { Height = Length.Px(120) }, Length.Stretch));
            Assert.Equal(40, Height(Column(), Length.Auto));
            Assert.Equal(40, Height(Column(), Length.Stretch));

            static float Height(LayoutStyle parentStyle, Length height)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Column());
                NodeHandle parent = Box(tree, root, parentStyle);
                NodeHandle body = Box(tree, parent, new LayoutStyle { Height = height, HeightFactor = 0.5f });
                _ = Leaf(tree, body, 100, 80);
                LayOut(tree, root, 100, 200);
                return tree.GetRect(body).Height;
            }
        });

    /// <summary>
    /// A factor below 0, above 1, or not a number throws when the style is made, and through the tree's setter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The values −0.01, 1.01, NaN, +∞, and −∞; a tree with one node.
    ///
    /// Steps:
    /// - Make a style with the value; set it on the node with SetHeightFactor.
    ///
    /// Expected:
    /// - Both throw ArgumentOutOfRangeException, and the node's factor stays 1.
    /// </remarks>
    /// <param name="factor">The value.</param>
    [Theory]
    [InlineData(-0.01f)]
    [InlineData(1.01f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void HeightFactor_OutOfRange_Throws(float factor) =>
        ui.Invoke(() =>
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new LayoutStyle { HeightFactor = factor });
            var tree = new UiTree();
            NodeHandle node = tree.CreateNode(new LayoutStyle());
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => tree.SetHeightFactor(node, factor));
            Assert.Equal(1f, tree.Nodes.GetRef(node).Layout.Style.HeightFactor);
        });

    /// <summary>
    /// Setting the factor marks the node and its parent for layout as another style change does; the same value marks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 100 x 200 holding a box (block) with a leaf of 100 x 80, and a leaf of 100 x 10 after the box; laid out.
    ///
    /// Steps:
    /// - Set the box's factor to 1, its value; set it to 0.5; run a layout pass.
    ///
    /// Expected:
    /// - After 1 the tree is clean; after 0.5 the box and the column are marked for layout; after the pass the box is 40 high and
    ///   the next leaf at y 40.
    /// </remarks>
    [Fact]
    public void SetHeightFactor_NewValue_MarksTheNodeAndItsParentForLayout() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            (NodeHandle body, _, NodeHandle next) = Section(tree, new LayoutStyle());
            NodeHandle root = tree.Nodes.GetRef(body).Parent;

            tree.SetHeightFactor(body, 1);
            Assert.True(IsLayoutClean(tree, body));
            Assert.True(IsLayoutClean(tree, root));

            tree.SetHeightFactor(body, 0.5f);
            Assert.False(IsLayoutClean(tree, body));
            Assert.False(IsLayoutClean(tree, root));

            LayoutEngine.RunLayoutPass(tree);
            Assert.Equal(40, tree.GetRect(body).Height);
            Assert.Equal(40, tree.GetRect(next).Y);
        });

    /// <summary>
    /// A factor bound to a signal moves the box's height on each frame, with the content in place and no allocation.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 with a column holding a box whose factor is bound to a signal (NodeProperties.HeightFactor), with a
    ///   box of 100 x 80 in it, and a box of 100 x 10 after it; drawn once at the factor 1.
    ///
    /// Steps:
    /// - Run 30 frames at 1/60 s, each after setting the signal to 1 − i/30 for frame i of 1 to 30; then 30 more from 0 back to 1.
    /// - Run 300 more frames in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, frame i after setting the signal to
    ///   ((i mod 29) + 1) / 30.
    ///
    /// Expected:
    /// - After each of the first 60 frames the box is 80 times the signal's value high, the next box starts there, and the inner
    ///   box is at the outer box's top, 80 high.
    /// - The 300 frames allocate 0 bytes.
    /// </remarks>
    [Fact]
    public void HeightFactor_BoundToASignal_MovesOverFramesWithNoAllocation() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var factor = Signal.Create(1f);
            Element body = default;
            Element content = default;
            Element next = default;
            scene.Mount(() =>
                Column(
                    body = Box(content = Box().Width(100).Height(80)).Bind(NodeProperties.HeightFactor, factor),
                    next = Box().Width(100).Height(10)
                )
            );

            // The rectangles are read into arrays made before the frames, and checked after them: the assertions allocate.
            var heights = new float[60];
            var nexts = new float[60];
            var contents = new Rect[60];
            for (int i = 1; i <= 30; i++)
            {
                Step(i - 1, 1 - (i / 30f));
            }

            for (int i = 1; i <= 30; i++)
            {
                Step(29 + i, i / 30f);
            }

            for (int i = 0; i < 60; i++)
            {
                float value = i < 30 ? 1 - ((i + 1) / 30f) : (i - 29) / 30f;
                Assert.Equal(80 * value, heights[i]);
                Assert.Equal(80 * value, nexts[i]);
                Assert.Equal(new Rect(0, 0, 100, 80), contents[i]);
            }

            // The helper runs a window again when a background GC overlapped it (bench rule, Issue #332).
            _ = PerformanceAssert.DoesNotAllocate(300, i =>
            {
                factor.Set(((((i % 29) + 29) % 29) + 1) / 30f);
                scene.Frame(16);
            });

            void Step(int frame, float value)
            {
                factor.Set(value);
                scene.Frame(16);
                heights[frame] = scene.Tree.GetRect(body.Node).Height;
                nexts[frame] = scene.Tree.GetRect(next.Node).Y;
                contents[frame] = scene.Tree.GetRect(content.Node);
            }
        });

    /// <summary>
    /// A viewbox fits the content's measured size, which the factor has scaled: the content's height comes from the measurement as
    /// any other parent's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100 with a column holding a viewbox (contain) whose content is a box with the factor 0.25 holding a box of
    ///   100 x 80.
    ///
    /// Steps:
    /// - Draw a frame.
    ///
    /// Expected:
    /// - The box with the factor is 100 x 20 (80 × 0.25), and the viewbox, which scales 100 x 20 into the column's width of 200
    ///   (a scale of 2, the width's), is 200 x 40. The inner box is 80 high at the top of the box with the factor.
    /// </remarks>
    [Fact]
    public void HeightFactor_InAViewbox_TheViewboxFitsTheScaledHeight() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var factor = Signal.Create(0.25f);
            Element viewbox = default;
            Element body = default;
            Element content = default;
            scene.Mount(() => Column(viewbox = Viewbox(body = Box(content = Box().Width(100).Height(80)).Bind(NodeProperties.HeightFactor, factor))));

            Assert.Equal(new Size(100, 20), Size(scene.Tree.GetRect(body.Node)));
            Assert.Equal(new Size(200, 40), Size(scene.Tree.GetRect(viewbox.Node)));
            Assert.Equal(new Rect(0, 0, 100, 80), scene.Tree.GetRect(content.Node));

            static Size Size(Rect rect) => new(rect.Width, rect.Height);
        });

    // A column of 100 x 200 holding a box of the given style with a leaf of 100 x 80, and a leaf of 100 x 10 after it; laid out.
    private static (NodeHandle Body, NodeHandle Content, NodeHandle Next) Section(UiTree tree, LayoutStyle bodyStyle)
    {
        NodeHandle root = tree.CreateNode(Column());
        NodeHandle body = Box(tree, root, bodyStyle);
        NodeHandle content = Leaf(tree, body, 100, 80);
        NodeHandle next = Leaf(tree, root, 100, 10);
        LayOut(tree, root, 100, 200);
        return (body, content, next);
    }

    // A window of 200 x 100 logical pixels with no text, on a virtual clock: a frame runs when the test moves the clock.
    private sealed class Scene : IDisposable
    {
        private readonly UiTree _tree = new();
        private readonly NodeHandle _root;
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private readonly TestTime _time = new();
        private readonly CountingScheduler _scheduler = new();
        private readonly WindowFrames _frames;
        private ScopeHandle _scope;

        public Scene()
        {
            _root = _tree.CreateNode(new LayoutStyle());
            _frames = new WindowFrames(_tree, _root, new CountingTarget(), _atlas, _scheduler, Color.FromRgb(0x808080), time: _time);
        }

        public UiTree Tree => _tree;

        public void Mount(Func<Element> root)
        {
            UiWindow.Current = _tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => _tree.AppendChild(_root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            _scheduler.CancelFrame();
            _frames.Resize(new Size(200, 100), 1);
        }

        // Moves the clock and runs the frame asked for, if one is.
        public void Frame(int milliseconds)
        {
            _time.Advance(TimeSpan.FromMilliseconds(milliseconds));
            if (_scheduler.Pending)
            {
                _scheduler.Run();
            }
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }
    }
}
