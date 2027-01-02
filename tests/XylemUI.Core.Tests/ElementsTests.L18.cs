using static XylemUI.Elements;

namespace XylemUI.Tests;

// Row L18's public methods of a flex item (design §2.13, "伸び縮み"): FlexGrow, FlexShrink, FlexBasis, and Flex write the fields of
// the node's layout style that the flex layout already reads (design §3.2).
public sealed partial class ElementsTests
{
    public static TheoryData<string> L18FixtureNames =>
        [
            "flex/flex_basis_flex_grow_row__border_box_ltr",
            "flex/flex_basis_flex_shrink_row__border_box_ltr",
            "flex/flex_grow_less_than_factor_one__border_box_ltr",
            "flex/flex_shrink_to_zero__border_box_ltr",
        ];

    /// <summary>
    /// A Taffy test of grow, shrink, and basis written with the three public methods lays out as Chrome does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The named Taffy test, built with <c>FlexGrow</c>, <c>FlexShrink</c>, and <c>FlexBasis</c> (<see cref="BuildL18Scene"/>).
    ///
    /// Steps:
    /// - Mount it in a block, which keeps its size; compare its rectangles with the test's expectations.
    ///
    /// Expected:
    /// - No difference.
    /// </remarks>
    /// <param name="name">The Taffy test.</param>
    [Theory]
    [MemberData(nameof(L18FixtureNames))]
    public void L18FlexMethods_TaffyScene_MatchesChrome(string name) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element root = default;

            // A block holds the test's root at its own size: in a row, the 500 wide root of flex_grow_less_than_factor_one would shrink
            // to the scene's 200.
            scene.Mount(() => Box(root = BuildL18Scene(name)));

            IReadOnlyList<string> differences = TaffyFixture.CompareBuilt(name, scene.Tree, root.Node);
            Assert.True(differences.Count == 0, $"{name}\n{string.Join('\n', differences)}");
            scene.Dispose();
        });

    /// <summary>
    /// The three methods write the grow and shrink factors and the basis, in pixels or auto for <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row holding a box.
    ///
    /// Steps:
    /// - Call <c>FlexGrow(2.5)</c>, <c>FlexShrink(0)</c>, and <c>FlexBasis(30)</c>; read the style; call <c>FlexBasis(null)</c>; read
    ///   the basis.
    ///
    /// Expected:
    /// - 2.5, 0, and 30 pixels; then auto.
    /// </remarks>
    [Fact]
    public void FlexMethods_WriteTheFactorsAndTheBasis() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => Row(box = Box()));

            _ = box.FlexGrow(2.5f).FlexShrink(0).FlexBasis(30);
            LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
            Assert.Equal((2.5f, 0f, Length.Px(30)), (style.FlexGrow, style.FlexShrink, style.FlexBasis));

            _ = box.FlexBasis(null);
            Assert.Equal(Length.Auto, scene.Tree.Nodes.GetRef(box.Node).Layout.Style.FlexBasis);
            scene.Dispose();
        });

    /// <summary>
    /// A negative or not finite value throws, naming the argument, and leaves the style as it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row holding a box.
    ///
    /// Steps:
    /// - Call each of the four methods with -1, NaN, and positive infinity; read the style.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/> naming <c>grow</c>, <c>shrink</c>, <c>basis</c>, or <c>grow</c>
    ///   (<c>Flex</c>); the style keeps
    ///   grow 0, shrink 1, and the basis auto.
    /// </remarks>
    [Fact]
    public void FlexMethods_NegativeOrNotFinite_ThrowAndKeepTheStyle() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => Row(box = Box()));

            var names = new List<string?>();
            foreach (float bad in (ReadOnlySpan<float>)[-1, float.NaN, float.PositiveInfinity])
            {
                names.Add(Assert.Throws<ArgumentOutOfRangeException>(() => box.FlexGrow(bad)).ParamName);
                names.Add(Assert.Throws<ArgumentOutOfRangeException>(() => box.FlexShrink(bad)).ParamName);
                names.Add(Assert.Throws<ArgumentOutOfRangeException>(() => box.FlexBasis(bad)).ParamName);
                names.Add(Assert.Throws<ArgumentOutOfRangeException>(() => box.Flex(bad)).ParamName);
            }

            LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
            Assert.Equal(["grow", "shrink", "basis", "grow", "grow", "shrink", "basis", "grow", "grow", "shrink", "basis", "grow"], names);
            Assert.Equal((0f, 1f, Length.Auto), (style.FlexGrow, style.FlexShrink, style.FlexBasis));
            scene.Dispose();
        });

    /// <summary>
    /// The value a field already holds writes nothing, allocates nothing, and marks nothing: no new style, no mark, no layout root,
    /// and no frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row holding a box that grows by 1, and a box of <c>Flex(2)</c>, laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Call <c>FlexGrow(1)</c>, <c>FlexShrink(1)</c>, and <c>FlexBasis(null)</c> on the first box and <c>Flex(2)</c> on the second
    ///   once to warm them up; then again, counting the bytes allocated; read both styles' versions, the boxes' marks, the layout
    ///   roots, and the frame asked for.
    ///
    /// Expected:
    /// - 0 bytes; the version as before, no mark, no layout root, and no frame.
    /// </remarks>
    [Fact]
    public void FlexMethods_SameValue_WriteNothingAndAllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element flex = default;
            scene.Mount(() => Row(box = Box().Width(10).Height(10).FlexGrow(1), flex = Box().Height(10).Flex(2)));
            scene.Scheduler.Run();
            Assert.False(scene.Scheduler.Pending);
            ulong version = scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle;
            ulong flexVersion = scene.Tree.Nodes.GetRef(flex.Node).Versions.LayoutStyle;
            _ = box.FlexGrow(1).FlexShrink(1).FlexBasis(null);
            _ = flex.Flex(2);

            PerformanceAssert.EndBackgroundGc();
            long before = GC.GetAllocatedBytesForCurrentThread();
            _ = box.FlexGrow(1).FlexShrink(1).FlexBasis(null);
            _ = flex.Flex(2);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(
                (0L, version, flexVersion, DirtyFlags.None, DirtyFlags.None, 0, false),
                (
                    allocated,
                    scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle,
                    scene.Tree.Nodes.GetRef(flex.Node).Versions.LayoutStyle,
                    scene.Tree.Nodes.GetRef(box.Node).Dirty.SelfDirty,
                    scene.Tree.Nodes.GetRef(flex.Node).Dirty.SelfDirty,
                    scene.Tree.MainWindow.LayoutRoots.Count,
                    scene.Scheduler.Pending
                )
            );
            scene.Dispose();
        });

    /// <summary>
    /// Two growing children share a row's free room from their own widths, and by the ratio alone with a basis of 0, as the XML
    /// documentation's example says; a child that grows alone takes the rest of the row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of three rows 100 wide: boxes 10 and 30 wide that both grow by 1; the same with <c>FlexBasis(0)</c>; a box 10 wide
    ///   and a box 30 wide that grows.
    ///
    /// Steps:
    /// - Mount; read the boxes' widths.
    ///
    /// Expected:
    /// - 40 and 60 (each gets half of the 60 left); 50 and 50; 10 and 90.
    /// </remarks>
    [Fact]
    public void FlexGrow_SharesFromTheWidths_AndByTheRatioWithABasisOf0() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] boxes = new Element[6];
            scene.Mount(() =>
                Column(
                    Row(boxes[0] = Box().Width(10).FlexGrow(1), boxes[1] = Box().Width(30).FlexGrow(1)).Width(100),
                    Row(boxes[2] = Box().Width(10).FlexGrow(1).FlexBasis(0), boxes[3] = Box().Width(30).FlexGrow(1).FlexBasis(0)).Width(100),
                    Row(boxes[4] = Box().Width(10), boxes[5] = Box().Width(30).FlexGrow(1)).Width(100)
                )
            );

            Assert.Equal([40f, 60f, 50f, 50f, 10f, 90f], Array.ConvertAll(boxes, box => scene.Tree.GetRect(box.Node).Width));
            scene.Dispose();
        });

    /// <summary>
    /// In a row too narrow for its children, a child of shrink 0 keeps its width and the other shrinks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row 100 wide holding two boxes 60 wide, the first of shrink 0.
    ///
    /// Steps:
    /// - Mount; read the boxes' widths.
    ///
    /// Expected:
    /// - 60 and 40.
    /// </remarks>
    [Fact]
    public void FlexShrink_0_KeepsTheChildsWidthInANarrowRow() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element kept = default;
            Element shrunk = default;
            scene.Mount(() => Row(kept = Box().Width(60).FlexShrink(0), shrunk = Box().Width(60)).Width(100));

            Assert.Equal((60f, 40f), (scene.Tree.GetRect(kept.Node).Width, scene.Tree.GetRect(shrunk.Node).Width));
            scene.Dispose();
        });

    /// <summary>
    /// A child of a block or a grid keeps the values, which move nothing there, and they work when the child is in a row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a block 100 wide holding a box 20 wide, and a grid of one column of 100 holding a box 20 wide; both boxes grow by
    ///   1, shrink by 0, and have the basis 50.
    ///
    /// Steps:
    /// - Mount; read both boxes' rectangles and styles.
    ///
    /// Expected:
    /// - Both boxes at x 0 and 20 wide, as without the values; each style holds grow 1, shrink 0, and the basis 50.
    /// </remarks>
    [Fact]
    public void FlexMethods_OnAChildOfABlockOrAGrid_KeepTheValuesAndMoveNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element inBlock = default;
            Element inGrid = default;
            scene.Mount(() =>
                Column(
                    Box(inBlock = Box().Width(20).Height(10).FlexGrow(1).FlexShrink(0).FlexBasis(50)).Width(100),
                    Grid([Track.Px(100)], [Track.Px(10)], inGrid = Box().Width(20).Height(10).FlexGrow(1).FlexShrink(0).FlexBasis(50))
                )
            );

            foreach (Element box in (ReadOnlySpan<Element>)[inBlock, inGrid])
            {
                Rect rect = scene.Tree.GetRect(box.Node);
                LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
                Assert.Equal((0f, 20f), (rect.X, rect.Width));
                Assert.Equal((1f, 0f, Length.Px(50)), (style.FlexGrow, style.FlexShrink, style.FlexBasis));
            }

            scene.Dispose();
        });

    /// <summary>
    /// <c>Flex(n)</c> writes grow n, shrink 1, and a basis of 0, over what the node had; a later single method changes its own field
    /// only.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row holding a box of shrink 0 and the basis 30.
    ///
    /// Steps:
    /// - Call <c>Flex(2)</c>; read the style; call <c>FlexShrink(0)</c>; read it again.
    ///
    /// Expected:
    /// - Grow 2, shrink 1, the basis 0 pixels; then grow 2, shrink 0, the basis 0 pixels.
    /// </remarks>
    [Fact]
    public void Flex_WritesGrowShrinkAndABasisOf0() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => Row(box = Box().FlexShrink(0).FlexBasis(30)));

            _ = box.Flex(2);
            LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
            Assert.Equal((2f, 1f, Length.Px(0)), (style.FlexGrow, style.FlexShrink, style.FlexBasis));

            _ = box.FlexShrink(0);
            style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
            Assert.Equal((2f, 0f, Length.Px(0)), (style.FlexGrow, style.FlexShrink, style.FlexBasis));
            scene.Dispose();
        });

    /// <summary>
    /// Beside a growing child wider than the row, a label shrinks to its smallest width with <c>FlexGrow(1)</c>, whose basis is auto,
    /// and keeps its width with <c>Flex(1)</c>, whose basis is 0 (design §2.13, "grow と basis").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of two rows 200 wide, each of a label 100 wide with the smallest width 60, and a paragraph 500 wide: the first
    ///   paragraph of <c>FlexGrow(1)</c>, the second of <c>Flex(1)</c>.
    ///
    /// Steps:
    /// - Mount; read the labels' and the paragraphs' widths.
    ///
    /// Expected:
    /// - 60 and 140 (the bases 100 and 500 shrink by 400 in their ratio, and the label stops at 60); 100 and 100.
    /// </remarks>
    [Fact]
    public void Flex_BesideALabel_KeepsTheLabelsWidth_WhereFlexGrowShrinksIt() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] boxes = new Element[4];
            scene.Mount(() =>
                Column(
                    Row(boxes[0] = Box().Width(100).MinWidth(60), boxes[1] = Box().Width(500).FlexGrow(1)).Width(200),
                    Row(boxes[2] = Box().Width(100).MinWidth(60), boxes[3] = Box().Width(500).Flex(1)).Width(200)
                )
            );

            Assert.Equal([60f, 140f, 100f, 100f], Array.ConvertAll(boxes, box => scene.Tree.GetRect(box.Node).Width));
            scene.Dispose();
        });

    /// <summary>
    /// Children of <c>Flex(1)</c> share a row by the ratio alone, whatever their widths, as the XML documentation's example says.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row 100 wide of boxes 10 and 30 wide, both of <c>Flex(1)</c>, and a row 90 wide of boxes of <c>Flex(1)</c> and
    ///   <c>Flex(2)</c>.
    ///
    /// Steps:
    /// - Mount; read the boxes' widths.
    ///
    /// Expected:
    /// - 50 and 50; 30 and 60.
    /// </remarks>
    [Fact]
    public void Flex_SharesTheRowByTheRatioAlone() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] boxes = new Element[4];
            scene.Mount(() =>
                Column(
                    Row(boxes[0] = Box().Width(10).Flex(1), boxes[1] = Box().Width(30).Flex(1)).Width(100),
                    Row(boxes[2] = Box().Flex(1), boxes[3] = Box().Flex(2)).Width(90)
                )
            );

            Assert.Equal([50f, 50f, 30f, 60f], Array.ConvertAll(boxes, box => scene.Tree.GetRect(box.Node).Width));
            scene.Dispose();
        });

    /// <summary>
    /// A row written with the four methods lays out as the same row whose children's fields are written directly.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of two rows 200 wide of a box 100 wide with the smallest width 60, a box 500 wide, and a box 30 wide: in the first
    ///   the second box is of <c>Flex(1)</c> and the third of <c>FlexGrow(2)</c>, <c>FlexShrink(0)</c>, and <c>FlexBasis(20)</c>; in
    ///   the second the same values are written into the boxes' styles directly.
    ///
    /// Steps:
    /// - Mount; read the boxes' rectangles in both rows.
    ///
    /// Expected:
    /// - The same rectangles, box for box.
    /// </remarks>
    [Fact]
    public void FlexMethods_LayOutAsTheFieldsWrittenDirectly() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] byMethods = new Element[3];
            Element[] direct = new Element[3];
            scene.Mount(() =>
            {
                byMethods[0] = Box().Width(100).MinWidth(60);
                byMethods[1] = Box().Width(500).Flex(1);
                byMethods[2] = Box().Width(30).FlexGrow(2).FlexShrink(0).FlexBasis(20);
                direct[0] = Box().Width(100).MinWidth(60);
                direct[1] = Box().Width(500);
                direct[2] = Box().Width(30);
                UiTree tree = UiWindow.Current!.Tree;
                Write(direct[1], 1, 1, Length.Px(0));
                Write(direct[2], 2, 0, Length.Px(20));
                return Column(Row(byMethods).Width(200), Row(direct).Width(200));

                void Write(Element box, float grow, float shrink, Length basis) =>
                    tree.SetStyle(
                        box.Node,
                        tree.Nodes.GetRef(box.Node).Layout.Style with
                        {
                            FlexGrow = grow,
                            FlexShrink = shrink,
                            FlexBasis = basis,
                        }
                    );
            });

            for (int i = 0; i < 3; i++)
            {
                Rect a = scene.Tree.GetRect(byMethods[i].Node);
                Rect b = scene.Tree.GetRect(direct[i].Node);
                Assert.Equal((a.X, a.Width, a.Height), (b.X, b.Width, b.Height));
            }

            scene.Dispose();
        });

    // The tree of a Taffy test written with the public methods; each line names the attributes of the test's input it stands for.
    private static Element BuildL18Scene(string name) =>
        name switch
        {
            // width 100, height 100 > flex-grow 1, flex-basis 50; flex-grow 1
            "flex/flex_basis_flex_grow_row__border_box_ltr" => Row(Box().FlexGrow(1).FlexBasis(50), Box().FlexGrow(1)).Width(100).Height(100),

            // width 100, height 100 > flex-basis 100; flex-basis 50
            "flex/flex_basis_flex_shrink_row__border_box_ltr" => Row(Box().FlexBasis(100), Box().FlexBasis(50)).Width(100).Height(100),

            // width 500, height 200 > flex-grow 0.2, flex-shrink 0, flex-basis 40; flex-grow 0.2, flex-shrink 0; flex-grow 0.4,
            // flex-shrink 0
            "flex/flex_grow_less_than_factor_one__border_box_ltr" => Row(
                    Box().FlexGrow(0.2f).FlexShrink(0).FlexBasis(40),
                    Box().FlexGrow(0.2f).FlexShrink(0),
                    Box().FlexGrow(0.4f).FlexShrink(0)
                )
                .Width(500)
                .Height(200),

            // width 75 > flex-shrink 0, 50 x 50; 50 x 50; flex-shrink 0, 50 x 50
            "flex/flex_shrink_to_zero__border_box_ltr" => Row(
                    Box().FlexShrink(0).Width(50).Height(50),
                    Box().Width(50).Height(50),
                    Box().FlexShrink(0).Width(50).Height(50)
                )
                .Width(75),

            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "No scene for this Taffy test."),
        };
}
