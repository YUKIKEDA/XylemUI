using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The command bar flyout (row B8, design §13.1, "The menu and toolbar group", "CommandBarFlyout") in a headless window of 800 × 600:
// how it opens in each show mode, its "More" button and list, the arrows and Tab through the bar and the list, the items that name
// actions, what closes it, and what assistive technology reads. A focusable "editor" box of 60 × 20 is the flyout's anchor, and a
// focusable box "other" follows it, then a row of a box 600 wide and a box of 100 × 100 that counts its clicks. The looks are boxes, so that no test needs text: a bar item 40 × 20, a bar separator 10 × 20, the
// "More" button 30 × 20, a list item 200 × 30, a list separator 200 × 1.
public sealed class CommandBarFlyoutTests
{
    /// <summary>
    /// A standard flyout opens with the list open and the bar's first enabled item focused; a transient one shows the bar alone and
    /// leaves the focus where it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a" (disabled), "b"; secondary buttons "s", "t". The editor focused.
    ///
    /// Steps:
    /// - Open it standard; read the focus, whether the list shows, and the "More" button's states; close it with Esc. Open it
    ///   transient; read the same.
    ///
    /// Expected:
    /// - Standard: "b" focused, the list shown, "More" expanded. Transient: the editor focused, the list hidden, "More" collapsed;
    ///   one popup open.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_StandardShowsTheList_TransientTheBarAlone()
    {
        CommandBarItem[] primary = [Disabled("a"), Button("b")];
        await using Scene standard = await Scene.StartAsync(primary, [Button("s"), Button("t")]);
        standard.Open();
        (string, bool, bool?) asStandard = (standard.FocusedName(), standard.ListShown(), standard.MoreExpanded());
        _ = standard.App.Keyboard.Press(Key.Escape);
        _ = standard.App.PumpAndSettle();
        int afterEsc = standard.App.Popups.Count;

        await using Scene transient = await Scene.StartAsync(primary, [Button("s"), Button("t")], FlyoutShowMode.Transient);
        transient.Open();

        Assert.Equal(("b", true, (bool?)true), asStandard);
        Assert.Equal(0, afterEsc);
        Assert.Equal(("editor", false, (bool?)false), (transient.FocusedName(), transient.ListShown(), transient.MoreExpanded()));
        _ = Assert.Single(transient.App.Popups);
    }

    /// <summary>
    /// A flyout that is always expanded opens as a standard one, whatever its show mode says, with the list open and no "More"
    /// button, and its list does not close; a flyout with no secondary item has no "More" button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; secondary button "s"; the options transient and always expanded. Then a flyout of "a" alone.
    ///
    /// Steps:
    /// - Open the first; read the focus, the list, and whether "More" is hidden. Open the second; read whether "More" is hidden.
    ///
    /// Expected:
    /// - "a" focused, the list shown, "More" hidden. The second: "More" hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AlwaysExpanded_OpensStandard_WithNoMoreButton()
    {
        await using Scene scene = await Scene.StartAsync([Button("a")], [Button("s")], FlyoutShowMode.Transient, alwaysExpanded: true);
        scene.Open();
        (string, bool, bool) expanded = (scene.FocusedName(), scene.ListShown(), scene.Hides(scene.More));

        await using Scene plain = await Scene.StartAsync([Button("a")], []);
        plain.Open();

        Assert.Equal(("a", true, true), expanded);
        Assert.True(plain.Hides(plain.More));
    }

    /// <summary>
    /// A standard flyout with no primary item focuses the list's first enabled item, as WinUI focuses the first secondary command
    /// when there is no primary one; with primary items none of which is enabled, the bar's tab stop, the "More" button, takes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - No primary item; secondary buttons "s" (disabled) and "t". Then buttons "a" and "b", both disabled; secondary button "u".
    ///
    /// Steps:
    /// - Open each standard; read the focus.
    ///
    /// Expected:
    /// - The first: "t" focused, the list shown. The second: "More" focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_StandardWithNoUsablePrimary_FocusesTheListOrMore()
    {
        await using Scene empty = await Scene.StartAsync([], [Disabled("s"), Button("t")]);
        empty.Open();
        (string, bool) noPrimary = (empty.FocusedName(), empty.ListShown());

        await using Scene disabled = await Scene.StartAsync([Disabled("a"), Disabled("b")], [Button("u")]);
        disabled.Open();

        Assert.Equal(("t", true), noPrimary);
        Assert.Equal("More", disabled.FocusedName());
    }

    /// <summary>
    /// Assistive technology's Expand and Collapse on the "More" button open and close the list; a flyout that is always expanded
    /// shows assistive technology no "More" button to collapse, and its list stays open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; secondary button "s"; transient. Then the same, always expanded.
    ///
    /// Steps:
    /// - Open the first; Expand the "More" button through the accessibility tree and pump; read the list and its expanded state;
    ///   Collapse it and read the same. Open the second; look for the "More" button in the accessibility tree; read the list.
    ///
    /// Expected:
    /// - After Expand: the list shown, "More" expanded. After Collapse: the list hidden, "More" collapsed. The second: no node for
    ///   "More", the list shown.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ExpandAndCollapse_FromAssistiveTechnology_OpenAndCloseTheList()
    {
        await using Scene scene = await Scene.StartAsync([Button("a")], [Button("s")], FlyoutShowMode.Transient);
        scene.Open();
        _ = scene.App.AccessibilityOf(scene.More);
        AccessibilityTree tree = scene.App.Tree.MainWindow.Accessibility;
        tree.SetExpanded(tree.Find(scene.More.Node)!, open: true);
        _ = scene.App.PumpAndSettle();
        (bool, bool?) expanded = (scene.ListShown(), scene.MoreExpanded());
        tree.SetExpanded(tree.Find(scene.More.Node)!, open: false);
        _ = scene.App.PumpAndSettle();
        (bool, bool?) collapsed = (scene.ListShown(), scene.MoreExpanded());

        await using Scene always = await Scene.StartAsync([Button("a")], [Button("s")], alwaysExpanded: true);
        always.Open();
        _ = always.App.AccessibilityOf(always.Editor);
        AccessibilityNode? alwaysMore = always.App.Tree.MainWindow.Accessibility.Find(always.More.Node);

        Assert.Equal((true, (bool?)true), expanded);
        Assert.Equal((false, (bool?)false), collapsed);
        Assert.Null(alwaysMore);
        Assert.True(always.ListShown());
    }

    /// <summary>
    /// A click on the "More" button opens the list and closes it again, keeping the focus where it was; a list closed with the focus
    /// in it gives the focus to the "More" button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; secondary buttons "s", "t"; transient. The editor focused.
    ///
    /// Steps:
    /// - Open it; click "More"; read the list and the focus. Click "More" again; read the list. Click "More", focus "t", and press
    ///   Enter on "More" after focusing it from the list with Up twice; read the list and the focus.
    ///
    /// Expected:
    /// - Shown and the editor focused; hidden; after Enter on "More", hidden and "More" focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MoreButton_OpensAndClosesTheList()
    {
        await using Scene scene = await Scene.StartAsync([Button("a")], [Button("s"), Button("t")], FlyoutShowMode.Transient);
        scene.Open();
        scene.App.Pointer.Click(scene.More);
        _ = scene.App.PumpAndSettle();
        (bool, string) opened = (scene.ListShown(), scene.FocusedName());
        scene.App.Pointer.Click(scene.More);
        _ = scene.App.PumpAndSettle();
        bool closed = scene.ListShown();

        scene.App.Pointer.Click(scene.More);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Node("t"));
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.PumpAndSettle();
        string onMore = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, "editor"), opened);
        Assert.False(closed);
        Assert.Equal("More", onMore);
        Assert.Equal((false, "More"), (scene.ListShown(), scene.FocusedName()));
    }

    /// <summary>
    /// A transient flyout turns standard when its list opens (WinUI's CommandBarFlyout.cpp lines 345 to 352): it is no longer of
    /// Transient, the focus keeps a scope for it, and it stays so while the list closes again; the next opening is transient again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; secondary button "s"; transient. The editor focused.
    ///
    /// Steps:
    /// - Open it; read whether its popup is of Transient, whether the focus has a scope for it, and the count of popups of Transient.
    ///   Expand "More" from assistive technology (no pointer rests on it, so no tooltip and its text show); read the same and the
    ///   focus. Collapse it; read the same. Close it with Esc, open it again; read the same.
    ///
    /// Expected:
    /// - Opened: of Transient, no scope, one. After Expand: not of Transient, a scope, none, the editor focused. After Collapse: the
    ///   same. The next opening: of Transient, no scope, one.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_TurnsStandard_WhenTheListOpens()
    {
        await using Scene scene = await Scene.StartAsync([Button("a")], [Button("s")], FlyoutShowMode.Transient);
        scene.Open();
        (bool, bool, int) opened = scene.ShowState();
        scene.ExpandMore(open: true);
        (bool, bool, int) expanded = scene.ShowState();
        string focused = scene.FocusedName();
        scene.ExpandMore(open: false);
        (bool, bool, int) collapsed = scene.ShowState();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        scene.Open();

        Assert.Equal((true, false, 1), opened);
        Assert.Equal((false, true, 0), expanded);
        Assert.Equal("editor", focused);
        Assert.Equal((false, true, 0), collapsed);
        Assert.Equal((true, false, 1), scene.ShowState());
    }

    /// <summary>
    /// Once the list of a transient flyout opens, the flyout takes a press outside it, as a standard flyout does: the press closes it,
    /// reaches nothing under it, and the focus goes back to the node it came from (design §13.1, "CommandBarFlyout"; WinUI's
    /// CommandBarFlyout.cpp lines 345 to 352).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; secondary button "s"; transient. The editor focused; a 100 × 100 box that counts its clicks at (600, 40), outside
    ///   the flyout.
    ///
    /// Steps:
    /// - Open it; click "More"; focus "s" in the list; read the list and the focus. Click the counting box; settle; read whether the
    ///   flyout is open, the popups, the clicks, and the focus.
    ///
    /// Expected:
    /// - The list shown, "s" focused. Then closed, no popup, no click counted, the editor focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Transient_AfterTheListOpens_TakesTheOutsidePress_AndGivesTheFocusBack()
    {
        await using Scene scene = await Scene.StartAsync([Button("a")], [Button("s")], FlyoutShowMode.Transient);
        scene.Open();
        scene.App.Pointer.Click(scene.More);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Node("s"));
        _ = scene.App.PumpAndSettle();
        (bool, string) inList = (scene.ListShown(), scene.FocusedName());

        scene.App.Pointer.Click(scene.Counter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, "s"), inList);
        Assert.Equal((false, 0, 0, "editor"), (scene.IsOpen, scene.App.Popups.Count, scene.Clicks, scene.FocusedName()));
    }

    /// <summary>
    /// The bar hides the primary items that do not fit from its end, and the list shows them first, a line, and then the secondary
    /// items; the arrows go from the bar's last item shown to "More" and on to the list's items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a" to "e"; secondary button "s"; standard, the surface at most 150 wide: "More" and three items fit.
    ///
    /// Steps:
    /// - Open it; read whether the bar hides "c" and "d", and the list's entries shown. Right three times, Down three times.
    ///
    /// Expected:
    /// - "c" shown, "d" hidden; "de|s". "b", "c", "More", "d", "e", "s".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_MovesTheBarsLastItemsIntoTheList()
    {
        CommandBarItem[] primary = [Button("a"), Button("b"), Button("c"), Button("d"), Button("e")];
        await using Scene scene = await Scene.StartAsync(primary, [Button("s")], maxWidth: 150);
        scene.Open();
        (bool, bool, string) shown = (scene.Hides(scene.Node("c")), scene.Hides(scene.Node("d")), scene.ListEntriesShown());

        List<string> seen = scene.Presses(Key.Right, Key.Right, Key.Right, Key.Down, Key.Down, Key.Down);

        Assert.Equal((false, true, "de|s"), shown);
        Assert.Equal(["b", "c", "More", "d", "e", "s"], seen);
    }

    /// <summary>
    /// A primary item that the bar hid and the list shows closes the flyout when chosen there, as the list's other items do (PR
    /// #1497's question, the owner's decision; WinUI closes on the secondary items alone, CommandBarFlyout.cpp lines 398 to 422).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a" to "c", the button "d" whose callback reads whether the flyout is open, and the toggle "e"; secondary button "s";
    ///   standard, the surface at most 150 wide, so the bar hides "d" and "e".
    ///
    /// Steps:
    /// - Open it; click the list's "d"; settle; read what the callback read and the count of popups. Open it again; focus the list's
    ///   "e"; press Enter; settle; read the toggle's value and the count of popups.
    ///
    /// Expected:
    /// - The callback ran once with the flyout closed; no popup. The toggle on; no popup.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_AMovedPrimaryItemChosenInTheList_ClosesTheFlyout()
    {
        int runs = 0;
        bool? openWhenRun = null;
        var on = Signal.Create(false);
        Scene? holder = null;
        CommandBarItem[] primary =
        [
            Button("a"),
            Button("b"),
            Button("c"),
            new CommandBarButton(
                () => "d",
                () =>
                {
                    runs++;
                    openWhenRun = holder!.IsOpen;
                }
            ),
            new CommandBarToggle(on, () => "e"),
        ];
        await using Scene scene = await Scene.StartAsync(primary, [Button("s")], maxWidth: 150);
        holder = scene;
        scene.Open();
        scene.App.Pointer.Click(scene.ListNode("d"));
        _ = scene.App.PumpAndSettle();
        (int, bool?, int) chosen = (runs, openWhenRun, scene.App.Popups.Count);

        scene.Open();
        _ = scene.App.Focus(scene.ListNode("e"));
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, (bool?)false, 0), chosen);
        Assert.Equal((true, 0), (on.Get(), scene.App.Popups.Count));
    }

    /// <summary>
    /// With no secondary item, "More" shows only while the bar hides an item, and opens the list of the hidden ones.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a" to "e", no secondary item, transient; the surface at most 150 wide. Then the same with no limit.
    ///
    /// Steps:
    /// - Open it; read whether "More" and the list show. Expand "More" from assistive technology; read the list's entries shown.
    ///   Open the second; read whether "More" shows.
    ///
    /// Expected:
    /// - "More" shown, the list hidden; "de". The second: "More" hidden.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_WithNoSecondary_ShowsMoreWhileItHides()
    {
        CommandBarItem[] primary = [Button("a"), Button("b"), Button("c"), Button("d"), Button("e")];
        await using Scene scene = await Scene.StartAsync(primary, [], FlyoutShowMode.Transient, maxWidth: 150);
        scene.Open();
        (bool, bool) opened = (scene.Hides(scene.More), scene.ListShown());
        scene.ExpandMore(open: true);
        string entries = scene.ListEntriesShown();

        await using Scene wide = await Scene.StartAsync(primary, [], FlyoutShowMode.Transient);
        wide.Open();

        Assert.Equal((false, false), opened);
        Assert.Equal("de", entries);
        Assert.True(wide.Hides(wide.More));
    }

    /// <summary>
    /// Left and Right move along the bar and its "More" button, past the disabled items and the separators, and stop at the ends;
    /// in the list they do nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a", a separator, "b" (disabled), "c"; secondary button "s". Standard, so "a" is focused.
    ///
    /// Steps:
    /// - Left; Right three times; Right; Left. Focus "s"; Left; Right.
    ///
    /// Expected:
    /// - "a", "c", "More", "More", "More", "c"; then "s", "s".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LeftAndRight_StopAtTheEnds()
    {
        CommandBarItem[] primary = [Button("a"), new CommandBarSeparator(), Disabled("b"), Button("c")];
        await using Scene scene = await Scene.StartAsync(primary, [Button("s")]);
        scene.Open();
        List<string> seen = scene.Presses(Key.Left, Key.Right, Key.Right, Key.Right, Key.Right, Key.Left);
        _ = scene.App.Focus(scene.Node("s"));
        seen.AddRange(scene.Presses(Key.Left, Key.Right));

        Assert.Equal(["a", "c", "More", "More", "More", "c", "s", "s"], seen);
    }

    /// <summary>
    /// Up and Down go through the bar, the "More" button, and the list, past the disabled items and the separators, round the ends,
    /// and open a closed list when they reach it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a", "b"; secondary buttons "s", a separator, "t" (disabled), "u"; transient. The flyout opened, "a" focused.
    ///
    /// Steps:
    /// - Down twice; read the list. Down three times. Up twice.
    ///
    /// Expected:
    /// - "b", "More", the list hidden; then "s" with the list shown, "u", "a" round the end; then "u" round the start, "s".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task UpAndDown_GoThroughTheBarAndTheList_AndRound()
    {
        CommandBarItem[] secondary = [Button("s"), new CommandBarSeparator(), Disabled("t"), Button("u")];
        await using Scene scene = await Scene.StartAsync([Button("a"), Button("b")], secondary, FlyoutShowMode.Transient);
        scene.Open();
        _ = scene.App.Focus(scene.Node("a"));
        List<string> seen = scene.Presses(Key.Down, Key.Down);
        bool closedOnMore = !scene.ListShown();
        seen.AddRange(scene.Presses(Key.Down));
        bool openOnS = scene.ListShown();
        seen.AddRange(scene.Presses(Key.Down, Key.Down, Key.Up, Key.Up));

        Assert.Equal(["b", "More", "s", "u", "a", "u", "s"], seen);
        Assert.True(closedOnMore);
        Assert.True(openOnS);
    }

    /// <summary>
    /// Tab from the bar while the list is closed opens it and focuses its first item; then Tab stops at the bar once and at the list
    /// once, each at its item focused last; with the list open, Tab leaves the bar as the flyout's Tab does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons "a", "b"; secondary buttons "s", "t"; standard. The flyout opened, "b" focused, the list closed by a click on "More".
    ///
    /// Steps:
    /// - Tab; read the list. Down (to "t"); Tab; Tab.
    ///
    /// Expected:
    /// - "s" with the list shown; then "t"; Tab to "b", the bar's item focused last; Tab to "t", the list's.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_OpensTheList_ThenStopsOnceInEach()
    {
        await using Scene scene = await Scene.StartAsync([Button("a"), Button("b")], [Button("s"), Button("t")]);
        scene.Open();
        _ = scene.App.Focus(scene.Node("b"));
        scene.App.Pointer.Click(scene.More);
        _ = scene.App.PumpAndSettle();
        List<string> seen = scene.Presses(Key.Tab);
        bool shown = scene.ListShown();
        seen.AddRange(scene.Presses(Key.Down, Key.Tab, Key.Tab));

        Assert.True(shown);
        Assert.Equal(["s", "t", "b", "t"], seen);
    }

    /// <summary>
    /// Shift+Tab from the bar while the list is closed opens it and focuses its first item too; with no secondary item, Tab leaves
    /// the bar as the flyout's Tab does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; secondary buttons "s", "t"; standard, "a" focused, the list closed by a click on "More". Then a standard flyout
    ///   of "a" and "b" with no secondary item.
    ///
    /// Steps:
    /// - Shift+Tab. In the second, Tab.
    ///
    /// Expected:
    /// - "s"; in the second, the focus still in the flyout, on "a", the bar's one stop.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ShiftTab_OpensTheListToo_AndNoListLeavesTabAlone()
    {
        await using Scene scene = await Scene.StartAsync([Button("a")], [Button("s"), Button("t")]);
        scene.Open();
        scene.App.Pointer.Click(scene.More);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        string backward = scene.FocusedName();

        await using Scene plain = await Scene.StartAsync([Button("a"), Button("b")], []);
        plain.Open();
        _ = plain.App.Keyboard.Press(Key.Tab);
        _ = plain.App.PumpAndSettle();

        Assert.Equal("s", backward);
        Assert.Equal("a", plain.FocusedName());
    }

    /// <summary>
    /// Home and End in the list go to its first and last item that can take the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; secondary buttons "s", "t", "u" (disabled). Standard, the list open.
    ///
    /// Steps:
    /// - Focus "s"; End; Home.
    ///
    /// Expected:
    /// - "t", "s".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HomeAndEnd_GoToTheListsEnds()
    {
        await using Scene scene = await Scene.StartAsync([Button("a")], [Button("s"), Button("t"), Disabled("u")]);
        scene.Open();
        _ = scene.App.Focus(scene.Node("s"));

        Assert.Equal(["t", "s"], scene.Presses(Key.End, Key.Home));
    }

    /// <summary>
    /// A chosen item of the list closes the flyout and then runs, a toggle of the list turns its value over and closes it; an item of
    /// the bar runs and leaves the flyout open, the focus where it was.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a" that counts, toggle "b" of a signal at false; secondary button "s" that notes whether the flyout's signal is true
    ///   when it runs,
    ///   and a secondary toggle "u" of a signal at false. Standard.
    ///
    /// Steps:
    /// - Open it; read the focus; click "a"; click "b"; read the popups and the focus. Click "s"; read. Open again; focus "u", Enter.
    ///
    /// Expected:
    /// - "a" counted once, "b" on, one popup open and "a" still focused. "s" ran with the signal false, the flyout closed. "u" on and the
    ///   flyout closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListItems_CloseTheFlyout_BarItemsLeaveItOpen()
    {
        int count = 0;
        bool? openWhenRun = null;
        var bold = Signal.Create(false);
        var wrap = Signal.Create(false);
        Scene? holder = null;
        CommandBarItem[] primary = [new CommandBarButton(() => "a", () => count++), new CommandBarToggle(bold, () => "b")];
        CommandBarItem[] secondary = [new CommandBarButton(() => "s", () => openWhenRun = holder!.IsOpen), new CommandBarToggle(wrap, () => "u")];
        await using Scene scene = await Scene.StartAsync(primary, secondary);
        holder = scene;
        scene.Open();
        scene.App.Pointer.Click(scene.Node("a"));
        scene.App.Pointer.Click(scene.Node("b"));
        _ = scene.App.PumpAndSettle();
        (int, bool, int, string) bar = (count, bold.Get(), scene.App.Popups.Count, scene.FocusedName());
        scene.App.Pointer.Click(scene.Node("s"));
        _ = scene.App.PumpAndSettle();
        (bool?, int) afterS = (openWhenRun, scene.App.Popups.Count);

        scene.Open();
        _ = scene.App.Focus(scene.Node("u"));
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, true, 1, "a"), bar);
        Assert.Equal(((bool?)false, 0), afterS);
        Assert.Equal((true, 0), (wrap.Get(), scene.App.Popups.Count));
    }

    /// <summary>
    /// The items that name actions read and dispatch them at the node the focus was on when the flyout opened: in the bar and in the
    /// list, also with the focus moved into the flyout.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A button "a" and a secondary button "s" of an action the editor handles, counting; a button "c" of an action nothing handles.
    ///   Standard, opened from the editor.
    ///
    /// Steps:
    /// - Open it (the focus goes to "a"); read whether "a" and "c" are disabled; press Enter on "a"; Down twice to "s" and press
    ///   Enter. Focus "other" and open it again; read whether "a" is disabled.
    ///
    /// Expected:
    /// - "a" enabled, "c" disabled; counted twice, the flyout closed after "s". From "other", "a" disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ActionItems_DispatchAtTheNodeFocusedWhenItOpened()
    {
        int count = 0;
        CommandBarItem[] primary = [new CommandBarButton(new Ping(), () => "a"), new CommandBarButton(new Pong(), () => "c")];
        await using Scene scene = await Scene.StartAsync(primary, [new CommandBarButton(new Ping(), () => "s")], editorAction: () => count++);
        scene.Open();
        (string, bool, bool) opened = (scene.FocusedName(), scene.IsDisabled(scene.Node("a")), scene.IsDisabled(scene.Node("c")));
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        int afterA = count;
        _ = scene.Presses(Key.Down, Key.Down);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (int, int) afterS = (count, scene.App.Popups.Count);

        _ = scene.App.Focus(scene.Other);
        scene.Open();
        bool fromOther = scene.IsDisabled(scene.Node("a"));

        Assert.Equal(("a", false, true), opened);
        Assert.Equal(1, afterA);
        Assert.Equal((2, 0), afterS);
        Assert.True(fromOther);
    }

    /// <summary>
    /// The separators of the list show only between two items: not first, not last, and once where two follow each other.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a"; the secondary items a separator, "s", two separators, "t", and a separator. Standard.
    ///
    /// Steps:
    /// - Open it; read the list's entries shown.
    ///
    /// Expected:
    /// - "s", one separator, "t".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ListSeparators_ShowOnlyBetweenTwoItems()
    {
        var separator = new CommandBarSeparator();
        await using Scene scene = await Scene.StartAsync([Button("a")], [separator, Button("s"), separator, separator, Button("t"), separator]);
        scene.Open();

        Assert.Equal("s|t", scene.ListEntriesShown());
    }

    /// <summary>
    /// Assistive technology reads a horizontal toolbar of buttons and toggles that can be checked, a "More" button named "More", and
    /// a menu of the list's items, its toggles check items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Button "a", a separator, toggle "b" of a signal at true; secondary button "s", secondary toggle "u" of a signal at false.
    ///   Standard.
    ///
    /// Steps:
    /// - Open it; read the bar, "a", the separator, "b", "More", the list, "s", and "u".
    ///
    /// Expected:
    /// - Toolbar, horizontal; Button "a"; Separator; Button checkable and checked; Button "More"; Menu; MenuItem; MenuItemCheckBox
    ///   with no Checked; the menu has 2 items, "s" the first and "u" the second: the primary items the bar shows are not counted.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsAToolbarAndAMenu()
    {
        CommandBarItem[] primary = [Button("a"), new CommandBarSeparator(), new CommandBarToggle(Signal.Create(true), () => "b")];
        await using Scene scene = await Scene.StartAsync(primary, [Button("s"), new CommandBarToggle(Signal.Create(false), () => "u")]);
        scene.Open();
        AccessibilityNodeInfo bar = scene.App.AccessibilityOf(scene.Bar);
        AccessibilityNodeInfo a = scene.App.AccessibilityOf(scene.Node("a"));
        AccessibilityNodeInfo separator = scene.App.AccessibilityOf(
            new Element(scene.App.Tree, scene.App.Tree.Nodes.GetRef(scene.Node("a").Node).NextSibling)
        );
        AccessibilityNodeInfo b = scene.App.AccessibilityOf(scene.Node("b"));
        AccessibilityNodeInfo more = scene.App.AccessibilityOf(scene.More);
        AccessibilityNodeInfo list = scene.App.AccessibilityOf(scene.List);
        AccessibilityNodeInfo s = scene.App.AccessibilityOf(scene.Node("s"));
        AccessibilityNodeInfo u = scene.App.AccessibilityOf(scene.Node("u"));

        Assert.Equal((SemanticsRole.Toolbar, SemanticsOrientation.Horizontal), (bar.Role, bar.Orientation));
        Assert.Equal((SemanticsRole.Button, "a"), (a.Role, a.Name));
        Assert.Equal(SemanticsRole.Separator, separator.Role);
        Assert.Equal((SemanticsRole.Button, SemanticsStates.Checkable | SemanticsStates.Checked), (b.Role, b.States));
        Assert.Equal((SemanticsRole.Button, "More"), (more.Role, more.Name));
        Assert.True(more.IsExpanded);
        Assert.Equal(SemanticsRole.Menu, list.Role);
        Assert.Equal(SemanticsRole.MenuItem, s.Role);
        Assert.Equal((2, 1, 2), (list.SizeOfSet, s.PositionInSet, u.PositionInSet));
        Assert.Equal((SemanticsRole.MenuItemCheckBox, SemanticsStates.None), (u.Role, u.States & SemanticsStates.Checked));
    }

    /// <summary>
    /// A secondary item cannot be a content, and the show mode is a value of its enum.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a flyout whose secondary item is a content; make one whose show mode is 7.
    ///
    /// Expected:
    /// - An <see cref="ArgumentException"/>, then an <see cref="ArgumentOutOfRangeException"/>.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task BadArguments_Throw()
    {
        var thrown = new List<Exception>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Element anchor = Box();
            var open = Signal.Create(false);
            Action[] makes =
            [
                () => anchor.CommandBarFlyout(open, [Button("a")], [new CommandBarContent(() => Box())]),
                () => anchor.CommandBarFlyout(open, [Button("a")], null, new CommandBarFlyoutOptions { ShowMode = (FlyoutShowMode)7 }),
            ];
            foreach (Action make in makes)
            {
                try
                {
                    make();
                }
                catch (ArgumentException e)
                {
                    thrown.Add(e);
                }
            }

            return anchor;
        });

        Assert.Equal([typeof(ArgumentException), typeof(ArgumentOutOfRangeException)], thrown.Select(e => e.GetType()));
    }

    private static CommandBarButton Button(string name) => new(() => name, () => { });

    private static CommandBarButton Disabled(string name) => Button(name) with { Enabled = Signal.Create(false) };

    private sealed class Ping : IAction;

    private sealed class Pong : IAction;

    // A window with the editor, which anchors the flyout, and another focusable box.
    private sealed class Scene : IAsyncDisposable
    {
        private readonly Dictionary<NodeHandle, string> _names = [];
        private readonly Dictionary<string, NodeHandle> _nodes = [];
        private readonly Dictionary<string, NodeHandle> _listNodes = [];
        private readonly List<NodeHandle> _listEntries = [];
        private readonly Signal<bool> _open = Signal.Create(false);
        private IReadOnlyList<CommandBarItem> _primary = [];

        public HeadlessApp App { get; private set; } = null!;

        public Element Editor { get; private set; }

        public Element Other { get; private set; }

        // A box outside the flyout that counts its clicks.
        public Element Counter { get; private set; }

        public int Clicks { get; private set; }

        // The nodes of the last opening.
        public Element Bar { get; private set; }

        public Element More { get; private set; }

        public Element List { get; private set; }

        public static async Task<Scene> StartAsync(
            IReadOnlyList<CommandBarItem> primary,
            IReadOnlyList<CommandBarItem> secondary,
            FlyoutShowMode mode = FlyoutShowMode.Standard,
            bool alwaysExpanded = false,
            Action? editorAction = null,
            float? maxWidth = null
        )
        {
            var scene = new Scene();
            scene.App = await HeadlessApp.StartAsync(() => scene.Build(primary, secondary, mode, alwaysExpanded, editorAction, maxWidth));
            _ = scene.App.Focus(scene.Editor);
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public ValueTask DisposeAsync() => App.DisposeAsync();

        // Opens the flyout and settles.
        public void Open()
        {
            _open.Set(true);
            _ = App.PumpAndSettle();
        }

        // The node of the last opening with the name.
        public Element Node(string name) => new(App.Tree, _nodes[name]);

        // The list's entry of the last opening with the name: a primary item's entry too.
        public Element ListNode(string name) => new(App.Tree, _listNodes[name]);

        public bool IsOpen => _open.Peek();

        public bool Hides(Element node) => App.Tree.Nodes.GetRef(node.Node).HidesSubtree;

        public bool ListShown() => !Hides(List);

        public bool? MoreExpanded() => App.AccessibilityOf(More).IsExpanded;

        // Expands or collapses "More" from assistive technology and settles.
        public void ExpandMore(bool open)
        {
            _ = App.AccessibilityOf(More);
            AccessibilityTree tree = App.Tree.MainWindow.Accessibility;
            tree.SetExpanded(tree.Find(More.Node)!, open);
            _ = App.PumpAndSettle();
        }

        // Whether the flyout's popup is of Transient, whether the focus has a scope for it, and the count of popups of Transient.
        public (bool Transient, bool Scope, int Count) ShowState()
        {
            PopupHandle popup = App.Tree.MainWindow.Popups.PopupContaining(More.Node)!;
            return (popup.Options.IsTransientShow, App.Tree.MainWindow.Focus.HasScope(popup.Root), App.Tree.MainWindow.Popups.TransientCount);
        }

        public bool IsDisabled(Element item) => App.Tree.Nodes.GetRef(item.Node).Input is { Disabled: true };

        // The names of the list's entries shown, the separators as "|".
        public string ListEntriesShown() =>
            string.Concat(_listEntries.Where(n => !App.Tree.Nodes.GetRef(n).HidesSubtree).Select(n => _names.GetValueOrDefault(n, "|")));

        public string FocusedName()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused == Editor.Node ? "editor"
                : focused == Other.Node ? "other"
                : focused == More.Node ? "More"
                : _names.GetValueOrDefault(focused, "?");
        }

        // Presses each key and settles, and returns the name of the node focused after each.
        public List<string> Presses(params Key[] keys)
        {
            var seen = new List<string>();
            foreach (Key key in keys)
            {
                _ = App.Keyboard.Press(key);
                _ = App.PumpAndSettle();
                seen.Add(FocusedName());
            }

            return seen;
        }

        private static string Label(CommandBarItem item) =>
            item switch
            {
                CommandBarButton b => b.Label(),
                CommandBarToggle t => t.Label(),
                _ => "|",
            };

        // Names a node; Node finds a primary item's node of the bar, not its entry of the list.
        private void Name(Element node, CommandBarItem item, bool inList = false)
        {
            string name = Label(item);
            _names[node.Node] = name;
            if (inList)
            {
                _listNodes[name] = node.Node;
            }

            if (!inList || !_primary.Contains(item))
            {
                _nodes[name] = node.Node;
            }
        }

        private Element Build(
            IReadOnlyList<CommandBarItem> primary,
            IReadOnlyList<CommandBarItem> secondary,
            FlyoutShowMode mode,
            bool alwaysExpanded,
            Action? editorAction,
            float? maxWidth
        )
        {
            Editor = Box().Width(60).Height(20).Focusable();
            if (editorAction is not null)
            {
                _ = Editor.OnAction((in ActionEvent<Ping> _) => editorAction());
            }

            Other = Box().Width(60).Height(20).Focusable();
            var options = new CommandBarFlyoutOptions
            {
                ShowMode = mode,
                AlwaysExpanded = alwaysExpanded,
                Button = _ => Box().Width(40).Height(20),
                MenuItem = _ => Box().Width(200).Height(30),
                Separator = place => place == CommandBarPlace.FlyoutBar ? Box().Width(10).Height(20) : Box().Width(200).Height(1),
                MoreButton = () => Box().Width(30).Height(20),
                List = entries =>
                {
                    _listEntries.Clear();
                    _listEntries.AddRange(entries.Select(e => e.Node));
                    return List = Column(entries);
                },
                Panel = column =>
                {
                    Bar = new Element(column.Tree!, column.Tree!.Nodes.GetRef(column.Node).FirstChild);
                    return maxWidth is { } width ? column.MaxWidth(width) : column;
                },
            };
            _primary = primary;
            var dress = new CommandBarDress(
                (node, _, item) => Name(node, item),
                (node, _, item) => Name(node, item, inList: true),
                (more, _) => More = more
            );
            _ = CommandBarFlyout(Editor, _open, primary, secondary, options, dress);
            Counter = Box().Width(100).Height(100).OnClick(() => Clicks++);
            return Column(Editor, Other, Row(Box().Width(600).Height(100), Counter));
        }
    }
}
