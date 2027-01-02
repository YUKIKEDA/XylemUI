using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The pinned child of a scroll container and the notice of a scroll (row B10, design §13.1, "The scroll group"): a pinned child
// is placed against the container's inner border edge, adds nothing to the range, and is drawn and hit over the content with no
// scroll translation; Scrolled tells once what moved the position.
[Collection(UiThreadGroup.Name)]
public sealed class PinnedScrollTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);
    private static readonly Color Red = Color.FromRgb(0xCC3333);

    // Top 0 and right 0, the other sides automatic.
    private static readonly EdgeInsets<LengthPercentageAuto> TopRight = new(
        LengthPercentageAuto.Auto,
        LengthPercentageAuto.Px(0),
        LengthPercentageAuto.Px(0),
        LengthPercentageAuto.Auto
    );

    /// <summary>
    /// A pinned child is placed against the inner border edge, in the scrollbar's room; it adds nothing to the range; and after a
    /// scroll it is drawn where it was, over the content, which moved, and the window places it there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 x 100 whose height scrolls, with a scrollbar's room 10 wide, holding a column of four boxes 50 high
    ///   (content 200 high) and a pinned child 10 x 400 at the top right, red; the boxes are gray.
    ///
    /// Steps:
    /// - Mount; read the pinned child's rectangle and the range. Scroll to (0, 100); run the frame; read the fills.
    ///
    /// Expected:
    /// - The pinned child is at x = 190, y = 0. The largest position is (0, 100): the content's, not the 400 of the pinned child.
    /// - The first gray fill is at y = −100; the last fill is the red one, at (190, 0); its window box is (190, 0, 10, 400).
    /// </remarks>
    [Fact]
    public void Pinned_StaysInPlace_AddsNoRange_AndIsDrawnLast()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            Element pinned = default;
            scene.Mount(() =>
            {
                (Element view, pinned) = View(state, background: true);
                return view;
            });

            Rect at = scene.Tree.Nodes.GetRef(pinned.Node).Layout.Rect;
            Vector2 max = state.MaxOffset.Get();
            state.ScrollTo(new Vector2(0, 100));
            scene.Scheduler.Run();

            Assert.Equal(new Rect(190, 0, 10, 400), at);
            Assert.Equal(new Vector2(0, 100), max);
            List<FillRectCommand> fills = Fills(scene.Frames.List);
            Assert.Equal(-100, fills[0].Y);
            Assert.Equal(Gray, fills[0].Color);
            Assert.Equal(Red, fills[^1].Color);
            Assert.Equal((190f, 0f), (fills[^1].X, fills[^1].Y));
            Assert.Equal(new Rect(190, 0, 10, 400), scene.Frames.WindowBox(pinned.Node));
            scene.Dispose();
        });
    }

    /// <summary>
    /// A pinned child is hit over the content where it is drawn, and a wheel over it scrolls its container.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scroll view of the first test, whose boxes and pinned child count their clicks.
    ///
    /// Steps:
    /// - Scroll to (0, 50); run the frame. Click at (195, 50), over the pinned child and a box's right end. Click at (10, 50). Send a
    ///   wheel of (0, 30) at (195, 50).
    ///
    /// Expected:
    /// - The first click reaches the pinned child alone; the second the box at index 2; the position is then (0, 80).
    /// </remarks>
    [Fact]
    public void Pinned_IsHitOverTheContent_AndTheWheelOverItScrolls()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            var clicked = new List<int>();
            scene.Mount(() =>
            {
                (Element view, Element pinned) = View(state, clicked: clicked);
                _ = pinned.OnClick(() => clicked.Add(-1));
                return view;
            });
            state.ScrollTo(new Vector2(0, 50));
            scene.Scheduler.Run();

            scene.Click(195, 50);
            int[] afterPinned = [.. clicked];
            scene.Click(10, 50);
            scene.Wheel(195, 50, new Vector2(0, 30));

            Assert.Equal([-1], afterPinned);
            Assert.Equal([-1, 2], clicked);
            Assert.Equal(new Vector2(0, 80), state.Offset.Get());
            scene.Dispose();
        });
    }

    /// <summary>
    /// Of <c>Pinned</c> and <c>Absolute</c> on a child of a scroll container, the later call wins (Issue #1574): a pinned child
    /// that is then made absolute moves with the content at a scroll, and an absolute child that is then pinned stays where it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scroll view of the first test, with two more children of 10 x 10 in the container: one with <c>Pinned(top: 0, left:
    ///   0)</c>, the other with <c>Absolute(top: 0, left: 20)</c>.
    ///
    /// Steps:
    /// - Mount. Call <c>Absolute(top: 0, left: 0)</c> on the first and <c>Pinned(top: 0, left: 20)</c> on the second; run the frame.
    ///   Scroll to (0, 50); run the frame; read the window boxes of the two.
    ///
    /// Expected:
    /// - The first, now absolute, is at (0, −50): it moved with the content. The second, now pinned, is at (20, 0).
    /// </remarks>
    [Fact]
    public void PinnedThenAbsolute_Scrolls_AbsoluteThenPinned_Stays()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            Element unpinned = default;
            Element pinned = default;
            scene.Mount(() =>
            {
                (Element view, _) = View(state);
                unpinned = Box().Width(10).Height(10).Pinned(top: 0, left: 0);
                pinned = Box().Width(10).Height(10).Absolute(top: 0, left: 20);
                UiTree tree = UiWindow.Current!.Tree;
                tree.AppendChild(view.Node, unpinned.Node);
                tree.AppendChild(view.Node, pinned.Node);
                return view;
            });

            _ = unpinned.Absolute(top: 0, left: 0);
            _ = pinned.Pinned(top: 0, left: 20);
            scene.Scheduler.Run();
            state.ScrollTo(new Vector2(0, 50));
            scene.Scheduler.Run();

            Assert.Equal(
                (new Rect(0, -50, 10, 10), new Rect(20, 0, 10, 10)),
                (scene.Frames.WindowBox(unpinned.Node), scene.Frames.WindowBox(pinned.Node))
            );
            scene.Dispose();
        });
    }

    /// <summary>
    /// Bringing a focused pinned child into view does not scroll its container: the child does not move with the content.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scroll view of the first test, whose pinned child is 10 x 400, reaching below the viewport.
    ///
    /// Steps:
    /// - Bring the pinned child into view; run the reveal.
    ///
    /// Expected:
    /// - The position stays (0, 0), and no notice is told.
    /// </remarks>
    [Fact]
    public void BringIntoView_APinnedChild_DoesNotScroll()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            Element pinned = default;
            scene.Mount(() =>
            {
                (Element view, pinned) = View(state);
                return view;
            });
            var told = new List<ScrollSource>();
            state.Scrolled += told.Add;

            scene.Tree.MainWindow.Focus.BringIntoView(pinned.Node);
            scene.Tree.MainWindow.Focus.RevealPending(scene.Input);

            Assert.Equal(Vector2.Zero, state.Offset.Get());
            Assert.Empty(told);
            scene.Dispose();
        });
    }

    /// <summary>
    /// Scrolled tells once what moved the position, for each source a window handles here: the wheel, a key's scroll, the app's
    /// ScrollTo, a scroll bar's write, bringing a node into view, and assistive technology's move to a position. A move that changes
    /// nothing, and a layout that keeps the position in a range that shrank, tell nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 x 100 holding a column of ten boxes 50 high (largest position 400), with a handler that records the
    ///   notices.
    ///
    /// Steps:
    /// - A wheel of (0, 10) at (10, 10). A line down from the column (the key's scroll). ScrollTo (0, 200). A scroll bar's write of
    ///   (0, 220). Bring the eighth box into view after ScrollTo (0, 0) and run the reveal. ScrollTo the same position again. Scroll
    ///   to the end and make the last box 0 high; run the frame. Move the view to (0, 100) as assistive technology does.
    ///
    /// Expected:
    /// - The notices are Wheel, Key, App, ScrollBar, App, BringIntoView, App, App, in that order: none for the repeated position or
    ///   the layout's correction to (0, 350); the last one for assistive technology's move, which left the position at (0, 100).
    /// </remarks>
    [Fact]
    public void Scrolled_TellsEachSourceOnce_AndNothingWithoutAnInput()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            Element column = default;
            Element view = default;
            Element[] boxes = new Element[10];
            scene.Mount(() =>
            {
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i] = Box().Height(50);
                }

                column = Column(boxes);
                view = ScrollView(column, state).Width(200).Height(100);
                return view;
            });
            var told = new List<ScrollSource>();
            state.Scrolled += told.Add;

            scene.Wheel(10, 10, new Vector2(0, 10));
            _ = scene.Input.ScrollFrom(column.Node, ScrollStep.LineDown);
            state.ScrollTo(new Vector2(0, 200));
            state.MoveTo(new Vector2(0, 220), ScrollSource.ScrollBar);
            state.ScrollTo(Vector2.Zero);
            scene.Tree.MainWindow.Focus.BringIntoView(boxes[7].Node);
            scene.Tree.MainWindow.Focus.RevealPending(scene.Input);
            Vector2 revealed = state.Offset.Get();
            state.ScrollTo(revealed);
            state.ScrollTo(new Vector2(0, 400));
            _ = boxes[9].Height(0);
            scene.Scheduler.Run();
            Vector2 corrected = state.Offset.Get();
            bool moved = scene.Input.ScrollTo(view.Node, new Vector2(0, 100));

            Assert.Equal(new Vector2(0, 300), revealed);
            Assert.Equal(new Vector2(0, 350), corrected);
            Assert.True(moved);
            Assert.Equal(new Vector2(0, 100), state.Offset.Get());
            Assert.Equal(
                [
                    ScrollSource.Wheel,
                    ScrollSource.Key,
                    ScrollSource.App,
                    ScrollSource.ScrollBar,
                    ScrollSource.App,
                    ScrollSource.BringIntoView,
                    ScrollSource.App,
                    ScrollSource.App,
                ],
                told
            );
            scene.Dispose();
        });
    }

    /// <summary>
    /// In a flex container, a block, and a grid that scroll and have a border, padding, and a scrollbar's room, a pinned child is
    /// placed against the inner border edge, which holds the scrollbar's room and the padding; with no inset it is at the edge's
    /// start; and it adds nothing to the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a root of 400 x 400, two boxes of 200 x 100 of the algorithm given whose height scrolls, each with a border of 3, padding
    ///   of 5, and a scrollbar's room 10 wide, holding a child 150 x 300 in the flow that does not shrink and an absolutely positioned child 10 x 10 with
    ///   top 0 and right 0. The first box also holds a pinned child 10 x 500 with top 0 and right 0, and a pinned child 20 x 20 with
    ///   no inset.
    ///
    /// Steps:
    /// - Lay out.
    ///
    /// Expected:
    /// - The first pinned child is at (187, 3): against the border, in the scrollbar's room (an absolutely positioned child that is
    ///   not pinned is at (177, 3), before the room). The second is at (3, 3), the border's start, not the content's.
    /// - The first box's largest position is the second box's, which has no pinned child.
    /// </remarks>
    /// <param name="algorithm">The algorithm of the box: "flex", "block", or "grid".</param>
    [Theory]
    [InlineData("flex")]
    [InlineData("block")]
    [InlineData("grid")]
    public void Pinned_IsPlacedAgainstTheBorder_InEachAlgorithm(string algorithm) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            LayoutStyle box = Fixed(200, 100) with
            {
                Algorithm = AlgorithmOf(algorithm),
                OverflowY = Overflow.Scroll,
                ScrollbarWidth = 10,
                Border = EdgeInsets.All(3),
                Padding = EdgeInsets.All(5),
            };
            NodeHandle pinning = Box(tree, root, box);
            NodeHandle plain = Box(tree, root, box);
            NodeHandle absolute = default;
            foreach (NodeHandle parent in new[] { pinning, plain })
            {
                _ = Box(tree, parent, Fixed(150, 300) with { FlexShrink = 0 });
                absolute = Box(tree, parent, Fixed(10, 10) with { Position = Position.Absolute, Inset = TopRight });
            }

            NodeHandle right = Box(tree, pinning, Fixed(10, 500) with { Position = Position.Absolute, Pinned = true, Inset = TopRight });
            NodeHandle start = Box(tree, pinning, Fixed(20, 20) with { Position = Position.Absolute, Pinned = true });

            LayOut(tree, root, 400, 400);

            Assert.Equal(new Rect(187, 3, 10, 500), tree.Nodes.GetRef(right).Layout.Rect);
            Assert.Equal(new Rect(177, 3, 10, 10), tree.Nodes.GetRef(absolute).Layout.Rect);
            Assert.Equal(new Rect(3, 3, 20, 20), tree.Nodes.GetRef(start).Layout.Rect);
            Assert.True(tree.MaxScrollOffsetOf(plain).Height > 0);
            Assert.Equal(tree.MaxScrollOffsetOf(plain), tree.MaxScrollOffsetOf(pinning));
        });

    /// <summary>
    /// With the vertical scrollbar's room at the start (<c>ScrollbarGutterAtStart</c>, design §13.1, "The side of the bars in
    /// right-to-left text"), a flex container, a block, and a grid put the room at the left: the content starts after it, an absolutely
    /// positioned child's containing block leaves it out at the left and not at the right, a pinned child is still placed against the
    /// border, and the range the content scrolls is the one with the room at the right.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a root of 400 x 400, two boxes of 200 x 100 of the algorithm given whose height scrolls, each with a border of 3, padding
    ///   of 5, and a scrollbar's room 10 wide, holding a child 150 x 300 in the flow that does not shrink, an absolutely positioned
    ///   child 10 x 10 with top 0 and right 0, and a pinned child 20 x 20 with no inset. The first box has its room at the start.
    ///
    /// Steps:
    /// - Lay out.
    ///
    /// Expected:
    /// - In the first box: the child in the flow at (18, 8), past the border, the room, and the padding; the absolutely positioned
    ///   child at (187, 3), against the border at the right; the pinned child at (3, 3), in the room. In the second: (8, 8);
    ///   (177, 3), before the room; and (3, 3).
    /// - The two boxes' largest positions are the same.
    /// </remarks>
    /// <param name="algorithm">The algorithm of the box: "flex", "block", or "grid".</param>
    [Theory]
    [InlineData("flex")]
    [InlineData("block")]
    [InlineData("grid")]
    public void GutterAtStart_PutsTheRoomAtTheLeft_InEachAlgorithm(string algorithm) =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            LayoutStyle box = Fixed(200, 100) with
            {
                Algorithm = AlgorithmOf(algorithm),
                OverflowY = Overflow.Scroll,
                ScrollbarWidth = 10,
                Border = EdgeInsets.All(3),
                Padding = EdgeInsets.All(5),
            };
            NodeHandle start = Box(tree, root, box with { ScrollbarGutterAtStart = true });
            NodeHandle end = Box(tree, root, box);
            var placed = new List<Vector2>();
            foreach (NodeHandle parent in new[] { start, end })
            {
                NodeHandle flow = Box(tree, parent, Fixed(150, 300) with { FlexShrink = 0 });
                NodeHandle absolute = Box(tree, parent, Fixed(10, 10) with { Position = Position.Absolute, Inset = TopRight });
                NodeHandle pinned = Box(tree, parent, Fixed(20, 20) with { Position = Position.Absolute, Pinned = true });
                LayOut(tree, root, 400, 400);
                foreach (NodeHandle child in new[] { flow, absolute, pinned })
                {
                    Rect rect = tree.Nodes.GetRef(child).Layout.Rect;
                    placed.Add(new Vector2(rect.X, rect.Y));
                }
            }

            Assert.Equal([new(18, 8), new(187, 3), new(3, 3), new(8, 8), new(177, 3), new(3, 3)], placed);
            Assert.True(tree.MaxScrollOffsetOf(end).Height > 0);
            Assert.Equal(tree.MaxScrollOffsetOf(end), tree.MaxScrollOffsetOf(start));
        });

    /// <summary>
    /// On a parent that does not scroll, the mark does nothing: the child is placed, counted in the parent's overflow, and drawn in
    /// its order as an absolutely positioned child that is not pinned.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In a root of 400 x 400, two blocks of 200 x 100 that do not scroll, each with a border of 3 and padding of 5, holding a child
    ///   10 x 500 with top 0 and right 0 and no other inset, red, and then a child 50 x 50 in the flow, gray. The child of the first
    ///   block is pinned.
    ///
    /// Steps:
    /// - Draw the tree in a window of 400 x 400.
    ///
    /// Expected:
    /// - Both red children are at (187, 3), and the two blocks' overflow is the same.
    /// - The fills are red, gray, red, gray: each block's red child is drawn before its gray one, in the tree's order.
    /// </remarks>
    [Fact]
    public void Pinned_OnAParentThatDoesNotScroll_IsAnAbsoluteChild()
    {
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            LayoutStyle block = Fixed(200, 100) with { Border = EdgeInsets.All(3), Padding = EdgeInsets.All(5) };
            var reds = new NodeHandle[2];
            var blocks = new NodeHandle[2];
            for (int i = 0; i < 2; i++)
            {
                blocks[i] = Box(tree, root, block);
                reds[i] = Box(tree, blocks[i], Fixed(10, 500) with { Position = Position.Absolute, Pinned = i == 0, Inset = TopRight });
                tree.SetBackground(reds[i], new Paint(Red));
                NodeHandle gray = Box(tree, blocks[i], Fixed(50, 50));
                tree.SetBackground(gray, new Paint(Gray));
            }

            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, new CountingTarget(), atlas, new CountingScheduler(), Gray);
            frames.Resize(new Size(400, 400), 1);

            Assert.Equal(new Rect(187, 3, 10, 500), tree.Nodes.GetRef(reds[0]).Layout.Rect);
            Assert.Equal(tree.Nodes.GetRef(reds[1]).Layout.Rect, tree.Nodes.GetRef(reds[0]).Layout.Rect);
            Assert.Equal(LayoutEngine.ScrollableOverflowOf(tree, blocks[1]), LayoutEngine.ScrollableOverflowOf(tree, blocks[0]));
            Assert.Equal([Red, Gray, Red, Gray], Fills(frames.List).Select(f => f.Color));
        });
    }

    /// <summary>
    /// The frames of wheels over a scroll container with a pinned child run no layout, tell Scrolled for each wheel, and allocate
    /// nothing, the handler's call included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The scroll view of the first test, drawn, with a handler on Scrolled that counts the notices; the tree's layout runs are
    ///   counted.
    ///
    /// Steps:
    /// - 20 times, then 1,000 times measured: a wheel of (0, 50) at (10, 10) and its frame, and a wheel of (0, −50) and its frame.
    ///
    /// Expected:
    /// - No bytes were allocated; no layout ran; every frame presented; two notices for each iteration; the last fill is the pinned
    ///   child, at (190, 0).
    /// </remarks>
    [Fact]
    public void SteadyState_WheelFramesWithAPinnedChild_RunNoLayout_AndAllocateNothing()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var state = new ScrollState();
            scene.Mount(() => View(state, background: true).View);
            int told = 0;
            state.Scrolled += _ => told++;
            int layouts = 0;
            scene.Tree.LayoutRunHook = _ => layouts++;
            int iterations = 0;

            void Iteration(int index)
            {
                iterations++;
                scene.Wheel(10, 10, new Vector2(0, 50));
                scene.Scheduler.Run();
                scene.Wheel(10, 10, new Vector2(0, -50));
                scene.Scheduler.Run();
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            int presents = scene.Target.Presents;
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);

            // The helper runs 100 unmeasured iterations before the 1,000, and a window again when a background GC overlapped it.
            Assert.Equal(presents + (2 * runs), scene.Target.Presents);
            Assert.Equal(0, layouts);
            Assert.Equal(2 * iterations, told);
            FillRectCommand last = Fills(scene.Frames.List)[^1];
            Assert.Equal((Red, 190f, 0f), (last.Color, last.X, last.Y));
            scene.Dispose();
        });
    }

    private static LayoutAlgorithm AlgorithmOf(string name) =>
        name switch
        {
            "flex" => LayoutAlgorithm.Flex.Column,
            "block" => LayoutAlgorithm.Block.Instance,
            _ => new LayoutAlgorithm.Grid(default(GridProps)),
        };

    /// <summary>
    /// <c>Pinned</c> takes its sides as <c>Absolute</c> does: in logical pixels, physical, a side not given auto, negative sides
    /// taken; it marks the node absolute and pinned, and the next call sets all four sides again. With both sides of an axis auto,
    /// the pinned child starts at the inner border edge.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scroll view of 200 x 100 whose height scrolls, with a border of 3 and a scrollbar's room 10 wide, holding a column of a
    ///   box 300 high, a badge of 20 x 10 with <c>Pinned(right: -2, bottom: 4)</c>, and a box of 30 x 10 with <c>Pinned()</c>.
    ///
    /// Steps:
    /// - Mount; read the two pinned children's position, mark, inset, and rectangle. Call <c>Pinned(left: 1)</c> on the badge and
    ///   read its inset.
    ///
    /// Expected:
    /// - Both are absolute and pinned. The badge's inset is auto, auto, -2, 4 and its rectangle (200 - 3 + 2 - 20, 100 - 3 - 4 -
    ///   10, 20, 10) = (179, 83, 20, 10): against the inner border edge, which holds the scrollbar's room. The other's inset is
    ///   auto on every side and its rectangle (3, 3, 30, 10). After the second call the badge's inset is 1, auto, auto, auto.
    /// </remarks>
    [Fact]
    public void Pinned_GivenSides_PlaceTheNodeAgainstTheInnerBorderEdge()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element badge = default;
            Element corner = default;
            scene.Mount(() =>
            {
                Element view = ScrollView(Column(Box().Height(300)), new ScrollState()).Width(200).Height(100);
                UiTree tree = UiWindow.Current!.Tree;
                tree.SetStyle(view.Node, tree.Nodes.GetRef(view.Node).Layout.Style with { ScrollbarWidth = 10, Border = EdgeInsets.All(3) });
                badge = Box().Width(20).Height(10).Pinned(right: -2, bottom: 4);
                corner = Box().Width(30).Height(10).Pinned();
                tree.AppendChild(view.Node, badge.Node);
                tree.AppendChild(view.Node, corner.Node);
                return view;
            });
            LayoutStyle badgeStyle = scene.Tree.Nodes.GetRef(badge.Node).Layout.Style;
            LayoutStyle cornerStyle = scene.Tree.Nodes.GetRef(corner.Node).Layout.Style;

            Assert.Equal(
                (Position.Absolute, true, Position.Absolute, true),
                (badgeStyle.Position, badgeStyle.Pinned, cornerStyle.Position, cornerStyle.Pinned)
            );
            Assert.Equal(
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Px(-2),
                    LengthPercentageAuto.Px(4)
                ),
                badgeStyle.Inset
            );
            Assert.Equal(
                new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                cornerStyle.Inset
            );
            Assert.Equal(new Rect(179, 83, 20, 10), scene.Tree.Nodes.GetRef(badge.Node).Layout.Rect);
            Assert.Equal(new Rect(3, 3, 30, 10), scene.Tree.Nodes.GetRef(corner.Node).Layout.Rect);

            _ = badge.Pinned(left: 1);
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
    }

    /// <summary>
    /// A side of <c>Pinned</c> that is not a finite number throws, naming the side, and leaves the node unpinned in its parent's
    /// layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scene with a box in its parent's layout, with no inset.
    ///
    /// Steps:
    /// - Call <c>Pinned(left: NaN)</c>, <c>Pinned(top: ∞)</c>, <c>Pinned(right: -∞)</c>, and <c>Pinned(bottom: NaN)</c>, each with
    ///   the other sides at 0; read the position, the mark, and the inset.
    ///
    /// Expected:
    /// - Each throws <see cref="ArgumentOutOfRangeException"/> naming <c>left</c>, <c>top</c>, <c>right</c>, and <c>bottom</c>; the
    ///   box is still relative and not pinned, and its inset is auto on every side.
    /// </remarks>
    [Fact]
    public void Pinned_SideNotFinite_ThrowsAndKeepsTheNodeInTheLayout()
    {
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Element box = default;
            scene.Mount(() => box = Box());

            string?[] names =
            [
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Pinned(float.NaN, 0, 0, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Pinned(0, float.PositiveInfinity, 0, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Pinned(0, 0, float.NegativeInfinity, 0)).ParamName,
                Assert.Throws<ArgumentOutOfRangeException>(() => box.Pinned(0, 0, 0, float.NaN)).ParamName,
            ];
            LayoutStyle style = scene.Tree.Nodes.GetRef(box.Node).Layout.Style;

            Assert.Equal(["left", "top", "right", "bottom"], names);
            Assert.Equal((Position.Relative, false, default(EdgeInsets<LengthPercentageAuto>)), (style.Position, style.Pinned, style.Inset));
            scene.Dispose();
        });
    }

    // A scroll view of 200 x 100 whose height scrolls, with a scrollbar's room 10 wide, holding a column of four boxes 50 high and a
    // child 10 x 400 pinned at the top right.
    private static (Element View, Element Pinned) View(ScrollState state, bool background = false, List<int>? clicked = null)
    {
        Element[] boxes = new Element[4];
        for (int i = 0; i < boxes.Length; i++)
        {
            int index = i;
            boxes[i] = Box().Height(50);
            if (background)
            {
                _ = boxes[i].Background(new Paint(Gray));
            }

            if (clicked is not null)
            {
                _ = boxes[i].OnClick(() => clicked.Add(index));
            }
        }

        Element view = ScrollView(Column(boxes), state).Width(200).Height(100);
        UiTree tree = UiWindow.Current!.Tree;
        tree.SetStyle(view.Node, tree.Nodes.GetRef(view.Node).Layout.Style with { ScrollbarWidth = 10 });
        Element pinned = Box().Width(10).Height(400).Pinned(top: 0, right: 0);
        if (background)
        {
            _ = pinned.Background(new Paint(Red));
        }

        tree.AppendChild(view.Node, pinned.Node);
        return (view, pinned);
    }

    private static List<FillRectCommand> Fills(DisplayList list)
    {
        var fills = new List<FillRectCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    fills.Add(reader.ReadFillRect());
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                case CommandTag.Shape:
                    _ = reader.ReadShape();
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return fills;
    }

    // A window of 200 x 100, in logical pixels at scale 1, with no text: its tree, frames, and input.
    private sealed class Scene : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private ScopeHandle _scope;

        public UiTree Tree { get; } = new();

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; private set; } = null!;

        public WindowInput Input { get; private set; } = null!;

        public void Mount(Func<Element> root)
        {
            NodeHandle rootNode = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, rootNode, Target, _atlas, Scheduler, Gray);
            Input = new WindowInput(Tree, Frames, new NoPlatform());
            UiWindow.Current = Tree.MainWindow;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(rootNode, root().Node));
            }
            finally
            {
                UiWindow.Current = null;
            }

            Frames.Resize(new Size(200, 100), 1);
        }

        public void Click(int x, int y)
        {
            Send(PointerInputKind.Down, x, y, PointerButton.Left, PointerButtons.Left, default);
            Send(PointerInputKind.Up, x, y, PointerButton.Left, PointerButtons.None, default);
        }

        public void Wheel(int x, int y, Vector2 delta) => Send(PointerInputKind.Wheel, x, y, PointerButton.None, PointerButtons.None, delta);

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }

        private void Send(PointerInputKind kind, int x, int y, PointerButton button, PointerButtons buttons, Vector2 delta) =>
            Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    button,
                    buttons,
                    KeyModifiers.None,
                    kind == PointerInputKind.Wheel ? 0 : 1,
                    TimeSpan.Zero,
                    PointerType.Mouse,
                    delta
                )
            );
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
