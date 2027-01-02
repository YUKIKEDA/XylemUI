using System.Numerics;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The size a layout gives a node, read as a signal, and the layout run again in the same frame when an effect changes the tree from a
// value the layout wrote (row B5, design §3.4.1, "layout が出す値を Signal に書く時", §2.10; Q19 and Q20 of Issue #1258).
[Collection(UiThreadGroup.Name)]
public sealed class LayoutSizeTests(UiThreadFixture ui)
{
    /// <summary>
    /// The size is the node's border box, written after the layout; a layout that gives the same size writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 whose root holds a box 100 wide with a padding of 5 and a border of 2, holding a box 20 high; the box has a
    ///   layout size state, and an effect counts its reads of the size.
    ///
    /// Steps:
    /// - Mount; read the size. Make the inner box 30 high; run the frame. Then change the outer box's background; run the frame.
    ///
    /// Expected:
    /// - After the mount the size is the border box, 100 by 34 (the width includes the padding and the border; the height is 20 + 2 × 5
    ///   + 2 × 2), and the effect ran twice (at its creation, before any layout, and once after the layout). After the inner box grew,
    ///   it is 100 by 44 and the effect ran once more. The background, which lays nothing out, does not run it again.
    /// </remarks>
    [Fact]
    public void Size_IsTheBorderBox_WrittenAfterTheLayout_AndNotWrittenWhenEqual() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new LayoutSizeState();
            int reads = 0;
            _ = Effect.Create(() =>
            {
                _ = state.Size.Get();
                reads++;
            });
            Element inner = default;
            Element outer = default;
            scene.Mount(() =>
            {
                inner = Box().Height(20);
                outer = Box(inner).Width(100).Padding(5).Border(2, new Paint(Color.FromRgb(0x000000))).LayoutSize(state);
                return Column(outer);
            });

            Assert.Equal(new Size(100, 34), state.Size.Get());
            Assert.Equal(2, reads);

            _ = inner.Height(30);
            scene.Scheduler.Run();
            Assert.Equal(new Size(100, 44), state.Size.Get());
            Assert.Equal(3, reads);

            _ = outer.Background(new Paint(Color.FromRgb(0x808080)));
            scene.Scheduler.Run();
            Assert.Equal(3, reads);
        });

    /// <summary>
    /// A layout made outside a frame, by a part that needs its places at once, gives everything a frame's own layout gives with the next
    /// frame, which also draws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 with a box 100 x 50 that scrolls, holding a box 20 high, and a layout size state and a watcher on the inner
    ///   box; and a row 150 wide of 3 boxes of 50 and a button of 30, which hides what does not fit.
    ///
    /// Steps:
    /// - Mount. Make the inner box 80 high, the row 100 wide, and add a second box that scrolls, 60 x 20; lay the tree out, outside a
    ///   frame. Read the values. Run the frame. Run a frame more.
    ///
    /// Expected:
    /// - The layout alone writes nothing. The frame writes the height 80, the range 30, the new box's viewport 60 x 20, and 2 hidden
    ///   boxes, tells the watcher, and presents once; the frame after it presents nothing.
    /// </remarks>
    [Fact]
    public void LayoutOutsideAFrame_TheNextFrameWritesItsValuesAndDraws() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var size = new LayoutSizeState();
            var range = new ScrollState();
            var added = new ScrollState();
            var overflow = new OverflowState();
            var watcher = new CountingWatcher();
            Element inner = default;
            Element row = default;
            scene.Mount(() =>
            {
                inner = Box().Height(20).LayoutSize(size);
                row = Row([.. Enumerable.Range(0, 3).Select(static _ => Box().Width(50).Height(20)), Box().Width(30).Height(20).OverflowButton()])
                    .Width(150)
                    .OverflowItems(overflow);
                return Column(Box(inner).Width(100).Height(50).Overflow(Overflow.Scroll, Overflow.Scroll).ScrollState(range), row)
                    .AlignItems(AlignItems.FlexStart);
            });
            scene.Tree.SetNodeWatcher(inner.Node, watcher);
            int presents = scene.Target.Presents;

            _ = inner.Height(80);
            _ = row.Width(100);
            UiTree.Current = scene.Tree;
            try
            {
                Element box = Box().Width(60).Height(20).Overflow(Overflow.Scroll, Overflow.Scroll).ScrollState(added);
                scene.Tree.AppendChild(scene.Root.Node, box.Node);
            }
            finally
            {
                UiTree.Current = null;
            }

            LayoutEngine.RunLayoutPass(scene.Tree);
            Assert.Equal((20, 0, default(Size), 0, 0), Values());

            scene.Scheduler.Run();
            Assert.Equal((80, 30, new Size(60, 20), 2, 1), Values());
            Assert.Equal(presents + 1, scene.Target.Presents);

            scene.Frames.RunFrame();
            Assert.Equal(presents + 1, scene.Target.Presents);

            (float, float, Size, int, int) Values() =>
                (size.Size.Get().Height, range.MaxOffset.Get().Y, added.Viewport.Get(), overflow.HiddenCount.Get(), watcher.Layouts);
        });

    /// <summary>
    /// A state made before its node keeps 0 by 0 until the node is laid out; attached to a node already laid out, it takes the node's size
    /// at once; attached to another node, it follows that one and leaves the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 whose root is a column of box A (50 x 10) and box B (80 x 20), both laid out; a state attached to neither.
    ///
    /// Steps:
    /// - Read the state. Attach it to A. Attach it to B. Make A 60 x 10 and run the frame. Make B 90 x 20 and run the frame.
    ///
    /// Expected:
    /// - 0 by 0 before; 50 x 10 at once on A, with no frame run; 80 x 20 at once on B; A's change leaves it at 80 x 20; B's change makes
    ///   it 90 x 20.
    /// </remarks>
    [Fact]
    public void State_IsWrittenAtOnceOnALaidOutNode_AndMovesToAnotherNode() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element a = default;
            Element b = default;
            scene.Mount(() =>
            {
                a = Box().Width(50).Height(10);
                b = Box().Width(80).Height(20);
                return Column(a, b).AlignItems(AlignItems.FlexStart);
            });
            var state = new LayoutSizeState();
            Assert.Equal(default, state.Size.Get());

            _ = a.LayoutSize(state);
            Assert.Equal(new Size(50, 10), state.Size.Get());
            _ = b.LayoutSize(state);
            Assert.Equal(new Size(80, 20), state.Size.Get());

            _ = a.Width(60);
            scene.Scheduler.Run();
            Assert.Equal(new Size(80, 20), state.Size.Get());

            _ = b.Width(90);
            scene.Scheduler.Run();
            Assert.Equal(new Size(90, 20), state.Size.Get());
        });

    /// <summary>
    /// A second state attached to a node replaces the first, which the node no longer writes; a state whose node is removed is no longer
    /// written, and can be attached again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 whose root is a column of box A (50 x 10), laid out, with state 1 attached; box B (70 x 10) not in the tree.
    ///
    /// Steps:
    /// - Attach state 2 to A. Make A 60 x 10; run the frame. Remove A from the tree; run the frame. Attach state 2 to B and append B;
    ///   run the frame.
    ///
    /// Expected:
    /// - State 1 stays 50 x 10; state 2 reads 60 x 10 after the change. After A is removed, state 2 stays 60 x 10; on B, laid out, it
    ///   reads 70 x 10.
    /// </remarks>
    [Fact]
    public void State_ReplacedOrWhoseNodeIsRemoved_IsNoLongerWritten() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            Element a = default;
            Element column = default;
            var first = new LayoutSizeState();
            scene.Mount(() =>
            {
                a = Box().Width(50).Height(10).LayoutSize(first);
                column = Column(a).AlignItems(AlignItems.FlexStart);
                return column;
            });
            Assert.Equal(new Size(50, 10), first.Size.Get());

            var second = new LayoutSizeState();
            _ = a.LayoutSize(second);
            _ = a.Width(60);
            scene.Scheduler.Run();
            Assert.Equal(new Size(50, 10), first.Size.Get());
            Assert.Equal(new Size(60, 10), second.Size.Get());

            scene.Tree.Remove(a.Node);
            scene.Scheduler.Run();
            Assert.Equal(new Size(60, 10), second.Size.Get());

            UiTree.Current = scene.Tree;
            Element b = default;
            try
            {
                _ = Scope.Create(() => b = Box().Width(70).Height(10).LayoutSize(second));
            }
            finally
            {
                UiTree.Current = null;
            }

            scene.Tree.AppendChild(column.Node, b.Node);
            scene.Scheduler.Run();
            Assert.Equal(new Size(70, 10), second.Size.Get());
        });

    /// <summary>
    /// A node in a hidden subtree is not laid out and writes nothing: its state keeps the size of its last layout, and takes the new one
    /// when the node shows again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 whose root is a column holding a box 50 x 10 with a state, laid out.
    ///
    /// Steps:
    /// - Take the box out of the layout (<see cref="LayoutStyle.Hidden"/>); run the frame. Make it 60 wide; put it back; run the frame.
    ///
    /// Expected:
    /// - Hidden, its rectangle is empty and the state still reads 50 x 10; shown again, 60 x 10.
    /// </remarks>
    [Fact]
    public void HiddenNode_KeepsTheLastSize() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new LayoutSizeState();
            Element box = default;
            scene.Mount(() =>
            {
                box = Box().Width(50).Height(10).LayoutSize(state);
                return Column(box).AlignItems(AlignItems.FlexStart);
            });

            SetHidden(box, true);
            scene.Scheduler.Run();
            Assert.Equal(default, scene.Tree.GetRect(box.Node));
            Assert.Equal(new Size(50, 10), state.Size.Get());

            _ = box.Width(60);
            SetHidden(box, false);
            scene.Scheduler.Run();
            Assert.Equal(new Size(60, 10), state.Size.Get());
        });

    /// <summary>
    /// A node taken out of the layout with its ancestor keeps its last size too: the design's case of a part in a hidden tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 whose root is a column holding a column (the tab) that holds a box 50 x 10 with a layout size state.
    ///
    /// Steps:
    /// - Take the tab out of the layout (<see cref="LayoutStyle.Hidden"/>); run the frame. Make the box 60 wide; run the frame. Put the
    ///   tab back; run the frame.
    ///
    /// Expected:
    /// - While the tab is hidden, the box's rectangle is empty and the state reads 50 x 10, also after the box's width changed; shown
    ///   again, 60 x 10.
    /// </remarks>
    [Fact]
    public void NodeUnderAHiddenAncestor_KeepsTheLastSize() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new LayoutSizeState();
            Element box = default;
            Element tab = default;
            scene.Mount(() =>
            {
                box = Box().Width(50).Height(10).LayoutSize(state);
                tab = Column(box).AlignItems(AlignItems.FlexStart);
                return Column(tab).AlignItems(AlignItems.FlexStart);
            });

            SetHidden(tab, true);
            scene.Scheduler.Run();
            Assert.Equal(default, scene.Tree.GetRect(box.Node));
            Assert.Equal(new Size(50, 10), state.Size.Get());

            _ = box.Width(60);
            scene.Scheduler.Run();
            Assert.Equal(new Size(50, 10), state.Size.Get());

            SetHidden(tab, false);
            scene.Scheduler.Run();
            Assert.Equal(new Size(60, 10), state.Size.Get());
        });

    /// <summary>
    /// A state on a popup's root is written after the popup's layout, and an effect that changes the popup's tree from it is laid out
    /// in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 whose root holds an anchor with a closed popup: a column with a layout size state, holding a box 80 x 20
    ///   and, while the column is at least 100 wide, a second box 120 x 20; else nothing. The second box is shown from a computed
    ///   value of the size.
    ///
    /// Steps:
    /// - Open the popup; run the frame. Make the first box 120 wide; run the frame.
    ///
    /// Expected:
    /// - After the open, the state reads 80 x 20 and the second box is not made. After the change, the frame ran 2 layout passes; the
    ///   second box is made and laid out 120 x 20 in it, and the state reads 120 x 40.
    /// </remarks>
    [Fact]
    public void StateOnAPopupsRoot_IsWritten_AndItsEffectIsLaidOutInTheSameFrame() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new LayoutSizeState();
            Signal<bool> open = Signal.Create(false);
            Element first = default;
            Element second = default;
            scene.Mount(() =>
                Box()
                    .Width(10)
                    .Height(10)
                    .Popup(open, () =>
                    {
                        Computed<bool> wide = Computed.Create(() => state.Size.Get().Width >= 100);
                        first = Box().Width(80).Height(20);
                        return Column(first, Show(wide, () => second = Box().Width(120).Height(20)))
                            .AlignItems(AlignItems.FlexStart)
                            .LayoutSize(state);
                    })
            );

            open.Set(true);
            scene.Scheduler.Run();
            Assert.Equal(new Size(80, 20), state.Size.Get());
            Assert.Equal(default, second);

            _ = first.Width(120);
            scene.Scheduler.Run();
            Assert.Equal(2, scene.Frames.LayoutPasses);
            Assert.NotEqual(default, second);
            Rect box = scene.Tree.GetRect(second.Node);
            Assert.Equal((120f, 20f), (box.Width, box.Height));
            Assert.Equal(new Size(120, 40), state.Size.Get());
        });

    /// <summary>
    /// An effect that reads the size and changes the tree when it crosses a threshold has its change laid out and drawn in the same
    /// frame: the frame runs a second layout pass, which lays out the new subtree, and the frame after it lays out and draws nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 800 x 300 whose root is a row with a state, holding a <c>Show</c> of a wide pane (a red box 260 x 20) while the row is
    ///   at least 641 wide, and of a narrow strip (a green box 48 x 20) otherwise, before a box that grows and draws nothing.
    ///
    /// Steps:
    /// - Mount. Resize the window to 600 x 300 (a frame of its own). Run the frame asked for after it.
    ///
    /// Expected:
    /// - After the mount the pane is laid out 260 wide. The resize's frame ran 2 layout passes and presented once; in it the strip was
    ///   made and laid out 48 wide, the pane removed, and the content laid out 552 wide; the display list it presented fills the strip
    ///   alone (0, 0, 48 x 20, green), not the pane. The frame after it ran no layout pass and presented nothing.
    /// </remarks>
    [Fact]
    public void EffectThatChangesTheTreeFromTheSize_IsLaidOutInTheSameFrame() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(800, 300);
            var state = new LayoutSizeState();
            Element content = default;
            Element strip = default;
            Element pane = default;
            scene.Mount(() =>
            {
                Computed<bool> wide = Computed.Create(() => state.Size.Get().Width is 0 or >= 641);
                content = Grow(Box());
                return Row(
                        Show(
                            wide,
                            () => pane = Box().Width(260).Height(20).Background(new Paint(Color.FromRgb(0xFF0000))),
                            () => strip = Box().Width(48).Height(20).Background(new Paint(Color.FromRgb(0x00FF00)))
                        ),
                        content
                    )
                    .LayoutSize(state);
            });
            Assert.NotEqual(default, pane);
            Assert.Equal(default, strip);
            Assert.Equal(260, scene.Tree.GetRect(pane.Node).Width);
            int presents = scene.Target.Presents;

            scene.Frames.Resize(new Size(600, 300), 1);

            Assert.Equal(2, scene.Frames.LayoutPasses);
            Assert.Equal(presents + 1, scene.Target.Presents);
            Assert.NotEqual(default, strip);
            Assert.True(scene.Tree.Nodes.IsAlive(strip.Node) && scene.Tree.Nodes.GetRef(strip.Node).IsAttached);
            Assert.Equal(48, scene.Tree.GetRect(strip.Node).Width);
            Assert.False(scene.Tree.Nodes.IsAlive(pane.Node) && scene.Tree.Nodes.GetRef(pane.Node).IsAttached);
            Assert.Equal(552, scene.Tree.GetRect(content.Node).Width);
            Assert.Equal([new FillRectCommand(0, 0, 48, 20, Color.FromRgb(0x00FF00))], Fills(scene.Frames.List));

            scene.Scheduler.Run();
            Assert.Equal(0, scene.Frames.LayoutPasses);
            Assert.Equal(presents + 1, scene.Target.Presents);
        });

    /// <summary>
    /// A row that hides the children that do not fit writes its count after the last pass of the frame: when an effect's change makes
    /// its children stop fitting in the second pass, the count of that pass is the one the frame ends with.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 500 x 300 whose root is a row with a size state, holding a <c>Show</c> of a pane 150 wide that does not shrink while the row is less than
    ///   450 wide (and not 0), and a row that grows and hides from the end: 5 items of 50 x 20 and a button of 30 x 20.
    ///
    /// Steps:
    /// - Mount. Resize the window to 300 x 300 (a frame of its own).
    ///
    /// Expected:
    /// - After the mount no pane is made, every item shows, and the count is 0. The resize's frame ran 2 layout passes: in the first
    ///   the row was 300 wide and every item fit; in the second the pane took 150, the row is 150 wide, the first 2 items show beside
    ///   the button, the last 3 are hidden, and the count is 3.
    /// </remarks>
    [Fact]
    public void OverflowCount_IsTheLastPasses_WhenItsChildrenStopFittingInTheSecondPass() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(500, 300);
            var size = new LayoutSizeState();
            var overflow = new OverflowState();
            var items = new Element[5];
            Element bar = default;
            Element pane = default;
            scene.Mount(() =>
            {
                Computed<bool> narrow = Computed.Create(() => size.Size.Get().Width is > 0 and < 450);
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = Box().Width(50).Height(20);
                }

                bar = Grow(Row([.. items, Box().Width(30).Height(20).OverflowButton()]).OverflowItems(overflow));
                return Row(Show(narrow, () => pane = Rigid(Box().Width(150).Height(20))), bar).LayoutSize(size);
            });
            Assert.Equal(default, pane);
            Assert.Equal(0, overflow.HiddenCountValue);

            scene.Frames.Resize(new Size(300, 300), 1);

            Assert.Equal(2, scene.Frames.LayoutPasses);
            Assert.Equal(150, scene.Tree.GetRect(bar.Node).Width);
            Assert.All(items[..2], i => Assert.False(scene.Tree.Nodes.GetRef(i.Node).HidesSubtree));
            Assert.All(items[2..], i => Assert.True(scene.Tree.Nodes.GetRef(i.Node).HidesSubtree));
            Assert.Equal(3, overflow.HiddenCountValue);
        });

    /// <summary>
    /// An effect that changes the tree after every layout stops at 10 layout passes a frame; what is left is laid out by the next frame,
    /// which it asks for, and the passes end when the effect stops.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 400 x 300 whose root is a column holding a box with a state, 100 or 101 wide by a signal; an effect reads the size
    ///   and, while it runs, writes the other width, so that each layout makes a new layout request.
    ///
    /// Steps:
    /// - Mount, with the effect's writes off. Turn them on and make the box 101 wide; run the frame. Run the frame asked for. Stop the
    ///   effect's writes; run the frame asked for.
    ///
    /// Expected:
    /// - The frame ran 10 layout passes, the effect wrote 10 times in it, the tree still has a layout request, and a next frame is asked
    ///   for. That frame runs 10 passes too. After the writes stop, the next frame runs 1 pass and no frame is asked for after it.
    /// </remarks>
    [Fact]
    public void EffectThatChangesTheTreeEveryTime_StopsAtTenPasses_AndTheRestGoesToTheNextFrame() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new LayoutSizeState();
            Signal<float> width = Signal.Create(100f);
            bool on = false;
            int writes = 0;
            scene.Mount(() =>
            {
                Element box = Box().Height(10).LayoutSize(state);
                _ = Effect.Create(() => _ = box.Width(width.Get()));
                return Column(box).AlignItems(AlignItems.FlexStart);
            });
            _ = Effect.Create(() =>
            {
                float now = state.Size.Get().Width;
                if (on)
                {
                    writes++;
                    width.Set(now == 100 ? 101 : 100);
                }
            });
            on = true;
            width.Set(101);
            scene.Scheduler.Run();

            Assert.Equal(10, scene.Frames.LayoutPasses);
            Assert.Equal(10, writes);
            Assert.NotEmpty(scene.Tree.MainWindow.LayoutRoots);
            Assert.True(scene.Scheduler.Pending);

            scene.Scheduler.Run();
            Assert.Equal(10, scene.Frames.LayoutPasses);

            on = false;
            scene.Scheduler.Run();
            Assert.Equal(1, scene.Frames.LayoutPasses);
            Assert.False(scene.Scheduler.Pending);
        });

    /// <summary>
    /// The scroll range takes part in the same repetition: an effect that reads a scroll container's largest position and changes the
    /// tree has its change laid out in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 x 100 whose root is a column of a scroll view 50 high (a state) holding a box 100 high, and a label box 10 high
    ///   that an effect takes out of the layout while the largest position is 0.
    ///
    /// Steps:
    /// - Mount. Make the box in the scroll view 40 high; run the frame. Run the frame asked for after it.
    ///
    /// Expected:
    /// - After the mount the label is laid out 10 high (the largest position is 50). The frame of the change runs 2 layout passes, and
    ///   in it the label is out of the layout (0 high). The frame after it runs no layout pass.
    /// </remarks>
    [Fact]
    public void EffectThatReadsAScrollRange_IsLaidOutInTheSameFrame() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(200, 100);
            var scroll = new ScrollState();
            Element content = default;
            Element label = default;
            scene.Mount(() =>
            {
                Computed<bool> overflows = Computed.Create(() => scroll.MaxOffset.Get().Y > 0);
                content = Box().Height(100);
                label = Box().Height(10);
                _ = Effect.Create(() => SetHidden(label, !overflows.Get()));
                return Column(ScrollView(content, scroll).Height(50), label);
            });
            Assert.Equal(10, scene.Tree.GetRect(label.Node).Height);

            _ = content.Height(40);
            scene.Scheduler.Run();

            Assert.Equal(2, scene.Frames.LayoutPasses);
            Assert.Equal(0, scene.Tree.GetRect(label.Node).Height);
            scene.Scheduler.Run();
            Assert.Equal(0, scene.Frames.LayoutPasses);
        });

    /// <summary>
    /// A virtualized list's visible range takes part too, also in a frame that scrolls with no layout: an effect that reads the range
    /// and changes the tree has its change laid out in the same frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 x 200 whose root is a column of a virtualized list 100 high of 1,000 rows 20 high (no cache extent), and a box whose
    ///   height is the first visible index a signal holds, written by an effect that reads the visible range.
    ///
    /// Steps:
    /// - Mount. Scroll the list to 400 (a frame with no layout request of its own); run the frame.
    ///
    /// Expected:
    /// - After the mount the box is 0 high. In the frame of the scroll the visible range starts at 20, and the box is laid out 20 high in
    ///   it: one layout pass for the rows the scroll made, one for the box.
    /// </remarks>
    [Fact]
    public void EffectThatReadsAVisibleRange_IsLaidOutInTheSameFrame() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(200, 200);
            var list = new VirtualListState();
            Element box = default;
            IReadOnlySignal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>(Enumerable.Range(0, 1_000).ToArray());
            scene.Mount(() =>
            {
                box = Box().Width(10);
                _ = Effect.Create(() => _ = box.Height(list.VisibleRange.Get().Start));
                Element rows = Box()
                    .Overflow(Overflow.Visible, Overflow.Scroll)
                    .Height(100)
                    .VirtualFor(items, static item => item, static _ => Box().Height(20), list, new VirtualOptions { CacheExtent = 0 });
                return Column(rows, box);
            });
            Assert.Equal(0, scene.Tree.GetRect(box.Node).Height);

            list.Scroll.ScrollTo(new Vector2(0, 400));
            scene.Scheduler.Run();

            Assert.Equal(20, list.VisibleRange.Get().Start);
            Assert.Equal(20, scene.Tree.GetRect(box.Node).Height);
            Assert.Equal(2, scene.Frames.LayoutPasses);
        });

    /// <summary>
    /// A layout request put back after a layout that threw is not a change of the tree: the frame runs one layout pass, and the request
    /// waits for a frame something else asks for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The reports the test takes (HeadlessSession.TakeExceptions). A window 400 x 300 whose root is a column holding a box with a state
    ///   and a leaf whose measure function throws while a flag is set.
    ///
    /// Steps:
    /// - Mount. Set the flag; mark the leaf's content changed; run the frame.
    ///
    /// Expected:
    /// - One exception is reported; the frame ran one layout pass, its request is left, and no frame is asked for.
    /// </remarks>
    [Fact]
    public void RequestPutBackAfterAThrow_RunsNoSecondPass() =>
        ui.Invoke(() =>
        {
            var reported = new List<Exception>();
            try
            {
                using var scene = new Scene();
                bool throws = false;
                NodeHandle leaf = default;
                scene.Mount(() =>
                {
                    Element column = Column(Box().Height(10).LayoutSize(new LayoutSizeState()));
                    leaf = scene.Tree.CreateNode(new LayoutStyle(), (_, _) =>
                        throws ? throw new InvalidOperationException("Thrown on purpose.") : MeasureResult.Of(10, 10)
                    );
                    scene.Tree.AppendChild(column.Node, leaf);
                    return column;
                });

                throws = true;
                Invalidation.Invalidate(scene.Tree, leaf, ChangeKind.Size);
                scene.Scheduler.Run();

                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                _ = Assert.Single(reported);
                Assert.Equal(1, scene.Frames.LayoutPasses);
                Assert.NotEmpty(scene.Tree.MainWindow.LayoutRoots);
                Assert.False(scene.Scheduler.Pending);
            }
            finally
            {
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            }
        });

    /// <summary>
    /// An effect that marks again the node whose request was put back after an exception runs a second pass, and the next frame is
    /// asked for, as after any other change an effect makes: the mark found the request there and asked for no frame of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The reports the test takes (HeadlessSession.TakeExceptions). A window 400 x 300 whose root is a column holding a box with a
    ///   state, 10 or 20 high by a signal, and an anchor whose open popup holds a leaf whose measure function throws while a flag is
    ///   set (the popup's root is a layout request of its own). An effect reads the size and, when the box is 20 high, clears the flag
    ///   and marks the leaf's size changed: the mark reaches the popup's root, whose request was put back.
    ///
    /// Steps:
    /// - Mount; run the frame. Set the flag; mark the leaf's size changed and make the box 20 high; run the frame.
    ///
    /// Expected:
    /// - One exception is reported; the frame ran 2 layout passes, the leaf is laid out 10 x 10, no request is left, and the next
    ///   frame is asked for.
    /// </remarks>
    [Fact]
    public void EffectThatMarksARequestPutBack_RunsASecondPass_AndAsksForTheNextFrame() =>
        ui.Invoke(() =>
        {
            var reported = new List<Exception>();
            try
            {
                using var scene = new Scene();
                bool throws = false;
                NodeHandle leaf = default;
                Signal<float> height = Signal.Create(10f);
                var state = new LayoutSizeState();
                Signal<bool> open = Signal.Create(true);
                scene.Mount(() =>
                {
                    Element box = Box().Width(10).LayoutSize(state);
                    _ = Effect.Create(() => _ = box.Height(height.Get()));
                    _ = Effect.Create(() =>
                    {
                        if (state.Size.Get().Height == 20 && throws)
                        {
                            throws = false;
                            Invalidation.Invalidate(scene.Tree, leaf, ChangeKind.Size);
                        }
                    });
                    Element anchor = Box()
                        .Width(10)
                        .Height(10)
                        .Popup(open, () =>
                        {
                            Element holder = Column().AlignItems(AlignItems.FlexStart);
                            leaf = scene.Tree.CreateNode(new LayoutStyle(), (_, _) =>
                                throws ? throw new InvalidOperationException("Thrown on purpose.") : MeasureResult.Of(10, 10)
                            );
                            scene.Tree.AppendChild(holder.Node, leaf);
                            return holder;
                        });
                    return Column(box, anchor).AlignItems(AlignItems.FlexStart);
                });
                scene.Scheduler.Run();

                throws = true;
                Invalidation.Invalidate(scene.Tree, leaf, ChangeKind.Size);
                height.Set(20);
                scene.Scheduler.Run();

                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
                _ = Assert.Single(reported);
                Assert.Equal(2, scene.Frames.LayoutPasses);
                Rect rect = scene.Tree.GetRect(leaf);
                Assert.Equal((10f, 10f), (rect.Width, rect.Height));
                Assert.Empty(scene.Tree.MainWindow.LayoutRoots);
                Assert.True(scene.Scheduler.Pending);
            }
            finally
            {
                reported.AddRange(HeadlessSession.TakeExceptions().Select(report => report.Exception));
            }
        });

    /// <summary>
    /// A frame that resizes a tree with a layout size state, whose effect reads the size and changes no tree, allocates nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The tree of <see cref="EffectThatChangesTheTreeFromTheSize_IsLaidOutInTheSameFrame"/> at 800 x 300, with 100 boxes in the
    ///   content; warmed up with 20 frames.
    ///
    /// Steps:
    /// - 1,000 frames that resize the window to 800 or 820 wide in turn.
    ///
    /// Expected:
    /// - 0 bytes in every window; each frame ran one layout pass.
    /// </remarks>
    [Fact]
    public void SteadyState_ResizeInsideABand_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(800, 300);
            var state = new LayoutSizeState();
            scene.Mount(() =>
            {
                Computed<bool> wide = Computed.Create(() => state.Size.Get().Width is 0 or >= 641);
                var boxes = new Element[100];
                for (int i = 0; i < boxes.Length; i++)
                {
                    boxes[i] = Box().Height(2);
                }

                return Row(Show(wide, () => Box().Width(260), () => Box().Width(48)), Grow(Column(boxes))).LayoutSize(state);
            });

            void Iteration(int index) => scene.Frames.Resize(new Size(800 + ((index & 1) * 20), 300), 1);

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            Assert.Equal(1, scene.Frames.LayoutPasses);
            _ = PerformanceAssert.DoesNotAllocate(1_000, Iteration);
            Assert.Equal(1, scene.Frames.LayoutPasses);
        });

    // The fills of a display list, in order; it holds nothing else.
    private static List<FillRectCommand> Fills(DisplayList list)
    {
        var fills = new List<FillRectCommand>();
        DisplayListReader reader = list.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            Assert.Equal(CommandTag.FillRect, tag);
            fills.Add(reader.ReadFillRect());
        }

        return fills;
    }

    // Takes a node out of the layout, or puts it back.
    private static void SetHidden(Element element, bool hidden)
    {
        UiTree tree = element.TreeOrThrow();
        LayoutStyle style = tree.Nodes.GetRef(element.Node).Layout.Style;
        if (style.Hidden != hidden)
        {
            tree.SetStyle(element.Node, style with { Hidden = hidden });
        }
    }

    // Keeps a node at its own width in a row that lacks room.
    private static Element Rigid(Element element)
    {
        UiTree tree = element.TreeOrThrow();
        tree.SetStyle(element.Node, tree.Nodes.GetRef(element.Node).Layout.Style with { FlexShrink = 0 });
        return element;
    }

    // Makes a node take the free room of its row or column.
    private static Element Grow(Element element)
    {
        UiTree tree = element.TreeOrThrow();
        tree.SetStyle(element.Node, tree.Nodes.GetRef(element.Node).Layout.Style with { FlexGrow = 1 });
        return element;
    }

    private sealed class CountingWatcher : INodeWatcher
    {
        public int Layouts { get; private set; }

        public void AfterLayout() => Layouts++;

        public void DisabledChanged() { }
    }

    private sealed class Scene(float width = 400, float height = 300) : IDisposable
    {
        private readonly GlyphAtlas _atlas = new(new NoGlyphs());
        private ScopeHandle _scope;

        public UiTree Tree { get; } = new();

        public CountingTarget Target { get; } = new();

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; private set; } = null!;

        public Element Root { get; private set; }

        public void Mount(Func<Element> root)
        {
            NodeHandle rootNode = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, rootNode, Target, _atlas, Scheduler, Color.FromRgb(0x808080));
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() =>
                {
                    Root = root();
                    Tree.AppendChild(rootNode, Root.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            Frames.Resize(new Size(width, height), 1);
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            _atlas.Dispose();
        }
    }
}
