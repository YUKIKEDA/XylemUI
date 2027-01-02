using System.Globalization;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The calendar (row B12, design §13.1, "The date and time group", "Calendar") in a headless window of the "en" locale, whose clock
// starts on Saturday 2000-01-01 (TestTime.Start): the month's grid and its names, the four modes, the keys, Tab, the views, today
// at midnight, the month the app holds, the least and the greatest date, and the allocations of the arrows. A focusable box comes
// before the calendar and one after it.
public sealed class CalendarTests
{
    private static readonly DateOnly Today = new(2000, 1, 1);

    /// <summary>
    /// The month view shows six weeks from the locale's first weekday, the days of the months around as disabled cells that take no
    /// focus; assistive technology reads a grid named by the month, its heads and cells right under it with no
    /// row between, the weekdays' wide names as heads, and each day's number before its whole date, with today's name after it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day, none chosen, in January 2000 ("en": the weeks start on Sunday).
    ///
    /// Steps:
    /// - Read the grid's role, name, and number of children; the heads' roles and names; the cells of 1999-12-26,
    ///   2000-01-01, and 2000-02-05.
    ///
    /// Expected:
    /// - A grid "January 2000" of 49 children (the 7 heads and the 42 cells, design §13.1, "Calendar", a11y); 7 column
    ///   heads, "Sunday" first; 42 cells from 1999-12-26 to 2000-02-05; the
    ///   first and the last disabled and not focusable; 2000-01-01 named "1, Saturday, January 1, 2000, Today", enabled and
    ///   focusable.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MonthView_SixWeeks_NamedAsAGrid()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));

        AccessibilityNodeInfo grid = scene.App.AccessibilityOf(scene.Grid());
        IReadOnlyList<Element> heads = scene.App.FindByRole(SemanticsRole.ColumnHeader);
        IReadOnlyList<Element> cells = scene.App.FindByRole(SemanticsRole.GridCell);
        AccessibilityNodeInfo first = scene.App.AccessibilityOf(scene.Day(new DateOnly(1999, 12, 26)));
        AccessibilityNodeInfo today = scene.App.AccessibilityOf(scene.Day(Today));
        AccessibilityNodeInfo last = scene.App.AccessibilityOf(scene.Day(new DateOnly(2000, 2, 5)));

        Assert.Equal((SemanticsRole.Grid, "January 2000", 49), (grid.Role, grid.Name, grid.ChildCount));
        Assert.Equal(7, heads.Count);
        Assert.Equal("Sunday", scene.App.AccessibilityOf(heads[0]).Name);
        Assert.Equal(42, cells.Count);
        Assert.Equal((true, false), (first.IsDisabled, first.IsFocusable));
        Assert.Equal((true, false), (last.IsDisabled, last.IsFocusable));
        Assert.Equal(("1, Saturday, January 1, 2000, Today", false, true), (today.Name, today.IsDisabled, today.IsFocusable));
    }

    /// <summary>
    /// The month, the year, and the decade view put no row between a grid and its cells (design §13.1, "Calendar", a11y; Issue
    /// #1459): the heads and the cells stand right under the grid in their order, keep their names, and take the focus as before.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar in January 2000 with ShowWeekNumbers and Monday as the first weekday, so that the month's grid has a row head
    ///   before each week.
    ///
    /// Steps:
    /// - Month view: read the role and the name of each child of the grid in the accessibility tree and look for a node of the role
    ///   Row; focus 2000-01-15 and press Down; read the focused cell's parent in the accessibility tree.
    /// - Press Control and Up for the year view, then again for the decade view; in each, read the period grid's children and look
    ///   for a Row; press Down and read the focused cell's parent.
    ///
    /// Expected:
    /// - Month view: no Row; 56 children, the column heads "Week" and "Monday" to "Sunday", then for each of the 6 weeks its row
    ///   head, named by the locale's week, and its 7 day cells from 1999-12-27 on, each named by its day's number and its whole date,
    ///   today's with "Today" after it; after Down, 2000-01-22 has the focus and its parent is the grid.
    /// - Year view: no Row; 12 cells "January 2000" to "December 2000"; after Down from January, "May 2000" has the focus, a child
    ///   of the grid.
    /// - Decade view: no Row; 12 cells "1999" to "2010"; after Down from 2000, "2004" has the focus, a child of the grid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Grids_PutNoRowBetweenTheGridAndItsCells()
    {
        var options = new CalendarOptions { ShowWeekNumbers = true, FirstDayOfWeek = DayOfWeek.Monday };
        await using Scene scene = await Scene.StartAsync(() => Calendar(options: options));

        Element grid = scene.Grid();
        (SemanticsRole, string?)[] month = Children(grid);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Row));
        var expected = new List<(SemanticsRole, string?)> { (SemanticsRole.ColumnHeader, "Week") };
        expected.AddRange(Enumerable.Range(0, 7).Select(d => (SemanticsRole.ColumnHeader, (string?)((DayOfWeek)((d + 1) % 7)).ToString())));
        for (int week = 0; week < 6; week++)
        {
            DateOnly monday = new DateOnly(1999, 12, 27).AddDays(week * 7);
            DateOnly sunday = monday.AddDays(6);
            string number = CldrLocales.En.WeekOfYear(sunday, out _).ToString(CultureInfo.InvariantCulture);
            expected.Add((SemanticsRole.RowHeader, number));
            for (int day = 0; day < 7; day++)
            {
                DateOnly date = monday.AddDays(day);
                expected.Add((SemanticsRole.GridCell, DayName(date)));
            }
        }

        Assert.Equal(expected, month);
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 15)));
        _ = scene.App.Keyboard.Press(Key.Down);
        Assert.Equal((new DateOnly(2000, 1, 22), grid.Node), (scene.FocusedDate(), FocusedParent()));

        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        Element periods = scene.PeriodGrid();
        (SemanticsRole, string?)[] year = Children(periods);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Row));
        string[] months = [.. Enumerable.Range(1, 12).Select(m => new DateOnly(2000, m, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture))];
        Assert.Equal([.. months.Select(m => (SemanticsRole.GridCell, (string?)m))], year);
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.GridCell, "January 2000")[0]);
        _ = scene.App.Keyboard.Press(Key.Down);
        Assert.Equal(("May 2000", periods.Node), (scene.FocusedName(), FocusedParent()));

        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (SemanticsRole, string?)[] decade = Children(periods);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Row));
        Assert.Equal(
            [.. Enumerable.Range(1999, 12).Select(y => (SemanticsRole.GridCell, (string?)y.ToString(CultureInfo.InvariantCulture)))],
            decade
        );
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.GridCell, "2000")[0]);
        _ = scene.App.Keyboard.Press(Key.Down);
        Assert.Equal(("2004", periods.Node), (scene.FocusedName(), FocusedParent()));

        // The role and the name of each child of a node in the accessibility tree, in order.
        (SemanticsRole, string?)[] Children(Element parent) =>
            [
                .. scene
                    .App.AccessibilityTree()
                    .Find(parent.Node)!
                    .Children.Select(c => (c.Role, scene.App.AccessibilityOf(new Element(scene.App.Tree, c.Node)).Name)),
            ];

        // The node of the focused cell's parent in the accessibility tree.
        NodeHandle FocusedParent() => scene.App.AccessibilityTree().Find(scene.App.Tree.MainWindow.Focus.Focused)!.Parent!.Node;

        static string DayName(DateOnly date) =>
            date.Day.ToString(CultureInfo.InvariantCulture)
            + ", "
            + date.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture)
            + (date == Today ? ", Today" : string.Empty);
    }

    /// <summary>
    /// A press, Enter, and Space choose a day of a calendar of one day, which is then selected; the days around the month take no
    /// press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day, none chosen, in January 2000.
    ///
    /// Steps:
    /// - Click 2000-01-05, read the value, the focus, and the cell's states; press Right and Enter, read the value; press Right and
    ///   Space, read it; click 2000-02-01, which is outside the month, and read it.
    ///
    /// Expected:
    /// - 2000-01-05, focused, selected; 2000-01-06; 2000-01-07; still 2000-01-07.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_PressEnterAndSpace_ChooseTheDay()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));

        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 5)));
        _ = scene.App.PumpAndSettle();
        DateOnly? clicked = value.Peek();
        bool focused = scene.App.Tree.MainWindow.Focus.Focused == scene.Day(new DateOnly(2000, 1, 5)).Node;
        SemanticsStates states = scene.App.AccessibilityOf(scene.Day(new DateOnly(2000, 1, 5))).States;
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        DateOnly? entered = value.Peek();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Space);
        DateOnly? spaced = value.Peek();
        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 2, 1)));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DateOnly(2000, 1, 5), clicked);
        Assert.True(focused);
        Assert.Equal(SemanticsStates.Selected, states & SemanticsStates.Selected);
        Assert.Equal(new DateOnly(2000, 1, 6), entered);
        Assert.Equal(new DateOnly(2000, 1, 7), spaced);
        Assert.Equal(new DateOnly(2000, 1, 7), value.Peek());
    }

    /// <summary>
    /// The keys of the month view move the focus and choose nothing: the arrows by a day and a week, past the month's end into the
    /// month after, Home and End to the week's ends, Page Up and Page Down by a month to the same day or the month's last, and with
    /// Shift by a year.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with 2000-01-31 chosen and focused (the weeks start on Sunday).
    ///
    /// Steps:
    /// - Press Page Down, Page Up, Shift and Page Down, Shift and Page Up, Right three times, Left, Down, Up, Home, End; read the
    ///   focused day and the grid's name after each.
    ///
    /// Expected:
    /// - 02-29 (February shown, 2000 a leap year), 01-29 (January), 2001-01-29, 2000-01-29, 01-30, 01-31, 02-01 (February),
    ///   01-31 (January), 02-07, 01-31, 01-30 (Sunday), 02-05 (Saturday); the value stays 2000-01-31.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MonthKeys_MoveTheFocus_AndShowTheMonthReached()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 31));
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 31)));
        List<string> seen = [];

        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.PageDown, KeyModifiers.None),
                (Key.PageUp, KeyModifiers.None),
                (Key.PageDown, KeyModifiers.Shift),
                (Key.PageUp, KeyModifiers.Shift),
                (Key.Right, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Right, KeyModifiers.None),
                (Key.Left, KeyModifiers.None),
                (Key.Down, KeyModifiers.None),
                (Key.Up, KeyModifiers.None),
                (Key.Home, KeyModifiers.None),
                (Key.End, KeyModifiers.None),
            }
        )
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedDate().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " " + scene.App.AccessibilityOf(scene.Grid()).Name);
        }

        Assert.Equal(
            [
                "2000-02-29 February 2000",
                "2000-01-29 January 2000",
                "2001-01-29 January 2001",
                "2000-01-29 January 2000",
                "2000-01-30 January 2000",
                "2000-01-31 January 2000",
                "2000-02-01 February 2000",
                "2000-01-31 January 2000",
                "2000-02-07 February 2000",
                "2000-01-31 January 2000",
                "2000-01-30 January 2000",
                "2000-02-05 February 2000",
            ],
            seen
        );
        Assert.Equal(new DateOnly(2000, 1, 31), value.Peek());
    }

    /// <summary>
    /// A change of the period shown is read out once, by the title's new text: the cells and the heads it renames are not live
    /// regions, so the screen reader then reads only the day the focus moves to (Issue #1449; WinUI's CalendarView raises no event
    /// for its items' names).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with week numbers, 2000-01-15 focused (January 2000).
    ///
    /// Steps:
    /// - Press Page Down; list the nodes whose name the frame changed and whose live setting, inherited from the nodes above, is not
    ///   off: each is a live region change AccessKit raises (accesskit_windows 0.35.1, adapter.rs lines 313 to 324). Read the focused
    ///   name. Press Control and Up (the year view) and Page Down, and list them again after Page Down.
    ///
    /// Expected:
    /// - Only "February 2000", the title; the focus on "15, Tuesday, February 15, 2000"; then only "2001", the title.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageChange_ReadsOutTheTitleAlone()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, new CalendarOptions { ShowWeekNumbers = true }));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 15)));
        _ = scene.App.PumpAndSettle();

        List<string?> month = Announced(scene, () => _ = scene.App.Keyboard.Press(Key.PageDown));
        string? focused = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        List<string?> year = Announced(scene, () => _ = scene.App.Keyboard.Press(Key.PageDown));

        Assert.Equal(["February 2000"], month);
        Assert.Equal("15, Tuesday, February 15, 2000", focused);
        Assert.Equal(["2001"], year);
    }

    /// <summary>
    /// A change of the period shown gives each cell that shows another day or period a new node, and the focus the new node of the
    /// day it moves to: the node the focus leaves goes away and is not renamed, so that the screen reader does not read the old
    /// focused cell under its new date before the focus moves (PR #1456, the owner's option A; design §4.4.1 and §13.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day, 2000-01-15 focused (January 2000), the accessibility tree made and its changes recorded.
    ///
    /// Steps:
    /// - Read the focused node's id; press Page Down; read the changes the frame handed the Platform and the focused node. Press
    ///   Control and Up (the year view), read the focused node's id, press Page Down, and read them again.
    ///
    /// Expected:
    /// - For each Page Down: the id the focus left is removed and not updated; the focus is on a node of another id, named
    ///   "15, Tuesday, February 15, 2000" and then "February 2001".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PageChange_GivesTheCellsOfOtherDaysNewNodes()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 15)));
        _ = scene.App.AccessibilityTree();
        var bridge = new Recorder();
        scene.App.Tree.MainWindow.Accessibility.Bridge = bridge;

        (bool Removed, bool Updated, bool NewId, string? Name) PageDown()
        {
            AccessibilityNodeId left = scene.App.Tree.MainWindow.Accessibility.FocusNode()!.Id;
            bridge.Changes.Clear();
            _ = scene.App.Keyboard.Press(Key.PageDown);
            _ = scene.App.PumpAndSettle();
            AccessibilityNode focus = scene.App.Tree.MainWindow.Accessibility.FocusNode()!;
            return (
                bridge.Changes.Contains(new AccessibilityChange(left, AccessibilityChangeKind.Removed)),
                bridge.Changes.Contains(new AccessibilityChange(left, AccessibilityChangeKind.Updated)),
                focus.Id != left,
                focus.Name
            );
        }

        (bool, bool, bool, string?) month = PageDown();
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        (bool, bool, bool, string?) year = PageDown();

        Assert.Equal((true, false, true, "15, Tuesday, February 15, 2000"), month);
        Assert.Equal((true, false, true, "February 2001"), year);
    }

    /// <summary>
    /// A change of the window's language, which renames every cell and head of the grid, is read out once too, by the title's new
    /// text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with week numbers in a window of "en" and "ja", resolved to "en" (January 2000).
    ///
    /// Steps:
    /// - Give the OS's languages as "ja-JP"; list the live nodes the frames renamed, as in the test above; read the first weekday
    ///   head's name.
    ///
    /// Expected:
    /// - Only "2000年1月", the title; the head renamed to "日曜日" all the same.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LanguageChange_ReadsOutTheTitleAlone()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, new CalendarOptions { ShowWeekNumbers = true }), also: CldrLocales.Ja);

        List<string?> announced = Announced(scene, () => scene.App.SetSystemLocales(["ja-JP"]));

        Assert.Equal(["2000年1月"], announced);
        Assert.Equal("日曜日", scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.ColumnHeader)[1]).Name);
    }

    /// <summary>
    /// A calendar's live regions are the texts that show the period, with no node below them, in every view and with months side by
    /// side: Narrator reads every node under a live one, so that a live grid was read with its 42 days (Issue #1933). A change of the
    /// view and of the period reads each text that shows a new period once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with week numbers, the 15th of the last month shown focused: January 2000 alone, and January and
    ///   February 2000 side by side.
    ///
    /// Steps:
    /// - Read the live nodes, those with a setting of their own or one from the nodes above, with their role and number of children;
    ///   press Page Down (the next month), Control and Up (the year view), Page Down (the next year), Control and Up (the decade
    ///   view), Page Down, and Control and Down twice (the month view again), and read after each the live nodes and what the frames
    ///   read out.
    ///
    /// Expected:
    /// - Each live node is a text of no children. One month: February 2000, 2000, 2001, 2000 – 2009, 2010 – 2019, 2011, and
    ///   February 2011 read out, one each time. Two months: February 2000 and March 2000 at first, March 2011 and April
    ///   2011 at last, one after the other, and the rest as with one month.
    /// </remarks>
    /// <param name="months">The number of months side by side.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task LiveNodes_AreTheTextsOfThePeriod_WithNothingBelow(int months)
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        var options = new CalendarOptions { ShowWeekNumbers = true, MonthCount = months };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, months, 15)));
        _ = scene.App.PumpAndSettle();
        List<(SemanticsRole, int)> live = [.. LiveNodes(scene).Select(static n => (n.Role, n.Children.Count))];
        var read = new List<string>();
        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.PageDown, KeyModifiers.None),
                (Key.Up, KeyModifiers.Control),
                (Key.PageDown, KeyModifiers.None),
                (Key.Up, KeyModifiers.Control),
                (Key.PageDown, KeyModifiers.None),
                (Key.Down, KeyModifiers.Control),
                (Key.Down, KeyModifiers.Control),
            }
        )
        {
            read.Add(string.Join(" + ", Announced(scene, () => _ = scene.App.Keyboard.Press(key, modifiers))));
            live.AddRange(LiveNodes(scene).Select(static n => (n.Role, n.Children.Count)));
        }

        Assert.All(live, static n => Assert.Equal((SemanticsRole.Text, 0), n));
        Assert.Equal(
            [
                months == 1 ? "February 2000" : "February 2000 + March 2000",
                "2000",
                "2001",
                "2000 – 2009",
                "2010 – 2019",
                "2011",
                months == 1 ? "February 2011" : "March 2011 + April 2011",
            ],
            read.Select(static r => r.Replace('\u2009', ' '))
        );
    }

    // The nodes of the accessibility tree that are live: by their own setting, or by the one AccessKit takes from the nodes above
    // (accesskit_consumer's Node.live).
    private static List<AccessibilityNode> LiveNodes(Scene scene)
    {
        var live = new List<AccessibilityNode>();
        Add(scene.App.AccessibilityTree().Root!, SemanticsLive.Off);
        return live;

        void Add(AccessibilityNode node, SemanticsLive above)
        {
            SemanticsLive setting = node.Live == SemanticsLive.Inherit ? above : node.Live;
            if (setting != SemanticsLive.Off)
            {
                live.Add(node);
            }

            foreach (AccessibilityNode child in node.Children)
            {
                Add(child, setting);
            }
        }
    }

    // Runs a change and returns the names of the live nodes that the frames after it added, or whose name or setting they changed:
    // each is a live region change AccessKit raises (accesskit_windows 0.35.1, adapter.rs lines 256 to 263 and 313 to 324).
    private static List<string?> Announced(Scene scene, Action change)
    {
        Dictionary<AccessibilityNodeId, string?> before = LiveNodes(scene).ToDictionary(static n => n.Id, static n => n.Name);
        change();
        _ = scene.App.PumpAndSettle();
        return
        [
            .. LiveNodes(scene).Where(n => n.HasName && !(before.TryGetValue(n.Id, out string? old) && old == n.Name)).Select(static n => n.Name),
        ];
    }

    /// <summary>
    /// The focus does not go past the least and the greatest date: a key whose day is outside stops at the end, and the button of
    /// the month before is disabled in the least date's month, the one after in the greatest's. The days outside are disabled.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day from 2000-01-10 to 2000-02-20, 2000-01-11 focused.
    ///
    /// Steps:
    /// - Press Up, read the focus; read whether the two buttons are disabled; press Page Down twice, read the focus and the buttons;
    ///   read whether 2000-01-09's cell, in January, is disabled.
    ///
    /// Expected:
    /// - 01-10; the button before disabled, the one after enabled; 02-20 and the reverse; 01-09 disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MinAndMax_StopTheKeys_AndDisableTheButtons()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        var options = new CalendarOptions { Min = new DateOnly(2000, 1, 10), Max = new DateOnly(2000, 2, 20) };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 11)));

        _ = scene.App.Keyboard.Press(Key.Up);
        DateOnly up = scene.FocusedDate();
        (bool, bool) january = (scene.App.AccessibilityOf(scene.Previous()).IsDisabled, scene.App.AccessibilityOf(scene.Next()).IsDisabled);
        bool ninth = scene.App.AccessibilityOf(scene.Day(new DateOnly(2000, 1, 9))).IsDisabled;
        _ = scene.App.Keyboard.Press(Key.PageDown);
        _ = scene.App.Keyboard.Press(Key.PageDown);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DateOnly(2000, 1, 10), up);
        Assert.Equal((true, false), january);
        Assert.True(ninth);
        Assert.Equal(new DateOnly(2000, 2, 20), scene.FocusedDate());
        Assert.Equal((false, true), (scene.App.AccessibilityOf(scene.Previous()).IsDisabled, scene.App.AccessibilityOf(scene.Next()).IsDisabled));
    }

    /// <summary>
    /// A day that DayDisabled disables is a disabled cell that still takes the focus, from the arrows and Tab; a press, Enter, and
    /// Space choose nothing, and Enter goes on to the ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day whose Sundays are disabled, 2000-01-08 (Saturday) focused.
    ///
    /// Steps:
    /// - Press Right to Sunday 2000-01-09, read the focus and its disabled state; press Enter, read whether it was handled and the
    ///   value; press Space; click the day.
    ///
    /// Expected:
    /// - The Sunday focused and disabled; Enter not handled; the value null after each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisabledDay_TakesTheFocus_ButIsNotChosen()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        var options = new CalendarOptions { DayDisabled = d => d.DayOfWeek == DayOfWeek.Sunday };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 8)));

        _ = scene.App.Keyboard.Press(Key.Right);
        DateOnly focused = scene.FocusedDate();
        bool disabled = scene.App.AccessibilityOf(scene.Day(focused)).IsDisabled;
        bool handled = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.Keyboard.Press(Key.Space);
        scene.App.Pointer.Click(scene.Day(focused));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((new DateOnly(2000, 1, 9), true), (focused, disabled));
        Assert.False(handled);
        Assert.Null(value.Peek());
    }

    /// <summary>
    /// A calendar of a range: the first press writes the range of that day and the second ends it, the ends put in order; the days
    /// of the range are selected, the grid holds many cells selected, and the state marks the start, the middle, and the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range, none chosen, whose Day records each day's state.
    ///
    /// Steps:
    /// - Click 2000-01-12, read the value; click 2000-01-10, read it, the grid's states, and the states 01-10, 01-11, 01-12 were last
    ///   shown with.
    ///
    /// Expected:
    /// - 01-12 to 01-12; 01-10 to 01-12; Multiselectable; start, middle, end, each selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_TwoPresses_MakeTheRangeInOrder()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        Dictionary<DateOnly, CalendarDayState> states = [];
        var options = new CalendarOptions
        {
            Day = (d, s) =>
            {
                states[d] = s;
                return Elements.Text(d.Day.ToString(CultureInfo.InvariantCulture));
            },
        };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));

        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 12)));
        _ = scene.App.PumpAndSettle();
        DateRange? first = value.Peek();
        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 10)));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DateRange(new DateOnly(2000, 1, 12), new DateOnly(2000, 1, 12)), first);
        Assert.Equal(new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)), value.Peek());
        Assert.Equal(SemanticsStates.Multiselectable, scene.App.AccessibilityOf(scene.Grid()).States & SemanticsStates.Multiselectable);
        CalendarDayState start = states[new DateOnly(2000, 1, 10)];
        CalendarDayState middle = states[new DateOnly(2000, 1, 11)];
        CalendarDayState end = states[new DateOnly(2000, 1, 12)];
        Assert.Equal((true, true, false, false), (start.IsSelected, start.IsRangeStart, start.IsRangeMiddle, start.IsRangeEnd));
        Assert.Equal((true, false, true, false), (middle.IsSelected, middle.IsRangeStart, middle.IsRangeMiddle, middle.IsRangeEnd));
        Assert.Equal((true, false, false, true), (end.IsSelected, end.IsRangeStart, end.IsRangeMiddle, end.IsRangeEnd));
    }

    /// <summary>
    /// Shift with an arrow, End, Enter, and a press makes the range from its first day to the day reached; a range over a disabled
    /// day is refused, and the day reached starts a new range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range whose 2000-01-20 is disabled; 2000-01-10 clicked, so the range is 01-10 alone.
    ///
    /// Steps:
    /// - Shift and Right, read the value; Shift and End (Saturday 01-15), read it; Right, Right, Shift and Enter (01-17), read it;
    ///   click 01-12 with Shift, read it; click 01-22 with Shift, over 01-20, read it.
    ///
    /// Expected:
    /// - 01-10 to 01-11; 01-10 to 01-15; 01-10 to 01-17; 01-10 to 01-12; 01-22 alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_ShiftExtends_AndADisabledDayRestarts()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        var options = new CalendarOptions { DayDisabled = d => d == new DateOnly(2000, 1, 20) };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));
        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 10)));
        _ = scene.App.PumpAndSettle();
        List<string> seen = [];

        void Read() => seen.Add(value.Peek() is { } r ? $"{r.Start.Day}-{r.End.Day}" : "none");

        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        Read();
        _ = scene.App.Keyboard.Press(Key.End, KeyModifiers.Shift);
        Read();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter, KeyModifiers.Shift);
        Read();
        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 12)), KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        Read();
        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 22)), KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        Read();

        Assert.Equal(["10-11", "10-15", "10-17", "10-12", "22-22"], seen);
    }

    /// <summary>
    /// A range the app writes, or its null, leaves the calendar's anchor behind: Shift reaches from the app's range, and Shift with
    /// Page Up moves a year without changing the range.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range, none chosen.
    ///
    /// Steps:
    /// - Click 01-05 and 01-10; the app writes 01-20 to 01-22, Shift+click 01-25; the app writes null, Shift+click 01-15; press
    ///   Shift+Page Up; read the range after each.
    ///
    /// Expected:
    /// - 05-10, 20-25, 15-15, and 15-15 with 1999-01-15 focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_AppsWrite_DropsTheAnchor()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        List<string> seen = [];

        void Read() => seen.Add(value.Peek() is { } r ? $"{r.Start.Day}-{r.End.Day}" : "none");

        void Click(int day, KeyModifiers modifiers = KeyModifiers.None)
        {
            scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, day)), modifiers);
            _ = scene.App.PumpAndSettle();
        }

        Click(5);
        Click(10);
        Read();
        value.Set(new DateRange(new DateOnly(2000, 1, 20), new DateOnly(2000, 1, 22)));
        _ = scene.App.PumpAndSettle();
        Click(25, KeyModifiers.Shift);
        Read();
        value.Set(null);
        _ = scene.App.PumpAndSettle();
        Click(15, KeyModifiers.Shift);
        Read();
        _ = scene.App.Keyboard.Press(Key.PageUp, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        Read();

        Assert.Equal(["5-10", "20-25", "15-15", "15-15"], seen);
        Assert.Equal(new DateOnly(1999, 1, 15), scene.FocusedDate());
    }

    /// <summary>
    /// A calendar of days apart adds a day a press chooses and takes away a day chosen, writing a new set each time.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of many days with 2000-01-03 chosen.
    ///
    /// Steps:
    /// - Click 01-05, read the days; focus 01-03 and press Space, read the days and whether the set is another object.
    ///
    /// Expected:
    /// - 01-03 and 01-05; 01-05 alone, in a new set.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Multiple_PressAddsOrTakesAway()
    {
        IReadOnlySet<DateOnly> start = new HashSet<DateOnly> { new(2000, 1, 3) };
        Signal<IReadOnlySet<DateOnly>> value = Signal.Create(start);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));

        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 5)));
        _ = scene.App.PumpAndSettle();
        int[] added = [.. value.Peek().Select(d => d.Day).Order()];
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 3)));
        _ = scene.App.Keyboard.Press(Key.Space);

        Assert.Equal([3, 5], added);
        Assert.Equal([5], [.. value.Peek().Select(d => d.Day)]);
        Assert.NotSame(start, value.Peek());
    }

    /// <summary>
    /// A calendar that chooses nothing moves the focus and leaves Enter and Space to its ancestors.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar with no value, 2000-01-05 focused.
    ///
    /// Steps:
    /// - Press Right, read the focus; press Enter and Space, read whether each was handled.
    ///
    /// Expected:
    /// - 01-06; neither handled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task None_MovesTheFocus_AndLeavesEnter()
    {
        await using Scene scene = await Scene.StartAsync(() => Calendar());
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 5)));

        _ = scene.App.Keyboard.Press(Key.Right);
        DateOnly focused = scene.FocusedDate();
        bool enter = scene.App.Keyboard.Press(Key.Enter);
        bool space = scene.App.Keyboard.Press(Key.Space);

        Assert.Equal(new DateOnly(2000, 1, 6), focused);
        Assert.False(enter);
        Assert.False(space);
    }

    /// <summary>
    /// Tab stops once in the grid: it enters at the day chosen, else today, else the month's first day, and the next Tab leaves the
    /// grid; after an arrow in the grid, Shift and Tab from outside comes back to the entry, not the day the focus was on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three calendars of one day: 2000-01-20 chosen; none chosen (today 2000-01-01 shown); none chosen with February 2000 shown.
    ///
    /// Steps:
    /// - In each, focus the box before the calendar and press Tab until a day takes the focus, read it; press Tab, read the focus. In
    ///   the first, Shift and Tab back to the day, press Right, Tab out to the box after, Shift and Tab back in, read the focus.
    ///
    /// Expected:
    /// - 01-20, 01-01, 02-01, each followed by the box after; then 01-20 again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_StopsOnceInTheGrid_AtTheEntryDay()
    {
        foreach (
            (DateOnly? chosen, DateOnly? month, DateOnly expected) in new (DateOnly?, DateOnly?, DateOnly)[]
            {
                (new DateOnly(2000, 1, 20), null, new DateOnly(2000, 1, 20)),
                (null, null, Today),
                (null, new DateOnly(2000, 2, 1), new DateOnly(2000, 2, 1)),
            }
        )
        {
            Signal<DateOnly?> value = Signal.Create(chosen);
            var options = new CalendarOptions { DisplayMonth = month is { } m ? Signal.Create(m) : null };
            await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));
            _ = scene.App.Focus(scene.Before);

            DateOnly entered = scene.TabToDay();
            _ = scene.App.Keyboard.Press(Key.Tab);
            NodeHandle after = scene.App.Tree.MainWindow.Focus.Focused;

            Assert.Equal(expected, entered);
            Assert.Equal(scene.After.Node, after);
            if (chosen is not null)
            {
                _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
                _ = scene.App.Keyboard.Press(Key.Right);
                _ = scene.App.Keyboard.Press(Key.Tab);
                _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
                Assert.Equal(new DateOnly(2000, 1, 20), scene.FocusedDate());
            }
        }
    }

    /// <summary>
    /// The views: the title button goes up to the year view and on to the decade view; a month's press goes down to its month;
    /// Control and Up from a day goes up with the day's month focused, Control and Down and Enter go down; in the decade view the
    /// years on each side are outside and disabled; Home and End go to the year's ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day, none chosen, in January 2000, 2000-03-15 focused after Page Down twice and two weeks down from
    ///   2000-01-01.
    ///
    /// Steps:
    /// - Control and Up, read the period grid's name and the focused cell's name; End, read it; Control and Up, read the grid's name
    ///   and the first and last cells; Control and Down, read the grid's name; Enter on December, read the grid's name and the focus;
    ///   press the title button twice and read the grid's name; click the year 2005.
    ///
    /// Expected:
    /// - "2000" and "March 2000"; "December 2000"; "2000 – 2009" (the locale's range), 1999 and 2010 disabled; "2000"; "December
    ///   2000", 2000-12-15 focused; "2000 – 2009"; the year view of 2005.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Views_GoUpAndDown()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 15)));
        _ = scene.App.Keyboard.Press(Key.PageDown);
        _ = scene.App.Keyboard.Press(Key.PageDown);

        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        (string?, string?) year = (scene.App.AccessibilityOf(scene.PeriodGrid()).Name, scene.FocusedName());
        _ = scene.App.Keyboard.Press(Key.End);
        string? end = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        string? decade = scene.App.AccessibilityOf(scene.PeriodGrid()).Name;
        IReadOnlyList<Element> years = scene.App.FindByRole(SemanticsRole.GridCell);
        (bool, bool, bool) outside = (
            scene.App.AccessibilityOf(years[0]).IsDisabled,
            scene.App.AccessibilityOf(years[1]).IsDisabled,
            scene.App.AccessibilityOf(years[11]).IsDisabled
        );
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Control);
        string? back = scene.App.AccessibilityOf(scene.PeriodGrid()).Name;
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string? month = scene.App.AccessibilityOf(scene.Grid()).Name;
        DateOnly focused = scene.FocusedDate();
        scene.App.Pointer.Click(scene.Title());
        scene.App.Pointer.Click(scene.Title());
        _ = scene.App.PumpAndSettle();
        string? up = scene.App.AccessibilityOf(scene.PeriodGrid()).Name;
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.GridCell, "2005")[0]);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("2000", "March 2000"), year);
        Assert.Equal("December 2000", end);
        string range = DateFormatter
            .FromSkeleton(CldrLocales.En, "y", use24HourFormat: false)
            .OfRange(new DateOnly(2000, 1, 1), new DateOnly(2009, 1, 1))
            .ToString();
        Assert.Equal("2000 – 2009", range);
        Assert.Equal(range, decade);
        Assert.Equal((true, false, true), outside);
        Assert.Equal("2000", back);
        Assert.Equal(("December 2000", new DateOnly(2000, 12, 15)), (month, focused));
        Assert.Equal(range, up);
        Assert.Equal("2005", scene.App.AccessibilityOf(scene.PeriodGrid()).Name);
    }

    /// <summary>
    /// The year and the decade view take the keys of their column of the table (design §13.1, "格子のキー"): Up and Down move four
    /// cells, Home and End go to the first and the last of the page, and Page Up and Page Down move a page.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with 2000-01-15 focused.
    ///
    /// Steps:
    /// - Press Ctrl+Up to the year view; press Down, Up, End, Home, Page Down, Page Up, reading the focus after each. Press Ctrl+Up
    ///   to the decade view; press Down, End, Home, Up, Page Down, Page Up, reading the focus after each.
    ///
    /// Expected:
    /// - May 2000, January 2000, December 2000, January 2000, January 2001, January 2000; then 2004, 2009, 2000, 1996, 2006, 1996.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task YearAndDecadeViews_TakeTheirKeys()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 15)));
        List<string?> seen = [];

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
        }

        void Read(Key key)
        {
            Press(key);
            seen.Add(scene.FocusedName());
        }

        Press(Key.Up, KeyModifiers.Control);
        foreach (Key key in (Key[])[Key.Down, Key.Up, Key.End, Key.Home, Key.PageDown, Key.PageUp])
        {
            Read(key);
        }

        Press(Key.Up, KeyModifiers.Control);
        foreach (Key key in (Key[])[Key.Down, Key.End, Key.Home, Key.Up, Key.PageDown, Key.PageUp])
        {
            Read(key);
        }

        Assert.Equal(
            [
                "May 2000",
                "January 2000",
                "December 2000",
                "January 2000",
                "January 2001",
                "January 2000",
                "2004",
                "2009",
                "2000",
                "1996",
                "2006",
                "1996",
            ],
            seen
        );
    }

    /// <summary>
    /// From the keyboard, a range reaches from its first day: Shift+Home and Shift+End to the week's ends, and a day before the
    /// first swaps the ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range, none chosen, with Wednesday 2000-01-12 focused.
    ///
    /// Steps:
    /// - Press Enter; Shift+Home; Shift+End; Shift+Left five times; read the range after each.
    ///
    /// Expected:
    /// - 12-12; 09-12 (Sunday, swapped); 12-15 (Saturday); 12-14, 12-13, 12-12; then 11-12 and 10-12, swapped past the first day.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_ShiftHomeEnd_AndABackwardRangeFromTheKeys()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 12)));
        List<string> seen = [];

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(value.Peek() is { } r ? $"{r.Start.Day}-{r.End.Day}" : "none");
        }

        Press(Key.Enter);
        Press(Key.Home, KeyModifiers.Shift);
        Press(Key.End, KeyModifiers.Shift);
        for (int i = 0; i < 5; i++)
        {
            Press(Key.Left, KeyModifiers.Shift);
        }

        Assert.Equal(["12-12", "9-12", "12-15", "12-14", "12-13", "12-12", "11-12", "10-12"], seen);
    }

    /// <summary>
    /// Where allocation starts: an arrow inside the month shown allocates nothing, and a key that shows another month (Page Down and
    /// Page Up, or an arrow over the month's end) allocates, as the cells whose day changed are made again (design §13.1, S6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with 2000-01-12 focused, the accessibility tree made; each pair of keys pressed 50 times to warm up.
    ///
    /// Steps:
    /// - For each pair, press its first key, read the grid's name, and press its second. Count the bytes this thread allocates over
    ///   100 presses of Right and Left in turn, of Page Down and Page Up in turn, and, from 2000-01-31, of Right and Left in turn.
    /// - The arrows inside the month are counted with PerformanceAssert; before each of the other counts, end a background GC in
    ///   progress (<see cref="PerformanceAssert.EndBackgroundGc"/>).
    ///
    /// Expected:
    /// - 0 bytes for the arrows inside the month, which show January; for the pages and for the arrows over the month's end, which
    ///   show February after their first key, at least 150,000 bytes a press (S6 measured 191,885 B for a frame that changes the
    ///   month).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Allocation_StartsWhereTheMonthChanges()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 12)));
        _ = scene.App.AccessibilityTree();

        void Pair(Key forth, Key back)
        {
            _ = scene.App.Keyboard.Press(forth);
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Keyboard.Press(back);
            _ = scene.App.PumpAndSettle();
        }

        // Warms the pair up; the grid's name after its first key, read once before the counted presses, so that the reading is not
        // counted.
        string? Shown(Key forth, Key back)
        {
            for (int i = 0; i < 50; i++)
            {
                Pair(forth, back);
            }

            _ = scene.App.Keyboard.Press(forth);
            _ = scene.App.PumpAndSettle();
            string? shown = scene.App.AccessibilityOf(scene.Grid()).Name;
            _ = scene.App.Keyboard.Press(back);
            _ = scene.App.PumpAndSettle();
            return shown;
        }

        (long Bytes, string? Shown) Bytes(Key forth, Key back)
        {
            string? shown = Shown(forth, back);
            PerformanceAssert.EndBackgroundGc();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++)
            {
                Pair(forth, back);
            }

            return (GC.GetAllocatedBytesForCurrentThread() - before, shown);
        }

        string? insideShown = Shown(Key.Right, Key.Left);
        _ = PerformanceAssert.DoesNotAllocate(50, _ => Pair(Key.Right, Key.Left));
        (long pages, string? pagesShown) = Bytes(Key.PageDown, Key.PageUp);
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 31)));
        (long overTheEnd, string? overTheEndShown) = Bytes(Key.Right, Key.Left);

        Assert.Equal("January 2000", insideShown);
        Assert.Equal("February 2000", pagesShown);
        Assert.Equal("February 2000", overTheEndShown);

        // Each of the 100 presses shows another month and makes the cells whose day changed again: S6 measured 191,885 B for one
        // such frame (design §13.1, "Calendar"), and a Debug run of this test 194,688 B a press. The bound is 150,000 B a press, so
        // that a key whose frame does not make the cells again fails.
        Assert.True(pages >= 100 * 150_000, $"Page Down and Page Up allocated {pages} bytes.");
        Assert.True(overTheEnd >= 100 * 150_000, $"The arrows over the month's end allocated {overTheEnd} bytes.");
        Assert.Equal(new DateOnly(2000, 1, 31), scene.FocusedDate());
    }

    /// <summary>
    /// The head holds the title first, then the buttons of the period before and after, and Tab goes through them in that order
    /// before the grid (PR #1150's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day, none chosen, with the box before it focused.
    ///
    /// Steps:
    /// - Press Tab four times, reading the focused node's name each time.
    ///
    /// Expected:
    /// - "Select year", "Previous month", "Next month", then today's day.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Head_TitleFirst_InTheTabOrder()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Before);
        List<string?> seen = [];
        for (int i = 0; i < 3; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            seen.Add(scene.FocusedName());
        }

        _ = scene.App.Keyboard.Press(Key.Tab);

        Assert.Equal(["Select year", "Previous month", "Next month"], seen);
        Assert.Equal(new DateOnly(2000, 1, 1), scene.FocusedDate());
    }

    /// <summary>
    /// Today moves at the next midnight of the window's clock, with no frame while it waits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day at 2000-01-01 00:00 UTC, with the headless window's today timer on; its Day records whether each day was
    ///   last shown as today.
    ///
    /// Steps:
    /// - Read the days shown as today and whether a frame is asked for; advance the clock 23 hours and read them; pump 2 hours more and
    ///   read the days.
    ///
    /// Expected:
    /// - 01-01, no frame asked for; 01-01, no frame asked for; 01-02.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Today_MovesAtMidnight()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Dictionary<DateOnly, bool> today = [];
        var options = new CalendarOptions
        {
            Day = (d, s) =>
            {
                today[d] = s.IsToday;
                return Elements.Text("x");
            },
        };
        Signal<bool> shown = Signal.Create(true);
        await using Scene scene = await Scene.StartAsync(() => Show(shown, () => Calendar(value, options)), todayTimer: true);

        DateOnly[] Read() => [.. today.Where(p => p.Value).Select(p => p.Key)];

        (DateOnly[] before, bool beforeFrame) = (Read(), scene.App.FramePending);
        scene.App.Time.Advance(TimeSpan.FromHours(23));
        (DateOnly[] late, bool lateFrame) = (Read(), scene.App.FramePending);
        scene.App.Pump(TimeSpan.FromHours(2));
        DateOnly[] next = Read();

        // The calendar's timer goes with it, so that the window settles.
        shown.Set(false);

        Assert.Equal([Today], before);
        Assert.Equal([Today], late);
        Assert.Equal((false, false), (beforeFrame, lateFrame));
        Assert.Equal([new DateOnly(2000, 1, 2)], next);
        Assert.Equal(0, scene.App.Time.PendingTimers);
    }

    /// <summary>
    /// The rest of the year and the decade view's column of the table (design §13.1, "格子のキー"): Left and Right move a month or a
    /// year; with Shift the arrows, Home, End, Page Up, Page Down, and Enter do what they do without it and change no range;
    /// Control with Home or End is not handled and goes on to the ancestors, as in the month view.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range from 2000-01-10 to 2000-01-12 with 2000-01-15 focused.
    ///
    /// Steps:
    /// - Press Ctrl+Home and Ctrl+End in the month view, reading whether each was handled. Press Ctrl+Up to the year view; press
    ///   Left, Right, Right, Shift+Right, Shift+Left, Shift+Down, Shift+Home, Shift+End, Shift+Page Up, Shift+Page Down, reading the
    ///   focus after each; press Ctrl+Home and Ctrl+End, reading whether each was handled and the focus. Press Ctrl+Up to the decade
    ///   view and do the same with Left, Right, Right, Shift+Right, Shift+Left, Shift+Page Down, Shift+Page Up. Press Shift+Enter
    ///   and read the period grid's name. Read the range.
    ///
    /// Expected:
    /// - Neither Ctrl key handled in the month view.
    /// - Year view: December 1999, January 2000, February 2000, March 2000, February 2000, June 2000, January 2000, December 2000,
    ///   December 1999, December 2000; neither Ctrl key handled, December 2000 still focused.
    /// - Decade view: 1999, 2000, 2001, 2002, 2001, 2011, 2001; neither Ctrl key handled, 2001 still focused.
    /// - Shift+Enter goes down to the year view of 2001; the range is still 2000-01-10 to 2000-01-12.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task YearAndDecadeViews_TakeTheRestOfTheirKeys()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)));
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 15)));
        List<string?> seen = [];
        List<bool> handled = [];

        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(scene.FocusedName());
        }

        void Unhandled()
        {
            handled.Add(scene.App.Keyboard.Press(Key.Home, KeyModifiers.Control));
            handled.Add(scene.App.Keyboard.Press(Key.End, KeyModifiers.Control));
            _ = scene.App.PumpAndSettle();
        }

        Unhandled();
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        Press(Key.Left);
        Press(Key.Right);
        Press(Key.Right);
        Press(Key.Right, KeyModifiers.Shift);
        Press(Key.Left, KeyModifiers.Shift);
        Press(Key.Down, KeyModifiers.Shift);
        Press(Key.Home, KeyModifiers.Shift);
        Press(Key.End, KeyModifiers.Shift);
        Press(Key.PageUp, KeyModifiers.Shift);
        Press(Key.PageDown, KeyModifiers.Shift);
        Unhandled();
        seen.Add(scene.FocusedName());
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        Press(Key.Left);
        Press(Key.Right);
        Press(Key.Right);
        Press(Key.Right, KeyModifiers.Shift);
        Press(Key.Left, KeyModifiers.Shift);
        Press(Key.PageDown, KeyModifiers.Shift);
        Press(Key.PageUp, KeyModifiers.Shift);
        Unhandled();
        seen.Add(scene.FocusedName());
        _ = scene.App.Keyboard.Press(Key.Enter, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(
            [
                "December 1999",
                "January 2000",
                "February 2000",
                "March 2000",
                "February 2000",
                "June 2000",
                "January 2000",
                "December 2000",
                "December 1999",
                "December 2000",
                "December 2000",
                "1999",
                "2000",
                "2001",
                "2002",
                "2001",
                "2011",
                "2001",
                "2001",
            ],
            seen
        );
        Assert.Equal([false, false, false, false, false, false], handled);
        Assert.Equal("2001", scene.App.AccessibilityOf(scene.PeriodGrid()).Name);
        Assert.Equal(new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)), value.Peek());
    }

    /// <summary>
    /// Shift with an arrow onto a disabled day moves the focus there and leaves the range; the next Shift with an arrow reaches over
    /// the disabled day, which is refused, so the day reached starts a new range (design §13.1, "範囲の作り方").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range whose 2000-01-11 is disabled; 2000-01-10 clicked, so the range is 01-10 alone.
    ///
    /// Steps:
    /// - Press Shift+Right; read the focus and the range. Press Shift+Right; read them.
    ///
    /// Expected:
    /// - 01-11 focused, the range 01-10 alone; 01-12 focused, the range 01-12 alone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_ShiftArrowOntoADisabledDay_MovesOnlyTheFocus()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        var options = new CalendarOptions { DayDisabled = d => d == new DateOnly(2000, 1, 11) };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));
        scene.App.Pointer.Click(scene.Day(new DateOnly(2000, 1, 10)));
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        (DateOnly, DateRange?) onto = (scene.FocusedDate(), value.Peek());
        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((new DateOnly(2000, 1, 11), (DateRange?)new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 10))), onto);
        Assert.Equal(
            (new DateOnly(2000, 1, 12), (DateRange?)new DateRange(new DateOnly(2000, 1, 12), new DateOnly(2000, 1, 12))),
            (scene.FocusedDate(), value.Peek())
        );
    }

    /// <summary>
    /// A range reached from a focused disabled day to an earlier day holds the disabled day as its end, and is refused: the check of
    /// the range's days takes its last day too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range, none chosen, whose 2000-01-12 is disabled and focused.
    ///
    /// Steps:
    /// - Press Shift+Left; read the focus and the range.
    ///
    /// Expected:
    /// - 01-11 focused; the range 01-11 alone, not 01-11 to 01-12.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_FromAFocusedDisabledDay_RefusesItAsTheEnd()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        var options = new CalendarOptions { DayDisabled = d => d == new DateOnly(2000, 1, 12) };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 12)));

        _ = scene.App.Keyboard.Press(Key.Left, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(new DateOnly(2000, 1, 11), scene.FocusedDate());
        Assert.Equal(new DateRange(new DateOnly(2000, 1, 11), new DateOnly(2000, 1, 11)), value.Peek());
    }

    /// <summary>
    /// Shift with Page Down from February 29 goes to the next year's last day of February, and Shift with Page Up from there to
    /// February 28 of the leap year: the same day, or the month's last when the year has none (design §13.1, "格子のキー").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with 2000-02-29 chosen and focused.
    ///
    /// Steps:
    /// - Press Shift+Page Down; read the focus and the grid's name. Press Shift+Page Up; read them.
    ///
    /// Expected:
    /// - 2001-02-28, "February 2001"; 2000-02-28, "February 2000"; the value still 2000-02-29.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LeapDay_PlusAYear_GoesToTheMonthsLastDay()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 2, 29));
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 2, 29)));

        _ = scene.App.Keyboard.Press(Key.PageDown, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        (DateOnly, string?) next = (scene.FocusedDate(), scene.App.AccessibilityOf(scene.Grid()).Name);
        _ = scene.App.Keyboard.Press(Key.PageUp, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((new DateOnly(2001, 2, 28), "February 2001"), next);
        Assert.Equal((new DateOnly(2000, 2, 28), "February 2000"), (scene.FocusedDate(), scene.App.AccessibilityOf(scene.Grid()).Name));
        Assert.Equal(new DateOnly(2000, 2, 29), value.Peek());
    }

    /// <summary>
    /// Today moves at the next local midnight also on a day whose daylight saving time ends before it: the wait is found in the
    /// window clock's time zone (design §13.1, "今日", PR #1003's question 29).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The headless window's today timer on; its clock moved to 2000-03-04 11:00 UTC; the window's time provider replaced by one on
    ///   the same clock in a time zone of UTC+0 whose daylight saving time (+1) runs from February 1 to March 5 00:00, when the
    ///   clocks go back to March 4 23:00. Then a calendar of one day is shown, at 12:00 local; its Day records today.
    ///
    /// Steps:
    /// - Read the day shown as today; pump 12.5 hours (23:30 local, after the clocks went back); read it; pump 1 hour (00:30 local on
    ///   March 5); read it.
    ///
    /// Expected:
    /// - 03-04 at 12:00 local; 03-04 at 23:30 local; 03-05.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Today_MovesAtMidnight_AfterDaylightSavingEnds()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Dictionary<DateOnly, bool> today = [];
        var options = new CalendarOptions
        {
            Day = (d, s) =>
            {
                today[d] = s.IsToday;
                return Elements.Text("x");
            },
        };
        Signal<bool> shown = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(() => Show(shown, () => Calendar(value, options)), todayTimer: true);
        scene.App.Pump(new DateTimeOffset(2000, 3, 4, 11, 0, 0, TimeSpan.Zero) - scene.App.Time.GetUtcNow());
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2000, 1, 1),
            new DateTime(2000, 12, 31),
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 2, 1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 5)
        );
        TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.Zero, "Test", "Test", "Test Daylight", [rule]);
        scene.App.Tree.MainWindow.Time = new ZonedTime(scene.App.Time, zone);
        shown.Set(true);
        scene.App.Pump(TimeSpan.Zero);

        DateOnly[] Read() => [.. today.Where(p => p.Value).Select(p => p.Key)];

        DateOnly[] noon = Read();
        DateTime noonTime = scene.App.Tree.MainWindow.Time.GetLocalNow().DateTime;
        scene.App.Pump(TimeSpan.FromMinutes(750));
        DateOnly[] late = Read();
        DateTime lateTime = scene.App.Tree.MainWindow.Time.GetLocalNow().DateTime;
        scene.App.Pump(TimeSpan.FromHours(1));
        DateOnly[] next = Read();

        // The calendar's timer goes with it, so that the window settles.
        shown.Set(false);

        Assert.Equal((new DateTime(2000, 3, 4, 12, 0, 0), new DateTime(2000, 3, 4, 23, 30, 0)), (noonTime, lateTime));
        Assert.Equal([new DateOnly(2000, 3, 4)], noon);
        Assert.Equal([new DateOnly(2000, 3, 4)], late);
        Assert.Equal([new DateOnly(2000, 3, 5)], next);
    }

    /// <summary>
    /// Without the today timer, a calendar reads today again when its window becomes active (design §13.1, "今日").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day at 2000-01-01 00:00 UTC, with the headless window's today timer off; its Day records today.
    ///
    /// Steps:
    /// - Read the day shown as today; pump 25 hours of the clock, read it; make the window inactive and active again, read it.
    ///
    /// Expected:
    /// - 01-01; 01-01; 01-02.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Today_IsReadAgain_WhenTheWindowBecomesActive()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Dictionary<DateOnly, bool> today = [];
        var options = new CalendarOptions
        {
            Day = (d, s) =>
            {
                today[d] = s.IsToday;
                return Elements.Text("x");
            },
        };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));

        DateOnly[] Read() => [.. today.Where(p => p.Value).Select(p => p.Key)];

        DateOnly[] before = Read();
        scene.App.Pump(TimeSpan.FromHours(25));
        DateOnly[] late = Read();
        scene.App.SetActive(false);
        _ = scene.App.PumpAndSettle();
        scene.App.SetActive(true);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([Today], before);
        Assert.Equal([Today], late);
        Assert.Equal([new DateOnly(2000, 1, 2)], Read());
    }

    /// <summary>
    /// The month the app holds: a date the app writes shows its month, kept between the least and the greatest date's months; the
    /// calendar writes the first day of the month it moves to.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar from 2000-01-10 to 2000-06-20 with DisplayMonth at 2000-03-17.
    ///
    /// Steps:
    /// - Read the grid's name; write 2001-01-01, read it; write 1999-05-05, read it; click the button of the month after, read the
    ///   signal.
    ///
    /// Expected:
    /// - "March 2000"; "June 2000"; "January 2000"; 2000-02-01.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DisplayMonth_ShowsTheAppsMonth_WithinTheRange()
    {
        Signal<DateOnly> month = Signal.Create(new DateOnly(2000, 3, 17));
        var options = new CalendarOptions
        {
            Min = new DateOnly(2000, 1, 10),
            Max = new DateOnly(2000, 6, 20),
            DisplayMonth = month,
        };
        await using Scene scene = await Scene.StartAsync(() => Calendar(options: options));

        string? march = scene.App.AccessibilityOf(scene.Grid()).Name;
        month.Set(new DateOnly(2001, 1, 1));
        _ = scene.App.PumpAndSettle();
        string? late = scene.App.AccessibilityOf(scene.Grid()).Name;
        month.Set(new DateOnly(1999, 5, 5));
        _ = scene.App.PumpAndSettle();
        string? early = scene.App.AccessibilityOf(scene.Grid()).Name;
        scene.App.Pointer.Click(scene.Next());
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("March 2000", "June 2000", "January 2000"), (march, late, early));
        Assert.Equal(new DateOnly(2000, 2, 1), month.Peek());
    }

    /// <summary>
    /// In a range, Shift with Up and Down reaches a week away on either side of the start, and Shift+Space ends the range at the
    /// focused day, as Shift+Enter does (design §13.1, "格子のキー").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of a range with nothing chosen; 2000-01-12 focused.
    ///
    /// Steps:
    /// - Press Enter, Shift+Down, Shift+Up, Shift+Up, Right twice, and Shift+Space; read the range after each key.
    ///
    /// Expected:
    /// - 12-12, 12-19, 12-12, 5-12, 5-12, 5-12, and 7-12: the arrows alone leave the range, and Shift+Space ends it at the 7th.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_ShiftUpDownAndSpace_ReachFromTheStart()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 12)));
        List<string> seen = [];
        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add(value.Peek() is { } r ? $"{r.Start.Day}-{r.End.Day}" : "none");
        }

        Press(Key.Enter);
        Press(Key.Down, KeyModifiers.Shift);
        Press(Key.Up, KeyModifiers.Shift);
        Press(Key.Up, KeyModifiers.Shift);
        Press(Key.Right);
        Press(Key.Right);
        Press(Key.Space, KeyModifiers.Shift);

        Assert.Equal(["12-12", "12-19", "12-12", "5-12", "5-12", "5-12", "7-12"], seen);
    }

    /// <summary>
    /// In a calendar of one day, Shift with an arrow, Home, or End moves the focus alone, as the key without it, and Shift with Enter
    /// or Space chooses the day; Control+Down in the month view does nothing, for there is no view below it (design §13.1,
    /// "格子のキー").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar with 2000-01-12 chosen and focused.
    ///
    /// Steps:
    /// - Press Shift with Right, Left, Down, Up, Home, and End, then Control+Down; read the focused day and the value after each, and
    ///   the grid's name at the end. Press Shift+Enter; Shift+Right and Shift+Space; read the value after each.
    ///
    /// Expected:
    /// - 13, 12, 19, 12, 9, 15, and 15, the value 2000-01-12 throughout and the grid still January 2000; then 2000-01-15 and 2000-01-16.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_ShiftedKeys_AreTheKeysWithoutIt_AndNoViewIsBelowTheMonth()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 12)));
        List<(int Focused, int? Chosen)> seen = [];
        void Press(Key key, KeyModifiers modifiers)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.FocusedDate().Day, value.Peek()?.Day));
        }

        foreach (Key key in (Key[])[Key.Right, Key.Left, Key.Down, Key.Up, Key.Home, Key.End])
        {
            Press(key, KeyModifiers.Shift);
        }

        Press(Key.Down, KeyModifiers.Control);
        string? grid = scene.App.AccessibilityOf(scene.Grid()).Name;
        _ = scene.App.Keyboard.Press(Key.Enter, KeyModifiers.Shift);
        DateOnly? entered = value.Peek();
        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Press(Key.Space, KeyModifiers.Shift);

        Assert.Equal([(13, 12), (12, 12), (19, 12), (12, 12), (9, 12), (15, 12), (15, 12)], seen);
        Assert.Equal("January 2000", grid);
        Assert.Equal((new DateOnly(2000, 1, 15), new DateOnly(2000, 1, 16)), (entered, value.Peek()));
    }

    /// <summary>
    /// The year and the decade view's grids are one stop of Tab each, entered at the cell of the day chosen, and Space and
    /// Control+Down go to the view below (design §13.1, "格子のキー").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar with 2000-03-20 chosen and focused, between two focusable boxes.
    ///
    /// Steps:
    /// - Press Control+Up. Press Right, Tab, and Shift+Tab; read the focus after each. Move the focus to the box before and press Tab
    ///   until a cell has it; read the cell. Press Control+Up and do the same.
    /// - Press Space, then Control+Down; read the focused cell after each. Press Control+Up and Space; read it.
    ///
    /// Expected:
    /// - Year view: April 2000, the box after, March 2000; March 2000 from before. Decade view: 2001, the box after, 2000; 2000 from
    ///   before.
    /// - March 2000 in the year view, then 2000-03-20 in the month view; 2000-03-20 again.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task YearAndDecadeViews_AreOneTabStop_AndSpaceAndControlDownGoBelow()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 3, 20));
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 3, 20)));
        List<string?> seen = [];
        void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
        }

        void Read() => seen.Add(scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node ? "after" : scene.FocusedName());
        void Stops()
        {
            Press(Key.Up, KeyModifiers.Control);
            Press(Key.Right);
            Read();
            Press(Key.Tab);
            Read();
            Press(Key.Tab, KeyModifiers.Shift);
            Read();
            _ = scene.App.Focus(scene.Before);
            for (int i = 0; i < 4; i++)
            {
                Press(Key.Tab);
                if (scene.App.AccessibilityOf(new Element(scene.App.Tree, scene.App.Tree.MainWindow.Focus.Focused)).Role == SemanticsRole.GridCell)
                {
                    break;
                }
            }

            Read();
        }

        Stops();
        Stops();
        Press(Key.Space);
        Read();
        Press(Key.Down, KeyModifiers.Control);
        DateOnly below = scene.FocusedDate();
        Press(Key.Up, KeyModifiers.Control);
        Press(Key.Space);

        Assert.Equal(["April 2000", "after", "March 2000", "March 2000", "2001", "after", "2000", "2000", "March 2000"], seen);
        Assert.Equal((new DateOnly(2000, 3, 20), new DateOnly(2000, 3, 20)), (below, scene.FocusedDate()));
    }

    /// <summary>
    /// The buttons of the head move the period shown by a month, a year, or a decade in the three views, named for it, and the title,
    /// which goes to the view above, is disabled in the decade view (design §13.1, "表示").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar with nothing chosen, showing January 2000.
    ///
    /// Steps:
    /// - In each view, click Previous, then Next; read the buttons' names and the grid's name after each click. Click the title to go
    ///   to the next view, and in the decade view read whether it is disabled.
    ///
    /// Expected:
    /// - Previous month and Next month: December 1999, January 2000. Previous year and Next year: 1999, 2000. Previous decade and Next
    ///   decade: 1990 – 1999, 2000 – 2009. The title is enabled in the first two views and disabled in the third.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task HeadButtons_MoveAMonthAYearOrADecade()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        List<(string? Previous, string? Next, string? Before, string? After, bool TitleOff)> seen = [];
        for (int view = 0; view < 3; view++)
        {
            string? Click(Element button)
            {
                scene.App.Pointer.Click(button);
                _ = scene.App.PumpAndSettle();
                return scene.App.AccessibilityOf(view == 0 ? scene.Grid() : scene.PeriodGrid()).Name;
            }

            string? previous = scene.App.AccessibilityOf(scene.Previous()).Name;
            string? next = scene.App.AccessibilityOf(scene.Next()).Name;
            string? before = Click(scene.Previous());
            string? after = Click(scene.Next());
            seen.Add((previous, next, before, after, scene.App.AccessibilityOf(scene.Title()).IsDisabled));
            _ = Click(scene.Title());
        }

        DateFormatter years = DateFormatter.FromSkeleton(CldrLocales.En, "y", use24HourFormat: false);
        string Decade(int start) => years.OfRange(new DateOnly(start, 1, 1), new DateOnly(start + 9, 1, 1)).ToString();
        Assert.Equal(
            [
                ("Previous month", "Next month", "December 1999", "January 2000", false),
                ("Previous year", "Next year", "1999", "2000", false),
                ("Previous decade", "Next decade", Decade(1990), Decade(2000), true),
            ],
            seen
        );
    }

    /// <summary>
    /// Without Min and Max, the days that can be chosen run from a hundred years before today to a hundred years after it (design
    /// §13.1, PR #1003's question 2).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar with no limits whose shown month is the app's; today is 2000-01-01.
    ///
    /// Steps:
    /// - Show 1899-12, which is before the range; read the grid's name, whether Previous is disabled, and whether 1900-01-01 is.
    /// - Show 2100-02, which is after it; read the grid's name, whether Next is disabled, and whether 2100-01-01 and 2100-01-02 are.
    ///
    /// Expected:
    /// - January 1900, Previous disabled, 1900-01-01 enabled; January 2100, Next disabled, 2100-01-01 enabled and 2100-01-02 disabled.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DefaultLimits_AreAHundredYearsAroundToday()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Signal<DateOnly> display = Signal.Create(new DateOnly(1899, 12, 1));
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, new CalendarOptions { DisplayMonth = display }));
        bool Off(Element element) => scene.App.AccessibilityOf(element).IsDisabled;
        string? Shown() => scene.App.AccessibilityOf(scene.Grid()).Name;

        (string?, bool, bool) first = (Shown(), Off(scene.Previous()), Off(scene.Day(new DateOnly(1900, 1, 1))));
        display.Set(new DateOnly(2100, 2, 1));
        _ = scene.App.PumpAndSettle();
        (string?, bool, bool, bool) last = (
            Shown(),
            Off(scene.Next()),
            Off(scene.Day(new DateOnly(2100, 1, 1))),
            Off(scene.Day(new DateOnly(2100, 1, 2)))
        );

        Assert.Equal(("January 1900", true, false), first);
        Assert.Equal(("January 2100", true, false, true), last);
    }

    /// <summary>
    /// The weeks' numbers stand before the days as row heads, counted as the locale counts them, and the first weekday can be set.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar in January 2000 with ShowWeekNumbers and Monday as the first weekday.
    ///
    /// Steps:
    /// - Read the column heads' names and the row heads' names.
    ///
    /// Expected:
    /// - "Week", then "Monday" to "Sunday"; each row named by the locale's week of its Sunday, the locale's first weekday, from
    ///   2000-01-02.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WeekNumbers_AndFirstDayOfWeek()
    {
        var options = new CalendarOptions { ShowWeekNumbers = true, FirstDayOfWeek = DayOfWeek.Monday };
        await using Scene scene = await Scene.StartAsync(() => Calendar(options: options));

        string?[] heads = [.. scene.App.FindByRole(SemanticsRole.ColumnHeader).Select(h => scene.App.AccessibilityOf(h).Name)];
        string?[] weeks = [.. scene.App.FindByRole(SemanticsRole.RowHeader).Select(h => scene.App.AccessibilityOf(h).Name)];
        string[] expected =
        [
            .. Enumerable
                .Range(0, 6)
                .Select(w => CldrLocales.En.WeekOfYear(new DateOnly(2000, 1, 2).AddDays(w * 7), out _).ToString(CultureInfo.InvariantCulture)),
        ];

        Assert.Equal(["Week", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"], heads);
        Assert.Equal(expected, weeks);
    }

    /// <summary>
    /// A row that starts on another weekday than the locale's first is named by the locale's week of the row's day of that weekday.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar in the "en-GB" locale (Monday first, ISO weeks) showing January 2024, with ShowWeekNumbers and Sunday as the
    ///   first weekday, so that the rows start on 2023-12-31, 2024-01-07, and on.
    ///
    /// Steps:
    /// - Read the row heads' names.
    ///
    /// Expected:
    /// - "1" to "6": the row from Sunday 01-07 holds Monday 01-08 of week 2.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WeekNumbers_RowStartingOffTheLocalesFirstDay()
    {
        var options = new CalendarOptions
        {
            ShowWeekNumbers = true,
            FirstDayOfWeek = DayOfWeek.Sunday,
            DisplayMonth = Signal.Create(new DateOnly(2024, 1, 1)),
        };
        await using Scene scene = await Scene.StartAsync(() => Calendar(options: options), locale: CldrLocales.EnGB);

        string?[] weeks = [.. scene.App.FindByRole(SemanticsRole.RowHeader).Select(h => scene.App.AccessibilityOf(h).Name)];

        Assert.Equal(["1", "2", "3", "4", "5", "6"], weeks);
    }

    /// <summary>
    /// At the ends of DateOnly the month view shows the first and the last month with the days beyond them hidden, the keys stop at
    /// the ends, and the year and the decade view show the last year and the first decade.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with Min 0001-01-01, Max 9999-12-31, and week numbers, showing January 1; a second with MonthCount 3
    ///   and Max 0001-01-31.
    ///
    /// Steps:
    /// - Count the focusable cells, focus the first, press Left and Page Up; show December 9999, focus its last day, press Right and
    ///   Page Down; press Ctrl+Up twice, counting the cells; show year 1 in the decade view and count. Read the second's grids.
    ///
    /// Expected:
    /// - 31 days, the previous button disabled, the focus on January 1, 1; 31 days, the next button disabled, the focus on December
    ///   31, 9999; 12 months, then 10 years for 9990 to 9999; 9 years for 1 to 9; the second shows January to March of year 1.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task DateLimits_ShowTheFirstAndTheLastMonth()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Signal<DateOnly> display = Signal.Create(DateOnly.MinValue);
        var options = new CalendarOptions
        {
            Min = DateOnly.MinValue,
            Max = DateOnly.MaxValue,
            DisplayMonth = display,
            ShowWeekNumbers = true,
        };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));

        Element[] Cells() => [.. scene.App.FindByRole(SemanticsRole.GridCell).Where(c => scene.App.AccessibilityOf(c).IsFocusable)];

        int first = Cells().Length;
        bool previousOff = scene.App.AccessibilityOf(scene.Previous()).IsDisabled;
        _ = scene.App.Focus(Cells()[0]);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.PageUp);
        string? least = scene.FocusedName();
        display.Set(new DateOnly(9999, 12, 1));
        _ = scene.App.PumpAndSettle();
        int last = Cells().Length;
        bool nextOff = scene.App.AccessibilityOf(scene.Next()).IsDisabled;
        _ = scene.App.Focus(Cells()[^1]);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.PageDown);
        string? greatest = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        int months = Cells().Length;
        _ = scene.App.Keyboard.Press(Key.Up, KeyModifiers.Control);
        _ = scene.App.PumpAndSettle();
        int lastYears = Cells().Length;
        display.Set(DateOnly.MinValue);
        _ = scene.App.PumpAndSettle();
        int firstYears = Cells().Length;

        Assert.Equal((31, true), (first, previousOff));
        Assert.EndsWith("January 1, 1", least, StringComparison.Ordinal);
        Assert.Equal((31, true), (last, nextOff));
        Assert.EndsWith("December 31, 9999", greatest, StringComparison.Ordinal);
        Assert.Equal((12, 10, 9), (months, lastYears, firstYears));

        var three = new CalendarOptions
        {
            MonthCount = 3,
            Min = DateOnly.MinValue,
            Max = new DateOnly(1, 1, 31),
        };
        await using Scene other = await Scene.StartAsync(() => Calendar(options: three));
        Assert.Equal(["January 1", "February 1", "March 1"], other.App.FindByRole(SemanticsRole.Grid).Select(g => other.App.AccessibilityOf(g).Name));
    }

    /// <summary>
    /// Two months stand side by side, each a grid named by its month; the arrows go from one to the other without moving the months,
    /// and past the second the months move by one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with MonthCount 2, January and February 2000 shown, 2000-01-31 focused.
    ///
    /// Steps:
    /// - Read the grids' names; press Right, read them; press Page Down, read them.
    ///
    /// Expected:
    /// - "January 2000", "February 2000"; the same with 02-01 focused; "February 2000", "March 2000" with 03-01 focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MonthCount_ShowsMonthsSideBySide()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        var options = new CalendarOptions { MonthCount = 2 };
        await using Scene scene = await Scene.StartAsync(() => Calendar(value, options));

        string Names() => string.Join(", ", scene.App.FindByRole(SemanticsRole.Grid).Select(g => scene.App.AccessibilityOf(g).Name));

        string start = Names();
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 31)));
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.PumpAndSettle();
        (string, DateOnly) right = (Names(), scene.FocusedDate());
        _ = scene.App.Keyboard.Press(Key.PageDown);
        _ = scene.App.PumpAndSettle();

        Assert.Equal("January 2000, February 2000", start);
        Assert.Equal(("January 2000, February 2000", new DateOnly(2000, 2, 1)), right);
        Assert.Equal(("February 2000, March 2000", new DateOnly(2000, 3, 1)), (Names(), scene.FocusedDate()));
    }

    /// <summary>
    /// The arrows inside the month shown allocate nothing in the steady state.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A calendar of one day with 2000-01-12 chosen and focused, the accessibility tree made; 200 runs of warm-up.
    ///
    /// Steps:
    /// - 1,000 times, press Right, Down, Left, or Up in turn and settle.
    ///
    /// Expected:
    /// - No allocation; the focus moved on each key.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task SteadyState_Arrows_AllocateNothing()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 12));
        await using Scene scene = await Scene.StartAsync(() => Calendar(value));
        _ = scene.App.Focus(scene.Day(new DateOnly(2000, 1, 12)));
        _ = scene.App.AccessibilityTree();
        Key[] keys = [Key.Right, Key.Down, Key.Left, Key.Up];
        int moved = 0;

        void Arrow(int i)
        {
            NodeHandle before = scene.App.Tree.MainWindow.Focus.Focused;
            _ = scene.App.Keyboard.Press(keys[i & 3]);
            _ = scene.App.PumpAndSettle();
            moved += scene.App.Tree.MainWindow.Focus.Focused != before ? 1 : 0;
        }

        for (int i = 0; i < 200; i++)
        {
            Arrow(i);
        }

        moved = 0;
        int runs = PerformanceAssert.DoesNotAllocate(1_000, Arrow);
        Assert.Equal(runs, moved);
    }

    /// <summary>
    /// The arguments are checked: a least date after the greatest, and a MonthCount out of 1 to 3, throw; a range whose start is
    /// after its end throws, and a range holds both its ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a calendar from 2000-02-01 to 2000-01-01; set MonthCount to 0 and to 4; make a range from 01-02 to 01-01; ask a range
    ///   from 01-01 to 01-03 for 01-01, 01-03, and 01-04.
    ///
    /// Expected:
    /// - ArgumentException; ArgumentOutOfRangeException twice; ArgumentException; true, true, false; equal ranges are equal.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Arguments_AreChecked()
    {
        Exception? thrown = null;
        await using HeadlessApp app = await HeadlessApp.StartAsync(() =>
        {
            thrown = Record.Exception(() => Calendar(new CalendarOptions { Min = new DateOnly(2000, 2, 1), Max = new DateOnly(2000, 1, 1) }));
            return Box();
        });
        var range = new DateRange(new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 3));

        _ = Assert.IsType<ArgumentException>(thrown);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new CalendarOptions { MonthCount = 0 });
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new CalendarOptions { MonthCount = 4 });
        _ = Assert.Throws<ArgumentException>(() => new DateRange(new DateOnly(2000, 1, 2), new DateOnly(2000, 1, 1)));
        Assert.Equal(
            (true, true, false),
            (range.Contains(new DateOnly(2000, 1, 1)), range.Contains(new DateOnly(2000, 1, 3)), range.Contains(new DateOnly(2000, 1, 4)))
        );
        Assert.True(range == new DateRange(new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 3)));
        Assert.Equal(range.GetHashCode(), new DateRange(new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 3)).GetHashCode());
    }

    // A clock that reads the headless window's virtual clock in another time zone, for a day whose daylight saving time changes.
    private sealed class ZonedTime(TestTime time, TimeZoneInfo zone) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => zone;

        public override long TimestampFrequency => time.TimestampFrequency;

        public override DateTimeOffset GetUtcNow() => time.GetUtcNow();

        public override long GetTimestamp() => time.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            time.CreateTimer(callback, state, dueTime, period);
    }

    // A calendar between two focusable boxes, in a window of the "en" locale.
    // Records the changes the tree hands the Platform.
    private sealed class Recorder : IAccessibilityBridge
    {
        public List<AccessibilityChange> Changes { get; } = [];

        public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes) => Changes.AddRange(changes);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element calendar, Element after) =>
            (App, Before, Calendar, After) = (app, before, calendar, after);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element Calendar { get; }

        public Element After { get; }

        public static async Task<Scene> StartAsync(
            Func<Element> calendar,
            bool todayTimer = false,
            LocaleData? locale = null,
            LocaleData? also = null
        )
        {
            Element before = default;
            Element made = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable();
                    made = calendar();
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(before, made, after);
                },
                new HeadlessOptions
                {
                    SupportedLocales = also is null ? [locale ?? CldrLocales.En] : [locale ?? CldrLocales.En, also],
                    Width = 900,
                    TodayTimer = todayTimer,
                }
            );

            // The today timer is always due at the next midnight, so a scene with it runs its first frame alone.
            if (todayTimer)
            {
                app.Pump(TimeSpan.Zero);
            }
            else
            {
                _ = app.PumpAndSettle();
            }

            return new Scene(app, before, made, after);
        }

        // The calendar's root holds its head (the title, then the buttons before and after), the month view, and the period grid.
        public Element Previous() => Child(Child(Calendar, 0), 1);

        public Element Title() => Child(Child(Calendar, 0), 0);

        public Element Next() => Child(Child(Calendar, 0), 2);

        public Element Grid() => App.FindByRole(SemanticsRole.Grid)[0];

        public Element PeriodGrid() => Child(Calendar, 2);

        // The cell of a day: the cell whose name holds its whole date, the one that takes the focus first when two months show it.
        public Element Day(DateOnly date)
        {
            string whole = date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
            return App.FindByRole(SemanticsRole.GridCell)
                .Where(c => App.AccessibilityOf(c).Name!.Contains(whole, StringComparison.Ordinal))
                .OrderBy(c => App.AccessibilityOf(c).IsFocusable ? 0 : 1)
                .First();
        }

        public DateOnly FocusedDate()
        {
            string name = FocusedName()!;
            int comma = name.IndexOf(", ", StringComparison.Ordinal);
            string rest = name[(comma + 2)..];
            rest = rest.EndsWith(", Today", StringComparison.Ordinal) ? rest[..^", Today".Length] : rest;
            return DateOnly.ParseExact(rest, "dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
        }

        public string? FocusedName() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name;

        // Presses Tab until a day's cell has the focus.
        public DateOnly TabToDay()
        {
            for (int i = 0; i < 6; i++)
            {
                _ = App.Keyboard.Press(Key.Tab);
                if (App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Role == SemanticsRole.GridCell)
                {
                    return FocusedDate();
                }
            }

            throw new InvalidOperationException("Tab reached no day.");
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private Element Child(Element parent, int index)
        {
            NodeHandle child = App.Tree.Nodes.GetRef(parent.Node).FirstChild;
            for (int i = 0; i < index; i++)
            {
                child = App.Tree.Nodes.GetRef(child).NextSibling;
            }

            return new Element(App.Tree, child);
        }
    }
}
