using System.Numerics;
using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The viewbox (design §13.1, "The container group", Viewbox; row B3, the first implementation PR): its five fits, its clip, its size
// from the content's, and a new size that lays the content out no more. The content here is boxes of fixed sizes; the scale is the
// transform of the node the viewbox makes between itself and the content.
[Collection(UiThreadGroup.Name)]
public sealed class ViewboxTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// Each fit centers the content in the box and scales it about its center as an image's fit fills its box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100; a viewbox of 100 x 100 at (0, 0) with a box of 40 x 20 as its content.
    ///
    /// Steps:
    /// - Mount it with the fit; read the node between the viewbox and the content.
    ///
    /// Expected:
    /// - The node is 40 x 20 at (30, 40). Its transform scales by 2.5 for Contain, 5 for Cover, 2.5 across and 5 down for Fill, and
    ///   1 for ScaleDown and None. A viewbox of 20 x 20 with ScaleDown scales by 0.5, its node at (-10, 0).
    /// </remarks>
    /// <param name="fit">The fit.</param>
    /// <param name="side">The viewbox's width and height.</param>
    /// <param name="x">The expected horizontal scale.</param>
    /// <param name="y">The expected vertical scale.</param>
    [Theory]
    [InlineData(ImageFit.Contain, 100, 2.5f, 2.5f)]
    [InlineData(ImageFit.Cover, 100, 5f, 5f)]
    [InlineData(ImageFit.Fill, 100, 2.5f, 5f)]
    [InlineData(ImageFit.ScaleDown, 100, 1f, 1f)]
    [InlineData(ImageFit.None, 100, 1f, 1f)]
    [InlineData(ImageFit.ScaleDown, 20, 0.5f, 0.5f)]
    public void Fit_CentersAndScalesTheContent(ImageFit fit, float side, float x, float y) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Viewbox(Box().Width(40).Height(20), fit).Width(side).Height(side));

            NodeHandle inner = scene.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal(new Rect((side - 40) / 2, (side - 20) / 2, 40, 20), scene.Tree.GetRect(inner));
            Assert.Equal(Matrix3x2.CreateScale(x, y), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);
        });

    /// <summary>
    /// The content is hit where it is drawn, scaled, and not where its box lies before the scale; what goes past the viewbox is
    /// cut off and is not hit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100. A row of a box of 50 x 100, a Contain viewbox of 50 x 100 whose content is a box of 40 x 20 that counts
    ///   its clicks, and a Cover viewbox of 50 x 100 with the same content.
    ///
    /// Steps:
    /// - Click (52, 45), inside the first content as drawn (50 to 100 across, 37.5 to 62.5 down) and outside its box before the
    ///   scale (55 to 95, 40 to 60); click (75, 20), inside the first viewbox and above the content drawn. Click (105, 50) and
    ///   (95, 80): the second content is drawn 200 x 100 over 25 to 225 across, its viewbox is 100 to 150, and the first content
    ///   is not drawn at (95, 80).
    ///
    /// Expected:
    /// - The first content counts 1 click; the second counts 1.
    /// </remarks>
    [Fact]
    public void HitTest_FollowsTheScale_AndTheClip() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            int first = 0;
            int second = 0;
            scene.Mount(() =>
                Row(
                    Box().Width(50).Height(100),
                    Viewbox(Box().Width(40).Height(20).OnClick(() => first++)).Width(50).Height(100),
                    Viewbox(Box().Width(40).Height(20).OnClick(() => second++), ImageFit.Cover).Width(50).Height(100)
                )
            );

            scene.Click(52, 45);
            scene.Click(75, 20);
            scene.Click(105, 50);
            scene.Click(95, 80);

            Assert.Equal(1, first);
            Assert.Equal(1, second);
        });

    /// <summary>
    /// A viewbox given no size takes the content's, scaled to fit the space its parent gives; given its width under a parent of
    /// unbounded height, it takes its height from the content's ratio; a parent's bounded height bounds the scale too, and the box
    /// is as high as the scaled content (Avalonia's <c>Viewbox.MeasureOverride</c>).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100; content boxes of 40 x 20, and of 40 x 40 for the last two viewboxes.
    ///
    /// Steps:
    /// - Mount a column of: a row with a viewbox of no size; a row with a viewbox of width 80; a viewbox of no size in the column,
    ///   which stretches it across; a scroll view (unbounded height) with a viewbox of width 160 over the 40 x 40 content. Then, apart,
    ///   a row 30 high that does not stretch its items, with a viewbox of width 160 over the 40 x 40 content.
    ///
    /// Expected:
    /// - The viewboxes are 40 x 20, 80 x 40, 200 x 100, and 160 x 160: the width alone gives the scale 4. In the box 30 high, the
    ///   height bounds the scale to 0.75: the viewbox is 160 x 30 and scales by 0.75. The given width does not decide the height
    ///   alone; the available height bounds it too.
    /// </remarks>
    [Fact]
    public void Size_FollowsTheContentScaledToTheSpace() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element[] made = new Element[4];
            scene.Mount(() =>
                Column(
                    Row(made[0] = Viewbox(Box().Width(40).Height(20))),
                    Row(made[1] = Viewbox(Box().Width(40).Height(20)).Width(80)),
                    made[2] = Viewbox(Box().Width(40).Height(20)),
                    ScrollView(made[3] = Viewbox(Box().Width(40).Height(40)).Width(160)).Height(20)
                )
            );

            Assert.Equal(
                [(40f, 20f), (80f, 40f), (200f, 100f), (160f, 160f)],
                made.Select(e => (scene.Tree.GetRect(e.Node).Width, scene.Tree.GetRect(e.Node).Height))
            );

            using var bounded = new Scene();
            Element box = default;
            bounded.Mount(() => Row(box = Viewbox(Box().Width(40).Height(40)).Width(160)).Height(30).AlignItems(AlignItems.Start));
            Assert.Equal(new Rect(0, 0, 160, 30), bounded.Tree.GetRect(box.Node));
            NodeHandle inner = bounded.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal(Matrix3x2.CreateScale(0.75f), bounded.Tree.Nodes.GetRef(inner).Visual?.Transform);
        });

    /// <summary>
    /// A viewbox clips without being a scroll container, and a flex row makes it smaller than its content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100. A row 100 wide with a viewbox of no size over a box of 400 x 20. A None viewbox of 100 x 100 over a
    ///   row of a box 250 wide and a focusable box 50 wide (the content is 300 wide, from -100 to 200 in the viewbox).
    ///
    /// Steps:
    /// - Mount both in a column; read the first viewbox's box. Focus the focusable box; run the frame. Bring the accessibility tree up to date.
    ///   In a second scene, a box of 50 x 50 that scrolls a box 200 high; bring its accessibility tree up to date.
    ///
    /// Expected:
    /// - The first viewbox is 100 x 5 (its height from its width, as a flex item's cross size follows its main size) and scales by 0.25. Neither viewbox is a scroll container: the second has no scroll offset
    ///   after the focus (a scroll container would scroll to reveal the focused box, design §7), and the accessibility tree gives
    ///   neither the scroll viewer role (which follows <see cref="LayoutStyle.IsScrollContainer"/>): neither has a role, so neither
    ///   has an accessibility node. The scrolling box of the second scene has a node, with the role.
    /// </remarks>
    [Fact]
    public void Clip_IsNoScrollContainer_AndShrinksInARow() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element first = default;
            Element second = default;
            Element target = default;
            scene.Mount(() =>
            {
                target = Box().Width(50).Height(20).Focusable();
                second = Viewbox(Row(Box().Width(250).Height(20), target), ImageFit.None).Width(100).Height(100);
                return Column(Row(first = Viewbox(Box().Width(400).Height(20))).Width(100), second);
            });

            Assert.Equal(new Rect(0, 0, 100, 5), scene.Tree.GetRect(first.Node));
            NodeHandle inner = scene.Tree.Nodes.GetRef(first.Node).FirstChild;
            Assert.Equal(Matrix3x2.CreateScale(0.25f), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);

            _ = scene.Tree.MainWindow.Focus.Focus(target.Node);
            scene.Frame();
            Assert.Equal(target.Node, scene.Tree.MainWindow.Focus.Focused);
            Assert.Equal(Vector2.Zero, scene.Tree.ScrollOffsetOf(second.Node));
            Assert.False(scene.Tree.Nodes.GetRef(first.Node).Layout.Style.IsScrollContainer);
            Assert.False(scene.Tree.Nodes.GetRef(second.Node).Layout.Style.IsScrollContainer);

            AccessibilityTree accessibility = scene.Tree.MainWindow.Accessibility;
            accessibility.Start();
            accessibility.Update();
            Assert.Null(accessibility.Find(first.Node));
            Assert.Null(accessibility.Find(second.Node));

            using var control = new Scene();
            Element scroller = default;
            control.Mount(() => scroller = Box(Box().Height(200)).Overflow(Overflow.Scroll, Overflow.Scroll).Width(50).Height(50));
            control.Tree.MainWindow.Accessibility.Start();
            control.Tree.MainWindow.Accessibility.Update();
            Assert.Equal(SemanticsRole.ScrollViewer, control.Tree.MainWindow.Accessibility.Find(scroller.Node)?.Role);
        });

    /// <summary>
    /// A new size of the window changes the viewbox's size and its scale, and lays out none of its content; a new size of the
    /// content fits it again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100; a viewbox that the window's width stretches, whose content is a column of 10 boxes of 40 x 2.
    ///
    /// Steps:
    /// - Record the nodes whose layout runs; make the window 300 x 150. Then give the column's boxes the width 80.
    ///
    /// Expected:
    /// - After the resize, the viewbox is 300 x 150 and scales by 7.5; no node of the column ran its layout, the viewbox did. After
    ///   the new width, it is 300 x 75 and scales by 3.75.
    /// </remarks>
    [Fact]
    public void Resize_ScalesAgain_AndLaysTheContentOutNoMore() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element box = default;
            Element column = default;
            var rows = new Element[10];
            scene.Mount(() =>
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    rows[i] = Box().Width(40).Height(2);
                }

                column = Column(rows);
                return box = Viewbox(column);
            });
            NodeHandle inner = scene.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal(Matrix3x2.CreateScale(5), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);

            var ran = new List<NodeHandle>();
            scene.Tree.LayoutRunHook = ran.Add;
            scene.Frames.Resize(new Size(300, 150), 1);

            Assert.Equal(new Rect(0, 0, 300, 150), scene.Tree.GetRect(box.Node));
            Assert.Equal(Matrix3x2.CreateScale(7.5f), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);
            Assert.Contains(box.Node, ran);
            Assert.DoesNotContain(inner, ran);
            Assert.DoesNotContain(column.Node, ran);
            Assert.All(rows, row => Assert.DoesNotContain(row.Node, ran));

            foreach (Element row in rows)
            {
                _ = row.Width(80);
            }

            scene.Frame();
            Assert.Equal(new Rect(0, 0, 300, 75), scene.Tree.GetRect(box.Node));
            Assert.Equal(Matrix3x2.CreateScale(3.75f), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);
        });

    /// <summary>
    /// A viewbox of a fixed size, which its layout does not measure again, still fits a content of a new size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100; a viewbox of 100 x 100 over a box of 40 x 20.
    ///
    /// Steps:
    /// - Mount it; give the box the width 50; run the frame.
    ///
    /// Expected:
    /// - The viewbox stays 100 x 100; it scales by 2.5, then by 2. The node between is centered at its own size, 50 x 20 at (25, 40),
    ///   and scales about its center.
    /// </remarks>
    [Fact]
    public void FixedSize_NewContentSize_FitsAgain() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element box = default;
            Element content = default;
            scene.Mount(() => box = Viewbox(content = Box().Width(40).Height(20)).Width(100).Height(100));
            NodeHandle inner = scene.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal(Matrix3x2.CreateScale(2.5f), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);

            _ = content.Width(50);
            scene.Frame();

            Assert.Equal(new Rect(0, 0, 100, 100), scene.Tree.GetRect(box.Node));
            Assert.Equal(Matrix3x2.CreateScale(2), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);
            Assert.Equal(new Rect(25, 40, 50, 20), scene.Tree.GetRect(inner));
        });

    /// <summary>
    /// The viewbox fits its content into its content box: inside its padding and border, and its size takes them in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100; content boxes of 40 x 20. Each viewbox has the padding 10 left, 0 top, 20 right, 30 bottom, and a
    ///   border 5 wide: its content box is 40 narrower and 40 lower than its border box, and starts at (15, 5).
    ///
    /// Steps:
    /// - Mount a viewbox of 100 x 100. Then, apart, a scroll view (unbounded height) with a viewbox 200 wide and no height.
    ///
    /// Expected:
    /// - The first content box is 60 x 60: the content scales by 1.5, and the node between is at (25, 25), the middle of the
    ///   content box. The second content box is 160 wide: the content scales by 4, the viewbox is 200 x 120 (80 for the scaled
    ///   content and 40 for the padding and border), and the node between is at (75, 35).
    /// </remarks>
    [Fact]
    public void PaddingAndBorder_BoundTheContentBox() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Framed(Viewbox(Box().Width(40).Height(20))).Width(100).Height(100));
            NodeHandle inner = scene.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal(new Rect(25, 25, 40, 20), scene.Tree.GetRect(inner));
            Assert.Equal(Matrix3x2.CreateScale(1.5f), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);

            using var unbounded = new Scene();
            Element open = default;
            unbounded.Mount(() => ScrollView(open = Framed(Viewbox(Box().Width(40).Height(20))).Width(200)));
            NodeHandle openInner = unbounded.Tree.Nodes.GetRef(open.Node).FirstChild;
            Assert.Equal((200f, 120f), (unbounded.Tree.GetRect(open.Node).Width, unbounded.Tree.GetRect(open.Node).Height));
            Assert.Equal(new Rect(75, 35, 40, 20), unbounded.Tree.GetRect(openInner));
            Assert.Equal(Matrix3x2.CreateScale(4), unbounded.Tree.Nodes.GetRef(openInner).Visual?.Transform);
        });

    /// <summary>
    /// The viewbox's minimum and maximum sizes bound its size, and the content then fits the bounded box.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100; content boxes of 40 x 20; each viewbox alone in a scroll view (unbounded height).
    ///
    /// Steps:
    /// - Mount, each in its own scene: a viewbox 200 wide with a maximum height of 50; a viewbox 80 wide with a minimum height of
    ///   60; a viewbox 200 wide with a maximum width of 100.
    ///
    /// Expected:
    /// - The first is 200 x 50: the maximum bounds the scale to 2.5 (not 5, from the width), the node between at (80, 15). The
    ///   second is 80 x 60: the width scales by 2 and the scaled content is 40 high, the minimum makes the box higher, and the
    ///   node between is at (20, 20). The third is 100 x 50: the maximum width gives the scale 2.5, the node between at (30, 15).
    /// </remarks>
    /// <param name="width">The viewbox's width.</param>
    /// <param name="min">The minimum height, or 0 for none.</param>
    /// <param name="maxWidth">The maximum width, or 0 for none.</param>
    /// <param name="maxHeight">The maximum height, or 0 for none.</param>
    /// <param name="expected">The viewbox's expected width, height, scale, and the node's x and y.</param>
    [Theory]
    [InlineData(200, 0, 0, 50, new float[] { 200, 50, 2.5f, 80, 15 })]
    [InlineData(80, 60, 0, 0, new float[] { 80, 60, 2, 20, 20 })]
    [InlineData(200, 0, 100, 0, new float[] { 100, 50, 2.5f, 30, 15 })]
    public void MinAndMaxSizes_BoundTheBox(float width, float min, float maxWidth, float maxHeight, float[] expected) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element box = default;
            scene.Mount(() =>
            {
                box = Viewbox(Box().Width(40).Height(20)).Width(width);
                LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;
                scene.Tree.SetStyle(
                    box.Node,
                    style with
                    {
                        MinHeight = min > 0 ? Length.Px(min) : style.MinHeight,
                        MaxWidth = maxWidth > 0 ? Length.Px(maxWidth) : style.MaxWidth,
                        MaxHeight = maxHeight > 0 ? Length.Px(maxHeight) : style.MaxHeight,
                    }
                );
                return ScrollView(box);
            });

            NodeHandle inner = scene.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal((expected[0], expected[1]), (scene.Tree.GetRect(box.Node).Width, scene.Tree.GetRect(box.Node).Height));
            Assert.Equal(Matrix3x2.CreateScale(expected[2]), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);
            Assert.Equal(new Rect(expected[3], expected[4], 40, 20), scene.Tree.GetRect(inner));
        });

    /// <summary>
    /// A viewbox in a viewbox scales by its own fit, and the outer scales the inner as any content: a new size of the outer lays
    /// out neither the inner viewbox nor its content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100. An outer viewbox that the window's width stretches (its height is not bounded), over an inner
    ///   viewbox of 80 x 80 over a box of 40 x 20.
    ///   Apart, the same with an inner viewbox of no size.
    ///
    /// Steps:
    /// - Mount the first; record the nodes whose layout runs; make the window 300 x 150. Mount the second.
    ///
    /// Expected:
    /// - The inner scales by 2, its node between at (20, 30). The outer's width scales its 80 x 80 content by 2.5: the outer is
    ///   200 x 200, its node between at (60, 60). After the resize, the outer scales by 3.75 and no node of the inner viewbox ran
    ///   its layout. In the second, the
    ///   inner viewbox, laid out with no bound, takes its content's size and scales by 1, and the outer scales it by 5.
    /// </remarks>
    [Fact]
    public void Nested_EachScalesByItsOwnFit() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element outer = default;
            Element inner = default;
            Element content = default;
            scene.Mount(() =>
            {
                inner = Viewbox(content = Box().Width(40).Height(20)).Width(80).Height(80);
                return outer = Viewbox(inner);
            });
            NodeHandle outerBetween = scene.Tree.Nodes.GetRef(outer.Node).FirstChild;
            NodeHandle innerBetween = scene.Tree.Nodes.GetRef(inner.Node).FirstChild;
            Assert.Equal(new Rect(20, 30, 40, 20), scene.Tree.GetRect(innerBetween));
            Assert.Equal(Matrix3x2.CreateScale(2), scene.Tree.Nodes.GetRef(innerBetween).Visual?.Transform);
            Assert.Equal(new Rect(60, 60, 80, 80), scene.Tree.GetRect(outerBetween));
            Assert.Equal(Matrix3x2.CreateScale(2.5f), scene.Tree.Nodes.GetRef(outerBetween).Visual?.Transform);

            var ran = new List<NodeHandle>();
            scene.Tree.LayoutRunHook = ran.Add;
            scene.Frames.Resize(new Size(300, 150), 1);
            Assert.Equal(Matrix3x2.CreateScale(3.75f), scene.Tree.Nodes.GetRef(outerBetween).Visual?.Transform);
            Assert.DoesNotContain(inner.Node, ran);
            Assert.DoesNotContain(innerBetween, ran);
            Assert.DoesNotContain(content.Node, ran);

            using var unsized = new Scene();
            Element outer2 = default;
            Element inner2 = default;
            unsized.Mount(() => outer2 = Viewbox(inner2 = Viewbox(Box().Width(40).Height(20))));
            NodeHandle inner2Between = unsized.Tree.Nodes.GetRef(inner2.Node).FirstChild;
            NodeHandle outer2Between = unsized.Tree.Nodes.GetRef(outer2.Node).FirstChild;
            Assert.Equal((40f, 20f), (unsized.Tree.GetRect(inner2.Node).Width, unsized.Tree.GetRect(inner2.Node).Height));
            Assert.Equal(Matrix3x2.CreateScale(1), unsized.Tree.Nodes.GetRef(inner2Between).Visual?.Transform);
            Assert.Equal(Matrix3x2.CreateScale(5), unsized.Tree.Nodes.GetRef(outer2Between).Visual?.Transform);
        });

    /// <summary>
    /// A transform set on the content stays the content's: the viewbox's scale is on the node it makes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window of 200 x 100; a viewbox of 100 x 100 whose content, a box of 40 x 20, is moved 3 across by a transform.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - The content's transform is the move; the node between scales by 2.5.
    /// </remarks>
    [Fact]
    public void Transform_OfTheContent_StaysItsOwn() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element content = default;
            Element box = default;
            scene.Mount(() =>
                box = Viewbox(content = Box().Width(40).Height(20).Transform(Matrix3x2.CreateTranslation(3, 0))).Width(100).Height(100)
            );

            NodeHandle inner = scene.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal(Matrix3x2.CreateTranslation(3, 0), scene.Tree.Nodes.GetRef(content.Node).Visual?.Transform);
            Assert.Equal(Matrix3x2.CreateScale(2.5f), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);
        });

    /// <summary>
    /// A fit that is none of the five is refused.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window's root function that makes a viewbox with the fit 5.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - <see cref="ArgumentOutOfRangeException"/> for <c>fit</c>.
    /// </remarks>
    [Fact]
    public void Fit_OutOfRange_Throws() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(() => scene.Mount(() => Viewbox(Box(), (ImageFit)5)));
            Assert.Equal("fit", thrown.ParamName);
        });

    /// <summary>
    /// A frame that the window's new size lays out, which scales the viewbox again, allocates nothing (design §13.1, "Measures" 7).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The resized scene above; warmed up with 20 resizes to 200 x 200 and 220 x 200 in turn.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: tell the tree of a new width, 200 or 220 in
    ///   turn, and run the frame. The width bounds the scale: 5 and 5.5.
    ///
    /// Expected:
    /// - 0 bytes in every window; the last frame's scale follows the last width.
    /// </remarks>
    [Fact]
    public void Resize_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element box = default;
            scene.Mount(() =>
            {
                var rows = new Element[10];
                for (int i = 0; i < rows.Length; i++)
                {
                    rows[i] = Box().Width(40).Height(2);
                }

                return box = Viewbox(Column(rows));
            });

            for (int i = 0; i < 20; i++)
            {
                scene.ResizeTo(200 + ((i & 1) * 20));
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, i => scene.ResizeTo(200 + ((i & 1) * 20)));
            scene.ResizeTo(220);
            NodeHandle inner = scene.Tree.Nodes.GetRef(box.Node).FirstChild;
            Assert.Equal(Matrix3x2.CreateScale(5.5f), scene.Tree.Nodes.GetRef(inner).Visual?.Transform);
        });

    // A window of 200 x 100 logical pixels with no text: its tree, frames, and input.
    // The padding 10 left, 0 top, 20 right, 30 bottom, and a border 5 wide.
    private static Element Framed(Element element) => element.Padding(10, 0, 20, 30).Border(5, new Paint(Gray));

    private sealed class Scene : IDisposable
    {
        private ScopeHandle _scope;

        public Scene()
        {
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Atlas = new GlyphAtlas(new NoGlyphs());
            Frames = new WindowFrames(Tree, Root, new CountingTarget(), Atlas, Scheduler, Gray);
            Input = new WindowInput(Tree, Frames, new NoPlatform());
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public GlyphAtlas Atlas { get; }

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public WindowInput Input { get; }

        public void Mount(Func<Element> root)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(Root, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Frames.Resize(new Size(200, 100), 1);
        }

        // Runs the frame asked for, if one is.
        public void Frame()
        {
            if (Scheduler.Pending)
            {
                Scheduler.Run();
            }
        }

        // Tells the tree of a new width of the window, 200 high, as the window's resize does, and runs the frame it asks for.
        public void ResizeTo(float width)
        {
            Invalidation.NotifyWindowResized(Tree, Root, new Size(width, 200));
            Frames.RunFrame();
        }

        public void Click(int x, int y)
        {
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Down,
                    x,
                    y,
                    PointerButton.Left,
                    PointerButtons.Left,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Up,
                    x,
                    y,
                    PointerButton.Left,
                    PointerButtons.None,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            Atlas.Dispose();
        }
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
