using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// What layout may not do, and what it costs in steady state (S6b, design §2.4.1, §2.5).
[Collection(UiThreadGroup.Name)]
public sealed class LayoutGuardTests(UiThreadFixture ui)
{
    private static readonly LayoutStyle Percent = new()
    {
        Width = Length.Percent(0.01f),
        Padding = EdgeInsets<LengthPercentage>.All(LengthPercentage.Percent(0.001f)),
    };

    private static readonly LayoutStyle Wrapping = new()
    {
        Algorithm = new LayoutAlgorithm.Flex(
            new FlexProps
            {
                Wrap = FlexWrap.Wrap,
                JustifyContent = new ContentAlignment(AlignContentKeyword.Center),
                ColumnGap = LengthPercentage.Px(2),
                RowGap = LengthPercentage.Px(2),
            }
        ),
    };

    private static readonly LayoutStyle AtRightBottom = new()
    {
        Position = Position.Absolute,
        Inset = new EdgeInsets<LengthPercentageAuto>(
            LengthPercentageAuto.Auto,
            LengthPercentageAuto.Auto,
            LengthPercentageAuto.Px(0),
            LengthPercentageAuto.Px(0)
        ),
    };

    // The grid of the comparison scene (design §3.3, "The shape of P02f"): a fixed, an auto, a flexible, and a minmax() column.
    private static readonly LayoutStyle GridOfFour = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(
            new GridProps { Columns = [Track.Px(120), Track.Auto, Track.Fr(1), Track.MinMax(Track.Px(80), Track.Fr(2))] }
        ),
    };

    private static readonly LayoutStyle SpanTwo = new() { GridColumn = new GridPlacement(GridLine.Auto, GridLine.Span(2)) };

    // A grid with named lines and an automatic repetition, filled densely (P02f's second implementation PR): `[first] 120px
    // repeat(auto-fill, [col] 40px) [last]`.
    private static readonly LayoutStyle GridOfNames = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(
            new GridProps
            {
                Columns = [Track.Line("first"), Track.Px(120), Track.Repeat(Repeat.AutoFill, Track.Line("col"), Track.Px(40)), Track.Line("last")],
                AutoFlow = GridAutoFlow.RowDense,
            }
        ),
    };

    private static readonly LayoutStyle ByName = new() { GridColumn = new GridPlacement(GridLine.Named("col", 2), GridLine.Span("col", 2)) };

    private static readonly LayoutStyle AbsoluteByName = new()
    {
        Position = Position.Absolute,
        GridColumn = new GridPlacement(GridLine.Named("first"), GridLine.Named("last")),
        GridRow = new GridPlacement(GridLine.At(1), GridLine.Auto),
    };

    // The keys and values of the subgrid scene (design §3.3, "P02f2 で入れる形"): a grid of an auto and a flexible column whose
    // rows are subgrids of its columns, as a list of keys and values lays them out.
    private static readonly LayoutStyle GridOfKeys = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Auto, Track.Fr(1)] }),
    };

    private static readonly LayoutStyle SubgridOfColumns = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Subgrid()] }),
        GridColumn = new GridPlacement(GridLine.At(1), GridLine.Span(2)),
    };

    // The parent's names of the keys' lines, and a subgrid of both columns that names them again and places its first leaf by
    // the parent's name.
    private static readonly LayoutStyle GridOfNamedKeys = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(
            new GridProps { Columns = [Track.Line("key"), Track.Auto, Track.Line("value"), Track.Fr(1), Track.Line("end")] }
        ),
    };

    private static readonly LayoutStyle SubgridOfNamedColumns = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(new GridProps { Columns = [Track.Subgrid(Track.Line("k"), Track.Line("v"), Track.Line("e"))] }),
        GridColumn = new GridPlacement(GridLine.At(1), GridLine.Span(2)),
    };

    private static readonly LayoutStyle ByParentName = new() { GridColumn = new GridPlacement(GridLine.Named("value"), GridLine.Auto) };

    // A grid of an auto and a 1fr row filled by columns, whose columns are subgrids of both rows.
    private static readonly LayoutStyle GridOfRows = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(new GridProps { Rows = [Track.Auto, Track.Fr(1)], AutoFlow = GridAutoFlow.Column }),
    };

    private static readonly LayoutStyle SubgridOfRows = new()
    {
        Algorithm = new LayoutAlgorithm.Grid(new GridProps { Rows = [Track.Subgrid()], AutoFlow = GridAutoFlow.Column }),
        GridRow = new GridPlacement(GridLine.At(1), GridLine.Span(2)),
    };

    private static readonly MeasureFunc TenByTen = static (_, _) => MeasureResult.Of(10, 10);

    private static readonly IntrinsicWidthsFunc TenWide = static _ => new IntrinsicWidths(10, 10, DependsOnHeight: false);

    /// <summary>
    /// An aspect ratio that is not finite is none, as one that is not positive is (Issue #1188): through it, a side would be infinite.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of 300 x 100 holding a row with a leaf of 10 x 10, 10 high with an aspect ratio of +Infinity, and a leaf of
    ///   10 x 10 after it.
    ///
    /// Steps:
    /// - Read the style's ratio; lay it out; read the leaves' rectangles.
    ///
    /// Expected:
    /// - The ratio is NaN; (0, 0, 10 x 10) and (10, 0, 10 x 10). With the ratio, the first was infinitely wide and the second at x
    ///   Infinity.
    /// </remarks>
    [Fact]
    public void AspectRatio_NotFinite_IsNone() =>
        ui.Invoke(() =>
        {
            var style = new LayoutStyle { AspectRatio = float.PositiveInfinity, Height = Length.Px(10) };
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle row = Box(tree, root, new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row });
            NodeHandle first = Leaf(tree, row, 10, 10, style);
            NodeHandle second = Leaf(tree, row, 10, 10);

            LayOut(tree, root, 300, 100);

            Assert.True(float.IsNaN(style.AspectRatio));
            Assert.Equal((new Rect(0, 0, 10, 10), new Rect(10, 0, 10, 10)), (tree.GetRect(first), tree.GetRect(second)));
        });

    /// <summary>
    /// Reading or setting a signal, or reading a computed value, during layout fails the invariant, and the pass is closed
    /// afterwards.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Debug build (release ends the process). A signal and a computed value. Three trees whose leaf's measure function
    ///   reads the signal, sets it, or reads the computed value.
    ///
    /// Steps:
    /// - Lay out each tree.
    ///
    /// Expected:
    /// - Each throws <see cref="InvariantViolationException"/>; after them, the signal can be read and set again.
    /// </remarks>
    [Fact]
    public void SignalUseDuringLayout_FailsTheInvariant()
    {
#if !DEBUG
        Assert.Skip("Invariant.Fail ends the process in release builds; this check runs in the Debug configuration.");
#endif
        ui.Invoke(() =>
        {
            Signal<int> signal = Signal.Create(1);
            Computed<int> computed = Computed.Create(() => signal.Get() + 1);
            Action[] uses = [() => _ = signal.Get(), () => signal.Set(2), () => _ = computed.Get()];

            foreach (Action use in uses)
            {
                var tree = new UiTree();
                NodeHandle root = tree.CreateNode(new LayoutStyle());
                NodeHandle leaf = tree.CreateNode(new LayoutStyle(), (_, _) =>
                {
                    use();
                    return MeasureResult.Of(10, 10);
                });
                tree.AppendChild(root, leaf);

                Assert.Throws<InvariantViolationException>(() => LayOut(tree, root, 100, 100));
            }

            signal.Set(5);
            Assert.Equal(6, computed.Get());
        });
    }

    /// <summary>
    /// Setting a signal while a computed value computes throws, in every build: a computed value has no side effects.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A signal; a computed value whose function sets it.
    ///
    /// Steps:
    /// - Read the computed value.
    ///
    /// Expected:
    /// - <see cref="InvalidOperationException"/> (kept by the computed value and thrown by the read); the signal kept its value.
    /// </remarks>
    [Fact]
    public void SetInsideAComputedValue_Throws() =>
        ui.Invoke(() =>
        {
            Signal<int> signal = Signal.Create(1);
            Computed<int> sideEffect = Computed.Create(() =>
            {
                signal.Set(2);
                return 0;
            });

            Assert.Throws<InvalidOperationException>(() => sideEffect.Get());
            Assert.Equal(1, signal.Get());
        });

    /// <summary>
    /// In a tree of about 10,000 nodes, laying out again after one leaf changes allocates nothing in steady state, with CSS's
    /// defaults (stretch, the automatic minimum size), with percentages, with wrapping rows, with children out of the flow, and
    /// with minimums and maximums that are sizing keywords, and in grids, one of them with named lines and four of subgrids (of
    /// columns, of rows, with line names, and nested).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root (column) → 100 rows → 100 leaves each (10,101 nodes), laid out at 2,000 x 2,000. With percent, every leaf other
    ///   than the changed one is 1 % wide with a 0.1 % padding. With wrap, the rows wrap, every other leaf is 30 wide (3,000
    ///   in a row of 2,000: two lines), and the items are centered with a gap of 2. With positioned, every tenth leaf is
    ///   absolutely positioned at its row's right and bottom, and every tenth from the fifth is a hidden row holding 10 leaves
    ///   (row L2). With keywords, every tenth leaf has a minimum width of max-content and every tenth from the fifth a maximum
    ///   width of min-content (row L3). With grid, each row is a grid of four columns (120 px, auto, 1fr, and
    ///   minmax(80px, 2fr)) whose rows the items add, and every seventh leaf spans two columns (row P02f). With grid-named,
    ///   each row is a grid of `[first] 120px repeat(auto-fill, [col] 40px) [last]` filled densely, every seventh leaf is
    ///   placed from the second line named col across two of them, and every eleventh is absolutely positioned from the line
    ///   named first to the line named last (P02f's second implementation PR). With subgrid, the root is a grid of an auto and
    ///   a 1fr column and each row a subgrid of both columns (P02f2): the leaves are keys and values, and the changed leaf, a
    ///   key, sets the auto column of every row. With subgrid-rows, the root is a grid of an auto and a 1fr row filled by
    ///   columns, and each row node a subgrid of both rows filled by columns. With subgrid-named, the parent names its lines,
    ///   each subgrid names them again, and its second leaf is placed by the parent's name. With subgrid-nested, each subgrid
    ///   holds one more subgrid of both columns, which holds the leaves. Warmed up with 20 changes.
    /// - The four subgrid scenes have 10 rows of 20 leaves. There the changed key moves the tracks of every row, so one pass lays
    ///   out every leaf again, not one row: with 10,000 leaves the four scenes took 13 to more than 29 minutes in Debug
    ///   on the CI runner, whose limit is 45. The number of passes stays, since it is what shows storage that grows slowly.
    ///
    /// Steps:
    /// - 1,100 times: set one leaf's width to 10 or 20 in turn, and run the pass. Measure the bytes allocated on this thread in
    ///   the last 1,000.
    ///
    /// Expected:
    /// - 0 bytes; the leaf has the last width.
    /// </remarks>
    [Theory]
    [InlineData("defaults")]
    [InlineData("percent")]
    [InlineData("wrap")]
    [InlineData("positioned")]
    [InlineData("keywords")]
    [InlineData("grid")]
    [InlineData("grid-named")]
    [InlineData("subgrid")]
    [InlineData("subgrid-rows")]
    [InlineData("subgrid-named")]
    [InlineData("subgrid-nested")]
    public void SteadyState_RelayoutAfterOneChange_AllocatesNothing(string scene) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(
                scene switch
                {
                    "subgrid" or "subgrid-nested" => GridOfKeys,
                    "subgrid-rows" => GridOfRows,
                    "subgrid-named" => GridOfNamedKeys,
                    _ => Column(),
                }
            );
            NodeHandle target = default;
            (int rows, int leaves) = scene.StartsWith("subgrid", StringComparison.Ordinal) ? (10, 20) : (100, 100);
            for (int r = 0; r < rows; r++)
            {
                LayoutStyle rowStyle = scene switch
                {
                    "wrap" => Wrapping,
                    "grid" => GridOfFour,
                    "grid-named" => GridOfNames,
                    "subgrid" or "subgrid-nested" => SubgridOfColumns,
                    "subgrid-rows" => SubgridOfRows,
                    "subgrid-named" => SubgridOfNamedColumns,
                    _ => Row(),
                };
                NodeHandle row = Box(tree, root, rowStyle);
                if (scene == "subgrid-nested")
                {
                    row = Box(tree, row, SubgridOfColumns);
                }

                for (int c = 0; c < leaves; c++)
                {
                    LayoutStyle style = scene switch
                    {
                        "percent" => Percent,
                        "wrap" => new LayoutStyle { Width = Length.Px(30) },
                        "positioned" when c % 10 == 0 => AtRightBottom,
                        "positioned" when c % 10 == 5 => new LayoutStyle { Hidden = true },
                        "keywords" when c % 10 == 0 => new LayoutStyle { MinWidth = Length.MaxContent },
                        "keywords" when c % 10 == 5 => new LayoutStyle { MaxWidth = Length.MinContent },
                        "grid" when c % 7 == 0 && !(r == 50 && c == 50) => SpanTwo,
                        "grid-named" when c % 7 == 0 && !(r == 50 && c == 50) => ByName,
                        "grid-named" when c % 11 == 0 && !(r == 50 && c == 50) => AbsoluteByName,
                        "subgrid-named" when c == 1 => ByParentName,
                        _ => new LayoutStyle(),
                    };
                    NodeHandle leaf = scene == "positioned" && c % 10 == 5 ? tree.CreateNode(style) : tree.CreateNode(style, TenByTen, TenWide);
                    tree.AppendChild(row, leaf);
                    if (scene == "positioned" && c % 10 == 5)
                    {
                        for (int h = 0; h < 10; h++)
                        {
                            tree.AppendChild(leaf, tree.CreateNode(new LayoutStyle(), TenByTen, TenWide));
                        }
                    }

                    if (r == rows / 2 && c == leaves / 2)
                    {
                        target = leaf;
                    }
                }
            }

            LayOut(tree, root, 2_000, 2_000);
            var narrow = new LayoutStyle { Width = Length.Px(10) };
            var wide = new LayoutStyle { Width = Length.Px(20) };
            for (int i = 0; i < 20; i++)
            {
                tree.SetStyle(target, i % 2 == 0 ? wide : narrow);
                LayoutEngine.RunLayoutPass(tree);
            }

            PerformanceAssert.DoesNotAllocate(1_000, i =>
            {
                tree.SetStyle(target, i % 2 == 0 ? wide : narrow);
                LayoutEngine.RunLayoutPass(tree);
            });

            Assert.Equal(10, tree.GetRect(target).Width);
        });

    /// <summary>
    /// In the same tree, laying out again after one leaf's content changes allocates nothing in steady state, whether the
    /// change stops at the leaf (the same size) or goes on to its row (a new size): the kept values of row L5 reuse their
    /// storage.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - root (column) → 100 rows → 100 leaves each (10,101 nodes) with CSS's defaults, laid out at 2,000 x 2,000. The changed
    ///   leaf's content is 10 x 10, or with "new size" 10 or 20 wide in turn. Warmed up with 20 changes.
    ///
    /// Steps:
    /// - 1,100 times: change the leaf's content, invalidate it (a text change), and run the pass. Measure the bytes allocated
    ///   on this thread in the last 1,000. Nothing takes the paint updates yet (a later row): the leaf stays in them once.
    ///
    /// Expected:
    /// - 0 bytes; the leaf has the last width.
    /// </remarks>
    [Theory]
    [InlineData("same size")]
    [InlineData("new size")]
    public void SteadyState_RelayoutAfterAContentChange_AllocatesNothing(string change) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle target = default;
            float width = 10;
            for (int r = 0; r < 100; r++)
            {
                NodeHandle row = Box(tree, root, Row());
                for (int c = 0; c < 100; c++)
                {
                    NodeHandle leaf =
                        r == 50 && c == 50
                            ? tree.CreateNode(
                                new LayoutStyle(),
                                (_, _) => MeasureResult.Of(width, 10),
                                _ => new IntrinsicWidths(width, width, DependsOnHeight: false)
                            )
                            : tree.CreateNode(new LayoutStyle(), TenByTen, TenWide);
                    tree.AppendChild(row, leaf);
                    if (r == 50 && c == 50)
                    {
                        target = leaf;
                    }
                }
            }

            LayOut(tree, root, 2_000, 2_000);
            bool newSize = change == "new size";
            void Change(int i)
            {
                width = newSize && i % 2 == 0 ? 20 : 10;
                Invalidation.Invalidate(tree, target, ChangeKind.TextContent);
                LayoutEngine.RunLayoutPass(tree);
            }

            for (int i = 0; i < 20; i++)
            {
                Change(i);
            }

            PerformanceAssert.DoesNotAllocate(1_000, Change);

            Assert.Equal(10, tree.GetRect(target).Width);
        });
}
