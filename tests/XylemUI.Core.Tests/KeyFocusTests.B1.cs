using System.Numerics;
using static XylemUI.Tests.LayoutTestTree;

namespace XylemUI.Tests;

// Row B1's Core changes (design §13.1, "The button group"): the pseudo-state Checked and its look, the mark that takes the focus but
// is no stop of Tab, and the mark that takes the focus while disabled. The accessibility states are in XylemUI.Desktop.Tests.
public sealed partial class KeyFocusTests
{
    private static readonly Color Yellow = Color.FromRgb(0xCCCC33);
    private static readonly Color Purple = Color.FromRgb(0x9933CC);

    /// <summary>
    /// The checked look lies over the node's own look and under the hovered, the pressed, the open, and the disabled ones (design
    /// §13.1, "The pseudo-state Checked"): a checked button still shows its hover and its press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box (10, 10, 50 x 50) with a gray background and the looks: checked red, hovered green, pressed blue, open yellow, and
    ///   disabled purple. Drawn once.
    ///
    /// Steps:
    /// - Set the checked state and draw. Move over the box and draw; press it and draw; release it, move away, and draw. Set the
    ///   open state and draw; clear it. Disable the box and draw; enable it. Clear the checked state and draw.
    ///
    /// Expected:
    /// - Gray, red (checked), green (hovered over checked), blue (pressed over checked), red, yellow (open over checked), purple
    ///   (disabled over checked), gray.
    /// </remarks>
    [Fact]
    public void DisplayList_CheckedLook_LiesUnderTheHoveredPressedOpenAndDisabledOnes() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, Gray);
            scene.Tree.SetCheckedStyle(box, new PaintStyle { Background = Red });
            scene.Tree.SetHoveredStyle(box, new PaintStyle { Background = Green });
            scene.Tree.SetPressedStyle(box, new PaintStyle { Background = Blue });
            scene.Tree.SetOpenStyle(box, new PaintStyle { Background = Yellow });
            scene.Tree.SetDisabledStyle(box, new PaintStyle { Background = Purple });
            scene.Start();
            var colors = new List<Color> { scene.BoxColor() };
            void Step(Action change)
            {
                change();
                scene.Draw();
                colors.Add(scene.BoxColor());
            }

            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Checked, on: true));
            Step(() => scene.Move(20, 20));
            Step(() => scene.Press(20, 20));
            Step(() =>
            {
                scene.Release(20, 20);
                scene.Move(150, 80);
            });
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Open, on: true));
            scene.Tree.SetPseudoState(box, PseudoState.Open, on: false);
            Step(() => scene.Tree.SetDisabled(box, true));
            scene.Tree.SetDisabled(box, false);
            Step(() => scene.Tree.SetPseudoState(box, PseudoState.Checked, on: false));

            Assert.Equal([Gray, Red, Green, Blue, Red, Yellow, Purple, Gray], colors);
        });

    /// <summary>
    /// A change of the checked state marks the node to be drawn again only when it has a checked look, and a new checked look marks
    /// it too (design §2.13).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a checked look and a box with a hovered look alone. Drawn once.
    ///
    /// Steps:
    /// - Set the checked state of both and read the paint updates; draw. Give the second a checked look and read them.
    ///
    /// Expected:
    /// - The first is marked and the second is not; then the second is marked.
    /// </remarks>
    [Fact]
    public void CheckedState_MarksTheNodeOnlyWithACheckedLook() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle styled = scene.Place(scene.Root, 0, 0, 20, 20);
            NodeHandle plain = scene.Place(scene.Root, 30, 0, 20, 20);
            scene.Tree.SetCheckedStyle(styled, new PaintStyle { Background = Red });
            scene.Tree.SetHoveredStyle(plain, new PaintStyle { Background = Red });
            scene.Start();

            scene.Tree.SetPseudoState(styled, PseudoState.Checked, on: true);
            scene.Tree.SetPseudoState(plain, PseudoState.Checked, on: true);
            (bool, bool) marked = (scene.Tree.MainWindow.PaintUpdates.Contains(styled), scene.Tree.MainWindow.PaintUpdates.Contains(plain));
            scene.Draw();
            scene.Tree.SetCheckedStyle(plain, new PaintStyle { Background = Blue });

            Assert.Equal((true, false), marked);
            Assert.Contains(plain, scene.Tree.MainWindow.PaintUpdates);
        });

    /// <summary>
    /// Tab and Shift+Tab pass over a node that is no stop of Tab, while a press and <c>Focus</c> give it the focus, and Tab moves on
    /// from it in the order of Tab (design §13.1, "The mark that takes the focus but is no stop of Tab").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Focusable a, b, and c side by side, b no stop of Tab. The window is active, with no focus.
    ///
    /// Steps:
    /// - Tab three times, then Shift+Tab twice. Press b; Tab. Focus b; Shift+Tab. Make b a stop again; Tab from a.
    ///
    /// Expected:
    /// - Tab: a, c, a; Shift+Tab: c, a. The press gives b the focus, and Tab goes to c. Focus gives it to b, and Shift+Tab goes to
    ///   a. With b a stop again, Tab from a goes to b.
    /// </remarks>
    [Fact]
    public void Tab_PassesOverANodeThatIsNoStop_WhichAPressAndFocusStillGiveTheFocus() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable(scene.Root, 0, 0, 20, 20);
            NodeHandle b = scene.Focusable(scene.Root, 30, 0, 20, 20);
            NodeHandle c = scene.Focusable(scene.Root, 60, 0, 20, 20);
            scene.Tree.SetTabStop(b, false);
            scene.Start();
            var order = new List<NodeHandle>();
            void Tab(bool shift = false)
            {
                Assert.True(scene.Tab(shift));
                order.Add(scene.Tree.MainWindow.Focus.Focused);
            }

            Tab();
            Tab();
            Tab();
            Tab(shift: true);
            Tab(shift: true);
            scene.Press(35, 5);
            scene.Release(35, 5);
            NodeHandle pressed = scene.Tree.MainWindow.Focus.Focused;
            Tab();
            Assert.True(scene.Tree.MainWindow.Focus.Focus(b));
            Tab(shift: true);
            scene.Tree.SetTabStop(b, true);
            Tab();

            Assert.Equal([a, c, a, c, a, c, a, b], order);
            Assert.Equal(b, pressed);
        });

    /// <summary>
    /// With no node that is a stop of Tab, Tab does not move the focus and is not handled, also from a focused node that is no stop.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One focusable box that is no stop of Tab. The window is active.
    ///
    /// Steps:
    /// - Tab with no focus. Focus the box; Tab and Shift+Tab.
    ///
    /// Expected:
    /// - Each Tab is not handled; the focus stays empty, then on the box.
    /// </remarks>
    [Fact]
    public void Tab_WithNoStop_DoesNotMove() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Focusable(scene.Root, 0, 0, 20, 20);
            scene.Tree.SetTabStop(box, false);
            scene.Start();

            bool empty = scene.Tab();
            NodeHandle none = scene.Tree.MainWindow.Focus.Focused;
            Assert.True(scene.Tree.MainWindow.Focus.Focus(box));
            (bool, bool) fromBox = (scene.Tab(), scene.Tab(shift: true));

            Assert.False(empty);
            Assert.True(none.IsNone);
            Assert.Equal((false, false), fromBox);
            Assert.Equal(box, scene.Tree.MainWindow.Focus.Focused);
        });

    /// <summary>
    /// A node disabled by its own mark that takes the focus while disabled gets it from a press, from a press on its disabled
    /// descendant, from Tab, and from <c>Focus</c>; its handlers are not called, and a key while it has the focus goes to its
    /// ancestors' handlers (design §13.1, "Focusable while disabled", for row B12's grid of days).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Focusable a; a grid (40, 0, 100 x 50) with a pointer-down handler and a key-down handler that log with their target;
    ///   in it a focusable cell (50, 10, 30 x 30) disabled by its own mark with the mark, with pointer-down, click, key-down, and
    ///   focus-in handlers that log, holding a mark (55, 15, 10 x 10); focusable c after the grid. The root logs the focus-ins.
    ///
    /// Steps:
    /// - Press the cell and release; send Down; Tab; Shift+Tab. Focus a; press the mark inside the cell and release. Focus a; call
    ///   Focus on the cell.
    ///
    /// Expected:
    /// - The press gives the cell the focus; the grid's down handler ran from the grid, the cell's handlers never ran. The key
    ///   reached the grid's handler from the cell. Tab goes to c, and Shift+Tab back to the cell. The press on the mark gives the
    ///   cell the focus, and so does Focus. The root saw each focus-in.
    /// </remarks>
    [Fact]
    public void FocusableWhenDisabled_TakesTheFocusFromAPressTabAndFocus_AndCallsNoHandlerOfIts() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable(scene.Root, 0, 0, 20, 20);
            NodeHandle grid = scene.Place(scene.Root, 40, 0, 100, 50);
            NodeHandle cell = scene.Focusable(grid, 10, 10, 30, 30);
            NodeHandle mark = scene.Place(cell, 5, 5, 10, 10);
            NodeHandle c = scene.Focusable(scene.Root, 150, 0, 20, 20);
            scene.Tree.SetDisabled(cell, true);
            scene.Tree.SetFocusableWhenDisabled(cell);
            var log = new List<string>();
            string Name(NodeHandle node) =>
                node == cell ? "cell"
                : node == grid ? "grid"
                : "other";
            scene.Tree.AddPointerHandler(grid, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) =>
                log.Add($"grid down from {Name(e.TargetNode)}")
            );
            scene.Tree.AddKeyHandler(grid, KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => log.Add($"grid key from {Name(e.TargetNode)}"));
            scene.Tree.AddPointerHandler(cell, PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent _) => log.Add("cell down"));
            scene.Tree.AddPointerHandler(cell, PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => log.Add("cell click"));
            scene.Tree.AddKeyHandler(cell, KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent _) => log.Add("cell key"));
            scene.Tree.AddFocusHandler(cell, FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => log.Add("cell focus-in"));
            int focusIns = 0;
            scene.Tree.AddFocusHandler(scene.Root, FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) =>
                focusIns += e.TargetNode == cell ? 1 : 0
            );
            scene.Start();

            scene.Move(60, 20);
            scene.Press(60, 20);
            scene.Release(60, 20);
            NodeHandle pressed = scene.Tree.MainWindow.Focus.Focused;
            _ = scene.Key(Key.Down);
            Assert.True(scene.Tab());
            NodeHandle next = scene.Tree.MainWindow.Focus.Focused;
            Assert.True(scene.Tab(shift: true));
            NodeHandle back = scene.Tree.MainWindow.Focus.Focused;
            Assert.True(scene.Tree.MainWindow.Focus.Focus(a));
            scene.Move(56, 16);
            scene.Press(56, 16);
            scene.Release(56, 16);
            NodeHandle fromMark = scene.Tree.MainWindow.Focus.Focused;
            Assert.True(scene.Tree.MainWindow.Focus.Focus(a));
            bool focused = scene.Tree.MainWindow.Focus.Focus(cell);

            Assert.Equal((cell, c, cell, cell), (pressed, next, back, fromMark));
            Assert.True(focused);
            Assert.True(scene.Has(cell, PseudoState.Disabled | PseudoState.Focused));
            Assert.Equal(["grid down from grid", "grid key from cell", "grid down from grid"], log);
            Assert.Equal(4, focusIns);
            Assert.Equal(cell, scene.Tree.Nodes.GetRef(mark).Parent);
        });

    /// <summary>
    /// A node that takes the focus while disabled keeps the focus when its own mark disables it, but not when an ancestor is
    /// disabled: it is then disabled by the ancestor, takes no focus, and Tab passes over its subtree (design §13.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Focusable a; a grid holding a focusable cell with the mark, enabled, with the focus. The root logs the focus-outs.
    ///
    /// Steps:
    /// - Disable the cell by its own mark. Disable the grid. Tab twice; call Focus on the cell. Enable the grid; call Focus on the
    ///   cell.
    ///
    /// Expected:
    /// - The cell keeps the focus with no focus-out; disabling the grid empties the focus with one focus-out. Tab gives a twice,
    ///   Focus on the cell is refused. With the grid enabled, Focus gives the cell the focus.
    /// </remarks>
    [Fact]
    public void FocusableWhenDisabled_KeepsTheFocusByItsOwnMark_NotByAnAncestors() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable(scene.Root, 0, 0, 20, 20);
            NodeHandle grid = scene.Place(scene.Root, 40, 0, 100, 50);
            NodeHandle cell = scene.Focusable(grid, 10, 10, 30, 30);
            scene.Tree.SetFocusableWhenDisabled(cell);
            int focusOuts = 0;
            scene.Tree.AddFocusHandler(scene.Root, FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => focusOuts++);
            scene.Start();
            Assert.True(scene.Tree.MainWindow.Focus.Focus(cell));

            scene.Tree.SetDisabled(cell, true);
            (NodeHandle, int) ownMark = (scene.Tree.MainWindow.Focus.Focused, focusOuts);
            scene.Tree.SetDisabled(grid, true);
            (bool, int) ancestors = (scene.Tree.MainWindow.Focus.Focused.IsNone, focusOuts);
            var tabs = new List<NodeHandle>();
            for (int i = 0; i < 2; i++)
            {
                Assert.True(scene.Tab());
                tabs.Add(scene.Tree.MainWindow.Focus.Focused);
            }

            bool refused = !scene.Tree.MainWindow.Focus.Focus(cell);
            scene.Tree.SetDisabled(grid, false);

            Assert.Equal((cell, 0), ownMark);
            Assert.Equal((true, 1), ancestors);
            Assert.Equal([a, a], tabs);
            Assert.True(refused);
            Assert.True(scene.Tree.MainWindow.Focus.Focus(cell));
        });

    /// <summary>
    /// The tree counts the nodes with the mark that takes the focus while disabled, once each, and forgets a node when it is freed:
    /// with none, a press looks for no disabled node under the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two boxes, and a group holding a box that holds another.
    ///
    /// Steps:
    /// - Mark the first twice and the second once; remove the first. Mark both boxes in the group; remove the group.
    ///
    /// Expected:
    /// - 1, 1, 2, then 1; 3 with the group's boxes, and 1 once the group and its subtree are freed.
    /// </remarks>
    [Fact]
    public void FocusableWhenDisabled_IsCountedOnceAndForgottenWhenTheNodeIsFreed() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle first = scene.Place(scene.Root, 0, 0, 20, 20);
            NodeHandle second = scene.Place(scene.Root, 30, 0, 20, 20);
            NodeHandle group = scene.Place(scene.Root, 60, 0, 40, 40);
            NodeHandle outer = scene.Place(group, 0, 0, 30, 30);
            NodeHandle inner = scene.Place(outer, 0, 0, 10, 10);
            var counts = new List<int>();

            scene.Tree.SetFocusableWhenDisabled(first);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.SetFocusableWhenDisabled(first);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.SetFocusableWhenDisabled(second);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.Remove(first);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.SetFocusableWhenDisabled(outer);
            scene.Tree.SetFocusableWhenDisabled(inner);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.Remove(group);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);

            Assert.Equal([1, 1, 2, 1, 3, 1], counts);
        });

    /// <summary>
    /// The checked look lies under the drag-over look and the focus looks too (design §13.1, "The pseudo-state Checked", and
    /// §2.13): a checked target shows that a drag is over it, and a checked button shows its focus ring.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a gray background and the looks: checked red, drag-over green, focus-within yellow, focused blue, and
    ///   focus-visible purple. Drawn once with the checked state.
    ///
    /// Steps:
    /// - Set the drag-over state and draw; clear it. Set each focus state alone and draw, clearing it after.
    ///
    /// Expected:
    /// - Red, green, yellow, blue, purple: each lies over the checked look.
    /// </remarks>
    [Fact]
    public void DisplayList_CheckedLook_LiesUnderTheDragOverAndFocusOnes() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, Gray);
            scene.Tree.SetCheckedStyle(box, new PaintStyle { Background = Red });
            scene.Tree.SetDragOverStyle(box, new PaintStyle { Background = Green });
            scene.Tree.SetFocusWithinStyle(box, new PaintStyle { Background = Yellow });
            scene.Tree.SetFocusedStyle(box, new PaintStyle { Background = Blue });
            scene.Tree.SetFocusVisibleStyle(box, new PaintStyle { Background = Purple });
            scene.Tree.SetPseudoState(box, PseudoState.Checked, on: true);
            scene.Start();
            var colors = new List<Color> { scene.BoxColor() };
            foreach (PseudoState state in new[] { PseudoState.DragOver, PseudoState.FocusWithin, PseudoState.Focused, PseudoState.FocusVisible })
            {
                scene.Tree.SetPseudoState(box, state, on: true);
                scene.Draw();
                colors.Add(scene.BoxColor());
                scene.Tree.SetPseudoState(box, state, on: false);
            }

            Assert.Equal([Red, Green, Yellow, Blue, Purple], colors);
        });

    /// <summary>
    /// A node that is no stop of Tab keeps its place among the nodes of its <c>TabIndex</c>: Tab from it goes to the next stop of
    /// the same index in the tree's order, or to the next index (design §7.1, "K1's rules").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Focusable a (index 1), b (index 0, no stop), c (index 0), d (index 1, no stop), and e (index 1), in this tree order. The
    ///   window is active, with no focus.
    ///
    /// Steps:
    /// - Tab four times. Focus b; Tab. Focus b; Shift+Tab. Focus d; Tab. Focus d; Shift+Tab.
    ///
    /// Expected:
    /// - Tab: c, a, e, c. From b: c forward, e backward (past the start to the end). From d: e forward, a backward.
    /// </remarks>
    [Fact]
    public void Tab_FromANodeThatIsNoStop_KeepsItsPlaceAmongTheIndexes() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle a = scene.Focusable(scene.Root, 0, 0, 10, 10, tabIndex: 1);
            NodeHandle b = scene.Focusable(scene.Root, 20, 0, 10, 10, tabIndex: 0);
            NodeHandle c = scene.Focusable(scene.Root, 40, 0, 10, 10, tabIndex: 0);
            NodeHandle d = scene.Focusable(scene.Root, 60, 0, 10, 10, tabIndex: 1);
            NodeHandle e = scene.Focusable(scene.Root, 80, 0, 10, 10, tabIndex: 1);
            scene.Tree.SetTabStop(b, false);
            scene.Tree.SetTabStop(d, false);
            scene.Start();
            var order = new List<NodeHandle>();
            void Tab(NodeHandle from, bool shift = false)
            {
                if (!from.IsNone)
                {
                    Assert.True(scene.Tree.MainWindow.Focus.Focus(from));
                }

                Assert.True(scene.Tab(shift));
                order.Add(scene.Tree.MainWindow.Focus.Focused);
            }

            for (int i = 0; i < 4; i++)
            {
                Tab(default);
            }

            Tab(b);
            Tab(b, shift: true);
            Tab(d);
            Tab(d, shift: true);

            Assert.Equal([c, a, e, c, c, e, e, a], order);
        });

    /// <summary>
    /// The two marks that share a byte of the node (design §2.5) do not change each other: a node whose route a reader watches stays
    /// watched when its subtree is taken out and put back, and stays attached when it is no longer watched.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A group with a box, not under the root. The box is watched.
    ///
    /// Steps:
    /// - Read both marks. Append the group to the root and read; take it out, append it again and read. Clear the watch and read.
    ///
    /// Expected:
    /// - Watched and not attached; watched and attached; the same after it was put back; not watched and attached.
    /// </remarks>
    [Fact]
    public void RouteWatched_StaysWhenTheNodeIsAttachedAgain() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle group = scene.Tree.CreateNode(new LayoutStyle());
            NodeHandle box = scene.Tree.CreateNode(new LayoutStyle());
            scene.Tree.AppendChild(group, box);
            scene.Start();
            scene.Tree.Nodes.GetRef(box).RouteWatched = true;
            var marks = new List<(bool Watched, bool Attached)>();
            void Read() => marks.Add((scene.Tree.Nodes.GetRef(box).RouteWatched, scene.Tree.Nodes.GetRef(box).IsAttached));

            Read();
            scene.Tree.AppendChild(scene.Root, group);
            Read();
            scene.Tree.DetachAfter(scene.Root, PreviousOf(group), group);
            scene.Tree.AppendChild(scene.Root, group);
            Read();
            scene.Tree.Nodes.GetRef(box).RouteWatched = false;
            Read();

            Assert.Equal([(true, false), (true, true), (true, true), (false, true)], marks);

            NodeHandle PreviousOf(NodeHandle node)
            {
                NodeHandle previous = default;
                for (
                    NodeHandle child = scene.Tree.Nodes.GetRef(scene.Root).FirstChild;
                    child != node;
                    child = scene.Tree.Nodes.GetRef(child).NextSibling
                )
                {
                    previous = child;
                }

                return previous;
            }
        });

    /// <summary>
    /// The steady state of row B1's Core changes allocates nothing: the checked state set and cleared with the frames that draw it,
    /// Tab past a node that is no stop, and a press on a node that takes the focus while disabled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box with a checked look; focusable a, b (no stop of Tab), and c; a disabled cell with the mark under a grid. The window
    ///   is active; warmed up with the same iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: set the checked state and run a frame, clear
    ///   it and run a frame; focus a and Tab; press the cell and release, and run a frame.
    ///
    /// Expected:
    /// - 0 bytes in every window; each iteration ends with the focus on the cell, after Tab gave it to c.
    /// </remarks>
    [Fact]
    public void SteadyState_CheckedTabStopAndDisabledFocus_AllocateNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Place(scene.Root, 10, 60, 20, 20);
            scene.Tree.SetCheckedStyle(box, new PaintStyle { Background = Red });
            NodeHandle a = scene.Focusable(scene.Root, 0, 0, 20, 20);
            NodeHandle b = scene.Focusable(scene.Root, 30, 0, 20, 20);
            NodeHandle c = scene.Focusable(scene.Root, 60, 0, 20, 20);
            scene.Tree.SetTabStop(b, false);
            NodeHandle grid = scene.Place(scene.Root, 100, 0, 60, 50);
            NodeHandle cell = scene.Focusable(grid, 10, 10, 30, 30);
            scene.Tree.SetDisabled(cell, true);
            scene.Tree.SetFocusableWhenDisabled(cell);
            scene.Start();
            int tabbedToC = 0;
            int onCell = 0;

            void Iteration()
            {
                scene.Tree.SetPseudoState(box, PseudoState.Checked, on: true);
                scene.Scheduler.Run();
                scene.Tree.SetPseudoState(box, PseudoState.Checked, on: false);
                scene.Scheduler.Run();
                _ = scene.Tree.MainWindow.Focus.Focus(a);
                _ = scene.Tab();
                tabbedToC += scene.Tree.MainWindow.Focus.Focused == c ? 1 : 0;
                scene.Press(120, 20);
                scene.Release(120, 20);
                scene.Scheduler.Run();
                onCell += scene.Tree.MainWindow.Focus.Focused == cell ? 1 : 0;
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration();
            }

            (tabbedToC, onCell) = (0, 0);
            int runs = PerformanceAssert.DoesNotAllocate(1_000, _ => Iteration());

            // The helper runs 100 unmeasured iterations before the 1,000, and a window again when a background GC overlapped it.
            Assert.Equal((runs, runs), (tabbedToC, onCell));
        });

    /// <summary>
    /// A focus-visible look's inner ring is drawn just inside the border, rounded by the inner radii, over the node's children, while
    /// the state holds, and changes no layout; a press that clears focus-visible takes it away (design §13.1, "The two remaining
    /// parts of focus-visible").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box (10, 10, 50 x 50) with a border of 2 in gray, corners of 6, and a focus-visible look of a blue border with a
    ///   blue ring of 1; in it, a child box that fills it, with corners of 1 and a green background. The window is active.
    ///
    /// Steps:
    /// - Draw and read the shapes; Tab to the box, draw, and read them and the box's layout; press the box, draw, and read them.
    ///
    /// Expected:
    /// - Before: the box with a gray border, then the child. Focus visible: the box with a blue border, the child, then a ring at
    ///   (12, 12, 46 x 46) with corners of 4, a border of 1 in blue, and no fill; the box's layout is still (10, 10, 50 x 50). After
    ///   the press: the box and the child again.
    /// </remarks>
    [Fact]
    public void DisplayList_FocusVisibleRing_IsDrawnInsideTheBorderWithoutLayout() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetStyle(
                box,
                scene.Tree.Nodes.GetRef(box).Layout.Style with
                {
                    Border = new EdgeInsets<LengthPercentage>(
                        LengthPercentage.Px(2),
                        LengthPercentage.Px(2),
                        LengthPercentage.Px(2),
                        LengthPercentage.Px(2)
                    ),
                }
            );
            scene.Tree.SetBorderPaint(box, new Paint(Gray));
            scene.Tree.SetCornerRadii(box, new CornerRadii(6));
            scene.Tree.SetFocusVisibleStyle(box, new PaintStyle { BorderPaint = new Paint(Blue), InnerRing = new InnerRing(Blue, 1) });
            NodeHandle child = scene.Place(box, 0, 0, 46, 46);
            scene.Tree.SetBackground(child, new Paint(Green));
            scene.Tree.SetCornerRadii(child, new CornerRadii(1));
            scene.Start();
            List<ShapeCommand> before = Shapes(scene);

            Assert.True(scene.Tab());
            scene.Draw();
            List<ShapeCommand> visible = Shapes(scene);
            Rect layout = scene.Tree.Nodes.GetRef(box).Layout.Rect;
            scene.Press(20, 20);
            scene.Release(20, 20);
            scene.Draw();
            List<ShapeCommand> after = Shapes(scene);

            Assert.Equal([Gray, default], before.Select(s => s.BorderColor));
            Assert.Equal(3, visible.Count);
            Assert.Equal((Blue, Green), (visible[0].BorderColor, visible[1].Fill));
            ShapeCommand ring = visible[2];
            Assert.Equal((12f, 12f, 46f, 46f), (ring.X, ring.Y, ring.Width, ring.Height));
            Assert.Equal(new CornerRadii(4), ring.Radii);
            Assert.Equal(new BorderWidths(1, 1, 1, 1), ring.BorderWidths);
            Assert.Equal((Blue, 0), (ring.BorderColor, (int)ring.Fill.A));
            Assert.Equal((10f, 10f, 50f, 50f), (layout.X, layout.Y, layout.Width, layout.Height));
            Assert.Equal([Gray, default], after.Select(s => s.BorderColor));
        });

    /// <summary>
    /// The rings of nested nodes are each drawn after their own node's children, the innermost first, past the 8 the draw holds
    /// before it grows its stack (WindowFrames._rings; PR #1072's review, O3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 10 boxes, each inside the one before at (2, 2), the first (10, 10, 80 x 80) and each 4 smaller, each with a checked look of
    ///   a ring of 1 in its own color (1 to 10) and in the checked state. Nothing else draws.
    ///
    /// Steps:
    /// - Draw and read the shapes. Clear the checked state of all; draw and read them.
    ///
    /// Expected:
    /// - 10 rings: the colors 10 to 1 in this order, each at its own box's rectangle; then none.
    /// </remarks>
    [Fact]
    public void DisplayList_NestedRings_AreDrawnInnermostFirst_PastTheStacksFirstSize() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            var boxes = new NodeHandle[10];
            NodeHandle parent = scene.Root;
            for (int i = 0; i < boxes.Length; i++)
            {
                float side = 80 - (4 * i);
                boxes[i] = parent = scene.Place(parent, i == 0 ? 10 : 2, i == 0 ? 10 : 2, side, side);
                scene.Tree.SetCheckedStyle(parent, new PaintStyle { InnerRing = new InnerRing(Color.FromRgb((uint)(i + 1)), 1) });
                scene.Tree.SetPseudoState(parent, PseudoState.Checked, on: true);
            }

            scene.Start();
            List<ShapeCommand> rings = Shapes(scene);
            foreach (NodeHandle box in boxes)
            {
                scene.Tree.SetPseudoState(box, PseudoState.Checked, on: false);
            }

            scene.Draw();
            List<ShapeCommand> none = Shapes(scene);

            Assert.Equal(Enumerable.Range(1, 10).Reverse().Select(n => Color.FromRgb((uint)n)), rings.Select(r => r.BorderColor));
            Assert.Equal(
                Enumerable.Range(0, 10).Reverse().Select(i => (10f + (2 * i), 10f + (2 * i), 80f - (4 * i))),
                rings.Select(r => (r.X, r.Y, r.Width))
            );
            Assert.Empty(none);
        });

    /// <summary>
    /// Of two states that each set a ring, the stronger one's ring is drawn, in the order the looks lie over each other: the
    /// focus-visible ring over the hovered one, and the hovered one alone when focus-visible ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable box (10, 10, 50 x 50) with a hovered look of a green ring of 1 and a focus-visible look of a blue ring of 2.
    ///   The window is active.
    ///
    /// Steps:
    /// - Move over the box and Tab to it; read whether it is hovered and focus-visible; draw and read the shapes. Press and release it, which ends focus-visible; draw and read
    ///   them.
    ///
    /// Expected:
    /// - Both states; one ring, blue, of 2; then one ring, green, of 1.
    /// </remarks>
    [Fact]
    public void DisplayList_TwoStatesRings_DrawTheStrongerOne() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetHoveredStyle(box, new PaintStyle { InnerRing = new InnerRing(Green, 1) });
            scene.Tree.SetFocusVisibleStyle(box, new PaintStyle { InnerRing = new InnerRing(Blue, 2) });
            scene.Start();

            scene.Move(20, 20);
            Assert.True(scene.Tab());
            scene.Draw();
            List<ShapeCommand> both = Shapes(scene);
            bool states = scene.Has(box, PseudoState.Hovered | PseudoState.FocusVisible);
            scene.Press(20, 20);
            scene.Release(20, 20);
            scene.Draw();
            List<ShapeCommand> hovered = Shapes(scene);

            Assert.True(states);
            Assert.Equal([(Blue, new BorderWidths(2, 2, 2, 2))], both.Select(r => (r.BorderColor, r.BorderWidths)));
            Assert.Equal([(Green, new BorderWidths(1, 1, 1, 1))], hovered.Select(r => (r.BorderColor, r.BorderWidths)));
        });

    /// <summary>
    /// A ring with a second color draws a second ring of the same width just inside the first, rounded by the first's radii less its
    /// width (design §13.1, "High contrast"; WinUI's focus visual of two brushes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable gray box (10, 10, 50 x 50) with corners of 6 and no border, and a focus-visible look of a blue ring of 2 with red
    ///   inside. The window is active.
    ///
    /// Steps:
    /// - Tab to the box, draw, and read the shapes.
    ///
    /// Expected:
    /// - The box, then a blue ring at (10, 10, 50 x 50) with corners of 6 and a border of 2, then a red ring at (12, 12, 46 x 46) with
    ///   corners of 4 and a border of 2; neither ring is filled.
    /// </remarks>
    [Fact]
    public void DisplayList_TwoColorRing_DrawsTheSecondInsideTheFirst() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, new Paint(Gray));
            scene.Tree.SetCornerRadii(box, new CornerRadii(6));
            scene.Tree.SetFocusVisibleStyle(box, new PaintStyle { InnerRing = new InnerRing(Blue, 2, Red) });
            scene.Start();

            Assert.True(scene.Tab());
            scene.Draw();
            List<ShapeCommand> shapes = Shapes(scene);

            Assert.Equal(3, shapes.Count);
            Assert.Equal(Gray, shapes[0].Fill);
            (ShapeCommand outer, ShapeCommand inner) = (shapes[1], shapes[2]);
            Assert.Equal((10f, 10f, 50f, 50f), (outer.X, outer.Y, outer.Width, outer.Height));
            Assert.Equal((new CornerRadii(6), new BorderWidths(2, 2, 2, 2)), (outer.Radii, outer.BorderWidths));
            Assert.Equal((12f, 12f, 46f, 46f), (inner.X, inner.Y, inner.Width, inner.Height));
            Assert.Equal((new CornerRadii(4), new BorderWidths(2, 2, 2, 2)), (inner.Radii, inner.BorderWidths));
            Assert.Equal((Blue, Red, 0, 0), (outer.BorderColor, inner.BorderColor, (int)outer.Fill.A, (int)inner.Fill.A));
        });

    /// <summary>
    /// A ring with a second color of its own width draws the second at that width, just inside the first: Fluent's circular tab, an
    /// outer ring of 2 and an inner one of 1 (design §13.1, "円の形のタブの内側の輪").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable gray box (10, 10, 50 x 50) with corners of 6 and no border, and a focus-visible look of a blue ring of 2 with a
    ///   red ring of 1 inside. The window is active.
    ///
    /// Steps:
    /// - Tab to the box, draw, and read the shapes.
    ///
    /// Expected:
    /// - The box, then a blue ring at (10, 10, 50 x 50) with corners of 6 and a border of 2, then a red ring at (12, 12, 46 x 46) with
    ///   corners of 4 and a border of 1.
    /// </remarks>
    [Fact]
    public void DisplayList_RingWithAnInsideWidth_DrawsTheSecondAtItsOwnWidth() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, new Paint(Gray));
            scene.Tree.SetCornerRadii(box, new CornerRadii(6));
            scene.Tree.SetFocusVisibleStyle(box, new PaintStyle { InnerRing = new InnerRing(Blue, 2, Red, InsideWidth: 1) });
            scene.Start();

            Assert.True(scene.Tab());
            scene.Draw();
            List<ShapeCommand> shapes = Shapes(scene);

            Assert.Equal(3, shapes.Count);
            (ShapeCommand outer, ShapeCommand inner) = (shapes[1], shapes[2]);
            Assert.Equal((new CornerRadii(6), new BorderWidths(2, 2, 2, 2), Blue), (outer.Radii, outer.BorderWidths, outer.BorderColor));
            Assert.Equal((12f, 12f, 46f, 46f), (inner.X, inner.Y, inner.Width, inner.Height));
            Assert.Equal((new CornerRadii(4), new BorderWidths(1, 1, 1, 1), Red), (inner.Radii, inner.BorderWidths, inner.BorderColor));
        });

    /// <summary>
    /// A ring with an inset lies that far in from the border on every side, or at the sides by their own insets, each corner less the
    /// smaller inset of its two sides, and its second color as far in again; an inset of 0 draws it just inside the border, and a hit
    /// anywhere in the box, the inset's band too, finds the box (Issue #1800, after WinUI's FocusVisualMargin).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable gray box (10, 10, 50 x 50) with corners of 6 and no border, and a focus-visible look of a blue ring of 2 with a
    ///   red ring of 1 inside, at the inset given, and at the left and right insets given (l and r; the inset where none). The window
    ///   is active.
    ///
    /// Steps:
    /// - Tab to the box, draw, and read the shapes; hit the pixels (10, 35) and (59, 35), the first and the last columns of the box.
    ///
    /// Expected:
    /// - The box, then a blue ring at (10 + l, 10 + i), 50 − l − r by 50 − 2i, with corners of 6 − min(l, i) at the left and
    ///   6 − min(r, i) at the right and a border of 2, then a red ring at (12 + l, 12 + i), 46 − l − r by 46 − 2i, with corners 2 less
    ///   and a border of 1; both hits find the box.
    /// </remarks>
    /// <param name="inset">The ring's inset.</param>
    /// <param name="insetLeft">The ring's left inset; <see langword="null"/> for none.</param>
    /// <param name="insetRight">The ring's right inset; <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(0f, null, null)]
    [InlineData(1f, null, null)]
    [InlineData(1f, 9f, 3f)]
    [InlineData(2f, 1f, null)]
    public void DisplayList_RingWithAnInset_LiesThatFarIn(float inset, float? insetLeft, float? insetRight) =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle box = scene.Focusable(scene.Root, 10, 10, 50, 50);
            scene.Tree.SetBackground(box, new Paint(Gray));
            scene.Tree.SetCornerRadii(box, new CornerRadii(6));
            scene.Tree.SetFocusVisibleStyle(box, new PaintStyle { InnerRing = new InnerRing(Blue, 2, Red, 1, inset, insetLeft, insetRight) });
            scene.Start();

            Assert.True(scene.Tab());
            scene.Draw();
            List<ShapeCommand> shapes = Shapes(scene);
            NodeHandle start = scene.Frames.List.HitTest(10, 35);
            NodeHandle end = scene.Frames.List.HitTest(59, 35);

            Assert.Equal(3, shapes.Count);
            (ShapeCommand outer, ShapeCommand inner) = (shapes[1], shapes[2]);
            (float i, float l, float r) = (inset, insetLeft ?? inset, insetRight ?? inset);
            (float cl, float cr) = (Math.Min(l, i), Math.Min(r, i));
            Assert.Equal((10 + l, 10 + i, 50 - l - r, 50 - (2 * i)), (outer.X, outer.Y, outer.Width, outer.Height));
            Assert.Equal(
                (new CornerRadii(6 - cl, 6 - cr, 6 - cr, 6 - cl), new BorderWidths(2, 2, 2, 2), Blue),
                (outer.Radii, outer.BorderWidths, outer.BorderColor)
            );
            Assert.Equal((12 + l, 12 + i, 46 - l - r, 46 - (2 * i)), (inner.X, inner.Y, inner.Width, inner.Height));
            Assert.Equal(
                (new CornerRadii(4 - cl, 4 - cr, 4 - cr, 4 - cl), new BorderWidths(1, 1, 1, 1), Red),
                (inner.Radii, inner.BorderWidths, inner.BorderColor)
            );
            Assert.Equal((box, box), (start, end));
        });

    /// <summary>
    /// Showing and hiding a focus-visible ring with an inset allocates nothing (design §11.6; Issue #1800).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two focusable boxes, a with a focus-visible ring of 2 at an inset of 1 and corners of 4, and b; the window is active; 20
    ///   iterations to warm the path.
    ///
    /// Steps:
    /// - Each iteration: focus b and Tab to a, and draw; focus b by a press, and draw. Measure 1,000 iterations.
    ///
    /// Expected:
    /// - 0 bytes in every window, and a was focus-visible, with its ring drawn, in each iteration (the drawn ring is read in
    ///   DisplayList_RingWithAnInset_LiesThatFarIn, whose list of shapes would allocate here).
    /// </remarks>
    [Fact]
    public void SteadyState_RingWithAnInset_AllocatesNothing() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle b = scene.Focusable(scene.Root, 0, 0, 20, 20);
            NodeHandle a = scene.Focusable(scene.Root, 30, 0, 40, 20);
            scene.Tree.SetCornerRadii(a, new CornerRadii(4));
            scene.Tree.SetFocusVisibleStyle(a, new PaintStyle { InnerRing = new InnerRing(Blue, 2, Inset: 1) });
            scene.Start();
            int ringed = 0;

            void Iteration()
            {
                _ = scene.Tree.MainWindow.Focus.Focus(b);
                _ = scene.Tab();
                scene.Draw();
                ringed += (scene.Tree.Nodes.GetRef(a).Pseudo & PseudoState.FocusVisible) != 0 ? 1 : 0;
                scene.Press(10, 10);
                scene.Release(10, 10);
                scene.Draw();
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration();
            }

            ringed = 0;
            int runs = PerformanceAssert.DoesNotAllocate(1_000, _ => Iteration());

            // The helper runs 100 unmeasured iterations before the 1,000, and a window again when a background GC overlapped it.
            Assert.Equal(runs, ringed);
        });

    /// <summary>
    /// A style keeps its foreground, opacity, transform, and ring as packed values, and each still reads as set or unset: a value set
    /// reads back, one set to <see langword="null"/> reads unset, a ring's second color and its width read back set or unset, two styles with the
    /// same values are equal, a ring's insets read back, unset sides unset, a side of 0 set, and make the style differ, the visibility reads back beside them, an inset outside 0 to 63.5
    /// or between quarters is refused, an opacity or a second ring's width of NaN is refused, none equals none and −0 equals 0, and the
    /// style stays 80 bytes (96 before row T14), within the state looks' bounds (design §13.1, "The two remaining
    /// parts of focus-visible").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A style with a red foreground, an opacity of 0.5, a scale of 2, and a blue ring of 1.5 with a red second color.
    ///
    /// Steps:
    /// - Read its values; make a copy with each set to <see langword="null"/>; make a copy whose ring has no second color; make a copy
    ///   whose ring is 2 wide with red inside 1 wide, one with that ring at an inset of 1, and one at an inset of 1 with 9 at the left
    ///   and 3 at the right; make rings at the insets −1, 64, and 0.1; make a style of opacity NaN and a ring whose second width is NaN;
    ///   make two empty styles, and styles of opacity and second width −0 and 0; make the same style again; read the size of a style.
    ///
    /// Expected:
    /// - Red, 0.5, the scale, and the ring of 1.5 with red inside and no width of its own; the copy reads four unsets and equals an
    ///   empty style; the ring of the other copy reads no second color; a ring of 2 with red inside 1 wide reads back, at an inset of 1 too with no side insets, which differs from the one
    ///   without it and hashes apart, and with its side insets of 9 and 3, which differs from the one without them; each of the three
    ///   insets throws ArgumentOutOfRangeException, and so do an opacity and a second ring's width of NaN; two styles of none are equal
    ///   and hash alike, and an opacity and a second width of −0 equal those of 0; the two same styles are equal; the size is at most 80 bytes.
    /// </remarks>
    [Fact]
    public void PaintStyle_PackedValues_ReadAsSetOrUnset()
    {
        var style = new PaintStyle
        {
            Foreground = Red,
            Opacity = 0.5f,
            Transform = Matrix3x2.CreateScale(2),
            InnerRing = new InnerRing(Blue, 1.5f, Red),
        };

        PaintStyle cleared = style with { Foreground = null, Opacity = null, Transform = null, InnerRing = null };
        PaintStyle single = style with { InnerRing = new InnerRing(Blue, 1.5f) };

        Assert.Equal(
            (Red, 0.5f, Matrix3x2.CreateScale(2), new InnerRing(Blue, 1.5f, Red)),
            (style.Foreground, style.Opacity, style.Transform, style.InnerRing)
        );
        Assert.Equal((null, null, null, null), (cleared.Foreground, cleared.Opacity, cleared.Transform, cleared.InnerRing));
        Assert.Equal(default(PaintStyle), cleared);
        Assert.Equal(new InnerRing(Blue, 1.5f), single.InnerRing);
        Assert.Null(single.InnerRing?.Inside);
        Assert.Null(style.InnerRing?.InsideWidth);
        Assert.Equal(new InnerRing(Blue, 2, Red, 1), (style with { InnerRing = new InnerRing(Blue, 2, Red, 1) }).InnerRing);
        PaintStyle inset = style with { InnerRing = new InnerRing(Blue, 2, Red, 1, Inset: 1) };
        Assert.Equal(new InnerRing(Blue, 2, Red, 1, 1), inset.InnerRing);
        Assert.NotEqual(style with { InnerRing = new InnerRing(Blue, 2, Red, 1) }, inset);
        Assert.NotEqual(new InnerRing(Blue, 2).GetHashCode(), new InnerRing(Blue, 2, Inset: 1).GetHashCode());
        Assert.Equal((null, null), (inset.InnerRing?.InsetLeft, inset.InnerRing?.InsetRight));
        PaintStyle sides = style with { InnerRing = new InnerRing(Blue, 2, Red, 1, 1, 9, 3) };
        Assert.Equal(new InnerRing(Blue, 2, Red, 1, 1, 9, 3), sides.InnerRing);
        Assert.NotEqual(inset, sides);
        Assert.Throws<ArgumentOutOfRangeException>(() => style with { InnerRing = new InnerRing(Blue, 2, Inset: -1) });
        PaintStyle ends = style with { InnerRing = new InnerRing(Blue, 2, InsetLeft: 0, InsetRight: 63.5f), Visibility = Visibility.Hidden };
        Assert.Equal((0f, 63.5f, Visibility.Hidden), (ends.InnerRing?.InsetLeft, ends.InnerRing?.InsetRight, ends.Visibility));
        Assert.Throws<ArgumentOutOfRangeException>(() => style with { InnerRing = new InnerRing(Blue, 2, InsetLeft: 63.75f) });
        Assert.Throws<ArgumentOutOfRangeException>(() => style with { InnerRing = new InnerRing(Blue, 2, InsetLeft: 64) });
        Assert.Throws<ArgumentOutOfRangeException>(() => style with { InnerRing = new InnerRing(Blue, 2, InsetRight: 0.1f) });
        Assert.Throws<ArgumentOutOfRangeException>(() => style with { Opacity = float.NaN });
        Assert.Throws<ArgumentOutOfRangeException>(() => style with { InnerRing = new InnerRing(Blue, 2, Red, float.NaN) });
        Assert.Equal(default(PaintStyle), new PaintStyle { Opacity = null, InnerRing = null });
        Assert.Equal(default(PaintStyle).GetHashCode(), new PaintStyle { Opacity = null }.GetHashCode());
        Assert.Equal(
            new PaintStyle { Opacity = 0, InnerRing = new InnerRing(Blue, 2, Red, 0) },
            new PaintStyle { Opacity = -0f, InnerRing = new InnerRing(Blue, 2, Red, -0f) }
        );
        Assert.Equal(
            new PaintStyle
            {
                Foreground = Red,
                Opacity = 0.5f,
                Transform = Matrix3x2.CreateScale(2),
                InnerRing = new InnerRing(Blue, 1.5f, Red),
            },
            style
        );
        Assert.InRange(System.Runtime.CompilerServices.Unsafe.SizeOf<PaintStyle>(), 0, 80);
    }

    // The shapes the last frame drew, in order.
    private static List<ShapeCommand> Shapes(Scene scene)
    {
        var shapes = new List<ShapeCommand>();
        DisplayListReader reader = scene.Frames.List.GetReader();
        while (reader.TryNext(out CommandTag tag))
        {
            switch (tag)
            {
                case CommandTag.Shape:
                    shapes.Add(reader.ReadShape());
                    break;
                case CommandTag.FillRect:
                    _ = reader.ReadFillRect();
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

        return shapes;
    }
}
