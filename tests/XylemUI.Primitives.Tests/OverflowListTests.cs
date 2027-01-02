using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The overflow list (row B11's fourth implementation PR, design §13.1, "そのほかの組", "「+N」の一覧") in a headless window of 800 × 600:
// a box of 40 × 30 at the top left becomes the button, and a box of 200 × 100 below it counts the presses that reach it. The list
// holds boxes of 50 × 20, which become its items, so that the tests need no shaping.
public sealed class OverflowListTests
{
    /// <summary>
    /// The button opens the list on a press, on Enter, and on Space, and a press on it while the list is open only closes it; Esc
    /// and a press outside close the list too, and a press outside goes no further.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A closed overflow list of three boxes on the box button, and the counting box.
    ///
    /// Steps:
    /// - Click the button; read the signal; click it again; read. Focus the button; Enter; read; Esc; read. Space; read; click the
    ///   counting box; read. Settle after each step.
    ///
    /// Expected:
    /// - Open, closed; open by Enter, closed by Esc; open by Space, closed by the press outside, which the counting box did not get.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_PressEnterAndSpace_OpenIt_AndAPressOrEscClosesIt()
    {
        var open = Signal.Create(false);
        int counted = 0;
        Element button = default;
        Element behind = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(button = Box().Width(40).Height(30).OverflowList(open, Items), behind = Box().Width(200).Height(100).OnClick(() => counted++))
        );
        _ = app.PumpAndSettle();
        var seen = new List<bool>();
        void Step(Action act)
        {
            act();
            _ = app.PumpAndSettle();
            seen.Add(open.Get());
        }

        Step(() => app.Pointer.Click(button));
        Step(() => app.Pointer.Click(button));
        Assert.True(app.Focus(button));
        Step(() => app.Keyboard.Press(Key.Enter));
        Step(() => app.Keyboard.Press(Key.Escape));
        Step(() => app.Keyboard.Press(Key.Space));
        Step(() => app.Pointer.Click(behind));

        Assert.Equal([true, false, true, false, true, false], seen);
        Assert.Equal(0, counted);
        Assert.Empty(app.Popups);
    }

    /// <summary>
    /// Assistive technology reads the button as a button that opens and closes, named by the options; the list's box as a dialog
    /// named "Overflow"; the list as a list of as many items as it holds; and its children as its items, each at its place, but for
    /// a child that has a role of its own, which the places skip. (A button
    /// named by its text content is FluentAvatarGroupTests' OverflowList_TextContent_NamesTheButton: the primitives' tests shape no
    /// text, as HarfBuzz is built on Windows alone.)
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two closed overflow lists on box buttons: one named "View 3 more people" by its options, of three boxes; one with no name,
    ///   of two boxes and a box with the role Button.
    ///
    /// Steps:
    /// - Read both buttons. Open the first; settle; read the dialog, the list, and its items. Close it; open the second; settle;
    ///   read the list's children.
    ///
    /// Expected:
    /// - The first button a Button, collapsed, named "View 3 more people", then expanded; the second a Button. The dialog named
    ///   "Overflow" holding the List of 3, whose three children are ListItems at 1, 2, and 3 with no state: the list selects nothing,
    ///   so they are not Selectable (design §4.4.1, "The state that can be selected"). The second list, of 2: two ListItems at 1 and
    ///   2, and the Button.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_Roles_ButtonDialogListAndItems()
    {
        var first = Signal.Create(false);
        var second = Signal.Create(false);
        Element named = default;
        Element unnamed = default;
        Element list = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                named = Box().Width(40).Height(30).OverflowList(first, () => list = Items(), new OverflowListOptions { Name = "View 3 more people" }),
                unnamed = Box().Width(40).Height(30).OverflowList(second, () => other = Others())
            )
        );
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo closed = app.AccessibilityOf(named);
        AccessibilityNodeInfo plain = app.AccessibilityOf(unnamed);

        first.Set(true);
        _ = app.PumpAndSettle();
        AccessibilityNodeInfo opened = app.AccessibilityOf(named);
        AccessibilityNodeInfo dialog = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Dialog)));
        AccessibilityNodeInfo listInfo = app.AccessibilityOf(list);
        int[] places = [.. app.FindByRole(SemanticsRole.ListItem).Select(item => app.AccessibilityOf(item).PositionInSet)];
        SemanticsStates[] states = [.. app.FindByRole(SemanticsRole.ListItem).Select(item => app.AccessibilityOf(item).States)];
        first.Set(false);
        second.Set(true);
        _ = app.PumpAndSettle();
        int[] otherPlaces = [.. app.FindByRole(SemanticsRole.ListItem).Select(item => app.AccessibilityOf(item).PositionInSet)];
        AccessibilityNodeInfo otherList = app.AccessibilityOf(other);

        Assert.Equal((SemanticsRole.Button, "View 3 more people", false), (closed.Role, closed.Name, closed.IsExpanded));
        Assert.Equal(SemanticsRole.Button, plain.Role);
        Assert.True(opened.IsExpanded);
        Assert.Equal((SemanticsRole.Dialog, "Overflow"), (dialog.Role, dialog.Name));
        Assert.Equal((SemanticsRole.List, 3, 3), (listInfo.Role, listInfo.ChildCount, listInfo.SizeOfSet));
        Assert.Equal([1, 2, 3], places);
        Assert.Equal([SemanticsStates.None, SemanticsStates.None, SemanticsStates.None], states);
        Assert.Equal((SemanticsRole.List, 3, 2), (otherList.Role, otherList.ChildCount, otherList.SizeOfSet));
        Assert.Equal([1, 2], otherPlaces);
    }

    /// <summary>
    /// The list's items take the focus, the first when the list opens; the up and the down arrows, Home, and End move it and stop at
    /// the ends, where the key goes on to the list's ancestors; Tab and Shift+Tab stay on the item that has the focus, the list's one
    /// stop; Esc gives the focus back to the button (design §13.1, "「+N」の一覧", Issue #1462's questions 1 and 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The button, focused, and a closed overflow list of three boxes, whose flyout's box counts the list's actions that reach it.
    ///
    /// Steps:
    /// - Enter, then Up, Down, Down, Down, Home, End, Up, Tab, Shift+Tab; settle and read the focused item after each. Esc; settle;
    ///   read the focused node.
    ///
    /// Expected:
    /// - The items 0, 0, 1, 2, 2, 0, 2, 1, 1, 1; the button after Esc. The box got the up arrow at the first item and the down arrow
    ///   at the last, and no other action.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_Keys_MoveTheFocusAmongTheItems_AndStopAtTheEnds()
    {
        var open = Signal.Create(false);
        var reached = new List<string>();
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(button = Box().Width(40).Height(30).OverflowList(open, Items, null, dress: box => Count(box, reached)))
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        var seen = new List<int>();
        IReadOnlyList<Element> items = [];
        void Step(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            items = app.FindByRole(SemanticsRole.ListItem);
            seen.Add(IndexOfFocused(app, items));
        }

        Step(Key.Enter);
        foreach (Key key in (Key[])[Key.Up, Key.Down, Key.Down, Key.Down, Key.Home, Key.End, Key.Up, Key.Tab])
        {
            Step(key);
        }

        Step(Key.Tab, KeyModifiers.Shift);
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(3, items.Count);
        Assert.Equal([0, 0, 1, 2, 2, 0, 2, 1, 1, 1], seen);
        Assert.Equal(button.Node, app.Tree.MainWindow.Focus.Focused);
        Assert.Equal(["FocusPrevious", "FocusNext"], reached);
    }

    /// <summary>
    /// The item the keys focus scrolls into view in a list shorter than its items (design §13.1, "「+N」の一覧"; §7, "見える所まで動かす
    /// (K1b)").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The button, focused, and a closed overflow list 40 high that scrolls down, of five boxes 20 high that do not shrink.
    ///
    /// Steps:
    /// - Enter; settle; read the list's offset down. End; settle; read the focused item and the offset. Home; settle; read both.
    ///
    /// Expected:
    /// - The offset 0 when the list opens; the last item focused at the offset 60, which shows it at the list's bottom; the first
    ///   item focused at the offset 0.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_Keys_ScrollTheFocusedItemIntoView()
    {
        var open = Signal.Create(false);
        Element button = default;
        Element list = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                button = Box()
                    .Width(40)
                    .Height(30)
                    .OverflowList(open, () =>
                        list = Column(
                                Box().Width(50).Height(20).MinHeight(20),
                                Box().Width(50).Height(20).MinHeight(20),
                                Box().Width(50).Height(20).MinHeight(20),
                                Box().Width(50).Height(20).MinHeight(20),
                                Box().Width(50).Height(20).MinHeight(20)
                            )
                            .Height(40)
                            .Overflow(Overflow.Clip, Overflow.Scroll)
                    )
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        var seen = new List<(int Item, float Offset)>();
        void Step(Key key)
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            seen.Add((IndexOfFocused(app, app.FindByRole(SemanticsRole.ListItem)), app.Tree.ScrollOffsetOf(list.Node).Y));
        }

        Step(Key.Enter);
        Step(Key.End);
        Step(Key.Home);

        Assert.Equal([(0, 0f), (4, 60f), (0, 0f)], seen);
    }

    /// <summary>
    /// A node of the list that is not an item and takes the focus, such as a theme's scroll bar, keeps the item the list's Tab stop,
    /// and the list's keys go on from it to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The button, focused, and a closed overflow list of two boxes and a box with the role Button that takes the focus, whose
    ///   flyout's box counts the list's actions that reach it.
    ///
    /// Steps:
    /// - Enter; Tab; Down; Shift+Tab; settle and read the focused node after each.
    ///
    /// Expected:
    /// - The first item, the Button box, the Button box still, then the first item; the box got the down arrow alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_FocusOnANodeThatIsNoItem_LeavesTheItemsTabStop_AndPassesTheKeysOn()
    {
        var open = Signal.Create(false);
        var reached = new List<string>();
        Element button = default;
        Element other = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(
                button = Box()
                    .Width(40)
                    .Height(30)
                    .OverflowList(
                        open,
                        () =>
                            Column(
                                Box().Width(50).Height(20),
                                Box().Width(50).Height(20),
                                other = Box().Width(50).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button }).Focusable()
                            ),
                        null,
                        dress: box => Count(box, reached)
                    )
            )
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));
        var seen = new List<NodeHandle>();
        void Step(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = app.Keyboard.Press(key, modifiers);
            _ = app.PumpAndSettle();
            seen.Add(app.Tree.MainWindow.Focus.Focused);
        }

        Step(Key.Enter);
        Step(Key.Tab);
        Step(Key.Down);
        Step(Key.Tab, KeyModifiers.Shift);

        NodeHandle first = app.FindByRole(SemanticsRole.ListItem)[0].Node;
        Assert.Equal([first, other.Node, other.Node, first], seen);
        Assert.Equal(["FocusNext"], reached);
    }

    /// <summary>
    /// With no item in the list, the list's box takes the focus when it opens and keeps it on Tab; Esc gives it back to the button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The button, focused, and a closed overflow list with no child.
    ///
    /// Steps:
    /// - Enter; settle; read the focused node; Tab; read it; Esc; settle; read it.
    ///
    /// Expected:
    /// - The dialog's box focused, and still after Tab; the button focused after Esc.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_NoItem_FocusesTheBox_AndBackOnEsc()
    {
        var open = Signal.Create(false);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Column(button = Box().Width(40).Height(30).OverflowList(open, static () => Column()))
        );
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        NodeHandle box = Assert.Single(app.FindByRole(SemanticsRole.Dialog)).Node;
        NodeHandle opened = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle afterTab = app.Tree.MainWindow.Focus.Focused;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(box, opened);
        Assert.Equal(box, afterTab);
        Assert.Equal(button.Node, app.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The arguments are checked: a null signal or a null maker of the list throws.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box in a window's root function.
    ///
    /// Steps:
    /// - Call the overflow list with a null signal, then with a null maker.
    ///
    /// Expected:
    /// - <see cref="ArgumentNullException"/> both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_NullArguments_Throw()
    {
        var thrown = new List<Type>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element box = Box();
            foreach (Action call in (Action[])[() => box.OverflowList(null!, Items), () => box.OverflowList(Signal.Create(false), null!)])
            {
                try
                {
                    call();
                }
                catch (ArgumentNullException e)
                {
                    thrown.Add(e.GetType());
                }
            }

            return box;
        });

        Assert.Equal([typeof(ArgumentNullException), typeof(ArgumentNullException)], thrown);
    }

    // Records the type names of the list's actions that reach the flyout's box.
    private static void Count(Element box, List<string> reached) =>
        _ = box.OnActionsOf<OverflowListAction>((in ActionEvent<OverflowListAction> e) => reached.Add(e.Action.GetType().Name));

    private static int IndexOfFocused(HeadlessApp app, IReadOnlyList<Element> items)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Node == app.Tree.MainWindow.Focus.Focused)
            {
                return i;
            }
        }

        return -1;
    }

    private static Element Items() => Column(Box().Width(50).Height(20), Box().Width(50).Height(20), Box().Width(50).Height(20));

    // Two plain boxes and a third that has its own role, which keeps it.
    private static Element Others() =>
        Column(
            Box().Width(50).Height(20),
            Box().Width(50).Height(20),
            Box().Width(50).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button })
        );
}
