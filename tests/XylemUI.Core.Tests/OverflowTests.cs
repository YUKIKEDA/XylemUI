using XylemUI.Testing;
using XylemUI.Text;
using static XylemUI.Elements;
using static XylemUI.Tests.FrameDoubles;

namespace XylemUI.Tests;

// The box that hides the children that do not fit (design §13.1, "The overflow"; row B5, the second implementation PR): both ends, the
// kept items, the button, the count written after the layout, and the hidden children neither drawn, hit, focused by Tab, nor in the
// accessibility tree. The items are boxes of 50 x 20 and the button a box of 30 x 20, in a row as wide as the window.
[Collection(UiThreadGroup.Name)]
public sealed class OverflowTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);

    /// <summary>
    /// A row that hides from the end shows the first items that fit beside the button, hides the rest, and shows every item and
    /// hides the button once they all fit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30 after them.
    ///
    /// Steps:
    /// - Mount it; make the window 250 wide; then 249 wide; then 300 wide.
    ///
    /// Expected:
    /// - At 200, items 1 to 3 are at 0, 50, and 100, the button at 150, items 4 and 5 are hidden with empty boxes, and the count
    ///   is 2. At 250 every item fits exactly: the button is hidden and the count is 0. At 249 items 1 to 4 fit beside the button and
    ///   the count is 1. At 300 every item is shown again, item 5 at 200.
    /// </remarks>
    [Fact]
    public void End_HidesTheLastItems_UntilAllFit() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button);

            Assert.Equal([0f, 50, 100], [.. items[..3].Select(i => scene.Tree.GetRect(i.Node).X)]);
            Assert.Equal(150, scene.Tree.GetRect(button.Node).X);
            Assert.All(items[3..], i => Assert.True(scene.Tree.Nodes.GetRef(i.Node).HidesSubtree));
            Assert.All(items[3..], i => Assert.Equal(default, scene.Tree.GetRect(i.Node)));
            Assert.Equal(2, state.HiddenCountValue);

            scene.ResizeTo(250);
            Assert.True(scene.Tree.Nodes.GetRef(button.Node).HidesSubtree);
            Assert.All(items, i => Assert.False(scene.Tree.Nodes.GetRef(i.Node).HidesSubtree));
            Assert.Equal(0, state.HiddenCountValue);

            scene.ResizeTo(249);
            Assert.Equal(1, state.HiddenCountValue);
            Assert.False(scene.Tree.Nodes.GetRef(button.Node).HidesSubtree);

            scene.ResizeTo(300);
            Assert.Equal(0, state.HiddenCountValue);
            Assert.Equal(new Rect(200, 0, 50, 20), scene.Tree.GetRect(items[4].Node));
        });

    /// <summary>
    /// A row that hides from the start shows the last items that fit after the button and hides the first ones.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the start of a button of 30 and 5 items of 50 after it.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - The button is at 0, items 3 to 5 at 30, 80, and 130; items 1 and 2 are hidden; the count is 2.
    /// </remarks>
    [Fact]
    public void Start_HidesTheFirstItems() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.Start, out Element button);

            Assert.Equal(0, scene.Tree.GetRect(button.Node).X);
            Assert.Equal([30f, 80, 130], [.. items[2..].Select(i => scene.Tree.GetRect(i.Node).X)]);
            Assert.All(items[..2], i => Assert.True(scene.Tree.Nodes.GetRef(i.Node).HidesSubtree));
            Assert.Equal(2, state.HiddenCountValue);
        });

    /// <summary>
    /// A kept item takes its room with the button first, the items placed after it are the ones that fit from the other end, and
    /// the hidden items follow each other from the hidden end with the kept one left out; a kept item that is no longer kept is
    /// placed as the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row of 5 items of 50 and a button of 30, the button after the items when hiding from the end and before
    ///   them when hiding from the start. Item 5 is kept (from the end), or item 1 (from the start), by a signal that is true.
    ///
    /// Steps:
    /// - Mount it; then set the signal to false.
    ///
    /// Expected:
    /// - From the end: items 1, 2, and 5 are shown, at 0, 50, and 100, the button at 150, items 3 and 4 hidden; after the change,
    ///   items 1 to 3 are shown and 4 and 5 hidden. From the start: the button at 0, items 1, 4, and 5 at 30, 80, and 130, items 2
    ///   and 3 hidden; after the change, items 3 to 5 are shown and 1 and 2 hidden. The count is 2 throughout.
    /// </remarks>
    [Theory]
    [InlineData(OverflowFrom.End)]
    [InlineData(OverflowFrom.Start)]
    public void Keep_TakesItsRoomFirst(OverflowFrom from) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Signal<bool> keep = Signal.Create(true);
            int kept = from == OverflowFrom.End ? 4 : 0;
            Element[] items = scene.MountRow(state, from, out _, (kept, keep));

            int[] shown = from == OverflowFrom.End ? [0, 1, 4] : [0, 3, 4];
            float[] xs = from == OverflowFrom.End ? [0, 50, 100] : [30, 80, 130];
            float[] placed = [.. shown.Select(i => scene.Tree.GetRect(items[i].Node).X)];
            Assert.Equal(xs, placed);
            Assert.Equal(shown, Hidden(scene, items, hidden: false));
            Assert.Equal(2, state.HiddenCountValue);

            keep.Set(false);
            scene.Frame();
            int[] after = from == OverflowFrom.End ? [0, 1, 2] : [2, 3, 4];
            Assert.Equal(after, Hidden(scene, items, hidden: false));
            Assert.Equal(2, state.HiddenCountValue);
        });

    /// <summary>
    /// The container's gap counts between the items that fit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end with a gap of 10, of 5 items of 50 and a button of 30.
    ///
    /// Steps:
    /// - Mount it; make the window 290 wide.
    ///
    /// Expected:
    /// - At 200, items 1 and 2 are shown (30 + 10 + 50 + 10 + 50 = 150; a third item would need 210); the count is 3. At 290 every
    ///   item fits (5 x 50 + 4 x 10) and the count is 0.
    /// </remarks>
    [Fact]
    public void Gap_CountsBetweenItems() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out _, gap: 10);

            Assert.Equal([0, 1], Hidden(scene, items, hidden: false));
            Assert.Equal(3, state.HiddenCountValue);

            scene.ResizeTo(290);
            Assert.Equal(0, state.HiddenCountValue);
        });

    /// <summary>
    /// The hidden items are neither drawn nor hit, Tab passes over them, and they are not in the accessibility tree; shown again,
    /// they are all three again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 focusable items of 50, each with a color of its own and the role Button,
    ///   and a focusable button of 30 after them; the accessibility tree started.
    ///
    /// Steps:
    /// - Mount it; read the fills of the display list, the node hit at each pixel of the row, the order Tab goes through from the
    ///   first item, and the accessibility tree. Then make the window 300 wide and read them again.
    ///
    /// Expected:
    /// - At 200, the fills hold the colors of items 1 to 3 and the button's, not of items 4 and 5; no pixel hits items 4 or 5; Tab
    ///   goes through items 1 to 3 and the button and back to item 1; the accessibility tree has items 1 to 3 and the button, not
    ///   items 4 and 5. At 300, the colors and nodes of every item are there, Tab goes through the 5 items, and the button is in
    ///   none of them.
    /// </remarks>
    [Fact]
    public void HiddenChildren_AreNotDrawnHitFocusedOrRead() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button);
            AccessibilityTree accessibility = scene.Tree.MainWindow.Accessibility;
            accessibility.Start();
            accessibility.Update();
            scene.Input.SetActive(true);
            NodeHandle[] all = [.. items.Select(i => i.Node), button.Node];

            Assert.Equal([0, 1, 2, 5], Drawn(scene, all));
            Assert.Equal([0, 1, 2, 5], Hit(scene, all));
            Assert.Equal([0, 1, 2, 5, 0], TabOrder(scene, all, 5));
            Assert.Equal([0, 1, 2, 5], [.. Enumerable.Range(0, all.Length).Where(i => accessibility.Find(all[i]) is not null)]);

            scene.ResizeTo(300);
            accessibility.Update();
            Assert.Equal([0, 1, 2, 3, 4], Drawn(scene, all));
            Assert.Equal([0, 1, 2, 3, 4], Hit(scene, all));
            Assert.Equal([0, 1, 2, 3, 4], TabOrder(scene, all, 5));
            Assert.Equal([0, 1, 2, 3, 4], [.. Enumerable.Range(0, all.Length).Where(i => accessibility.Find(all[i]) is not null)]);
        });

    /// <summary>
    /// A focused item that the layout hides gives the focus to the button; a focused button that the layout hides gives it to the
    /// item shown nearest it: the last from the end, the first from the start (the owner's answers to question 6 on PR #1278).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 300 wide; a row hiding from the end (from the start) of 5 focusable items of 50 and a focusable button of 30 after
    ///   (before) them; the window active.
    ///
    /// Steps:
    /// - Focus item 5 (item 1); make the window 200 wide. Then make it 300 wide again.
    ///
    /// Expected:
    /// - At 200, the button has the focus. At 300 the button is hidden and item 5 (item 1), the one beside it, has the focus.
    /// </remarks>
    /// <param name="from">The end the row hides its items from.</param>
    [Theory]
    [InlineData(OverflowFrom.End)]
    [InlineData(OverflowFrom.Start)]
    public void FocusedItem_HiddenByTheLayout_GivesTheFocusToTheButton(OverflowFrom from) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(300);
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, from, out Element button);
            NodeHandle beside = items[from == OverflowFrom.End ? 4 : 0].Node;
            scene.Input.SetActive(true);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(beside));
            scene.Frame();
            Assert.Equal(beside, scene.Tree.MainWindow.Focus.Focused);

            scene.ResizeTo(200);
            Assert.Equal(button.Node, scene.Tree.MainWindow.Focus.Focused);

            scene.ResizeTo(300);
            Assert.Equal(beside, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A focused item that stays shown keeps the focus when the layout hides other items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 300 wide; a row hiding from the end (from the start) of 5 focusable items of 50 and a focusable button of 30 after
    ///   (before) them; the window active.
    ///
    /// Steps:
    /// - Focus item 1 (item 5), the one away from the end it hides from; make the window 200 wide.
    ///
    /// Expected:
    /// - Two items are hidden, and item 1 (item 5) still has the focus.
    /// </remarks>
    /// <param name="from">The end the row hides its items from.</param>
    [Theory]
    [InlineData(OverflowFrom.End)]
    [InlineData(OverflowFrom.Start)]
    public void FocusedItem_StillShown_KeepsTheFocus(OverflowFrom from) =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(300);
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, from, out _);
            NodeHandle kept = items[from == OverflowFrom.End ? 0 : 4].Node;
            scene.Input.SetActive(true);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(kept));
            scene.Frame();

            scene.ResizeTo(200);
            Assert.Equal(2, state.HiddenCountValue);
            Assert.Equal(kept, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A focused item that the layout hides gives the focus to a button out of the order of Tab inside the button's child: a group
    /// that keeps one Tab stop, as a breadcrumb bar does, has its other parts focusable but out of the order (row B5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 300 wide; a row hiding from the start of 5 focusable items of 50 and, before them, a child whose button of 30 is
    ///   focusable but out of the order of Tab; the window active.
    ///
    /// Steps:
    /// - Focus item 1; make the window 200 wide.
    ///
    /// Expected:
    /// - Item 1 is hidden, and the button inside the child has the focus.
    /// </remarks>
    [Fact]
    public void FocusedItem_HiddenByTheLayout_GivesTheFocusToAButtonOutOfTheTabOrder() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(300);
            var state = new OverflowState();
            var items = new Element[5];
            Element inner = default;
            scene.Mount(() =>
            {
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = Box().Width(50).Height(20).Focusable();
                }

                inner = Box().Width(30).Height(20).Focusable().TabStop(false);
                return Row([Row(inner).OverflowButton(), .. items]).OverflowItems(state, OverflowFrom.Start);
            });
            scene.Input.SetActive(true);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(items[0].Node));
            scene.Frame();

            scene.ResizeTo(200);
            Assert.True(scene.Tree.Nodes.GetRef(items[0].Node).HidesSubtree);
            Assert.Equal(inner.Node, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A focused child the layout hides loses the focus when no child can take it: a button that takes no focus, or items that take
    /// none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The window active. A window 300 wide; a row hiding from the end of 5 focusable items of 50 and a button of 30 that takes no
    ///   focus. Then a window 200 wide; a row hiding from the end of 5 items of 50 that take no focus and a focusable button of 30.
    ///
    /// Steps:
    /// - In the first, focus item 5 and make the window 200 wide. In the second, focus the button and make the window 300 wide.
    ///
    /// Expected:
    /// - In both, the focused child is hidden and nothing has the focus.
    /// </remarks>
    [Fact]
    public void FocusedChild_HiddenWithNoChildToTakeIt_LosesTheFocus() =>
        ui.Invoke(() =>
        {
            for (int round = 0; round < 2; round++)
            {
                bool itemsFocusable = round == 0;
                using var scene = new Scene(itemsFocusable ? 300 : 200);
                var state = new OverflowState();
                var items = new Element[5];
                Element button = default;
                scene.Mount(() =>
                {
                    for (int i = 0; i < items.Length; i++)
                    {
                        items[i] = itemsFocusable ? Box().Width(50).Height(20).Focusable() : Box().Width(50).Height(20);
                    }

                    button = itemsFocusable ? Box().Width(30).Height(20).OverflowButton() : Box().Width(30).Height(20).Focusable().OverflowButton();
                    return Row([.. items, button]).OverflowItems(state);
                });
                scene.Input.SetActive(true);
                NodeHandle focused = itemsFocusable ? items[4].Node : button.Node;
                Assert.True(scene.Tree.MainWindow.Focus.Focus(focused));
                scene.Frame();

                scene.ResizeTo(itemsFocusable ? 200 : 300);
                Assert.True(scene.Tree.Nodes.GetRef(focused).HidesSubtree);
                Assert.True(scene.Tree.MainWindow.Focus.Focused.IsNone);
            }
        });

    /// <summary>
    /// The count is written after the layout, once for each change, and a layout that keeps it writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30; an effect that records the count.
    ///
    /// Steps:
    /// - Mount it; make the window 210 wide, then 300 wide.
    ///
    /// Expected:
    /// - The effect records 0 when made, 2 after the first frame, nothing at 210 (still 2: a fourth item needs 230), and 0 at 300.
    /// </remarks>
    [Fact]
    public void HiddenCount_IsWrittenOnlyWhenItChanges() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            var seen = new List<int>();
            _ = scene.MountRow(state, OverflowFrom.End, out _, watch: () => Effect.Create(() => seen.Add(state.HiddenCount.Get())));
            Assert.Equal([0, 2], seen);

            scene.ResizeTo(210);
            Assert.Equal([0, 2], seen);

            scene.ResizeTo(300);
            Assert.Equal([0, 2, 0], seen);
        });

    /// <summary>
    /// The frames of a resize that hides and shows items allocate nothing, the count read by an effect; with the accessibility tree
    /// started, the frames of a resize that keeps them allocate nothing either.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30; an effect that reads the count; warmed up
    ///   with 20 resizes.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: make the window 200 or 300 wide in turn (items
    ///   4 and 5 hidden and shown). Then start the accessibility tree, warm up again, and do the same with 200 and 210 (nothing
    ///   hidden or shown), each frame updating the accessibility tree.
    ///
    /// Expected:
    /// - 0 bytes in every window; the count is 2 after a frame at 200 and 0 after one at 300. (With the accessibility tree started,
    ///   a frame that shows items again shows the nodes the tree kept, and allocates nothing either:
    ///   Resize_WithTheAccessibilityTree_ShowsTheKeptNodesAgain_AndAllocatesNothing.)
    /// </remarks>
    [Fact]
    public void Resize_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            int reads = 0;
            AccessibilityTree? accessibility = null;
            _ = scene.MountRow(state, OverflowFrom.End, out _, watch: () => Effect.Create(() => reads += state.HiddenCount.Get()));
            for (int i = 0; i < 20; i++)
            {
                Resize(i, 100);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, i => Resize(i, 100));
            Resize(0, 100);
            Assert.Equal(2, state.HiddenCountValue);
            Resize(1, 100);
            Assert.Equal(0, state.HiddenCountValue);

            accessibility = scene.Tree.MainWindow.Accessibility;
            accessibility.Start();
            for (int i = 0; i < 20; i++)
            {
                Resize(i, 10);
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, i => Resize(i, 10));
            Assert.Equal(2, state.HiddenCountValue);

            void Resize(int i, float step)
            {
                scene.ResizeTo(200 + ((i & 1) * step));
                accessibility?.Update();
            }
        });

    /// <summary>
    /// With the accessibility tree started, a frame that hides or shows items allocates nothing: the tree keeps the node of a child
    /// the row hides, with its name, and makes it again under a new id when the child is shown again (design §4.4.1, "隠したノードの節";
    /// Issue #1279). Each child shown again is in the tree, under its name, as the same node as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30, each with a node named "Part N" in the
    ///   accessibility tree; the tree started; warmed up with 20 resizes.
    ///
    /// Steps:
    /// - Make the window 300 wide and update the tree; read the nodes of items 4 and 5. Then 50 times: make the window 200 wide and
    ///   update the tree (items 4 and 5 hidden, the button shown), and 300 wide and update it (items 4 and 5 shown, the button
    ///   hidden); count the bytes of each frame and read the nodes of items 4 and 5 and of the button.
    ///
    /// Expected:
    /// - The fewest bytes of each frame are 0 (a collection that starts in a window only adds bytes, so the fewest are the frame's own).
    /// - At 200: items 4 and 5 have no node, and the button is in the tree as "Part 5". At 300: items 4 and 5 are in the tree as
    ///   "Part 3" and "Part 4", each the same node object as before, and the button has no node.
    /// </remarks>
    [Fact]
    public void Resize_WithTheAccessibilityTree_ShowsTheKeptNodesAgain_AndAllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button);
            AccessibilityTree accessibility = scene.Tree.MainWindow.Accessibility;
            accessibility.Start();
            for (int i = 0; i < 20; i++)
            {
                _ = Resize(200 + ((i & 1) * 100));
            }

            _ = Resize(300);
            (AccessibilityNode Fourth, AccessibilityNode Fifth) kept = (accessibility.Find(items[3].Node)!, accessibility.Find(items[4].Node)!);
            long hide = long.MaxValue;
            long show = long.MaxValue;
            bool hidden = true;
            bool shown = true;
            for (int i = 0; i < 50; i++)
            {
                hide = Math.Min(hide, Resize(200));
                hidden &=
                    state.HiddenCountValue == 2
                    && accessibility.Find(items[3].Node) is null
                    && accessibility.Find(items[4].Node) is null
                    && accessibility.Find(button.Node)?.Name == "Part 5";
                show = Math.Min(show, Resize(300));
                shown &=
                    state.HiddenCountValue == 0
                    && ReferenceEquals(accessibility.Find(items[3].Node), kept.Fourth)
                    && ReferenceEquals(accessibility.Find(items[4].Node), kept.Fifth)
                    && accessibility.Find(button.Node) is null;
            }

            Assert.Equal(("Part 3", "Part 4"), (kept.Fourth.Name, kept.Fifth.Name));
            Assert.True(hidden);
            Assert.True(shown);
            Assert.Equal((0L, 0L), (hide, show));

            long Resize(float width)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                scene.ResizeTo(width);
                accessibility.Update();
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
        });

    /// <summary>
    /// A column hides along its main axis, the vertical one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a column 100 high hiding from the end of 5 items of 50 x 30 and a button of 30 x 20 after them.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - Items 1 and 2 are at 0 and 30, the button at 60; items 3 to 5 are hidden; the count is 3.
    /// </remarks>
    [Fact]
    public void Column_HidesAlongItsMainAxis() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            var items = new Element[5];
            Element button = default;
            scene.Mount(() =>
            {
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = Box().Width(50).Height(30);
                }

                button = Box().Width(30).Height(20).OverflowButton();
                return Column([.. items, button]).Height(100).OverflowItems(state);
            });

            Assert.Equal([0f, 30], [.. items[..2].Select(i => scene.Tree.GetRect(i.Node).Y)]);
            Assert.Equal(60, scene.Tree.GetRect(button.Node).Y);
            Assert.Equal([2, 3, 4], Hidden(scene, items, hidden: true));
            Assert.Equal(3, state.HiddenCountValue);
        });

    /// <summary>
    /// An item's margins take room beside it, and the row's padding and border take room from its items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end, with a padding of 10 and a border of 5 on each side, of 5 items of 50 and a
    ///   button of 30; item 1 has a margin of 10 on its left.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - The room is 170: the button's 30, item 1's 60, and item 2's 50 fit, item 3 does not. Item 1 is at 25, item 2 at 75, the
    ///   button at 125; items 3 to 5 are hidden; the count is 3.
    /// </remarks>
    [Fact]
    public void MarginsPaddingAndBorder_TakeRoom() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button, wrap: (tree, row, items) =>
            {
                tree.SetStyle(items[0].Node, tree.Nodes.GetRef(items[0].Node).Layout.Style with { Margin = EdgeInsets.Margin(10, 0, 0, 0) });
                return row.Padding(10).Border(5, Gray);
            });

            Assert.Equal([25f, 75], [.. items[..2].Select(i => scene.Tree.GetRect(i.Node).X)]);
            Assert.Equal(125, scene.Tree.GetRect(button.Node).X);
            Assert.Equal([2, 3, 4], Hidden(scene, items, hidden: true));
            Assert.Equal(3, state.HiddenCountValue);
        });

    /// <summary>
    /// A row with an automatic width hides in the width its container gives it, at most its largest width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row (not hiding) holding a row hiding from the end, of an automatic width, of 5 items of 50 and a
    ///   button of 30.
    ///
    /// Steps:
    /// - Mount it. Then make the window 300 wide and give the inner row a largest width of 140.
    ///
    /// Expected:
    /// - At 200 the inner row shrinks to 200: the button is at 150 and the count is 2. At 300 the row's items are placed in its largest
    ///   width, 140: items 1 and 2 and the button fit, the button is at 100, and the count is 3; the row is as wide as what it shows,
    ///   130, since it does not grow.
    /// </remarks>
    [Fact]
    public void AutomaticWidth_HidesInTheWidthGiven() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element inner = default;
            _ = scene.MountRow(state, OverflowFrom.End, out Element button, wrap: (_, row, _) =>
            {
                inner = row;
                return Row(row);
            });

            Assert.Equal(200, scene.Tree.GetRect(inner.Node).Width);
            Assert.Equal(150, scene.Tree.GetRect(button.Node).X);
            Assert.Equal(2, state.HiddenCountValue);

            scene.Tree.SetStyle(inner.Node, scene.Tree.Nodes.GetRef(inner.Node).Layout.Style with { MaxWidth = Length.Px(140) });
            scene.ResizeTo(300);
            Assert.Equal(130, scene.Tree.GetRect(inner.Node).Width);
            Assert.Equal(100, scene.Tree.GetRect(button.Node).X);
            Assert.Equal(3, state.HiddenCountValue);
        });

    /// <summary>
    /// A row as wide as its min-content size keeps only the button and the kept items: under a min-content constraint no other
    /// item fits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end, as wide as its min-content size, of 5 items of 50 and a button of 30; item 2
    ///   kept.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - The row is 80 wide: item 2 at 0 and the button at 50; the other 4 items are hidden; the count is 4.
    /// </remarks>
    [Fact]
    public void MinContentWidth_KeepsTheButtonAndTheKeptItems() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element outer = default;
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button, keep: (1, Signal.Create(true)), wrap: (tree, row, _) =>
            {
                tree.SetStyle(row.Node, tree.Nodes.GetRef(row.Node).Layout.Style with { Width = Length.MinContent });
                return outer = row;
            });

            Assert.Equal(80, scene.Tree.GetRect(outer.Node).Width);
            Assert.Equal(0, scene.Tree.GetRect(items[1].Node).X);
            Assert.Equal(50, scene.Tree.GetRect(button.Node).X);
            Assert.Equal([0, 2, 3, 4], Hidden(scene, items, hidden: true));
            Assert.Equal(4, state.HiddenCountValue);
        });

    /// <summary>
    /// An item hidden by its style takes no room, no gap, and is not counted.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 230 wide; a row hiding from the end with a gap of 10, of 5 items of 50 and a button of 30; item 1 hidden by its
    ///   style.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - Items 2 to 5 with their 3 gaps take 230 and fit: the button is hidden and the count is 0; item 5 is at 180.
    /// </remarks>
    [Fact]
    public void ItemHiddenByItsStyle_TakesNoRoom() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(230);
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button, gap: 10, wrap: (tree, row, items) =>
            {
                tree.SetStyle(items[0].Node, tree.Nodes.GetRef(items[0].Node).Layout.Style with { Hidden = true });
                return row;
            });

            Assert.True(scene.Tree.Nodes.GetRef(button.Node).HidesSubtree);
            Assert.Equal(0, state.HiddenCountValue);
            Assert.Equal(180, scene.Tree.GetRect(items[4].Node).X);
        });

    /// <summary>
    /// A state given to another box leaves the first: the first shows the children it hid, and the count is the second box's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a column of two rows: the first hiding from the end, of 5 items of 50 and a button of 30, with the state;
    ///   the second of 2 items of 50 and a button of 30.
    ///
    /// Steps:
    /// - Mount it; give the state to the second row.
    ///
    /// Expected:
    /// - Before, the count is 2. After, no child of the first row is hidden and the count is 0 (the second row's items fit).
    /// </remarks>
    [Fact]
    public void State_MovedToAnotherRow_LeavesTheFirst() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element second = default;
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button, wrap: (_, row, _) =>
            {
                second = Row(Box().Width(50).Height(20), Box().Width(50).Height(20), Box().Width(30).Height(20).OverflowButton());
                return Column(row, second);
            });
            Assert.Equal(2, state.HiddenCountValue);

            UiWindow.Current = scene.Tree.MainWindow;
            try
            {
                _ = second.OverflowItems(state);
            }
            finally
            {
                UiWindow.Current = null;
            }

            scene.Frame();
            Assert.Empty(Hidden(scene, items, hidden: true));
            Assert.False(scene.Tree.Nodes.GetRef(button.Node).OverflowHidden);
            Assert.Equal(0, state.HiddenCountValue);
        });

    /// <summary>
    /// A reversed row hides from the end of its children's order, which it draws at its left.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a reversed row hiding from the end of 5 items of 50 and a button of 30 after them.
    ///
    /// Steps:
    /// - Mount it.
    ///
    /// Expected:
    /// - Items 4 and 5 are hidden and the count is 2; item 1 is at 150, item 2 at 100, item 3 at 50, and the button at 20.
    /// </remarks>
    [Fact]
    public void ReversedRow_HidesFromTheEndOfItsChildren() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button, wrap: (tree, row, _) =>
            {
                var flex = (LayoutAlgorithm.Flex)tree.Nodes.GetRef(row.Node).Layout.Style.Algorithm;
                LayoutStyle style = tree.Nodes.GetRef(row.Node).Layout.Style;
                tree.SetStyle(row.Node, style with { Algorithm = flex with { Props = flex.Props with { Direction = FlexDirection.RowReverse } } });
                return row;
            });

            Assert.Equal([3, 4], Hidden(scene, items, hidden: true));
            Assert.Equal(2, state.HiddenCountValue);
            Assert.Equal([150f, 100, 50], [.. items[..3].Select(i => scene.Tree.GetRect(i.Node).X)]);
            Assert.Equal(20, scene.Tree.GetRect(button.Node).X);
        });

    /// <summary>
    /// A node keeps its marks of the button and of a kept item when it moves to another box, which reads them (the owner's answer to
    /// question 9 on PR #1278).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a column of two rows hiding from the end: the first of 5 items of 50, item 1 kept, and a button of 30;
    ///   the second of 4 items of 50.
    ///
    /// Steps:
    /// - Mount it; move item 1 and the button from the first row to the end of the second.
    ///
    /// Expected:
    /// - Both still carry their marks. The second row's items and item 1 take 250, more than 200: item 1 and the button take their
    ///   room first, and two of the second row's items fit beside them; the second row's count is 2.
    /// </remarks>
    [Fact]
    public void Marks_StayWithANodeMovedToAnotherRow() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var first = new OverflowState();
            var second = new OverflowState();
            Element other = default;
            Element[] items = scene.MountRow(first, OverflowFrom.End, out Element button, keep: (0, Signal.Create(true)), wrap: (_, row, _) =>
            {
                other = Row(Box().Width(50).Height(20), Box().Width(50).Height(20), Box().Width(50).Height(20), Box().Width(50).Height(20))
                    .OverflowItems(second);
                return Column(row, other);
            });

            UiTree tree = scene.Tree;
            NodeHandle row = tree.Nodes.GetRef(items[0].Node).Parent;
            tree.DetachAfter(row, default, items[0].Node);
            tree.AppendChild(other.Node, items[0].Node);
            NodeHandle previous = items[4].Node;
            tree.DetachAfter(row, previous, button.Node);
            tree.AppendChild(other.Node, button.Node);
            scene.Frame();

            Assert.True(tree.Nodes.GetRef(items[0].Node).OverflowKeep);
            Assert.True(tree.Nodes.GetRef(button.Node).IsOverflowButton);
            Assert.False(tree.Nodes.GetRef(items[0].Node).HidesSubtree);
            Assert.False(tree.Nodes.GetRef(button.Node).HidesSubtree);
            Assert.Equal(2, second.HiddenCountValue);
        });

    /// <summary>
    /// A row that hides its children asks for a flex container that does not wrap, and only the values of <see cref="OverflowFrom"/>
    /// (the owner's answer to question 8 on PR #1278).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with the block algorithm, a row that wraps, and a row.
    ///
    /// Steps:
    /// - Give the box an overflow state; give the wrapping row one; give the row one with the end 2.
    ///
    /// Expected:
    /// - The first two throw an <see cref="ArgumentException"/>, the third an <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    [Fact]
    public void OverflowItems_RefusesABlockAndAnUnknownEnd() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            scene.Mount(() =>
            {
                _ = Assert.Throws<ArgumentException>(() => Box().OverflowItems(new OverflowState()));
                Element wrapping = Row();
                var flex = (LayoutAlgorithm.Flex)UiWindow.Current!.Tree.Nodes.GetRef(wrapping.Node).Layout.Style.Algorithm;
                UiWindow.Current!.Tree.SetStyle(
                    wrapping.Node,
                    UiWindow.Current!.Tree.Nodes.GetRef(wrapping.Node).Layout.Style with
                    {
                        Algorithm = flex with { Props = flex.Props with { Wrap = FlexWrap.Wrap } },
                    }
                );
                _ = Assert.Throws<ArgumentException>(() => wrapping.OverflowItems(new OverflowState()));
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => Row().OverflowItems(new OverflowState(), (OverflowFrom)2));
                return Box();
            });
        });

    /// <summary>
    /// A row that hides its children refuses a later style that makes it wrap or leaves the flex algorithm, and keeps the style it
    /// had; another style of a flex row in one line is taken (the owner's answer to question 8 on PR #1278, kept after the call).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A row with an overflow state.
    ///
    /// Steps:
    /// - Set its style to the same flex algorithm that wraps; to the block algorithm; to a width of 120 with the algorithm it had.
    ///
    /// Expected:
    /// - The first two throw an <see cref="ArgumentException"/> named "style" and leave the row's algorithm as it was; the third is
    ///   taken.
    /// </remarks>
    [Fact]
    public void SetStyle_OnARowThatHidesItsChildren_RefusesAWrapAndABlock() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            scene.Mount(() =>
            {
                UiTree tree = UiWindow.Current!.Tree;
                Element row = Row().OverflowItems(new OverflowState());
                LayoutStyle style = tree.Nodes.GetRef(row.Node).Layout.Style;
                var flex = (LayoutAlgorithm.Flex)style.Algorithm;
                LayoutStyle wrapping = style with { Algorithm = flex with { Props = flex.Props with { Wrap = FlexWrap.Wrap } } };
                LayoutStyle block = style with { Algorithm = LayoutAlgorithm.Block.Instance };

                ArgumentException wraps = Assert.Throws<ArgumentException>(() => tree.SetStyle(row.Node, wrapping));
                ArgumentException blocks = Assert.Throws<ArgumentException>(() => tree.SetStyle(row.Node, block));
                Assert.Equal(("style", "style"), (wraps.ParamName, blocks.ParamName));
                Assert.Equal(style.Algorithm, tree.Nodes.GetRef(row.Node).Layout.Style.Algorithm);
                tree.SetStyle(row.Node, style with { Width = Length.Px(120) });
                Assert.Equal(Length.Px(120), tree.Nodes.GetRef(row.Node).Layout.Style.Width);
                return row;
            });
        });

    /// <summary>
    /// The count of hidden items is written after the layout, and the row's layout does not read it: while no effect changes the tree
    /// from it (a menu that is closed), a frame lays out once; an effect that makes the tree from it (an open menu's items) is laid
    /// out again in the same frame (design §13.1, "The overflow", and Q20's repeat).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30, above a "menu" box; an effect that reads
    ///   the count and, while a signal says the menu is open, gives the box a height of 20 for each hidden item.
    ///
    /// Steps:
    /// - Mount it (2 hidden). Make the window 249 wide, the menu closed; read the passes. Open the menu and run its frame. Make the
    ///   window 200 wide; read the passes, the box's height, and the count.
    ///
    /// Expected:
    /// - 1 pass at 249, the count 1, and the box still 0 tall. 2 passes at 200 with the menu open; the box 40 tall in that frame;
    ///   the count 2.
    /// </remarks>
    [Fact]
    public void HiddenCount_AnEffectThatChangesTheTree_IsLaidOutAgainInTheFrame() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Signal<bool> open = Signal.Create(false);
            Element menu = default;
            _ = scene.MountRow(state, OverflowFrom.End, out _, wrap: (tree, row, items) =>
            {
                menu = Box().Width(50).Height(0);
                NodeHandle node = menu.Node;
                _ = Effect.Create(() =>
                {
                    int hidden = state.HiddenCount.Get();
                    if (open.Get())
                    {
                        tree.SetStyle(node, tree.Nodes.GetRef(node).Layout.Style with { Height = Length.Px(20 * hidden) });
                    }
                });
                return Column(row, menu).AlignItems(AlignItems.FlexStart);
            });
            Assert.Equal(2, state.HiddenCountValue);

            scene.ResizeTo(249);
            int closedPasses = scene.Frames.LayoutPasses;
            float closedHeight = scene.Tree.GetRect(menu.Node).Height;
            int closedCount = state.HiddenCountValue;
            open.Set(true);
            scene.Frame();
            scene.ResizeTo(200);

            Assert.Equal((1, 1, 0f), (closedPasses, closedCount, closedHeight));
            Assert.Equal(2, scene.Frames.LayoutPasses);
            Assert.Equal(40, scene.Tree.GetRect(menu.Node).Height);
            Assert.Equal(2, state.HiddenCountValue);
        });

    /// <summary>
    /// Items of a lower priority are hidden first, and items of the same priority from the end, so the hidden items need not follow
    /// each other (design §13.1, "The menu and toolbar group", "CommandBar"; question 1'b of PR #1327).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30; item 1 of priority -1, items 3 and 4 of
    ///   priority 5, the others 0.
    ///
    /// Steps:
    /// - Mount it; make the window 250 wide; then 230 wide.
    ///
    /// Expected:
    /// - At 200, items 3 and 4 are placed first and then item 0; item 2 does not fit, so items 1 and 2 are hidden and the count is
    ///   2. At 250 every item fits and the button is hidden. At 230 items 3, 4, 0, and 2 fit beside the button and only item 1,
    ///   the lowest, is hidden.
    /// </remarks>
    [Fact]
    public void Priority_HidesTheLowestFirst_AndTheEndAmongEqualOnes() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button, wrap: (tree, row, made) =>
            {
                _ = made[1].OverflowPriority(-1);
                _ = made[3].OverflowPriority(5);
                _ = made[4].OverflowPriority(5);
                return row;
            });

            Assert.Equal([1, 2], Hidden(scene, items, hidden: true));
            Assert.Equal(2, state.HiddenCountValue);
            float[] x = [scene.Tree.GetRect(items[0].Node).X, scene.Tree.GetRect(items[3].Node).X, scene.Tree.GetRect(items[4].Node).X];
            Assert.Equal([0f, 50, 100], x);
            Assert.Equal(150, scene.Tree.GetRect(button.Node).X);

            scene.ResizeTo(250);
            Assert.Empty(Hidden(scene, items, hidden: true));
            Assert.True(scene.Tree.Nodes.GetRef(button.Node).HidesSubtree);

            scene.ResizeTo(230);
            Assert.Equal([1], Hidden(scene, items, hidden: true));
            Assert.Equal(1, state.HiddenCountValue);
        });

    /// <summary>
    /// A row that hides from the start places the items of the same priority from its end: the hidden ones are the first of the
    /// lowest priorities (design §13.1, "The menu and toolbar group", "CommandBar").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the start of a button of 30 and 5 items of 50; item 1 of priority -1, items 3 and 4 of
    ///   priority 5, the others 0.
    ///
    /// Steps:
    /// - Mount it; read the items hidden and the count.
    ///
    /// Expected:
    /// - Items 4 and 3 are placed first, then item 2, the last of priority 0; item 0 does not fit; items 0 and 1 are hidden, and the
    ///   count is 2.
    /// </remarks>
    [Fact]
    public void Priority_FromTheStart_PlacesEqualOnesFromTheEnd() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.Start, out _, wrap: (tree, row, made) =>
            {
                _ = made[1].OverflowPriority(-1);
                _ = made[3].OverflowPriority(5);
                _ = made[4].OverflowPriority(5);
                return row;
            });

            Assert.Equal([0, 1], Hidden(scene, items, hidden: true));
            Assert.Equal(2, state.HiddenCountValue);
        });

    /// <summary>
    /// A priority set after the first layout lays the row out again in the next frame (design §13.1, "The menu and toolbar group",
    /// "CommandBar": the value stays with the node, and the box lays out again when it changes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30, with no priority.
    ///
    /// Steps:
    /// - Mount it; read the items hidden. Set item 0's priority to -1 and run the frame; read them again. Set it back to 0 and run
    ///   the frame; read them.
    ///
    /// Expected:
    /// - Items 3 and 4; then items 0 and 4, item 0 the lowest; then items 3 and 4 again.
    /// </remarks>
    [Fact]
    public void Priority_SetAfterTheLayout_LaysTheRowOutAgain() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out _);
            int[] first = Hidden(scene, items, hidden: true);

            scene.Tree.SetOverflowPriority(items[0].Node, -1);
            scene.Frame();
            int[] lowered = Hidden(scene, items, hidden: true);
            scene.Tree.SetOverflowPriority(items[0].Node, 0);
            scene.Frame();

            Assert.Equal([3, 4], first);
            Assert.Equal([0, 4], lowered);
            Assert.Equal([3, 4], Hidden(scene, items, hidden: true));
        });

    /// <summary>
    /// An item's state moved to another node reads that node's value and no longer the first's; a state whose node is removed reads
    /// shown (design §13.1, "The menu and toolbar group", "CommandBar"; the state is written after the node leaves its box).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30; a state on item 4, another on item 3.
    ///
    /// Steps:
    /// - Mount it; attach item 4's state to item 0; make the window 300 wide, then 200; read it. Remove item 3 and run the frame;
    ///   read the second state.
    ///
    /// Expected:
    /// - Item 4's state reads hidden at first, shown once moved to item 0, and still shown at 200, where item 4 is hidden. The second
    ///   reads hidden, then shown after item 3 is removed.
    /// </remarks>
    [Fact]
    public void ItemState_MovedToAnotherNode_OrWhoseNodeIsRemoved_ReadsShown() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            var moved = new OverflowItemState();
            var removed = new OverflowItemState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out _, wrap: (tree, row, made) =>
            {
                _ = made[4].OverflowItem(moved);
                _ = made[3].OverflowItem(removed);
                return row;
            });
            bool before = moved.IsHidden.Get();
            bool removedBefore = removed.IsHidden.Get();

            UiTree tree = scene.Tree;
            UiWindow.Current = tree.MainWindow;
            try
            {
                _ = items[0].OverflowItem(moved);
            }
            finally
            {
                UiWindow.Current = null;
            }

            bool afterMove = moved.IsHidden.Get();
            scene.ResizeTo(300);
            scene.ResizeTo(200);
            bool fourthHidden = tree.Nodes.GetRef(items[4].Node).HidesSubtree;

            tree.Remove(items[3].Node);
            scene.Frame();

            Assert.Equal((true, false, false, true), (before, afterMove, moved.IsHidden.Get(), fourthHidden));
            Assert.Equal((true, false), (removedBefore, removed.IsHidden.Get()));
        });

    /// <summary>
    /// A button kept with OverflowKeep stays shown while every item fits, and takes its room first when they do not (design §13.1,
    /// "The menu and toolbar group", "CommandBar": the "More" button of a bar with secondary items).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 300 wide; a row hiding from the end of 5 items of 50 and a button of 30, the button kept.
    ///
    /// Steps:
    /// - Mount it; make the window 250 wide.
    ///
    /// Expected:
    /// - At 300 every item and the button are shown, the button at 250, and the count is 0. At 250 the button takes 30, items 1 to 4
    ///   fit beside it, and item 5 is hidden.
    /// </remarks>
    [Fact]
    public void KeptButton_StaysShown_WhileEveryItemFits() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(300);
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button);
            scene.Tree.SetOverflowKeep(button.Node, true);
            scene.Frames.RunFrame();

            Assert.Empty(Hidden(scene, items, hidden: true));
            Assert.Equal(250, scene.Tree.GetRect(button.Node).X);
            Assert.Equal(0, state.HiddenCountValue);

            scene.ResizeTo(250);
            Assert.Equal([4], Hidden(scene, items, hidden: true));
            Assert.False(scene.Tree.Nodes.GetRef(button.Node).HidesSubtree);
        });

    /// <summary>
    /// A separator shows only between two items shown, and takes room only then, and the hidden count leaves the separators out
    /// (design §13.1, "The menu and toolbar group", "CommandBar": a separator is hidden with the items beside it, and at the ends).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 300 wide; a row hiding from the end of 5 items of 50 and a button of 30, item 2 a separator and item 0 one too.
    ///
    /// Steps:
    /// - Mount it; make the window 180 wide; then 130 wide.
    ///
    /// Expected:
    /// - At 300, item 0, at the start, is hidden, and the others are shown; the count is 0, as a separator is not counted. At 180
    ///   the items do not all fit: item 1, the separator, and item 3 take 150 beside the button's 30, and item 4 does not fit; items
    ///   0 and 4 are hidden, and the count is 1. At 130 only item 1 fits beside the button, and the separator after it, with no item
    ///   after it shown, is hidden too; the count is 2.
    /// </remarks>
    [Fact]
    public void Separator_ShowsOnlyBetweenTwoItemsShown() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(300);
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out _);
            scene.Tree.SetOverflowSeparator(items[0].Node);
            scene.Tree.SetOverflowSeparator(items[2].Node);
            scene.Frames.RunFrame();
            Assert.Equal([0], Hidden(scene, items, hidden: true));
            Assert.Equal(0, state.HiddenCountValue);

            scene.ResizeTo(180);
            Assert.Equal([0, 4], Hidden(scene, items, hidden: true));
            Assert.Equal(1, state.HiddenCountValue);

            scene.ResizeTo(130);
            Assert.Equal([0, 2, 3, 4], Hidden(scene, items, hidden: true));
            Assert.Equal(2, state.HiddenCountValue);
        });

    /// <summary>
    /// A separator's keep mark has no effect: a kept separator between two hidden items is hidden, and takes no room (design §13.1,
    /// "The menu and toolbar group", "CommandBar": a separator shows only when an item shown is on each side).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 300 wide; a row hiding from the end of 5 items of 50 and a button of 30, item 2 a separator kept by a signal that
    ///   is true.
    ///
    /// Steps:
    /// - Mount it; make the window 80 wide.
    ///
    /// Expected:
    /// - At 300 nothing is hidden. At 80 only item 0 fits beside the button: items 1, 3, and 4 are hidden, and so is the separator
    ///   between items 1 and 3; the count is 3. Were the keep mark read, the separator would take the room of item 0 and show alone.
    /// </remarks>
    [Fact]
    public void Separator_KeepHasNoEffect() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(300);
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out _, wrap: (tree, row, made) =>
            {
                _ = made[2].OverflowKeep(Signal.Create(true));
                return row;
            });
            scene.Tree.SetOverflowSeparator(items[2].Node);
            scene.Frames.RunFrame();
            Assert.Empty(Hidden(scene, items, hidden: true));

            scene.ResizeTo(80);
            Assert.Equal([1, 2, 3, 4], Hidden(scene, items, hidden: true));
            Assert.Equal(3, state.HiddenCountValue);
        });

    /// <summary>
    /// An item's state says whether the layout hid it: written after the layout that hid or showed it, when it is attached, and
    /// after the item leaves the box (design §13.1, "The menu and toolbar group", "CommandBar").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30, a state on items 3 and 4, an effect that
    ///   counts the writes it reads of item 4's.
    ///
    /// Steps:
    /// - Mount it; attach a third state to item 0; make the window 300 wide; then 200 wide; then 210 wide; then move item 4 out of the
    ///   row while it is hidden and run a frame.
    ///
    /// Expected:
    /// - At 200, the two states read hidden, and the third, attached to a shown item, reads shown. At 300 both read shown, and at 200
    ///   hidden again; at 210 nothing changes and the effect does not run. Moved out, item 4's state reads shown.
    /// </remarks>
    [Fact]
    public void ItemState_TellsWhetherTheLayoutHidTheItem() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            var third = new OverflowItemState();
            var fourth = new OverflowItemState();
            var first = new OverflowItemState();
            int runs = 0;
            Element[] items = scene.MountRow(
                state,
                OverflowFrom.End,
                out _,
                watch: () =>
                    Effect.Create(() =>
                    {
                        _ = fourth.IsHidden.Get();
                        runs++;
                    }),
                wrap: (tree, row, made) =>
                {
                    _ = made[3].OverflowItem(third);
                    _ = made[4].OverflowItem(fourth);
                    return row;
                }
            );
            Assert.True(third.IsHidden.Get());
            Assert.True(fourth.IsHidden.Get());

            UiTree tree = scene.Tree;
            UiWindow.Current = tree.MainWindow;
            try
            {
                _ = items[0].OverflowItem(first);
            }
            finally
            {
                UiWindow.Current = null;
            }

            Assert.False(first.IsHidden.Get());

            scene.ResizeTo(300);
            Assert.False(third.IsHidden.Get());
            Assert.False(fourth.IsHidden.Get());
            scene.ResizeTo(200);
            Assert.True(fourth.IsHidden.Get());
            int before = runs;
            scene.ResizeTo(210);
            Assert.Equal(before, runs);

            NodeHandle row = tree.Nodes.GetRef(items[4].Node).Parent;
            tree.DetachAfter(row, items[3].Node, items[4].Node);
            tree.AppendChild(scene.Root, items[4].Node);
            scene.Frame();
            Assert.False(fourth.IsHidden.Get());
        });

    /// <summary>
    /// With priorities and separators, a frame that hides or shows items allocates nothing (design §13.1, "The menu and toolbar
    /// group", "CommandBar": the items to hide are chosen in the layout's pass with a fixed working space).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 200 wide; a row hiding from the end of 5 items of 50 and a button of 30, item 2 a separator, item 1 of priority -1,
    ///   a state on each item; warmed up with 20 resizes.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: make the window 200 or 300 wide in turn.
    ///
    /// Expected:
    /// - 0 bytes in every window.
    /// </remarks>
    [Fact]
    public void Priority_Resize_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out _, wrap: (tree, row, made) =>
            {
                _ = made[1].OverflowPriority(-1);
                for (int i = 0; i < made.Length; i++)
                {
                    _ = made[i].OverflowItem(new OverflowItemState());
                }

                return row;
            });
            scene.Tree.SetOverflowSeparator(items[2].Node);
            for (int i = 0; i < 20; i++)
            {
                scene.ResizeTo(200 + ((i & 1) * 100));
            }

            _ = PerformanceAssert.DoesNotAllocate(1_000, i => scene.ResizeTo(200 + ((i & 1) * 100)));
        });

    // The indices of the items whose subtree is hidden, or shown.
    private static int[] Hidden(Scene scene, Element[] items, bool hidden) =>
        [.. Enumerable.Range(0, items.Length).Where(i => scene.Tree.Nodes.GetRef(items[i].Node).HidesSubtree == hidden)];

    // The indices of the nodes whose color the display list fills.
    private static int[] Drawn(Scene scene, NodeHandle[] nodes)
    {
        var colors = new HashSet<Color>();
        DisplayListReader reader = scene.Frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.FillRect:
                    _ = colors.Add(reader.ReadFillRect().Color);
                    break;
                case CommandTag.PushState:
                    _ = reader.ReadState(out _);
                    break;
                case CommandTag.Pop:
                    reader.ReadPop();
                    break;
                default:
                    throw new InvalidOperationException($"The test reads no {tag}.");
            }
        }

        return [.. Enumerable.Range(0, nodes.Length).Where(i => colors.Contains(ColorOf(i)))];
    }

    // The indices of the nodes hit at a pixel of the row.
    private static int[] Hit(Scene scene, NodeHandle[] nodes)
    {
        var hit = new HashSet<NodeHandle>();
        for (int x = 0; x < scene.Width; x++)
        {
            _ = hit.Add(scene.Frames.List.HitTest(x, 10));
        }

        return [.. Enumerable.Range(0, nodes.Length).Where(i => hit.Contains(nodes[i]))];
    }

    // The indices of the nodes Tab focuses, from the first, the given number of times.
    private static int[] TabOrder(Scene scene, NodeHandle[] nodes, int tabs)
    {
        Assert.True(scene.Tree.MainWindow.Focus.Focus(nodes[0]));
        scene.Frame();
        var order = new List<int> { Array.IndexOf(nodes, scene.Tree.MainWindow.Focus.Focused) };
        for (int i = 0; i < tabs - 1; i++)
        {
            _ = scene.Input.Handle(new KeyInput(KeyEventKind.Down, Key.Tab, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            scene.Frame();
            order.Add(Array.IndexOf(nodes, scene.Tree.MainWindow.Focus.Focused));
        }

        return [.. order];
    }

    // A color of its own for each item, and one for the button (index 5).
    private static Color ColorOf(int index) => Color.FromRgb((uint)(0x100000 * (index + 1)));

    // A window of the width given and 100 high, at scale 1, with no text: its tree, frames, and input.
    private sealed class Scene : IDisposable
    {
        private ScopeHandle _scope;

        public Scene(float width = 200)
        {
            Width = width;
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Atlas = new GlyphAtlas(new NoGlyphs());
            Frames = new WindowFrames(Tree, Root, new CountingTarget(), Atlas, Scheduler, Gray);
            Input = new WindowInput(Tree, Frames, new NoPlatform());
        }

        public float Width { get; private set; }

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

            Frames.Resize(new Size(Width, 100), 1);
        }

        // Mounts a row of 5 focusable items of 50 x 20 and a focusable button of 30 x 20, after the items when hiding from the end and
        // before them from the start; an item may be kept by a signal, and an effect made in the row's scope.
        public Element[] MountRow(
            OverflowState state,
            OverflowFrom from,
            out Element button,
            (int Index, IReadOnlySignal<bool> Keep)? keep = null,
            float gap = 0,
            Action? watch = null,
            Func<UiTree, Element, Element[], Element>? wrap = null
        )
        {
            var items = new Element[5];
            Element made = default;
            Mount(() =>
            {
                watch?.Invoke();
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = Part(i, 50);
                    if (keep is { } k && k.Index == i)
                    {
                        _ = items[i].OverflowKeep(k.Keep);
                    }
                }

                made = Part(5, 30).OverflowButton();
                Element[] children = from == OverflowFrom.End ? [.. items, made] : [made, .. items];
                Element row = Row(children).Gap(gap).OverflowItems(state, from);
                return wrap is null ? row : wrap(Tree, row, items);
            });
            button = made;
            return items;
        }

        // Runs the frame asked for, if one is.
        public void Frame()
        {
            if (Scheduler.Pending)
            {
                Scheduler.Run();
            }
        }

        // Tells the tree of a new width of the window, as the window's resize does, and runs the frame it asks for.
        public void ResizeTo(float width)
        {
            Width = width;
            Invalidation.NotifyWindowResized(Tree, Root, new Size(width, 100));
            Frames.RunFrame();
        }

        public void Dispose()
        {
            if (Scope.IsAlive(_scope))
            {
                Scope.Dispose(_scope);
            }

            Atlas.Dispose();
        }

        private static Element Part(int index, float width) =>
            Box()
                .Width(width)
                .Height(20)
                .Background(ColorOf(index))
                .Focusable()
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = $"Part {index}" });
    }

    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
