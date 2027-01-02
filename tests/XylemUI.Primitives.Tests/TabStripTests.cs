using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Primitives.Tests;

// The tab strip (row B3, design §13.1, "The container group") in a headless window: the arrows, Home, and End, a tab that cannot be
// chosen, the two orientations, the press and where Tab stops, the selection when the items change, what assistive technology
// reads, the look's signals, what lies around the tabs, the overflow and the scroll buttons, and the arguments. Each tab is a box
// of 40 × 20; a focusable box comes before the strip and another after it.
public sealed class TabStripTests
{
    private static readonly string[] Abcd = ["a", "b", "c", "d"];

    private static readonly string[] Ten = [.. Enumerable.Range(0, 10).Select(i => $"t{i}")];

    /// <summary>
    /// The arrows along the strip move the focus and the selection together to the tab before or after, round the ends; Home and
    /// End go to the first and the last tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A strip that runs across, tabs "a" to "d", "a" selected and focused.
    ///
    /// Steps:
    /// - Right four times, Left, End, Home; read after each.
    ///
    /// Expected:
    /// - b, c, d, a, d, d, a: each selected and focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_MoveTheFocusAndTheSelection_RoundTheEnds()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "a");
        _ = scene.App.Focus(scene.Tabs["a"]);
        var seen = new List<string>();

        foreach (Key key in (Key[])[Key.Right, Key.Right, Key.Right, Key.Right, Key.Left, Key.End, Key.Home])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.State());
        }

        Assert.Equal(["b focused b", "c focused c", "d focused d", "a focused a", "d focused d", "d focused d", "a focused a"], seen);
    }

    /// <summary>
    /// A tab that cannot be chosen is disabled, the arrows, Home, and End pass over it, and a press on it does nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "b" and "d" not enabled, "a" selected and focused.
    ///
    /// Steps:
    /// - Right, Right, Left, End, Home; read after each. Click "b"; read. Read whether "b" and "c" are disabled.
    ///
    /// Expected:
    /// - c, a, c, c, a; a after the click; "b" disabled and "c" not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arrows_PassOverTabsThatCannotBeChosen()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string> { IsEnabled = s => s is not ("b" or "d") }, "a");
        _ = scene.App.Focus(scene.Tabs["a"]);
        var seen = new List<string>();

        foreach (Key key in (Key[])[Key.Right, Key.Right, Key.Left, Key.End, Key.Home])
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.State());
        }

        scene.App.Pointer.Click(scene.Tabs["b"]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());

        Assert.Equal(["c focused c", "a focused a", "c focused c", "c focused c", "a focused a", "a focused a"], seen);
        Assert.Equal((true, false), (scene.App.AccessibilityOf(scene.Tabs["b"]).IsDisabled, scene.App.AccessibilityOf(scene.Tabs["c"]).IsDisabled));
    }

    /// <summary>
    /// A strip that runs down moves with the up and the down arrows and leaves the left and the right ones to its ancestors; a strip
    /// that runs across leaves the up and the down arrows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two scenes, one vertical and one horizontal, tabs "a" to "d", "a" selected and focused.
    ///
    /// Steps:
    /// - Vertical: Down, Down, Up, Up, Up; read after each; press Right and Left. Horizontal: press Down and Up; read.
    ///
    /// Expected:
    /// - b, c, b, a, d; Right and Left not handled. Horizontal: Down and Up not handled, "a" still selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Orientation_ChoosesTheArrows()
    {
        var seen = new List<string>();
        await using (Scene scene = await Scene.StartAsync(new TabStripOptions<string> { Orientation = SemanticsOrientation.Vertical }, "a"))
        {
            _ = scene.App.Focus(scene.Tabs["a"]);
            foreach (Key key in (Key[])[Key.Down, Key.Down, Key.Up, Key.Up, Key.Up])
            {
                _ = scene.App.Keyboard.Press(key);
                _ = scene.App.PumpAndSettle();
                seen.Add(scene.State());
            }

            Assert.Equal((false, false), (scene.App.Keyboard.Press(Key.Right), scene.App.Keyboard.Press(Key.Left)));
        }

        Assert.Equal(["b focused b", "c focused c", "b focused b", "a focused a", "d focused d"], seen);

        await using (Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "a"))
        {
            _ = scene.App.Focus(scene.Tabs["a"]);
            Assert.Equal((false, false), (scene.App.Keyboard.Press(Key.Down), scene.App.Keyboard.Press(Key.Up)));
            _ = scene.App.PumpAndSettle();
            Assert.Equal("a focused a", scene.State());
        }
    }

    /// <summary>
    /// A press on a tab selects it and focuses it; Tab stops once in the strip, at the selected tab; Enter and Space go on to the
    /// ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected, the box before focused.
    ///
    /// Steps:
    /// - Click "c"; read. Focus the box before; Tab; read; Tab; read; Shift+Tab; read. Press Enter and Space.
    ///
    /// Expected:
    /// - c selected and focused; Tab: c, then the box after; Shift+Tab: c. Enter and Space not handled, "c" still selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Press_Selects_AndTabStopsOnceAtTheSelectedTab()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "a");
        var seen = new List<string>();

        scene.App.Pointer.Click(scene.Tabs["c"]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        _ = scene.App.Focus(scene.Before);
        (Key Key, KeyModifiers Modifiers)[] presses = [(Key.Tab, KeyModifiers.None), (Key.Tab, KeyModifiers.None), (Key.Tab, KeyModifiers.Shift)];
        foreach ((Key key, KeyModifiers modifiers) in presses)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.State());
        }

        bool enter = scene.App.Keyboard.Press(Key.Enter);
        bool space = scene.App.Keyboard.Press(Key.Space);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["c focused c", "c focused c", "c focused after", "c focused c"], seen);
        Assert.Equal((false, false, "c"), (enter, space, scene.Selected.Peek()));
    }

    /// <summary>
    /// A strip that selects by hand moves the focus alone with the arrows, Home, and End, round the ends and past the tabs that
    /// cannot be chosen, and selects the focused tab with Enter and Space.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A strip that runs across and selects by hand, tabs "a" to "d", "c" not enabled, "a" selected and focused.
    ///
    /// Steps:
    /// - Right, Right, Enter, Left, Space, End, Home, Left; read after each, and whether each key was handled.
    ///
    /// Expected:
    /// - a focused b; a focused d (past "c"); d focused d; d focused b; b focused b; b focused d; b focused a; b focused d (round the
    ///   start). Every key handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Manual_KeysMoveTheFocusAlone_AndEnterAndSpaceSelect()
    {
        await using Scene scene = await Scene.StartAsync(
            new TabStripOptions<string> { Selection = TabSelection.Manual, IsEnabled = s => s != "c" },
            "a"
        );
        _ = scene.App.Focus(scene.Tabs["a"]);
        var seen = new List<string>();
        var handled = new List<bool>();

        foreach (Key key in (Key[])[Key.Right, Key.Right, Key.Enter, Key.Left, Key.Space, Key.End, Key.Home, Key.Left])
        {
            handled.Add(scene.App.Keyboard.Press(key));
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.State());
        }

        Assert.Equal(["a focused b", "a focused d", "d focused d", "d focused b", "b focused b", "b focused d", "b focused a", "b focused d"], seen);
        Assert.All(handled, Assert.True);
    }

    /// <summary>
    /// A strip that selects by hand takes Tab once, at the selected tab, whichever tab the arrows left the focus on; a press selects
    /// the tab and focuses it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A strip that selects by hand, tabs "a" to "d", "a" selected and focused.
    ///
    /// Steps:
    /// - Right twice; Tab; read; Shift+Tab; read. Click "d"; read.
    ///
    /// Expected:
    /// - a focused after; a focused a; d focused d.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Manual_TabStopsAtTheSelectedTab_AndAPressSelects()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string> { Selection = TabSelection.Manual }, "a");
        _ = scene.App.Focus(scene.Tabs["a"]);
        var seen = new List<string>();

        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());
        scene.App.Pointer.Click(scene.Tabs["d"]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.State());

        Assert.Equal(["a focused after", "a focused a", "d focused d"], seen);
    }

    /// <summary>
    /// When the selected tab's item leaves, the tab after it that can be chosen is selected, else the one before; a key no item has
    /// selects the first tab that can be chosen; with no item, the key stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "e", "c" not enabled, "b" selected.
    ///
    /// Steps:
    /// - Remove "b"; read. Select "e"; remove "e"; read. Select "zz"; read. Set the items to none; read. Set them to "x" and "y";
    ///   read.
    ///
    /// Expected:
    /// - d (past "c"); d (the one before "e"); a; a kept; x.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ItemsChange_SelectAnotherTab()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string> { IsEnabled = s => s != "c" }, "b", ["a", "b", "c", "d", "e"]);
        var seen = new List<string>();

        scene.Items.Set(["a", "c", "d", "e"]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Selected.Peek());
        scene.Selected.Set("e");
        _ = scene.App.PumpAndSettle();
        scene.Items.Set(["a", "c", "d"]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Selected.Peek());
        scene.Selected.Set("zz");
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Selected.Peek());
        scene.Items.Set([]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Selected.Peek());
        scene.Items.Set(["x", "y"]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Selected.Peek());

        Assert.Equal(["d", "d", "a", "a", "x"], seen);
        Assert.True(scene.IsSelectedTab("x"));
    }

    /// <summary>
    /// When the selected tab's item leaves, a hidden tab after it is passed, and a key no item has selects the first tab that is
    /// shown: a hidden tab is not chosen in place of a key.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "e", "b" selected; "c"'s tab hidden by its style.
    ///
    /// Steps:
    /// - Remove "b"; read. Show "c" again and hide "a"'s tab; select "zz"; read.
    ///
    /// Expected:
    /// - d (past "c"); c (past "a"). Without the check of whether a tab is hidden: c; a.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ItemsChange_PassHiddenTabs()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "b", ["a", "b", "c", "d", "e"]);
        var seen = new List<string>();

        scene.SetHidden(scene.Tabs["c"], true);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set(["a", "c", "d", "e"]);
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Selected.Peek());
        scene.SetHidden(scene.Tabs["c"], false);
        scene.SetHidden(scene.Tabs["a"], true);
        _ = scene.App.PumpAndSettle();
        scene.Selected.Set("zz");
        _ = scene.App.PumpAndSettle();
        seen.Add(scene.Selected.Peek());

        Assert.Equal(["d", "c"], seen);
    }

    /// <summary>
    /// A tab is hidden when an ancestor hides it, too: with the tabs' list hidden, no tab can be chosen, so when the selected tab's
    /// item leaves, the item after it is taken whether its own tab is hidden or not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "e", "b" selected; "c"'s tab hidden by its style, and the list that holds the tabs hidden by its style.
    ///
    /// Steps:
    /// - Remove "b"; read.
    ///
    /// Expected:
    /// - c: no tab can be chosen, so the nearest after is taken (the second pass of the neighbours). Reading the tab's own mark alone,
    ///   "d" would seem shown and be taken.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ItemsChange_AHiddenAncestorHidesEveryTab()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "b", ["a", "b", "c", "d", "e"]);

        scene.SetHidden(scene.Tabs["c"], true);
        scene.SetHidden(scene.List, true);
        _ = scene.App.PumpAndSettle();
        scene.Items.Set(["a", "c", "d", "e"]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("c", scene.Selected.Peek());
    }

    /// <summary>
    /// Assistive technology reads a set of tabs that requires a selection and runs the strip's way, and each tab with its place in
    /// the set and whether it is selected; the number of tabs is on the strip's node, where each tab's count is read (design §4.4.1,
    /// "The count on the container"); the places and the number follow the items.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A vertical strip, tabs "a" to "d", "b" selected.
    ///
    /// Steps:
    /// - Read the list and the tabs, each with the list's number. Remove "a"; read the tabs again.
    ///
    /// Expected:
    /// - The list: Tab, no state (no Required, design §13.1), Vertical. Tabs: TabItem with no number of their own; "b" Selected; places 1 to 4 of 4. After: "b" 1
    ///   of 3, "d" 3 of 3. No tab is a current item: only a stepper's selected step is (design §13.1, the table of roles).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ReadsTheSetAndEachTab()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string> { Orientation = SemanticsOrientation.Vertical }, "b");
        Element strip = scene.List;
        string Read(string k)
        {
            AccessibilityNodeInfo info = scene.App.AccessibilityOf(scene.Tabs[k]);
            int count = scene.App.AccessibilityOf(strip).SizeOfSet;
            return $"{k} {info.Role} {info.States} {info.PositionInSet}/{count} own {info.SizeOfSet}";
        }

        AccessibilityNodeInfo list = scene.App.AccessibilityOf(strip);
        string[] before = [.. Abcd.Select(Read)];
        SemanticsCurrent[] current = [.. Abcd.Select(k => scene.App.AccessibilityOf(scene.Tabs[k]).Current)];
        scene.Items.Set(["b", "c", "d"]);
        _ = scene.App.PumpAndSettle();
        string[] after = [Read("b"), Read("d")];

        Assert.Equal((SemanticsRole.Tab, SemanticsStates.None, SemanticsOrientation.Vertical), (list.Role, list.States, list.Orientation));
        Assert.Equal(
            [
                "a TabItem Selectable 1/4 own 0",
                "b TabItem Selected, Selectable 2/4 own 0",
                "c TabItem Selectable 3/4 own 0",
                "d TabItem Selectable 4/4 own 0",
            ],
            before
        );
        Assert.Equal(["b TabItem Selected, Selectable 1/3 own 0", "d TabItem Selectable 3/3 own 0"], after);
        Assert.All(current, static value => Assert.Equal(SemanticsCurrent.None, value));
    }

    /// <summary>
    /// The look of a tab is made once, and follows the selection through its signal, with the selected pseudo-state on the tab.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected, each look counted and kept.
    ///
    /// Steps:
    /// - Select "c"; read the looks' IsSelected, the pseudo-states, and the count.
    ///
    /// Expected:
    /// - Only "c" selected, by its look and its pseudo-state; four looks made.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Look_FollowsTheSelection_ThroughItsSignal()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "a");

        scene.Selected.Set("c");
        _ = scene.App.PumpAndSettle();

        Assert.Equal("c", string.Concat(Abcd.Where(k => scene.Looks[k].IsSelected.Get())));
        Assert.Equal("c", string.Concat(Abcd.Where(scene.IsSelectedTab)));
        Assert.Equal(4, scene.LooksMade);
    }

    /// <summary>
    /// What lies before and after the tabs takes Tab stops of its own, out of the order of the arrows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "b" selected, a focusable box leading and another trailing.
    ///
    /// Steps:
    /// - Focus the box before; Tab four times; read the focus after each. Focus the leading box; press Right.
    ///
    /// Expected:
    /// - Leading, b, trailing, after; Right not handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LeadingAndTrailing_AreOutsideTheArrows()
    {
        Element leading = default;
        Element trailing = default;
        await using Scene scene = await Scene.StartAsync(
            new TabStripOptions<string>
            {
                Leading = () => leading = Box().Width(30).Height(20).Focusable(),
                Trailing = () => trailing = Box().Width(30).Height(20).Focusable(),
            },
            "b"
        );
        string Focused() =>
            scene.App.Tree.MainWindow.Focus.Focused == leading.Node ? "leading"
            : scene.App.Tree.MainWindow.Focus.Focused == trailing.Node ? "trailing"
            : scene.Focused();
        var seen = new List<string>();

        _ = scene.App.Focus(scene.Before);
        for (int i = 0; i < 4; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
            seen.Add(Focused());
        }

        _ = scene.App.Focus(leading);
        bool right = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["leading", "b", "trailing", "after"], seen);
        Assert.False(right);
    }

    /// <summary>
    /// When the tabs overflow, the selected tab is scrolled into view; End from the first tab brings the last one in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ten tabs of 40 wide in a strip 100 wide, "t0" selected and focused.
    ///
    /// Steps:
    /// - End; read the bounds of "t9". Home; read the bounds of "t0".
    ///
    /// Expected:
    /// - "t9" selected, its end at the strip's end; "t0" selected, at the strip's start.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Overflow_ScrollsTheSelectedTabIntoView()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "t0", Ten, width: 100);
        _ = scene.App.Focus(scene.Tabs["t0"]);

        _ = scene.App.Keyboard.Press(Key.End);
        _ = scene.App.PumpAndSettle();
        Rect last = scene.App.AccessibilityOf(scene.Tabs["t9"]).Bounds;
        string atEnd = scene.Selected.Peek();
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.PumpAndSettle();
        Rect first = scene.App.AccessibilityOf(scene.Tabs["t0"]).Bounds;

        // The strip lies from 0 to 100 across the window.
        Assert.Equal(("t9", 100f), (atEnd, last.X + last.Width));
        Assert.Equal(("t0", 0f), (scene.Selected.Peek(), first.X));
    }

    /// <summary>
    /// The scroll buttons show only while the tabs overflow; each scrolls by 50 and is disabled at its end; they take no Tab stop,
    /// keep the focus where it is on a press, and are not in the accessibility tree.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Two scenes with scroll buttons: four tabs in a strip 400 wide; ten tabs of 40 in a strip 160 wide, "t0" selected and
    ///   focused.
    ///
    /// Steps:
    /// - First scene: read whether the buttons are hidden. Second: read the buttons' looks; click forward, each click followed by a
    ///   move of the pointer off it; read the first tab's X and the focus; click forward until it is disabled; read the looks. Focus
    ///   the box before; Tab; Tab; read the focus. Find the nodes of role Button.
    ///
    /// Expected:
    /// - Hidden in the first scene. Backward disabled and forward enabled; the tabs 50 to the left, the focus on "t0"; at the end,
    ///   backward enabled and forward disabled. Tab goes to "t0" then to the box after. No Button in the tree.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollButtons_ScrollTheTabs_WhileTheyOverflow()
    {
        var looks = new Dictionary<ScrollDirection, ScrollButtonLook>();
        var contents = new Dictionary<ScrollDirection, Element>();
        TabStripOptions<string> options = new()
        {
            ScrollButton = look =>
            {
                looks[look.Direction] = look;
                return contents[look.Direction] = Box().Width(20).Height(20);
            },
        };
        await using (Scene scene = await Scene.StartAsync(options, "a", width: 400))
        {
            Assert.Equal(
                (true, true),
                (scene.IsHidden(scene.Parent(contents[ScrollDirection.Backward])), scene.IsHidden(scene.Parent(contents[ScrollDirection.Forward])))
            );
        }

        await using (Scene scene = await Scene.StartAsync(options, "t0", Ten, width: 160))
        {
            _ = scene.App.Focus(scene.Tabs["t0"]);
            Element forward = scene.Parent(contents[ScrollDirection.Forward]);

            // A click, and the pointer moved off the button before any time passes, so that the tooltip's timer stops before it
            // shows: the tooltip's text needs HarfBuzz, which this project does not load on Linux and macOS.
            void Press(Element button)
            {
                scene.App.Pointer.Click(button);
                scene.App.Pointer.Move(1, 1);
                _ = scene.App.PumpAndSettle();
            }

            string Enabled() => $"{looks[ScrollDirection.Backward].IsEnabled.Get()} {looks[ScrollDirection.Forward].IsEnabled.Get()}";
            string atStart = Enabled();
            float x0 = scene.App.AccessibilityOf(scene.Tabs["t0"]).Bounds.X;

            Press(forward);
            float x1 = scene.App.AccessibilityOf(scene.Tabs["t0"]).Bounds.X;
            string focused = scene.Focused();
            for (int i = 0; i < 20 && looks[ScrollDirection.Forward].IsEnabled.Get(); i++)
            {
                Press(forward);
            }

            string atEnd = Enabled();
            _ = scene.App.Focus(scene.Before);
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
            string firstStop = scene.Focused();
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
            string secondStop = scene.Focused();

            Assert.False(scene.IsHidden(forward));
            Assert.Equal(("False True", 50f, "t0", "True False"), (atStart, x0 - x1, focused, atEnd));
            Assert.Equal(("t0", "after"), (firstStop, secondStop));
            Assert.Empty(scene.App.FindByRole(SemanticsRole.Button));
        }
    }

    /// <summary>
    /// A scroll button held repeats its step after 50 ms, and then every 100 ms (WinUI's TabView.xaml lines 158 and 164).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Ten tabs of 40 in a strip 160 wide with scroll buttons, "t0" selected.
    ///
    /// Steps:
    /// - Press the forward button and hold it; pump 30, 30, 60, and 80 ms (to 30, 60, 120, and 200 ms), reading the first tab's X
    ///   after each; move the pointer off the button, release it, and settle. A repeat may come a quarter of the interval early, as
    ///   the repeat button's frames allow (RepeatButton.Tick), so each reading stays 25 ms or more away from when a repeat is due.
    ///
    /// Expected:
    /// - The tabs at 0, 50, 50, and 100 to the left of where they started.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ScrollButton_Held_RepeatsAfter50ThenEvery100Milliseconds()
    {
        Element content = default;
        TabStripOptions<string> options = new()
        {
            ScrollButton = look => look.Direction == ScrollDirection.Forward ? content = Box().Width(20).Height(20) : Box().Width(20).Height(20),
        };
        await using Scene scene = await Scene.StartAsync(options, "t0", Ten, width: 160);
        float X() => scene.App.AccessibilityOf(scene.Tabs["t0"]).Bounds.X;
        float start = X();
        var moved = new List<float>();

        scene.App.Pointer.Move(scene.App.CenterOf(scene.Parent(content)).X, scene.App.CenterOf(scene.Parent(content)).Y);
        scene.App.Pointer.Down();
        foreach (int ms in (int[])[30, 30, 60, 80])
        {
            scene.App.Pump(TimeSpan.FromMilliseconds(ms));
            moved.Add(start - X());
        }

        scene.App.Pointer.Move(1, 1);
        scene.App.Pointer.Up();
        _ = scene.App.PumpAndSettle();

        Assert.Equal([0f, 50f, 50f, 100f], moved);
    }

    /// <summary>
    /// The arguments and the options are checked: null arguments when made, an orientation that is neither way, and a way of
    /// selecting that is neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Set the orientation to None, and the selection to 2; make a strip with each argument null in turn.
    ///
    /// Expected:
    /// - ArgumentOutOfRangeException naming Orientation, then Selection; ArgumentNullException naming items, key, selected, and
    ///   tab.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        Assert.Equal(
            "Orientation",
            Assert.Throws<ArgumentOutOfRangeException>(() => new TabStripOptions<string> { Orientation = SemanticsOrientation.None }).ParamName
        );
        Assert.Equal(
            "Selection",
            Assert.Throws<ArgumentOutOfRangeException>(() => new TabStripOptions<string> { Selection = (TabSelection)2 }).ParamName
        );
        var items = Signal.Create<IReadOnlyList<string>>(Abcd);
        var selected = Signal.Create("a");
        var names = new List<string?>();
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            Exception?[] errors =
            [
                Record.Exception(() => TabStrip<string, string>(null!, s => s, selected, _ => Box())),
                Record.Exception(() => TabStrip<string, string>(items, null!, selected, _ => Box())),
                Record.Exception(() => TabStrip(items, s => s, null!, _ => Box())),
                Record.Exception(() => TabStrip(items, s => s, selected, null!)),
            ];
            names.AddRange(errors.Select(e => Assert.IsType<ArgumentNullException>(e).ParamName));
            return Box();
        });

        Assert.Equal(["items", "key", "selected", "tab"], names);
    }

    /// <summary>
    /// The arrows among the tabs allocate nothing in the steady state (design §13.1, "What the implementation PRs measure").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Tabs "a" to "d", "a" selected and focused; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: Right, Right, Left, Home by the iteration's
    ///   number, and settle.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Arrows_AllocateNothing()
    {
        await using Scene scene = await Scene.StartAsync(new TabStripOptions<string>(), "a");
        _ = scene.App.Focus(scene.Tabs["a"]);

        void Step(int i)
        {
            _ = scene.App.Keyboard.Press(
                (i & 3) switch
                {
                    0 or 1 => Key.Right,
                    2 => Key.Left,
                    _ => Key.Home,
                }
            );
            _ = scene.App.PumpAndSettle();
        }

        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        _ = PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    private sealed class Scene : IAsyncDisposable
    {
        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<string>> Items { get; private set; } = null!;

        public Signal<string> Selected { get; private set; } = null!;

        public Dictionary<string, Element> Tabs { get; } = [];

        public Dictionary<string, TabLook<string>> Looks { get; } = [];

        public int LooksMade { get; private set; }

        public Element Before { get; private set; }

        public Element After { get; private set; }

        // The node that holds the tabs: the parent of a tab.
        public Element List => Parent(Tabs.Values.First());

        // The scene: the strip in a box of the width, between two focusable boxes.
        public static async Task<Scene> StartAsync(TabStripOptions<string> options, string selected, string[]? items = null, float width = 400)
        {
            var scene = new Scene { Items = Signal.Create<IReadOnlyList<string>>(items ?? Abcd), Selected = Signal.Create(selected) };
            scene.App = await HeadlessApp.StartAsync(() =>
            {
                scene.Before = Box().Width(50).Height(20).Focusable();
                Element strip = TabStrip(
                    scene.Items,
                    s => s,
                    scene.Selected,
                    look =>
                    {
                        string k = look.Item.Get();
                        scene.LooksMade++;
                        scene.Looks[k] = look;
                        return scene.Tabs[k] = Box().Width(40).Height(20);
                    },
                    options
                );
                scene.After = Box().Width(50).Height(20).Focusable();
                return Column(scene.Before, Box(strip).Width(width), scene.After);
            });
            _ = scene.App.PumpAndSettle();
            return scene;
        }

        public Element Parent(Element element) => new(App.Tree, App.Tree.Nodes.GetRef(element.Node).Parent);

        public bool IsHidden(Element element) => App.Tree.Nodes.GetRef(element.Node).Layout.Style.Hidden;

        public void SetHidden(Element element, bool hidden) =>
            App.Tree.SetStyle(element.Node, App.Tree.Nodes.GetRef(element.Node).Layout.Style with { Hidden = hidden });

        public bool IsSelectedTab(string k) => (App.Tree.Nodes.GetRef(Tabs[k].Node).Pseudo & PseudoState.Selected) != 0;

        // The key of the focused tab; "before" or "after" for the boxes; "other" for another node.
        public string Focused()
        {
            NodeHandle focused = App.Tree.MainWindow.Focus.Focused;
            return focused == Before.Node ? "before"
                : focused == After.Node ? "after"
                : Tabs.FirstOrDefault(p => p.Value.Node == focused).Key ?? "other";
        }

        // The selected key and the focused node.
        public string State() => $"{Selected.Peek()} focused {Focused()}";

        public ValueTask DisposeAsync() => App.DisposeAsync();
    }
}
