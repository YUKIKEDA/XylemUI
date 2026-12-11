using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The measurements a dirty node reads in the layout pass (design §2.4.1, row L15): every way a node becomes dirty drops them,
// so those left were measured in the pass, and a parent's repeated query of one key is answered from the cache, also in a
// subtree's first layout.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutMeasureCacheTests(UiThreadFixture ui)
{
    /// <summary>
    /// In a new subtree's first layout, a leaf under five nested containers sized by their content is measured as often as a
    /// leaf under one: each container asks its child the queries it is asked, and a repeated query comes from the child's cache
    /// though the child is still dirty.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two trees, each a row root at window 400 x 100. In the first, the root holds one column sized by its content; in the
    ///   second, a chain of five such columns. The innermost column holds a leaf that measures 20 x 10 and counts its calls.
    ///
    /// Steps:
    /// - Lay each tree out once (every node is new, so dirty).
    ///
    /// Expected:
    /// - The leaf of the second tree was measured as many times as the leaf of the first. Without the cache read, each column
    ///   level multiplied the calls, as the counts of row B2a's Checkbox showed (22 and 25 runs of one box).
    /// - Both leaves are 20 x 10 and the outermost column is 20 wide.
    /// </remarks>
    [Fact]
    public void FirstLayout_OfNestedContentSizedContainers_MeasuresTheLeafAsUnderOne() =>
        ui.Invoke(() =>
        {
            (int one, Rect oneLeaf, Rect oneOuter) = MeasureCalls(depth: 1);
            (int five, Rect fiveLeaf, Rect fiveOuter) = MeasureCalls(depth: 5);

            Assert.Equal(one, five);
            Assert.Equal(new Size(20, 10), new Size(oneLeaf.Width, oneLeaf.Height));
            Assert.Equal(new Size(20, 10), new Size(fiveLeaf.Width, fiveLeaf.Height));
            Assert.Equal(20, oneOuter.Width);
            Assert.Equal(20, fiveOuter.Width);
        });

    /// <summary>
    /// A layout change of a node (<see cref="Invalidation.MarkDirty"/>) drops the measurements of the node and of each node on its
    /// path up to the layout root.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: row, window 400 x 100; column C sized by its content holds column D, which holds a leaf of 20 x 10. Laid out: C,
    ///   D, and the leaf have measurements (the row measured C for its base size, C measured D, D measured the leaf).
    ///
    /// Steps:
    /// - Invalidate the leaf's size.
    ///
    /// Expected:
    /// - The leaf, C, and D hold no measurement.
    /// </remarks>
    [Fact]
    public void MarkDirty_DropsTheMeasurementsOnThePath() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Row());
            NodeHandle outer = Box(tree, root, Column());
            NodeHandle inner = Box(tree, outer, Column());
            NodeHandle leaf = Leaf(tree, inner, 20, 10);
            LayOut(tree, root, 400, 100);
            Assert.NotEqual(0, tree.MeasuresOf(outer).Count);
            Assert.NotEqual(0, tree.MeasuresOf(inner).Count);
            Assert.NotEqual(0, tree.MeasuresOf(leaf).Count);

            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);

            Assert.Equal(0, tree.MeasuresOf(leaf).Count);
            Assert.Equal(0, tree.MeasuresOf(outer).Count);
            Assert.Equal(0, tree.MeasuresOf(inner).Count);
        });

    /// <summary>
    /// A change of a leaf's content that its parent may not see (row L5) drops the leaf's measurements, on the first change and
    /// again on a second change before the pass.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: row, window 400 x 100; a leaf of 20 x 10 with automatic basis (the row measured it). Laid out.
    ///
    /// Steps:
    /// - Invalidate the leaf's text content; read the parent's flags and the leaf's measurements.
    /// - Measure the leaf once more, as a layout pass would before it reached the leaf; invalidate its text content again.
    ///
    /// Expected:
    /// - The first change took the leaf's own path (the root stays clean) and left the leaf no measurement.
    /// - The second change left it none either.
    /// </remarks>
    [Fact]
    public void ContentChange_DropsTheLeafsMeasurements_EachTime() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Row());
            NodeHandle leaf = Leaf(tree, root, 20, 10);
            LayOut(tree, root, 400, 100);
            Assert.NotEqual(0, tree.MeasuresOf(leaf).Count);

            Invalidation.Invalidate(tree, leaf, ChangeKind.TextContent);
            Assert.True(IsLayoutClean(tree, root));
            Assert.Equal(0, tree.MeasuresOf(leaf).Count);

            _ = LayoutEngine.LayoutChild(tree, leaf, MeasureInput(), commit: false);
            Assert.NotEqual(0, tree.MeasuresOf(leaf).Count);
            Invalidation.Invalidate(tree, leaf, ChangeKind.TextContent);

            Assert.Equal(0, tree.MeasuresOf(leaf).Count);
        });

    /// <summary>
    /// A new style drops the measurements of the node and of its parent.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: row, window 400 x 100; column C sized by its content holds column D, which holds a leaf of 20 x 10. Laid out.
    ///
    /// Steps:
    /// - Give D a padding of 5.
    ///
    /// Expected:
    /// - C and D hold no measurement.
    /// </remarks>
    [Fact]
    public void SetStyle_DropsTheMeasurements() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Row());
            NodeHandle outer = Box(tree, root, Column());
            NodeHandle inner = Box(tree, outer, Column());
            _ = Leaf(tree, inner, 20, 10);
            LayOut(tree, root, 400, 100);
            Assert.NotEqual(0, tree.MeasuresOf(inner).Count);

            tree.SetStyle(inner, Column() with { Padding = EdgeInsets.All(5) });

            Assert.Equal(0, tree.MeasuresOf(outer).Count);
            Assert.Equal(0, tree.MeasuresOf(inner).Count);
        });

    /// <summary>
    /// A child added or taken away drops the parent's measurements, and a node made in the slot of a freed one starts with none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root: row, window 400 x 100; column C sized by its content holds column D, which holds a leaf of 20 x 10. Laid out.
    ///
    /// Steps:
    /// - Append a second leaf to C; lay out. Remove D; lay out. Make a new column.
    ///
    /// Expected:
    /// - After the append and after the removal, C holds no measurement before the pass.
    /// - The new column takes D's slot and holds no measurement.
    /// </remarks>
    [Fact]
    public void ChildrenChange_AndANewNode_HoldNoMeasurement() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Row());
            NodeHandle outer = Box(tree, root, Column());
            NodeHandle inner = Box(tree, outer, Column());
            _ = Leaf(tree, inner, 20, 10);
            LayOut(tree, root, 400, 100);
            Assert.NotEqual(0, tree.MeasuresOf(outer).Count);
            Assert.NotEqual(0, tree.MeasuresOf(inner).Count);

            NodeHandle added = tree.CreateNode(new LayoutStyle(), (_, _) => MeasureResult.Of(30, 10));
            tree.AppendChild(outer, added);
            Assert.Equal(0, tree.MeasuresOf(outer).Count);
            LayoutEngine.RunLayoutPass(tree);
            Assert.NotEqual(0, tree.MeasuresOf(outer).Count);

            int slot = inner.Index;
            tree.Remove(inner);
            Assert.Equal(0, tree.MeasuresOf(outer).Count);
            LayoutEngine.RunLayoutPass(tree);

            NodeHandle made = tree.CreateNode(Column());
            Assert.Equal(slot, made.Index);
            Assert.Equal(0, tree.MeasuresOf(made).Count);
        });

    // The calls of the measure function of a leaf under `depth` nested columns sized by their content, in the tree's first
    // layout, with the leaf's and the outermost column's rectangles.
    private static (int Calls, Rect Leaf, Rect Outer) MeasureCalls(int depth)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(Row());
        NodeHandle outer = Box(tree, root, Column());
        NodeHandle parent = outer;
        for (int i = 1; i < depth; i++)
        {
            parent = Box(tree, parent, Column());
        }

        int calls = 0;
        NodeHandle leaf = tree.CreateNode(new LayoutStyle(), (_, _) =>
        {
            calls++;
            return MeasureResult.Of(20, 10);
        });
        tree.AppendChild(parent, leaf);
        LayOut(tree, root, 400, 100);
        return (calls, tree.GetRect(leaf), tree.GetRect(outer));
    }

    // A width query at max-content, as a row asks for an item's base size.
    private static LayoutInput MeasureInput() =>
        new(
            OptionalSize.None,
            true,
            true,
            new OptionalSize(400, 100),
            new AvailableSize(AvailableSpace.MaxContent, AvailableSpace.Definite(100)),
            SizingMode.InherentSize,
            RequestedAxis.Vertical
        );
}
