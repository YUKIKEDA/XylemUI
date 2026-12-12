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
            AccessibilityTree accessibility = scene.Tree.Accessibility;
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
    /// A focused item that the layout hides gives the focus to the button; a focused button that the layout hides loses it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A window 300 wide; a row hiding from the end of 5 focusable items of 50 and a focusable button of 30; the window active.
    ///
    /// Steps:
    /// - Focus item 5; make the window 200 wide. Then make it 300 wide again.
    ///
    /// Expected:
    /// - At 200, the button has the focus. At 300 the button is hidden and nothing has the focus.
    /// </remarks>
    [Fact]
    public void FocusedItem_HiddenByTheLayout_GivesTheFocusToTheButton() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene(300);
            var state = new OverflowState();
            Element[] items = scene.MountRow(state, OverflowFrom.End, out Element button);
            scene.Input.SetActive(true);
            Assert.True(scene.Tree.Focus.Focus(items[4].Node));
            scene.Frame();
            Assert.Equal(items[4].Node, scene.Tree.Focus.Focused);

            scene.ResizeTo(200);
            Assert.Equal(button.Node, scene.Tree.Focus.Focused);

            scene.ResizeTo(300);
            Assert.True(scene.Tree.Focus.Focused.IsNone);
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
    ///   a frame that shows items again makes their nodes of that tree, as for any node shown again; it is not measured here.)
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

            accessibility = scene.Tree.Accessibility;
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
    /// A row that hides its children asks for a flex container, and only the values of <see cref="OverflowFrom"/>.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with the block algorithm, and a row.
    ///
    /// Steps:
    /// - Give the box an overflow state; give the row one with the end 2.
    ///
    /// Expected:
    /// - The first throws an <see cref="ArgumentException"/>, the second an <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    [Fact]
    public void OverflowItems_RefusesABlockAndAnUnknownEnd() =>
        ui.Invoke(() =>
        {
            using var scene = new Scene();
            scene.Mount(() =>
            {
                _ = Assert.Throws<ArgumentException>(() => Box().OverflowItems(new OverflowState()));
                _ = Assert.Throws<ArgumentOutOfRangeException>(() => Row().OverflowItems(new OverflowState(), (OverflowFrom)2));
                return Box();
            });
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
        Assert.True(scene.Tree.Focus.Focus(nodes[0]));
        scene.Frame();
        var order = new List<int> { Array.IndexOf(nodes, scene.Tree.Focus.Focused) };
        for (int i = 0; i < tabs - 1; i++)
        {
            _ = scene.Input.Handle(new KeyInput(KeyEventKind.Down, Key.Tab, PhysicalKey.None, default, KeyModifiers.None, false, TimeSpan.Zero));
            scene.Frame();
            order.Add(Array.IndexOf(nodes, scene.Tree.Focus.Focused));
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
            UiTree.Current = Tree;
            try
            {
                _scope = Scope.Create(() => Tree.AppendChild(Root, root().Node));
            }
            finally
            {
                UiTree.Current = null;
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
            Action? watch = null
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
                return Row(children).Gap(gap).OverflowItems(state, from);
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
