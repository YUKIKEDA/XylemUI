namespace XylemUI.Tests;

// Row Q24 (Issue #1239): an inert subtree, the root of a popup that leaves (design §7.3), is marked on the node itself, so that marking
// a node with no input part makes none.
public sealed partial class KeyFocusTests
{
    /// <summary>
    /// Marking a node with no input part inert allocates nothing and makes no input part.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A started scene with two boxes and no input of their own, the first marked inert and back once to warm the path.
    ///
    /// Steps:
    /// - Read the thread's allocated bytes; mark the second box inert; read them again.
    ///
    /// Expected:
    /// - 0 bytes; the second box has no input part, and it is inert.
    /// </remarks>
    [Fact]
    public void SetInert_OnANodeWithNoInput_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle warm = scene.Place(scene.Root, 0, 0, 50, 50);
            NodeHandle box = scene.Place(scene.Root, 60, 0, 50, 50);
            scene.Start();
            scene.Tree.SetInert(warm, inert: true);
            scene.Tree.SetInert(warm, inert: false);

            long before = GC.GetAllocatedBytesForCurrentThread();
            scene.Tree.SetInert(box, inert: true);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Equal(0, bytes);
            Assert.Null(scene.Tree.Nodes.GetRef(box).Input);
            Assert.True(scene.Tree.Nodes.GetRef(box).IsInert);
        });

    /// <summary>
    /// A subtree under an inert node with no input part takes neither the focus nor a press, and takes both again once the mark goes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A started scene: a box with no input of its own at (0, 0, 100, 100) holding a focusable child at (10, 10, 50, 50) that counts
    ///   the downs it gets; the box marked inert and drawn.
    ///
    /// Steps:
    /// - Focus the child; press and release at (30, 30). Take the mark off and draw; press and release at (30, 30).
    ///
    /// Expected:
    /// - While inert, the focus call fails, and the press reaches no handler of the child and focuses nothing (the child writes no hit
    ///   region); after, the press reaches the child once and focuses it.
    /// </remarks>
    [Fact]
    public void InertNode_WithNoInput_KeepsTheFocusAndThePressFromItsSubtree() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 0, 0, 100, 100);
            NodeHandle child = scene.Focusable(box, 10, 10, 50, 50);
            int downs = 0;
            scene.Tree.AddPointerHandler(child, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => downs++);
            scene.Start();
            scene.Tree.SetInert(box, inert: true);
            scene.Draw();

            bool focused = scene.Tree.Focus.Focus(child);
            scene.Press(30, 30);
            scene.Release(30, 30);
            NodeHandle afterInertPress = scene.Tree.Focus.Focused;
            int inertDowns = downs;
            scene.Tree.SetInert(box, inert: false);
            scene.Draw();
            scene.Press(30, 30);
            scene.Release(30, 30);

            Assert.False(focused);
            Assert.Equal((0, 1), (inertDowns, downs));
            Assert.NotEqual(child, afterInertPress);
            Assert.Null(scene.Tree.Nodes.GetRef(box).Input);
            Assert.Equal(child, scene.Tree.Focus.Focused);
        });

    /// <summary>
    /// The inert mark is a bit of its own in the node's flags byte: the other flags in the byte neither read as it nor change with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A started scene with a box (attached) whose routes are watched.
    ///
    /// Steps:
    /// - Read the box's flags; mark it inert and read them; take the mark off and read them.
    ///
    /// Expected:
    /// - Attached, watched, not inert; attached, watched, inert; attached, watched, not inert.
    /// </remarks>
    [Fact]
    public void InertMark_IsABitOfItsOwn() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 0, 0, 50, 50);
            scene.Start();
            scene.Tree.Nodes.GetRef(box).RouteWatched = true;
            var seen = new List<(bool, bool, bool)>();

            void Read()
            {
                ref UiNode n = ref scene.Tree.Nodes.GetRef(box);
                seen.Add((n.IsAttached, n.RouteWatched, n.IsInert));
            }

            Read();
            scene.Tree.SetInert(box, inert: true);
            Read();
            scene.Tree.SetInert(box, inert: false);
            Read();

            Assert.Equal([(true, true, false), (true, true, true), (true, true, false)], seen);
        });
}
