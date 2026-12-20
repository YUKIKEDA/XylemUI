using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The overflow list (row B11's fourth implementation PR, design §13.1, "そのほかの組", "「+N」の一覧") in a headless window of 800 × 600:
// a box of 40 × 30 at the top left becomes the button, and a box of 200 × 100 below it counts the presses that reach it. The list
// holds boxes of 50 × 20 that take no focus, so that the tests need no shaping.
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
    /// named "Overflow"; the list as a list; and its children as its items, but for a child that has a role of its own. (A button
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
    ///   "Overflow" holding the List, whose three children are ListItems with no state: the list selects nothing, so they are not
    ///   Selectable (design §4.4.1, "The state that can be selected"). The second list: two ListItems and the Button.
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
        SemanticsStates[] items = [.. app.FindByRole(SemanticsRole.ListItem).Select(item => app.AccessibilityOf(item).States)];
        first.Set(false);
        second.Set(true);
        _ = app.PumpAndSettle();
        int otherItems = app.FindByRole(SemanticsRole.ListItem).Count;
        AccessibilityNodeInfo otherList = app.AccessibilityOf(other);

        Assert.Equal((SemanticsRole.Button, "View 3 more people", false), (closed.Role, closed.Name, closed.IsExpanded));
        Assert.Equal(SemanticsRole.Button, plain.Role);
        Assert.True(opened.IsExpanded);
        Assert.Equal((SemanticsRole.Dialog, "Overflow"), (dialog.Role, dialog.Name));
        Assert.Equal((SemanticsRole.List, 3), (listInfo.Role, listInfo.ChildCount));
        Assert.Equal([SemanticsStates.None, SemanticsStates.None, SemanticsStates.None], items);
        Assert.Equal((SemanticsRole.List, 3, 2), (otherList.Role, otherList.ChildCount, otherItems));
    }

    /// <summary>
    /// With nothing focusable in the list, the list's box takes the focus when it opens and keeps it on Tab (PR #1309's question 10:
    /// the surface alone takes the focus); Esc gives it back to the button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The button, focused, and a closed overflow list of three boxes that take no focus.
    ///
    /// Steps:
    /// - Enter; settle; read the focused node; Tab; read it; Esc; settle; read it.
    ///
    /// Expected:
    /// - The dialog's box focused, and still after Tab; the button focused after Esc.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OverflowList_Focus_OnTheBoxAlone_AndBackOnEsc()
    {
        var open = Signal.Create(false);
        Element button = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() => Column(button = Box().Width(40).Height(30).OverflowList(open, Items)));
        _ = app.PumpAndSettle();
        Assert.True(app.Focus(button));

        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        NodeHandle box = Assert.Single(app.FindByRole(SemanticsRole.Dialog)).Node;
        NodeHandle opened = app.Tree.Focus.Focused;
        _ = app.Keyboard.Press(Key.Tab);
        _ = app.PumpAndSettle();
        NodeHandle afterTab = app.Tree.Focus.Focused;
        _ = app.Keyboard.Press(Key.Escape);
        _ = app.PumpAndSettle();

        Assert.Equal(box, opened);
        Assert.Equal(box, afterTab);
        Assert.Equal(button.Node, app.Tree.Focus.Focused);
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

    private static Element Items() => Column(Box().Width(50).Height(20), Box().Width(50).Height(20), Box().Width(50).Height(20));

    // Two plain boxes and a third that has its own role, which keeps it.
    private static Element Others() =>
        Column(
            Box().Width(50).Height(20),
            Box().Width(50).Height(20),
            Box().Width(50).Height(20).Accessible(new AccessibilityInfo { Role = SemanticsRole.Button })
        );
}
