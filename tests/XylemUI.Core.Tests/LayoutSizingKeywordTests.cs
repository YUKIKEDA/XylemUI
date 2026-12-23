using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// Minimums and maximums that are sizing keywords (design §3.2, row L3) where Chrome's tests do not reach: a root, whose
// keywords the layout pass resolves against the window, and a change of content under a keyword.
[Collection(UiThreadGroup.Name)]
public sealed class LayoutSizingKeywordTests(UiThreadFixture ui)
{
    /// <summary>
    /// An auto column takes its items' keyword limits (Issue #1188): a minimum width of max-content raises the item's contribution,
    /// and a maximum width of min-content lowers it, so the column is as wide as its item.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a grid 300 wide with an auto column and a column of 10, packed at the start (so that the auto
    ///   column does not stretch); in two runs, a leaf of 60 x 10 in the
    ///   auto column, 20 wide with a minimum width of max-content, then 80 wide with a maximum width of min-content; a leaf of
    ///   10 x 10 in the column of 10.
    ///
    /// Steps:
    /// - Lay each out; read the first leaf's width and the second leaf's x.
    ///
    /// Expected:
    /// - (60, 60) in both runs. Without the limits in the track sizing, the column is 20 and then 80 wide.
    /// </remarks>
    [Fact]
    public void GridAutoColumn_ItemKeywordLimits_SizeTheColumn() =>
        ui.Invoke(() =>
        {
            LayoutStyle[] firsts =
            [
                new LayoutStyle { Width = Length.Px(20), MinWidth = Length.MaxContent },
                new LayoutStyle { Width = Length.Px(80), MaxWidth = Length.MinContent },
            ];
            foreach (LayoutStyle first in firsts)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Column());
                NodeHandle grid = Box(
                    tree,
                    root,
                    new LayoutStyle
                    {
                        Width = Length.Px(300),
                        Algorithm = new LayoutAlgorithm.Grid(
                            new GridProps { Columns = [Track.Auto, Track.Px(10)], JustifyContent = new ContentAlignment(AlignContentKeyword.Start) }
                        ),
                    }
                );
                NodeHandle item = Leaf(tree, grid, 60, 10, first);
                NodeHandle next = Leaf(tree, grid, 10, 10);

                LayOut(tree, root, 300, 100);

                Assert.Equal((60f, 60f), (tree.GetRect(item).Width, tree.GetRect(next).X));
            }
        });

    /// <summary>
    /// An auto-sized item's keyword limits bound its content contributions to the tracks it spans (Issue #1188): a maximum width of
    /// min-content keeps an auto column, and two auto columns it spans, at the item's min-content width, and a minimum width of
    /// max-content raises a min-content column to the item's max-content width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a grid 300 wide packed at the start (so that no auto column stretches); its first item has no
    ///   width of its own and holds a leaf whose min-content width is 30 and whose max-content width is 60; a leaf of 10 x 10 follows
    ///   in the last column.
    /// - Three runs: columns auto and 10 with the item's maximum width min-content; columns auto, auto and 10 with the item spanning
    ///   the two auto columns and the same maximum; columns min-content and 10 with the item's minimum width max-content.
    ///
    /// Steps:
    /// - Lay each out; read the item's width and the last leaf's x.
    ///
    /// Expected:
    /// - (30, 30), (30, 30), and (60, 60). Without the limits in the content contributions, the columns are 60, 60, and 30 wide.
    /// </remarks>
    [Fact]
    public void GridItem_AutoWidth_KeywordLimitsBoundItsContributions() =>
        ui.Invoke(() =>
        {
            (TrackSize[] Columns, LayoutStyle Item, float Expected)[] runs =
            [
                ([Track.Auto, Track.Px(10)], new LayoutStyle { MaxWidth = Length.MinContent }, 30),
                (
                    [Track.Auto, Track.Auto, Track.Px(10)],
                    new LayoutStyle { MaxWidth = Length.MinContent, GridColumn = new GridPlacement(GridLine.At(1), GridLine.Span(2)) },
                    30
                ),
                ([Track.MinContent, Track.Px(10)], new LayoutStyle { MinWidth = Length.MaxContent }, 60),
            ];
            foreach ((TrackSize[] columns, LayoutStyle itemStyle, float expected) in runs)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(Column());
                NodeHandle grid = Box(
                    tree,
                    root,
                    new LayoutStyle
                    {
                        Width = Length.Px(300),
                        Algorithm = new LayoutAlgorithm.Grid(
                            new GridProps
                            {
                                Columns = [.. columns.Select(GridTrack.FromTrackSize)],
                                JustifyContent = new ContentAlignment(AlignContentKeyword.Start),
                            }
                        ),
                    }
                );
                NodeHandle item = Box(tree, grid, itemStyle);
                _ = WrappingLeaf(tree, item);
                NodeHandle next = Leaf(
                    tree,
                    grid,
                    10,
                    10,
                    new LayoutStyle { GridColumn = new GridPlacement(GridLine.At(columns.Length), GridLine.Auto) }
                );

                LayOut(tree, root, 300, 100);

                Assert.Equal((expected, expected), (tree.GetRect(item).Width, tree.GetRect(next).X));
            }
        });

    /// <summary>
    /// An auto-sized item's keyword limit of a width sets the width its height is measured at when the rows are sized (Issue #1188):
    /// an item capped at its min-content width in a column of 100 wraps, and its auto row takes the wrapped height.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a grid with one column of 100 and auto rows, packed at the start; its first item has no size of
    ///   its own, a maximum width of min-content, and holds a leaf whose content widths are 30 and 60 and which is 20 high below 60
    ///   wide and 10 high otherwise; a leaf of 10 x 10 in the second row.
    ///
    /// Steps:
    /// - Lay it out; read the item's size and the second leaf's y.
    ///
    /// Expected:
    /// - The item is 30 x 20, and the second row starts at 20. Without the limit when the row is sized, the row is 10 high.
    /// </remarks>
    [Fact]
    public void GridItem_AutoWidth_KeywordLimitSetsTheHeightOfItsRow() =>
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
                        new GridProps { Columns = [Track.Px(100)], AlignContent = new ContentAlignment(AlignContentKeyword.Start) }
                    ),
                }
            );
            NodeHandle item = Box(tree, grid, new LayoutStyle { MaxWidth = Length.MinContent });
            _ = WrappingLeaf(tree, item);
            NodeHandle next = Leaf(tree, grid, 10, 10);

            LayOut(tree, root, 300, 100);

            Assert.Equal((30f, 20f, 20f), (tree.GetRect(item).Width, tree.GetRect(item).Height, tree.GetRect(next).Y));
        });

    /// <summary>
    /// A grid item takes its keyword limits, as an item of a column or a row does (Issue #1188): a minimum width of max-content
    /// overflows its track, and a maximum width of min-content caps its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a grid 100 wide with one column of 20; two leaves of 60 x 10 in it, the first with a minimum
    ///   width of max-content, the second 80 wide with a maximum width of min-content.
    ///
    /// Steps:
    /// - Lay it out; read the leaves' widths.
    ///
    /// Expected:
    /// - 60 and 60. Without the limits, 20 (the track) and 80.
    /// </remarks>
    [Fact]
    public void GridItem_KeywordLimits_BoundItsWidth() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle grid = Box(
                tree,
                root,
                new LayoutStyle { Width = Length.Px(100), Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Px(20)] }) }
            );
            NodeHandle wide = Leaf(tree, grid, 60, 10, new LayoutStyle { MinWidth = Length.MaxContent });
            NodeHandle capped = Leaf(tree, grid, 60, 10, new LayoutStyle { Width = Length.Px(80), MaxWidth = Length.MinContent });

            LayOut(tree, root, 300, 100);

            Assert.Equal((60f, 60f), (tree.GetRect(wide).Width, tree.GetRect(capped).Width));
        });

    /// <summary>
    /// A block root takes its keyword limits against the window: a maximum width of min-content and a minimum height of stretch.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Root: block, maximum width min-content, minimum height stretch, window 300 x 100. Its one child is a leaf whose content
    ///   widths are 30 and 60 and whose content is 10 high at any width.
    ///
    /// Steps:
    /// - Lay the tree out.
    ///
    /// Expected:
    /// - The root is 30 wide (its min-content width, not the window's 300) and 100 high (the window, not the leaf's 10).
    /// </remarks>
    [Fact]
    public void RootKeywordLimits_ResolveAgainstTheWindow() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle { MaxWidth = Length.MinContent, MinHeight = Length.Stretch });
            NodeHandle leaf = tree.CreateNode(
                new LayoutStyle(),
                (known, available) => MeasureResult.Of(Maybe.Or(known.Width, available.Width.Kind == AvailableSpaceKind.MinContent ? 30 : 60), 10),
                _ => new IntrinsicWidths(30, 60, DependsOnHeight: false)
            );
            tree.AppendChild(root, leaf);

            LayOut(tree, root, 300, 100);

            Assert.Equal(new Rect(0, 0, 30, 100), tree.GetRect(root));
        });

    /// <summary>
    /// A node of a fixed size with a minimum width of max-content is no structural boundary: a change of its content changes
    /// its width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Root: block, window 300 x 100. Its child B is 10 x 10 with a minimum width of max-content, and holds leaf L, whose
    ///   content widths are both 40. Laid out: B is 40 wide.
    ///
    /// Steps:
    /// - Make L's content widths 60, invalidate it, and run the pass.
    ///
    /// Expected:
    /// - B is 60 wide.
    /// </remarks>
    [Fact]
    public void ContentChange_UnderAMinimumOfMaxContent_ChangesTheFixedSize() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle box = Box(tree, root, Fixed(10, 10) with { MinWidth = Length.MaxContent });
            float width = 40;
            NodeHandle leaf = tree.CreateNode(
                new LayoutStyle(),
                (_, _) => MeasureResult.Of(width, 10),
                _ => new IntrinsicWidths(width, width, DependsOnHeight: false)
            );
            tree.AppendChild(box, leaf);
            LayOut(tree, root, 300, 100);
            Assert.Equal(40, tree.GetRect(box).Width);

            width = 60;
            Invalidation.Invalidate(tree, leaf, ChangeKind.TextContent);
            LayoutEngine.RunLayoutPass(tree);

            Assert.Equal(60, tree.GetRect(box).Width);
        });

    // A leaf whose min-content width is 30 and max-content width 60, 20 high below 60 wide and 10 high otherwise.
    private static NodeHandle WrappingLeaf(UiTree tree, NodeHandle parent)
    {
        NodeHandle leaf = tree.CreateNode(
            new LayoutStyle(),
            static (known, available) =>
            {
                float width = Maybe.Or(
                    known.Width,
                    available.Width.Kind switch
                    {
                        AvailableSpaceKind.MinContent => 30,
                        AvailableSpaceKind.Definite => Math.Clamp(available.Width.Value, 30, 60),
                        _ => 60,
                    }
                );
                return MeasureResult.Of(width, width < 60 ? 20 : 10);
            },
            static _ => new IntrinsicWidths(30, 60, DependsOnHeight: false)
        );
        tree.AppendChild(parent, leaf);
        return leaf;
    }
}
