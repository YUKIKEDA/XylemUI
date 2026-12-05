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
            (bool, bool) marked = (scene.Tree.PaintUpdates.Contains(styled), scene.Tree.PaintUpdates.Contains(plain));
            scene.Draw();
            scene.Tree.SetCheckedStyle(plain, new PaintStyle { Background = Blue });

            Assert.Equal((true, false), marked);
            Assert.Contains(plain, scene.Tree.PaintUpdates);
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
                order.Add(scene.Tree.Focus.Focused);
            }

            Tab();
            Tab();
            Tab();
            Tab(shift: true);
            Tab(shift: true);
            scene.Press(35, 5);
            scene.Release(35, 5);
            NodeHandle pressed = scene.Tree.Focus.Focused;
            Tab();
            Assert.True(scene.Tree.Focus.Focus(b));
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
            NodeHandle none = scene.Tree.Focus.Focused;
            Assert.True(scene.Tree.Focus.Focus(box));
            (bool, bool) fromBox = (scene.Tab(), scene.Tab(shift: true));

            Assert.False(empty);
            Assert.True(none.IsNone);
            Assert.Equal((false, false), fromBox);
            Assert.Equal(box, scene.Tree.Focus.Focused);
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
            NodeHandle pressed = scene.Tree.Focus.Focused;
            _ = scene.Key(Key.Down);
            Assert.True(scene.Tab());
            NodeHandle next = scene.Tree.Focus.Focused;
            Assert.True(scene.Tab(shift: true));
            NodeHandle back = scene.Tree.Focus.Focused;
            Assert.True(scene.Tree.Focus.Focus(a));
            scene.Move(56, 16);
            scene.Press(56, 16);
            scene.Release(56, 16);
            NodeHandle fromMark = scene.Tree.Focus.Focused;
            Assert.True(scene.Tree.Focus.Focus(a));
            bool focused = scene.Tree.Focus.Focus(cell);

            Assert.Equal((cell, c, cell, cell), (pressed, next, back, fromMark));
            Assert.True(focused);
            Assert.True(scene.Has(cell, PseudoState.Disabled | PseudoState.Focused));
            Assert.Equal(["grid down from grid", "grid key from cell", "grid down from grid"], log);
            Assert.Equal(4, focusIns);
            Assert.NotEqual(mark, cell);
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
            Assert.True(scene.Tree.Focus.Focus(cell));

            scene.Tree.SetDisabled(cell, true);
            (NodeHandle, int) ownMark = (scene.Tree.Focus.Focused, focusOuts);
            scene.Tree.SetDisabled(grid, true);
            (bool, int) ancestors = (scene.Tree.Focus.Focused.IsNone, focusOuts);
            var tabs = new List<NodeHandle>();
            for (int i = 0; i < 2; i++)
            {
                Assert.True(scene.Tab());
                tabs.Add(scene.Tree.Focus.Focused);
            }

            bool refused = !scene.Tree.Focus.Focus(cell);
            scene.Tree.SetDisabled(grid, false);

            Assert.Equal((cell, 0), ownMark);
            Assert.Equal((true, 1), ancestors);
            Assert.Equal([a, a], tabs);
            Assert.True(refused);
            Assert.True(scene.Tree.Focus.Focus(cell));
        });

    /// <summary>
    /// The tree counts the nodes with the mark that takes the focus while disabled, once each, and forgets a node when it is freed:
    /// with none, a press looks for no disabled node under the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A tree with two boxes.
    ///
    /// Steps:
    /// - Mark the first twice and the second once; remove the first.
    ///
    /// Expected:
    /// - 1, 1, 2, then 1.
    /// </remarks>
    [Fact]
    public void FocusableWhenDisabled_IsCountedOnceAndForgottenWhenTheNodeIsFreed() =>
        ui.Invoke(() =>
        {
            var scene = new Scene();
            NodeHandle first = scene.Place(scene.Root, 0, 0, 20, 20);
            NodeHandle second = scene.Place(scene.Root, 30, 0, 20, 20);
            var counts = new List<int>();

            scene.Tree.SetFocusableWhenDisabled(first);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.SetFocusableWhenDisabled(first);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.SetFocusableWhenDisabled(second);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);
            scene.Tree.Remove(first);
            counts.Add(scene.Tree.FocusableWhenDisabledNodes);

            Assert.Equal([1, 1, 2, 1], counts);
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

            void Iteration(int index)
            {
                scene.Tree.SetPseudoState(box, PseudoState.Checked, on: true);
                scene.Scheduler.Run();
                scene.Tree.SetPseudoState(box, PseudoState.Checked, on: false);
                scene.Scheduler.Run();
                _ = scene.Tree.Focus.Focus(a);
                _ = scene.Tab();
                tabbedToC += scene.Tree.Focus.Focused == c ? 1 : 0;
                scene.Press(120, 20);
                scene.Release(120, 20);
                scene.Scheduler.Run();
                onCell += scene.Tree.Focus.Focused == cell ? 1 : 0;
            }

            for (int i = 0; i < 20; i++)
            {
                Iteration(i);
            }

            (tabbedToC, onCell) = (0, 0);
            int runs = PerformanceAssert.DoesNotAllocate(1_000, Iteration);

            // The helper runs 100 unmeasured iterations before the 1,000, and a window again when a background GC overlapped it.
            Assert.Equal((runs, runs), (tabbedToC, onCell));
        });
}
