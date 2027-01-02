using XylemUI.Text;
using static XylemUI.Tests.FrameDoubles;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// The looks a node takes from the states of its nearest ancestor marked with a key (row P02d5, design §2.13, "親の状態に従う子の見た目"):
// the pointer goes into the window's input, and the child's resolved color is read from the display list.
[Collection(UiThreadGroup.Name)]
public sealed class StateGroupTests(UiThreadFixture ui)
{
    private static readonly Color Gray = Color.FromRgb(0x808080);
    private static readonly Color Red = Color.FromRgb(0xCC3333);
    private static readonly Color Green = Color.FromRgb(0x33CC33);
    private static readonly Color Blue = Color.FromRgb(0x3333CC);

    // The nine states a group passes on, in the order their looks lie over each other (design §2.13, question 5).
    private static readonly PseudoState[] Order =
    [
        PseudoState.Checked,
        PseudoState.Selected,
        PseudoState.Hovered,
        PseudoState.Pressed,
        PseudoState.Open,
        PseudoState.DragOver,
        PseudoState.FocusWithin,
        PseudoState.Focused,
        PseudoState.FocusVisible,
    ];

    /// <summary>
    /// The nine states in the order of their looks, for the theories.
    /// </summary>
    public static TheoryData<int> OrderIndexes => [0, 1, 2, 3, 4, 5, 6, 7, 8];

    /// <summary>
    /// A marked node with no handler writes a hit region, so that the pointer over its padding hovers it, and a node three levels
    /// below takes its hovered look from it; the look leaves with the hover.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark (0, 0, 100 x 100) with no handler and no look of its own; inside it a box (40, 40, 50 x 50), a box (0, 0, 40 x 40)
    ///   in it, and a leaf (0, 0, 20 x 20) in that, gray, with a group hovered look of red for the mark's key.
    ///
    /// Steps:
    /// - Draw; move to (10, 10), over the mark's padding, and draw; move to (150, 50), outside it, and draw.
    ///
    /// Expected:
    /// - The mark is hovered over its padding and is the one node in the paint updates; the leaf is gray, red, gray; after the
    ///   leave the mark is in the paint updates again.
    /// </remarks>
    [Fact]
    public void Depth_ALeafThreeLevelsDown_TakesTheMarksHover_AndLosesItOnTheLeave() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle a = scene.Place(mark, 40, 40, 50, 50);
            NodeHandle b = scene.Place(a, 0, 0, 40, 40);
            NodeHandle leaf = scene.Leaf(b, 0, 0, key, PseudoState.Hovered, Red);
            scene.Draw();
            var colors = new List<Color> { scene.ColorAt(40, 40) };

            scene.Move(10, 10);
            Assert.True(scene.Has(mark, PseudoState.Hovered));
            Assert.Equal([mark], scene.Tree.MainWindow.PaintUpdates);
            scene.Draw();
            colors.Add(scene.ColorAt(40, 40));
            scene.Move(150, 50);
            Assert.Equal([mark], scene.Tree.MainWindow.PaintUpdates);
            scene.Draw();
            colors.Add(scene.ColorAt(40, 40));

            Assert.Equal([Gray, Red, Gray], colors);
            Assert.False(scene.Has(leaf, PseudoState.Hovered));
        });

    /// <summary>
    /// A leaf reads the nearest ancestor with its key: an inner mark of the same key hides the outer one, and a mark of another key
    /// between them is passed over.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An outer mark of key k (0, 0, 120 x 100); inside it an inner mark of k (60, 0, 60 x 60), and in that a mark of another key
    ///   (0, 0, 60 x 60) holding a gray leaf (20, 20, 20 x 20) with a group hovered look of red for k.
    ///
    /// Steps:
    /// - Move to (10, 80), over the outer mark alone, and draw; move to (70, 50), over the inner one and the other key's mark, and
    ///   draw. Take the outer mark away and set it again.
    ///
    /// Expected:
    /// - Gray while the outer mark alone is hovered; red when the inner one is. The inner mark counts the leaf, the outer one
    ///   nothing, and still so after the outer mark is taken away and set again, whose count stops at the inner mark.
    /// </remarks>
    [Fact]
    public void Nearest_AnInnerMarkOfTheSameKey_HidesTheOuterOne_AndAnotherKeyIsPassedOver() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle outer = scene.Place(scene.Root, 0, 0, 120, 100);
            scene.Tree.SetStateGroup(outer, key);
            NodeHandle inner = scene.Place(outer, 60, 0, 60, 60);
            scene.Tree.SetStateGroup(inner, key);
            NodeHandle other = scene.Place(inner, 0, 0, 60, 60);
            scene.Tree.SetStateGroup(other, new StateGroup());
            _ = scene.Leaf(other, 20, 20, key, PseudoState.Hovered, Red);
            scene.Draw();

            scene.Move(10, 80);
            scene.Draw();
            Color outerOnly = scene.ColorAt(80, 20);
            scene.Move(70, 50);
            scene.Draw();
            Color innerToo = scene.ColorAt(80, 20);

            (int, int) counted = (scene.Dependents(outer), scene.Dependents(inner));
            scene.Tree.SetStateGroup(outer, null);
            scene.Tree.SetStateGroup(outer, key);

            Assert.Equal((Gray, Red), (outerOnly, innerToo));
            Assert.Equal((0, 1), counted);
            Assert.Equal((0, 1), (scene.Dependents(outer), scene.Dependents(inner)));
        });

    /// <summary>
    /// A node's own mark is not read: a marked node with a group look of its own key takes the look of the nearest marked ancestor
    /// alone, and with none takes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A gray mark of key k (0, 0, 20 x 20) with a group hovered look of red for k, an own hovered look that changes nothing (an
    ///   opacity of 1), so that the hover draws it again, and no ancestor marked with k.
    ///
    /// Steps:
    /// - Move to (10, 10) and draw.
    ///
    /// Expected:
    /// - The mark is hovered, the hover asks for a frame, the mark is still gray, and its count is 0.
    /// </remarks>
    [Fact]
    public void OwnMark_IsNotRead() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Leaf(scene.Root, 0, 0, key, PseudoState.Hovered, Red);
            scene.Tree.SetStateGroup(mark, key);
            scene.Tree.SetHoveredStyle(mark, new PaintStyle { Opacity = 1 });
            scene.Draw();

            scene.Move(10, 10);
            bool asked = scene.Scheduler.Pending;
            scene.Draw();

            Assert.True(scene.Has(mark, PseudoState.Hovered));
            Assert.True(asked);
            Assert.Equal(Gray, scene.ColorAt(0, 0));
            Assert.Equal(0, scene.Dependents(mark));
        });

    /// <summary>
    /// Each group look lies just under the node's own look of the same state: the node's own look of a state wins over the group's of
    /// it, and the group's look of a state wins over the node's own look of the state before it in the order (design §2.13,
    /// question 5).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark (0, 0, 100 x 100) holding a gray leaf (10, 10, 20 x 20) with a group look of red for one state s and an own look of
    ///   blue for s; for s after the first, an own look of green for the state before s.
    ///
    /// Steps:
    /// - Put the mark in s and draw; put the leaf in s too and draw; for s after the first, take the leaf out of s, put it in the
    ///   state before s, and draw.
    ///
    /// Expected:
    /// - Red (the group's look), blue (the own look over it), and red again over the own look of the state before.
    /// </remarks>
    /// <param name="index">The index of s in the order.</param>
    [Theory]
    [MemberData(nameof(OrderIndexes))]
    public void Order_TheGroupLook_LiesJustUnderTheOwnLookOfTheSameState(int index) =>
        ui.Invoke(() =>
        {
            PseudoState state = Order[index];
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle leaf = scene.Leaf(mark, 10, 10, key, state, Red);
            Own(scene.Tree, leaf, state, Blue);
            if (index > 0)
            {
                Own(scene.Tree, leaf, Order[index - 1], Green);
            }

            scene.Draw();

            scene.Tree.SetPseudoState(mark, state, on: true);
            scene.Draw();
            var colors = new List<Color> { scene.ColorAt(10, 10) };
            scene.Tree.SetPseudoState(leaf, state, on: true);
            scene.Draw();
            colors.Add(scene.ColorAt(10, 10));
            if (index > 0)
            {
                scene.Tree.SetPseudoState(leaf, state, on: false);
                scene.Tree.SetPseudoState(leaf, Order[index - 1], on: true);
                scene.Draw();
                colors.Add(scene.ColorAt(10, 10));
            }

            Assert.Equal(index > 0 ? [Red, Blue, Red] : [Red, Blue], colors);
        });

    /// <summary>
    /// A group look's ring lies in the same order as its fill: the leaf's own focus-visible ring wins over the group's, and the
    /// group's ring is drawn after the children while the leaf itself is in no state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark (0, 0, 100 x 100) holding a leaf (10, 10, 20 x 20) with a group focus-visible look whose ring is 2 px red, and an own
    ///   focus-visible look whose ring is 1 px blue.
    ///
    /// Steps:
    /// - Draw; put the mark in focus visible and draw; put the leaf in it too and draw.
    ///
    /// Expected:
    /// - No ring; a 2 px red ring inside the leaf; a 1 px blue one.
    /// </remarks>
    [Fact]
    public void Ring_TheGroupLooksRing_LiesUnderTheOwnRing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle leaf = scene.Place(mark, 10, 10, 20, 20);
            scene.Tree.SetGroupStyle(leaf, key, PseudoState.FocusVisible, new PaintStyle { InnerRing = new InnerRing(Red, 2) });
            scene.Tree.SetFocusVisibleStyle(leaf, new PaintStyle { InnerRing = new InnerRing(Blue, 1) });
            scene.Draw();
            var rings = new List<(Color, float)?> { scene.RingAt(10, 10) };

            scene.Tree.SetPseudoState(mark, PseudoState.FocusVisible, on: true);
            scene.Draw();
            rings.Add(scene.RingAt(10, 10));
            scene.Tree.SetPseudoState(leaf, PseudoState.FocusVisible, on: true);
            scene.Draw();
            rings.Add(scene.RingAt(10, 10));

            Assert.Equal([null, (Red, 2f), (Blue, 1f)], rings);
        });

    /// <summary>
    /// The rings lie in the order of the fills (design §13.1, "The two remaining parts of focus-visible"): the node's own ring of a
    /// state wins over the group's ring of it, and the group's ring of a state wins over the node's own ring of the state before it
    /// in the order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark (0, 0, 100 x 100) holding a leaf (10, 10, 20 x 20) with a group look of one state s whose ring is 2 px red and an
    ///   own look of s whose ring is 1 px blue; for s after the first, an own look of the state before s whose ring is 3 px green.
    ///
    /// Steps:
    /// - Put the mark in s and draw; put the leaf in s too and draw; for s after the first, take the leaf out of s, put it in the
    ///   state before s, and draw.
    ///
    /// Expected:
    /// - The red ring (the group's), the blue one (the own ring over it), and the red one again over the own ring of the state
    ///   before.
    /// </remarks>
    /// <param name="index">The index of s in the order.</param>
    [Theory]
    [MemberData(nameof(OrderIndexes))]
    public void Ring_TheGroupRing_LiesJustUnderTheOwnRingOfTheSameState(int index) =>
        ui.Invoke(() =>
        {
            PseudoState state = Order[index];
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle leaf = scene.Place(mark, 10, 10, 20, 20);
            scene.Tree.SetGroupStyle(leaf, key, state, new PaintStyle { InnerRing = new InnerRing(Red, 2) });
            Own(scene.Tree, leaf, state, new PaintStyle { InnerRing = new InnerRing(Blue, 1) });
            if (index > 0)
            {
                Own(scene.Tree, leaf, Order[index - 1], new PaintStyle { InnerRing = new InnerRing(Green, 3) });
            }

            scene.Draw();

            scene.Tree.SetPseudoState(mark, state, on: true);
            scene.Draw();
            var rings = new List<(Color, float)?> { scene.RingAt(10, 10) };
            scene.Tree.SetPseudoState(leaf, state, on: true);
            scene.Draw();
            rings.Add(scene.RingAt(10, 10));
            if (index > 0)
            {
                scene.Tree.SetPseudoState(leaf, state, on: false);
                scene.Tree.SetPseudoState(leaf, Order[index - 1], on: true);
                scene.Draw();
                rings.Add(scene.RingAt(10, 10));
            }

            Assert.Equal(index > 0 ? [(Red, 2f), (Blue, 1f), (Red, 2f)] : [(Red, 2f), (Blue, 1f)], rings);
        });

    /// <summary>
    /// The own disabled look's ring lies over the focus rings, the last in the order (design §2.13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark (0, 0, 100 x 100) holding a leaf (10, 10, 20 x 20) with a group focus-visible look whose ring is 3 px green, an own
    ///   focus-visible look whose ring is 1 px blue, and an own disabled look whose ring is 2 px red.
    ///
    /// Steps:
    /// - Put the mark and the leaf in focus visible and draw; put the leaf in Disabled too and draw.
    ///
    /// Expected:
    /// - The blue ring; the red one.
    /// </remarks>
    [Fact]
    public void Ring_TheDisabledRing_LiesOverTheFocusRings() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle leaf = scene.Place(mark, 10, 10, 20, 20);
            scene.Tree.SetGroupStyle(leaf, key, PseudoState.FocusVisible, new PaintStyle { InnerRing = new InnerRing(Green, 3) });
            scene.Tree.SetFocusVisibleStyle(leaf, new PaintStyle { InnerRing = new InnerRing(Blue, 1) });
            scene.Tree.SetDisabledStyle(leaf, new PaintStyle { InnerRing = new InnerRing(Red, 2) });
            scene.Draw();

            scene.Tree.SetPseudoState(mark, PseudoState.FocusVisible, on: true);
            scene.Tree.SetPseudoState(leaf, PseudoState.FocusVisible, on: true);
            scene.Draw();
            (Color, float)? focused = scene.RingAt(10, 10);
            scene.Tree.SetPseudoState(leaf, PseudoState.Disabled, on: true);
            scene.Draw();

            Assert.Equal(((Color, float)?)(Blue, 1f), focused);
            Assert.Equal(((Color, float)?)(Red, 2f), scene.RingAt(10, 10));
        });

    /// <summary>
    /// A group does not pass on Disabled: the mark's disabled state marks nothing to be drawn again for its count, the leaf's group
    /// looks read the mark's other states alone, and the leaf's own disabled look lies over its group looks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark (0, 0, 100 x 100) holding a gray leaf (10, 10, 20 x 20) with a group focus-visible look of red and an own disabled
    ///   look of blue; drawn.
    ///
    /// Steps:
    /// - Set the mark's Disabled state alone (as its own mark would) and read the paint updates and the state the leaf reads; set the
    ///   mark's focus visible and draw; set the leaf's Disabled state and draw.
    ///
    /// Expected:
    /// - No paint update and no state passed after Disabled; red; blue.
    /// </remarks>
    [Fact]
    public void Disabled_IsNotPassedOn_AndTheOwnDisabledLookLiesOverTheGroupLooks() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle leaf = scene.Leaf(mark, 10, 10, key, PseudoState.FocusVisible, Red);
            scene.Tree.SetDisabledStyle(leaf, new PaintStyle { Background = Blue });
            scene.Draw();

            scene.Tree.SetPseudoState(mark, PseudoState.Disabled, on: true);
            List<NodeHandle> updates = [.. scene.Tree.MainWindow.PaintUpdates];
            PseudoState passed = scene.Tree.GroupStateOf(leaf, key);
            scene.Tree.SetPseudoState(mark, PseudoState.FocusVisible, on: true);
            scene.Draw();
            Color focused = scene.ColorAt(10, 10);
            scene.Tree.SetPseudoState(leaf, PseudoState.Disabled, on: true);
            scene.Draw();
            Color disabled = scene.ColorAt(10, 10);

            Assert.Empty(updates);
            Assert.Equal(PseudoState.None, passed);
            Assert.Equal((Red, Blue), (focused, disabled));
        });

    /// <summary>
    /// A mark with no look below it asks for no frame when its state changes; with one, it is marked to be drawn again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark (0, 0, 100 x 100) holding a gray leaf (10, 10, 20 x 20) with no look; drawn.
    ///
    /// Steps:
    /// - Move to (50, 50) and read whether a frame was asked for; move out and draw; give the leaf a group hovered look and draw;
    ///   move to (50, 50).
    ///
    /// Expected:
    /// - The mark is hovered and no frame is asked for while its count is 0; with the look the count is 1, and the hover puts the
    ///   mark in the paint updates.
    /// </remarks>
    [Fact]
    public void CountZero_AsksForNoFrame() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle leaf = scene.Place(mark, 10, 10, 20, 20);
            scene.Tree.SetBackground(leaf, Gray);
            scene.Draw();

            scene.Move(50, 50);
            bool hovered = scene.Has(mark, PseudoState.Hovered);
            bool asked = scene.Scheduler.Pending;
            scene.Move(150, 50);
            scene.Tree.SetGroupStyle(leaf, key, PseudoState.Hovered, new PaintStyle { Background = Red });
            scene.Draw();
            int count = scene.Dependents(mark);
            scene.Move(50, 50);

            Assert.True(hovered);
            Assert.False(asked);
            Assert.Equal(1, count);
            Assert.Equal([mark], scene.Tree.MainWindow.PaintUpdates);
        });

    /// <summary>
    /// The counts follow every change: a look written and cleared, a subtree taken out and put back, a mark of the same key put
    /// between, a mark taken away, a look's key changed, a node removed; and a tree with no group look walks no subtree when one is
    /// put in or taken out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark m of key k (0, 0, 100 x 100) holding a box s, which holds two leaves, a and b.
    ///
    /// Steps:
    /// - Take s out and put it back with no look in the tree, and read the walks. Give a and b group looks of k; clear b's; take s out;
    ///   put it back; mark s with k; take s's mark away; give a a look of another key j; give it a look of k again; remove a.
    ///
    /// Expected:
    /// - No walk with no look. m's count: 2, 1, 0, 1; with s marked, m 0 and s 1; unmarked, m 1; a's look of j, m 0; of k, m 1;
    ///   removed, m 0. The tree's count of nodes with a look: 2, 1, 1, 1, 0 after the removal.
    /// </remarks>
    [Fact]
    public void Counts_FollowLooksSubtreesMarksKeysAndRemovals() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            UiTree tree = scene.Tree;
            var key = new StateGroup();
            NodeHandle m = scene.Place(scene.Root, 0, 0, 100, 100);
            tree.SetStateGroup(m, key);
            NodeHandle s = scene.Place(m, 0, 0, 60, 60);
            NodeHandle a = scene.Place(s, 0, 0, 20, 20);
            NodeHandle b = scene.Place(s, 30, 0, 20, 20);
            tree.DetachAfter(m, default, s);
            tree.AppendChild(m, s);
            long walksWithNoLook = tree.GroupWalks;
            var counts = new List<int>();
            var looks = new List<int>();

            tree.SetGroupStyle(a, key, PseudoState.Hovered, new PaintStyle { Background = Red });
            tree.SetGroupStyle(b, key, PseudoState.Pressed, new PaintStyle { Background = Red });
            counts.Add(scene.Dependents(m));
            looks.Add(tree.GroupLookNodes);
            tree.SetGroupStyle(b, key, PseudoState.Pressed, null);
            counts.Add(scene.Dependents(m));
            looks.Add(tree.GroupLookNodes);
            tree.DetachAfter(m, default, s);
            counts.Add(scene.Dependents(m));
            tree.AppendChild(m, s);
            counts.Add(scene.Dependents(m));
            tree.SetStateGroup(s, key);
            counts.Add(scene.Dependents(m));
            counts.Add(scene.Dependents(s));
            tree.SetStateGroup(s, null);
            counts.Add(scene.Dependents(m));
            tree.SetGroupStyle(a, new StateGroup(), PseudoState.Hovered, new PaintStyle { Background = Red });
            counts.Add(scene.Dependents(m));
            looks.Add(tree.GroupLookNodes);
            tree.SetGroupStyle(a, key, PseudoState.Hovered, new PaintStyle { Background = Red });
            counts.Add(scene.Dependents(m));
            looks.Add(tree.GroupLookNodes);
            tree.Remove(a);
            counts.Add(scene.Dependents(m));
            looks.Add(tree.GroupLookNodes);

            Assert.Equal(0, walksWithNoLook);
            Assert.Equal([2, 1, 0, 1, 0, 1, 1, 0, 1, 0], counts);
            Assert.Equal([2, 1, 1, 1, 0], looks);
        });

    /// <summary>
    /// Every way a subtree leaves or joins counts it: taking all of a parent's children out at once, putting a node in the place of
    /// another, and putting one back after a sibling.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark m of key k (0, 0, 100 x 100) holding two boxes, each with a leaf that has a group look of k.
    ///
    /// Steps:
    /// - Take m's children out at once; put the first back with InsertAfter as the first child and the second after it; replace the
    ///   first with a new box that has no look.
    ///
    /// Expected:
    /// - m's count: 2, 0, 2, 1.
    /// </remarks>
    [Fact]
    public void Counts_FollowDetachChildrenInsertAfterAndReplaceChild() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            UiTree tree = scene.Tree;
            var key = new StateGroup();
            NodeHandle m = scene.Place(scene.Root, 0, 0, 100, 100);
            tree.SetStateGroup(m, key);
            NodeHandle first = scene.Place(m, 0, 0, 40, 40);
            NodeHandle second = scene.Place(m, 50, 0, 40, 40);
            _ = scene.Leaf(first, 0, 0, key, PseudoState.Hovered, Red);
            _ = scene.Leaf(second, 0, 0, key, PseudoState.Hovered, Red);
            var counts = new List<int> { scene.Dependents(m) };

            tree.DetachChildren(m);
            counts.Add(scene.Dependents(m));
            tree.InsertAfter(m, default, first);
            tree.InsertAfter(m, first, second);
            counts.Add(scene.Dependents(m));
            tree.ReplaceChild(first, tree.CreateNode(Scene.At(0, 0, 40, 40)));
            counts.Add(scene.Dependents(m));

            Assert.Equal([2, 0, 2, 1], counts);
        });

    /// <summary>
    /// A node holds the looks of one key (design §2.13, question 15): a look of another key clears the looks of the first and moves the
    /// node's count to the mark of the new key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark of key k (0, 0, 100 x 100) holding a mark of key j (0, 0, 60 x 60), holding a gray leaf (10, 10, 20 x 20) with a group
    ///   hovered look of red for k.
    ///
    /// Steps:
    /// - Give the leaf a group pressed look of green for j; set the outer mark hovered and draw; set the inner mark hovered and draw;
    ///   set it pressed too and draw.
    ///
    /// Expected:
    /// - The outer count 0 and the inner 1; gray while the outer mark is hovered, and gray while the inner one is (the hovered look
    ///   of k was cleared, not kept for j); green while the inner one is pressed.
    /// </remarks>
    [Fact]
    public void OneKey_ALookOfAnotherKey_ClearsTheLooksBefore() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var k = new StateGroup();
            var j = new StateGroup();
            NodeHandle outer = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(outer, k);
            NodeHandle inner = scene.Place(outer, 0, 0, 60, 60);
            scene.Tree.SetStateGroup(inner, j);
            NodeHandle leaf = scene.Leaf(inner, 10, 10, k, PseudoState.Hovered, Red);
            scene.Tree.SetGroupStyle(leaf, j, PseudoState.Pressed, new PaintStyle { Background = Green });
            scene.Draw();

            scene.Tree.SetPseudoState(outer, PseudoState.Hovered, on: true);
            scene.Draw();
            Color hovered = scene.ColorAt(10, 10);
            scene.Tree.SetPseudoState(inner, PseudoState.Hovered, on: true);
            scene.Draw();
            Color innerHovered = scene.ColorAt(10, 10);
            scene.Tree.SetPseudoState(inner, PseudoState.Pressed, on: true);
            scene.Draw();
            Color pressed = scene.ColorAt(10, 10);

            Assert.Equal((0, 1), (scene.Dependents(outer), scene.Dependents(inner)));
            Assert.Equal((Gray, Gray, Green), (hovered, innerHovered, pressed));
        });

    /// <summary>
    /// A look set again to the value it has changes nothing and allocates nothing; another value marks the node to be drawn again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A mark holding a leaf with a group hovered look of red; drawn.
    ///
    /// Steps:
    /// - Set the same look again 1,000 times after a warm-up (`PerformanceAssert.DoesNotAllocate`), and read the paint updates;
    ///   set green and read them.
    ///
    /// Expected:
    /// - No byte and no update; then the leaf in the updates.
    /// </remarks>
    [Fact]
    public void Setter_TheSameLook_ChangesAndAllocatesNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            NodeHandle mark = scene.Place(scene.Root, 0, 0, 100, 100);
            scene.Tree.SetStateGroup(mark, key);
            NodeHandle leaf = scene.Leaf(mark, 10, 10, key, PseudoState.Hovered, Red);
            scene.Draw();
            var same = new PaintStyle { Background = Red };

            _ = PerformanceAssert.DoesNotAllocate(1_000, _ => scene.Tree.SetGroupStyle(leaf, key, PseudoState.Hovered, same));
            List<NodeHandle> updates = [.. scene.Tree.MainWindow.PaintUpdates];
            scene.Tree.SetGroupStyle(leaf, key, PseudoState.Hovered, new PaintStyle { Background = Green });

            Assert.Empty(updates);
            Assert.Equal([leaf], scene.Tree.MainWindow.PaintUpdates);
        });

    /// <summary>
    /// The walk to the mark ends at a popup's root: content in a popup does not read a mark on the popup's anchor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An anchor marked with key k that opens a popup whose content has a group hovered look of red for k; the popup is open.
    ///
    /// Steps:
    /// - Set the anchor hovered and read the state the content reads.
    ///
    /// Expected:
    /// - The anchor's count is 0, and the content reads no state.
    /// </remarks>
    [Fact]
    public void Popup_TheWalkEndsAtThePopupsRoot() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            var open = Signal.Create(true);
            Element content = default;
            Element anchor = scene.Mount(() =>
                Elements
                    .Box()
                    .Width(10)
                    .Height(10)
                    .StateGroup(key)
                    .Popup(open, () => content = Elements.Box().Width(40).Height(40).GroupHovered(key, new PaintStyle { Background = Red }))
            );
            scene.Draw();
            scene.Draw();
            Assert.Single(scene.Tree.MainWindow.Popups.Opened);

            scene.Tree.SetPseudoState(anchor.Node, PseudoState.Hovered, on: true);

            Assert.Equal(0, scene.Dependents(anchor.Node));
            Assert.Equal(PseudoState.None, scene.Tree.GroupStateOf(content.Node, key));
        });

    /// <summary>
    /// The chain's methods write the mark and each of the nine looks on the node, and refuse a missing key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box marked with key k through <c>.StateGroup</c>, holding a box given each of the nine group looks of k through the chain.
    ///
    /// Steps:
    /// - Read the mark, the count, and the look of each state; call <c>.StateGroup(null)</c> and <c>.GroupHovered(null, …)</c>.
    ///
    /// Expected:
    /// - The mark is k, its count 1, each state's look is the one given; both calls throw <see cref="ArgumentNullException"/>.
    /// </remarks>
    [Fact]
    public void Chain_WritesTheMarkAndTheNineLooks_AndRefusesNull() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var key = new StateGroup();
            Element child = default;
            Element mark = scene.Mount(() =>
            {
                child = Elements
                    .Box()
                    .GroupHovered(key, Look(0))
                    .GroupPressed(key, Look(1))
                    .GroupChecked(key, Look(2))
                    .GroupSelected(key, Look(3))
                    .GroupOpen(key, Look(4))
                    .GroupDragOver(key, Look(5))
                    .GroupFocusWithin(key, Look(6))
                    .GroupFocused(key, Look(7))
                    .GroupFocusVisible(key, Look(8));
                return Elements.Box(child).StateGroup(key);
            });
            GroupStyles looks = scene.Tree.Nodes.GetRef(child.Node).Visual!.States!.Group!;
            PseudoState[] states =
            [
                PseudoState.Hovered,
                PseudoState.Pressed,
                PseudoState.Checked,
                PseudoState.Selected,
                PseudoState.Open,
                PseudoState.DragOver,
                PseudoState.FocusWithin,
                PseudoState.Focused,
                PseudoState.FocusVisible,
            ];

            Assert.Same(key, scene.Tree.Nodes.GetRef(mark.Node).Input!.Group);
            Assert.Equal(1, scene.Dependents(mark.Node));
            for (int i = 0; i < states.Length; i++)
            {
                Assert.Equal(Look(i), looks.Of(states[i]));
            }

            UiWindow.Current = scene.Tree.MainWindow;
            try
            {
                _ = Assert.Throws<ArgumentNullException>(() => mark.StateGroup(null!));
                _ = Assert.Throws<ArgumentNullException>(() => child.GroupHovered(null!, Look(0)));
            }
            finally
            {
                UiWindow.Current = null;
            }

            static PaintStyle Look(int i) => new() { Opacity = 0.1f * (i + 1) };
        });

    // Sets a node's own look of one state.
    private static void Own(UiTree tree, NodeHandle node, PseudoState state, Color color) =>
        Own(tree, node, state, new PaintStyle { Background = color });

    private static void Own(UiTree tree, NodeHandle node, PseudoState state, PaintStyle style)
    {
        switch (state)
        {
            case PseudoState.Checked:
                tree.SetCheckedStyle(node, style);
                break;
            case PseudoState.Selected:
                tree.SetSelectedStyle(node, style);
                break;
            case PseudoState.Hovered:
                tree.SetHoveredStyle(node, style);
                break;
            case PseudoState.Pressed:
                tree.SetPressedStyle(node, style);
                break;
            case PseudoState.Open:
                tree.SetOpenStyle(node, style);
                break;
            case PseudoState.DragOver:
                tree.SetDragOverStyle(node, style);
                break;
            case PseudoState.FocusWithin:
                tree.SetFocusWithinStyle(node, style);
                break;
            case PseudoState.Focused:
                tree.SetFocusedStyle(node, style);
                break;
            case PseudoState.Disabled:
                tree.SetDisabledStyle(node, style);
                break;
            default:
                tree.SetFocusVisibleStyle(node, style);
                break;
        }
    }

    // A window of 200 x 100 logical pixels whose root holds the boxes placed in it, with its frames and input.
    private sealed class Scene
    {
        public Scene()
        {
            Tree = new UiTree();
            Root = Tree.CreateNode(new LayoutStyle());
            Frames = new WindowFrames(Tree, Root, new CountingTarget(), new GlyphAtlas(new NoGlyphs()), Scheduler, Gray);
            Input = new WindowInput(Tree, Frames, new NoPlatform());
        }

        public UiTree Tree { get; }

        public NodeHandle Root { get; }

        public CountingScheduler Scheduler { get; } = new();

        public WindowFrames Frames { get; }

        public WindowInput Input { get; }

        public static LayoutStyle At(float x, float y, float width, float height) =>
            new()
            {
                Position = Position.Absolute,
                Inset = new EdgeInsets<LengthPercentageAuto>(
                    LengthPercentageAuto.Px(x),
                    LengthPercentageAuto.Px(y),
                    LengthPercentageAuto.Auto,
                    LengthPercentageAuto.Auto
                ),
                Width = Length.Px(width),
                Height = Length.Px(height),
            };

        // A box at (x, y) of the parent's box, of the size given.
        public NodeHandle Place(NodeHandle parent, float x, float y, float width, float height) => Box(Tree, parent, At(x, y, width, height));

        // A gray 20 x 20 leaf at (x, y) of the parent with a group look of one color for one state of the key.
        public NodeHandle Leaf(NodeHandle parent, float x, float y, StateGroup key, PseudoState state, Color color)
        {
            NodeHandle leaf = Place(parent, x, y, 20, 20);
            Tree.SetBackground(leaf, Gray);
            Tree.SetGroupStyle(leaf, key, state, new PaintStyle { Background = color });
            return leaf;
        }

        // Mounts the element the function makes under the root, in a scope of its own.
        public Element Mount(Func<Element> make)
        {
            UiWindow.Current = Tree.MainWindow;
            try
            {
                Element made = default;
                _ = Scope.Create(() =>
                {
                    made = make();
                    Tree.AppendChild(Root, made.Node);
                });
                return made;
            }
            finally
            {
                UiWindow.Current = null;
            }
        }

        // Lays out and draws: the first time by the resize, then by the frame the tree asked for, if any.
        public void Draw()
        {
            if (Frames.PresentCount == 0)
            {
                Scheduler.CancelFrame();
                Frames.Resize(new Size(200, 100), 1);
            }
            else
            {
                Scheduler.Run();
            }
        }

        public bool Has(NodeHandle node, PseudoState state) => (Tree.Nodes.GetRef(node).Pseudo & state) != 0;

        public int Dependents(NodeHandle mark) => Tree.Nodes.GetRef(mark).Input?.GroupDependents ?? 0;

        public void Move(int x, int y) =>
            Input.Handle(
                new PointerInput(
                    PointerInputKind.Move,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    1,
                    TimeSpan.Zero,
                    PointerType.Mouse
                )
            );

        // The color of the last plain rectangle the last frame drew at (x, y).
        public Color ColorAt(float x, float y)
        {
            Color color = default;
            DisplayListReader reader = Frames.List.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                if (tag == CommandTag.FillRect)
                {
                    FillRectCommand fill = reader.ReadFillRect();
                    if (fill.X == x && fill.Y == y)
                    {
                        color = fill.Color;
                    }
                }
                else
                {
                    Skip(ref reader, tag);
                }
            }

            return color;
        }

        // The color and width of the last ring the last frame drew at (x, y): a shape with a border.
        public (Color, float)? RingAt(float x, float y)
        {
            (Color, float)? ring = null;
            DisplayListReader reader = Frames.List.GetReader();
            while (reader.TryNext(out CommandTag tag))
            {
                if (tag == CommandTag.Shape)
                {
                    ShapeCommand shape = reader.ReadShape();
                    if (shape.X == x && shape.Y == y && shape.BorderWidths.Left > 0)
                    {
                        ring = (shape.BorderColor, shape.BorderWidths.Left);
                    }
                }
                else if (tag == CommandTag.FillRect)
                {
                    _ = reader.ReadFillRect();
                }
                else
                {
                    Skip(ref reader, tag);
                }
            }

            return ring;
        }

        private static void Skip(ref DisplayListReader reader, CommandTag tag)
        {
            switch (tag)
            {
                case CommandTag.Shape:
                    _ = reader.ReadShape();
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
    }

    // A window that captures nothing and shows no cursor.
    private sealed class NoPlatform : IPointerPlatform
    {
        public void Capture() { }

        public void ReleaseCapture() { }

        public void SetCursor(CursorKind cursor) { }
    }
}
