using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The calendar of the segmented date and time fields (row B12a, design §13.1, "カレンダーのボタン（行 B12a）") in a headless window of
// the "en" locale, whose clock starts on Saturday 2000-01-01 00:00 (TestTime.Start): the button after each field's segments, the keys
// that open and close the calendar, the day chosen with the time kept or left empty, a range's two buttons, the days the calendar
// takes, and what assistive technology reads. A focusable box comes before the field and one after it. en's pattern is M/d/y, h:mm a.
public sealed class DateTimeFieldCalendarTests
{
    private static readonly DateTime Afternoon = new(2000, 1, 5, 13, 5, 0);

    /// <summary>
    /// The button opens a calendar of one day at the field's day, with the focus on that day; the day chosen writes the date's
    /// segments and keeps the typed time, the popup closes, and the focus goes back to the segment it came from (the owner's
    /// decisions 1 and 2, Issue #2289).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05; its hour segment focused.
    ///
    /// Steps:
    /// - Press the button; read the popup and the focused cell. Press Right and Enter.
    ///
    /// Expected:
    /// - One group "Select date" and no dialog, in which Narrator would read on past the day (Issue #2408), with the 5th focused;
    ///   after Enter no such group, the value 2000-01-06 13:05, the hour focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_OpensTheCalendar_AndADayKeepsTheTime()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value));
        _ = scene.App.Focus(scene.Segment(3));
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        (int popups, int dialogs) = (
            scene.App.FindByRole(SemanticsRole.Group, "Select date").Count,
            scene.App.FindByRole(SemanticsRole.Dialog).Count
        );
        string? entry = scene.FocusedName();

        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((1, 0), (popups, dialogs));
        Assert.StartsWith("5, Wednesday, January 5, 2000", entry, StringComparison.Ordinal);
        Assert.False(scene.IsOpen());
        Assert.Equal(new DateTime(2000, 1, 6, 13, 5, 0), value.Peek());
        Assert.Equal("Hour", scene.FocusedName());
    }

    /// <summary>
    /// A day chosen while the time is empty leaves the time empty and the value unwritten, finds nothing wrong, and gives the focus
    /// to the first empty segment, the hour; a time typed then and Enter write the value (the owner's decision 3, Issue #2289).
    /// Opening the calendar reads nothing, so Esc after it finds nothing wrong either.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value, writing to a signal of problems; its month segment focused.
    ///
    /// Steps:
    /// - Type 01, 03, 2000 in the date's segments; press Alt+Down and Esc; read the problem. Press Alt+Down, then Enter on the entry day
    ///   (the typed 3rd); read the segments, the value, the problem, the invalid mark, and the focused segment. Type 9, 3, 0, a and
    ///   press Enter.
    ///
    /// Expected:
    /// - No problem after Esc; 1, 3, 2000, --, --, --, no value, no problem, not invalid, the hour focused; then 2000-01-03 09:30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EmptyTime_StaysEmpty_AndTheHourTakesTheFocus()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value, new DateTimeFieldOptions { Problem = problem }));
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("01032000");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        DateInputProblem? afterEsc = problem.Peek();

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string[] texts = scene.Texts();
        (DateTime? written, DateInputProblem? found, bool invalid, string focused) = (
            value.Peek(),
            problem.Peek(),
            scene.IsInvalid(0),
            scene.FocusedName()
        );
        _ = scene.App.Keyboard.Type("930a");
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Null(afterEsc);
        Assert.Equal(["1", "3", "2000", "--", "--", "--"], texts);
        Assert.Equal((null, null, false, "Hour"), (written, found, invalid, focused));
        Assert.Equal(new DateTime(2000, 1, 3, 9, 30, 0), value.Peek());
    }

    /// <summary>
    /// Alt+Down, Alt+Up, and F4 open and close the calendar from any segment; Esc closes it without a change and gives the focus back
    /// to the segment; Tab past the grid closes it and the focus goes on past the field (design §13.1, "CalendarDatePicker から導いた
    /// こと").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05; its minutes focused.
    ///
    /// Steps:
    /// - Press F4, F4; Alt+Up, Alt+Up; Alt+Down, Right, Esc; Alt+Down, Tab, reading after each whether the popup is open and, after Esc
    ///   and Tab, the value and the focused node.
    ///
    /// Expected:
    /// - Open, closed, open, closed; after Esc closed, the value kept, the minutes focused; after Tab closed and the box after the
    ///   field focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_OpenAndClose_EscKeeps_TabGoesOn()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value));
        _ = scene.App.Focus(scene.Segment(4));
        var open = new List<bool>();
        foreach (
            (Key key, KeyModifiers modifiers) in new[]
            {
                (Key.F4, KeyModifiers.None),
                (Key.F4, KeyModifiers.None),
                (Key.Up, KeyModifiers.Alt),
                (Key.Up, KeyModifiers.Alt),
            }
        )
        {
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            open.Add(scene.IsOpen());
        }

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        (bool afterEsc, DateTime? kept, string focused) = (scene.IsOpen(), value.Peek(), scene.FocusedName());
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([true, false, true, false], open);
        Assert.Equal((false, Afternoon, "Minute"), (afterEsc, kept, focused));
        Assert.False(scene.IsOpen());
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The focus leaving the fields while the calendar is open reads them, as the focus leaving them reads them, with the calendar's
    /// day still unchosen: an empty time is then found wrong (decided, Issue #2289's comment 8282269502). It holds for Tab past the
    /// grid and for the focus taken from the popup to a node outside the fields (the popup's focus-out). A field of no date and no
    /// value opens at today, which is not selected; a field of a typed date opens at that day, selected (the day the calendar is given,
    /// design §13.1, "開いた時の月").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value, writing to a signal of problems.
    ///
    /// Steps:
    /// - Focus the month; press Alt+Down; read the focused day and whether it is selected; press Esc. Type 01, 03, 2000 over the
    ///   date's segments; press Alt+Down; read the same; focus the box after the field from the code; read the problem, whether the popup is open, and the focus. Clear the problem;
    ///   focus the month; press Alt+Down, then Tab past the grid; read the same.
    ///
    /// Expected:
    /// - Today, January 1, 2000, not selected; then January 3, 2000, selected. After the focus is taken: Unreadable (the time is empty), the popup closed, the box after the field
    ///   focused. After Tab: Unreadable, the field invalid, the popup closed, the box after the field focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FocusLeaving_WithTheCalendarOpen_ReadsTheField()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value, new DateTimeFieldOptions { Problem = problem }));
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        string entry = scene.FocusedName();
        bool entrySelected = scene.FocusedIsSelected();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("01032000");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        (string Name, bool Selected) typed = (scene.FocusedName(), scene.FocusedIsSelected());
        _ = scene.App.Focus(scene.After);
        _ = scene.App.PumpAndSettle();
        (DateInputError? Problem, bool Open, bool After) taken = (
            problem.Peek()?.Kind,
            scene.IsOpen(),
            scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node
        );

        problem.Set(null);
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.StartsWith("1, Saturday, January 1, 2000", entry, StringComparison.Ordinal);
        Assert.False(entrySelected);
        Assert.Equal(("3, Monday, January 3, 2000", true), typed);
        Assert.Equal(((DateInputError?)DateInputError.Unreadable, false, true), taken);
        Assert.Equal((DateInputError.Unreadable, true, false), (problem.Peek()?.Kind, scene.IsInvalid(0), scene.IsOpen()));
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// A press in the field itself while the calendar is open, on its calendar button or on a segment, closes the calendar and reads
    /// nothing: the focus has not left the field (derived from "as on leaving them", Issue #2289's comment 8284296075).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value, writing to a signal of problems.
    ///
    /// Steps:
    /// - Type 01, 03, 2000 over the date's segments; press Alt+Down; press the calendar button; read the problem and whether the popup
    ///   is open. Press Alt+Down; press the year's segment; read the same.
    ///
    /// Expected:
    /// - Both times, no problem and the popup closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressInTheField_ClosesTheCalendar_AndReadsNothing()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value, new DateTimeFieldOptions { Problem = problem }));
        Element button = Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Open calendar"));
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Type("01032000");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(button);
        _ = scene.App.PumpAndSettle();
        (DateInputProblem? Problem, bool Open) onButton = (problem.Peek(), scene.IsOpen());
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Segment(2));
        _ = scene.App.PumpAndSettle();

        Assert.Equal(((DateInputProblem?)null, false), onButton);
        Assert.Equal(((DateInputProblem?)null, false), (problem.Peek(), scene.IsOpen()));
    }

    /// <summary>
    /// A press outside the open calendar closes it alone, taken by the popup as a calendar date picker's press is (what was pressed
    /// does not act), and reads the fields then, though the focus comes back to them (decided, Issue #2289's comment 8284296075); a
    /// text that does not make a date and time is found wrong as on leaving the fields. Esc reads nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05, writing to a signal of problems, with a button beside it that counts its clicks; an effect
    ///   that counts the value's changes.
    ///
    /// Steps:
    /// - Focus the day; type 07; press Alt+Down; press the button; read the value, the changes, the clicks, the popup, and the
    ///   focus. Press the button again; read the clicks. Then focus the minute, press Backspace twice, press Alt+Down, press Esc,
    ///   and read the problem; press Alt+Down and the button; read the problem.
    ///
    /// Expected:
    /// - 2000-01-07 13:05, one change, no click, the popup closed, the year focused (the segment the calendar opened from, where
    ///   the typed day moved the focus); then one click. After Esc no problem; after the
    ///   press, Unreadable.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OutsidePress_ClosesAlone_AndReadsTheField()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        int changes = -1;
        int clicks = 0;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            _ = Effect.Create(() =>
            {
                _ = value.Get();
                changes++;
            });
            return Row(DateTimeField(value, new DateTimeFieldOptions { Problem = problem }), Button("Go", () => clicks++));
        });
        Element go = Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Go"));
        _ = scene.App.Focus(scene.Segment(1));
        _ = scene.App.Keyboard.Type("07");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(go);
        _ = scene.App.PumpAndSettle();
        (DateTime? Value, int Changes, int Clicks, bool Open, string Focused) pressed = (
            value.Peek(),
            changes,
            clicks,
            scene.IsOpen(),
            scene.FocusedName()
        );
        scene.App.Pointer.Click(go);
        _ = scene.App.PumpAndSettle();
        int next = clicks;

        _ = scene.App.Focus(scene.Segment(4));
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        DateInputProblem? afterEsc = problem.Peek();
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(go);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(((DateTime?)new DateTime(2000, 1, 7, 13, 5, 0), 1, 0, false, "Year"), pressed);
        Assert.Equal(1, next);
        Assert.Null(afterEsc);
        Assert.Equal(DateInputError.Unreadable, problem.Peek()?.Kind);
    }

    /// <summary>
    /// The options of the popup reach it (design §13.1, "カレンダーのボタン（行 B12a）", the names decided with Issue #2289): <c>Panel</c>
    /// wraps the calendar, <c>Motion</c> takes the popup in and out, and <c>Calendar</c>'s own options, other than the days to choose,
    /// go to the calendar.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05 whose options give a panel that puts a box named "panel" around the calendar, a fade of 100 ms,
    ///   and a calendar that shows week numbers and starts its weeks on Monday.
    ///
    /// Steps:
    /// - Press the button and settle; read the panel's box, the first weekday header (after the week numbers' header), and whether a week number shows. Press Esc and
    ///   pump 1 frame; read the popups. Settle; read them again.
    ///
    /// Expected:
    /// - The panel's box is there, with the calendar's grid inside it; the week starts on Monday; a week number shows; one popup is
    ///   still leaving after a frame, and none after the fade.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_PanelMotionAndCalendar_ReachThePopup()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        var options = new DateTimeFieldOptions
        {
            Panel = static calendar => Box(calendar).Accessible(new AccessibilityInfo { Role = SemanticsRole.Group, Name = "panel" }),
            Motion = ShowMotion.Fade(TimeSpan.FromMilliseconds(100)),
            Calendar = new CalendarOptions { ShowWeekNumbers = true, FirstDayOfWeek = DayOfWeek.Monday },
        };
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value, options));
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        Element panel = Assert.Single(scene.App.FindByRole(SemanticsRole.Group, "panel"));
        Element grid = Assert.Single(scene.App.FindByRole(SemanticsRole.Grid));
        bool inside = IsInside(scene.App, grid, panel);
        string? firstDay = scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.ColumnHeader)[1]).Name;
        int weekNumbers = scene.App.FindByRole(SemanticsRole.RowHeader).Count;
        _ = scene.App.Keyboard.Press(Key.Escape);
        scene.App.Pump(TimeSpan.FromSeconds(1.0 / 60));
        int leaving = scene.App.Popups.Count;
        _ = scene.App.PumpAndSettle();

        Assert.True(inside);
        Assert.Equal("Monday", firstDay);
        Assert.True(weekNumbers > 0);
        Assert.Equal((1, 0), (leaving, scene.App.Popups.Count));
    }

    private static bool IsInside(HeadlessApp app, Element inner, Element outer)
    {
        for (NodeHandle node = inner.Node; !node.IsNone; node = app.Tree.Nodes.GetRef(node).Parent)
        {
            if (node == outer.Node)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The button takes no focus and is no stop of Tab; to assistive technology it is a button named "Open calendar", expandable,
    /// expanded while its calendar is open; the popup is a group that is not modal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no value.
    ///
    /// Steps:
    /// - Focus the box before the field; press Tab and read the focused name, press Tab again and read whether the box after the
    ///   field has the focus. Read the button; press F4 from the first segment and read the button and the popup.
    ///
    /// Expected:
    /// - Tab reaches the month, the next Tab the box after; the button collapsed and expandable; open, it is expanded and the popup,
    ///   the group "Select date", is not modal.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_ButtonAndPopup()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value));
        _ = scene.App.Focus(scene.Before);
        _ = scene.App.Keyboard.Press(Key.Tab);
        string first = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Tab);
        bool after = scene.App.Tree.MainWindow.Focus.Focused == scene.After.Node;
        AccessibilityNodeInfo closed = scene.App.AccessibilityOf(scene.Button());
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo opened = scene.App.AccessibilityOf(scene.Button());
        AccessibilityNodeInfo popup = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Group, "Select date")));

        Assert.Equal(("Month", true), (first, after));
        Assert.Equal((SemanticsRole.Button, "Open calendar", false), (closed.Role, closed.Name, closed.IsExpanded));
        Assert.True(opened.IsExpanded);
        Assert.Equal(SemanticsStates.None, popup.States & SemanticsStates.Modal);
    }

    /// <summary>
    /// A range has a button on each side, each opening a calendar of one day that changes its own side's date alone; an empty end
    /// opens at the month of the start (the owner's decision 4, Issue #2289, and the author's choice of the month).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range of 2000-03-10 09:00 to no end.
    ///
    /// Steps:
    /// - Count the buttons. Press the end's button; read the focused cell; press Escape. Press the start's button, Right, Enter; read
    ///   the start and the end.
    ///
    /// Expected:
    /// - Two buttons; the end's calendar at March 1, 2000; the start 2000-03-11 09:00 is not written while the end is empty (its
    ///   segments show 3, 11, 2000, 9, 00, AM), and the end stays empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_ButtonOnEachSide_AndAnEmptyEndOpensAtTheStart()
    {
        Signal<DateTime?> start = Signal.Create<DateTime?>(new DateTime(2000, 3, 10, 9, 0, 0));
        Signal<DateTime?> end = Signal.Create<DateTime?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeRangeField(start, end));
        int buttons = scene.App.FindByRole(SemanticsRole.Button, "Open calendar").Count;
        scene.App.Pointer.Click(scene.Button(1));
        _ = scene.App.PumpAndSettle();
        string? entry = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Button(0));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(2, buttons);
        Assert.Contains("March 1, 2000", entry, StringComparison.Ordinal);
        Assert.Equal(["3", "11", "2000", "9", "00", "AM", "mm", "dd", "yyyy", "--", "--", "--"], scene.Texts());
        Assert.Equal((new DateTime(2000, 3, 10, 9, 0, 0), (DateTime?)null), (start.Peek(), end.Peek()));
    }

    /// <summary>
    /// With both sides filled, a day chosen reads the range as Enter does: a start after the end is found wrong and written nowhere,
    /// and a day before the end writes both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A range of 2000-01-05 09:00 to 2000-01-06 10:00, writing to a signal of problems.
    ///
    /// Steps:
    /// - Press the start's button, Right twice, Enter; read the problem and the start. Press the start's button, Left three times,
    ///   Enter.
    ///
    /// Expected:
    /// - The end before the start and the start kept; then, three days back from the 7th the segments show, no problem and the
    ///   range 2000-01-04 09:00 to 2000-01-06 10:00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_BothFilled_ADayChosenReadsTheRange()
    {
        Signal<DateTime?> start = Signal.Create<DateTime?>(new DateTime(2000, 1, 5, 9, 0, 0));
        Signal<DateTime?> end = Signal.Create<DateTime?>(new DateTime(2000, 1, 6, 10, 0, 0));
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => DateTimeRangeField(start, end, new DateTimeFieldOptions { Problem = problem }));
        scene.App.Pointer.Click(scene.Button(0));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (DateInputError? error, DateTime? kept) = (problem.Peek()?.Kind, start.Peek());
        scene.App.Pointer.Click(scene.Button(0));
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.Left);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((DateInputError.EndBeforeStart, new DateTime(2000, 1, 5, 9, 0, 0)), (error, kept));
        Assert.Null(problem.Peek());
        Assert.Equal((new DateTime(2000, 1, 4, 9, 0, 0), new DateTime(2000, 1, 6, 10, 0, 0)), (start.Peek(), end.Peek()));
    }

    /// <summary>
    /// The calendar takes the field's days: a disabled day cannot be chosen and no day past the field's Max is reached, and a
    /// calendar given a
    /// Min, a Max, or a DayDisabled of its own is refused when the field is made (the owner's decision 6, Issue #2289).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of 2000-01-05 13:05 whose Max is 2000-01-07 and which disables the 6th.
    ///
    /// Steps:
    /// - Open the calendar; press Right and Enter (the 6th); read whether it is open and the value. Press Right twice more (toward
    ///   the 8th); read the focused day; press Enter. Then make fields whose Calendar gives each of Min, Max, and DayDisabled.
    ///
    /// Expected:
    /// - After the 6th, still open and the value kept; the two Rights stop at the 7th, and Enter writes 2000-01-07 13:05 and closes;
    ///   each of the three fields throws ArgumentException.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TheFieldsDays_AreTheCalendars()
    {
        Signal<DateTime?> value = Signal.Create<DateTime?>(Afternoon);
        var options = new DateTimeFieldOptions { Max = new DateOnly(2000, 1, 7), DayDisabled = static d => d.Day == 6 };
        await using Scene scene = await Scene.StartAsync(() => DateTimeField(value, options));
        _ = scene.App.Focus(scene.Segment(0));
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (bool sixth, DateTime? keptSixth) = (scene.IsOpen(), value.Peek());
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        string reached = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, Afternoon), (sixth, keptSixth));
        Assert.StartsWith("7, Friday, January 7, 2000", reached, StringComparison.Ordinal);
        Assert.Equal((false, new DateTime(2000, 1, 7, 13, 5, 0)), (scene.IsOpen(), value.Peek()));
        foreach (
            CalendarOptions calendar in new[]
            {
                new CalendarOptions { Min = new DateOnly(2000, 1, 1) },
                new CalendarOptions { Max = new DateOnly(2000, 1, 1) },
                new CalendarOptions { DayDisabled = static _ => false },
            }
        )
        {
            _ = Assert.Throws<ArgumentException>(() =>
                Scope.Run(Scope.Create(() => { }, "throw"), () => DateTimeField(value, new DateTimeFieldOptions { Calendar = calendar }))
            );
        }
    }

    /// <summary>
    /// The button shows by default and not with ShowCalendarButton false (the owner's decision 5, Issue #2289); a time picker's
    /// field, a field of a time alone, has none of its own, only the picker's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field with the defaults, one with ShowCalendarButton false, and a time picker.
    ///
    /// Steps:
    /// - Count the buttons named "Open calendar" in each scene; press F4 on the second field's month.
    ///
    /// Expected:
    /// - 1, 0, 0; F4 opens nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_ShowsByDefault_AndNotForATime()
    {
        int shown;
        await using (Scene scene = await Scene.StartAsync(() => DateTimeField(Signal.Create<DateTime?>(null))))
        {
            shown = scene.App.FindByRole(SemanticsRole.Button, "Open calendar").Count;
        }

        int off;
        bool opened;
        await using (
            Scene scene = await Scene.StartAsync(() =>
                DateTimeField(Signal.Create<DateTime?>(null), new DateTimeFieldOptions { ShowCalendarButton = false })
            )
        )
        {
            off = scene.App.FindByRole(SemanticsRole.Button, "Open calendar").Count;
            _ = scene.App.Focus(scene.Segment(0));
            _ = scene.App.Keyboard.Press(Key.F4);
            _ = scene.App.PumpAndSettle();
            opened = scene.IsOpen();
        }

        int time;
        await using (Scene scene = await Scene.StartAsync(() => TimePicker(Signal.Create<TimeOnly?>(null))))
        {
            time = scene.App.FindByRole(SemanticsRole.Button, "Open calendar").Count;
        }

        Assert.Equal((1, 0, false, 0), (shown, off, opened, time));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element after) => (App, Before, After) = (app, before, after);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        public static async Task<Scene> StartAsync(Func<Element> field)
        {
            Element before = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box()
                        .Width(20)
                        .Height(20)
                        .Focusable()
                        .Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "before" });
                    Element made = field();
                    after = Box().Width(20).Height(20).Focusable().Accessible(new AccessibilityInfo { Role = SemanticsRole.Button, Name = "after" });
                    return Column(before, made, after);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
                    Width = 900,
                    Height = 700,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, after);
        }

        public Element Segment(int index) => App.FindByRole(SemanticsRole.SpinButton)[index];

        public Element Button(int index = 0) => App.FindByRole(SemanticsRole.Button, "Open calendar")[index];

        public string[] Texts() => [.. App.FindByRole(SemanticsRole.SpinButton).Select(s => App.AccessibilityOf(s).Value ?? string.Empty)];

        public bool IsOpen() => App.FindByRole(SemanticsRole.Group, "Select date").Count > 0;

        public bool IsInvalid(int field) => (App.AccessibilityOf(App.FindByRole(SemanticsRole.Group)[field]).States & SemanticsStates.Invalid) != 0;

        public string FocusedName() => App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).Name ?? string.Empty;

        public bool FocusedIsSelected() =>
            (App.AccessibilityOf(new Element(App.Tree, App.Tree.MainWindow.Focus.Focused)).States & SemanticsStates.Selected) != 0;

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
