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

    /// <summary>
    /// Measuring a row whose item is a column takes the column's baseline from its first item, measured, and leaves the column's
    /// item as it was (Issue #1161).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 200 wide holding a row that aligns its items by their baselines: a column with a padding of 5 at its top, holding
    ///   an item 10 wide at its content's size, 20 high, with a baseline at 8; and such an item. Laid out. Then the inner item is
    ///   marked dirty.
    ///
    /// Steps:
    /// - Measure the row under a max-content width; read the inner item. Lay the tree out again.
    ///
    /// Expected:
    /// - After the measurement the inner item's rectangle is the same and it is still dirty. The row's measured size is the laid-out
    ///   size: the column's baseline is 5 + 8 = 13 and the item's 8, so the item is 5 lower, and the row is 25 high, as the column
    ///   (5 + 20) and the item (5 + 20). After the layout, the second item is at y 5 and the row 25 high.
    /// </remarks>
    [Fact]
    public void MeasuringARowOfAColumn_ReadsTheColumnsBaseline_AndLeavesItsItem() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, BaselineRow with { AlignSelf = new ItemAlignment(AlignItemsKeyword.FlexStart) });
            NodeHandle column = Box(
                tree,
                row,
                Column() with
                {
                    Padding = new EdgeInsets<LengthPercentage>(default, LengthPercentage.Px(5), default, default),
                }
            );
            NodeHandle inner = Item(tree, column, new LayoutStyle());
            NodeHandle second = Item(tree, row, new LayoutStyle());
            LayOut(tree, root, 200, 100);
            Rect before = tree.GetRect(inner);
            Invalidation.Invalidate(tree, inner, ChangeKind.TextContent);

            Size measured = LayoutEngine.LayoutChild(tree, row, in Measuring, commit: false);
            (Rect, bool) innerAfter = (tree.GetRect(inner), IsLayoutClean(tree, inner));
            LayOut(tree, root, 200, 100);

            Assert.Equal(
                (before, false, 25f, 5f, 25f),
                (innerAfter.Item1, innerAfter.Item2, measured.Height, tree.GetRect(second).Y, tree.GetRect(row).Height)
            );
        });

    /// <summary>
    /// Measuring a row whose item is a block or a grid takes the item's baseline from its own measuring run, and leaves the item's
    /// child as it was (Issue #1161: a block and a grid found no baseline in a measuring run, and were laid out for it).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 200 wide holding a row that aligns its items by their baselines: the case's container, with a padding of 5 at
    ///   its top, holding an item 10 wide at its content's size, 20 high, with a baseline at 8; and such an item. The case: (0) a
    ///   block; (1) a grid of one 1fr column; (2) a grid whose item has a margin of 3 at its top. Laid out. Then the inner item
    ///   is marked dirty.
    ///
    /// Steps:
    /// - Measure the row under a max-content width; read the inner item. Lay the tree out again.
    ///
    /// Expected:
    /// - After the measurement the inner item's rectangle is the same and it is still dirty. The container's baseline is 5 + 8 =
    ///   13 (16 with the margin of 3), the item's 8, so the row's measured height is the laid-out height: 25 (28), and after the
    ///   layout the second item is at y 5 (8).
    /// </remarks>
    /// <param name="form">The case above.</param>
    /// <param name="height">The row's height, measured and laid out.</param>
    /// <param name="secondY">The second item's top after the layout.</param>
    [Theory]
    [InlineData(0, 25, 5)]
    [InlineData(1, 25, 5)]
    [InlineData(2, 28, 8)]
    public void MeasuringARowOfABlockOrAGrid_ReadsItsBaseline_AndLeavesItsItem(int form, float height, float secondY) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, BaselineRow with { AlignSelf = new ItemAlignment(AlignItemsKeyword.FlexStart) });
            var padding = new EdgeInsets<LengthPercentage>(default, LengthPercentage.Px(5), default, default);
            LayoutStyle container =
                form == 0
                    ? new LayoutStyle { Algorithm = LayoutAlgorithm.Block.Instance, Padding = padding }
                    : new LayoutStyle { Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Fr(1)] }), Padding = padding };
            NodeHandle box = Box(tree, row, container);
            LayoutStyle innerStyle =
                form == 2
                    ? new LayoutStyle
                    {
                        Margin = new EdgeInsets<LengthPercentageAuto>(
                            LengthPercentageAuto.Px(0),
                            LengthPercentageAuto.Px(3),
                            LengthPercentageAuto.Px(0),
                            LengthPercentageAuto.Px(0)
                        ),
                    }
                    : new LayoutStyle();
            NodeHandle inner = Item(tree, box, innerStyle);
            NodeHandle second = Item(tree, row, new LayoutStyle());
            LayOut(tree, root, 200, 100);
            Rect before = tree.GetRect(inner);
            Invalidation.Invalidate(tree, inner, ChangeKind.TextContent);

            Size measured = LayoutEngine.LayoutChild(tree, row, in Measuring, commit: false);
            (Rect, bool) innerAfter = (tree.GetRect(inner), IsLayoutClean(tree, inner));
            LayOut(tree, root, 200, 100);

            Assert.Equal(
                (before, false, height, secondY, height),
                (innerAfter.Item1, innerAfter.Item2, measured.Height, tree.GetRect(second).Y, tree.GetRect(row).Height)
            );
        });

    /// <summary>
    /// A leaf whose content changes its baseline, not its size, still moves the items aligned with it (Issue #1161): the check of a
    /// content change compares the measured baselines too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 200 wide holding a row that aligns its items by their baselines: an item whose baseline a variable gives, 8 at
    ///   first, and an item with a baseline at 8; both 20 high. Laid out.
    ///
    /// Steps:
    /// - Set the variable to 12; mark the first item's content changed; lay out.
    ///
    /// Expected:
    /// - The second item, at y 0 before, is at y 4 (12 − 8).
    /// </remarks>
    [Fact]
    public void BaselineThatMovesInASizeThatStays_MovesTheOtherItems() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, BaselineRow);
            float first = 8;
            NodeHandle moving = tree.CreateNode(new LayoutStyle(), (known, available) => new MeasureResult(new Size(10, 20), first));
            tree.AppendChild(row, moving);
            NodeHandle second = Item(tree, row, new LayoutStyle());
            LayOut(tree, root, 200, 100);
            float yBefore = tree.GetRect(second).Y;

            first = 12;
            Invalidation.Invalidate(tree, moving, ChangeKind.TextContent);
            LayOut(tree, root, 200, 100);

            Assert.Equal((0f, 4f), (yBefore, tree.GetRect(second).Y));
        });

    /// <summary>
    /// A leaf whose width and height are both fixed still gives its baseline to a measuring run that asks for it: it is not taken
    /// as a leaf without one (PR #1766's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row that aligns its items by their baselines, holding two leaves of fixed size: 10 × 20 with a baseline at 8, and
    ///   10 × 30 with a baseline at 25.
    ///
    /// Steps:
    /// - Measure the row under a max-content width; then lay the tree out and read the row.
    ///
    /// Expected:
    /// - Both are 37 high: the baselines line up at 25, so the first leaf is at y 17 and ends at 37. Leaves taken as ones without
    ///   a baseline line up their bottoms, and made the measured row 30 high.
    /// </remarks>
    [Fact]
    public void LeafOfFixedSize_GivesItsBaselineToAMeasurement() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, BaselineRow with { AlignSelf = new ItemAlignment(AlignItemsKeyword.FlexStart) });
            foreach ((float height, float baseline) in (ReadOnlySpan<(float, float)>)[(20, 8), (30, 25)])
            {
                NodeHandle leaf = tree.CreateNode(Fixed(10, height), (known, available) => new MeasureResult(new Size(10, height), baseline));
                tree.AppendChild(row, leaf);
            }

            Size measured = LayoutEngine.LayoutChild(tree, row, in Measuring, commit: false);
            LayOut(tree, root, 200, 100);

            Assert.Equal((37f, 37f), (measured.Height, tree.GetRect(row).Height));
        });

    /// <summary>
    /// A leaf whose content is marked changed but measures to the same size and baseline makes nothing above it run again, also
    /// when its parent read the baseline from a measurement (PR #1766's review: the check measured again without asking for the
    /// baseline, and compared the unasked entry with the real one it kept).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: column, window 300 x 100. A row R that aligns its items by their baselines holds leaf A and leaf B, each 40 x 10
    ///   with a baseline at 8 and content widths of 40 (as a text leaf has). Laid out: R's measuring run read A's baseline, so
    ///   A's measurements keep an entry with a baseline of 8.
    ///
    /// Steps:
    /// - Mark A's content changed, with nothing changed, and run the pass, recording the nodes whose algorithm or measure function
    ///   runs.
    ///
    /// Expected:
    /// - A's measurements held the baseline of 8 before the step. Only A runs: R, B, and the root do not, and R is clean.
    /// </remarks>
    [Fact]
    public void UnchangedLeafBesideAMeasuredBaseline_MakesNothingAboveItRunAgain() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, BaselineRow);
            NodeHandle a = TextLike(tree, row);
            _ = TextLike(tree, row);
            LayOut(tree, root, 300, 100);
            bool keptABaseline = false;
            ref MeasureCache kept = ref tree.MeasuresOf(a);
            for (int i = 0; i < kept.Count; i++)
            {
                kept.GetEntry(i, out _, out _, out _, out float baseline);
                keptABaseline |= baseline == 8;
            }

            var ran = new List<NodeHandle>();
            tree.LayoutRunHook = ran.Add;
            Invalidation.Invalidate(tree, a, ChangeKind.TextContent);
            LayoutEngine.RunLayoutPass(tree);
            tree.LayoutRunHook = null;

            Assert.True(keptABaseline);
            Assert.NotEmpty(ran);
            Assert.All(ran, node => Assert.Equal(a, node));
            Assert.True(IsLayoutClean(tree, row));
        });

    /// <summary>
    /// A layout pass that skips a clean row after a measuring run of it finds the row's items as the last layout left them: the
    /// measuring run laid none of them out at its own size (Issue #1161).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 200 wide holding a row that aligns its items by their baselines; its two items grow, each as wide as it is given
    ///   and 10 wide at its content's size, with a baseline at 8. Laid out: each item is 100 wide.
    ///
    /// Steps:
    /// - With nothing marked, measure the row under a max-content width; run the layout pass, recording the nodes that run.
    ///
    /// Expected:
    /// - Nothing runs and the row is clean, and the first item is 100 wide at x 0, as before the measurement. Laid out at the
    ///   measurement's size, it was 10 wide, and the pass, which has nothing to run, left it so.
    /// </remarks>
    [Fact]
    public void SkippedLayoutAfterAMeasurement_LeavesTheItemsAtTheirSize() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, BaselineRow);
            NodeHandle first = Item(tree, row, new LayoutStyle { FlexGrow = 1 });
            _ = Item(tree, row, new LayoutStyle { FlexGrow = 1 });
            LayOut(tree, root, 200, 100);
            Rect before = tree.GetRect(first);

            _ = LayoutEngine.LayoutChild(tree, row, in Measuring, commit: false);
            var ran = new List<NodeHandle>();
            tree.LayoutRunHook = ran.Add;
            LayoutEngine.RunLayoutPass(tree);
            tree.LayoutRunHook = null;

            Assert.Equal((0, true, 100f, before), (ran.Count, IsLayoutClean(tree, row), before.Width, tree.GetRect(first)));
        });

    /// <summary>
    /// A leaf whose size and baseline change gives the new baseline to the next measuring run: the mark of the change drops the
    /// measurements that held the old one (Issue #1161).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column 200 wide holding a row that aligns its items by their baselines: a leaf whose size and baseline variables give,
    ///   10 × 20 with a baseline at 8 at first, and an item 20 high with a baseline at 8. Laid out, so the row's run kept the
    ///   leaf's baseline of 8 in the leaf's measurements.
    ///
    /// Steps:
    /// - Make the leaf 10 × 30 with a baseline at 25; mark its size changed. Measure the row under a max-content width; lay the tree
    ///   out and read the row.
    ///
    /// Expected:
    /// - Both are 37 high: the baselines line up at 25, so the item is at y 17 and ends at 37. Kept measurements of the old leaf
    ///   (20 high, baseline 8) made the row 20 high.
    /// </remarks>
    [Fact]
    public void LeafWhoseSizeChanges_GivesItsNewBaselineToTheNextMeasurement() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, BaselineRow with { AlignSelf = new ItemAlignment(AlignItemsKeyword.FlexStart) });
            float height = 20;
            float baseline = 8;
            NodeHandle leaf = tree.CreateNode(new LayoutStyle(), (known, available) => new MeasureResult(new Size(10, height), baseline));
            tree.AppendChild(row, leaf);
            _ = Item(tree, row, new LayoutStyle());
            LayOut(tree, root, 200, 100);

            height = 30;
            baseline = 25;
            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
            Size measured = LayoutEngine.LayoutChild(tree, row, in Measuring, commit: false);
            LayOut(tree, root, 200, 100);

            Assert.Equal((37f, 37f), (measured.Height, tree.GetRect(row).Height));
        });

    // A leaf 40 x 10 with a baseline at 8 and content widths of 40, as a text leaf has.
    private static NodeHandle TextLike(UiTree tree, NodeHandle parent)
    {
        NodeHandle node = tree.CreateNode(
            new LayoutStyle(),
            static (_, _) => new MeasureResult(new Size(40, 10), 8),
            static _ => new IntrinsicWidths(40, 40, DependsOnHeight: false)
        );
        tree.AppendChild(parent, node);
        return node;
    }

    /// <summary>
    /// A leaf's measure function cannot read the available space of an axis whose size is known, also when that size is not
    /// definite: the leaf gives it the known size as a definite space, so the cache keys a leaf by the known size alone and keeps
    /// one entry for the three spaces (PR #1766: a key with the space filled the leaf's four entries in a baseline row).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column holds a leaf whose measure function logs the height of the space it is given and gives 40 x 10.
    ///
    /// Steps:
    /// - In a new tree for each, measure the leaf with a known height of 10 that is not definite, in a height of max-content,
    ///   min-content, and a definite 5. Then measure one leaf in the three spaces in turn and count its cache's entries.
    ///
    /// Expected:
    /// - Each measure function is given a definite height of 10. The one leaf measured three times keeps one entry.
    /// </remarks>
    [Fact]
    public void LeafMeasure_GetsTheKnownSizeAsItsSpace_SoOneEntryServesEverySpace() =>
        ui.Invoke(() =>
        {
            AvailableSpace[] spaces = [AvailableSpace.MaxContent, AvailableSpace.MinContent, AvailableSpace.Definite(5)];
            var seen = new List<string>();
            foreach (AvailableSpace space in spaces)
            {
                (UiTree tree, NodeHandle leaf) = KnownHeightLeaf(seen);
                _ = LayoutEngine.LayoutChild(tree, leaf, KnownHeightInput(space), commit: false);
            }

            (UiTree shared, NodeHandle one) = KnownHeightLeaf(new List<string>());
            foreach (AvailableSpace space in spaces)
            {
                _ = LayoutEngine.LayoutChild(shared, one, KnownHeightInput(space), commit: false);
            }

            Assert.Equal(("Definite 10, Definite 10, Definite 10", 1), (string.Join(", ", seen), shared.MeasuresOf(one).Count));
        });

    // A column holding a leaf of 40 x 10 whose measure function logs the kind and the value of the height of its space.
    private static (UiTree Tree, NodeHandle Leaf) KnownHeightLeaf(List<string> seen)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(Column());
        NodeHandle leaf = tree.CreateNode(new LayoutStyle(), (known, available) =>
        {
            seen.Add($"{available.Height.Kind} {available.Height.Value}");
            return new MeasureResult(new Size(40, 10), float.NaN);
        });
        tree.AppendChild(root, leaf);
        return (tree, leaf);
    }

    // A measuring run with a known height of 10 that is not definite, in a definite width of 200 and the height given.
    private static LayoutInput KnownHeightInput(AvailableSpace height) =>
        new(
            new OptionalSize(float.NaN, 10),
            true,
            false,
            new OptionalSize(200, 100),
            new AvailableSize(AvailableSpace.Definite(200), height),
            SizingMode.InherentSize,
            RequestedAxis.Both
        );

    private static readonly LayoutInput Measuring = new(
        OptionalSize.None,
        true,
        true,
        new OptionalSize(200, 100),
        new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.MaxContent),
        SizingMode.InherentSize,
        RequestedAxis.Both
    );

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
