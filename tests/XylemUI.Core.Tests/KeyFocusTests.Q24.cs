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
    /// - A started scene with a box and no input of its own, marked inert and back once to warm the path.
    ///
    /// Steps:
    /// - 100 times: place a new box and draw, which is not measured; mark it inert, counting the bytes the thread allocates.
    ///
    /// Expected:
    /// - 0 bytes; the last box has no input part, and it is inert.
    /// </remarks>
    [Fact]
    public void SetInert_OnANodeWithNoInput_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle warm = scene.Place(scene.Root, 0, 0, 50, 50);
            scene.Start();
            scene.Tree.SetInert(warm, inert: true);
            scene.Tree.SetInert(warm, inert: false);

            NodeHandle box = default;
            _ = PerformanceAssert.DoesNotAllocate(
                100,
                _ =>
                {
                    // The frame takes the marks of the run before: with none, their list would grow with the boxes.
                    box = scene.Place(scene.Root, 60, 0, 50, 50);
                    scene.Draw();
                },
                _ => scene.Tree.SetInert(box, inert: true)
            );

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

            bool focused = scene.Tree.MainWindow.Focus.Focus(child);
            scene.Press(30, 30);
            scene.Release(30, 30);
            NodeHandle afterInertPress = scene.Tree.MainWindow.Focus.Focused;
            int inertDowns = downs;
            scene.Tree.SetInert(box, inert: false);
            scene.Draw();
            scene.Press(30, 30);
            scene.Release(30, 30);

            Assert.False(focused);
            Assert.Equal((0, 1), (inertDowns, downs));
            Assert.NotEqual(child, afterInertPress);
            Assert.Null(scene.Tree.Nodes.GetRef(box).Input);
            Assert.Equal(child, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// An inert node that has an input part, with pointer handlers, takes no press whatever its own hit-test mark: the inert mark is
    /// not the hit-test mark, and is read when the node has an input part too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A started scene: a box at (0, 0, 100, 100) that counts the downs it gets (so it has an input part), marked inert and drawn.
    ///
    /// Steps:
    /// - Press and release at (30, 30). Make the box invisible to hit tests and visible again; draw; press and release. Take the
    ///   inert mark off; draw; press and release.
    ///
    /// Expected:
    /// - No down while inert, before and after the hit-test mark went on and off; one down after the inert mark goes.
    /// </remarks>
    [Fact]
    public void InertNode_WithAnInputPart_TakesNoPressWhateverItsHitTestMark() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 0, 0, 100, 100);
            int downs = 0;
            scene.Tree.AddPointerHandler(box, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => downs++);
            scene.Start();
            scene.Tree.SetInert(box, inert: true);
            scene.Draw();
            bool hasInput = scene.Tree.Nodes.GetRef(box).Input is not null;

            scene.Press(30, 30);
            scene.Release(30, 30);
            int first = downs;
            scene.Tree.SetHitTestVisible(box, visible: false);
            scene.Tree.SetHitTestVisible(box, visible: true);
            scene.Draw();
            scene.Press(30, 30);
            scene.Release(30, 30);
            int second = downs;
            scene.Tree.SetInert(box, inert: false);
            scene.Draw();
            scene.Press(30, 30);
            scene.Release(30, 30);

            Assert.True(hasInput);
            Assert.Equal((0, 0, 1), (first, second, downs));
        });

    /// <summary>
    /// A popup that leaves with a motion goes through the overlay host's start of the close: its root, which has no input part, is
    /// marked inert on the node and still has none, and the content takes neither the focus nor a press while it leaves.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A started scene with an anchor of 10 x 10 whose popup (a fade of 10 s) holds a focusable box of 50 x 20 that counts its downs;
    ///   the popup opened at once (motion reduced) and drawn, and the reduction taken off.
    ///
    /// Steps:
    /// - Read the popup's root (the top of the content's parents) and whether it has an input part. Close the popup; run the frame;
    ///   focus the box; press and release at the box's place.
    ///
    /// Expected:
    /// - The root has no input part before the close, and after it is inert with still none; the focus call fails, and the box gets
    ///   no down.
    /// </remarks>
    [Fact]
    public void LeavingPopup_RootWithNoInput_IsInertWithoutAnInputPart() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            Signal<bool> open = Signal.Create(false);
            Element content = default;
            int downs = 0;

            Element MakeContent()
            {
                content = Elements.Box().Width(50).Height(20).Focusable();
                return content.On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => downs++);
            }

            UiTree.Current = scene.Tree;
            ScopeHandle scope;
            try
            {
                scope = Scope.Create(() =>
                {
                    var options = new PopupOptions { Motion = ShowMotion.Fade(TimeSpan.FromSeconds(10)) };
                    Element anchor = Elements.Box().Width(10).Height(10).Popup(open, MakeContent, options);
                    scene.Tree.AppendChild(scene.Root, anchor.Node);
                });
            }
            finally
            {
                UiTree.Current = null;
            }

            // The popup arrives at once and leaves with the motion: the scene's clock is the real one, and a fade still coming in when
            // the close starts would leave in the part of 10 s it came in.
            scene.Start();
            scene.Tree.MainWindow.Animations.ReduceMotion = true;
            open.Set(true);
            scene.Draw();
            scene.Tree.MainWindow.Animations.ReduceMotion = false;
            NodeHandle root = content.Node;
            while (!scene.Tree.Nodes.GetRef(root).Parent.IsNone)
            {
                root = scene.Tree.Nodes.GetRef(root).Parent;
            }

            bool inputBefore = scene.Tree.Nodes.GetRef(root).Input is not null;
            Rect place = scene.Frames.WindowBox(content.Node);
            open.Set(false);
            scene.Draw();
            bool focused = scene.Tree.MainWindow.Focus.Focus(content.Node);
            scene.Press((int)place.X + 5, (int)place.Y + 5);
            scene.Release((int)place.X + 5, (int)place.Y + 5);

            Assert.False(inputBefore);
            Assert.True(scene.Tree.Nodes.GetRef(root).IsInert);
            Assert.Null(scene.Tree.Nodes.GetRef(root).Input);
            Assert.False(focused);
            Assert.Equal(0, downs);
            Scope.Dispose(scope);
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
