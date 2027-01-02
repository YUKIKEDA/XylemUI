using System.Globalization;
using System.Runtime.CompilerServices;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The calendar date picker (row B12, design §13.1, "The date and time group", "CalendarDatePicker") in a headless window of the "en"
// locale, whose clock starts on Saturday 2000-01-01 (TestTime.Start), so that the dates from 1900-01-01 to 2100-01-01 can be chosen:
// the field's reading of its text, the problems it reports, the hint, the popup's keys and closings and where the focus goes, the
// range's two fields and its calendar, and the accessibility of the field, the button, and the popup. A focusable box comes before
// the picker and one after it.
public sealed class CalendarDatePickerTests
{
    private static readonly DateOnly Today = new(2000, 1, 1);

    /// <summary>
    /// Enter and the focus leaving the field read its text: a date becomes the value and the text is written again in the short form;
    /// empty text clears the value.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day, none chosen.
    ///
    /// Steps:
    /// - Focus the field, type 01/05/2000, press Enter; read the value, the text, and the focus.
    /// - Select all, type 2/3/2000, press Tab; read the value and the focus.
    /// - Focus the field, select all, press Backspace and Enter; read the value and the text.
    ///
    /// Expected:
    /// - 2000-01-05, "1/5/2000", the field still focused; 2000-02-03, the box after the picker; null and "".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_EnterAndLeaving_ReadTheText()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("01/05/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (DateOnly? entered, string? text, bool stays) = (value.Peek(), scene.Text(), scene.Focused(scene.Field()));
        ReplaceText(scene, "2/3/2000");
        _ = scene.App.Keyboard.Press(Key.Tab);
        (DateOnly? left, bool after) = (value.Peek(), scene.Focused(scene.After));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal((new DateOnly(2000, 1, 5), "1/5/2000", true), (entered, text, stays));
        Assert.Equal((new DateOnly(2000, 2, 3), true), (left, after));
        Assert.Equal((null, string.Empty), (value.Peek(), scene.Text()));
    }

    /// <summary>
    /// Text that is not a date that can be chosen stays as typed, the value does not change, and the picker writes the problem and
    /// marks the field invalid: unreadable text, a date out of the range (a year of two digits is that year, design §4.11, "Reading
    /// the year"), a disabled day, and an empty field when a date is required. A date read then clears both.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day with 2000-01-10 chosen, required, whose calendar disables 2000-01-15, writing to a signal of problems.
    ///
    /// Steps:
    /// - Type each of "abc", "1/14/26", "1/1/2101", "1/15/2000", and "" in the field and press Enter; read the problem, the value,
    ///   the text, and the field's states after each. Then type 1/20/2000 and press Enter.
    ///
    /// Expected:
    /// - Unreadable; out of the range with 0026-01-14; out of the range with 2101-01-01; a disabled day, 2000-01-15; empty, and the
    ///   value null. The texts stay as typed, the value stays 2000-01-10 until the empty field, and the field is invalid and
    ///   required. After 1/20/2000, no problem, the value 2000-01-20, and the field not invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Single_WrongText_StaysAndIsReported()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10));
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        var options = new CalendarDatePickerOptions
        {
            Required = true,
            Problem = problem,
            Calendar = new CalendarOptions { DayDisabled = static d => d == new DateOnly(2000, 1, 15) },
        };
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value, options));
        _ = scene.App.Focus(scene.Field());
        var seen = new List<(DateInputError?, DateOnly?, DateOnly?, string?, SemanticsStates)>();

        foreach (string typed in new[] { "abc", "1/14/26", "1/1/2101", "1/15/2000", string.Empty })
        {
            ReplaceText(scene, typed);
            _ = scene.App.Keyboard.Press(Key.Enter);
            SemanticsStates states = scene.App.AccessibilityOf(scene.Field()).States & (SemanticsStates.Invalid | SemanticsStates.Required);
            seen.Add((problem.Peek()?.Kind, problem.Peek()?.Date, value.Peek(), scene.Text(), states));
        }

        ReplaceText(scene, "1/20/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);

        SemanticsStates wrong = SemanticsStates.Invalid | SemanticsStates.Required;
        var day = new DateOnly(2000, 1, 10);
        Assert.Equal(
            [
                (DateInputError.Unreadable, null, day, "abc", wrong),
                (DateInputError.OutOfRange, new DateOnly(26, 1, 14), day, "1/14/26", wrong),
                (DateInputError.OutOfRange, new DateOnly(2101, 1, 1), day, "1/1/2101", wrong),
                (DateInputError.DisabledDay, new DateOnly(2000, 1, 15), day, "1/15/2000", wrong),
                (DateInputError.Empty, null, null, string.Empty, wrong),
            ],
            seen
        );
        Assert.Equal((null, new DateOnly(2000, 1, 20)), (problem.Peek(), value.Peek()));
        Assert.Equal(SemanticsStates.Required, scene.App.AccessibilityOf(scene.Field()).States & wrong);
    }

    /// <summary>
    /// A value the app writes shows in the field in the short form and clears what the last reading found wrong; the empty field's
    /// hint is the short date's pattern with the letters of each field, in the locale's order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day, none chosen, writing to a signal of problems, in "en"; another in "ja".
    ///
    /// Steps:
    /// - Read the field's hint; type "x" and press Enter; write 2000-03-04 to the value; read the text and the problem.
    /// - Read the hint of the picker in "ja".
    ///
    /// Expected:
    /// - "mm/dd/yyyy" (en's M/d/y); "3/4/2000" and no problem; "yyyy/mm/dd" (ja's y/M/d).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ValueAndHint_ShowInTheField()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        string? jaHint;
        await using (Scene ja = await Scene.StartAsync(() => CalendarDatePicker(Signal.Create<DateOnly?>(null)), CldrLocales.Ja))
        {
            jaHint = ja.Hint();
        }

        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value, new CalendarDatePickerOptions { Problem = problem }));
        string? hint = scene.Hint();
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.Keyboard.Press(Key.Enter);
        DateInputError? typed = problem.Peek()?.Kind;
        value.Set(new DateOnly(2000, 3, 4));
        _ = scene.App.PumpAndSettle();

        Assert.Equal("mm/dd/yyyy", hint);
        Assert.Equal(DateInputError.Unreadable, typed);
        Assert.Equal(("3/4/2000", null), (scene.Text(), problem.Peek()));
        Assert.Equal("yyyy/mm/dd", jaHint);
    }

    /// <summary>
    /// Alt+Down opens the calendar, whose grid takes the focus on the day chosen; the arrows move it, and Enter chooses the day,
    /// closes the popup, and gives the focus back to the field, which shows the day. The text typed is read before the popup opens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day, none chosen.
    ///
    /// Steps:
    /// - Focus the field, type 1/10/2000, press Alt+Down; read the popup, the button's expanded state, and the focused day.
    /// - Press Right and Enter; read the popup, the value, the text, the focus, and the button's expanded state.
    ///
    /// Expected:
    /// - One open group "Select date" and no dialog, in which Narrator would read on past the chosen day (Issue #2408); the button
    ///   expanded, 2000-01-10 focused (the typed day, read before opening).
    /// - No group "Select date", 2000-01-11, "1/11/2000", the field focused, the button collapsed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltDown_OpensOnTheDay_AndEnterChoosesAndCloses()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("1/10/2000");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        IReadOnlyList<Element> popups = scene.App.FindByRole(SemanticsRole.Group, "Select date");
        int dialogs = scene.App.FindByRole(SemanticsRole.Dialog).Count;
        bool? expanded = scene.App.AccessibilityOf(scene.Button()).IsExpanded;
        string? focused = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Single(popups);
        Assert.Equal(0, dialogs);
        Assert.True(expanded);
        Assert.StartsWith("10, Monday, January 10, 2000", focused, StringComparison.Ordinal);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Group, "Select date"));
        Assert.Equal((new DateOnly(2000, 1, 11), "1/11/2000"), (value.Peek(), scene.Text()));
        Assert.True(scene.Focused(scene.Field()));
        Assert.False(scene.App.AccessibilityOf(scene.Button()).IsExpanded);
    }

    /// <summary>
    /// Esc, Alt+Up, and F4 close the open calendar and give the focus back to the field with the value kept; F4 also opens it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day with 2000-01-10 chosen, its field focused.
    ///
    /// Steps:
    /// - Press F4, then Esc; F4, then Alt+Up; F4, then F4; read whether the popup was open after each opening and closed after each
    ///   closing, and the focus after each closing.
    ///
    /// Expected:
    /// - Open three times and closed three times, the field focused each time, the value still 2000-01-10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EscAltUpAndF4_CloseAndFocusTheField()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10));
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        _ = scene.App.Focus(scene.Field());
        var seen = new List<(bool, bool, bool)>();

        foreach (
            (Key key, KeyModifiers modifiers) in new[] { (Key.Escape, KeyModifiers.None), (Key.Up, KeyModifiers.Alt), (Key.F4, KeyModifiers.None) }
        )
        {
            _ = scene.App.Keyboard.Press(Key.F4);
            _ = scene.App.PumpAndSettle();
            bool open = scene.IsOpen();
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            seen.Add((open, scene.IsOpen(), scene.Focused(scene.Field())));
        }

        Assert.Equal([(true, false, true), (true, false, true), (true, false, true)], seen);
        Assert.Equal(new DateOnly(2000, 1, 10), value.Peek());
    }

    /// <summary>
    /// A press of the button opens the calendar from wherever the focus was, and the popup then gives the focus back to the field; a
    /// press of the button while it is open closes it; a press outside closes it and stops there, so that the focus goes back to the
    /// field (design §13.1, "開閉"; Avalonia's popup consumes it, Popup.cs lines 101 and 102).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day, none chosen, the box before it focused.
    ///
    /// Steps:
    /// - Click the button; read the popup and the focused cell's role; press Esc; read the focus.
    /// - Click the button twice; read the popup.
    /// - Click the button, then the box before the picker (the popup below the picker covers the box after it); read the popup and
    ///   the focus.
    ///
    /// Expected:
    /// - Open, a grid cell focused (today); the field focused after Esc; closed after the second click; closed, the field focused,
    ///   and the box before the picker not clicked.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Presses_OpenAndClose()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        _ = scene.App.Focus(scene.Before);

        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        (bool opened, SemanticsRole role) = (scene.IsOpen(), scene.App.AccessibilityOf(scene.FocusedElement()).Role);
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        bool field = scene.Focused(scene.Field());
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        bool toggled = scene.IsOpen();
        scene.App.Pointer.Click(scene.Button());
        _ = scene.App.PumpAndSettle();
        scene.App.Pointer.Click(scene.Before);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, SemanticsRole.GridCell), (opened, role));
        Assert.True(field);
        Assert.Equal((false, false, true, 0), (toggled, scene.IsOpen(), scene.Focused(scene.Field()), scene.BeforeClicks));
    }

    /// <summary>
    /// Tab moves through the popup; past the grid, its last stop, it closes the popup and the focus goes on past the field; Shift+Tab
    /// before the head's first button closes it and gives the focus back to the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day with 2000-01-10 chosen, opened with Alt+Down from its field.
    ///
    /// Steps:
    /// - Press Tab; read the popup and the focus. Open it again, press Shift+Tab until the popup closes (at most 4); read the focus.
    ///
    /// Expected:
    /// - Closed, the box after the picker focused; closed, the field focused, after the three buttons of the head were passed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_PastTheEnds_ClosesThePopup()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10));
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        (bool open, bool after) = (scene.IsOpen(), scene.Focused(scene.After));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        int presses = 0;
        while (scene.IsOpen() && presses < 4)
        {
            _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
            _ = scene.App.PumpAndSettle();
            presses++;
        }

        Assert.Equal((false, true), (open, after));
        Assert.Equal((false, 4), (scene.IsOpen(), presses));
        Assert.True(scene.Focused(scene.Field()));
    }

    /// <summary>
    /// The open calendar also closes, with the value kept, when another popup or a modal dialog opens, when the window stops being the
    /// active one, when an ancestor of the picker scrolls, and when the focus leaves the popup and the field without a press, which
    /// then keeps the focus where it went (design §13.1, "開閉", PR #1003's question 25; §7.3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-10 in a scrolled box 100 high whose content is taller; after it, a box that opens a popup and one that
    ///   opens a modal dialog with a focusable box.
    ///
    /// Steps:
    /// - Before each way, focus the field, press F4, and press Right; read whether the popup is open. Then: open the other popup (and
    ///   close it); open the modal dialog (and close it); make the window inactive (and active again); scroll the box by 10; move the
    ///   focus to the box after. Read the popup and the value after each.
    ///
    /// Expected:
    /// - Open before and closed after each way, the value 2000-01-10; the box after the picker focused at the end.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OtherWays_CloseThePopup_AndKeepTheValue()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10));
        Signal<bool> other = Signal.Create(false);
        Signal<bool> modal = Signal.Create(false);
        Element scroller = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Column(
                scroller = Box(Column(CalendarDatePicker(value), Box().Width(20).Height(400))).Height(100).Overflow(Overflow.Scroll, Overflow.Scroll),
                Box().Width(20).Height(20).Popup(other, static () => Box().Width(50).Height(20)),
                Box().Width(20).Height(20).Popup(modal, static () => Box().Width(50).Height(20).Focusable(), new PopupOptions { IsModal = true })
            )
        );
        List<(string Way, bool Opened, bool Open, DateOnly? Value)> seen = [];
        void Close(string way, Action close, Action? undo = null)
        {
            _ = scene.App.Focus(scene.Field());
            _ = scene.App.Keyboard.Press(Key.F4);
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Keyboard.Press(Key.Right);
            _ = scene.App.PumpAndSettle();
            bool opened = scene.IsOpen();
            close();
            _ = scene.App.PumpAndSettle();
            bool open = scene.App.FindByRole(SemanticsRole.Group, "Select date").Count > 0;
            seen.Add((way, opened, open, value.Peek()));
            undo?.Invoke();
            _ = scene.App.PumpAndSettle();
        }

        Close("popup", () => other.Set(true), () => other.Set(false));
        Close("modal", () => modal.Set(true), () => modal.Set(false));
        Close("inactive", () => scene.App.SetActive(false), () => scene.App.SetActive(true));
        Close("scroll", () => scene.App.Tree.ScrollStateFor(scroller.Node).SetOffset(new System.Numerics.Vector2(0, 10)));
        Close("focus", () => scene.App.Focus(scene.After));

        DateOnly kept = new(2000, 1, 10);
        Assert.Equal(
            [
                ("popup", true, false, kept),
                ("modal", true, false, kept),
                ("inactive", true, false, kept),
                ("scroll", true, false, kept),
                ("focus", true, false, kept),
            ],
            seen
        );
        Assert.True(scene.Focused(scene.After));
    }

    /// <summary>
    /// A value the app writes while the popup is open leaves it open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day, none chosen, opened with F4 from its field.
    ///
    /// Steps:
    /// - Write 2000-01-20 to the value; read the popup and the text.
    ///
    /// Expected:
    /// - Still open; "1/20/2000".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppValue_LeavesThePopupOpen()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();

        value.Set(new DateOnly(2000, 1, 20));
        _ = scene.App.PumpAndSettle();

        Assert.True(scene.IsOpen());
        Assert.Equal("1/20/2000", scene.Text());
    }

    /// <summary>
    /// Assistive technology reads the field as an edit, the button as an expandable button named to open the calendar, and the popup
    /// as a group that is not modal, named to choose a date.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day, none chosen, its field focused.
    ///
    /// Steps:
    /// - Read the field's role and the button's role, name, and states; press F4 and read the popup's states.
    ///
    /// Expected:
    /// - Edit; Button "Open calendar", expandable and collapsed; the popup, the group "Select date", not modal.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Accessibility_FieldButtonAndPopup()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        AccessibilityNodeInfo field = scene.App.AccessibilityOf(scene.Field());
        AccessibilityNodeInfo button = scene.App.AccessibilityOf(scene.Button());
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo popup = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Group, "Select date")));

        Assert.Equal(SemanticsRole.Edit, field.Role);
        Assert.Equal((SemanticsRole.Button, "Open calendar", false), (button.Role, button.Name, button.IsExpanded));
        Assert.Equal(SemanticsStates.None, popup.States & SemanticsStates.Modal);
    }

    /// <summary>
    /// A range is typed in two fields named for its start and its end, read together on Enter and when the focus leaves both: an end
    /// before the start, a disabled day between the two, and an empty side are reported and change nothing; moving between the two
    /// fields reads nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, whose calendar disables 2000-01-15, writing to a signal of problems.
    ///
    /// Steps:
    /// - Read the two fields' names. Type 1/10/2000 in the start, press Tab; read the problem. Type 1/5/2000 in the end and press
    ///   Enter; read the problem, the value, and the two fields' invalid states. Type 1/20/2000 in the end and press Enter; then
    ///   1/12/2000; then empty the end and press Enter.
    ///
    /// Expected:
    /// - "Start Date" and "End Date"; no problem after Tab; the end before the start, the value null, only the end invalid; a
    ///   disabled day, 2000-01-15; the range 2000-01-10 to 2000-01-12 and no problem; unreadable, only the end invalid, the range
    ///   kept.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_TwoFields_ReadTogether()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        var options = new CalendarDatePickerOptions
        {
            Problem = problem,
            Calendar = new CalendarOptions { DayDisabled = static d => d == new DateOnly(2000, 1, 15) },
        };
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value, options));
        (string? startName, string? endName) = (scene.App.AccessibilityOf(scene.Field()).Name, scene.App.AccessibilityOf(scene.Field(1)).Name);

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("1/10/2000");
        _ = scene.App.Keyboard.Press(Key.Tab);
        DateInputProblem? moved = problem.Peek();
        _ = scene.App.Keyboard.Type("1/5/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (DateInputError? before, DateRange? none) = (problem.Peek()?.Kind, value.Peek());
        (bool startInvalid, bool endInvalid) = (scene.IsInvalid(scene.Field()), scene.IsInvalid(scene.Field(1)));
        ReplaceText(scene, "1/20/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        DateInputProblem? disabled = problem.Peek();
        ReplaceText(scene, "1/12/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        (DateRange? range, DateInputProblem? fine) = (value.Peek(), problem.Peek());
        ReplaceText(scene, string.Empty);
        _ = scene.App.Keyboard.Press(Key.Enter);

        Assert.Equal(("Start Date", "End Date"), (startName, endName));
        Assert.Null(moved);
        Assert.Equal((DateInputError.EndBeforeStart, (DateRange?)null, false, true), (before, none, startInvalid, endInvalid));
        Assert.Equal((DateInputError.DisabledDay, new DateOnly(2000, 1, 15)), (disabled?.Kind, disabled?.Date));
        Assert.Equal((new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)), null), (range, fine));
        Assert.Equal(DateInputError.Unreadable, problem.Peek()?.Kind);
        Assert.Equal((false, true), (scene.IsInvalid(scene.Field()), scene.IsInvalid(scene.Field(1))));
        Assert.Equal(range, value.Peek());
    }

    /// <summary>
    /// The calendar of a range closes when the range's end is chosen, not at its start, and the end field is empty while it waits
    /// for the end; Esc after the start keeps the range of that day alone, which the end field then shows (design §13.1, "欄", PR
    /// #1003's question 6, Issue #1002's comment 7668805612).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, opened with F4 from its start field.
    ///
    /// Steps:
    /// - Press Enter on today, read the popup and the fields' texts; press Right twice and Enter; read the popup, the value, and the
    ///   fields' texts.
    /// - Open it again, press Down and Enter, read the fields' texts; press Esc; read the popup, the value, and the fields' texts.
    ///
    /// Expected:
    /// - Open after the start, "1/1/2000" and ""; closed after the end, 2000-01-01 to 2000-01-03, "1/1/2000" and "1/3/2000".
    /// - "1/8/2000" and "" while it waits; closed, 2000-01-08 to 2000-01-08, "1/8/2000" in both.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_Calendar_ClosesAtTheEnd()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (bool afterStart, string? startText, string? waitingEnd) = (scene.IsOpen(), scene.Text(), scene.Text(1));
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (bool afterEnd, DateRange? chosen, string? start, string? end) = (scene.IsOpen(), value.Peek(), scene.Text(), scene.Text(1));
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (string? secondStart, string? secondEnd) = (scene.Text(), scene.Text(1));
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, "1/1/2000", string.Empty), (afterStart, startText, waitingEnd));
        Assert.Equal(("1/8/2000", string.Empty), (secondStart, secondEnd));
        Assert.Equal(("1/8/2000", "1/8/2000"), (scene.Text(), scene.Text(1)));
        Assert.Equal((false, new DateRange(Today, new DateOnly(2000, 1, 3)), "1/1/2000", "1/3/2000"), (afterEnd, chosen, start, end));
        Assert.False(scene.IsOpen());
        Assert.Equal(new DateRange(new DateOnly(2000, 1, 8), new DateOnly(2000, 1, 8)), value.Peek());
    }

    /// <summary>
    /// A range that cannot be typed in, closed while it waits for the end, keeps nothing of the wait: a value written later clears
    /// what a reading found wrong, as it does after any other close (design §13.1, "欄").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required picker of a range that cannot be typed in, none chosen, writing to a signal of problems.
    ///
    /// Steps:
    /// - Click the field, press Enter on today, and set the value to none while the calendar waits for the end; press Esc, then Tab;
    ///   read the field's invalid state and the problem.
    /// - Set the value to 2000-01-02 to 2000-01-05; read the field's invalid state and the problem.
    ///
    /// Expected:
    /// - Invalid, Empty after Tab; neither after the value is written.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_WithoutTextInput_ClosedWhileWaiting_ClearsTheProblemOnTheNextValue()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        var options = new CalendarDatePickerOptions
        {
            AllowTextInput = false,
            Required = true,
            Problem = problem,
        };
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value, options));
        scene.App.Pointer.Click(scene.Field());
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        value.Set(null);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        (bool invalid, DateInputError? kind) = (scene.IsInvalid(scene.Field()), problem.Peek()?.Kind);

        value.Set(new DateRange(new DateOnly(2000, 1, 2), new DateOnly(2000, 1, 5)));
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, DateInputError.Empty), (invalid, kind));
        Assert.Equal((false, (DateInputProblem?)null), (scene.IsInvalid(scene.Field()), problem.Peek()));
    }

    /// <summary>
    /// A range whose start is typed and whose end field is empty opens the calendar on the range of the start alone, waiting for
    /// the end: the end field stays empty and is not invalid, and the press of the end closes the popup with the range. Esc keeps
    /// the range of the start alone and shows it in both fields (design §13.1, "欄", Issue #1002's comment 7667212471).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, writing to a signal of problems; its start field focused.
    ///
    /// Steps:
    /// - Type 1/10/2000 and press Alt+Down; read the popup, the value, the end's text, both fields' invalid states, the problem, and
    ///   the focused day. Press Right twice and Enter; read the popup, the value, and the texts.
    /// - Empty the end field, type 1/20/2000 over the start, press Alt+Down, then Esc; read the popup, the value, the texts, and the
    ///   end's invalid state.
    ///
    /// Expected:
    /// - Open, 2000-01-10 to 2000-01-10, the end "", neither invalid, no problem, 2000-01-10 focused; closed, 2000-01-10 to
    ///   2000-01-12, "1/10/2000" and "1/12/2000".
    /// - Closed, 2000-01-20 to 2000-01-20, "1/20/2000" in both, the end not invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_StartTypedAlone_OpensWaitingForTheEnd()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value, new CalendarDatePickerOptions { Problem = problem }));
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Keyboard.Type("1/10/2000");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        (bool open, DateRange? waiting, string? emptyEnd) = (scene.IsOpen(), value.Peek(), scene.Text(1));
        (bool startInvalid, bool endInvalid, DateInputProblem? none) = (
            scene.IsInvalid(scene.Field()),
            scene.IsInvalid(scene.Field(1)),
            problem.Peek()
        );
        string? focused = scene.FocusedName();
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Right);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (bool closed, DateRange? chosen, string? start, string? end) = (scene.IsOpen(), value.Peek(), scene.Text(), scene.Text(1));
        _ = scene.App.Focus(scene.Field(1));
        ReplaceText(scene, string.Empty);
        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, "1/20/2000");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 10)), string.Empty), (open, waiting, emptyEnd));
        Assert.Equal((false, false, (DateInputProblem?)null), (startInvalid, endInvalid, none));
        Assert.Contains("January 10, 2000", focused, StringComparison.Ordinal);
        Assert.Equal(
            (false, new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12)), "1/10/2000", "1/12/2000"),
            (closed, chosen, start, end)
        );
        Assert.Equal(
            (false, new DateRange(new DateOnly(2000, 1, 20), new DateOnly(2000, 1, 20)), "1/20/2000", "1/20/2000", false),
            (scene.IsOpen(), value.Peek(), scene.Text(), scene.Text(1), scene.IsInvalid(scene.Field(1)))
        );
    }

    /// <summary>
    /// A start typed alone that cannot be read is reported on the start field only when the calendar opens, and the value stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, writing to a signal of problems; its start field focused.
    ///
    /// Steps:
    /// - Type "x" and press Alt+Down; read the popup, the problem, both fields' invalid states, and the value.
    ///
    /// Expected:
    /// - Open; unreadable; the start invalid and the end not; null.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_UnreadableStartAlone_MarksTheStartOnly()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value, new CalendarDatePickerOptions { Problem = problem }));
        _ = scene.App.Focus(scene.Field());

        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();

        Assert.True(scene.IsOpen());
        Assert.Equal(DateInputError.Unreadable, problem.Peek()?.Kind);
        Assert.Equal((true, false), (scene.IsInvalid(scene.Field()), scene.IsInvalid(scene.Field(1))));
        Assert.Null(value.Peek());
    }

    /// <summary>
    /// In a range's popup, Tab from the grid closes the popup and moves the focus past the end field, as past a single field: the
    /// popup was opened from the start field, and Tab does not stop at the end (design §13.1, "格子の後の Tab は閉じて欄の後ろへ").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, opened with F4 from its start field, today's cell focused.
    ///
    /// Steps:
    /// - Press Tab; read the popup and the focus.
    ///
    /// Expected:
    /// - Closed; the box after the picker focused, not the end field.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_TabFromTheGrid_GoesPastTheEndField()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();
        string? entry = scene.FocusedName();

        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();

        Assert.Contains("January 1, 2000", entry, StringComparison.Ordinal);
        Assert.Equal((false, true, false), (scene.IsOpen(), scene.Focused(scene.After), scene.Focused(scene.Field(1))));
    }

    /// <summary>
    /// Shift with an arrow reaches the range and leaves the popup open, since it is not a choice that closes it; Shift with Enter
    /// ends the range and closes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, opened with F4 from its start field.
    ///
    /// Steps:
    /// - Press Enter on today; Shift+Right twice, read the popup, the value, and the end field's text; Shift+Down, read the popup
    ///   and the value; Shift+Enter, read them.
    ///
    /// Expected:
    /// - Open with 2000-01-01 to 2000-01-03 and "1/3/2000" in the end field (the wait for the end is over); open with 2000-01-01
    ///   to 2000-01-10; closed with 2000-01-01 to 2000-01-10.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_ShiftArrows_LeaveThePopupOpen()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        await using Scene scene = await Scene.StartAsync(() => CalendarDatePicker(value));
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Press(Key.F4);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = scene.App.Keyboard.Press(Key.Right, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        (bool, DateRange?) arrows = (scene.IsOpen(), value.Peek());
        string? reachedEnd = scene.Text(1);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        (bool, DateRange?) down = (scene.IsOpen(), value.Peek());
        _ = scene.App.Keyboard.Press(Key.Enter, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((true, (DateRange?)new DateRange(Today, new DateOnly(2000, 1, 3))), arrows);
        Assert.Equal("1/3/2000", reachedEnd);
        Assert.Equal((true, (DateRange?)new DateRange(Today, new DateOnly(2000, 1, 10))), down);
        Assert.Equal((false, (DateRange?)new DateRange(Today, new DateOnly(2000, 1, 10))), (scene.IsOpen(), value.Peek()));
    }

    /// <summary>
    /// Without text input, a range shows in one read-only field in the locale's form of a range, a press on the field opens the
    /// calendar, and a required empty value is reported when the focus leaves it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range from 2000-01-02 to 2000-01-05 that cannot be typed in; another of none, required, writing to a signal of
    ///   problems.
    ///
    /// Steps:
    /// - Read the field's text and its read-only state; type "x"; click the field and read the popup.
    /// - Focus the second picker's field and press Tab; read the problem.
    ///
    /// Expected:
    /// - "1/2/2000 – 1/5/2000" (with thin spaces around the dash), read-only, the text unchanged; open; empty.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Range_WithoutTextInput_ShowsTheRangeAndOpensOnPress()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(new DateRange(new DateOnly(2000, 1, 2), new DateOnly(2000, 1, 5)));
        Signal<DateInputProblem?> problem = Signal.Create<DateInputProblem?>(null);
        Element second = default;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            Element first = CalendarDatePicker(value, new CalendarDatePickerOptions { AllowTextInput = false });
            second = CalendarDatePicker(
                Signal.Create<DateRange?>(null),
                new CalendarDatePickerOptions
                {
                    AllowTextInput = false,
                    Required = true,
                    Problem = problem,
                }
            );
            return Column(first, second);
        });
        string? text = scene.Text();
        bool readOnly = (scene.App.Tree.PartAccessibilityOf(scene.Field().Node)!.PartStates & AccessibilityStates.ReadOnly) != 0;
        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("x");
        string? typed = scene.Text();
        scene.App.Pointer.Click(scene.Field());
        _ = scene.App.PumpAndSettle();
        bool open = scene.IsOpen();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Press(Key.Tab);

        Assert.Equal(("1/2/2000 – 1/5/2000", true), (text, readOnly));
        Assert.Equal(text, typed);
        Assert.True(open);
        Assert.Equal(DateInputError.Empty, problem.Peek()?.Kind);
    }

    /// <summary>
    /// In a form field, the picker relates the form field to its text field and reports the text of each problem, which the form
    /// field shows as the field's error message (design §13.1, "行 B9 の `Field` との結び方", "誤り"): the strings of the window's
    /// locale, a date out of the range and the range's ends with a year of four digits; the form field's Required makes an empty
    /// field a problem.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day with 2000-01-10 chosen, not required itself, whose calendar disables 2000-01-15, in a required form field
    ///   labelled "Due".
    ///
    /// Steps:
    /// - Type each of "abc", "1/14/26", "1/15/2000", and "" in the field and press Enter; read the form field's message, and the
    ///   field's states and error message after each. Then type 1/20/2000 and press Enter.
    ///
    /// Expected:
    /// - The field is labelled by "Due" and required throughout.
    /// - "Invalid format."; "1/14/0026 is outside the range 1/1/1900 to 1/1/2100."; "This date can't be chosen."; "This field is
    ///   required."; each time the field invalid with the message as its error message.
    /// - After 1/20/2000, no message and the field not invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheFieldIsRelated_AndTheProblemsAreText()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10));
        FieldParts parts = default;
        var options = new CalendarDatePickerOptions { Calendar = new CalendarOptions { DayDisabled = static d => d == new DateOnly(2000, 1, 15) } };
        await using Scene scene = await Scene.StartAsync(() =>
            Field(Elements.Text("Due"), () => CalendarDatePicker(value, options), new FieldOptions { Required = true, Layout = p => Laid(parts = p) })
        );
        _ = scene.App.Focus(scene.Field());
        var seen = new List<(string?, bool, bool)>();

        foreach (string typed in new[] { "abc", "1/14/26", "1/15/2000", string.Empty })
        {
            ReplaceText(scene, typed);
            _ = scene.App.Keyboard.Press(Key.Enter);
            _ = scene.App.PumpAndSettle();
            AccessibilityNodeInfo field = scene.App.AccessibilityOf(scene.Field());
            seen.Add((Message(scene, parts), field.States.HasFlag(SemanticsStates.Invalid), field.ErrorMessage.Equals(parts.Message!.Value)));
        }

        AccessibilityNodeInfo wrong = scene.App.AccessibilityOf(scene.Field());
        ReplaceText(scene, "1/20/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        AccessibilityNodeInfo right = scene.App.AccessibilityOf(scene.Field());

        Assert.Equal([parts.Label!.Value], wrong.LabelledBy);
        Assert.True(wrong.States.HasFlag(SemanticsStates.Required));
        Assert.Equal(
            [
                ("Invalid format.", true, true),
                ("1/14/0026 is outside the range 1/1/1900 to 1/1/2100.", true, true),
                ("This date can't be chosen.", true, true),
                ("This field is required.", true, true),
            ],
            seen
        );
        Assert.Equal(
            (string.Empty, false, true),
            (Message(scene, parts), right.States.HasFlag(SemanticsStates.Invalid), right.States.HasFlag(SemanticsStates.Required))
        );
    }

    /// <summary>
    /// The text of a problem follows the window's locale, and an app's <see cref="CalendarDatePickerOptions.Message"/> takes its
    /// place (design §13.1, "誤り").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - In "ja": a picker of one day in a form field, and a second whose options write the problem's kind as its text.
    ///
    /// Steps:
    /// - Type 26/1/14 in the first and press Enter; type x in the second and press Enter; read both form fields' messages.
    ///
    /// Expected:
    /// - "0026/1/14 は範囲（1900/1/1〜2100/1/1）の外です。" (ja's y/M/d with four digits of the year) and "Bad Unreadable".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheTextFollowsTheLocale_AndTheAppsMessage()
    {
        FieldParts first = default;
        FieldParts second = default;
        var bad = new CalendarDatePickerOptions { Message = static p => "Bad " + p.Kind };
        await using Scene scene = await Scene.StartAsync(
            () =>
                Column(
                    Field(default, () => CalendarDatePicker(Signal.Create<DateOnly?>(null)), new FieldOptions { Layout = p => Laid(first = p) }),
                    Field(default, () => CalendarDatePicker(Signal.Create<DateOnly?>(null), bad), new FieldOptions { Layout = p => Laid(second = p) })
                ),
            CldrLocales.Ja
        );

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("26/1/14");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Type("x");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("0026/1/14 は範囲（1900/1/1〜2100/1/1）の外です。", "Bad Unreadable"), (Message(scene, first), Message(scene, second)));
    }

    /// <summary>
    /// A range's two fields are one group in a form field, which the form field's label names and its error marks; the field the
    /// problem is in is marked too (question 4 of the hookup to row B9).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, in a form field labelled "Stay".
    ///
    /// Steps:
    /// - Type 1/5/2000 in the start and 1/3/2000 in the end, press Enter; read the row that holds the two fields, the
    ///   two fields, and the message.
    ///
    /// Expected:
    /// - The row a group labelled by "Stay", invalid, with the message as its error message; "The end is before the start."; the end invalid and the
    ///   start not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_ARangeIsOneGroup()
    {
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(
                Elements.Text("Stay"),
                () => CalendarDatePicker(Signal.Create<DateRange?>(null)),
                new FieldOptions { Layout = p => Laid(parts = p) }
            )
        );

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("1/5/2000");
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Type("1/3/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        Element row = new(scene.App.Tree, scene.App.Tree.Nodes.GetRef(scene.Field().Node).Parent);
        Assert.True(row.Node == scene.App.Tree.Nodes.GetRef(scene.Field(1).Node).Parent);
        AccessibilityNodeInfo group = scene.App.AccessibilityOf(row);

        Assert.Equal(SemanticsRole.Group, group.Role);
        Assert.Equal([parts.Label!.Value], group.LabelledBy);
        Assert.True(group.States.HasFlag(SemanticsStates.Invalid));
        Assert.Equal(parts.Message!.Value, group.ErrorMessage);
        Assert.Equal("The end is before the start.", Message(scene, parts));
        Assert.Equal((false, true), (scene.IsInvalid(scene.Field()), scene.IsInvalid(scene.Field(1))));
    }

    /// <summary>
    /// Outside a form, Enter in the picker reads its text first, and then runs the form field's validation once, whose rule sees the
    /// value read (question 5 of the hookup to row B9; Issue #1280).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day, none chosen, in a form field whose validation refuses 2000-01-05 and keeps each value its rule sees.
    ///
    /// Steps:
    /// - Type 1/5/2000 and press Enter; read the values seen, the value, and the message.
    ///
    /// Expected:
    /// - 2000-01-05 seen once; 2000-01-05 and "Taken".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_EnterReadsThenValidates()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        var seen = new List<DateOnly?>();
        var validation = new FieldValidation<DateOnly?>(value, v =>
        {
            seen.Add(v);
            return v == new DateOnly(2000, 1, 5) ? "Taken" : null;
        });
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(Elements.Text("Due"), () => CalendarDatePicker(value), new FieldOptions { Validation = validation, Layout = p => Laid(parts = p) })
        );

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("1/5/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new DateOnly(2000, 1, 5)], seen);
        Assert.Equal((new DateOnly(2000, 1, 5), "Taken"), (value.Peek(), Message(scene, parts)));
    }

    /// <summary>
    /// With a validation that runs when the focus leaves, the picker reads its text first, on the text field the form field relates
    /// to, and the form field's validation then runs once, on the value read (design §13.1, "フォーカスが離れた時と Enter の順";
    /// Issue #1280; review of PR #1274, points 1 and 2, and of PR #1295, B1). The focus leaving makes the validation run at each
    /// change after it, though it found no error.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day with 2000-01-10 chosen, in a form field whose validation runs when the focus leaves, refuses 2000-01-05
    ///   with "Taken", and keeps each value its rule sees.
    ///
    /// Steps:
    /// - Type 1/6/2000 over the text and move the focus to the box after the picker; read the values seen and the message.
    /// - Write 2000-01-05 to the value; read them again.
    /// - Type 1/8/2000 over the text in the field and move the focus out again; read them again.
    ///
    /// Expected:
    /// - 2000-01-06 seen once; no message.
    /// - 2000-01-05 seen once; "Taken".
    /// - 2000-01-08 seen once; no message, and the value 2000-01-08.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheFocusLeaving_ValidatesTheValueRead()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10));
        var seen = new List<DateOnly?>();
        var validation = new FieldValidation<DateOnly?>(
            value,
            v =>
            {
                seen.Add(v);
                return v == new DateOnly(2000, 1, 5) ? "Taken" : null;
            },
            ValidationTiming.OnBlur
        );
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(Elements.Text("Due"), () => CalendarDatePicker(value), new FieldOptions { Validation = validation, Layout = p => Laid(parts = p) })
        );
        var steps = new List<(DateOnly?[] Seen, string? Message)>();
        void Step()
        {
            _ = scene.App.PumpAndSettle();
            steps.Add(([.. seen], Message(scene, parts)));
            seen.Clear();
        }

        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, "1/6/2000");
        _ = scene.App.Focus(scene.After);
        Step();
        value.Set(new DateOnly(2000, 1, 5));
        Step();
        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, "1/8/2000");
        _ = scene.App.Focus(scene.After);
        Step();

        Assert.Equal(
            [
                [new DateOnly(2000, 1, 6)],
                [new DateOnly(2000, 1, 5)],
                [new DateOnly(2000, 1, 8)],
            ],
            steps.Select(s => s.Seen)
        );
        Assert.Equal([string.Empty, "Taken", string.Empty], steps.Select(s => s.Message));
        Assert.Equal(new DateOnly(2000, 1, 8), value.Peek());
    }

    /// <summary>
    /// With a validation that runs when the focus leaves, a range's two fields are read first, on the row the form field relates to,
    /// and the form field's validation then runs once, on the range read; moving between the two fields runs nothing (design §13.1,
    /// "フォーカスが離れた時と Enter の順"; review of PR #1295, B6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, in a form field whose validation runs when the focus leaves and keeps each value its rule
    ///   sees.
    ///
    /// Steps:
    /// - Type 1/10/2000 in the start, move to the end, type 1/12/2000, and move the focus to the box after the picker; read the
    ///   values seen.
    ///
    /// Expected:
    /// - 2000-01-10 to 2000-01-12 seen once.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheFocusLeavingARange_ValidatesTheRangeRead()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        var seen = new List<DateRange?>();
        var validation = new FieldValidation<DateRange?>(
            value,
            v =>
            {
                seen.Add(v);
                return null;
            },
            ValidationTiming.OnBlur
        );
        await using Scene scene = await Scene.StartAsync(() =>
            Field(Elements.Text("Stay"), () => CalendarDatePicker(value), new FieldOptions { Validation = validation })
        );

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("1/10/2000");
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Type("1/12/2000");
        _ = scene.App.Focus(scene.After);
        _ = scene.App.PumpAndSettle();

        Assert.Equal([new DateRange(new DateOnly(2000, 1, 10), new DateOnly(2000, 1, 12))], seen);
    }

    /// <summary>
    /// A range over a disabled day is refused in a form field too: the form field shows the text of a disabled day, and the group
    /// and both fields are invalid (design §13.1, "範囲の作り方"; review of PR #1269, point 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of a range, none chosen, whose calendar disables 2000-01-15, in a form field labelled "Stay".
    ///
    /// Steps:
    /// - Type 1/10/2000 in the start and 1/20/2000 in the end, press Enter; read the value, the message, the row of the two fields,
    ///   and the two fields.
    ///
    /// Expected:
    /// - No value; "This date can't be chosen."; the row invalid; both fields invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_ARangeOverADisabledDay_IsRefused()
    {
        Signal<DateRange?> value = Signal.Create<DateRange?>(null);
        var options = new CalendarDatePickerOptions { Calendar = new CalendarOptions { DayDisabled = static d => d == new DateOnly(2000, 1, 15) } };
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(Elements.Text("Stay"), () => CalendarDatePicker(value, options), new FieldOptions { Layout = p => Laid(parts = p) })
        );

        _ = scene.App.Focus(scene.Field());
        _ = scene.App.Keyboard.Type("1/10/2000");
        _ = scene.App.Focus(scene.Field(1));
        _ = scene.App.Keyboard.Type("1/20/2000");
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        Element row = new(scene.App.Tree, scene.App.Tree.Nodes.GetRef(scene.Field().Node).Parent);

        Assert.Equal(((DateRange?)null, "This date can't be chosen."), (value.Peek(), Message(scene, parts)));
        Assert.Equal((true, true, true), (scene.IsInvalid(row), scene.IsInvalid(scene.Field()), scene.IsInvalid(scene.Field(1))));
    }

    /// <summary>
    /// The picker's own <see cref="CalendarDatePickerOptions.Required"/> makes an empty field a problem in a form field that does
    /// not need a value: the form field shows the text of an empty field, and the field is required (design §13.1, "必須"; review
    /// of PR #1269, point 3).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A required picker of one day with 2000-01-10 chosen, in a form field labelled "Due" that is not required.
    ///
    /// Steps:
    /// - Empty the field and press Enter; read the message and the field.
    ///
    /// Expected:
    /// - "This field is required."; the field required and invalid.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_ThePickersRequired_MakesEmptyAProblem()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 10));
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Field(
                Elements.Text("Due"),
                () => CalendarDatePicker(value, new CalendarDatePickerOptions { Required = true }),
                new FieldOptions { Layout = p => Laid(parts = p) }
            )
        );

        _ = scene.App.Focus(scene.Field());
        ReplaceText(scene, string.Empty);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        SemanticsStates states = scene.App.AccessibilityOf(scene.Field()).States;

        Assert.Equal(
            ("This field is required.", true, true),
            (Message(scene, parts), states.HasFlag(SemanticsStates.Required), states.HasFlag(SemanticsStates.Invalid))
        );
    }

    /// <summary>
    /// When the locale changes, the field stays the node the form field relates to, and its hint follows the locale.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of one day in a form field labelled "Due", under a signal of the locale's data, "en".
    ///
    /// Steps:
    /// - Read the field and its hint; write ja's data; read them again.
    ///
    /// Expected:
    /// - The same node, labelled by "Due" both times; "mm/dd/yyyy", then "yyyy/mm/dd".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task InAField_TheLocaleChanging_KeepsTheField()
    {
        Signal<LocaleData> locale = Signal.Create(CldrLocales.En);
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() =>
            Localization.Data.Provide(locale, () =>
                Field(
                    Elements.Text("Due"),
                    () => CalendarDatePicker(Signal.Create<DateOnly?>(null)),
                    new FieldOptions { Layout = p => Laid(parts = p) }
                )
            )
        );
        Element before = scene.Field();
        string? enHint = scene.Hint();

        locale.Set(CldrLocales.Ja);
        _ = scene.App.PumpAndSettle();

        Assert.True(before.Node == scene.Field().Node);
        Assert.Equal([parts.Label!.Value], scene.App.AccessibilityOf(scene.Field()).LabelledBy);
        Assert.Equal(("mm/dd/yyyy", "yyyy/mm/dd"), (enHint, scene.Hint()));
    }

    // The text a form field shows, "" for none.
    private static string? Message(Scene scene, FieldParts parts) => scene.App.AccessibilityOf(parts.Message!.Value).Name ?? string.Empty;

    // The form field's parts in a column, which a test keeps to read the label and the message.
    private static Element Laid(FieldParts parts)
    {
        var children = new List<Element>();
        if (parts.Label is { } label)
        {
            children.Add(label);
        }

        children.Add(parts.Control);
        if (parts.Message is { } message)
        {
            children.Add(message);
        }

        return Column([.. children]);
    }

    // Selects the focused field's text and types over it; empty text deletes it.
    private static void ReplaceText(Scene scene, string text)
    {
        _ = scene.App.Keyboard.Press(Key.A, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Back);
        if (text.Length > 0)
        {
            _ = scene.App.Keyboard.Type(text);
        }
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly StrongBox<int> _beforeClicks;

        private Scene(HeadlessApp app, Element before, Element after, StrongBox<int> beforeClicks) =>
            (App, Before, After, _beforeClicks) = (app, before, after, beforeClicks);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element After { get; }

        // The clicks the box before the picker has had.
        public int BeforeClicks => _beforeClicks.Value;

        public static async Task<Scene> StartAsync(Func<Element> picker, LocaleData? locale = null)
        {
            Element before = default;
            Element after = default;
            var clicks = new StrongBox<int>();
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable().OnClick(() => clicks.Value++);
                    Element made = picker();
                    after = Box().Width(20).Height(20).Focusable();
                    return Column(before, made, after);
                },
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 900,
                    Height = 700,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, after, clicks);
        }

        // The text fields in the order of the tree: a range's start and end, or a second picker's field.
        public Element Field(int index = 0) => App.FindByRole(SemanticsRole.Edit)[index];

        public Element Button() => App.FindByRole(SemanticsRole.Button, "Open calendar")[0];

        public string? Text(int index = 0) => App.AccessibilityOf(Field(index)).Value;

        public string? Hint() => App.Tree.PartAccessibilityOf(Field().Node)?.Placeholder;

        public bool IsOpen() => App.FindByRole(SemanticsRole.Group, "Select date").Count > 0;

        public bool IsInvalid(Element field) => (App.AccessibilityOf(field).States & SemanticsStates.Invalid) != 0;

        public Element FocusedElement() => new(App.Tree, App.Tree.MainWindow.Focus.Focused);

        public bool Focused(Element element) => App.Tree.MainWindow.Focus.Focused == element.Node;

        public string? FocusedName() => App.AccessibilityOf(FocusedElement()).Name;

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
