using static XylemUI.Elements;

namespace XylemUI.Tests;

// Row B11's public layout methods (design §13.1, "The other parts"): margins, absolute positions, reversed rows and columns, and
// largest sizes. Each writes a field of the node's layout style that the layout already reads (design §3.2).
public sealed partial class ElementsTests
{
    public static TheoryData<string> B11FixtureNames =>
        [
            "flex/margin_left__border_box_ltr",
            "flex/margin_right__border_box_ltr",
            "flex/intrinsic_sizing_main_size_row_negative_margin_multiple_items__border_box_ltr",
            "flex/absolute_layout_start_top_end_bottom__border_box_ltr",
            "flex/absolute_layout_width_height_end_bottom__border_box_ltr",
            "flex/absolute_layout_in_row_reverse_container__border_box_ltr",
            "flex/flex_direction_row_reverse__border_box_ltr",
            "flex/flex_direction_column_reverse__border_box_ltr",
            "flex/max_width__border_box_ltr",
            "flex/max_height__border_box_ltr",
        ];

    /// <summary>
    /// A negative left margin pulls a box over the one before it, as a stack of avatars overlaps (design §13.1, "The other parts").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row of three boxes of 32 x 32; the second and the third have the margin -8, 0, 0, 0.
    ///
    /// Steps:
    /// - Mount; read the three rectangles and the second box's margin.
    ///
    /// Expected:
    /// - The boxes are at x 0, 32 - 8 = 24, and 24 + 32 - 8 = 48, each 32 wide, so each overlaps the one before it by 8. The second
    ///   box's margin is -8 pixels on the left and 0 on the other sides.
    /// </remarks>
    [Fact]
    public void Margin_NegativeLeft_OverlapsTheBoxBefore() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] avatars = new Element[3];
            scene.Mount(() =>
            {
                avatars[0] = Box().Width(32).Height(32);
                avatars[1] = Box().Width(32).Height(32).Margin(-8, 0, 0, 0);
                avatars[2] = Box().Width(32).Height(32).Margin(-8, 0, 0, 0);
                return Row(avatars);
            });

            Assert.Equal(
                [new Rect(0, 0, 32, 32), new Rect(24, 0, 32, 32), new Rect(48, 0, 32, 32)],
                Array.ConvertAll(avatars, avatar => scene.Tree.GetRect(avatar.Node))
            );
            Assert.Equal(EdgeInsets.Margin(-8, 0, 0, 0), scene.Tree.Nodes.GetRef(avatars[1].Node).Layout.Style.Margin);
            scene.Dispose();
        });

    /// <summary>
    /// Each of the three margin overloads writes its sides to the node's margin, and the column places each box after the margins
    /// before it, a negative top margin included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column of four boxes of 10 x 10: the first with <c>Margin(5)</c>, the second with <c>Margin(3, 7)</c>, the third
    ///   with <c>Margin(1, 2, 3, 4)</c>, and the fourth with <c>Margin(0, -6, 0, 0)</c>.
    ///
    /// Steps:
    /// - Mount; read the four rectangles and the four margins.
    ///
    /// Expected:
    /// - The margins are 5 on every side; 3, 7, 3, 7; 1, 2, 3, 4; and 0, -6, 0, 0. The boxes are at (5, 5), (3, 5 + 10 + 5 + 7 = 27),
    ///   (1, 27 + 10 + 7 + 2 = 46), and (0, 46 + 10 + 4 - 6 = 54), so the fourth overlaps the third's bottom margin and 2 pixels of
    ///   the third.
    /// </remarks>
    [Fact]
    public void Margin_EachOverload_WritesItsSides_AndPlacesTheBox() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] boxes = new Element[4];
            scene.Mount(() =>
            {
                boxes[0] = Box().Width(10).Height(10).Margin(5);
                boxes[1] = Box().Width(10).Height(10).Margin(3, 7);
                boxes[2] = Box().Width(10).Height(10).Margin(1, 2, 3, 4);
                boxes[3] = Box().Width(10).Height(10).Margin(0, -6, 0, 0);
                return Column(boxes);
            });

            Assert.Equal(
                [EdgeInsets.Margin(5), EdgeInsets.Margin(3, 7, 3, 7), EdgeInsets.Margin(1, 2, 3, 4), EdgeInsets.Margin(0, -6, 0, 0)],
                Array.ConvertAll(boxes, box => scene.Tree.Nodes.GetRef(box.Node).Layout.Style.Margin)
            );
            Assert.Equal(
                [new Rect(5, 5, 10, 10), new Rect(3, 27, 10, 10), new Rect(1, 46, 10, 10), new Rect(0, 54, 10, 10)],
                Array.ConvertAll(boxes, box => scene.Tree.GetRect(box.Node))
            );
            scene.Dispose();
        });

    /// <summary>
    /// A margin that is not a finite number throws, from each overload and for each side, naming the side, and leaves the margin.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene with a box whose margin is 5 on every side.
    ///
    /// Steps:
    /// - Call <c>Margin(NaN)</c>, <c>Margin(∞, 0)</c>, <c>Margin(0, -∞)</c>, <c>Margin(NaN, 0, 0, 0)</c>, <c>Margin(0, ∞, 0, 0)</c>,
    ///   <c>Margin(0, 0, -∞, 0)</c>, and <c>Margin(0, 0, 0, NaN)</c>; read the margin.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/> naming <c>all</c>, <c>horizontal</c>, <c>vertical</c>, <c>left</c>,
    ///   <c>top</c>, <c>right</c>, and <c>bottom</c>; the margin is still 5 on every side.
    /// </remarks>
    [Fact]
    public void Margin_NotFinite_ThrowsAndKeepsTheMargin() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box().Margin(5));

            string?[] names =
            [
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Margin(float.NaN)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Margin(float.PositiveInfinity, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Margin(0, float.NegativeInfinity)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Margin(float.NaN, 0, 0, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Margin(0, float.PositiveInfinity, 0, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Margin(0, 0, float.NegativeInfinity, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Margin(0, 0, 0, float.NaN)).ParamName,
            ];

            Assert.Equal(["all", "horizontal", "vertical", "left", "top", "right", "bottom"], names);
            Assert.Equal(EdgeInsets.Margin(5), scene.Tree.Nodes.GetRef(box.Node).Layout.Style.Margin);
            scene.Dispose();
        });

    /// <summary>
    /// <c>Absolute</c> takes the node out of its parent's layout and places it by the sides given against the parent's padding box,
    /// not its content box (design §3.2); a side not given is auto, a negative side is taken, and the next call sets all four sides
    /// again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column of 100 x 80 with a padding of 10, holding in order: a badge of 20 x 10 with <c>Absolute(right: 0,
    ///   bottom: 0)</c>; a box of 30 x 10; a bar 4 high with <c>Absolute(left: -4, top: -6, right: 10)</c>; and another box of
    ///   30 x 10.
    ///
    /// Steps:
    /// - Mount; read the four rectangles and the position and inset of the badge and the bar. Then call <c>Absolute(left: 1)</c> on
    ///   the badge and read its inset.
    ///
    /// Expected:
    /// - The badge is at (100 - 20, 80 - 10) = (80, 70), in the padding box's corner, not the content box's (70, 60). The bar is at
    ///   (-4, -6) and 100 + 4 - 10 = 94 wide. The two boxes are at (10, 10) and (10, 20): the badge and the bar take no room in the
    ///   column. Both are absolute; the badge's inset is auto, auto, 0, 0 and the bar's -4, -6, 10, auto. After the second call the
    ///   badge's inset is 1, auto, auto, auto.
    /// </remarks>
    [Fact]
    public void Absolute_GivenSides_PlaceTheNodeInTheParentsPaddingBox() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element badge = default;
            Element first = default;
            Element bar = default;
            Element second = default;
            scene.Mount(() =>
                Column(
                        badge = Box().Width(20).Height(10).Absolute(right: 0, bottom: 0),
                        first = Box().Width(30).Height(10),
                        bar = Box().Height(4).Absolute(left: -4, top: -6, right: 10),
                        second = Box().Width(30).Height(10)
                    )
                    .Width(100)
                    .Height(80)
                    .Padding(10)
            );
            Element[] placed = [badge, first, bar, second];
            LayoutStyle badgeStyle = scene.Tree.Nodes.GetRef(badge.Node).Layout.Style;
            LayoutStyle barStyle = scene.Tree.Nodes.GetRef(bar.Node).Layout.Style;

            Assert.Equal(
                [new Rect(80, 70, 20, 10), new Rect(10, 10, 30, 10), new Rect(-4, -6, 94, 4), new Rect(10, 20, 30, 10)],
                Array.ConvertAll(placed, element => scene.Tree.GetRect(element.Node))
            );
            Assert.Equal((Position.Absolute, Position.Absolute), (badgeStyle.Position, barStyle.Position));
            Assert.Equal(
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Px(0),
                    LengthPercentageAuto.Px(0)
                ),
                badgeStyle.Inset
            );
            Assert.Equal(
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(-4),
                    LengthPercentageAuto.Px(-6),
                    LengthPercentageAuto.Px(10),
                    LengthPercentageAuto.Auto
                ),
                barStyle.Inset
            );

            _ = badge.Absolute(left: 1);
            Assert.Equal(
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(1),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                scene.Tree.Nodes.GetRef(badge.Node).Layout.Style.Inset
            );
            scene.Dispose();
        });

    /// <summary>
    /// <c>Absolute</c> called again by an effect after the first frame moves the node at the next frame: the effect's write marks
    /// the node and its parent for layout as a call in the root function does (Issue #1405, the first form of the Fluent avatar's
    /// halo, whose theme effect set the sides from the theme's ring width).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column of 100 x 80 with a padding of 10, holding a box of 32 x 32 and a halo whose effect reads a signal of
    ///   the outset, 4, and calls <c>Absolute</c> with minus the outset on every side.
    ///
    /// Steps:
    /// - Mount; read the halo's rectangle. Set the outset to 6; run a frame; read it again.
    ///
    /// Expected:
    /// - (-4, -4), 108 x 88 at first; (-6, -6), 112 x 92 after the frame.
    /// </remarks>
    [Fact]
    public void Absolute_SetAgainByAnEffect_MovesTheNodeAtTheNextFrame() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Signal<float> outset = Signal.Create(4f);
            Element halo = default;
            scene.Mount(() =>
            {
                halo = Box();
                _ = Effect.Create(() =>
                {
                    float o = outset.Get();
                    _ = halo.Absolute(-o, -o, -o, -o);
                });
                return Column(halo, Box().Width(32).Height(32)).Width(100).Height(80).Padding(10);
            });
            Rect first = scene.Tree.GetRect(halo.Node);

            outset.Set(6);
            scene.Frames.RunFrame();

            Assert.Equal((new Rect(-4, -4, 108, 88), new Rect(-6, -6, 112, 92)), (first, scene.Tree.GetRect(halo.Node)));
            scene.Dispose();
        });

    /// <summary>
    /// A side of <c>Absolute</c> that is not a finite number throws, naming the side, and leaves the node in its parent's layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene with a box in its parent's layout, with no inset.
    ///
    /// Steps:
    /// - Call <c>Absolute(left: NaN)</c>, <c>Absolute(top: ∞)</c>, <c>Absolute(right: -∞)</c>, and <c>Absolute(bottom: NaN)</c>, each
    ///   with the other sides at 0; read the position and the inset.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/> naming <c>left</c>, <c>top</c>, <c>right</c>, and <c>bottom</c>; the
    ///   box is still relative, and its inset is auto on every side.
    /// </remarks>
    [Fact]
    public void Absolute_SideNotFinite_ThrowsAndKeepsTheNodeInTheLayout() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box());

            string?[] names =
            [
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Absolute(float.NaN, 0, 0, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Absolute(0, float.PositiveInfinity, 0, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Absolute(0, 0, float.NegativeInfinity, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Absolute(0, 0, 0, float.NaN)).ParamName,
            ];
            LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;

            Assert.Equal(["left", "top", "right", "bottom"], names);
            Assert.Equal((Position.Relative, default(EdgeInsets<LengthPercentageAuto>)), (style.Position, style.Inset));
            scene.Dispose();
        });

    /// <summary>
    /// <c>Reverse</c> lays a row's children out from the right and a column's from the bottom, the first child at the end, and
    /// writes row-reverse and column-reverse.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column holding a row of 100 x 10 and a column of 10 x 60, each holding three boxes of 10 x 10, each reversed.
    ///
    /// Steps:
    /// - Mount; read the boxes' rectangles in their parents and the two directions.
    ///
    /// Expected:
    /// - The row's boxes are at x 90, 80, and 70; the column's at y 50, 40, and 30. The directions are row-reverse and
    ///   column-reverse.
    /// </remarks>
    [Fact]
    public void Reverse_OnARowAndAColumn_LaysTheChildrenOutFromTheEnd() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] inRow = new Element[3];
            Element[] inColumn = new Element[3];
            Element row = default;
            Element column = default;
            scene.Mount(() =>
            {
                for (int i = 0; i < 3; i++)
                {
                    inRow[i] = Box().Width(10).Height(10);
                    inColumn[i] = Box().Width(10).Height(10);
                }

                row = Row(inRow).Width(100).Height(10).Reverse();
                column = Column(inColumn).Width(10).Height(60).Reverse();
                return Column(row, column);
            });

            Assert.Equal([90f, 80f, 70f], Array.ConvertAll(inRow, box => scene.Tree.GetRect(box.Node).X));
            Assert.Equal([50f, 40f, 30f], Array.ConvertAll(inColumn, box => scene.Tree.GetRect(box.Node).Y));
            Assert.Equal((FlexDirection.RowReverse, FlexDirection.ColumnReverse), (FlexOf(scene, row).Direction, FlexOf(scene, column).Direction));
            scene.Dispose();
        });

    /// <summary>
    /// <c>Reverse</c> on a row that is already reversed keeps it reversed and changes nothing: no new style, no mark, no layout root,
    /// and no frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a reversed row with a box of 20 x 10, laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Call <c>Reverse</c> on the row again; read the style's version, the row's marks, the layout roots, the frame asked for, the
    ///   direction, and the box's rectangle.
    ///
    /// Expected:
    /// - The version is as before, the row is not marked, no layout root is queued, no frame is asked for, the direction is still
    ///   row-reverse, and the box is still at x 180 of the row of 200.
    /// </remarks>
    [Fact]
    public void Reverse_Again_KeepsTheRowReversedAndChangesNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element row = default;
            Element box = default;
            scene.Mount(() => row = Row(box = Box().Width(20).Height(10)).Reverse());
            scene.Scheduler.Run();
            Assert.False(scene.Scheduler.Pending);
            ulong version = scene.Tree.Nodes.GetRef(row.Node).Versions.LayoutStyle;

            _ = row.Reverse();

            Assert.Equal(
                (version, DirtyFlags.None, 0, false, FlexDirection.RowReverse),
                (
                    scene.Tree.Nodes.GetRef(row.Node).Versions.LayoutStyle,
                    scene.Tree.Nodes.GetRef(row.Node).Dirty.SelfDirty,
                    scene.Tree.MainWindow.LayoutRoots.Count,
                    scene.Scheduler.Pending,
                    FlexOf(scene, row).Direction
                )
            );
            Assert.Equal(180, scene.Tree.GetRect(box.Node).X);
            scene.Dispose();
        });

    /// <summary>
    /// <c>Reverse</c> on a wrapping row reverses each line and keeps the wrap: the row's other properties are not reset.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row of 30 x 20 that wraps, holding four boxes of 10 x 10, reversed after the wrap is set.
    ///
    /// Steps:
    /// - Mount; read the boxes' rectangles in the row, and the row's direction and wrap.
    ///
    /// Expected:
    /// - The first line holds the first three boxes at x 20, 10, and 0, y 0; the fourth box starts the second line at x 20, y 10.
    ///   The direction is row-reverse and the wrap is still wrap.
    /// </remarks>
    [Fact]
    public void Reverse_OnAWrappingRow_ReversesEachLineAndKeepsTheWrap() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] boxes = new Element[4];
            Element row = default;
            scene.Mount(() =>
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i] = Box().Width(10).Height(10);
                }

                row = Row(boxes).Width(30).Height(20);
                var flex = (LayoutAlgorithm.Flex)UiWindow.Current!.Tree.Nodes.GetRef(row.Node).Layout.Style.Algorithm;
                UiWindow.Current!.Tree.SetStyle(
                    row.Node,
                    UiWindow.Current!.Tree.Nodes.GetRef(row.Node).Layout.Style with
                    {
                        Algorithm = flex with { Props = flex.Props with { Wrap = FlexWrap.Wrap } },
                    }
                );
                return row.Reverse();
            });

            Assert.Equal(
                [(20f, 0f), (10f, 0f), (0f, 0f), (20f, 10f)],
                Array.ConvertAll(boxes, box => (scene.Tree.GetRect(box.Node).X, scene.Tree.GetRect(box.Node).Y))
            );
            Assert.Equal((FlexDirection.RowReverse, FlexWrap.Wrap), (FlexOf(scene, row).Direction, FlexOf(scene, row).Wrap));
            scene.Dispose();
        });

    /// <summary>
    /// <c>Reverse</c> on a column that is already reversed keeps it column-reverse and changes nothing, as on a row.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a reversed column of 10 x 60 with a box of 10 x 20, laid out and drawn by the first frame.
    ///
    /// Steps:
    /// - Call <c>Reverse</c> on the column again; read the style's version, the column's marks, the layout roots, the frame asked
    ///   for, the direction, and the box's rectangle.
    ///
    /// Expected:
    /// - The version is as before, the column is not marked, no layout root is queued, no frame is asked for, the direction is
    ///   still column-reverse, and the box is still at y 40.
    /// </remarks>
    [Fact]
    public void Reverse_AgainOnAColumn_KeepsItColumnReverseAndChangesNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element column = default;
            Element box = default;
            scene.Mount(() => column = Column(box = Box().Width(10).Height(20)).Width(10).Height(60).Reverse());
            scene.Scheduler.Run();
            Assert.False(scene.Scheduler.Pending);
            ulong version = scene.Tree.Nodes.GetRef(column.Node).Versions.LayoutStyle;

            _ = column.Reverse();

            Assert.Equal(
                (version, DirtyFlags.None, 0, false, FlexDirection.ColumnReverse),
                (
                    scene.Tree.Nodes.GetRef(column.Node).Versions.LayoutStyle,
                    scene.Tree.Nodes.GetRef(column.Node).Dirty.SelfDirty,
                    scene.Tree.MainWindow.LayoutRoots.Count,
                    scene.Scheduler.Pending,
                    FlexOf(scene, column).Direction
                )
            );
            Assert.Equal(40, scene.Tree.GetRect(box.Node).Y);
            scene.Dispose();
        });

    /// <summary>
    /// <c>Reverse</c> works on a row or a column only: on a box, a grid, or a virtualized list it throws and leaves the layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column holding a box, a grid of one column, and a box that scrolls and holds a virtualized list of three items.
    ///
    /// Steps:
    /// - Call <c>Reverse</c> on each of the three; read their layout algorithms.
    ///
    /// Expected:
    /// - Each throws <see cref="InvalidOperationException"/>, and each algorithm is the same instance as before the call.
    /// </remarks>
    [Fact]
    public void Reverse_OnABoxAGridOrAList_Throws() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            Element grid = default;
            Element list = default;
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([1, 2, 3]);
            scene.Mount(() =>
                Column(
                    box = Box(),
                    grid = Grid([Track.Px(50)], []),
                    list = Box().Overflow(Overflow.Visible, Overflow.Scroll).Height(50).VirtualFor(items, static item => item, static _ => Box())
                )
            );
            Element[] nodes = [box, grid, list];
            LayoutAlgorithm[] before = Array.ConvertAll(nodes, node => scene.Tree.Nodes.GetRef(node.Node).Layout.Style.Algorithm);

            foreach (Element node in nodes)
            {
                Assert.Throws<InvalidOperationException>(() => node.Reverse());
            }

            for (int i = 0; i < nodes.Length; i++)
            {
                Assert.Same(before[i], scene.Tree.Nodes.GetRef(nodes[i].Node).Layout.Style.Algorithm);
            }

            scene.Dispose();
        });

    /// <summary>
    /// A largest width narrows a node whose width is wider and leaves a narrower one, and a smallest width above it wins, as in CSS;
    /// a negative or not finite width throws and leaves the style.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a row of three boxes 10 high: one of width 80 with a largest width of 50; one of width 30 with a largest width
    ///   of 50; one with a smallest width of 60 and a largest width of 40.
    ///
    /// Steps:
    /// - Mount; read the three rectangles and the first box's style. Call <c>MaxWidth</c> on the first box with -1, NaN, and
    ///   positive infinity, and read its style.
    ///
    /// Expected:
    /// - The boxes are 50, 30, and 60 wide, at x 0, 50, and 80; the style holds 50 pixels. Each call throws
    ///   <see cref="ArgumentOutOfRangeException"/> naming <c>width</c>, and the style still holds 50 pixels.
    /// </remarks>
    [Fact]
    public void MaxWidth_WiderWidth_IsNarrowed() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] boxes = new Element[3];
            scene.Mount(() =>
            {
                boxes[0] = Box().Width(80).MaxWidth(50).Height(10);
                boxes[1] = Box().Width(30).MaxWidth(50).Height(10);
                boxes[2] = Box().MinWidth(60).MaxWidth(40).Height(10);
                return Row(boxes);
            });
            (float X, float Width)[] placed = Array.ConvertAll(boxes, box => (scene.Tree.GetRect(box.Node).X, scene.Tree.GetRect(box.Node).Width));
            Length set = scene.Tree.Nodes.GetRef(boxes[0].Node).Layout.Style.MaxWidth;

            string?[] names =
            [
                Assert.Throws<ArgumentOutOfRangeException>(() => boxes[0].MaxWidth(-1)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => boxes[0].MaxWidth(float.NaN)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => boxes[0].MaxWidth(float.PositiveInfinity)).ParamName,
            ];

            Assert.Equal([(0f, 50f), (50f, 30f), (80f, 60f)], placed);
            Assert.Equal(Length.Px(50), set);
            Assert.Equal(["width", "width", "width"], names);
            Assert.Equal(Length.Px(50), scene.Tree.Nodes.GetRef(boxes[0].Node).Layout.Style.MaxWidth);
            scene.Dispose();
        });

    /// <summary>
    /// A largest height lowers a node whose height is taller and leaves a lower one, and a smallest height above it wins, as in CSS;
    /// a negative or not finite height throws and leaves the style.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene of a column of three boxes 10 wide: one of height 80 with a largest height of 50; one of height 30 with a largest
    ///   height of 50; one with a smallest height of 60 and a largest height of 40.
    ///
    /// Steps:
    /// - Mount; read the three rectangles and the first box's style. Call <c>MaxHeight</c> on the first box with -1, NaN, and
    ///   positive infinity, and read its style.
    ///
    /// Expected:
    /// - The boxes are 50, 30, and 60 high, at y 0, 50, and 80; the style holds 50 pixels. Each call throws
    ///   <see cref="ArgumentOutOfRangeException"/> naming <c>height</c>, and the style still holds 50 pixels.
    /// </remarks>
    [Fact]
    public void MaxHeight_TallerHeight_IsLowered() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element[] boxes = new Element[3];
            scene.Mount(() =>
            {
                boxes[0] = Box().Height(80).MaxHeight(50).Width(10);
                boxes[1] = Box().Height(30).MaxHeight(50).Width(10);
                boxes[2] = Box().MinHeight(60).MaxHeight(40).Width(10);
                return Column(boxes);
            });
            (float Y, float Height)[] placed = Array.ConvertAll(boxes, box => (scene.Tree.GetRect(box.Node).Y, scene.Tree.GetRect(box.Node).Height));
            Length set = scene.Tree.Nodes.GetRef(boxes[0].Node).Layout.Style.MaxHeight;

            string?[] names =
            [
                Assert.Throws<ArgumentOutOfRangeException>(() => boxes[0].MaxHeight(-1)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => boxes[0].MaxHeight(float.NaN)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => boxes[0].MaxHeight(float.PositiveInfinity)).ParamName,
            ];

            Assert.Equal([(0f, 50f), (50f, 30f), (80f, 60f)], placed);
            Assert.Equal(Length.Px(50), set);
            Assert.Equal(["height", "height", "height"], names);
            Assert.Equal(Length.Px(50), scene.Tree.Nodes.GetRef(boxes[0].Node).Layout.Style.MaxHeight);
            scene.Dispose();
        });

    /// <summary>
    /// The B11 layout methods and <c>Padding</c> throw on a thread that is not the UI thread before they check their values, and
    /// write nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row made and mounted on the UI thread; the test's own thread is another.
    ///
    /// Steps:
    /// - On the test's thread, call <c>Margin(1)</c>, <c>Margin(1, 2)</c>, <c>Margin(1, 2, 3, 4)</c>, <c>Absolute(left: 1)</c>,
    ///   <c>Reverse()</c>, <c>MaxWidth(10)</c>, and <c>MaxHeight(10)</c> on the row, and the three <c>Padding</c> overloads with a
    ///   first value of NaN; then read its style on the UI thread.
    ///
    /// Expected:
    /// - Each call throws <see cref="InvalidOperationException"/>, the padding calls too: the thread is checked before the
    ///   values. The row's style and its version are as before the calls.
    /// </remarks>
    [Fact]
    public void B11LayoutMethods_OffTheUiThread_Throw()
    {
        Scene? scene = null;
        Element row = default;
        LayoutStyle before = default;
        ulong version = 0;
        ui.Invoke(() =>
        {
            scene = new Scene();
            scene.Mount(() => row = Row());
            before = scene.Tree.Nodes.GetRef(row.Node).Layout.Style;
            version = scene.Tree.Nodes.GetRef(row.Node).Versions.LayoutStyle;
        });

        Assert.Throws<InvalidOperationException>(() => row.Margin(1));
        Assert.Throws<InvalidOperationException>(() => row.Margin(1, 2));
        Assert.Throws<InvalidOperationException>(() => row.Margin(1, 2, 3, 4));
        Assert.Throws<InvalidOperationException>(() => row.Absolute(left: 1));
        Assert.Throws<InvalidOperationException>(() => row.Reverse());
        Assert.Throws<InvalidOperationException>(() => row.MaxWidth(10));
        Assert.Throws<InvalidOperationException>(() => row.MaxHeight(10));
        Assert.Throws<InvalidOperationException>(() => row.Padding(float.NaN));
        Assert.Throws<InvalidOperationException>(() => row.Padding(float.NaN, 1));
        Assert.Throws<InvalidOperationException>(() => row.Padding(float.NaN, 1, 1, 1));

        ui.Invoke(() =>
        {
            Assert.Equal(
                (before, version),
                (scene!.Tree.Nodes.GetRef(row.Node).Layout.Style, scene!.Tree.Nodes.GetRef(row.Node).Versions.LayoutStyle)
            );
            scene!.Dispose();
        });
    }

    /// <summary>
    /// A scene of Taffy's XML suite built through the public methods (margins, absolute positions, reversed rows and columns, and
    /// largest sizes) writes the style that the test's attributes give and lays out to Chrome's rectangles (design §13.1, "The
    /// other parts").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Cases from <c>Fixtures/Taffy/flex.xml</c>: <c>margin_left</c>, <c>margin_right</c>,
    ///   <c>intrinsic_sizing_main_size_row_negative_margin_multiple_items</c> (negative margins),
    ///   <c>absolute_layout_start_top_end_bottom</c>, <c>absolute_layout_width_height_end_bottom</c>,
    ///   <c>absolute_layout_in_row_reverse_container</c> (an absolute node with no side in a reversed row),
    ///   <c>flex_direction_row_reverse</c>, <c>flex_direction_column_reverse</c>, <c>max_width</c>, and <c>max_height</c>. Each
    ///   test's tree is written with <c>Row</c>, <c>Column</c>, <c>Box</c>, and the public methods. Its root, absolute in a viewport
    ///   of max-content in the test, is the item of a row in the scene's window, which sizes it at its max-content width too; an
    ///   absolute root there would be sized against the window's definite width, which the test does not lay out.
    ///
    /// Steps:
    /// - Mount the scene; compare each node's inset, margin, largest sizes, and direction, and the position of each node below the
    ///   root, with the test's input, and each rectangle with its expectations, rounded as Taffy rounds them.
    ///
    /// Expected:
    /// - No difference.
    /// </remarks>
    /// <param name="name">The test in the fixture files.</param>
    [Theory]
    [MemberData(nameof(B11FixtureNames))]
    public void B11LayoutMethods_TaffyScene_MatchesChrome(string name) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element root = default;
            scene.Mount(() => Row(root = BuildB11Scene(name)));

            IReadOnlyList<string> differences = TaffyFixture.CompareBuilt(name, scene.Tree, root.Node);
            Assert.True(differences.Count == 0, $"{name}\n{string.Join('\n', differences)}");
            scene.Dispose();
        });

    // The tree of a Taffy test written with the public methods; each line names the attributes of the test's input it stands for.
    private static Element BuildB11Scene(string name) =>
        name switch
        {
            // width 100, height 100 > width 10, margin-left 10
            "flex/margin_left__border_box_ltr" => Row(Box().Width(10).Margin(10, 0, 0, 0)).Width(100).Height(100),

            // justify-content flex-end, width 100, height 100 > width 10, margin-right 10
            "flex/margin_right__border_box_ltr" => Row(Box().Width(10).Margin(0, 0, 10, 0))
                .JustifyContent(JustifyContent.FlexEnd)
                .Width(100)
                .Height(100),

            // no size > width 100; width 0, margin-left -10; margin-left -10, padding-left 5, border-right 1
            "flex/intrinsic_sizing_main_size_row_negative_margin_multiple_items__border_box_ltr" => Row(
                Box().Width(100),
                Box().Width(0).Margin(-10, 0, 0, 0),
                Box().Margin(-10, 0, 0, 0).Padding(5, 0, 0, 0).Border(new BorderWidths(0, 0, 1, 0), new Paint(Gray))
            ),

            // width 100, height 100 > top 10, left 10, bottom 10, right 10, absolute
            "flex/absolute_layout_start_top_end_bottom__border_box_ltr" => Row(Box().Absolute(10, 10, 10, 10)).Width(100).Height(100),

            // width 100, height 100 > width 10, height 10, bottom 10, right 10, absolute
            "flex/absolute_layout_width_height_end_bottom__border_box_ltr" => Row(Box().Width(10).Height(10).Absolute(right: 10, bottom: 10))
                .Width(100)
                .Height(100),

            // row-reverse, width 100, height 100 > width 20, height 20, absolute
            "flex/absolute_layout_in_row_reverse_container__border_box_ltr" => Row(Box().Width(20).Height(20).Absolute())
                .Reverse()
                .Width(100)
                .Height(100),

            // row-reverse, width 100, height 100 > three of width 10
            "flex/flex_direction_row_reverse__border_box_ltr" => Row(Box().Width(10), Box().Width(10), Box().Width(10))
                .Reverse()
                .Width(100)
                .Height(100),

            // column-reverse, width 100, height 100 > three of height 10
            "flex/flex_direction_column_reverse__border_box_ltr" => Column(Box().Height(10), Box().Height(10), Box().Height(10))
                .Reverse()
                .Width(100)
                .Height(100),

            // column, width 100, height 100 > height 10, max-width 50
            "flex/max_width__border_box_ltr" => Column(Box().Height(10).MaxWidth(50)).Width(100).Height(100),

            // width 100, height 100 > width 10, max-height 50
            "flex/max_height__border_box_ltr" => Row(Box().Width(10).MaxHeight(50)).Width(100).Height(100),

            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "The test has no scene built with the public methods."),
        };
}
