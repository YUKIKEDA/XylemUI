using static XylemUI.Elements;

namespace XylemUI.Tests;

// Row P02h's public alignment methods (design §2.13, "The alignment of one child, the lines, and overflow"): AlignSelf,
// JustifySelf, JustifyItems, and AlignContent, and the overflow argument the six methods take. Each writes a field of the layout
// that the engine already reads (design §3.2).
public sealed partial class ElementsTests
{
    public static TheoryData<string> AlignmentFixtureNames =>
        [
            "flex/align_self_center__border_box_ltr",
            "flex/align_items_center__border_box_ltr",
            "grid/grid_align_items_sized_center__border_box_ltr",
            "flex/flex_safe_align_self_center_overflow__border_box_ltr",
            "flex/absolute_safe_align_self_end_overflow__border_box_ltr",
            "flex/align_content_center_single_line__border_box_ltr",
            "block/block_align_content_center__border_box_ltr",
            "block/block_align_content_safe_end_overflow__border_box_ltr",
            "block/block_justify_self_center__border_box_ltr",
            "block/block_justify_self_safe_center_overflow__border_box_ltr",
            "block/block_justify_items_end__border_box_ltr",
            "grid/grid_justify_self_sized_all__border_box_ltr",
            "grid/grid_safe_justify_self_center_overflow__border_box_ltr",
            "grid/grid_justify_items_sized_center__border_box_ltr",
            "grid/grid_align_self_sized_all__border_box_ltr",
            "grid/grid_safe_align_content_center_overflow__border_box_ltr",
            "grid/grid_safe_justify_content_center_overflow__border_box_ltr",
        ];

    /// <summary>
    /// A scene of Taffy's XML suite whose alignments are written through the six public methods writes the alignment fields that
    /// the test's attributes give, which the other tests write directly, and lays out to Chrome's rectangles (design §2.13, "The
    /// alignment of one child, the lines, and overflow", "確かめ方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases from the <c>flex</c>, <c>block</c>, and <c>grid</c> fixture files with <c>align-self</c>, <c>justify-self</c>,
    ///   <c>justify-items</c>, <c>align-items</c>, <c>align-content</c>, and <c>justify-content</c>, with and without <c>safe</c>, on a child in the
    ///   flow and on an absolute one. Each test's tree is written with <c>Row</c>, <c>Box</c>, <c>Grid</c>, and the public methods;
    ///   a block with more than one child appends its children to a box, as the public methods have no block of several children.
    ///   Its root is the item of a row in the scene's window, as in the scenes of row B11.
    ///
    /// Steps:
    /// - Mount the scene; compare each node's own alignments, each container's alignments, its inset, margin, largest sizes, and
    ///   the position of each node below the root, with the test's input, and each rectangle with its expectations.
    ///
    /// Expected:
    /// - No difference.
    /// </remarks>
    /// <param name="name">The test in the fixture files.</param>
    [Theory]
    [MemberData(nameof(AlignmentFixtureNames))]
    public void AlignmentMethods_TaffyScene_MatchesChrome(string name) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element root = default;
            scene.Mount(() => Row(root = BuildAlignmentScene(name)));

            IReadOnlyList<string> differences = TaffyFixture.CompareBuilt(name, scene.Tree, root.Node);
            Assert.True(differences.Count == 0, $"{name}\n{string.Join('\n', differences)}");
            scene.Dispose();
        });

    /// <summary>
    /// The container methods throw where the container lacks the field (a virtualized list, a viewbox, a table's row of cells, a
    /// strip of spans, a row's or a column's <c>JustifyItems</c>) and leave the node as it was, as on a text leaf
    /// (<c>HeadlessAlignmentTests</c>, which has text); a block leaf with no children takes
    /// <c>AlignContent</c> and <c>JustifyItems</c> and lays out as before; the child methods are taken by every one of them
    /// (design §2.13, "効かない所に書いた時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column of a box of 40 x 30, a viewbox, a row, and a box that scrolls and holds a virtualized list of three items; a
    ///   box whose layout is a table's row of cells and one whose layout is a strip of spans, made apart. The first frame laid out.
    ///
    /// Steps:
    /// - Call <c>AlignContent(Center)</c> and <c>JustifyItems(Center)</c> on each, and <c>JustifyItems(Center)</c> on the row; read
    ///   each node's algorithm and the box's rectangle after the next frame. Call <c>AlignSelf(End)</c> and <c>JustifySelf(End)</c>
    ///   on each, and read the fields.
    ///
    /// Expected:
    /// - The list, the viewbox, the cells, and the strip throw <see cref="InvalidOperationException"/> for both and keep their
    ///   algorithm; the row throws for <c>JustifyItems</c>; the box takes both, its block's fields are center, and its rectangle is
    ///   the one before. Every node's own alignments are end after the child methods.
    /// </remarks>
    [Fact]
    public void ContainerMethods_WhereTheFieldIsNot_Throw_AndTheChildMethodsWorkEverywhere() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element leaf = default;
            Element viewbox = default;
            Element row = default;
            Element list = default;
            Element cells = default;
            Element spans = default;
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([1, 2, 3]);
            scene.Mount(() =>
            {
                // The cells are made in the scope and left out of the tree, which does not lay them out.
                cells = Box();
                spans = Box();
                return Column(
                    leaf = Box().Width(40).Height(30),
                    viewbox = Viewbox(Box().Width(10).Height(10)).Width(20).Height(20),
                    row = Row(),
                    list = Box().Overflow(Overflow.Visible, Overflow.Scroll).Height(30).VirtualFor(items, static item => item, static _ => Box())
                );
            });
            scene.Tree.SetStyle(cells.Node, new LayoutStyle { Algorithm = new LayoutAlgorithm.Cells(null!) });
            scene.Tree.SetStyle(spans.Node, new LayoutStyle { Algorithm = new LayoutAlgorithm.Spans(null!) });
            Rect before = scene.Tree.Nodes.GetRef(leaf.Node).Layout.Rect;
            LayoutAlgorithm[] algorithms =
            [
                .. new[] { viewbox, list, cells, spans }.Select(e => scene.Tree.Nodes.GetRef(e.Node).Layout.Style.Algorithm),
            ];

            foreach (Element refusing in new[] { viewbox, list, cells, spans })
            {
                Assert.Throws<InvalidOperationException>(() => refusing.AlignContent(JustifyContent.Center));
                Assert.Throws<InvalidOperationException>(() => refusing.JustifyItems(AlignItems.Center));
            }

            Assert.Throws<InvalidOperationException>(() => row.JustifyItems(AlignItems.Center));
            _ = leaf.AlignContent(JustifyContent.Center).JustifyItems(AlignItems.Center);
            scene.Scheduler.Run();
            BlockProps block = ((LayoutAlgorithm.Block)scene.Tree.Nodes.GetRef(leaf.Node).Layout.Style.Algorithm).Props;
            Element[] all = [leaf, viewbox, row, list, cells, spans];
            foreach (Element any in all)
            {
                _ = any.AlignSelf(AlignItems.End).JustifySelf(AlignItems.End);
            }

            var end = new ItemAlignment(AlignItemsKeyword.End);
            Assert.Equal(algorithms, new[] { viewbox, list, cells, spans }.Select(e => scene.Tree.Nodes.GetRef(e.Node).Layout.Style.Algorithm));
            Assert.Equal(
                (new ContentAlignment(AlignContentKeyword.Center), new ItemAlignment(AlignItemsKeyword.Center), before),
                (block.AlignContent, block.JustifyItems, scene.Tree.Nodes.GetRef(leaf.Node).Layout.Rect)
            );
            Assert.All(all, e =>
                Assert.Equal(
                    (end, end),
                    (scene.Tree.Nodes.GetRef(e.Node).Layout.Style.AlignSelf, scene.Tree.Nodes.GetRef(e.Node).Layout.Style.JustifySelf)
                )
            );
            scene.Dispose();
        });

    /// <summary>
    /// An absolute child with both insets on an axis reads its own <c>JustifySelf</c> across and <c>AlignSelf</c> down, in a row
    /// and in a block alike, and null is <c>normal</c> there, not the parent's items; with one inset it reads no alignment and
    /// sits at that inset (design §2.13, "絶対配置の子は例外").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row and a box, each 100 x 100 with justify and align items center where they have them; in each, absolute children of
    ///   20 x 20: one with all four insets 0 and its own center both ways; one with all four insets 0 and its own alignments null;
    ///   one with only the left inset 10 and the top inset 10, and its own end both ways; one with only the right inset 10 and the
    ///   bottom inset 10, and its own center both ways.
    ///
    /// Steps:
    /// - Mount; read the children's positions.
    ///
    /// Expected:
    /// - In both parents: (40, 40), (0, 0), (10, 10), and (70, 70).
    /// </remarks>
    [Fact]
    public void AbsoluteChild_BothInsetsReadItsOwnAlignment_OneInsetReadsNone() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] inRow = [];
            Element[] inBox = [];
            Element box = default;
            scene.Mount(() =>
            {
                inRow = Insets();
                inBox = Insets();
                box = Box().Width(100).Height(100).JustifyItems(AlignItems.Center);
                foreach (Element child in inBox)
                {
                    UiTree.Current!.AppendChild(box.Node, child.Node);
                }

                return Column(Row(inRow).Width(100).Height(100).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center), box);
            });

            (float, float)[] expected = [(40, 40), (0, 0), (10, 10), (70, 70)];
            Assert.Equal(expected, inRow.Select(c => PositionOf(scene, c)));
            Assert.Equal(expected, inBox.Select(c => PositionOf(scene, c)));
            scene.Dispose();
        });

    /// <summary>
    /// An absolute child with no inset sits at its static position, which the parent decides (design §2.13, "絶対配置の子は例外",
    /// the table): in a row, the row's <c>JustifyContent</c> across and the child's <c>AlignSelf</c>, or the row's
    /// <c>AlignItems</c> when it is null, down; in a column, the other way round; in a block, the child's <c>JustifySelf</c>, or
    /// the block's <c>JustifyItems</c>, across, and down the child's <c>AlignSelf</c>, or <c>normal</c> for null, at the line
    /// where the child would have been; in a grid, the child's own or the grid's items in
    /// the area of its lines. A child's <c>JustifySelf</c> in a row and in a column is not read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Containers of 100 x 100, each with absolute children of 20 x 20 and no inset: a row with justify-content center and
    ///   align-items end, holding a child with justify-self start and align-self start and one with justify-self start and no
    ///   align-self; a column with the same, holding the same two children; a box with justify-items end and the padding 10 on
    ///   every side, holding a child with justify-self center and no align-self, and one with no justify-self and align-self end;
    ///   a grid of one column and one row of 100 with justify-items center and align-items end, holding a child with justify-self
    ///   start and no align-self.
    ///
    /// Steps:
    /// - Mount; read the children's positions.
    ///
    /// Expected:
    /// - The row's: (40, 0) and (40, 80). The column's: (0, 40) and (80, 40). The box's: (40, 10), and (70, -10), whose
    ///   bottom is at the line of its flow, y = 10, a line of no height. The grid's: (0, 80).
    /// </remarks>
    [Fact]
    public void AbsoluteChild_NoInset_SitsAtTheStaticPositionItsParentDecides() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] row = [];
            Element[] column = [];
            Element[] block = [];
            Element grid = default;
            scene.Mount(() =>
            {
                row = [Static().JustifySelf(AlignItems.Start).AlignSelf(AlignItems.Start), Static().JustifySelf(AlignItems.Start)];
                column = [Static().JustifySelf(AlignItems.Start).AlignSelf(AlignItems.Start), Static().JustifySelf(AlignItems.Start)];
                block = [Static().JustifySelf(AlignItems.Center), Static().AlignSelf(AlignItems.End)];
                grid = Static().JustifySelf(AlignItems.Start);
                Element box = Box().Width(100).Height(100).Padding(10).JustifyItems(AlignItems.End);
                foreach (Element child in block)
                {
                    UiTree.Current!.AppendChild(box.Node, child.Node);
                }

                // A grid of 100-pixel tracks keeps each container at 100 x 100: a row of them would shrink them into the window.
                GridTrack hundred = Track.Px(100);
                return Grid(
                    [hundred, hundred],
                    [hundred, hundred],
                    Row(row).Width(100).Height(100).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.End),
                    Column(column).Width(100).Height(100).JustifyContent(JustifyContent.Center).AlignItems(AlignItems.End),
                    box,
                    Grid([Track.Px(100)], [Track.Px(100)], grid).Width(100).Height(100).JustifyItems(AlignItems.Center).AlignItems(AlignItems.End)
                );
            });

            Assert.Equal(
                new (float, float)[] { (40, 0), (40, 80), (0, 40), (80, 40), (40, 10), (70, -10), (0, 80) },
                new[] { row[0], row[1], column[0], column[1], block[0], block[1], grid }.Select(c => PositionOf(scene, c))
            );
            scene.Dispose();
        });

    /// <summary>
    /// An absolute child with both insets that overflows the containing block narrowed by them goes to its start with
    /// <c>Safe</c>, and with <c>Default</c> goes toward the alignment but stops where it still fits in the containing block
    /// (design §2.13, "絶対配置の子がはみ出す時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two boxes of 100 x 100, each holding an absolute child of 90 x 10 with the insets left 40, right 0, and top 0, and its own
    ///   center across: one with <c>Safe</c>, one with <c>Default</c>. The narrowed block is 40 to 100, 60 wide.
    ///
    /// Steps:
    /// - Mount; read the children's left edges.
    ///
    /// Expected:
    /// - <c>Safe</c>: 40, the start of the narrowed block. <c>Default</c>: 10, where its right edge is the containing block's,
    ///   not 25, the center of the narrowed block, where it would overflow the containing block.
    /// </remarks>
    [Fact]
    public void AbsoluteChild_BothInsetsOverflowing_SafeGoesToTheStart_DefaultStopsInTheContainingBlock() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element safe = default;
            Element unsafeOne = default;
            scene.Mount(() =>
                Row(
                    Box(safe = Box().Width(90).Height(10).Absolute(left: 40, top: 0, right: 0).JustifySelf(AlignItems.Center, OverflowAlignment.Safe))
                        .Width(100)
                        .Height(100),
                    Box(unsafeOne = Box().Width(90).Height(10).Absolute(left: 40, top: 0, right: 0).JustifySelf(AlignItems.Center))
                        .Width(100)
                        .Height(100)
                )
            );

            Assert.Equal((40f, 10f), (PositionOf(scene, safe).X, PositionOf(scene, unsafeOne).X));
            scene.Dispose();
        });

    /// <summary>
    /// An absolute child with no inset that is larger than the block made from its static position goes to that block's start
    /// with <c>Safe</c>, and with <c>Default</c> is aligned in its static area and overflows; the block depends on the edge of
    /// the alignment (design §2.13, "絶対配置の子がはみ出す時", "比べるブロック", and its worked example).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Boxes 100 wide, each holding an absolute child 50 wide with no inset, with <c>Safe</c> and with <c>Default</c>:
    ///   - the start: the padding left 60, justify-self start; the static area 60 to 100, the block 60 to 100;
    ///   - the end: the padding right 60, justify-self end; the area 0 to 40, the block 0 to 40;
    ///   - the center nearer the start: the padding right 60, justify-self center; the area's center 20, the block 0 to 40;
    ///   - the center nearer the end, the worked example: the padding left 60, justify-self center; the area's center 80, the
    ///     block 60 to 100;
    ///   - a block of no width: the padding left 120 and right 0 on a box 100 wide, justify-self start; the area starts at 120,
    ///     after the containing block's end, so the block is 120 to 120.
    ///
    /// Steps:
    /// - Mount; read the children's left edges.
    ///
    /// Expected:
    /// - The start: 60 and 60. The end: 0 (<c>Safe</c>) and -10 (<c>Default</c>). The center nearer the start: 0 and -5. The
    ///   worked example: 60 and 55. The block of no width: 120 and 120.
    /// </remarks>
    [Fact]
    public void AbsoluteChild_NoInsetOverflowing_SafeGoesToTheStartOfTheStaticBlock() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            (float Left, float Right, AlignItems Edge)[] cases =
            [
                (60, 0, AlignItems.Start),
                (0, 60, AlignItems.End),
                (0, 60, AlignItems.Center),
                (60, 0, AlignItems.Center),
                (120, 0, AlignItems.Start),
            ];
            var safe = new Element[cases.Length];
            var unsafeOnes = new Element[cases.Length];
            scene.Mount(() =>
            {
                var boxes = new Element[cases.Length * 2];
                for (int i = 0; i < cases.Length; i++)
                {
                    (float left, float right, AlignItems edge) = cases[i];
                    boxes[2 * i] = Box(safe[i] = Box().Width(50).Height(5).Absolute().JustifySelf(edge, OverflowAlignment.Safe))
                        .Width(100)
                        .Height(10)
                        .Padding(left, 0, right, 0);
                    boxes[(2 * i) + 1] = Box(unsafeOnes[i] = Box().Width(50).Height(5).Absolute().JustifySelf(edge))
                        .Width(100)
                        .Height(10)
                        .Padding(left, 0, right, 0);
                }

                return Column(boxes);
            });

            Assert.Equal(
                new (float, float)[] { (60, 60), (0, -10), (0, -5), (60, 55), (120, 120) },
                Enumerable.Range(0, cases.Length).Select(i => (PositionOf(scene, safe[i]).X, PositionOf(scene, unsafeOnes[i]).X))
            );
            scene.Dispose();
        });

    /// <summary>
    /// Along a row's main axis, an absolute child with no inset sits where the row's <c>JustifyContent</c> puts it even with
    /// <c>Safe</c>, which the main axis of a static position does not read; across, it reads it; with one inset, neither
    /// overflow changes where it sits (design §2.13, "絶対配置の子がはみ出す時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row 100 x 100 with the padding left 60 and justify-content safe center, holding an absolute child of 50 x 10 with no
    ///   inset; a box 100 x 100 holding two absolute children 150 wide with only the left inset 10 and justify-self center, one
    ///   with <c>Safe</c> and one with <c>Default</c>.
    ///
    /// Steps:
    /// - Mount; read the children's left edges.
    ///
    /// Expected:
    /// - The row's child: 55, centered in the area 60 to 100 though it overflows it. The box's children: 10 and 10.
    /// </remarks>
    [Fact]
    public void AbsoluteChild_MainAxisOfAStaticPositionAndOneInset_ReadNoSafe() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element inRow = default;
            Element safe = default;
            Element unsafeOne = default;
            scene.Mount(() =>
            {
                Element box = Box().Width(100).Height(100);
                UiTree.Current!.AppendChild(
                    box.Node,
                    (safe = Box().Width(150).Height(10).Absolute(left: 10).JustifySelf(AlignItems.Center, OverflowAlignment.Safe)).Node
                );
                UiTree.Current!.AppendChild(
                    box.Node,
                    (unsafeOne = Box().Width(150).Height(10).Absolute(left: 10).JustifySelf(AlignItems.Center)).Node
                );
                return Column(
                    Row(inRow = Box().Width(50).Height(10).Absolute())
                        .Width(100)
                        .Height(100)
                        .Padding(60, 0, 0, 0)
                        .JustifyContent(JustifyContent.Center, OverflowAlignment.Safe),
                    box
                );
            });

            Assert.Equal((55f, 10f, 10f), (PositionOf(scene, inRow).X, PositionOf(scene, safe).X, PositionOf(scene, unsafeOne).X));
            scene.Dispose();
        });

    /// <summary>
    /// A child's null alignment follows its parent's items again, and <c>Safe</c> puts a child in the flow that overflows at the
    /// start (design §2.13, "親に従う", "はみ出した時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid of one column and one row of 100 with justify-items end and align-items end, holding a child of 20 x 20 with its
    ///   own start both ways; a row 100 x 100 holding a child of 20 x 150 with align-self center.
    ///
    /// Steps:
    /// - Mount; read the grid's child's position. Set its <c>JustifySelf</c> and <c>AlignSelf</c> to null; run the frame; read
    ///   it again. Read the row's child's top; set its alignment to center with <c>Safe</c>; run the frame; read it again.
    ///
    /// Expected:
    /// - The grid's child at (0, 0), then at (80, 80). The row's child at -25, then at 0.
    /// </remarks>
    [Fact]
    public void NullFollowsTheParent_AndSafeOverflowGoesToTheStart() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element cell = default;
            Element tall = default;
            scene.Mount(() =>
                Row(
                    Grid(
                            [Track.Px(100)],
                            [Track.Px(100)],
                            cell = Box().Width(20).Height(20).JustifySelf(AlignItems.Start).AlignSelf(AlignItems.Start)
                        )
                        .Width(100)
                        .Height(100)
                        .JustifyItems(AlignItems.End)
                        .AlignItems(AlignItems.End),
                    Row(tall = Box().Width(20).Height(150).AlignSelf(AlignItems.Center)).Width(100).Height(100)
                )
            );
            (float, float) own = PositionOf(scene, cell);
            float centered = PositionOf(scene, tall).Y;

            _ = cell.JustifySelf(null).AlignSelf(null);
            _ = tall.AlignSelf(AlignItems.Center, OverflowAlignment.Safe);
            scene.Scheduler.Run();

            Assert.Equal(((0f, 0f), (80f, 80f), -25f, 0f), (own, PositionOf(scene, cell), centered, PositionOf(scene, tall).Y));
            scene.Dispose();
        });

    /// <summary>
    /// Each value of the four methods maps to the field's keyword of the same name, and the overflow to its <c>Safe</c>: on a
    /// row, a grid, and a box for the container fields, and on a box for the child fields.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene with a row, a grid of one column, and a box.
    ///
    /// Steps:
    /// - Write each value with <see cref="OverflowAlignment.Default"/>, and each position with <see cref="OverflowAlignment.Safe"/>:
    ///   <c>AlignContent</c> on the row, the grid, and the box; <c>JustifyItems</c> on the grid and the box; <c>AlignSelf</c> and
    ///   <c>JustifySelf</c> on the box. Read the fields after each.
    ///
    /// Expected:
    /// - Each field is the keyword whose name is the value's, with <c>Safe</c> as written.
    /// </remarks>
    [Fact]
    public void AlignmentMethods_EachValue_MapsToTheKeywordAndTheSafety() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element row = default;
            Element grid = default;
            Element box = default;
            scene.Mount(() => Column(row = Row(), grid = Grid([Track.Px(50)], []), box = Box()));
            JustifyContent[] contentPositions =
            [
                JustifyContent.Start,
                JustifyContent.End,
                JustifyContent.FlexStart,
                JustifyContent.FlexEnd,
                JustifyContent.Center,
            ];
            AlignItems[] itemPositions =
            [
                AlignItems.Start,
                AlignItems.End,
                AlignItems.FlexStart,
                AlignItems.FlexEnd,
                AlignItems.Center,
                AlignItems.SelfStart,
                AlignItems.SelfEnd,
            ];
            var written = new List<(OverflowAlignment, JustifyContent)>();
            written.AddRange(Enum.GetValues<JustifyContent>().Select(v => (OverflowAlignment.Default, v)));
            written.AddRange(contentPositions.Select(v => (OverflowAlignment.Safe, v)));
            foreach ((OverflowAlignment overflow, JustifyContent value) in written)
            {
                var expected = new ContentAlignment(Enum.Parse<AlignContentKeyword>(value.ToString()), overflow == OverflowAlignment.Safe);
                _ = row.AlignContent(value, overflow);
                _ = grid.AlignContent(value, overflow);
                _ = box.AlignContent(value, overflow);
                Assert.Equal(
                    (expected, expected, expected),
                    (FlexOf(scene, row).AlignContent, GridOf(scene, grid).AlignContent, BlockOf(scene, box).AlignContent)
                );
            }

            var items = new List<(OverflowAlignment, AlignItems)>();
            items.AddRange(Enum.GetValues<AlignItems>().Select(v => (OverflowAlignment.Default, v)));
            items.AddRange(itemPositions.Select(v => (OverflowAlignment.Safe, v)));
            foreach ((OverflowAlignment overflow, AlignItems value) in items)
            {
                var expected = new ItemAlignment(Enum.Parse<AlignItemsKeyword>(value.ToString()), overflow == OverflowAlignment.Safe);
                _ = grid.JustifyItems(value, overflow);
                _ = box.JustifyItems(value, overflow).AlignSelf(value, overflow).JustifySelf(value, overflow);
                LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
                Assert.Equal(
                    (expected, expected, expected, expected),
                    (GridOf(scene, grid).JustifyItems, BlockOf(scene, box).JustifyItems, style.AlignSelf, style.JustifySelf)
                );
            }

            _ = row.JustifyContent(JustifyContent.Center, OverflowAlignment.Safe).AlignItems(AlignItems.End, OverflowAlignment.Safe);
            Assert.Equal(
                (new ContentAlignment(AlignContentKeyword.Center, Safe: true), new ItemAlignment(AlignItemsKeyword.End, Safe: true)),
                (FlexOf(scene, row).JustifyContent, FlexOf(scene, row).AlignItems)
            );
            scene.Dispose();
        });

    /// <summary>
    /// <c>Safe</c> with a value that is not a position, and with null, throws <see cref="ArgumentException"/>; a value or an
    /// overflow out of range throws <see cref="ArgumentOutOfRangeException"/>; none of them writes (design §2.13, "組み合わせられない
    /// 値", "null と Safe").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene with a grid of one column and a box in it.
    ///
    /// Steps:
    /// - Call the six methods with <c>Safe</c> and each of <c>Normal</c>, <c>Stretch</c>, and <c>Baseline</c>, or
    ///   <c>Normal</c>, <c>Stretch</c>, <c>SpaceBetween</c>, <c>SpaceAround</c>, and <c>SpaceEvenly</c>; the child methods with
    ///   null and <c>Safe</c>; each with the value 200 and with the overflow 2. Read the styles.
    ///
    /// Expected:
    /// - Each throws as said; the grid's and the box's styles are the ones before.
    /// </remarks>
    [Fact]
    public void AlignmentMethods_SafeWithNoPosition_OrNull_OrOutOfRange_Throw() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element grid = default;
            Element box = default;
            scene.Mount(() => grid = Grid([Track.Px(50)], [], box = Box()));
            LayoutStyle gridBefore = scene.Tree.Nodes.GetRef(grid.Node).Layout.Style;
            LayoutStyle boxBefore = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
            const OverflowAlignment Safe = OverflowAlignment.Safe;
            const OverflowAlignment Outside = (OverflowAlignment)2;

            foreach (
                JustifyContent value in new[]
                {
                    JustifyContent.Normal,
                    JustifyContent.Stretch,
                    JustifyContent.SpaceBetween,
                    JustifyContent.SpaceAround,
                    JustifyContent.SpaceEvenly,
                }
            )
            {
                Assert.Throws<ArgumentException>(() => grid.JustifyContent(value, Safe));
                Assert.Throws<ArgumentException>(() => grid.AlignContent(value, Safe));
            }

            foreach (AlignItems value in new[] { AlignItems.Normal, AlignItems.Stretch, AlignItems.Baseline })
            {
                Assert.Throws<ArgumentException>(() => grid.AlignItems(value, Safe));
                Assert.Throws<ArgumentException>(() => grid.JustifyItems(value, Safe));
                Assert.Throws<ArgumentException>(() => box.AlignSelf(value, Safe));
                Assert.Throws<ArgumentException>(() => box.JustifySelf(value, Safe));
            }

            Assert.Throws<ArgumentException>(() => box.AlignSelf(null, Safe));
            Assert.Throws<ArgumentException>(() => box.JustifySelf(null, Safe));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.JustifyContent((JustifyContent)200));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.AlignContent((JustifyContent)200));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.AlignItems((AlignItems)200));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.JustifyItems((AlignItems)200));
            Assert.Throws<ArgumentOutOfRangeException>(() => box.AlignSelf((AlignItems)200));
            Assert.Throws<ArgumentOutOfRangeException>(() => box.JustifySelf((AlignItems)200));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.JustifyContent(JustifyContent.Center, Outside));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.AlignContent(JustifyContent.Center, Outside));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.AlignItems(AlignItems.Center, Outside));
            Assert.Throws<ArgumentOutOfRangeException>(() => grid.JustifyItems(AlignItems.Center, Outside));
            Assert.Throws<ArgumentOutOfRangeException>(() => box.AlignSelf(AlignItems.Center, Outside));
            Assert.Throws<ArgumentOutOfRangeException>(() => box.JustifySelf(null, Outside));

            Assert.Equal((gridBefore, boxBefore), (scene.Tree.Nodes.GetRef(grid.Node).Layout.Style, scene.Tree.Nodes.GetRef(box.Node).Layout.Style));
            scene.Dispose();
        });

    /// <summary>
    /// The four new methods throw on a thread that is not the UI thread, and write nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid of one column with a box in it, made and mounted on the UI thread; the test's own thread is another.
    ///
    /// Steps:
    /// - On the test's thread, call <c>AlignContent(Center)</c> and <c>JustifyItems(Center)</c> on the grid, and
    ///   <c>AlignSelf(Center)</c> and <c>JustifySelf(Center)</c> on the box; then read the styles on the UI thread.
    ///
    /// Expected:
    /// - Each call throws <see cref="InvalidOperationException"/>; the styles are the ones before.
    /// </remarks>
    [Fact]
    public void AlignmentMethods_OffTheUiThread_Throw()
    {
        Scene? scene = null;
        Element grid = default;
        Element box = default;
        LayoutStyle gridBefore = default;
        LayoutStyle boxBefore = default;
        ui.Invoke(() =>
        {
            scene = new Scene();
            scene.Mount(() => grid = Grid([Track.Px(50)], [], box = Box()));
            gridBefore = scene.Tree.Nodes.GetRef(grid.Node).Layout.Style;
            boxBefore = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
        });

        Assert.Throws<InvalidOperationException>(() => grid.AlignContent(JustifyContent.Center));
        Assert.Throws<InvalidOperationException>(() => grid.JustifyItems(AlignItems.Center));
        Assert.Throws<InvalidOperationException>(() => box.AlignSelf(AlignItems.Center));
        Assert.Throws<InvalidOperationException>(() => box.JustifySelf(AlignItems.Center));

        ui.Invoke(() =>
        {
            Assert.Equal(
                (gridBefore, boxBefore),
                (scene!.Tree.Nodes.GetRef(grid.Node).Layout.Style, scene!.Tree.Nodes.GetRef(box.Node).Layout.Style)
            );
            scene!.Dispose();
        });
    }

    /// <summary>
    /// The value each of the six methods already wrote, written again, allocates nothing and changes nothing: no new style, no
    /// mark, no layout root, and no frame (design §2.13, "同じ値と割り当て").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A grid of one column with justify-content center, align-items end, align-content center, and justify-items center, all
    ///   safe, holding a box with align-self end and justify-self start; laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>, after 20 to warm up: write the same six
    ///   values. Read the styles' versions, the marks, the layout roots, and the frame asked for.
    ///
    /// Expected:
    /// - No allocation; both versions as before, neither node marked, no layout root queued, no frame asked for.
    /// </remarks>
    [Fact]
    public void AlignmentMethods_TheSameValueAgain_AllocateNothing_AndChangeNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element grid = default;
            Element box = default;
            const OverflowAlignment Safe = OverflowAlignment.Safe;
            scene.Mount(() =>
                grid = Grid([Track.Px(50)], [], box = Box().Width(10).Height(10).AlignSelf(AlignItems.End).JustifySelf(AlignItems.Start))
                    .JustifyContent(JustifyContent.Center, Safe)
                    .AlignItems(AlignItems.End, Safe)
                    .AlignContent(JustifyContent.Center, Safe)
                    .JustifyItems(AlignItems.Center, Safe)
            );
            scene.Scheduler.Run();
            ulong gridVersion = scene.Tree.Nodes.GetRef(grid.Node).Versions.LayoutStyle;
            ulong boxVersion = scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle;
            void Step(int i)
            {
                _ = grid.JustifyContent(JustifyContent.Center, Safe)
                    .AlignItems(AlignItems.End, Safe)
                    .AlignContent(JustifyContent.Center, Safe)
                    .JustifyItems(AlignItems.Center, Safe);
                _ = box.AlignSelf(AlignItems.End).JustifySelf(AlignItems.Start);
            }

            for (int i = 0; i < 20; i++)
            {
                Step(i);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, Step);

            Assert.Equal(
                (gridVersion, boxVersion, DirtyFlags.None, DirtyFlags.None, 0, false),
                (
                    scene.Tree.Nodes.GetRef(grid.Node).Versions.LayoutStyle,
                    scene.Tree.Nodes.GetRef(box.Node).Versions.LayoutStyle,
                    scene.Tree.Nodes.GetRef(grid.Node).Dirty.SelfDirty,
                    scene.Tree.Nodes.GetRef(box.Node).Dirty.SelfDirty,
                    scene.Tree.MainWindow.LayoutRoots.Count,
                    scene.Scheduler.Pending
                )
            );
            scene.Dispose();
        });

    // The properties of a block.
    private static BlockProps BlockOf(Scene scene, Element element) =>
        ((LayoutAlgorithm.Block)scene.Tree.Nodes.GetRef(element.Node).Layout.Style.Algorithm).Props;

    // A node's position in its parent, as laid out.
    private static (float X, float Y) PositionOf(Scene scene, Element element)
    {
        Rect rect = scene.Tree.Nodes.GetRef(element.Node).Layout.Rect;
        return (rect.X, rect.Y);
    }

    // An absolute box of 20 x 20 with no inset.
    private static Element Static() => Box().Width(20).Height(20).Absolute();

    // The four absolute children of AbsoluteChild_BothInsetsReadItsOwnAlignment_OneInsetReadsNone.
    private static Element[] Insets()
    {
        return
        [
            Box().Width(20).Height(20).Absolute(0, 0, 0, 0).JustifySelf(AlignItems.Center).AlignSelf(AlignItems.Center),
            Box().Width(20).Height(20).Absolute(0, 0, 0, 0).JustifySelf(null).AlignSelf(null),
            Box().Width(20).Height(20).Absolute(left: 10, top: 10).JustifySelf(AlignItems.End).AlignSelf(AlignItems.End),
            Box().Width(20).Height(20).Absolute(right: 10, bottom: 10).JustifySelf(AlignItems.Center).AlignSelf(AlignItems.Center),
        ];
    }

    // A block of several children: a box with the children appended, as the public methods make a block of one child only.
    private static Element Block(params ReadOnlySpan<Element> children)
    {
        Element box = Box();
        foreach (Element child in children)
        {
            UiTree.Current!.AppendChild(box.Node, child.Node);
        }

        return box;
    }

    // The tree of a Taffy test with its alignments written through the public methods; each line names the attributes of the
    // test's input it stands for.
    private static Element BuildAlignmentScene(string name)
    {
        const OverflowAlignment Safe = OverflowAlignment.Safe;
        GridTrack forty = Track.Px(40);
        return name switch
        {
            // width 100, height 100 > align-self center, width 10, height 10
            "flex/align_self_center__border_box_ltr" => Row(Box().Width(10).Height(10).AlignSelf(AlignItems.Center)).Width(100).Height(100),

            // align-items center, width 100, height 100 > width 10, height 10
            "flex/align_items_center__border_box_ltr" => Row(Box().Width(10).Height(10)).AlignItems(AlignItems.Center).Width(100).Height(100),

            // grid of 40 40 40 by 40 40 40, align-items center, width 120, height 120 > 20 x 20 at row 1 column 1, 60 x 60 at row 3
            // column 3
            "grid/grid_align_items_sized_center__border_box_ltr" => Grid(
                    [forty, forty, forty],
                    [forty, forty, forty],
                    Box().Width(20).Height(20).GridRow(1).GridColumn(1),
                    Box().Width(60).Height(60).GridRow(3).GridColumn(3)
                )
                .AlignItems(AlignItems.Center)
                .Width(120)
                .Height(120),

            // width 100, height 100 > align-self safe center, flex-shrink 0, width 50, height 150
            "flex/flex_safe_align_self_center_overflow__border_box_ltr" => Row(Box().Width(50).Height(150).AlignSelf(AlignItems.Center, Safe))
                .Width(100)
                .Height(100),

            // width 100, height 100 > absolute, align-self safe end, width 50, height 200
            "flex/absolute_safe_align_self_end_overflow__border_box_ltr" => Row(
                    Box().Width(50).Height(200).Absolute().AlignSelf(AlignItems.End, Safe)
                )
                .Width(100)
                .Height(100),

            // align-content center, width 120, height 100 > six of width 50, height 10
            "flex/align_content_center_single_line__border_box_ltr" => Row(
                    Box().Width(50).Height(10),
                    Box().Width(50).Height(10),
                    Box().Width(50).Height(10),
                    Box().Width(50).Height(10),
                    Box().Width(50).Height(10),
                    Box().Width(50).Height(10)
                )
                .AlignContent(JustifyContent.Center)
                .Width(120)
                .Height(100),

            // block, align-content center, width 100, height 120 > three of width 50, height 20
            "block/block_align_content_center__border_box_ltr" => Block(
                    Box().Width(50).Height(20),
                    Box().Width(50).Height(20),
                    Box().Width(50).Height(20)
                )
                .AlignContent(JustifyContent.Center)
                .Width(100)
                .Height(120),

            // block, align-content safe end, width 100, height 100 > two of width 50, height 80
            "block/block_align_content_safe_end_overflow__border_box_ltr" => Block(Box().Width(50).Height(80), Box().Width(50).Height(80))
                .AlignContent(JustifyContent.End, Safe)
                .Width(100)
                .Height(100),

            // block, width 200, height 100 > justify-self center, end, start, each width 50, height 20
            "block/block_justify_self_center__border_box_ltr" => Block(
                    Box().Width(50).Height(20).JustifySelf(AlignItems.Center),
                    Box().Width(50).Height(20).JustifySelf(AlignItems.End),
                    Box().Width(50).Height(20).JustifySelf(AlignItems.Start)
                )
                .Width(200)
                .Height(100),

            // block, width 100, height 100 > justify-self safe center, unsafe center, safe end, end, each width 150, height 20
            "block/block_justify_self_safe_center_overflow__border_box_ltr" => Block(
                    Box().Width(150).Height(20).JustifySelf(AlignItems.Center, Safe),
                    Box().Width(150).Height(20).JustifySelf(AlignItems.Center),
                    Box().Width(150).Height(20).JustifySelf(AlignItems.End, Safe),
                    Box().Width(150).Height(20).JustifySelf(AlignItems.End)
                )
                .Width(100)
                .Height(100),

            // block, justify-items end, width 200, height 100 > none, justify-self center, justify-self auto; each width 50,
            // height 20
            "block/block_justify_items_end__border_box_ltr" => Block(
                    Box().Width(50).Height(20),
                    Box().Width(50).Height(20).JustifySelf(AlignItems.Center),
                    Box().Width(50).Height(20).JustifySelf(null)
                )
                .JustifyItems(AlignItems.End)
                .Width(200)
                .Height(100),

            // grid of 40 40 40 by 40 40 40, width 120, height 120 > justify-self start, start, end, end, center, center, stretch,
            // stretch; of 20 x 20 and 60 x 60 in turn
            "grid/grid_justify_self_sized_all__border_box_ltr" => Grid(
                    [forty, forty, forty],
                    [forty, forty, forty],
                    Box().Width(20).Height(20).JustifySelf(AlignItems.Start),
                    Box().Width(60).Height(60).JustifySelf(AlignItems.Start),
                    Box().Width(20).Height(20).JustifySelf(AlignItems.End),
                    Box().Width(60).Height(60).JustifySelf(AlignItems.End),
                    Box().Width(20).Height(20).JustifySelf(AlignItems.Center),
                    Box().Width(60).Height(60).JustifySelf(AlignItems.Center),
                    Box().Width(20).Height(20).JustifySelf(AlignItems.Stretch),
                    Box().Width(60).Height(60).JustifySelf(AlignItems.Stretch)
                )
                .Width(120)
                .Height(120),

            // grid of 100 by 100, width 100, height 100 > justify-self safe center, width 150, height 50
            "grid/grid_safe_justify_self_center_overflow__border_box_ltr" => Grid(
                    [Track.Px(100)],
                    [Track.Px(100)],
                    Box().Width(150).Height(50).JustifySelf(AlignItems.Center, Safe)
                )
                .Width(100)
                .Height(100),

            // grid of 40 40 40 by 40 40 40, justify-items center, width 120, height 120 > 20 x 20 at row 1 column 1, 60 x 60 at row
            // 3 column 3
            "grid/grid_justify_items_sized_center__border_box_ltr" => Grid(
                    [forty, forty, forty],
                    [forty, forty, forty],
                    Box().Width(20).Height(20).GridRow(1).GridColumn(1),
                    Box().Width(60).Height(60).GridRow(3).GridColumn(3)
                )
                .JustifyItems(AlignItems.Center)
                .Width(120)
                .Height(120),

            // grid of 40 40 40 by 40 40 40, width 120, height 120 > align-self start, start, end, end, center, center, stretch,
            // stretch; of 20 x 20 and 60 x 60 in turn
            "grid/grid_align_self_sized_all__border_box_ltr" => Grid(
                    [forty, forty, forty],
                    [forty, forty, forty],
                    Box().Width(20).Height(20).AlignSelf(AlignItems.Start),
                    Box().Width(60).Height(60).AlignSelf(AlignItems.Start),
                    Box().Width(20).Height(20).AlignSelf(AlignItems.End),
                    Box().Width(60).Height(60).AlignSelf(AlignItems.End),
                    Box().Width(20).Height(20).AlignSelf(AlignItems.Center),
                    Box().Width(60).Height(60).AlignSelf(AlignItems.Center),
                    Box().Width(20).Height(20).AlignSelf(AlignItems.Stretch),
                    Box().Width(60).Height(60).AlignSelf(AlignItems.Stretch)
                )
                .Width(120)
                .Height(120),

            // grid of 40 40 40 by 40 40 40, align-content safe center, width 100, height 100 > nine with no size
            "grid/grid_safe_align_content_center_overflow__border_box_ltr" => Grid(
                    [forty, forty, forty],
                    [forty, forty, forty],
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box()
                )
                .AlignContent(JustifyContent.Center, Safe)
                .Width(100)
                .Height(100),

            // grid of 40 40 40 by 40 40 40, justify-content safe center, width 100, height 100 > nine with no size
            "grid/grid_safe_justify_content_center_overflow__border_box_ltr" => Grid(
                    [forty, forty, forty],
                    [forty, forty, forty],
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box(),
                    Box()
                )
                .JustifyContent(JustifyContent.Center, Safe)
                .Width(100)
                .Height(100),

            _ => throw new ArgumentException($"No scene is written for {name}.", nameof(name)),
        };
    }
}
