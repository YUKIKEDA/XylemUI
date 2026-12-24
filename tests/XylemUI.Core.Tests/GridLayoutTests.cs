using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// Grid layouts that Chrome's XML tests cannot write (design §3.3, "The shape of P02f"): CSS drops the declaration, or computes
// one value from another, before the layout sees it.
[Collection(UiThreadGroup.Name)]
public sealed class GridLayoutTests(UiThreadFixture ui)
{
    /// <summary>
    /// A track list with an automatic repetition and a track without a length or a percentage is ignored, as CSS ignores it: the
    /// grid has no explicit column (CSS Grid §7.2.3.2). Chrome drops such a declaration when it parses it, so no XML test can
    /// hold it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a grid whose columns are `auto repeat(auto-fill, 50px)`, with two leaves of 10 x 10.
    ///
    /// Steps:
    /// - Lay it out; read the leaves' rectangles.
    ///
    /// Expected:
    /// - (0, 0, 300 x 10) and (0, 10, 300 x 10): one implicit auto column, each leaf in a row of its own.
    /// </remarks>
    [Fact]
    public void AutoRepetition_WithAnAutoTrack_IgnoresTheTrackList() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle grid = Box(
                tree,
                root,
                new LayoutStyle
                {
                    Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Auto, Track.Repeat(Repeat.AutoFill, Track.Px(50))] }),
                }
            );
            NodeHandle first = Leaf(tree, grid, 10, 10);
            NodeHandle second = Leaf(tree, grid, 10, 10);

            LayOut(tree, root, 300, 100);

            Assert.Equal((new Rect(0, 0, 300, 10), new Rect(0, 10, 300, 10)), (tree.GetRect(first), tree.GetRect(second)));
        });

    /// <summary>
    /// The names of an ignored track list name no line: a child placed by such a name goes to the implicit lines after the
    /// explicit grid, which has no track, as CSS drops the whole declaration (PR #658's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a grid whose columns are `[a] auto repeat(auto-fill, 50px)`, with one leaf of 10 x 10
    ///   placed at the line named a.
    ///
    /// Steps:
    /// - Lay it out; read the leaf's rectangle.
    ///
    /// Expected:
    /// - (145, 0, 155 x 10): no line is named a, so the leaf starts at the first implicit line after the empty explicit grid,
    ///   in the second of two auto columns; the 290 left after the leaf's 10 is shared between them. With the names of the
    ///   ignored list, the leaf would take the only column: (0, 0, 300 x 10).
    /// </remarks>
    [Fact]
    public void IgnoredTrackList_NamesNoLine() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle grid = Box(
                tree,
                root,
                new LayoutStyle
                {
                    Algorithm = new LayoutAlgorithm.Grid(
                        new GridProps { Columns = [Track.Line("a"), Track.Auto, Track.Repeat(Repeat.AutoFill, Track.Px(50))] }
                    ),
                }
            );
            NodeHandle leaf = Leaf(tree, grid, 10, 10, new LayoutStyle { GridColumn = new GridPlacement(GridLine.Named("a"), GridLine.Auto) });

            LayOut(tree, root, 300, 100);

            Assert.Equal(new Rect(145, 0, 155, 10), tree.GetRect(leaf));
        });

    /// <summary>
    /// An item that scrolls horizontally only has a minimum contribution of 0 to its columns (CSS Grid §6.6). CSS computes a
    /// visible overflow next to a hidden one to auto, so no XML test has a box hidden in one axis and visible in the other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a grid 50 wide with one auto column, and an item whose overflow is hidden horizontally
    ///   and visible vertically, holding a leaf of 100 x 10.
    ///
    /// Steps:
    /// - Lay it out; read the item's rectangle.
    ///
    /// Expected:
    /// - (0, 0, 50 x 10): the column fits the grid, as the item's minimum contribution is 0, not the leaf's 100.
    /// </remarks>
    [Fact]
    public void ItemScrollingHorizontallyOnly_HasNoMinimumContribution() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle grid = Box(
                tree,
                root,
                new LayoutStyle { Width = Length.Px(50), Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Auto] }) }
            );
            NodeHandle item = Box(tree, grid, new LayoutStyle { OverflowX = Overflow.Hidden });
            _ = Leaf(tree, item, 100, 10, Fixed(100, 10));

            LayOut(tree, root, 300, 100);

            Assert.Equal(new Rect(0, 0, 50, 10), tree.GetRect(item));
        });

    /// <summary>
    /// Nesting a subgrid one level deeper adds a fixed number of layout runs to a relayout, not a multiple of them: a subgrid's
    /// export and measurements are reused within one layout pass for the same frame (design §3.3, question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - For each depth d from 1 to 6: a grid of an auto and a 1fr column, window 400 x 400, with 4 rows; each row is d nested
    ///   subgrids of the columns, the innermost holding two leaves of 10 x 10. The first row's first leaf is w wide (10).
    ///   Laid out. A hook counts the runs.
    ///
    /// Steps:
    /// - Set w to 20, invalidate that leaf, and run the pass; count the runs.
    ///
    /// Expected:
    /// - From depth 4 on, the runs added by one more level are no more than those added from depth 2 to 3 (51, 75, 103, 131,
    ///   159, 187 runs: 28 a level; without the reuse they doubled, 51, 91, 171, 323, 611, 1,163).
    /// </remarks>
    [Fact]
    public void NestedSubgrids_AddRunsLinearlyWithTheDepth() =>
        ui.Invoke(() =>
        {
            int[] runs = new int[7];
            for (int depth = 1; depth <= 6; depth++)
            {
                runs[depth] = RelayoutRuns(depth);
            }

            int step = runs[3] - runs[2];
            for (int depth = 4; depth <= 6; depth++)
            {
                Assert.True(runs[depth] - runs[depth - 1] <= step, $"runs by depth: {string.Join(", ", runs[1..])}");
            }
        });

    private static int RelayoutRuns(int depth)
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(
            new LayoutStyle { Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Auto, Track.Fr(1)] }) }
        );
        var pair = new LayoutStyle
        {
            Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Subgrid()] }),
            GridColumn = new GridPlacement(GridLine.At(1), GridLine.Span(2)),
        };
        float width = 10;
        NodeHandle target = default;
        for (int r = 0; r < 4; r++)
        {
            NodeHandle parent = root;
            for (int d = 0; d < depth; d++)
            {
                parent = Box(tree, parent, pair);
            }

            for (int c = 0; c < 2; c++)
            {
                NodeHandle leaf =
                    r == 0 && c == 0
                        ? tree.CreateNode(new LayoutStyle(), (_, _) => MeasureResult.Of(width, 10))
                        : tree.CreateNode(new LayoutStyle(), static (_, _) => MeasureResult.Of(10, 10));
                tree.AppendChild(parent, leaf);
                target = r == 0 && c == 0 ? leaf : target;
            }
        }

        LayOut(tree, root, 400, 400);
        int count = 0;
        tree.LayoutRunHook = _ => count++;
        width = 20;
        Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
        LayoutEngine.RunLayoutPass(tree);
        return count;
    }

    /// <summary>
    /// A subgrid's export and measurements kept in one layout request do not answer the next pass: a style change, a content
    /// change, and a child added in a nested subgrid each give the new key column (design §3.3, question 9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid of an auto and a 1fr column, window 200 x 200, with 2 rows; each row is a subgrid of both columns holding a
    ///   subgrid of both columns, which holds a key and a value. Row 0's key is 10 x 10 by its style; row 1's key measures w x 10
    ///   (w = 10); the values are 10 x 10. Laid out.
    ///
    /// Steps:
    /// - Set row 0's key to 30 x 10 by its style; run the pass.
    /// - Set w to 40, invalidate row 1's key; run the pass.
    /// - Append a leaf of 50 x 10 to row 0's inner subgrid; run the pass.
    ///
    /// Expected:
    /// - Both values start at x 30, then at x 40, then at x 50.
    /// </remarks>
    [Fact]
    public void KeptSubgridResults_DoNotAnswerTheNextPass() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(KeyValueGrid());
            float width = 10;
            NodeHandle inner0 = NestedPair(tree, root);
            NodeHandle key0 = Box(tree, inner0, Fixed(10, 10));
            NodeHandle value0 = Box(tree, inner0, Fixed(10, 10));
            NodeHandle inner1 = NestedPair(tree, root);
            NodeHandle key1 = tree.CreateNode(new LayoutStyle(), (_, _) => MeasureResult.Of(width, 10));
            tree.AppendChild(inner1, key1);
            NodeHandle value1 = Box(tree, inner1, Fixed(10, 10));
            LayOut(tree, root, 200, 200);

            tree.SetStyle(key0, Fixed(30, 10));
            LayoutEngine.RunLayoutPass(tree);
            Assert.Equal((30f, 30f), (tree.GetRect(value0).X, tree.GetRect(value1).X));

            width = 40;
            Invalidation.Invalidate(tree, key1, ChangeKind.TextContent);
            LayoutEngine.RunLayoutPass(tree);
            Assert.Equal((40f, 40f), (tree.GetRect(value0).X, tree.GetRect(value1).X));

            _ = Box(tree, inner0, Fixed(50, 10));
            LayoutEngine.RunLayoutPass(tree);
            Assert.Equal((50f, 50f), (tree.GetRect(value0).X, tree.GetRect(value1).X));
        });

    /// <summary>
    /// Two layout requests in one pass, a window's root and a popup's, each with nested subgrids, keep apart what each request
    /// reuses.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two roots, each a grid of an auto and a 1fr column holding a subgrid of both columns, which holds a subgrid of both
    ///   columns with a key and a value of 10 x 10. Root A's key is 10 wide, root B's 30. A is the window's root and B a popup's, both 200 x 200.
    ///
    /// Steps:
    /// - Run one pass; set A's key to 20 wide and B's to 40, give both their size again, and run one pass.
    ///
    /// Expected:
    /// - A's value starts at x 10 and B's at x 30; after the second pass at x 20 and x 40.
    /// </remarks>
    [Fact]
    public void TwoRequestsInOnePass_EachHasItsOwnSubgridResults() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle rootA = tree.CreateNode(KeyValueGrid());
            NodeHandle innerA = NestedPair(tree, rootA);
            NodeHandle keyA = Box(tree, innerA, Fixed(10, 10));
            NodeHandle valueA = Box(tree, innerA, Fixed(10, 10));
            NodeHandle rootB = tree.CreateNode(KeyValueGrid());
            NodeHandle innerB = NestedPair(tree, rootB);
            NodeHandle keyB = Box(tree, innerB, Fixed(30, 10));
            NodeHandle valueB = Box(tree, innerB, Fixed(10, 10));
            Invalidation.NotifyWindowResized(tree, rootA, new Size(200, 200));
            Invalidation.NotifyPopupResized(tree, rootB, new Size(200, 200));
            LayoutEngine.RunLayoutPass(tree);
            Assert.Equal((10f, 30f), (tree.GetRect(valueA).X, tree.GetRect(valueB).X));

            tree.SetStyle(keyA, Fixed(20, 10));
            tree.SetStyle(keyB, Fixed(40, 10));
            Invalidation.NotifyWindowResized(tree, rootA, new Size(200, 200));
            Invalidation.NotifyPopupResized(tree, rootB, new Size(200, 200));
            LayoutEngine.RunLayoutPass(tree);
            Assert.Equal((20f, 40f), (tree.GetRect(valueA).X, tree.GetRect(valueB).X));
        });

    private static LayoutStyle KeyValueGrid() =>
        new() { Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Auto, Track.Fr(1)] }) };

    // A subgrid of both columns in parent, holding another; returns the inner one.
    private static NodeHandle NestedPair(UiTree tree, NodeHandle parent)
    {
        var pair = new LayoutStyle
        {
            Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Subgrid()] }),
            GridColumn = new GridPlacement(GridLine.At(1), GridLine.Span(2)),
        };
        return Box(tree, Box(tree, parent, pair), pair);
    }
}
