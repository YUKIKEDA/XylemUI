using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The watchers of nodes (UiTree.SetNodeWatcher, row B2a, design §13.1, "The selection group", "What Core adds"): a part that is told
// after each layout pass and after each change of a disabled state, as a slider places its thumbs and ends its drag.
[Collection(UiThreadGroup.Name)]
public sealed class NodeWatcherTests(UiThreadFixture ui)
{
    /// <summary>
    /// A watcher is told after each layout, in a tree with no scroll state, and reads its node's new box there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A column root with a 100 × 20 box that a watcher watches; no node scrolls.
    ///
    /// Steps:
    /// - Lay the tree out and tell the watchers; make the box 150 wide, lay out, and tell them again.
    ///
    /// Expected:
    /// - The watcher was told twice and read the widths 100 and 150.
    /// </remarks>
    [Fact]
    public void AfterLayout_IsToldWithNoScrollState() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle box = Box(tree, root, Fixed(100, 20));
            var watcher = new Watcher(tree, box);
            tree.SetNodeWatcher(box, watcher);

            LayOut(tree, root, 400, 300);
            tree.TellWatchersAfterLayout();
            tree.SetStyle(box, Fixed(150, 20));
            LayoutEngine.RunLayoutPass(tree);
            tree.TellWatchersAfterLayout();

            Assert.Equal([100f, 150f], watcher.Widths);
        });

    /// <summary>
    /// A watcher stops being told when it is taken away, and when its node is freed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root with two boxes, each with a watcher.
    ///
    /// Steps:
    /// - Take the first's watcher away with null; remove the second box from the tree; lay out, tell the watchers, and disable the
    ///   root.
    ///
    /// Expected:
    /// - Neither watcher was told.
    /// </remarks>
    [Fact]
    public void Watcher_TakenAwayOrFreed_IsNotTold() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle first = Box(tree, root, Fixed(10, 10));
            NodeHandle second = Box(tree, root, Fixed(10, 10));
            var one = new Watcher(tree, first);
            var two = new Watcher(tree, second);
            tree.SetNodeWatcher(first, one);
            tree.SetNodeWatcher(second, two);

            tree.SetNodeWatcher(first, null);
            tree.Remove(second);
            LayOut(tree, root, 100, 100);
            tree.TellWatchersAfterLayout();
            tree.SetDisabled(root, true);

            Assert.Equal((0, 0, 0, 0), (one.Widths.Count, one.Disabled.Count, two.Widths.Count, two.Disabled.Count));
        });

    /// <summary>
    /// A watcher is told when an ancestor's disabled state changes its node's, after the node's state is written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root holding a box holding a watched leaf.
    ///
    /// Steps:
    /// - Disable the box, then enable it.
    ///
    /// Expected:
    /// - The watcher was told twice, and read its node disabled, then enabled.
    /// </remarks>
    [Fact]
    public void DisabledChanged_IsToldOfAnInheritedState() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle box = Box(tree, root, Column());
            NodeHandle leaf = Box(tree, box, Fixed(10, 10));
            var watcher = new Watcher(tree, leaf);
            tree.SetNodeWatcher(leaf, watcher);

            tree.SetDisabled(box, true);
            tree.SetDisabled(box, false);

            Assert.Equal([true, false], watcher.Disabled);
        });

    /// <summary>
    /// A watcher that disables another node while it is told (an app's end of a change that disables a button) tells the watchers
    /// again inside, and the outer run goes on to its end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A root with two watched boxes and a third box; the first box's watcher disables the third box the first time it is told.
    ///
    /// Steps:
    /// - Disable the root.
    ///
    /// Expected:
    /// - No exception; each watcher was told twice (the outer run and the inner one); the third box is disabled.
    /// </remarks>
    [Fact]
    public void DisabledChanged_ThatDisablesAnotherNode_RunsAgainInside() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle root = tree.CreateNode(Column());
            NodeHandle first = Box(tree, root, Fixed(10, 10));
            NodeHandle second = Box(tree, root, Fixed(10, 10));
            NodeHandle third = Box(tree, root, Fixed(10, 10));
            var one = new Watcher(tree, first) { OnDisabled = () => tree.SetDisabled(third, true) };
            var two = new Watcher(tree, second);
            tree.SetNodeWatcher(first, one);
            tree.SetNodeWatcher(second, two);

            tree.SetDisabled(root, true);

            Assert.Equal((2, 2), (one.Disabled.Count, two.Disabled.Count));
            Assert.True((tree.Nodes.GetRef(third).Pseudo & PseudoState.Disabled) != 0);
        });

    /// <summary>
    /// A node has one watcher at most: setting the same one again is nothing, another throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a watcher.
    ///
    /// Steps:
    /// - Set the same watcher again; set another.
    ///
    /// Expected:
    /// - No exception, then InvalidOperationException.
    /// </remarks>
    [Fact]
    public void SecondWatcher_Throws() =>
        ui.Invoke(() =>
        {
            var tree = new UiTree();
            NodeHandle box = tree.CreateNode(Fixed(10, 10));
            var watcher = new Watcher(tree, box);
            tree.SetNodeWatcher(box, watcher);

            tree.SetNodeWatcher(box, watcher);

            _ = Assert.Throws<InvalidOperationException>(() => tree.SetNodeWatcher(box, new Watcher(tree, box)));
        });

    // Records what it was told: its node's width after each layout, and its node's disabled state after each change.
    private sealed class Watcher(UiTree tree, NodeHandle node) : INodeWatcher
    {
        private bool _done;

        public List<float> Widths { get; } = [];

        public List<bool> Disabled { get; } = [];

        public Action? OnDisabled { get; init; }

        public void AfterLayout() => Widths.Add(tree.Nodes.GetRef(node).Layout.Rect.Width);

        public void DisabledChanged()
        {
            Disabled.Add((tree.Nodes.GetRef(node).Pseudo & PseudoState.Disabled) != 0);
            if (OnDisabled is { } action && !_done)
            {
                _done = true;
                action();
            }
        }
    }
}
