using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The kinds of a menu's items (row B8, design §13.1, "The kinds of menu items"): the check item, the radio item, the separator,
// and the group's heading, in a menu opened from a 100 × 30 anchor over a headless window of 800 × 600. The items are boxes of
// 200 × 30 in a column, so that no test needs text.
public sealed class MenuItemKindsTests
{
    /// <summary>
    /// A check item shows its value as the checked pseudo-state and as a checked check item of a menu, and choosing it closes the
    /// menu and then turns the value over.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A focusable anchor, focused, with a menu of one check item of a signal at false. Each write to the signal records whether
    ///   the menu's signal was still true and how many popups were open, as it happened.
    ///
    /// Steps:
    /// - Open the menu and settle; read the item. Press Enter and settle. Open the menu again and settle; read the item. Click it
    ///   and settle.
    ///
    /// Expected:
    /// - First read: no Checked, role MenuItemCheckBox, no state. After Enter: the signal true, no popup, the anchor focused.
    ///   Second read: Checked, state Checked. After the click: the signal false and no popup. Both writes came after the menu
    ///   closed: its signal false and no popup open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuCheckboxItem_Chosen_ClosesTheMenu_ThenTurnsTheValueOver()
    {
        var open = Signal.Create(false);
        HeadlessApp? running = null;
        var writes = new WriteProbe<bool>(() => (open.Peek(), running!.Popups.Count));
        var value = Signal.Create(false, writes);
        Element anchor = default;
        Element item = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            anchor = Box().Width(100).Height(30).Focusable().Menu(open, () => Column(item = MenuCheckboxItem(value, Box().Width(200).Height(30))))
        );
        running = app;
        _ = app.Focus(anchor);
        var seen = new List<(bool, SemanticsRole, SemanticsStates)>();

        open.Set(true);
        _ = app.PumpAndSettle();
        seen.Add(Read(app, item));
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        bool afterEnter = value.Get();
        int popups = app.Popups.Count;
        NodeHandle focused = app.Tree.MainWindow.Focus.Focused;
        open.Set(true);
        _ = app.PumpAndSettle();
        seen.Add(Read(app, item));
        app.Pointer.Click(item);
        _ = app.PumpAndSettle();

        Assert.Equal(
            [(false, SemanticsRole.MenuItemCheckBox, SemanticsStates.None), (true, SemanticsRole.MenuItemCheckBox, SemanticsStates.Checked)],
            seen
        );
        Assert.True(afterEnter);
        Assert.Equal(anchor.Node, focused);
        Assert.Equal(0, popups);
        Assert.False(value.Get());
        Assert.Empty(app.Popups);
        Assert.Equal([(false, 0), (false, 0)], writes.Seen);
    }

    /// <summary>
    /// The radio items of a group show the one whose value the group has as checked, and choosing one closes the menu and writes
    /// its value to the group.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu of three radio items of a signal at 1, for the values 1, 2, and 3. Each write to the signal records whether the
    ///   menu's signal was still true and how many popups were open, as it happened.
    ///
    /// Steps:
    /// - Open the menu and settle; read the three items. Press Down and Enter and settle. Open the menu again and settle; read
    ///   the three items.
    ///
    /// Expected:
    /// - First: the first item checked (pseudo-state and state Checked), role MenuItemRadio for all. After Enter: the signal 2 and
    ///   no popup, written after the menu closed (its signal false, no popup open). Second: the second item checked, the others
    ///   not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuRadioItem_Chosen_WritesItsValue_AndTheGroupShowsIt()
    {
        var open = Signal.Create(false);
        HeadlessApp? running = null;
        var writes = new WriteProbe<int>(() => (open.Peek(), running!.Popups.Count));
        var group = Signal.Create(1, writes);
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Menu(open, () =>
                    Column(
                        items[0] = MenuRadioItem(group, 1, Box().Width(200).Height(30)),
                        items[1] = MenuRadioItem(group, 2, Box().Width(200).Height(30)),
                        items[2] = MenuRadioItem(group, 3, Box().Width(200).Height(30))
                    )
                )
        );
        running = app;

        open.Set(true);
        _ = app.PumpAndSettle();
        (bool, SemanticsRole, SemanticsStates)[] first = [.. items.Select(i => Read(app, i))];
        _ = app.Keyboard.Press(Key.Down);
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        int chosen = group.Get();
        int popups = app.Popups.Count;
        open.Set(true);
        _ = app.PumpAndSettle();
        (bool, SemanticsRole, SemanticsStates)[] second = [.. items.Select(i => Read(app, i))];

        Assert.Equal(
            [
                (true, SemanticsRole.MenuItemRadio, SemanticsStates.Checked),
                (false, SemanticsRole.MenuItemRadio, SemanticsStates.None),
                (false, SemanticsRole.MenuItemRadio, SemanticsStates.None),
            ],
            first
        );
        Assert.Equal(2, chosen);
        Assert.Equal(0, popups);
        Assert.Equal([(false, 0)], writes.Seen);
        Assert.Equal(
            [
                (false, SemanticsRole.MenuItemRadio, SemanticsStates.None),
                (true, SemanticsRole.MenuItemRadio, SemanticsStates.Checked),
                (false, SemanticsRole.MenuItemRadio, SemanticsStates.None),
            ],
            second
        );
    }

    /// <summary>
    /// A separator and a group's heading take no focus: the menu opens on the first item past the heading, and Up and Down pass
    /// over both, round at the ends. Assistive technology reads the separator as one, and the heading has no node of its own: it
    /// is its text alone (design §13.1, "The kinds of menu items").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu of a heading, an item, a separator, and an item.
    ///
    /// Steps:
    /// - Open the menu and settle; read the focused node. Press Down, Down, Up, settling after each; read the focused node after
    ///   each. Read the separator's role and look for the heading in the accessibility tree.
    ///
    /// Expected:
    /// - The first item, the second, the first, the second. The separator's role is Separator; the heading is not in the
    ///   accessibility tree; neither can take the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SeparatorAndHeading_TakeNoFocus_AndTheKeysPassOverThem()
    {
        var open = Signal.Create(false);
        Element header = default;
        Element separator = default;
        Element first = default;
        Element second = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Menu(open, () =>
                    Column(
                        header = MenuGroupHeader(Box().Width(200).Height(20)),
                        first = MenuItem(Box().Width(200).Height(30), () => { }),
                        separator = MenuSeparator().Width(200).Height(1),
                        second = MenuItem(Box().Width(200).Height(30), () => { })
                    )
                )
        );

        open.Set(true);
        _ = app.PumpAndSettle();
        var focused = new List<NodeHandle> { app.Tree.MainWindow.Focus.Focused };
        foreach (Key key in new[] { Key.Down, Key.Down, Key.Up })
        {
            _ = app.Keyboard.Press(key);
            _ = app.PumpAndSettle();
            focused.Add(app.Tree.MainWindow.Focus.Focused);
        }

        Assert.Equal([first.Node, second.Node, first.Node, second.Node], focused);
        Assert.Equal(SemanticsRole.Separator, app.AccessibilityOf(separator).Role);
        Assert.False(app.Tree.MainWindow.Focus.CanFocus(separator.Node));
        Assert.False(app.Tree.MainWindow.Focus.CanFocus(header.Node));
        _ = Assert.Throws<InvalidOperationException>(() => app.AccessibilityOf(header));
    }

    /// <summary>
    /// A check item that names an action dispatches it from where the focus was, shows the app's signal as its checked state, and
    /// gives assistive technology the keys that ask for the action, as a plain item that names an action does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A box that opens a menu by a signal, with a check item that names <c>Ping</c> and reads a signal at false. A focused box
    ///   beside it handles <c>Ping</c> by turning the signal over. The row <c>ctrl-p</c> binds <c>Ping</c>.
    ///
    /// Steps:
    /// - Open the menu and settle; read the item and its keyboard shortcut. Press Enter and settle. Open the menu again and settle;
    ///   read the item.
    ///
    /// Expected:
    /// - First: no Checked, role MenuItemCheckBox, no state, a keyboard shortcut. After Enter: the signal true, no popup, the box
    ///   focused. Second: Checked and state Checked, with the same keyboard shortcut.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuCheckboxItem_OfAnAction_Dispatches_AndShowsTheAppsValue()
    {
        var open = Signal.Create(false);
        var isChecked = Signal.Create(false);
        Element item = default;
        Element focused = default;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element anchor = Box().Width(100).Height(30);
            _ = anchor.Menu(open, () => Column(item = MenuCheckboxItem(new Ping(), isChecked, _ => Box().Width(200).Height(30))));
            focused = Box().Width(60).Height(20).Focusable().OnAction((in ActionEvent<Ping> _) => isChecked.Set(!isChecked.Peek()));
            return Column(anchor, focused);
        });
        _ = app.Keymap.Bind("ctrl-p", new Ping());
        _ = app.Focus(focused);
        _ = app.PumpAndSettle();

        open.Set(true);
        _ = app.PumpAndSettle();
        (bool, SemanticsRole, SemanticsStates) first = Read(app, item);
        string? shortcut = app.AccessibilityOf(item).KeyboardShortcut;
        _ = app.Keyboard.Press(Key.Enter);
        _ = app.PumpAndSettle();
        bool afterEnter = isChecked.Get();
        int popups = app.Popups.Count;
        NodeHandle focusedAfter = app.Tree.MainWindow.Focus.Focused;
        open.Set(true);
        _ = app.PumpAndSettle();
        (bool, SemanticsRole, SemanticsStates) second = Read(app, item);

        Assert.Equal((false, SemanticsRole.MenuItemCheckBox, SemanticsStates.None), first);
        Assert.False(string.IsNullOrEmpty(shortcut));
        Assert.True(afterEnter);
        Assert.Equal(0, popups);
        Assert.Equal(focused.Node, focusedAfter);
        Assert.Equal((true, SemanticsRole.MenuItemCheckBox, SemanticsStates.Checked), second);
        Assert.Equal(shortcut, app.AccessibilityOf(item).KeyboardShortcut);
    }

    /// <summary>
    /// A press on a radio item chooses it as Enter does: the menu closes, the group takes the item's value, and the item that was
    /// checked is not any more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu of three radio items of a signal at 1, for the values 1, 2, and 3.
    ///
    /// Steps:
    /// - Open the menu and settle; click the third item and settle. Open the menu again and settle; read the three items.
    ///
    /// Expected:
    /// - After the click: the signal 3 and no popup. The first item unchecked (no pseudo-state, no state), the second unchecked,
    ///   the third checked (pseudo-state and state Checked).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MenuRadioItem_Clicked_ChecksIt_AndUnchecksTheOneBefore()
    {
        var open = Signal.Create(false);
        var group = Signal.Create(1);
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Menu(open, () =>
                    Column(
                        items[0] = MenuRadioItem(group, 1, Box().Width(200).Height(30)),
                        items[1] = MenuRadioItem(group, 2, Box().Width(200).Height(30)),
                        items[2] = MenuRadioItem(group, 3, Box().Width(200).Height(30))
                    )
                )
        );

        open.Set(true);
        _ = app.PumpAndSettle();
        app.Pointer.Click(items[2]);
        _ = app.PumpAndSettle();
        int chosen = group.Get();
        int popups = app.Popups.Count;
        open.Set(true);
        _ = app.PumpAndSettle();
        (bool, SemanticsRole, SemanticsStates)[] seen = [.. items.Select(i => Read(app, i))];

        Assert.Equal(3, chosen);
        Assert.Equal(0, popups);
        Assert.Equal(
            [
                (false, SemanticsRole.MenuItemRadio, SemanticsStates.None),
                (false, SemanticsRole.MenuItemRadio, SemanticsStates.None),
                (true, SemanticsRole.MenuItemRadio, SemanticsStates.Checked),
            ],
            seen
        );
    }

    /// <summary>
    /// A disabled check item and a disabled radio item are not chosen by a press: the values stay, and the menu stays open. A
    /// check item whose action no node would handle is disabled, and a press on it dispatches nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A menu of a disabled check item of a signal at false, a disabled radio item for 2 of a group at 1, and a check item that
    ///   names <c>Ping</c> and reads a signal at false. No node handles <c>Ping</c>, so the action could not run from the
    ///   context node (<c>CanDispatch</c> is false).
    ///
    /// Steps:
    /// - Open the menu and settle; read whether each item is disabled. Click each of the three, settling after each.
    ///
    /// Expected:
    /// - The three have the disabled pseudo-state. The check signal false, the group 1, the action's signal false, and the menu
    ///   still open (one popup).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisabledItems_AndAnActionNoneHandles_AreNotChosen()
    {
        var open = Signal.Create(false);
        var value = Signal.Create(false);
        var group = Signal.Create(1);
        var isChecked = Signal.Create(false);
        var items = new Element[3];
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
            Box()
                .Width(100)
                .Height(30)
                .Menu(open, () =>
                    Column(
                        items[0] = MenuCheckboxItem(value, Box().Width(200).Height(30), enabled: false),
                        items[1] = MenuRadioItem(group, 2, Box().Width(200).Height(30), enabled: false),
                        items[2] = MenuCheckboxItem(new Ping(), isChecked, _ => Box().Width(200).Height(30))
                    )
                )
        );

        open.Set(true);
        _ = app.PumpAndSettle();
        bool[] disabled = [.. items.Select(i => (app.Tree.Nodes.GetRef(i.Node).Pseudo & PseudoState.Disabled) != 0)];
        foreach (Element item in items)
        {
            app.Pointer.Click(item);
            _ = app.PumpAndSettle();
        }

        Assert.Equal([true, true, true], disabled);
        Assert.False(value.Get());
        Assert.Equal(1, group.Get());
        Assert.False(isChecked.Get());
        _ = Assert.Single(app.Popups);
    }

    // The checked pseudo-state of an item, and its role and states to assistive technology.
    private static (bool Checked, SemanticsRole Role, SemanticsStates States) Read(HeadlessApp app, Element item)
    {
        AccessibilityNodeInfo node = app.AccessibilityOf(item);
        return ((app.Tree.Nodes.GetRef(item.Node).Pseudo & PseudoState.Checked) != 0, node.Role, node.States);
    }

    private sealed class Ping : IAction;

    // A comparer that a signal asks on each write, before the value changes: it records what the probe reads at that moment.
    private sealed class WriteProbe<T>(Func<(bool MenuOpen, int Popups)> probe) : IEqualityComparer<T>
    {
        public List<(bool MenuOpen, int Popups)> Seen { get; } = [];

        public bool Equals(T? x, T? y)
        {
            Seen.Add(probe());
            return EqualityComparer<T>.Default.Equals(x, y);
        }

        public int GetHashCode(T obj) => obj is null ? 0 : EqualityComparer<T>.Default.GetHashCode(obj);
    }
}
