using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// Several windows whose nodes are in one tree (design §2.7, "窓をまたぐ移動", Issue #1897): each node knows its window, and a change
// of it goes to that window's queues, focus, and next frame alone.
[Collection(UiThreadGroup.Name)]
public sealed class UiWindowTests(UiThreadFixture ui)
{
    /// <summary>
    /// A node put under a window's root, with its whole subtree, is that window's, and what it needs waits for that window alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows, each with a root 400 x 300 that holds a box of 200 x 100 with a leaf of 10 x 10. The second window's box
    ///   got its leaf before it was put under the root. Both are laid out, and their paint updates taken.
    ///
    /// Steps:
    /// - Change the second leaf's size, then its color. Lay out the first window, then the second.
    ///
    /// Expected:
    /// - The nodes are of their roots' windows.
    /// - The second window alone asked for a frame, at each change, and holds one layout root, the box, and one paint update, the leaf.
    /// - The first window's pass leaves the request; the second's takes it.
    /// </remarks>
    [Fact]
    public void Change_GoesToTheWindowOfTheNode() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            NodeHandle firstRoot = tree.CreateNode(new LayoutStyle());
            NodeHandle firstLeaf = Leaf(tree, Box(tree, firstRoot, Fixed(200, 100)), 10, 10);
            NodeHandle box = tree.CreateNode(second, Fixed(200, 100));
            NodeHandle leaf = Leaf(tree, box, 10, 10);
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            LayOut(first, firstRoot);
            LayOut(second, secondRoot);
            tree.AppendChild(secondRoot, box);
            LayoutEngine.RunLayoutPass(second);
            Clean(first);
            Clean(second);
            int firstFrames = 0;
            int secondFrames = 0;
            first.FrameNeeded = () => firstFrames++;
            second.FrameNeeded = () => secondFrames++;

            Assert.Same(first, tree.WindowOf(firstLeaf));
            Assert.Same(second, tree.WindowOf(secondRoot));
            Assert.Same(second, tree.WindowOf(box));
            Assert.Same(second, tree.WindowOf(leaf));

            Invalidation.Invalidate(tree, leaf, ChangeKind.Size);
            Clean(second, layout: false);
            Invalidation.Invalidate(tree, leaf, ChangeKind.Color);

            Assert.Equal(box, Assert.Single(second.LayoutRoots).Node);
            Assert.Equal([leaf], second.PaintUpdates);
            Assert.Empty(first.LayoutRoots);
            Assert.Empty(first.PaintUpdates);
            Assert.Equal((0, 2), (firstFrames, secondFrames));

            LayoutEngine.RunLayoutPass(first);
            Assert.Single(second.LayoutRoots);
            LayoutEngine.RunLayoutPass(second);
            Assert.Empty(second.LayoutRoots);
            Assert.True(IsLayoutClean(tree, box));
        });

    /// <summary>
    /// A subtree put under another window's root takes the work that waits for it along: a layout request, a kept content, and a paint
    /// update; the window it left no longer lays it out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows. The first one's root holds a box of 200 x 100 with a leaf whose content is 40 x 10; the second's holds
    ///   nothing. Both are laid out, and their paint updates taken.
    ///
    /// Steps:
    /// - Make the leaf's content 60 x 10 and invalidate it as a text change; take the box out of the first root and append it to the
    ///   second. Lay out the first window, then the second.
    ///
    /// Expected:
    /// - Before the passes, the first window keeps no snapshot, and the second has the leaf's snapshot, its request, and its paint update.
    /// - The first window's pass runs the first root alone. After the second's, the leaf is 60 wide, both are clean, and the second keeps
    ///   no snapshot.
    /// </remarks>
    [Fact]
    public void MovedSubtree_TakesItsWorkToTheOtherWindow() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            NodeHandle firstRoot = tree.CreateNode(new LayoutStyle());
            NodeHandle box = Box(tree, firstRoot, Fixed(200, 100) with { Algorithm = LayoutAlgorithm.Flex.Row });
            var content = new Size(40, 10);
            NodeHandle leaf = tree.CreateNode(
                new LayoutStyle(),
                (_, _) => MeasureResult.Of(content.Width, content.Height),
                _ => new IntrinsicWidths(content.Width, content.Width, DependsOnHeight: false)
            );
            tree.AppendChild(box, leaf);
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            LayOut(first, firstRoot);
            LayOut(second, secondRoot);
            Clean(first);
            Clean(second);

            content = new Size(60, 10);
            Invalidation.Invalidate(tree, leaf, ChangeKind.TextContent);
            Assert.Single(first.ContentSnapshots);
            tree.DetachAfter(firstRoot, default, box);
            tree.GiveToWindow(box, second);
            tree.AppendChild(secondRoot, box);

            Assert.Empty(first.ContentSnapshots);
            Assert.Equal(leaf, Assert.Single(second.ContentSnapshots).Node);
            Assert.Contains(second.LayoutRoots, request => request.Node == leaf);
            Assert.Contains(leaf, second.PaintUpdates);

            var ran = new List<NodeHandle>();
            tree.LayoutRunHook = ran.Add;
            LayoutEngine.RunLayoutPass(first);
            Assert.All(ran, node => Assert.Equal(firstRoot, node));
            Assert.NotEmpty(second.LayoutRoots);

            LayoutEngine.RunLayoutPass(second);
            Assert.Equal(60, tree.GetRect(leaf).Width);
            Assert.True(IsLayoutClean(tree, firstRoot));
            Assert.True(IsLayoutClean(tree, secondRoot));
            Assert.Empty(second.ContentSnapshots);
        });

    /// <summary>
    /// A node hidden or removed takes the focus of its own window, and a removed node leaves no request in any window.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows, each with a root and a focusable box in it that has its window's focus. Both are laid out.
    ///
    /// Steps:
    /// - Hide the second window's box. Focus it again after it is shown; change the size of both boxes; remove the second's.
    ///
    /// Expected:
    /// - Each time, the second window's focus alone is gone.
    /// - After the removal, no window's requests name the removed node, and both passes run.
    /// </remarks>
    [Fact]
    public void Focus_IsTheWindowsOwn() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            NodeHandle firstRoot = tree.CreateNode(new LayoutStyle());
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            NodeHandle firstBox = Box(tree, firstRoot, Fixed(200, 100));
            NodeHandle secondBox = Box(tree, secondRoot, Fixed(200, 100));
            LayOut(first, firstRoot);
            LayOut(second, secondRoot);
            tree.SetFocusable(firstBox, true);
            tree.SetFocusable(secondBox, true);
            Assert.True(first.Focus.Focus(firstBox));
            Assert.True(second.Focus.Focus(secondBox));

            tree.SetVisibility(secondBox, Visibility.Hidden);
            Assert.Equal((firstBox, default), (first.Focus.Focused, second.Focus.Focused));

            tree.SetVisibility(secondBox, Visibility.Visible);
            Assert.True(second.Focus.Focus(secondBox));
            Invalidation.Invalidate(tree, firstBox, ChangeKind.Size);
            Invalidation.Invalidate(tree, secondBox, ChangeKind.Size);
            tree.Remove(secondBox);

            Assert.Equal((firstBox, default), (first.Focus.Focused, second.Focus.Focused));
            Assert.All(first.LayoutRoots.Concat(second.LayoutRoots), request => Assert.True(tree.Nodes.IsAlive(request.Node)));
            LayoutEngine.RunLayoutPass(first);
            LayoutEngine.RunLayoutPass(second);
            Assert.Empty(first.LayoutRoots);
            Assert.Empty(second.LayoutRoots);
        });

    /// <summary>
    /// The node the accessibility tree of a window keeps for a hidden node is dropped when another window takes the node, and a node
    /// taken while it is shown is not kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows, each with a root. The first's holds two boxes named "a" and "b"; its accessibility tree is made.
    ///
    /// Steps:
    /// - Hide "a"; update the first's accessibility tree. Move both boxes to the second window; update the first's again.
    ///
    /// Expected:
    /// - One node is kept after "a" is hidden; none after the move, before the update and after it.
    /// </remarks>
    [Fact]
    public void MovedNode_IsNotKeptByTheAccessibilityOfTheWindowItLeft() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            NodeHandle firstRoot = tree.CreateNode(new LayoutStyle());
            NodeHandle a = Box(tree, firstRoot, Fixed(20, 10));
            NodeHandle b = Box(tree, firstRoot, Fixed(20, 10));
            tree.SetAccessibility(a, new AccessibilityInfo { Role = SemanticsRole.Button, Name = "a" });
            tree.SetAccessibility(b, new AccessibilityInfo { Role = SemanticsRole.Button, Name = "b" });
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            LayOut(first, firstRoot);
            LayOut(second, secondRoot);
            first.Accessibility.Start();
            Assert.NotNull(first.Accessibility.Find(b));

            tree.SetVisibility(a, Visibility.Hidden);
            first.UpdateAccessibility();
            Assert.Equal(1, first.Accessibility.HiddenCount);

            tree.DetachAfter(firstRoot, a, b);
            tree.DetachAfter(firstRoot, default, a);
            tree.GiveToWindow(a, second);
            tree.AppendChild(secondRoot, a);
            tree.GiveToWindow(b, second);
            tree.AppendChild(secondRoot, b);
            Assert.Equal(0, first.Accessibility.HiddenCount);

            LayoutEngine.RunLayoutPass(first);
            first.UpdateAccessibility();
            Assert.Equal(0, first.Accessibility.HiddenCount);
            Assert.Null(first.Accessibility.Find(b));
        });

    /// <summary>
    /// What a frame writes and tells after its layout is the window's own: another window's scroll range, size, and watcher wait for that
    /// window's frame.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows. Each has a root with a scroll container of 100 x 50 that holds a box of 100 x 80, and the container has a
    ///   scroll state, a size state, and a watcher.
    ///
    /// Steps:
    /// - Lay out both windows. Write and tell for the second window, then for the first.
    ///
    /// Expected:
    /// - After the second's, its range is 30, its size is 100 x 50, and its watcher was told once; the first's are 0, 0 x 0, and not told.
    /// - After the first's, both have the same.
    /// </remarks>
    [Fact]
    public void AfterLayout_RunsTheWindowsOwnNodesAlone() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            var a = new Watched(first);
            var b = new Watched(second);

            Publish(second);
            Assert.Equal((0f, new Size(0, 0), 0), a.Values);
            Assert.Equal((30f, new Size(100, 50), 1), b.Values);

            Publish(first);
            Assert.Equal((30f, new Size(100, 50), 1), a.Values);
            Assert.Equal((30f, new Size(100, 50), 1), b.Values);
        });

    /// <summary>
    /// A subtree put under another window's root takes its states and its watcher along, and a node freed there is forgotten there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows. The first has the container of <see cref="AfterLayout_RunsTheWindowsOwnNodesAlone"/>, laid out and written.
    ///
    /// Steps:
    /// - Move the container to the second window's root and make its box 100 x 90. Lay out and write the first, then the second. Remove the
    ///   container.
    ///
    /// Expected:
    /// - The tree finds the same states by the node all along.
    /// - The first's frame leaves the range at 30 and tells no watcher; the second's makes it 40 and tells it.
    /// - After the removal, neither window has an entry, and the scroll state is attached to no tree.
    /// </remarks>
    [Fact]
    public void MovedSubtree_TakesItsStatesToTheOtherWindow() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            var watched = new Watched(first);
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            LayOut(second, secondRoot);
            Publish(first);

            tree.DetachAfter(watched.Root, default, watched.Container);
            tree.GiveToWindow(watched.Container, second);
            tree.AppendChild(secondRoot, watched.Container);
            tree.SetStyle(watched.Content, Fixed(100, 90));
            Assert.Same(watched.Scroll, tree.ScrollStateOf(watched.Container));
            Assert.Same(watched.Size, tree.LayoutSizeStateOf(watched.Container));

            LayoutEngine.RunLayoutPass(first);
            Publish(first);
            Assert.Equal((30f, new Size(100, 50), 1), watched.Values);

            LayoutEngine.RunLayoutPass(second);
            Publish(second);
            Assert.Equal((40f, new Size(100, 50), 2), watched.Values);

            tree.Remove(watched.Container);
            Assert.Null(watched.Scroll.Tree);
            foreach (UiWindow window in (UiWindow[])[first, second])
            {
                Assert.Empty(window.Rows.ScrollStates);
                Assert.Empty(window.Rows.LayoutSizeStates);
                Assert.Empty(window.Rows.Watchers);
            }
        });

    /// <summary>
    /// A strip of spans put under another window's root is that window's: its frames write the strip's place and let go of the items it
    /// keeps, and a strip whose node is freed there is forgotten there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows, each laid out. The first's root has two strips of spans, both keeping an item outside their range.
    ///
    /// Steps:
    /// - Move the first strip to the second window's root. End a pointer's capture in the second window. Let go of the second strip's item,
    ///   and end a capture in the first window. Remove the moved strip, and end its scope.
    ///
    /// Expected:
    /// - Each window has its own strip, and keeps it. The capture's end asks the second window for a frame, and not the first; with nothing
    ///   kept in the first, its own asks for none.
    /// - After the removal the second window has no strip, and the end of the scope finds none.
    /// </remarks>
    [Fact]
    public void MovedStripOfSpans_IsTheOtherWindows() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            NodeHandle firstRoot = tree.CreateNode(new LayoutStyle());
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            var moved = new SpansHost(tree, Box(tree, firstRoot, Fixed(100, 20)), new VirtualListState());
            var stays = new SpansHost(tree, Box(tree, firstRoot, Fixed(100, 20)), new VirtualListState());
            LayOut(first, firstRoot);
            LayOut(second, secondRoot);
            foreach (SpansHost spans in (SpansHost[])[moved, stays])
            {
                tree.AddSpans(spans);
                tree.KeepsSpans(spans, true);
            }

            tree.DetachAfter(firstRoot, default, moved.Node);
            tree.GiveToWindow(moved.Node, second);
            tree.AppendChild(secondRoot, moved.Node);
            Assert.Same(stays, Assert.Single(first.Rows.Spans.Values));
            Assert.Same(stays, Assert.Single(first.Rows.KeepingSpans));
            Assert.Same(moved, Assert.Single(second.Rows.Spans.Values));
            Assert.Same(moved, Assert.Single(second.Rows.KeepingSpans));

            (int inFirst, int inSecond) = (0, 0);
            first.FrameNeeded = () => inFirst++;
            second.FrameNeeded = () => inSecond++;
            first.ClearFrameRequest();
            second.ClearFrameRequest();
            UiTree.NotePointerLetGo(second);
            Assert.Equal((0, 1), (inFirst, inSecond));

            tree.KeepsSpans(stays, false);
            UiTree.NotePointerLetGo(first);
            Assert.Equal((0, 1), (inFirst, inSecond));
            Assert.Same(stays, Assert.Single(first.Rows.Spans.Values));

            tree.Remove(moved.Node);
            tree.RemoveSpans(moved);
            Assert.Empty(second.Rows.Spans);
            Assert.Empty(second.Rows.KeepingSpans);
        });

    /// <summary>
    /// The materialization stage makes the rows of the window's own lists: a list in another window makes none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two windows, each laid out. A virtualized list of 100 rows, 20 high each, in a box of 100 x 60, put under the second
    ///   window's root and laid out.
    ///
    /// Steps:
    /// - Run the stage for the first window, then for the second.
    ///
    /// Expected:
    /// - The first makes no row. The second makes some.
    /// </remarks>
    [Fact]
    public void Materialize_MakesTheRowsOfTheWindowsOwnLists() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            UiWindow first = tree.MainWindow;
            var second = new UiWindow(tree);
            NodeHandle secondRoot = tree.CreateNode(second, new LayoutStyle());
            LayOut(first, tree.CreateNode(new LayoutStyle()));
            LayOut(second, secondRoot);
            int made = 0;
            UiWindow.Current = second;
            ScopeHandle scope;
            try
            {
                scope = Scope.Create(() =>
                {
                    Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, 100)]);
                    Element list = Elements
                        .Box()
                        .Overflow(Overflow.Visible, Overflow.Scroll)
                        .Width(100)
                        .Height(60)
                        .VirtualFor(
                            items,
                            static i => i,
                            _ =>
                            {
                                made++;
                                return Elements.Box().Height(20);
                            },
                            new VirtualListState(),
                            new VirtualOptions()
                        );
                    tree.AppendChild(secondRoot, list.Node);
                });
            }
            finally
            {
                UiWindow.Current = null;
            }

            LayoutEngine.RunLayoutPass(second);
            made = 0;
            _ = tree.Materialize(first, 0);
            Assert.Equal(0, made);

            _ = tree.Materialize(second, 0);
            Assert.NotEqual(0, made);
            Scope.Dispose(scope);
        });

    // What a frame writes and tells after its layout.
    private static void Publish(UiWindow window)
    {
        window.Tree.PublishLayoutValues(window);
        window.Tree.PublishOverflow(window);
        UiTree.TellWatchersAfterLayout(window);
    }

    private static void LayOut(UiWindow window, NodeHandle root)
    {
        Invalidation.NotifyWindowResized(window, root, new Size(400, 300));
        LayoutEngine.RunLayoutPass(window);
    }

    // What a frame does with the paint updates, and with the frame asked for.
    private static void Clean(UiWindow window, bool layout = true)
    {
        foreach (NodeHandle node in window.TakePaintUpdates())
        {
            window.Tree.Nodes.GetRef(node).Dirty.SelfDirty &= DirtyFlags.Layout;
        }

        window.ClearFrameRequest();
        if (layout)
        {
            Assert.Empty(window.LayoutRoots);
        }
    }

    // A root with a scroll container that has the states and the watcher a frame runs after its layout.
    private sealed class Watched : INodeWatcher
    {
        private int _told;

        public Watched(UiWindow window)
        {
            UiTree tree = window.Tree;
            Root = tree.CreateNode(window, new LayoutStyle());
            Container = Box(tree, Root, Fixed(100, 50) with { OverflowY = Overflow.Scroll });
            Content = Box(tree, Container, Fixed(100, 80));
            tree.SetScrollState(Container, Scroll);
            tree.SetLayoutSizeState(Container, Size);
            tree.SetNodeWatcher(Container, this);
            LayOut(window, Root);
        }

        public NodeHandle Root { get; }

        public NodeHandle Container { get; }

        public NodeHandle Content { get; }

        public ScrollState Scroll { get; } = new();

        public LayoutSizeState Size { get; } = new();

        public (float Range, Size Size, int Told) Values => (Scroll.MaxOffsetValue.Y, Size.Size.Get(), _told);

        public void AfterLayout() => _told++;

        public void DisabledChanged() { }
    }
}
