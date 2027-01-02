using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The frames of a window (row V1b, design §5.0, "The draw stage and the frame drive"): which frames draw and present, what asks for
// the next one, and the border widths the layout commits for the draw stage.
[Collection(UiThreadGroup.Name)]
public sealed class WindowFramesTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);
    private static readonly Color Red = Color.FromRgb(0xCC3333);

    /// <summary>
    /// A frame draws and presents only when it has a layout request or a paint update: a frame after nothing changed presents
    /// nothing, and a change of color presents once without a layout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree of a root (200 x 100) with one box child (50 x 20, gray background); a counting target and scheduler.
    ///
    /// Steps:
    /// - Resize to 200 x 100 (a frame runs at once). Run 3 frames. Set the child's background red; run the frame the tree asked
    ///   for; run another.
    ///
    /// Expected:
    /// - The resize presents once. The 3 frames present nothing and the tree asks for no frame. The color asks for one frame,
    ///   which presents once and lays nothing out; the frame after it presents nothing.
    /// </remarks>
    [Fact]
    public void Frame_WithNothingChanged_PresentsNothing() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            tree.SetBackground(box, new Paint(Gray));
            frames.Resize(new Size(200, 100), 1);
            Assert.Equal(1, target.Presents);
            scheduler.Requests = 0;

            for (int i = 0; i < 3; i++)
            {
                frames.RunFrame();
            }

            Assert.Equal(1, target.Presents);
            Assert.Equal(0, scheduler.Requests);

            int layouts = 0;
            tree.LayoutRunHook = _ => layouts++;
            tree.SetBackground(box, new Paint(Red));
            Assert.Equal(1, scheduler.Requests);
            scheduler.Run();
            Assert.Equal(2, target.Presents);
            Assert.Equal(0, layouts);
            frames.RunFrame();
            Assert.Equal(2, target.Presents);
        });

    /// <summary>
    /// A frame the target drops (a GPU buffer could not hold it) is not presented, and the scheduler is not told of a present, so
    /// a swap chain clock does not wait on one (design §5.0.2, "インスタンスのバッファの上限").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tree of the test above; a counting target that drops each draw, and a counting scheduler.
    ///
    /// Steps:
    /// - Resize to 200 x 100, which runs a frame. Set the child's background red and run the frame. Let the target draw again;
    ///   set the background gray and run the frame.
    ///
    /// Expected:
    /// - The two dropped frames draw and present nothing: 2 draws, no present, no present told to the scheduler, a present count
    ///   of 0. The frame after them presents once and tells the scheduler once.
    /// </remarks>
    [Fact]
    public void Frame_TheTargetDrops_IsNotPresented() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            var target = new CountingTarget { Drops = true };
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            tree.SetBackground(box, new Paint(Gray));

            frames.Resize(new Size(200, 100), 1);
            tree.SetBackground(box, new Paint(Red));
            scheduler.Run();

            Assert.Equal(2, target.Draws);
            Assert.Equal(0, target.Presents);
            Assert.Equal(0, scheduler.Presented);
            Assert.Equal(0, frames.PresentCount);

            target.Drops = false;
            tree.SetBackground(box, new Paint(Gray));
            scheduler.Run();

            Assert.Equal(1, target.Presents);
            Assert.Equal(1, scheduler.Presented);
            Assert.Equal(1, frames.PresentCount);
        });

    /// <summary>
    /// A window whose target drew something light in place of what it could not draw yet asks for frames, which draw nothing, and draws again
    /// once the target can draw it (design §5.0, "The first path").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tree of the test above; a target that says it drew stand-ins and cannot replace them, and a counting scheduler.
    ///
    /// Steps:
    /// - Resize to 200 x 100, which runs a frame; run 3 frames. Say that the target can replace them; run a frame, whose draw has none
    ///   left; run another.
    ///
    /// Expected:
    /// - The first 4 frames draw once, and each asks for the next. The frame after the change draws and presents again, and asks for none;
    ///   the last draws nothing.
    /// </remarks>
    [Fact]
    public void Frame_WithStandIns_DrawsAgainOnceTheyCanBeReplaced() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, _) = Boxes();
            var target = new CountingTarget { DrewStandIns = true };
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 100), 1);

            for (int i = 0; i < 3; i++)
            {
                Assert.True(scheduler.Pending);
                scheduler.Run();
            }

            Assert.True(scheduler.Pending);
            Assert.Equal(1, target.Draws);

            target.CanReplaceStandIns = true;
            target.OnDraw = () => target.DrewStandIns = false;
            scheduler.Run();

            Assert.Equal(2, target.Draws);
            Assert.Equal(2, target.Presents);
            Assert.False(scheduler.Pending);

            scheduler.Run();
            Assert.Equal(2, target.Draws);
        });

    /// <summary>
    /// A frame hands the target the tree's images with its lists (design §5.0.4, "Passing them to the renderer").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tree of the test above; a counting target and scheduler.
    ///
    /// Steps:
    /// - Resize to 200 x 100, which runs a frame.
    ///
    /// Expected:
    /// - The target drew with the tree's texture cache.
    /// </remarks>
    [Fact]
    public void Frame_HandsTheTargetTheTreesImages() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, _) = Boxes();
            var target = new CountingTarget();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, new CountingScheduler(), Gray);

            frames.Resize(new Size(200, 100), 1);

            Assert.Same(tree.MainWindow.Images, target.Images);
        });

    /// <summary>
    /// A change made while a frame is drawn asks for the next frame, and that frame draws it: the paint updates are taken before
    /// the display list is built.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As above; the root's draw function sets the child's background red the first time it runs after a flag is set.
    ///
    /// Steps:
    /// - Resize. Set the flag; set the root's background (a frame is asked for); run it.
    ///
    /// Expected:
    /// - That frame presents, and the tree asks for one more frame; it presents too, and the frame after it presents nothing.
    /// </remarks>
    [Fact]
    public void ChangeWhileDrawing_AsksForTheNextFrame() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            bool change = false;
            tree.SetDraw(root, (_, _) =>
            {
                if (change)
                {
                    change = false;
                    tree.SetBackground(box, new Paint(Red));
                }
            });
            frames.Resize(new Size(200, 100), 1);
            scheduler.Requests = 0;

            change = true;
            tree.SetBackground(root, new Paint(Gray));
            scheduler.Run();
            Assert.Equal(2, target.Presents);
            Assert.Equal(2, scheduler.Requests);
            scheduler.Run();
            Assert.Equal(3, target.Presents);
            frames.RunFrame();
            Assert.Equal(3, target.Presents);
        });

    /// <summary>
    /// A frame allocates nothing in steady state: one that changes a color, one that resizes the window, and one with nothing to do.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 100 box children of a column root, each with a background, corner radii, a border paint, and a border of 1 px; warmed up
    ///   with the loops below.
    ///
    /// Steps:
    /// - 200 frames each: one child's background between two colors; the window between two sizes; nothing changed.
    ///
    /// Expected:
    /// - 0 bytes on this thread in each loop (in windows of 20 frames, with the methods compiled and the collections in each).
    /// </remarks>
    [Fact]
    public void SteadyState_Frames_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            var children = new NodeHandle[100];
            for (int i = 0; i < children.Length; i++)
            {
                children[i] = Box(tree, root, Fixed(40, 4) with { Border = EdgeInsets.All(1) });
                tree.SetBackground(children[i], new Paint(Gray));
                tree.SetCornerRadii(children[i], new CornerRadii(2));
                tree.SetBorderPaint(children[i], new Paint(Red));
            }

            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 500), 1);

            // The allocation check hands its unmeasured window negative indices; the shift keeps them in range.
            void Colors(int index)
            {
                int i = index + 1_000;
                tree.SetBackground(children[i % 100], new Paint((i / 100) % 2 == 0 ? Red : Gray));
                scheduler.Run();
            }

            void Sizes(int index) => frames.Resize(new Size((index + 1_000) % 2 == 0 ? 200 : 180, 500), 1);

            void Nothing(int i) => frames.RunFrame();

            foreach (Action<int> loop in new Action<int>[] { Colors, Sizes, Nothing })
            {
                for (int i = 0; i < 200; i++)
                {
                    loop(i);
                }
            }

            PerformanceAssert.DoesNotAllocate(200, Colors);
            PerformanceAssert.DoesNotAllocate(200, Sizes);
            PerformanceAssert.DoesNotAllocate(200, Nothing);
        });

    /// <summary>
    /// A leaf whose measurement keeps throwing does not keep the frames going: the request the layout pass puts back asks for no
    /// frame, and is tried by the next frame something else asks for. A resize asks for no frame beyond the one it runs.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root with a box child and a leaf whose measure function throws while a flag is set; the reports the test takes; a
    ///   counting target and scheduler. Laid out once (Resize) with the flag clear.
    ///
    /// Steps:
    /// - Resize again once the frames ran; check the scheduler's requests after it. Set the flag; invalidate the leaf; run the frame it asked for. Run the
    ///   scheduler again. Then set the box's background and run the frame it asked for.
    ///
    /// Expected:
    /// - The second resize asked for no frame beyond the one it ran. The failing frame was reported once and asked for no further frame (the second run does
    ///   nothing). The background asks for one frame, which presents and tries the leaf again (a second report is counted, not
    ///   reported).
    /// </remarks>
    [Fact]
    public void LeafThatKeepsThrowing_DoesNotKeepTheFramesGoing() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            bool fail = false;
            NodeHandle leaf = tree.CreateNode(new LayoutStyle(), (_, _) =>
                fail ? throw new InvalidOperationException("Thrown from a measure function on purpose.") : MeasureResult.Of(10, 10)
            );
            tree.AppendChild(root, leaf);
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            var reported = new List<Exception>();
            try
            {
                frames.Resize(new Size(200, 100), 1);
                scheduler.Run();
                scheduler.Requests = 0;
                frames.Resize(new Size(180, 100), 1);
                Assert.Equal(0, scheduler.Requests);

                fail = true;
                Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
                Assert.Equal(1, scheduler.Requests);
                scheduler.Run();
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                Assert.Single(reported);
                Assert.Equal(1, scheduler.Requests);
                int presents = target.Presents;
                scheduler.Run();
                Assert.Equal(presents, target.Presents);

                tree.SetBackground(box, new Paint(Red));
                Assert.Equal(2, scheduler.Requests);
                scheduler.Run();
                Assert.Equal(presents + 1, target.Presents);
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                Assert.Single(reported);
                Assert.Equal(1, tree.SuppressedLayoutExceptions);
                Assert.Equal(2, scheduler.Requests);
            }
            finally
            {
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            }
        });

    /// <summary>
    /// A change of color after a change of layout asks for a frame and is drawn: the layout change's paint flags are cleared by the
    /// frame that draws it, so they do not hide the next change (Issue #324).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the first test, laid out and drawn once.
    ///
    /// Steps:
    /// - Change the box's size with SetStyle; run the frame asked for. Set the box's background red; run the frame asked for.
    ///
    /// Expected:
    /// - Each change asks for one frame, which presents. Before the fix the color asked for none: the scheduler held no frame to run.
    /// </remarks>
    [Fact]
    public void ColorAfterLayoutChange_AsksForAFrameAndIsDrawn() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            tree.SetBackground(box, new Paint(Gray));
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 100), 1);
            int presents = target.Presents;

            tree.SetStyle(box, Fixed(60, 30));
            Assert.Equal(1, scheduler.Requests);
            scheduler.Run();
            tree.SetBackground(box, new Paint(Red));
            Assert.Equal(2, scheduler.Requests);
            scheduler.Run();

            Assert.Equal(presents + 2, target.Presents);
        });

    /// <summary>
    /// A new way of drawing text (the window's ClearType or smoothing setting changed) asks for a frame, which draws the tree
    /// again; the same value asks for none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the first test, laid out once.
    ///
    /// Steps:
    /// - Set the frames' text rendering to the value it has; then to one with bilevel glyphs; run the frame asked for.
    ///
    /// Expected:
    /// - The same value asks for no frame; the new one asks for one, which presents.
    /// </remarks>
    [Fact]
    public void NewTextRendering_DrawsTheTreeAgain() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            tree.SetBackground(box, new Paint(Gray));
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 100), 1);
            int presents = target.Presents;

            frames.TextRendering = frames.TextRendering;
            Assert.Equal(0, scheduler.Requests);
            frames.TextRendering = frames.TextRendering with { IsAliased = true };
            Assert.Equal(1, scheduler.Requests);
            scheduler.Run();
            Assert.Equal(presents + 1, target.Presents);
        });

    /// <summary>
    /// Text rendering that is bilevel with ClearType coverage is refused where it is given, the constructor and the setter, so the
    /// frame's DrawLine never throws on it (PR #317's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the first test, laid out once; a value of ClearType coverage with bilevel glyphs.
    ///
    /// Steps:
    /// - Make frames with the value; set the value on frames made with the default.
    ///
    /// Expected:
    /// - Both throw <see cref="ArgumentException"/> for the argument; the setter leaves the text rendering as it was and asks for
    ///   no frame.
    /// </remarks>
    [Fact]
    public void TextRendering_BilevelWithClearType_Throws() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, _) = Boxes();
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            TextRenderingParameters bad = TextRenderingParameters.Default with { Coverage = GlyphCoverage.Rgb, IsAliased = true };

            ArgumentException made = Assert.Throws<ArgumentException>(() => new WindowFrames(tree, root, target, atlas, scheduler, Gray, bad));
            Assert.Equal("textRendering", made.ParamName);
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 100), 1);
            int requests = scheduler.Requests;
            ArgumentException set = Assert.Throws<ArgumentException>(() => frames.TextRendering = bad);
            Assert.Equal("value", set.ParamName);
            Assert.Equal(TextRenderingParameters.Default, frames.TextRendering);
            Assert.Equal(requests, scheduler.Requests);
        });

    /// <summary>
    /// A text leaf's line, as DrawText, has no ClearType coverage when its glyphs are bilevel: the two paths keep one contract
    /// (PR #313's review).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A display list and an atlas.
    ///
    /// Steps:
    /// - Draw an empty line with ClearType coverage and bilevel glyphs; then one with grayscale coverage and bilevel glyphs.
    ///
    /// Expected:
    /// - The first throws <see cref="ArgumentException"/> for the bilevel argument; the second does not.
    /// </remarks>
    [Fact]
    public void DrawLine_BilevelWithClearType_Throws()
    {
        var list = new DisplayList();
        list.Reset(1);
        using var atlas = new GlyphAtlas(new NoGlyphs());

        ArgumentException thrown = Assert.Throws<ArgumentException>(() =>
            list.DrawLine([], [], [], atlas, 0, 0, Gray, GlyphCoverage.Rgb, aliased: true)
        );
        Assert.Equal("aliased", thrown.ParamName);
        list.DrawLine([], [], [], atlas, 0, 0, Gray, GlyphCoverage.Gray, aliased: true);
    }

    /// <summary>
    /// The border widths the layout commits are the ones it placed the content inside, wherever it resolves a percentage against
    /// another basis: the root, a block's child, a flex item, an absolutely positioned child, and a block whose containing block
    /// has no width (the root in a max-content viewport).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Each node has a border of 10 % and a child of 10 x 10 at the start of its content box. The block tree is laid out in a
    ///   window of 300 x 200; the max-content root in a viewport of max-content.
    ///
    /// Steps:
    /// - Lay out; read each node's committed border and its child's position.
    ///
    /// Expected:
    /// - Each child sits at the node's committed left and top border (padding is 0), and the border is not 0.
    /// </remarks>
    [Fact]
    public void CommittedBorder_IsWhereTheLayoutPlacedTheContent() =>
        ui.Invoke(() =>
        {
            var percent = EdgeInsets<LengthPercentage>.All(LengthPercentage.Percent(0.1f));
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle { Border = percent });
            NodeHandle block = Box(tree, root, new LayoutStyle { Width = Length.Px(100), Border = percent });
            NodeHandle row = Box(tree, root, new LayoutStyle { Algorithm = LayoutAlgorithm.Flex.Row, Width = Length.Px(150) });
            NodeHandle item = Box(tree, row, new LayoutStyle { Width = Length.Px(60), Border = percent });
            NodeHandle absolute = Box(
                tree,
                root,
                new LayoutStyle
                {
                    Position = Position.Absolute,
                    Width = Length.Px(80),
                    Border = percent,
                }
            );
            NodeHandle[] nodes = [root, block, item, absolute];
            foreach (NodeHandle node in nodes)
            {
                _ = Leaf(tree, node, 10, 10);
            }

            LayOut(tree, root, 300, 200);

            var free = new UiTree();
            NodeHandle undecided = free.CreateNode(new LayoutStyle { Width = Length.Px(120), Border = percent });
            _ = Leaf(free, undecided, 10, 10);
            Invalidation.NotifyViewport(free, undecided, AvailableSize.MaxContent);
            LayoutEngine.RunLayoutPass(free);

            foreach ((UiTree t, NodeHandle node) in nodes.Select(n => (tree, n)).Append((free, undecided)))
            {
                ref UiNode n = ref t.Nodes.GetRef(node);
                Rect child = t.GetRect(n.FirstChild);
                Assert.True(n.Layout.Border.Left > 0);
                Assert.Equal(n.Layout.Border.Left, child.X);
                Assert.Equal(n.Layout.Border.Top, child.Y);
            }
        });

    /// <summary>
    /// A window that does not show runs no frame: a frame asked for is only remembered, a frame that runs presents nothing and
    /// does not read the clock, and the window asks for one frame when it shows again (design §2.11, "Frames of hidden and
    /// minimized windows").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tree of the first test, laid out and presented once at 200 x 100; a counting target and scheduler; a test clock.
    ///
    /// Steps:
    /// - Tell the frames the window does not show. Set the child's background red and its size to 60 x 30. Advance the clock by
    ///   1 s and run a frame.
    /// - Tell the frames the window shows; tell them so again. Run the frame asked for.
    /// - Tell the frames the window does not show, then that it shows.
    ///
    /// Expected:
    /// - While the window does not show, the scheduler is asked for nothing, nothing is laid out or presented, and the frame's
    ///   time stays the first frame's. Showing asks for one frame, and the second telling for none; the frame lays out and
    ///   presents once, at the clock's time, with the child 60 x 30. The last showing asks for no frame: the one remembered was
    ///   asked for once.
    /// </remarks>
    [Fact]
    public void WindowThatDoesNotShow_RunsNoFrame_AndAsksForOneWhenItShows() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            var time = new TestTime();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray, time: time);
            tree.SetBackground(box, new Paint(Gray));
            frames.Resize(new Size(200, 100), 1);
            TimeSpan first = frames.FrameTime;

            // The frame asked for before the first resize ran it: it runs with nothing to do.
            scheduler.Run();
            scheduler.Requests = 0;
            int layouts = 0;
            tree.LayoutRunHook = _ => layouts++;

            frames.SetVisible(false);
            tree.SetBackground(box, new Paint(Red));
            tree.SetStyle(box, Fixed(60, 30));
            time.Advance(TimeSpan.FromSeconds(1));
            frames.RunFrame();

            Assert.Equal((0, false), (scheduler.Requests, scheduler.Pending));
            Assert.Equal((0, 1), (layouts, target.Presents));
            Assert.Equal(first, frames.FrameTime);

            frames.SetVisible(true);
            frames.SetVisible(true);
            Assert.Equal((1, true), (scheduler.Requests, scheduler.Pending));
            scheduler.Run();

            Assert.True(layouts > 0);
            Assert.Equal(2, target.Presents);
            Assert.Equal(first + TimeSpan.FromSeconds(1), frames.FrameTime);
            Assert.Equal(60, frames.WindowBox(box).Width);

            frames.SetVisible(false);
            frames.SetVisible(true);
            Assert.Equal((1, false), (scheduler.Requests, scheduler.Pending));
        });

    /// <summary>
    /// A window that shows again with no frame asked for while it did not show asks for none (design §2.11, "When it is back").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test above, with the system's clock.
    ///
    /// Steps:
    /// - Tell the frames the window does not show, then that it shows.
    /// - Tell them it does not show, set the child's background red, and tell them it shows.
    ///
    /// Expected:
    /// - The first showing asks the scheduler for no frame. The background asks for none while the window does not show, and the
    ///   second showing asks for one: a frame that is asked for, with none run, is remembered.
    /// </remarks>
    [Fact]
    public void WindowThatShowsAgain_WithNoFrameAskedFor_AsksForNone() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, new CountingTarget(), atlas, scheduler, Gray);
            tree.SetBackground(box, new Paint(Gray));
            frames.Resize(new Size(200, 100), 1);

            // The frame asked for before the first resize ran it: it runs with nothing to do.
            scheduler.Run();
            scheduler.Requests = 0;

            frames.SetVisible(false);
            frames.SetVisible(true);

            Assert.Equal((0, false), (scheduler.Requests, scheduler.Pending));

            frames.SetVisible(false);
            tree.SetBackground(box, new Paint(Red));
            Assert.Equal(0, scheduler.Requests);
            frames.SetVisible(true);
            Assert.Equal((1, true), (scheduler.Requests, scheduler.Pending));
        });

    /// <summary>
    /// A frame the scheduler held when the window stopped showing runs nothing, and is run when the window shows again (design
    /// §2.11, "The calls that drive a frame while it is stopped", <c>RunFrame</c>).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - As in the test above.
    ///
    /// Steps:
    /// - Set the child's background red, which asks for a frame. Tell the frames the window does not show; run the frame the
    ///   scheduler holds. Tell the frames the window shows; run the frame asked for.
    ///
    /// Expected:
    /// - The held frame presents nothing. Showing asks for one more frame, which presents once.
    /// </remarks>
    [Fact]
    public void FrameHeldWhenTheWindowStopsShowing_RunsWhenItShows() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            tree.SetBackground(box, new Paint(Gray));
            frames.Resize(new Size(200, 100), 1);

            // The frame asked for before the first resize ran it: it runs with nothing to do.
            scheduler.Run();
            scheduler.Requests = 0;

            tree.SetBackground(box, new Paint(Red));
            Assert.Equal(1, scheduler.Requests);
            frames.SetVisible(false);
            scheduler.Run();
            Assert.Equal((1, 1), (scheduler.Requests, target.Presents));

            frames.SetVisible(true);
            Assert.Equal(2, scheduler.Requests);
            scheduler.Run();
            Assert.Equal(2, target.Presents);
        });

    /// <summary>
    /// A resize of a window that does not show gives the size to the tree and runs no frame; the frame after the window shows
    /// lays out at that size, and the frames ask for the next ones as usual (design §2.11, <c>Resize</c>; §2.11.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root with one child that grows to the root's width; laid out and presented once at 200 x 100.
    ///
    /// Steps:
    /// - Tell the frames the window does not show. Resize to 300 x 150 at scale 2.
    /// - Tell the frames the window shows; run the frame asked for. Set the child's background red.
    ///
    /// Expected:
    /// - The resize asks the scheduler for nothing, lays nothing out, and presents nothing; the frames hold the new scale.
    ///   Showing asks for one frame, which presents once with the child 300 wide. The background asks for one more frame: the
    ///   resize left no mark that holds the requests back.
    /// </remarks>
    [Fact]
    public void ResizeOfAWindowThatDoesNotShow_IsLaidOutWhenItShows() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(new LayoutStyle());
            NodeHandle box = Box(tree, root, new LayoutStyle());
            var target = new CountingTarget();
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            tree.SetBackground(box, new Paint(Gray));
            frames.Resize(new Size(200, 100), 1);
            Assert.Equal(200, frames.WindowBox(box).Width);

            // The frame asked for before the first resize ran it: it runs with nothing to do.
            scheduler.Run();
            scheduler.Requests = 0;
            int layouts = 0;
            tree.LayoutRunHook = _ => layouts++;

            frames.SetVisible(false);
            frames.Resize(new Size(300, 150), 2);

            Assert.Equal((0, false), (scheduler.Requests, scheduler.Pending));
            Assert.Equal((0, 1), (layouts, target.Presents));
            Assert.Equal(2, frames.Scale);

            frames.SetVisible(true);
            Assert.Equal(1, scheduler.Requests);
            scheduler.Run();
            Assert.Equal(2, target.Presents);
            Assert.Equal(300, frames.WindowBox(box).Width);

            tree.SetBackground(box, new Paint(Red));
            Assert.Equal(2, scheduler.Requests);
        });

    /// <summary>
    /// A frame whose target's GPU has not finished the frame presented before asks the scheduler for its present on the target's
    /// event, in place of presenting; the present it gives presents once and counts the frame (design §2.11, "待つ順", row R2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree of a root with one box child; a counting target whose GPU is busy, and a counting scheduler.
    ///
    /// Steps:
    /// - Resize to 200 x 100 (a frame runs at once). Run the present the scheduler was given; run it again.
    ///
    /// Expected:
    /// - The frame drew once and presented nothing; the scheduler was asked for a present on the target's event.
    /// - The present presents once, and the scheduler is told once; nothing more is asked for.
    /// </remarks>
    [Fact]
    public void Frame_WithTheGpuBusy_AsksTheSchedulerForItsPresent() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, _) = Boxes();
            var target = new CountingTarget { Busy = true };
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 100), 1);
            Assert.Equal((1, 0, 0), (target.Draws, target.Presents, frames.PresentCount));
            Assert.Equal((nint)1, scheduler.PresentEvent);
            Assert.NotNull(scheduler.PendingPresent);

            scheduler.RunPresent();
            Assert.Equal((1, 1, 1), (target.Presents, scheduler.Presented, frames.PresentCount));
            scheduler.RunPresent();
            Assert.Equal(1, target.Presents);
        });

    /// <summary>
    /// Only a present that showed the frame counts: one occluded by other windows, or one that lost the device, is not told to the
    /// scheduler, whose clock then goes to its timer (design §2.11, "Present が返す状態").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree of a root with one box child (gray); a counting target and scheduler.
    ///
    /// Steps:
    /// - Let the target's presents return Occluded, and resize to 200 x 100. Then let them return Lost, and change the box's color
    ///   and run the frame. Then let them return Shown, and change the color again and run the frame.
    ///
    /// Expected:
    /// - The occluded and the lost presents ran, and neither was told nor counted; the shown one was told and counted once.
    /// </remarks>
    [Fact]
    public void Present_ThatDidNotShow_IsNotCounted() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, NodeHandle box) = Boxes();
            var target = new CountingTarget { Result = PresentResult.Occluded };
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 100), 1);
            Assert.Equal((1, 0, 0), (target.Presents, scheduler.Presented, frames.PresentCount));

            target.Result = PresentResult.Lost;
            tree.SetBackground(box, new Paint(Red));
            scheduler.Run();
            Assert.Equal((2, 0, 0), (target.Presents, scheduler.Presented, frames.PresentCount));

            target.Result = PresentResult.Shown;
            tree.SetBackground(box, new Paint(Gray));
            scheduler.Run();
            Assert.Equal((3, 1, 1), (target.Presents, scheduler.Presented, frames.PresentCount));
        });

    /// <summary>
    /// A frame the synchronous resize path gave up is not presented later, and the frame it asks for draws the window again,
    /// though nothing changed (design §2.11, "同期のリサイズ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree of a root with one box child; a counting target whose GPU is busy, and a counting scheduler.
    ///
    /// Steps:
    /// - Resize to 200 x 100, whose present waits. Tell the frames the present was given up; run the present the scheduler holds.
    /// - Let the GPU be done, and run the frame asked for.
    ///
    /// Expected:
    /// - The given-up frame's present presents nothing, and a frame is pending.
    /// - That frame draws and presents once.
    /// </remarks>
    [Fact]
    public void PresentDropped_IsNotPresented_AndTheNextFrameDrawsAgain() =>
        ui.Invoke(() =>
        {
            (UiTree tree, NodeHandle root, _) = Boxes();
            var target = new CountingTarget { Busy = true };
            var scheduler = new CountingScheduler();
            using var atlas = new GlyphAtlas(new NoGlyphs());
            var frames = new WindowFrames(tree, root, target, atlas, scheduler, Gray);
            frames.Resize(new Size(200, 100), 1);
            frames.PresentDropped();
            scheduler.RunPresent();
            Assert.Equal(0, target.Presents);
            Assert.True(scheduler.Pending);

            target.Busy = false;
            scheduler.Run();
            Assert.Equal((2, 1), (target.Draws, target.Presents));
        });

    private static (UiTree Tree, NodeHandle Root, NodeHandle Box) Boxes()
    {
        var tree = new UiTree();
        NodeHandle root = tree.CreateNode(new LayoutStyle());
        NodeHandle box = Box(tree, root, Fixed(50, 20));
        return (tree, root, box);
    }
}
