using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The edges of the flex algorithm and of the layout caches that Issue #1171 found: flex factors below one with gaps, a maximum
// with a margin in a content contribution, two caches that lost part of their input, and a padding wider than its node.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutEdgeCaseTests(UiThreadFixture ui)
{
    private static readonly bool[] AloneThenAfter = [false, true];

    private static readonly Length[] FixedThenAuto = [Length.Px(40), Length.Auto];

    private static readonly LayoutStyle StartColumn = new()
    {
        Algorithm = new LayoutAlgorithm.Flex(
            new FlexProps { Direction = FlexDirection.Column, AlignItems = new ItemAlignment(AlignItemsKeyword.Start) }
        ),
    };

    /// <summary>
    /// Flex factors that sum below one take that share of the free space, and the free space is the container's less the gaps once
    /// (CSS Flexbox §9.7 step 4b; Issue #1171).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row 140 wide with a gap of 20 and two items 50 wide that grow by 0.25; a row 100 wide with a gap of 20 and two items 60
    ///   wide that shrink by 0.25 and do not grow.
    ///
    /// Steps:
    /// - Lay each out; read the items' widths.
    ///
    /// Expected:
    /// - 55 and 55: the free space is 20 and its half is shared. 50 and 50: the free space is -40 and its half is shared. With the
    ///   gap taken twice, 45 and 40.
    /// </remarks>
    [Fact]
    public void FlexFactorsBelowOne_WithAGap_TakeTheirShareOfTheFreeSpace() =>
        ui.Invoke(() =>
        {
            (float Row, float Item, float Grow, float Shrink, float Expected)[] runs = [(140, 50, 0.25f, 1, 55), (100, 60, 0, 0.25f, 50)];
            foreach ((float rowWidth, float itemWidth, float grow, float shrink, float expected) in runs)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(StartColumn);
                NodeHandle row = Box(
                    tree,
                    root,
                    new LayoutStyle
                    {
                        Width = Length.Px(rowWidth),
                        Algorithm = new LayoutAlgorithm.Flex(new FlexProps { ColumnGap = LengthPercentage.Px(20) }),
                    }
                );
                var item = new LayoutStyle
                {
                    Width = Length.Px(itemWidth),
                    FlexGrow = grow,
                    FlexShrink = shrink,
                };
                NodeHandle a = Leaf(tree, row, 10, 10, item);
                NodeHandle b = Leaf(tree, row, 10, 10, item);

                LayOut(tree, root, 300, 100);

                Assert.Equal((expected, expected), (tree.GetRect(a).Width, tree.GetRect(b).Width));
            }
        });

    /// <summary>
    /// A content contribution is the item's size clamped by its minimum and maximum, plus its margins: the margins are not clamped
    /// with it (CSS Flexbox §9.9.1; Issue #1171).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row 300 wide holding a row of its content's width, holding a row of its content's width, whose one item grows, has a
    ///   maximum width of 50 and a margin of 20 before it; in two runs, the item is 40 wide, then its content is 40 wide.
    ///
    /// Steps:
    /// - Lay each out; read the innermost row's width.
    ///
    /// Expected:
    /// - 60 in both: 40 within the maximum, plus 20. With the margin inside the clamp, 50.
    /// </remarks>
    [Fact]
    public void ContentContribution_UnderAMaximum_KeepsTheMargin() =>
        ui.Invoke(() =>
        {
            foreach (Length width in FixedThenAuto)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Row() with { Width = Length.Px(300) });
                NodeHandle outer = Box(tree, root, Row());
                NodeHandle inner = Box(tree, outer, Row());
                _ = Leaf(
                    tree,
                    inner,
                    40,
                    10,
                    new LayoutStyle
                    {
                        Width = width,
                        MaxWidth = Length.Px(50),
                        FlexGrow = 1,
                        Margin = EdgeInsets.Margin(20, 0, 0, 0),
                    }
                );

                LayOut(tree, root, 300, 100);

                Assert.Equal(60, tree.GetRect(inner).Width);
            }
        });

    /// <summary>
    /// A node's layout cache keeps the available space of an axis whose known size is not definite, which its layout reads (Issue
    /// #1171): a column given a known width that is not definite lays its items out by whether its cross space is definite.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column packed at the start, holding a row whose items are a leaf of 10 with a basis of 50 % and a leaf of 80, neither
    ///   shrinking. Its input: a known width of 100 that is not definite, a max-content height.
    ///
    /// Steps:
    /// - Lay it out with a cross space of max-content, alone; in another tree, with a definite cross space of 100 first, then with
    ///   max-content.
    ///
    /// Expected:
    /// - The basis leaf is 10 wide after both: under max-content the row's width is not definite, so the percentage is not resolved.
    ///   With the space left out of the key, the second run took the first's result, 45.
    /// </remarks>
    [Fact]
    public void CacheKey_KnownWidthNotDefinite_KeepsTheAvailableSpace() =>
        ui.Invoke(() =>
        {
            var widths = new List<float>();
            foreach (bool definiteFirst in AloneThenAfter)
            {
                var tree = new UiTree();
                NodeHandle column = tree.CreateNode(StartColumn);
                NodeHandle row = Box(tree, column, Row());
                NodeHandle basis = Leaf(tree, row, 10, 10, new LayoutStyle { FlexBasis = Length.Percent(0.5f), FlexShrink = 0 });
                _ = Leaf(tree, row, 80, 10, new LayoutStyle { FlexShrink = 0 });
                if (definiteFirst)
                {
                    _ = LayoutEngine.LayoutChild(tree, column, ColumnInput(AvailableSpace.Definite(100)), commit: true);
                }

                _ = LayoutEngine.LayoutChild(tree, column, ColumnInput(AvailableSpace.MaxContent), commit: true);
                widths.Add(tree.GetRect(basis).Width);
            }

            Assert.Equal([10f, 10f], widths);
        });

    /// <summary>
    /// A flex item's memo of its base size keeps whether its container's cross size is definite, which the base reads through
    /// the item's aspect ratio (CSS Flexbox §9.2.3 B; Issue #1171).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row holding a leaf of 10 x 10 with an aspect ratio of 2 and no width. Its input: a known height of 50, a definite space
    ///   of 300 x 50.
    ///
    /// Steps:
    /// - Measure it with the height not definite, alone; in another tree, with it definite first, then not.
    ///
    /// Expected:
    /// - 10 wide after both: without a definite cross size, the basis is the content's. With the definiteness out of the memo, the
    ///   second run took the first's basis, 100 (50 × 2).
    /// </remarks>
    [Fact]
    public void FlexBaseMemo_CrossSizeDefiniteness_IsPartOfIt() =>
        ui.Invoke(() =>
        {
            var widths = new List<float>();
            foreach (bool definiteFirst in AloneThenAfter)
            {
                var tree = new UiTree();
                NodeHandle row = tree.CreateNode(Row());
                _ = Leaf(tree, row, 10, 10, new LayoutStyle { AspectRatio = 2 });
                if (definiteFirst)
                {
                    _ = LayoutEngine.LayoutChild(tree, row, RowInput(heightIsDefinite: true), commit: false);
                }

                widths.Add(LayoutEngine.LayoutChild(tree, row, RowInput(heightIsDefinite: false), commit: false).Width);
            }

            Assert.Equal([10f, 10f], widths);
        });

    /// <summary>
    /// A leaf whose padding is wider than its size gives its content a width of 0, not a negative one (Issue #1171).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column holding a leaf 10 wide with a padding of 20 on each side, whose measure function records the known width and the
    ///   available width it is asked with.
    ///
    /// Steps:
    /// - Lay it out.
    ///
    /// Expected:
    /// - No known or available width below 0. Before, -30.
    /// </remarks>
    [Fact]
    public void Leaf_PaddingWiderThanItsWidth_MeasuresItsContentAtZero() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            var asked = new List<float>();
            NodeHandle leaf = tree.CreateNode(new LayoutStyle { Width = Length.Px(10), Padding = EdgeInsets.All(20) }, (known, available) =>
            {
                asked.Add(Maybe.Or(known.Width, 0));
                asked.Add(available.Width.Value);
                return MeasureResult.Of(5, 5);
            });
            tree.AppendChild(root, leaf);

            LayOut(tree, root, 300, 100);

            Assert.NotEmpty(asked);
            Assert.All(asked, width => Assert.True(width >= 0, $"The content was measured at {width}."));
        });

    private static LayoutInput ColumnInput(AvailableSpace width) =>
        new(
            new OptionalSize(100, float.NaN),
            false,
            true,
            new OptionalSize(100, 100),
            new AvailableSize(width, AvailableSpace.MaxContent),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );

    private static LayoutInput RowInput(bool heightIsDefinite) =>
        new(
            new OptionalSize(float.NaN, 50),
            true,
            heightIsDefinite,
            new OptionalSize(300, 50),
            new AvailableSize(AvailableSpace.Definite(300), AvailableSpace.Definite(50)),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );

    /// <summary>
    /// A leaf that wraps, stretched in a container whose cross size is not definite, wraps as before stretching counted as a known
    /// size only in a container of a definite cross size (CSS Flexbox §9.8; Issue #2270): in a column whose width its row gives,
    /// alone and beside a box, and in a row of no height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 x 100 whose root is a column aligning its items at the start; a leaf of text 300 wide on one line that wraps
    ///   to the width it is given, 10 high a line, its words 50 wide.
    ///
    /// Steps:
    /// - In a new tree for each, lay out: a row 200 wide of a column of the leaf; a row 200 wide of a column of the leaf and a box
    ///   100 x 10; a row 200 wide, of no height, of the leaf. Read the leaf's box.
    ///
    /// Expected:
    /// - 200 x 20 (two lines), 100 x 30 (three lines), and 200 x 20 (two lines).
    /// </remarks>
    [Fact]
    public void WrappingLeaf_StretchedInAContainerOfNoDefiniteCrossSize_WrapsAtItsWidth() =>
        ui.Invoke(() =>
        {
            (bool InColumn, bool Beside, float Width, float Height)[] runs = [(true, false, 200, 20), (true, true, 100, 30), (false, false, 200, 20)];
            foreach ((bool inColumn, bool beside, float width, float height) in runs)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(StartColumn);
                NodeHandle row = Box(tree, root, Row() with { Width = Length.Px(200) });
                NodeHandle parent = inColumn ? Box(tree, row, Column()) : row;
                NodeHandle leaf = tree.CreateNode(new LayoutStyle(), static (known, available) => Wrapped(known, available));
                tree.AppendChild(parent, leaf);
                if (beside)
                {
                    _ = Leaf(tree, row, 100, 10, Fixed(100, 10));
                }

                LayOut(tree, root, 200, 100);

                var box = tree.GetRect(leaf);
                Assert.Equal((width, height), (box.Width, box.Height));
            }
        });

    // Text 300 wide on one line, its words 50 wide, 10 high a line, wrapped to its known width or to the space for it.
    private static MeasureResult Wrapped(OptionalSize known, AvailableSize available)
    {
        float width =
            !float.IsNaN(known.Width) ? known.Width
            : available.Width.IsDefinite ? Math.Min(300, available.Width.Value)
            : available.Width.Kind == AvailableSpaceKind.MinContent ? 50
            : 300;
        float lines = MathF.Ceiling(300 / Math.Max(width, 50));
        return MeasureResult.Of(Math.Min(width, 300), float.IsNaN(known.Height) ? lines * 10 : known.Height);
    }
}
