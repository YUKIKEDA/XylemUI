using System.Globalization;
using System.Runtime.CompilerServices;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The split view (row B3, design §13.1, "The container group", "SplitView") in a headless window: the drag and its bounds, the keys
// of the table, the pane a splitter acts on, collapsing, the double click, Escape during a drag, what assistive technology reads and
// sets, the panes as the items change, the look's signals, and the allocations of a drag, the keys, and a resize. The view is at
// (0, 0), 100 high; its lines are 2 thick, so that three panes of weight 1 in a view 304 wide are 100 each, at x 0, 102, and 204,
// and the first band, 8 wide, spans x 97 to 105 around the first line's center at 101.
public sealed class SplitViewTests
{
    /// <summary>
    /// A drag writes the weights of the two panes beside the splitter, so that they change by the distance and the third keeps its size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three panes of weight 1 in a view 304 wide.
    ///
    /// Steps:
    /// - Press the first band at x 101; move to x 141, then to x 121, each with its frame; release.
    ///
    /// Expected:
    /// - The panes are 120, 80, and 100 wide; the weights 1.2, 0.8, and 1: each move goes from the press, not from the move before;
    ///   the splitter took the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_WritesTheTwoWeights_AndTheOtherPaneKeepsItsSize()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b"), Weight(1, "c")]);

        scene.App.Pointer.Move(101, 50);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(141, 50);
        _ = scene.App.PumpAndSettle();
        scene.Drag(-1, 121);

        Assert.Equal((120f, 80f, 100f), (scene.Width(0), scene.Width(1), scene.Width(2)));
        Assert.Equal((1.2, 0.8, 1.0), (Round(scene.Size(0)), Round(scene.Size(1)), Round(scene.Size(2))));
        Assert.Equal(scene.Band(0).Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A drag beside a pane that keeps pixels writes that pane's pixels and the weight's share of the room, so that the pane on the
    /// other side of the weight keeps its size; a pane that keeps pixels after the splitter loses what the one before gains.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pane that keeps 100 pixels, then two of weight 1, in a view 404 wide: 100, 150, and 150.
    /// - A second view 302 wide: a pane of weight 1, then one that keeps 100 pixels: 200 and 100.
    ///
    /// Steps:
    /// - Drag the first band from x 101 to x 131.
    /// - In the second view, drag the band from x 201 to x 171.
    ///
    /// Expected:
    /// - The panes are 130, 120, and 150 wide; the first pane's size is 130, the second's weight 0.8.
    /// - In the second view, 170 and 130; the second pane's size is 130, the first's weight 0.85.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_BesideAPaneThatKeepsPixels_KeepsTheFarPane()
    {
        await using Scene scene = await Scene.StartAsync([Pixels(100, "a"), Weight(1, "b"), Weight(1, "c")], width: 404);

        scene.Drag(101, 131);

        Assert.Equal((130f, 120f, 150f), (scene.Width(0), scene.Width(1), scene.Width(2)));
        Assert.Equal((130.0, 0.8), (Round(scene.Size(0)), Round(scene.Size(1))));

        await using Scene back = await Scene.StartAsync([Weight(1, "a"), Pixels(100, "b")], width: 302);
        back.Drag(201, 171);
        Assert.Equal((170f, 130f), (back.Width(0), back.Width(1)));
        Assert.Equal((0.85, 130.0), (Round(back.Size(0)), Round(back.Size(1))));
    }

    /// <summary>
    /// A drag stops at the bounds of the two panes: a minimum on one side, a maximum on the other; it does not collapse.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide (100 each); the second has the minimum 70, the first the maximum 140.
    ///
    /// Steps:
    /// - Drag the band from x 101 to x 181; read the widths. Drag it from where it is to x 1.
    ///
    /// Expected:
    /// - 130 and 70: the second pane's minimum stops it. Then 0 and 200: the first pane's minimum, 0, stops it, and it is not
    ///   collapsed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_StopsAtTheBoundsOfBothPanes()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a") with { Maximum = 140 }, Weight(1, "b") with { Minimum = 70 }], width: 202);

        scene.Drag(101, 181);
        (float, float) right = (scene.Width(0), scene.Width(1));
        scene.Drag(131, 1);

        Assert.Equal((130f, 70f), right);
        Assert.Equal((0f, 200f), (scene.Width(0), scene.Width(1)));
        Assert.False(scene.IsCollapsed(0));
    }

    /// <summary>
    /// The two arrows along the splitter's move move it by the keyboard step, the same way on the screen whichever pane it acts on;
    /// the other two arrows go to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide; the splitter has the focus; the step is 10.
    ///
    /// Steps:
    /// - Press Right; read the widths. Press Left twice; read them. Press Up and Down.
    ///
    /// Expected:
    /// - 110 and 90; then 90 and 110; Up and Down are not handled and change nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_AlongTheMove_MoveByTheStep_AndTheOthersGoOn()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b")], width: 202);
        _ = scene.App.Focus(scene.Band(0));

        _ = scene.Press(Key.Right);
        (float, float) right = (scene.Width(0), scene.Width(1));
        _ = scene.Press(Key.Left);
        _ = scene.Press(Key.Left);
        (float, float) left = (scene.Width(0), scene.Width(1));
        bool up = scene.Press(Key.Up);
        bool down = scene.Press(Key.Down);

        Assert.Equal((110f, 90f), right);
        Assert.Equal((90f, 110f), left);
        Assert.Equal((false, false), (up, down));
        Assert.Equal((90f, 110f), (scene.Width(0), scene.Width(1)));
    }

    /// <summary>
    /// A split view whose panes are one over the other moves with the up and the down arrows, and leaves the left and the right ones.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical split view 100 wide and 202 high, two panes of weight 1; the splitter has the focus.
    ///
    /// Steps:
    /// - Press Down, then Left and Right.
    ///
    /// Expected:
    /// - The panes are 110 and 90 high; Left and Right are not handled; the splitter's line runs across, as assistive technology
    ///   reads its orientation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Vertical_MovesWithUpAndDown()
    {
        await using Scene scene = await Scene.StartAsync(
            [Weight(1, "a"), Weight(1, "b")],
            width: 100,
            height: 202,
            options: new SplitViewOptions { Orientation = SemanticsOrientation.Vertical }
        );
        _ = scene.App.Focus(scene.Band(0));

        _ = scene.Press(Key.Down);
        bool left = scene.Press(Key.Left);
        bool right = scene.Press(Key.Right);

        Assert.Equal((110f, 90f), (scene.Height(0), scene.Height(1)));
        Assert.Equal((false, false), (left, right));
        Assert.Equal(SemanticsOrientation.Horizontal, scene.App.AccessibilityOf(scene.Band(0)).Orientation);
        Assert.Equal(SemanticsOrientation.Horizontal, scene.Looks[0].Orientation);
    }

    /// <summary>
    /// Home and End give the pane the splitter acts on its smallest and its largest size: the pane before it when that one collapses,
    /// else the one after it, which Home makes smallest by moving the splitter to the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two views 202 wide of two panes of weight 1 with the minimum 30 and the maximum 150; in the first, the first pane collapses;
    ///   in the second, neither does.
    ///
    /// Steps:
    /// - In each, focus the splitter; press Home and read the widths; press End and read them.
    ///
    /// Expected:
    /// - The first view acts on the first pane: Home gives 50 and 150, since the second pane's maximum holds the first above its
    ///   minimum; End gives 150 and 50. The second view acts on the second pane: Home moves the splitter to the end, 150 and 50, where
    ///   the first pane's maximum holds the second above its minimum; End gives 50 and 150.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HomeAndEnd_GiveThePaneItActsOnItsBounds()
    {
        SplitPane Bounded(string name, bool collapsible) => Weight(1, name) with { Minimum = 30, Maximum = 150, Collapsible = collapsible };

        await using Scene front = await Scene.StartAsync([Bounded("a", true), Bounded("b", false)], width: 202);
        _ = front.App.Focus(front.Band(0));
        _ = front.Press(Key.Home);
        (float, float) frontHome = (front.Width(0), front.Width(1));
        _ = front.Press(Key.End);
        (float, float) frontEnd = (front.Width(0), front.Width(1));

        await using Scene back = await Scene.StartAsync([Bounded("a", false), Bounded("b", false)], width: 202);
        _ = back.App.Focus(back.Band(0));
        _ = back.Press(Key.Home);
        (float, float) backHome = (back.Width(0), back.Width(1));
        _ = back.Press(Key.End);
        (float, float) backEnd = (back.Width(0), back.Width(1));

        Assert.Equal(((50f, 150f), (150f, 50f)), (frontHome, frontEnd));
        Assert.Equal(((150f, 50f), (50f, 150f)), (backHome, backEnd));
    }

    /// <summary>
    /// Enter collapses the pane the splitter acts on: it is hidden, the other takes its room, its content's scope is paused, and the
    /// signal of its size stays; Enter again gives it back at that size. A splitter neither of whose panes collapses leaves Enter.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide; the first collapses and has the minimum 30, and its content runs an effect on a
    ///   signal of the test.
    ///
    /// Steps:
    /// - Focus the splitter; press Enter; read the first pane, the splitter's range, the second's width, and the size signal. Write the test's signal; read
    ///   the effect's runs. Press Enter; read the widths and the runs.
    /// - In a second view whose panes do not collapse, press Enter.
    ///
    /// Expected:
    /// - The first pane is hidden, the splitter's value is 0 between 0 and 200, its minimum widened from 30 to the value (design
    ///   §13.1, the sixth implementation's question 18), the second is 200 wide, the size is still 1, the collapsed signal is true, and the effect did not run. Then 100 and 100, and the effect ran once on its resume. Enter is not handled in the second view.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_CollapsesThePane_AndGivesItBack()
    {
        var tick = Signal.Create(0);
        var runs = new StrongBox<int>();
        await using Scene scene = await Scene.StartAsync(
            [Weight(1, "a") with { Collapsible = true, Minimum = 30 }, Weight(1, "b")],
            width: 202,
            content: i =>
            {
                if (i == 0)
                {
                    _ = Effect.Create(() =>
                    {
                        _ = tick.Get();
                        runs.Value++;
                    });
                }

                return Box();
            }
        );
        _ = scene.App.Focus(scene.Band(0));
        int before = runs.Value;

        _ = scene.Press(Key.Enter);
        bool hidden = scene.App.Tree.Nodes.GetRef(scene.Panel(0)).Layout.Style.Hidden;
        SemanticsRange? range = scene.App.AccessibilityOf(scene.Band(0)).Range;
        (float, double, bool) collapsed = (scene.Width(1), scene.Size(0), scene.IsCollapsed(0));
        tick.Set(1);
        _ = scene.App.PumpAndSettle();
        int paused = runs.Value - before;
        _ = scene.Press(Key.Enter);

        Assert.True(hidden);
        Assert.Equal(new SemanticsRange(0, 200, 0, 10), range);
        Assert.Equal((200f, 1.0, true), collapsed);
        Assert.Equal(0, paused);
        Assert.Equal((100f, 100f), (scene.Width(0), scene.Width(1)));
        Assert.Equal(1, runs.Value - before);

        await using Scene fixedPanes = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b")], width: 202);
        _ = fixedPanes.App.Focus(fixedPanes.Band(0));
        Assert.False(fixedPanes.Press(Key.Enter));
    }

    /// <summary>
    /// A collapsed pane gives its room to the other panes, whatever their weights add up to, and the focus in its content leaves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weights 0.5 and 0.25 in a view 202 wide; the first collapses, and its content can take the focus, which it has.
    ///
    /// Steps:
    /// - Read the widths. Focus the splitter, then the content; collapse the first pane with its signal; read the second's width and
    ///   the focus.
    ///
    /// Expected:
    /// - 133.333 and 66.667, as the weights' shares of 200; then 200, and the content does not have the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Collapse_GivesTheOthersTheRoom_AndTakesTheFocus()
    {
        var collapsed = Signal.Create(false);
        var inside = new NodeHandleBox();
        await using Scene scene = await Scene.StartAsync(
            [Weight(0.5, "a") with { Collapsible = true, IsCollapsed = collapsed }, Weight(0.25, "b")],
            width: 202,
            content: i =>
            {
                Element box = Box();
                if (i == 0)
                {
                    inside.Node = box.Focusable().Node;
                }

                return box;
            }
        );

        (float, float) shown = (scene.Width(0), scene.Width(1));
        _ = scene.App.Focus(new Element(scene.App.Tree, inside.Node));
        bool focused = scene.App.Tree.MainWindow.Focus.Focused == inside.Node;
        collapsed.Set(true);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((133.333f, 66.667f), shown);
        Assert.True(focused);
        Assert.Equal(200f, scene.Width(1));
        Assert.NotEqual(inside.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A move of the splitter of a collapsed pane gives the pane back first, then moves from where it comes back: an arrow, and a
    /// drag. The app's own signal collapses a pane too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide; the first collapses by the app's signal, which the test sets.
    ///
    /// Steps:
    /// - Set the signal; read the second pane's width. Focus the splitter and press Right; read the signal and the widths.
    /// - Set the signal again; drag the band from x 1 (its place over the collapsed pane) to x 21.
    ///
    /// Expected:
    /// - 200; then false, 110 and 90. Then false, and 130 and 70: the drag moved from where the pane came back, 110, by 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MoveOfACollapsedPane_GivesItBackFirst()
    {
        var collapsed = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(
            [Weight(1, "a") with { Collapsible = true, IsCollapsed = collapsed }, Weight(1, "b")],
            width: 202
        );

        collapsed.Set(true);
        _ = scene.App.PumpAndSettle();
        float alone = scene.Width(1);
        _ = scene.App.Focus(scene.Band(0));
        _ = scene.Press(Key.Right);
        (bool, float, float) arrow = (collapsed.Peek(), scene.Width(0), scene.Width(1));
        collapsed.Set(true);
        _ = scene.App.PumpAndSettle();
        scene.Drag(1, 21);

        Assert.Equal(200f, alone);
        Assert.Equal((false, 110f, 90f), arrow);
        Assert.Equal((false, 130f, 70f), (collapsed.Peek(), scene.Width(0), scene.Width(1)));
    }

    /// <summary>
    /// Escape during a drag gives the two panes back their sizes and their collapse from the press and ends the drag; with no drag,
    /// Escape goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide; the first collapses and is collapsed.
    ///
    /// Steps:
    /// - Press Escape on the focused splitter. Press the band at x 1, move to x 41, press Escape; move to x 61; release.
    ///
    /// Expected:
    /// - The first Escape is not handled. After the second, the first pane is collapsed again with its size 1, the second's size is
    ///   1, the look shows no drag, and the move after it changes nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_DuringADrag_GivesTheSizesBack()
    {
        await using Scene scene = await Scene.StartAsync(
            [Weight(1, "a") with { Collapsible = true, IsCollapsed = Signal.Create(true) }, Weight(1, "b")],
            width: 202
        );
        _ = scene.App.Focus(scene.Band(0));

        bool idle = scene.Press(Key.Escape);
        scene.App.Pointer.Move(1, 50);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(41, 50);
        _ = scene.App.PumpAndSettle();
        bool moved = !scene.IsCollapsed(0);
        bool cancelled = scene.Press(Key.Escape);
        scene.App.Pointer.Move(61, 50);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.False(idle);
        Assert.True(moved);
        Assert.True(cancelled);
        Assert.Equal((true, 1.0, 1.0), (scene.IsCollapsed(0), scene.Size(0), scene.Size(1)));
        Assert.False(scene.Looks[0].IsDragging.Get());
    }

    /// <summary>
    /// A double click on a band gives its two panes the sizes they were made with, whatever the other panes have.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three panes of weight 1 in a view 304 wide.
    ///
    /// Steps:
    /// - Drag the first band from x 101 to x 131, and the second, then centered at x 203, to x 223; double-click the first band at
    ///   x 131.
    ///
    /// Expected:
    /// - The first two panes' sizes are 1 again; the third keeps the weight the second drag gave it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DoubleClick_GivesTheTwoPanesTheirFirstSizes()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b"), Weight(1, "c")]);
        scene.Drag(101, 131);
        scene.Drag(203, 223);
        double third = scene.Size(2);

        scene.App.Pointer.Click(131, 50);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1.0, 1.0, third), (scene.Size(0), scene.Size(1), scene.Size(2)));
        Assert.Equal(0.8, Round(third));
    }

    /// <summary>
    /// Assistive technology reads a splitter as a separator whose line runs down, named and controlled by the pane it acts on, with
    /// that pane's size as its value between the sizes the splitter can give it, and the keyboard step. It cannot set the value yet:
    /// the tree takes a separator's value as read-only, as AccessKit does until row AX2 brings its fix (design §13.1, round 3's
    /// question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide, named "Files" and "Editor"; the first does not collapse, so that the splitter acts
    ///   on the second, whose minimum is 40; the first's minimum is 20.
    ///
    /// Steps:
    /// - Read the band's information and the second pane's. Set the value 60 through the tree; increment it; read the widths.
    /// - Call the band's handler of a value set, which the tree calls once row AX2 lets a separator be written, with 60.
    ///
    /// Expected:
    /// - Separator, "Editor", vertical, controls the second panel, which is a group named "Editor"; the value 100, between 40 and
    ///   180, the step 10, focusable. The widths are still 100 and 100.
    /// - The handler gives the second pane 60: the widths are 140 and 60.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_OfTheSplitter()
    {
        await using Scene scene = await Scene.StartAsync(
            [Weight(1, "Files") with { Minimum = 20 }, Weight(1, "Editor") with { Minimum = 40 }],
            width: 202
        );

        AccessibilityNodeInfo read = scene.App.AccessibilityOf(scene.Band(0));
        AccessibilityNodeInfo pane = scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.Panel(1)));
        AccessibilityTree tree = scene.App.AccessibilityTree();
        _ = scene.App.PumpAndSettle();
        AccessibilityNode node = tree.Find(scene.Band(0).Node)!;
        tree.SetRangeValue(node, 60);
        tree.Increment(node);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            (SemanticsRole.Separator, "Editor", SemanticsOrientation.Vertical, true),
            (read.Role, read.Name, read.Orientation, read.IsFocusable)
        );
        Assert.Equal(scene.Panel(1), Assert.Single(read.Controls).Node);
        Assert.Equal(new SemanticsRange(40, 180, 100, 10), read.Range);
        Assert.Equal((SemanticsRole.Group, "Editor"), (pane.Role, pane.Name));
        Assert.Equal((100f, 100f), (scene.Width(0), scene.Width(1)));

        scene.App.Tree.AccessibilityHandlersOf(scene.Band(0).Node)!.SetRangeValue!(60);
        _ = scene.App.PumpAndSettle();
        Assert.Equal((140f, 60f), (scene.Width(0), scene.Width(1)));
    }

    /// <summary>
    /// A splitter whose pane has no name is a fault a debug build reports when the accessibility tree is written; a release build
    /// writes it with no name.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes with no name.
    ///
    /// Steps:
    /// - Make the accessibility tree.
    ///
    /// Expected:
    /// - Debug: an invariant failure. Release: the splitter has no name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_OfAPaneWithNoName_IsReportedInDebug()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, null), Weight(1, null)], width: 202);

#if DEBUG
        Exception failed = Assert.ThrowsAny<Exception>(() => scene.App.AccessibilityTree());
        Assert.Equal("InvariantViolationException", failed.GetType().Name);
#else
        Assert.Null(scene.App.AccessibilityOf(scene.Band(0)).Name);
#endif
    }

    /// <summary>
    /// The panes follow the items: a new key makes a pane and a splitter, a key that leaves disposes its pane's scope and a splitter,
    /// one pane fills the view with no splitter, and no pane shows nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide, whose contents count their cleanups.
    ///
    /// Steps:
    /// - Add a third item; read the splitters and the widths. Take out the first; read the cleanups and the splitters. Take out
    ///   the second; read the width of the one left. Take out the last.
    ///
    /// Expected:
    /// - Two splitters, and widths 66, 66, and 66; then one cleanup and one splitter; then 202 and no splitter; then no child.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Panes_FollowTheItems()
    {
        var cleanups = new StrongBox<int>();
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b"), Weight(1, "c")], width: 202, count: 2, content: _ =>
        {
            Scope.OnCleanup(() => cleanups.Value++);
            return Box();
        });

        scene.Items.Set([0, 1, 2]);
        _ = scene.App.PumpAndSettle();
        (int, float, float, float) three = (scene.Bands(), scene.Width(0), scene.Width(1), scene.Width(2));
        scene.Items.Set([1, 2]);
        _ = scene.App.PumpAndSettle();
        (int, int) two = (cleanups.Value, scene.Bands());
        scene.Items.Set([2]);
        _ = scene.App.PumpAndSettle();
        (float, int) one = (scene.App.Tree.GetRect(scene.Panel(2)).Width, scene.Bands());
        scene.Items.Set([]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((2, 66f, 66f, 66f), three);
        Assert.Equal((1, 1), two);
        Assert.Equal((202f, 0), one);
        Assert.True(scene.App.Tree.Nodes.GetRef(scene.View.Node).FirstChild.IsNone);
    }

    /// <summary>
    /// Content an outer scope owns leaves the tree alive when its key leaves the items, and the focus in it leaves with it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes in a view 202 wide; the second's content is a box the app's scope owns, which can take the focus and has it.
    ///
    /// Steps:
    /// - Take the second item out; read the box and the focus.
    ///
    /// Expected:
    /// - The box is alive with no parent, and nothing has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OuterContent_LeavesAlive_WithoutTheFocus()
    {
        Element box = default;
        await using Scene scene = await Scene.StartAsync(
            [Weight(1, "a"), Weight(1, "b")],
            width: 202,
            content: i => i == 1 ? box : Box(),
            outer: () => box = Box().Focusable()
        );
        _ = scene.App.Focus(box);
        bool focused = scene.App.Tree.MainWindow.Focus.Focused == box.Node;

        scene.Items.Set([0]);
        _ = scene.App.PumpAndSettle();

        Assert.True(focused);
        Assert.True(scene.App.Tree.Nodes.IsAlive(box.Node));
        Assert.True(scene.App.Tree.Nodes.GetRef(box.Node).Parent.IsNone);
        Assert.True(scene.App.Tree.MainWindow.Focus.Focused.IsNone);
    }

    /// <summary>
    /// The look is made once for each splitter, and its signals show the drag and the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes in a view 202 wide.
    ///
    /// Steps:
    /// - Press the band; read the look's signals; release; read them; move the focus elsewhere; read them.
    ///
    /// Expected:
    /// - Dragging and focused; then focused only; then neither. One look was made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Look_ShowsTheDragAndTheFocus()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b")], width: 202);
        SplitterLook look = scene.Looks[0];

        scene.App.Pointer.Move(101, 50);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        (bool, bool) pressed = (look.IsDragging.Get(), look.IsFocused.Get());
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (bool, bool) released = (look.IsDragging.Get(), look.IsFocused.Get());
        scene.App.Tree.MainWindow.Focus.Lose(scene.Band(0).Node);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, true), pressed);
        Assert.Equal((false, true), released);
        Assert.Equal((false, false), (look.IsDragging.Get(), look.IsFocused.Get()));
        Assert.Single(scene.Looks);
    }

    /// <summary>
    /// A pane clips its content on both axes, so that content larger than the pane neither draws over the next pane nor makes the pane
    /// larger.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide; the first pane's content is 500 by 500.
    ///
    /// Steps:
    /// - Read the widths and the first panel's overflow.
    ///
    /// Expected:
    /// - 100 and 100; the panel clips across and down.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Panes_ClipTheirContent()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b")], width: 202, content: i =>
            i == 0 ? Box().Width(500).Height(500) : Box()
        );

        LayoutStyle style = scene.App.Tree.Nodes.GetRef(scene.Panel(0)).Layout.Style;

        Assert.Equal((100f, 100f), (scene.Width(0), scene.Width(1)));
        Assert.Equal((Overflow.Clip, Overflow.Clip), (style.OverflowX, style.OverflowY));
    }

    /// <summary>
    /// A splitter moves a weight pane back from nothing: a drag that shrinks it to no width and no weight beside a pane that keeps
    /// pixels leaves the splitter free to move: with no room to measure by, a pixel is a weight of 1, added to the 1 each weight of 0
    /// counts as (design §13.1, the sixth implementation's question 19).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pane of weight 1, then a pane that keeps 100 pixels, in a view 302 wide: 200 and 100.
    ///
    /// Steps:
    /// - Drag the band from x 201 to x 1; read the widths, the first pane's weight, and the band's range. Focus the band and press
    ///   Right.
    ///
    /// Expected:
    /// - 0 and 300, the weight 0, and the value 300 between 0 and 300; then 10 and 290, with the weight 11.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Splitter_BesideAPaneOfNoWeight_StillMoves()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Pixels(100, "b")], width: 302);

        scene.Drag(201, 1);
        (float, float, double) shrunk = (scene.Width(0), scene.Width(1), scene.Size(0));
        SemanticsRange? range = scene.App.AccessibilityOf(scene.Band(0)).Range;
        _ = scene.App.Focus(scene.Band(0));
        _ = scene.Press(Key.Right);

        Assert.Equal((0f, 300f, 0.0), shrunk);
        Assert.Equal(new SemanticsRange(0, 300, 300, 10), range);
        Assert.Equal((10f, 290f, 11.0), (scene.Width(0), scene.Width(1), Round(scene.Size(0))));
    }

    /// <summary>
    /// A splitter beside a weight pane of no weight and no width, in a view wider than its other panes, takes the room
    /// left, and its splitter moves with the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pane of weight 1, then a pane that keeps 100 pixels, in a view 302 wide; the band is dragged from x 201 to x 1, so that
    ///   the first pane has the weight 0 and the width 0, and the second 300.
    /// - A second view 202 wide of two panes of weight 0.
    /// - A third, a fourth, and a fifth view 304 wide of three panes of weight 0: 100 each.
    ///
    /// Steps:
    /// - Make the view 402 wide; read the widths. Drag the band from x 101 to x 102; read the widths.
    /// - In the second view, read the widths; drag the band from x 101 to x 121; read them.
    /// - In the third, drag the first band from x 101 to x 121; read the widths. Press the second band, move it by 10, press Escape,
    ///   and release; read the sizes.
    /// - In the fourth, press the first band, move it by 20, press Escape, and release; read the sizes and the widths.
    /// - In the fifth, drag the first band from x 101 to x 121 and double-click it; read the sizes and the widths. In the fourth,
    ///   double-click the first band; read the sizes and the widths; then drag it and double-click it as in the fifth; read the sizes.
    ///
    /// Expected:
    /// - 100 and 300: weights that add up to 0 count as 1 each, so that the first pane takes the room the second leaves (design
    ///   §13.1, the sixth implementation's question 19). Then 101 and 299: the splitter moved by the pointer's pixel.
    /// - 100 and 100, split equally; then 120 and 80: the weight of a pixel counts each weight of 0 as 1.
    /// - 120, 80, and 100: the third pane does not jump, as the move gave every weight of 0 the weight 1 first (design §13.1, the
    ///   sixth implementation's question 20). After the cancelled move, 1.2, 0.8, and 1: Escape gives back the weights from that
    ///   move's press, which were 1.
    /// - 0, 0, and 0, and 100 each: Escape gives back the weights of 0 the move started from.
    /// - In the fifth view, 1, 1, and 1, and 100 each: the move made 1 the size a double click gives back (design §13.1, the sixth
    ///   implementation's question 21). In the fourth, 0, 0, and 0, and 100 each, as the cancelled move gave the first sizes back;
    ///   then 1, 1, and 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Splitter_BesideAPaneOfNoWeight_InAWideView_FollowsThePointer()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Pixels(100, "b")], width: 302);
        scene.Drag(201, 1);

        scene.Resize(402);
        (float, float) wide = (scene.Width(0), scene.Width(1));
        scene.Drag(101, 102);

        Assert.Equal((100f, 300f), wide);
        Assert.Equal((101f, 299f), (scene.Width(0), scene.Width(1)));

        await using Scene zeros = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b")], width: 202);
        (float, float) equal = (zeros.Width(0), zeros.Width(1));
        zeros.Drag(101, 121);
        Assert.Equal((100f, 100f), equal);
        Assert.Equal((120f, 80f), (zeros.Width(0), zeros.Width(1)));

        await using Scene three = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b"), Weight(0, "c")]);
        three.Drag(101, 121);
        (float, float, float) moved = (three.Width(0), three.Width(1), three.Width(2));
        three.App.Pointer.Move(203, 50);
        three.App.Pointer.Down();
        _ = three.App.PumpAndSettle();
        three.App.Pointer.Move(213, 50);
        _ = three.App.PumpAndSettle();
        _ = three.Press(Key.Escape);
        three.App.Pointer.Up();
        _ = three.App.PumpAndSettle();
        Assert.Equal((120f, 80f, 100f), moved);
        Assert.Equal((1.2, 0.8, 1.0), (Round(three.Size(0)), Round(three.Size(1)), Round(three.Size(2))));

        await using Scene cancelled = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b"), Weight(0, "c")]);
        cancelled.App.Pointer.Move(101, 50);
        cancelled.App.Pointer.Down();
        _ = cancelled.App.PumpAndSettle();
        cancelled.App.Pointer.Move(121, 50);
        _ = cancelled.App.PumpAndSettle();
        _ = cancelled.Press(Key.Escape);
        cancelled.App.Pointer.Up();
        _ = cancelled.App.PumpAndSettle();
        Assert.Equal((0.0, 0.0, 0.0), (cancelled.Size(0), cancelled.Size(1), cancelled.Size(2)));
        Assert.Equal((100f, 100f, 100f), (cancelled.Width(0), cancelled.Width(1), cancelled.Width(2)));

        await using Scene reset = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b"), Weight(0, "c")]);
        reset.Drag(101, 121);
        reset.App.Pointer.Click(121, 50);
        reset.App.Pointer.Down(clickCount: 2);
        reset.App.Pointer.Up();
        _ = reset.App.PumpAndSettle();
        Assert.Equal((1.0, 1.0, 1.0), (reset.Size(0), reset.Size(1), reset.Size(2)));
        Assert.Equal((100f, 100f, 100f), (reset.Width(0), reset.Width(1), reset.Width(2)));

        cancelled.App.Pointer.Click(101, 50);
        cancelled.App.Pointer.Down(clickCount: 2);
        cancelled.App.Pointer.Up();
        _ = cancelled.App.PumpAndSettle();
        Assert.Equal((0.0, 0.0, 0.0), (cancelled.Size(0), cancelled.Size(1), cancelled.Size(2)));
        Assert.Equal((100f, 100f, 100f), (cancelled.Width(0), cancelled.Width(1), cancelled.Width(2)));

        cancelled.Drag(101, 121);
        cancelled.App.Pointer.Click(121, 50);
        cancelled.App.Pointer.Down(clickCount: 2);
        cancelled.App.Pointer.Up();
        _ = cancelled.App.PumpAndSettle();
        Assert.Equal((1.0, 1.0, 1.0), (cancelled.Size(0), cancelled.Size(1), cancelled.Size(2)));
    }

    /// <summary>
    /// A press that does not move the splitter writes nothing: a click and a double click on a splitter between weights of 0 leave
    /// them 0, and a click beside a pane that keeps pixels, shrunk by a small view, leaves its size.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three panes of weight 0 in a view 304 wide: 100 each.
    /// - A pane that keeps 200 pixels, one that keeps 100, and one of weight 1, in a view made 154 wide: 100, 50, and 0.
    ///
    /// Steps:
    /// - Click the first band at x 101; read the sizes. Double-click it; read the sizes. Press it, move the pointer along the band
    ///   to y 70, and release; read the sizes and the widths.
    /// - In the second view, click the first band at x 101; press it, move the pointer along the band to y 70, and release; read
    ///   the sizes.
    ///
    /// Expected:
    /// - 0, 0, and 0 after the click, after the double click, and after the move along the band; 100 each.
    /// - 200 and 100: the layout's 100 and 50 were not written.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_ThatDoesNotMove_WritesNothing()
    {
        await using Scene zeros = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b"), Weight(0, "c")]);
        zeros.App.Pointer.Click(101, 50);
        _ = zeros.App.PumpAndSettle();
        (double, double, double) clicked = (zeros.Size(0), zeros.Size(1), zeros.Size(2));
        zeros.App.Pointer.Down(clickCount: 2);
        zeros.App.Pointer.Up();
        _ = zeros.App.PumpAndSettle();
        (double, double, double) doubled = (zeros.Size(0), zeros.Size(1), zeros.Size(2));
        zeros.App.Pointer.Down();
        _ = zeros.App.PumpAndSettle();
        zeros.App.Pointer.Move(101, 70);
        _ = zeros.App.PumpAndSettle();
        zeros.App.Pointer.Up();
        _ = zeros.App.PumpAndSettle();

        await using Scene pixels = await Scene.StartAsync([Pixels(200, "a"), Pixels(100, "b"), Weight(1, "c")]);
        pixels.Resize(154);
        pixels.App.Pointer.Click(101, 50);
        _ = pixels.App.PumpAndSettle();
        pixels.App.Pointer.Down();
        _ = pixels.App.PumpAndSettle();
        pixels.App.Pointer.Move(101, 70);
        _ = pixels.App.PumpAndSettle();
        pixels.App.Pointer.Up();
        _ = pixels.App.PumpAndSettle();

        Assert.Equal((0.0, 0.0, 0.0), clicked);
        Assert.Equal((0.0, 0.0, 0.0), doubled);
        Assert.Equal((0.0, 0.0, 0.0), (zeros.Size(0), zeros.Size(1), zeros.Size(2)));
        Assert.Equal((100f, 100f, 100f), (zeros.Width(0), zeros.Width(1), zeros.Width(2)));
        Assert.Equal((200.0, 100.0), (pixels.Size(0), pixels.Size(1)));
    }

    /// <summary>
    /// Escape gives back the weights of 0 that a drag made 1, and the sizes a double click gives back, when a key moved or tried to
    /// move the splitter during the drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two views of three panes of weight 0, 304 wide: 100 each.
    ///
    /// Steps:
    /// - In the first, press the first band at x 101, move the pointer to x 400, press Right at the edge, move the pointer to x
    ///   401, press Escape, and release; read the sizes. Double-click the band; read the sizes and the widths.
    /// - In the second, press the first band at x 101, press Right, move the pointer to x 121, press Escape, and release; read the
    ///   sizes. Double-click the band; read the sizes and the widths.
    ///
    /// Expected:
    /// - 0, 0, and 0 each time, and 100 each: the key does not make the drag weigh the panes again over what they had (design
    ///   §13.1, round 5's questions 20 and 21).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_AfterAKeyDuringADrag_GivesBackTheWeightsOf0()
    {
        await using Scene edge = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b"), Weight(0, "c")]);
        edge.App.Pointer.Move(101, 50);
        edge.App.Pointer.Down();
        _ = edge.App.PumpAndSettle();
        edge.App.Pointer.Move(400, 50);
        _ = edge.App.PumpAndSettle();
        _ = edge.Press(Key.Right);
        edge.App.Pointer.Move(401, 50);
        _ = edge.App.PumpAndSettle();
        _ = edge.Press(Key.Escape);
        edge.App.Pointer.Up();
        _ = edge.App.PumpAndSettle();
        (double, double, double) cancelledAtTheEdge = (edge.Size(0), edge.Size(1), edge.Size(2));
        edge.App.Pointer.Click(101, 50);
        edge.App.Pointer.Down(clickCount: 2);
        edge.App.Pointer.Up();
        _ = edge.App.PumpAndSettle();

        await using Scene first = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b"), Weight(0, "c")]);
        first.App.Pointer.Move(101, 50);
        first.App.Pointer.Down();
        _ = first.App.PumpAndSettle();
        _ = first.Press(Key.Right);
        first.App.Pointer.Move(121, 50);
        _ = first.App.PumpAndSettle();
        _ = first.Press(Key.Escape);
        first.App.Pointer.Up();
        _ = first.App.PumpAndSettle();
        (double, double, double) cancelledAfterTheKey = (first.Size(0), first.Size(1), first.Size(2));
        first.App.Pointer.Click(101, 50);
        first.App.Pointer.Down(clickCount: 2);
        first.App.Pointer.Up();
        _ = first.App.PumpAndSettle();

        Assert.Equal((0.0, 0.0, 0.0), cancelledAtTheEdge);
        Assert.Equal((0.0, 0.0, 0.0), (edge.Size(0), edge.Size(1), edge.Size(2)));
        Assert.Equal((100f, 100f, 100f), (edge.Width(0), edge.Width(1), edge.Width(2)));
        Assert.Equal((0.0, 0.0, 0.0), cancelledAfterTheKey);
        Assert.Equal((0.0, 0.0, 0.0), (first.Size(0), first.Size(1), first.Size(2)));
        Assert.Equal((100f, 100f, 100f), (first.Width(0), first.Width(1), first.Width(2)));
    }

    /// <summary>
    /// Escape gives back exactly what the panes had before a drag weighed them, a size that is not a number included, and writes
    /// nothing when the drag did not move.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three panes of the sizes 0, 0, and NaN, 304 wide: 100 each, as none has a weight.
    ///
    /// Steps:
    /// - Press the second band at x 203, press Escape, and release; read the sizes. Double-click the band; read the sizes.
    /// - Press the band, move the pointer to x 223, press Escape, and release; read the sizes. Double-click the band; read the sizes
    ///   and the widths.
    ///
    /// Expected:
    /// - 0, 0, and NaN each time, and 100 each: the drag that did not move wrote nothing, and the one that moved gave back NaN and
    ///   the sizes a double click gives back (design §13.1, round 5's questions 20 and 21).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Escape_GivesBackExactlyWhatTheDragWeighed()
    {
        await using Scene scene = await Scene.StartAsync([Weight(0, "a"), Weight(0, "b"), Weight(double.NaN, "c")]);
        scene.App.Pointer.Move(203, 50);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        _ = scene.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (double, double, double) still = (scene.Size(0), scene.Size(1), scene.Size(2));
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (double, double, double) stillDoubled = (scene.Size(0), scene.Size(1), scene.Size(2));

        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Move(223, 50);
        _ = scene.App.PumpAndSettle();
        _ = scene.Press(Key.Escape);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();
        (double, double, double) moved = (scene.Size(0), scene.Size(1), scene.Size(2));
        scene.App.Pointer.Click(203, 50);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal((0.0, 0.0, double.NaN), still);
        Assert.Equal((0.0, 0.0, double.NaN), stillDoubled);
        Assert.Equal((0.0, 0.0, double.NaN), moved);
        Assert.Equal((0.0, 0.0, double.NaN), (scene.Size(0), scene.Size(1), scene.Size(2)));
        Assert.Equal((100f, 100f, 100f), (scene.Width(0), scene.Width(1), scene.Width(2)));
    }

    /// <summary>
    /// A view too small for its panes that keep pixels shrinks them in the ratio of their sizes, each no smaller than its minimum,
    /// with no change of their signals.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Panes that keep 200 and 100 pixels, then a pane of weight 1, in a view 304 wide.
    /// - A second view the same, whose first pane has the minimum 150.
    ///
    /// Steps:
    /// - Make the first view 154 wide, and the second 204; read the widths and the sizes. In the first, focus the first splitter
    ///   and press Right; read the sizes and the widths.
    ///
    /// Expected:
    /// - 100, 50, and 0: the 150 pixels they lose are in the ratio 2 to 1. Then 150, 50, and 0: the first stops at its minimum, and
    ///   the second loses the rest. The sizes are still 200 and 100. After Right, the sizes are 110 and 40, and so are the widths:
    ///   a move starts from the layout's sizes, not from the sizes' signals (design §13.1, the sixth implementation's question 17).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PanesThatKeepPixels_ShrinkByTheirSizes_ToTheirMinimum()
    {
        await using Scene ratio = await Scene.StartAsync([Pixels(200, "a"), Pixels(100, "b"), Weight(1, "c")]);
        await using Scene held = await Scene.StartAsync([Pixels(200, "a") with { Minimum = 150 }, Pixels(100, "b"), Weight(1, "c")]);

        ratio.Resize(154);
        held.Resize(204);

        Assert.Equal((100f, 50f, 0f), (ratio.Width(0), ratio.Width(1), ratio.Width(2)));
        Assert.Equal((150f, 50f, 0f), (held.Width(0), held.Width(1), held.Width(2)));
        Assert.Equal((200.0, 100.0, 200.0, 100.0), (ratio.Size(0), ratio.Size(1), held.Size(0), held.Size(1)));

        _ = ratio.App.Focus(ratio.Band(0));
        _ = ratio.Press(Key.Right);
        Assert.Equal((110.0, 40.0), (ratio.Size(0), ratio.Size(1)));
        Assert.Equal((110f, 40f), (ratio.Width(0), ratio.Width(1)));
    }

    /// <summary>
    /// A drag beside a pane the layout holds at its minimum measures the weight of a pixel by the panes that take their share, so
    /// that the splitter follows the pointer.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three panes of weight 1 in a view 304 wide; the third has the minimum 150, so that the first two are 75 each.
    ///
    /// Steps:
    /// - Drag the first band from x 76 to x 96.
    ///
    /// Expected:
    /// - 95, 55, and 150: the splitter moved by the pointer's 20.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_BesideAPaneHeldAtItsMinimum_FollowsThePointer()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b"), Weight(1, "c") with { Minimum = 150 }]);
        (float, float, float) before = (scene.Width(0), scene.Width(1), scene.Width(2));

        scene.Drag(76, 96);

        Assert.Equal((75f, 75f, 150f), before);
        Assert.Equal((95f, 55f, 150f), (scene.Width(0), scene.Width(1), scene.Width(2)));
    }

    /// <summary>
    /// The pointer over a band shows the arrows of the splitter's move: left and right when the panes are side by side, up and
    /// down when one is over the other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide, and in a vertical view 100 wide and 202 high.
    ///
    /// Steps:
    /// - Move the pointer over each view's band; read the cursor.
    ///
    /// Expected:
    /// - <see cref="CursorKind.ResizeEW"/>, then <see cref="CursorKind.ResizeNS"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cursor_ShowsTheMove()
    {
        await using Scene across = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b")], width: 202);
        across.App.Pointer.Move(101, 50);
        _ = across.App.PumpAndSettle();
        await using Scene down = await Scene.StartAsync(
            [Weight(1, "a"), Weight(1, "b")],
            width: 100,
            height: 202,
            options: new SplitViewOptions { Orientation = SemanticsOrientation.Vertical }
        );
        down.App.Pointer.Move(50, 101);
        _ = down.App.PumpAndSettle();

        Assert.Equal((CursorKind.ResizeEW, CursorKind.ResizeNS), (across.App.Cursor, down.App.Cursor));
    }

    /// <summary>
    /// Assistive technology is told the splitter's range again when only its bounds change, as a move of the next splitter moves
    /// them and leaves the value and the band, and its name again when the pane's name changes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pane that keeps 100 pixels and collapses, so that the first splitter acts on it, then two panes of weight 1, in a view
    ///   304 wide: 100, 100, and 100.
    ///
    /// Steps:
    /// - Make the accessibility tree; read the first band's range. Drag the second band from x 203 to x 233; read the first band's
    ///   range. Give the first pane the name "Code" with a new list of the same items; read the first band's name.
    ///
    /// Expected:
    /// - 100 between 0 and 200; then 100 between 0 and 230, as the second pane is 130 wide; then "Code".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_IsToldTheNewBoundsAndName()
    {
        SplitPane[] panes = [Pixels(100, "a") with { Collapsible = true }, Weight(1, "b"), Weight(1, "c")];
        await using Scene scene = await Scene.StartAsync(panes);
        AccessibilityTree tree = scene.App.AccessibilityTree();
        _ = scene.App.PumpAndSettle();
        SemanticsRange? narrow = tree.Find(scene.Band(0).Node)!.Range;

        scene.Drag(203, 233);
        SemanticsRange? wide = tree.Find(scene.Band(0).Node)!.Range;
        panes[0] = panes[0] with { Name = "Code" };
        scene.Items.Set([0, 1, 2]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new SemanticsRange(0, 200, 100, 10), narrow);
        Assert.Equal(new SemanticsRange(0, 230, 100, 10), wide);
        Assert.Equal("Code", tree.Find(scene.Band(0).Node)!.Name);
    }

    /// <summary>
    /// Enter on a splitter whose pane after it collapses, and the one before does not, collapses the pane after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide; only the second collapses; the splitter has the focus.
    ///
    /// Steps:
    /// - Press Enter.
    ///
    /// Expected:
    /// - The second pane is collapsed, the first 200 wide.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Enter_CollapsesThePaneAfter_WhenOnlyItCollapses()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b") with { Collapsible = true }], width: 202);
        _ = scene.App.Focus(scene.Band(0));

        _ = scene.Press(Key.Enter);

        Assert.Equal((false, true, 200f), (scene.IsCollapsed(0), scene.IsCollapsed(1), scene.Width(0)));
    }

    /// <summary>
    /// A drag ends when the view is disabled, when the pointer's capture is lost, when its splitter leaves, and when the panes on
    /// its two sides change; after each, a move of the pointer moves nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Views of three panes of weight 1, 304 wide; in each, the first band (or the second, for the splitter that leaves) is
    ///   pressed and moved by 10.
    ///
    /// Steps:
    /// - Disable the first view; lose the second's capture; take the third view's last item out; take the fourth's second item out,
    ///   so that the first splitter lies between the first and the third pane. Then move each pointer by 20 more, and release it.
    ///
    /// Expected:
    /// - Each look shows no drag, no node holds the pointer's capture, and the sizes the moves after the end would write are not
    ///   written. The window's capture of the mouse ends at the release in the views that ended the drag themselves (design §7);
    ///   the second lost it to the OS.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Drag_Ends_WhenTheViewOrThePanesChange()
    {
        static async Task<(Scene Scene, double Size)> PressedAsync(int band, int at)
        {
            Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b"), Weight(1, "c")]);
            scene.App.Pointer.Move(at, 50);
            scene.App.Pointer.Down();
            _ = scene.App.PumpAndSettle();
            scene.App.Pointer.Move(at + 10, 50);
            _ = scene.App.PumpAndSettle();
            return (scene, scene.Size(band));
        }

        (Scene disabled, double disabledSize) = await PressedAsync(0, 101);
        await using Scene disabledScene = disabled;
        disabled.App.Tree.SetDisabled(disabled.View.Node, true);
        _ = disabled.App.PumpAndSettle();

        (Scene lost, double lostSize) = await PressedAsync(0, 101);
        await using Scene lostScene = lost;
        SliderTests.Send(lost.App, PointerInputKind.CaptureLost, 111, 50, PointerType.Mouse);
        _ = lost.App.PumpAndSettle();

        (Scene leaves, double leavesSize) = await PressedAsync(1, 203);
        await using Scene leavesScene = leaves;
        leaves.Items.Set([0, 1]);
        _ = leaves.App.PumpAndSettle();

        (Scene rebound, double reboundSize) = await PressedAsync(0, 101);
        await using Scene reboundScene = rebound;
        rebound.Items.Set([0, 2]);
        _ = rebound.App.PumpAndSettle();

        foreach (Scene scene in (Scene[])[disabled, lost, leaves, rebound])
        {
            scene.App.Pointer.Move(scene.App.Pointer.Position.X + 20, 50);
            scene.App.Pointer.Up();
            _ = scene.App.PumpAndSettle();
        }

        Assert.All((Scene[])[disabled, lost, leaves, rebound], scene => Assert.DoesNotContain(scene.Looks, look => look.IsDragging.Get()));
        Assert.All((Scene[])[disabled, lost, leaves, rebound], scene => Assert.True(scene.App.Input.Capture.IsNone));
        Assert.Equal(disabledSize, disabled.Size(0));
        Assert.Equal(lostSize, lost.Size(0));
        Assert.Equal(leavesSize, leaves.Size(1));
        Assert.Equal(reboundSize, rebound.Size(0));
        Assert.All((Scene[])[disabled, leaves, rebound], scene => Assert.False(scene.App.Platform.Captured));
    }

    /// <summary>
    /// A press of a button other than the left on a band does not drag.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide.
    ///
    /// Steps:
    /// - Press the right button on the band at x 101; move to x 141; release.
    ///
    /// Expected:
    /// - No drag shows, and the panes are 100 and 100.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_OfAnotherButton_DoesNotDrag()
    {
        await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b")], width: 202);

        scene.App.Pointer.Move(101, 50);
        scene.App.Pointer.Down(PointerButton.Right);
        _ = scene.App.PumpAndSettle();
        bool dragging = scene.Looks[0].IsDragging.Get();
        scene.App.Pointer.Move(141, 50);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Up(PointerButton.Right);
        _ = scene.App.PumpAndSettle();

        Assert.False(dragging);
        Assert.Equal((100f, 100f), (scene.Width(0), scene.Width(1)));
    }

    /// <summary>
    /// Content whose function throws is reported and shown as the error node in its pane; the other panes and the splitter stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide; the first pane's content throws; the debug mode of error reporting is off.
    ///
    /// Steps:
    /// - Start the view; take the reports; read the first panel's child and the widths.
    ///
    /// Expected:
    /// - One report with the thrown exception; the first panel has one child; the panes are 100 and 100 with one band.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Content_ThatThrows_IsReportedAndShowsTheErrorNode()
    {
        bool? debug = ErrorReporting.DebugMode;
        ErrorReporting.DebugMode = false;
        try
        {
            var thrown = new FormatException("the content's");
            await using Scene scene = await Scene.StartAsync([Weight(1, "a"), Weight(1, "b")], width: 202, content: i =>
                i == 0 ? throw thrown : Box()
            );

            ErrorReport report = Assert.Single(scene.App.TakeExceptions());
            NodeHandle child = scene.App.Tree.Nodes.GetRef(scene.Panel(0)).FirstChild;

            Assert.Same(thrown, report.Exception);
            Assert.False(child.IsNone);
            Assert.True(scene.App.Tree.Nodes.GetRef(child).NextSibling.IsNone);
            Assert.Equal((100f, 100f, 1), (scene.Width(0), scene.Width(1), scene.Bands()));
        }
        finally
        {
            ErrorReporting.DebugMode = debug;
        }
    }

    /// <summary>
    /// A pane given a new signal of its size takes that signal's size as the one a double click gives back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two panes of weight 1 in a view 202 wide.
    ///
    /// Steps:
    /// - Give the first pane a new signal of the weight 2 with a new list of the same items; drag the band from its center at x 135
    ///   to x 115; double-click it at x 115.
    ///
    /// Expected:
    /// - The new signal is 2 again, and the second pane's is 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task NewSizeSignal_IsTheSizeADoubleClickGivesBack()
    {
        SplitPane[] panes = [Weight(1, "a"), Weight(1, "b")];
        await using Scene scene = await Scene.StartAsync(panes, width: 202);
        panes[0] = panes[0] with { Size = Signal.Create(2.0) };
        scene.Items.Set([0, 1]);
        _ = scene.App.PumpAndSettle();
        float width = scene.Width(0);

        scene.Drag(135, 115);
        double dragged = scene.Size(0);
        scene.App.Pointer.Click(115, 50);
        scene.App.Pointer.Down(clickCount: 2);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal(133.333f, width);
        Assert.NotEqual(2.0, dragged);
        Assert.Equal((2.0, 1.0), (scene.Size(0), scene.Size(1)));
    }

    /// <summary>
    /// The view has no size of its own: the app or its parent gives it one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A split view of two panes, given no size.
    ///
    /// Steps:
    /// - Read the root's style.
    ///
    /// Expected:
    /// - Its width, height, and their bounds are automatic, and it does not grow or take a basis.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Root_HasNoSizeOfItsOwn()
    {
        Element view = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            view = SplitView(Signal.Create<IReadOnlyList<int>>([0, 1]), i => i, i => Weight(1, i.ToString(CultureInfo.InvariantCulture)), _ => Box())
        );

        LayoutStyle style = app.Tree.Nodes.GetRef(view.Node).Layout.Style;

        Assert.Equal((Length.Auto, Length.Auto), (style.Width, style.Height));
        Assert.Equal((Length.Auto, Length.Auto, Length.Auto, Length.Auto), (style.MinWidth, style.MinHeight, style.MaxWidth, style.MaxHeight));
        Assert.Equal((0f, Length.Auto), (style.FlexGrow, style.FlexBasis));
    }

    /// <summary>
    /// The options' numbers out of their range throw: an orientation other than across and down, and a keyboard step or a hit
    /// thickness that is not a finite number in its range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make options with the orientation None and 99; the keyboard step 0, -1, NaN, and infinity; and the hit thickness -1, NaN,
    ///   and infinity. Make options with the hit thickness 0.
    ///
    /// Expected:
    /// - Each of the first throws <see cref="ArgumentOutOfRangeException"/>; the hit thickness 0 does not.
    /// </remarks>
    [Fact]
    public void Options_OutOfRange_Throw()
    {
        foreach (SemanticsOrientation orientation in (SemanticsOrientation[])[SemanticsOrientation.None, (SemanticsOrientation)99])
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SplitViewOptions { Orientation = orientation });
        }

        foreach (double step in (double[])[0, -1, double.NaN, double.PositiveInfinity])
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SplitViewOptions { KeyboardStep = step });
        }

        foreach (double hit in (double[])[-1, double.NaN, double.PositiveInfinity])
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SplitViewOptions { HitThickness = hit });
        }

        Assert.Equal(0, new SplitViewOptions { HitThickness = 0 }.HitThickness);
    }

    /// <summary>
    /// A drag's moves, the arrows, Enter, and a resize of a view with a pane that keeps pixels allocate nothing in a steady state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pane that keeps 80 pixels and collapses, then two of weight 1, in a view 304 wide; warmed up 200 times each.
    ///
    /// Steps:
    /// - 1,000 times: a move of a drag of the first band by 10 and back; the left and the right arrow in turn; Enter; a resize to
    ///   304 and 324 in turn; each with its frame.
    ///
    /// Expected:
    /// - No bytes allocated; every move, arrow, and Enter changed a size or the collapse. After the first Enter the pane is collapsed
    ///   at each arrow, which gives it back first, so that the path of a collapsed pane is measured too.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_DragKeysAndResize_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync([Pixels(80, "a") with { Collapsible = true }, Weight(1, "b"), Weight(1, "c")]);
        int changed = 0;

        void Move(int i)
        {
            double before = scene.Size(0);
            scene.App.Pointer.Move((i & 1) == 0 ? 91 : 81, 50);
            _ = scene.App.PumpAndSettle();
            changed += scene.Size(0) != before ? 1 : 0;
        }

        void Arrow(int i)
        {
            double before = scene.Size(0);
            _ = scene.App.Keyboard.Press((i & 1) == 0 ? Key.Right : Key.Left);
            _ = scene.App.PumpAndSettle();
            changed += scene.Size(0) != before ? 1 : 0;
        }

        void Enter(int i)
        {
            bool before = scene.IsCollapsed(0);
            _ = scene.App.Keyboard.Press(Key.Enter);
            _ = scene.App.PumpAndSettle();
            changed += scene.IsCollapsed(0) != before ? 1 : 0;
        }

        void Resize(int i) => scene.Resize(304 + ((i & 1) * 20));

        scene.App.Pointer.Move(81, 50);
        scene.App.Pointer.Down();
        _ = scene.App.PumpAndSettle();
        for (int i = 0; i < 200; i++)
        {
            Move(i);
        }

        changed = 0;
        int moves = PerformanceAssert.DoesNotAllocate(1_000, Move);
        Assert.Equal(moves, changed);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        for (int i = 0; i < 200; i++)
        {
            Arrow(i);
            Enter(i);
            Enter(i);
            Resize(i);
        }

        changed = 0;
        int keys = PerformanceAssert.DoesNotAllocate(1_000, i =>
        {
            Arrow(i);
            Enter(i);
            Resize(i);
        });
        Assert.Equal(keys * 2, changed);
    }

    private static SplitPane Weight(double weight, string? name) => new(Signal.Create(weight)) { Name = name };

    private static SplitPane Pixels(double pixels, string? name) => new(Signal.Create(pixels)) { KeepsPixels = true, Name = name };

    private static double Round(double value) => Math.Round(value, 6);

    // A split view of the given panes at (0, 0) in a box of the given size, whose lines are 2 thick and whose looks are kept; outer
    // runs in the app's scope before the view is made.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly SplitPane[] _panes;
        private readonly NodeHandleBox _box;

        private Scene(HeadlessApp app, Element view, NodeHandleBox box, Signal<IReadOnlyList<int>> items, SplitPane[] panes, List<SplitterLook> looks)
        {
            (App, View, _box, Items, _panes, Looks) = (app, view, box, items, panes, looks);
        }

        public HeadlessApp App { get; }

        public Element View { get; }

        public Signal<IReadOnlyList<int>> Items { get; }

        public List<SplitterLook> Looks { get; }

        public static async Task<Scene> StartAsync(
            SplitPane[] panes,
            float width = 304,
            float height = 100,
            SplitViewOptions? options = null,
            int? count = null,
            Func<int, Element>? content = null,
            Action? outer = null
        )
        {
            Signal<IReadOnlyList<int>> items = Signal.Create<IReadOnlyList<int>>([.. Enumerable.Range(0, count ?? panes.Length)]);
            List<SplitterLook> looks = [];
            bool vertical = options?.Orientation == SemanticsOrientation.Vertical;
            Element view = default;
            var box = new NodeHandleBox();
            HeadlessApp app = await HeadlessApp.StartAsync(() =>
            {
                outer?.Invoke();
                view = SplitView(
                    items,
                    i => i,
                    i => panes[i],
                    item => content?.Invoke(item.Get()) ?? Box(),
                    (options ?? new SplitViewOptions()) with
                    {
                        Splitter = look =>
                        {
                            looks.Add(look);
                            return vertical ? Box().Height(2) : Box().Width(2);
                        },
                    }
                );
                box.Node = view.Width(width).Height(height).Node;
                return Column(Row(view));
            });
            _ = app.PumpAndSettle();
            return new Scene(app, view, box, items, panes, looks);
        }

        // The panel of a pane: the view's child whose content was made for it.
        public NodeHandle Panel(int index)
        {
            UiTree tree = App.Tree;
            int seen = 0;
            for (NodeHandle child = tree.Nodes.GetRef(View.Node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                if (tree.Nodes.GetRef(child).Layout.Style.Position == Position.Absolute)
                {
                    continue;
                }

                // Panes and lines take turns; the items are 0 to n in order, less those taken out.
                if ((seen & 1) == 0 && Items.Peek()[seen / 2] == index)
                {
                    return child;
                }

                seen++;
            }

            throw new InvalidOperationException($"No pane {index}.");
        }

        public Element Band(int index)
        {
            UiTree tree = App.Tree;
            int seen = 0;
            for (NodeHandle child = tree.Nodes.GetRef(View.Node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                if (tree.Nodes.GetRef(child).Layout.Style.Position == Position.Absolute && seen++ == index)
                {
                    return new Element(tree, child);
                }
            }

            throw new InvalidOperationException($"No band {index}.");
        }

        public int Bands()
        {
            UiTree tree = App.Tree;
            int count = 0;
            for (NodeHandle child = tree.Nodes.GetRef(View.Node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                count += tree.Nodes.GetRef(child).Layout.Style.Position == Position.Absolute ? 1 : 0;
            }

            return count;
        }

        public float Width(int index) =>
            MathF.Round(App.Tree.Nodes.GetRef(Panel(index)).Layout.Style.Hidden ? 0 : App.Tree.GetRect(Panel(index)).Width, 3);

        public float Height(int index) => MathF.Round(App.Tree.GetRect(Panel(index)).Height, 3);

        public double Size(int index) => _panes[index].Size.Peek();

        // Whether a pane is collapsed, as its panel is hidden.
        public bool IsCollapsed(int index) => App.Tree.Nodes.GetRef(Panel(index)).Layout.Style.Hidden;

        public bool Press(Key key)
        {
            bool handled = App.Keyboard.Press(key);
            _ = App.PumpAndSettle();
            return handled;
        }

        // A press at a point along the axis, a move to another, and the release, each with its frame; a press at -1 goes on with the
        // press made before.
        public void Drag(int from, int to)
        {
            if (from >= 0)
            {
                App.Pointer.Move(from, 50);
                App.Pointer.Down();
                _ = App.PumpAndSettle();
            }

            App.Pointer.Move(to, 50);
            _ = App.PumpAndSettle();
            App.Pointer.Up();
            _ = App.PumpAndSettle();
        }

        // Makes the view a new width, with its frame.
        public void Resize(float width)
        {
            UiTree tree = App.Tree;
            LayoutStyle style = tree.Nodes.GetRef(_box.Node).Layout.Style;
            tree.SetStyle(_box.Node, style with { Width = Length.Px(width) });
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private sealed class NodeHandleBox
    {
        public NodeHandle Node { get; set; }
    }
}
