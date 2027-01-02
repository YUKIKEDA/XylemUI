using System.Numerics;
using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The date picker (row B12, design §13.1, "The date and time group", "DatePicker と TimePicker") in a headless window of the "en"
// locale, whose clock starts on Saturday 2000-01-01 (TestTime.Start): the field's texts, the popup's columns, their keys, the
// wheel, a press on a row, the confirm and the cancel, the range, and the accessibility. A focusable box comes before the picker and
// one after it.
public sealed class DatePickerTests
{
    /// <summary>
    /// The field shows the day, the month, and the year each in its own text, in the order of the locale's yMd, and the columns'
    /// names without a value; it is a button whose value is the texts joined.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of no value in "en"; one of 2000-03-04 in "ja".
    ///
    /// Steps:
    /// - Read the field's texts and its role and value; write 2000-03-04 and read them again. Read the "ja" picker's.
    ///
    /// Expected:
    /// - en: Month, Day, Year, a button whose value is "Month Day Year"; then March, 4, 2000 and "March 4 2000". ja: the year, the
    ///   month, and the day (y/M/d): 2000年, 3月, 4日.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_ShowsThePartsInTheLocalesOrder()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => DatePicker(value));
        (string[] empty, AccessibilityNodeInfo info) = (scene.FieldTexts(), scene.App.AccessibilityOf(scene.Picker));
        value.Set(new DateOnly(2000, 3, 4));
        _ = scene.App.PumpAndSettle();
        (string[] shown, string? shownValue) = (scene.FieldTexts(), scene.App.AccessibilityOf(scene.Picker).Value);
        await using Scene ja = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))), CldrLocales.Ja);

        Assert.Equal(["Month", "Day", "Year"], empty);
        Assert.Equal((SemanticsRole.Button, "Month Day Year"), (info.Role, info.Value));
        Assert.Equal(["March", "4", "2000"], shown);
        Assert.Equal("March 4 2000", shownValue);
        Assert.Equal(["2000年", "3月", "4日"], ja.FieldTexts());
    }

    /// <summary>
    /// A press on the field, Enter, Space, Alt+Down, F4, and Alt+Up open the popup, whose columns, list
    /// boxes named by their parts in the field's order, have the value's rows (today's without one) in the middle, the first column
    /// focused. Alt+Up, Alt+Down, and F4 in the popup close it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of no value; another of 2000-03-04.
    ///
    /// Steps:
    /// - Press the first's field; read the columns' names and chosen rows, and the focus. Press Esc. Then with the field
    ///   focused, open with each of Enter, Space, Alt+Down, F4, and Alt+Up, and close with each of Esc, Alt+Up, Alt+Down, F4, and
    ///   Esc. Open the second and read its chosen rows.
    ///
    /// Expected:
    /// - Select date Month, Day, Year; January, 1, 2000; the Month column focused. Each key opens and each closes. The
    ///   second: March, 4, 2000.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_PutsTheValueInTheMiddle_AndFocusesTheFirstColumn()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(null);
        Signal<DateOnly?> other = Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4));
        await using Scene scene = await Scene.StartAsync(() => Row(DatePicker(value), DatePicker(other)));
        Element field = scene.App.FindByRole(SemanticsRole.Button)[0];
        Element second = scene.App.FindByRole(SemanticsRole.Button)[1];

        scene.App.Pointer.Click(field);
        _ = scene.App.PumpAndSettle();
        (string?[] names, string?[] chosen) = (scene.ColumnNames(), scene.Chosen());
        bool focused = scene.App.Tree.MainWindow.Focus.Focused == scene.Columns()[0].Node;
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        var toggles = new List<(bool Opened, bool Closed)>();
        (Key Key, KeyModifiers Modifiers)[] opens =
        [
            (Key.Enter, 0),
            (Key.Space, 0),
            (Key.Down, KeyModifiers.Alt),
            (Key.F4, 0),
            (Key.Up, KeyModifiers.Alt),
        ];
        (Key Key, KeyModifiers Modifiers)[] closes =
        [
            (Key.Escape, 0),
            (Key.Up, KeyModifiers.Alt),
            (Key.Down, KeyModifiers.Alt),
            (Key.F4, 0),
            (Key.Escape, 0),
        ];
        for (int i = 0; i < opens.Length; i++)
        {
            _ = scene.App.Focus(field);
            _ = scene.App.Keyboard.Press(opens[i].Key, opens[i].Modifiers);
            _ = scene.App.PumpAndSettle();
            bool opened = scene.IsOpen();
            _ = scene.App.Keyboard.Press(closes[i].Key, closes[i].Modifiers);
            _ = scene.App.PumpAndSettle();
            toggles.Add((opened, !scene.IsOpen()));
        }

        scene.App.Pointer.Click(second);
        _ = scene.App.PumpAndSettle();

        Assert.True(focused);
        Assert.Equal(["Select date Month", "Day", "Year"], names);
        Assert.Equal(["January", "1", "2000"], chosen);
        Assert.Equal([(true, true), (true, true), (true, true), (true, true), (true, true)], toggles);
        Assert.Equal(["March", "4", "2000"], scene.Chosen());
    }

    /// <summary>
    /// The popup's name, "Select date", is before the first column's name when the popup opens, and gone once the focus has left the
    /// column; the surface is a group without a name, and not a dialog, whose rows Narrator reads on through (Issue #1934).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-05.
    ///
    /// Steps:
    /// - Count the groups; open the popup, and read the columns' names, the dialogs, and the names of the groups. Press Down and read
    ///   the first column's name; press Right and Left and read the columns' names; press Esc, open it again, and read them.
    ///
    /// Expected:
    /// - "Select date Month", Day, Year, also after Down and at the second opening; Month, Day, Year after Right and Left. No dialog
    ///   and no announcement; one group more, none with a name.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_NamesTheFirstColumnWithThePopup_UntilTheFocusLeavesIt()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 5))));
        int others = scene.App.FindByRole(SemanticsRole.Group).Count;
        string?[] After(Key key)
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            return scene.ColumnNames();
        }

        scene.Open();
        string?[] opened = scene.ColumnNames();
        int dialogs = scene.App.FindByRole(SemanticsRole.Dialog).Count;
        string?[] groups = [.. scene.App.FindByRole(SemanticsRole.Group).Select(g => scene.App.AccessibilityOf(g).Name)];
        string?[] turned = After(Key.Down);
        _ = After(Key.Right);
        string?[] back = After(Key.Left);
        _ = After(Key.Escape);
        scene.Open();

        Assert.Equal(["Select date Month", "Day", "Year"], opened);
        Assert.Equal(opened, turned);
        Assert.Equal(["Month", "Day", "Year"], back);
        Assert.Equal(opened, scene.ColumnNames());
        Assert.Equal((0, others + 1), (dialogs, groups.Length));
        Assert.All(groups, static name => Assert.True(string.IsNullOrEmpty(name)));
        Assert.Empty(scene.App.Announcements);
    }

    /// <summary>
    /// In a column, Up and Down move one row, PageUp and PageDown four, and Home and End to the first and the last item; the month
    /// and the day columns loop, and the year column stops at its ends; Left and Right move between the columns and stop at the
    /// ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-01 whose Max is 2001-06-30 (its years 1900, 100 years before the clock's 2000, to 2001); the popup
    ///   open.
    ///
    /// Steps:
    /// - In the month column, press Down, PageDown, Up, PageUp, Up, Home, End, Up, and Home; read the month after each. Press Left,
    ///   then Right three times; read the focused column each time. In the year column, press PageDown and Down, then PageUp three
    ///   times, then End and Home; read the year after each.
    ///
    /// Expected:
    /// - February, June, May, January, December (round the end), January, December, November, January; Select date Month (the focus
    ///   has not left it), Day, Year, Year
    ///   (stopped at both ends); 2001 and 2001 (the end), then 1997, 1993, 1989, 2001, and 1900.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnKeys_MoveTheRows_LoopOrStop()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 1));
        await using Scene scene = await Scene.StartAsync(() => DatePicker(value, new DatePickerOptions { Max = new DateOnly(2001, 6, 30) }));
        scene.Open();
        var months = new List<string?>();
        foreach (Key key in new[] { Key.Down, Key.PageDown, Key.Up, Key.PageUp, Key.Up, Key.Home, Key.End, Key.Up, Key.Home })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            months.Add(scene.Chosen()[0]);
        }

        var columns = new List<string?>();
        foreach (Key key in new[] { Key.Left, Key.Right, Key.Right, Key.Right })
        {
            _ = scene.App.Keyboard.Press(key);
            columns.Add(scene.FocusedName());
        }

        var years = new List<string?>();
        foreach (Key key in new[] { Key.PageDown, Key.Down, Key.PageUp, Key.PageUp, Key.PageUp, Key.End, Key.Home })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            years.Add(scene.Chosen()[2]);
        }

        Assert.Equal(["February", "June", "May", "January", "December", "January", "December", "November", "January"], months);
        Assert.Equal(["Select date Month", "Day", "Year", "Year"], columns);
        Assert.Equal(["2001", "2001", "1997", "1993", "1989", "2001", "1900"], years);
    }

    /// <summary>
    /// Enter in a column and the confirm button write the columns' date, close the popup, and give the focus back to the field; the
    /// cancel button, Esc, a press outside, Tab past the popup's last stop, and Shift+Tab before its first close it and keep the
    /// value; Tab inside it moves through the columns and the buttons.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-01.
    ///
    /// Steps:
    /// - Open, press Down (February) and Enter; read the value, the popup, and the focus. Open, press Down, click OK; read them.
    ///   Open, press Down, click Cancel; open, press Down, press Esc; open, press Down, press the box before the picker; open, press
    ///   Down, and press Tab four times, reading the popup and whether the cancel button has the focus, and once more (past it);
    ///   open, press Down, and press Shift+Tab (before the first column); after each, read the value and the popup.
    ///
    /// Expected:
    /// - 2000-02-01, closed, the field focused; 2000-03-01, closed, the field focused; then 2000-03-01 and closed after each, the
    ///   field focused after Cancel and Esc; after four Tabs the popup open and the cancel button focused, after the fifth the box
    ///   after the picker focused; after Shift+Tab the field focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ConfirmAndCancel_WriteOrKeepTheValue()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 1));
        await using Scene scene = await Scene.StartAsync(() => DatePicker(value));
        var seen = new List<(DateOnly?, bool, bool)>();
        void Read(Element focus) => seen.Add((value.Peek(), scene.IsOpen(), scene.App.Tree.MainWindow.Focus.Focused == focus.Node));
        void OpenAndDown()
        {
            scene.Open();
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
        }

        OpenAndDown();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        Read(scene.Picker);
        OpenAndDown();
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button, "OK")[0]);
        _ = scene.App.PumpAndSettle();
        Read(scene.Picker);
        OpenAndDown();
        scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button, "Cancel")[0]);
        _ = scene.App.PumpAndSettle();
        Read(scene.Picker);
        OpenAndDown();
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        Read(scene.Picker);
        OpenAndDown();
        scene.App.Pointer.Click(scene.Before);
        _ = scene.App.PumpAndSettle();
        seen.Add((value.Peek(), scene.IsOpen(), false));
        OpenAndDown();
        for (int i = 0; i < 4; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
        }

        Read(scene.App.FindByRole(SemanticsRole.Button, "Cancel")[0]);
        _ = scene.App.Keyboard.Press(Key.Tab);
        _ = scene.App.PumpAndSettle();
        Read(scene.After);
        OpenAndDown();
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        Read(scene.Picker);

        var march = new DateOnly(2000, 3, 1);
        Assert.Equal(
            [
                (new DateOnly(2000, 2, 1), false, true),
                (march, false, true),
                (march, false, true),
                (march, false, true),
                (march, false, false),
                (march, true, true),
                (march, false, true),
                (march, false, true),
            ],
            seen
        );
    }

    /// <summary>
    /// The confirm button is disabled while the columns make a day the month does not have or a date out of the range, and Enter
    /// then writes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-30 whose Max is 2000-02-10.
    ///
    /// Steps:
    /// - Open; read OK's Disabled. Press Down (February 30th); read it; press Enter and read the value and the popup. Move to the day
    ///   column, press Up ten times (February 20th, out of the range), and read it; press Up ten times more (February 10th) and
    ///   read it.
    ///
    /// Expected:
    /// - Enabled; disabled, 2000-01-30 and still open; disabled at February 20th; enabled at February 10th.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Confirm_IsDisabled_ForADayThatIsNotOrIsOutOfRange()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 30));
        await using Scene scene = await Scene.StartAsync(() => DatePicker(value, new DatePickerOptions { Max = new DateOnly(2000, 2, 10) }));
        scene.Open();
        bool first = scene.OkDisabled();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();
        bool thirtieth = scene.OkDisabled();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        (DateOnly? kept, bool open) = (value.Peek(), scene.IsOpen());
        _ = scene.App.Keyboard.Press(Key.Right);
        for (int i = 0; i < 10; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Up);
        }

        _ = scene.App.PumpAndSettle();
        bool twentieth = scene.OkDisabled();
        for (int i = 0; i < 10; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Up);
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal((false, true, new DateOnly(2000, 1, 30), true), (first, thirtieth, kept, open));
        Assert.Equal((true, false), (twentieth, scene.OkDisabled()));
    }

    /// <summary>
    /// A press on a row brings it to the middle and makes it the column's value; the wheel moves one row a notch, and smaller
    /// deltas add up to a row's length.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04, open.
    ///
    /// Steps:
    /// - Press the month column's row "May" (two below the middle); read the month. Wheel one notch (100) down and one up over the
    ///   column, then 50 down and 50 up (a notch of a wheel set to a line and a half: more than a line, 100/3, and more than two of
    ///   the rows, which are shorter than 25); read the month after each. Wheel 2 px down; read; wheel 2 px down until the month
    ///   changes, counting the wheels.
    ///
    /// Expected:
    /// - May; June, May, June, May: one row a notch, however long the notch; May after 2 px; June after as many 2 px wheels as a
    ///   row's length needs (its length over 2, rounded up).
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressAndWheel_MoveTheValue()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4));
        await using Scene scene = await Scene.StartAsync(() => DatePicker(value));
        scene.Open();
        Element column = scene.Columns()[0];
        Element may = scene.RowNamed(column, "May");
        scene.App.Pointer.Click(may);
        _ = scene.App.PumpAndSettle();
        string? pressed = scene.Chosen()[0];
        (int x, int y) = scene.App.CenterOf(column);
        var wheeled = new List<string?>();
        foreach (float delta in new[] { 100f, -100f, 50f, -50f, 2f })
        {
            scene.Wheel(x, y, delta);
            wheeled.Add(scene.Chosen()[0]);
        }

        int wheels = 1;
        while (scene.Chosen()[0] == "May" && wheels < 100)
        {
            scene.Wheel(x, y, 2);
            wheels++;
        }

        float extent = scene.App.Tree.VirtualHostOf(column.Node)!.FixedExtent!.Value;

        Assert.True(extent < 25, $"The rows are {extent} long.");
        Assert.Equal("May", pressed);
        Assert.Equal(["June", "May", "June", "May", "May"], wheeled);
        Assert.Equal(((int)MathF.Ceiling(extent / 2), "June"), (wheels, scene.Chosen()[0]));
    }

    /// <summary>
    /// A column's rows are list box items named by their text, the middle one selected, each with its place in one cycle of the
    /// items; the column's node holds the count of one cycle, which assistive technology reads as each row's (design §4.4.1,
    /// "数は入れ物に"), not the positions the loop repeats; the column shows seven rows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04, open.
    ///
    /// Steps:
    /// - Read the month column's rows: names, Selected, PositionInSet, SizeOfSet; the SizeOfSet of the column's node in the
    ///   accessibility tree; and its height over a row's length.
    ///
    /// Expected:
    /// - 9 rows, the 7 that show and one on either side; only March selected, at place 3; no row gives a count; the column's node holds 12; 7 rows high.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_AreListBoxItems_OfOneCycle()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        scene.Open();
        Element column = scene.Columns()[0];
        var rows = new List<AccessibilityInfo>();
        for (NodeHandle row = scene.App.Tree.Nodes.GetRef(column.Node).FirstChild; !row.IsNone; row = scene.App.Tree.Nodes.GetRef(row).NextSibling)
        {
            rows.Add(scene.App.Tree.PartAccessibilityOf(row)!);
        }

        AccessibilityInfo[] selected = [.. rows.Where(static r => (r.States & SemanticsStates.Selected) != 0)];
        float extent = scene.App.Tree.VirtualHostOf(column.Node)!.FixedExtent!.Value;
        float height = scene.App.Tree.Nodes.GetRef(column.Node).Layout.Rect.Height;

        Assert.Equal(9, rows.Count);
        Assert.Equal(12, scene.App.AccessibilityOf(column).SizeOfSet);
        Assert.All(rows, static r => Assert.Equal((SemanticsRole.ListBoxItem, 0), (r.Role, r.SizeOfSet)));
        Assert.Equal(("March", 3), (Assert.Single(selected).Name, selected[0].PositionInSet));
        Assert.Equal(7f, height / extent, 3);
    }

    /// <summary>
    /// A column's active descendant is its selected row, which assistive technology reads while the column has the focus: when the
    /// popup opens, when a key or the wheel turns the column, also past the loop's end, and when a key moves to the next column. Each
    /// column has its own (design §13.1, "DatePicker と TimePicker", the accessibility).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-12-04, open, the month column focused.
    ///
    /// Steps:
    /// - Read the name of the focused column's active descendant, and whether it is selected; press Down, then Home; wheel a notch up
    ///   over the column; press Right; press Down; read it after each. Read the month column's.
    ///
    /// Expected:
    /// - December, January, January, December, 4, 5, each selected; the month column's is December.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ActiveDescendant_IsTheSelectedRow()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 12, 4))));
        scene.Open();
        (string?, bool) Active(Element column)
        {
            Element row = scene.App.AccessibilityOf(column).ActiveDescendant;
            AccessibilityInfo? info = row.IsNone ? null : scene.App.Tree.PartAccessibilityOf(row.Node);
            return (info?.Name, ((info?.States ?? default) & SemanticsStates.Selected) != 0);
        }

        Element Focused() => new(scene.App.Tree, scene.App.Tree.MainWindow.Focus.Focused);
        var read = new List<(string?, bool)> { Active(Focused()) };
        void Press(Key key)
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
            read.Add(Active(Focused()));
        }

        Press(Key.Down);
        Press(Key.Home);
        (int x, int y) = scene.App.CenterOf(scene.Columns()[0]);
        scene.Wheel(x, y, -100);
        read.Add(Active(Focused()));
        Press(Key.Right);
        Press(Key.Down);

        Assert.Equal([("December", true), ("January", true), ("January", true), ("December", true), ("4", true), ("5", true)], read);
        Assert.Equal(("December", true), Active(scene.Columns()[0]));
    }

    /// <summary>
    /// Assistive technology that walks a column's rows asks to bring each into view and to focus it (UIA's ScrollIntoView and
    /// SetFocus), which chooses no value: the column stays, and so do its rows, so that the walk ends at the rows made. A click on a
    /// row, UIA's Select, chooses it (design §3.4, "行を使い回す列"; Issue #1934).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04, open: the columns of the month, the day, and the year.
    ///
    /// Steps:
    /// - Ten times, bring the column's first row (or its last), which does not show, into view and ask to focus it; settle each time.
    ///   Read the columns' chosen rows and the column's rows. Click the row and read the column's chosen row.
    ///
    /// Expected:
    /// - March, 4, 2000, as when it opened, and the same rows; after the click, the row's name.
    /// </remarks>
    /// <param name="index">The column.</param>
    /// <param name="last">Whether the walk goes past the last row, and not the first.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public async Task RowsBroughtIntoViewFromOutside_KeepTheValue(int index, bool last)
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        scene.Open();
        Element column = scene.Columns()[index];
        string?[] opened = scene.Chosen();
        string?[] rows = scene.RowNames(column);
        NodeHandle Row() => last ? scene.App.Tree.Nodes.GetRef(column.Node).LastChild : scene.App.Tree.Nodes.GetRef(column.Node).FirstChild;

        for (int i = 0; i < 10; i++)
        {
            scene.App.Tree.MainWindow.Focus.BringIntoView(Row());
            _ = scene.App.PumpAndSettle();
            _ = scene.App.Tree.MainWindow.Focus.Focus(Row());
            _ = scene.App.PumpAndSettle();
        }

        string?[] walked = scene.Chosen();
        string?[] after = scene.RowNames(column);
        string? name = scene.App.Tree.PartAccessibilityOf(Row())?.Name;
        scene.App.Input.ClickFromKey(Row(), default);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["March", "4", "2000"], opened);
        Assert.Equal(opened, walked);
        Assert.Equal(rows, after);
        Assert.Equal(name, scene.Chosen()[index]);
    }

    /// <summary>
    /// A column makes the rows that show and one on either side, whatever the number of its items, and a row takes the item of the
    /// position it comes to: its text, its name, and its place (design §3.4, "行を使い回す列").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04 whose years are 100 before today's to 100 after, open, the year column focused.
    ///
    /// Steps:
    /// - Read the count of the column's rows and the column's SizeOfSet. Press Home, then Down until the last year, reading after each
    ///   the active descendant's name, place, and shown text, and whether the rows in their order show consecutive years.
    ///
    /// Expected:
    /// - 9 rows of 201. Each year in turn, at its place, shown by its row; the rows consecutive each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rows_AreThoseThatShow_AndTakeTheItemsTheyComeTo()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        scene.Open();
        Element column = scene.Columns()[2];
        _ = scene.App.Focus(column);
        int count = scene.App.AccessibilityOf(column).SizeOfSet;
        int rows = scene.RowNames(column).Length;
        _ = scene.App.Keyboard.Press(Key.Home);
        _ = scene.App.PumpAndSettle();
        int first = int.Parse(scene.Chosen()[2]!, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal((9, 201), (rows, count));
        for (int i = 0; i < count; i++)
        {
            Element row = scene.App.AccessibilityOf(column).ActiveDescendant;
            AccessibilityInfo info = scene.App.Tree.PartAccessibilityOf(row.Node)!;
            string year = (first + i).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal((year, i + 1, year), (info.Name, info.PositionInSet, scene.ShownText(row)));
            int[] shown = [.. scene.RowNames(column).Select(static n => int.Parse(n!, System.Globalization.CultureInfo.InvariantCulture))];
            Assert.Equal(Enumerable.Range(shown[0], 9), shown);
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
        }
    }

    /// <summary>
    /// A row that takes another item gets a new node of the accessibility tree: no node that assistive technology knows changes its
    /// name or its place, whether the column steps or jumps, so that Narrator does not read the row it was on under its new name
    /// (Issue #1934; design §3.4, "行を使い回す列").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-05, open, the accessibility tree made. The month column loops; the year column does not.
    ///
    /// Steps:
    /// - On the month column, then on the year column: press End, Home, Down, and Up. Before and after each key read every row's node:
    ///   its id, its name, and its place; read the column's active descendant's name.
    ///
    /// Expected:
    /// - An id in the tree before and after a key has the same name and place. The active descendant is the chosen item: December,
    ///   January, February, January; and the last year, the first, the second, the first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowOfAnotherItem_IsAnotherNodeForAssistiveTechnology()
    {
        var options = new DatePickerOptions { Min = new DateOnly(1950, 1, 1), Max = new DateOnly(2050, 12, 31) };
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 1, 5)), options));
        _ = scene.App.AccessibilityTree();
        scene.Open();
        var chosen = new List<string?>();
        foreach (int index in new[] { 0, 2 })
        {
            Element column = scene.Columns()[index];
            _ = scene.App.Focus(column);
            _ = scene.App.PumpAndSettle();
            foreach (Key key in new[] { Key.End, Key.Home, Key.Down, Key.Up })
            {
                Dictionary<ulong, (string? Name, int Place)> before = Rows(column);
                _ = scene.App.Keyboard.Press(key);
                _ = scene.App.PumpAndSettle();
                foreach ((ulong id, (string?, int) row) in Rows(column))
                {
                    Assert.Equal((key, row), (key, before.GetValueOrDefault(id, row)));
                }

                AccessibilityNode list = scene.App.Tree.MainWindow.Accessibility.Find(column.Node)!;
                chosen.Add(scene.App.Tree.MainWindow.Accessibility.Find(list.ActiveDescendant)?.Name);
            }
        }

        Assert.Equal(["December", "January", "February", "January", "2050", "1950", "1951", "1950"], chosen);

        Dictionary<ulong, (string? Name, int Place)> Rows(Element column) =>
            scene
                .App.Tree.MainWindow.Accessibility.Find(column.Node)!
                .Children.ToDictionary(static row => row.Id.Value, static row => (row.Name, row.PositionInSet));
    }

    /// <summary>
    /// A column with no theme is as wide as its widest item from the start, also when that item does not show, and keeps the width as it
    /// turns and at the next opening (design §3.4, "行を使い回す列").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-04-04, whose month column shows January to July; its rows' look is a row of the text, as wide as the text.
    ///
    /// Steps:
    /// - Open; read the month column's width; press Down 12 times and read the width and the width of the row's text after each. Press Esc,
    ///   open again, and read the width.
    ///
    /// Expected:
    /// - One width throughout, that of the widest text, September's, which did not show at first.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnWidth_IsTheWidestItems_AndStays()
    {
        var options = new DatePickerOptions { Item = static (text, _) => Row(text) };
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 4, 4)), options));
        scene.Open();
        float first = Width();
        var widths = new List<float>();
        float widest = 0;
        string? widestMonth = null;
        for (int i = 0; i < 12; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
            widths.Add(Width());
            float text = scene.App.Tree.GetRect(scene.ShownLeaf(scene.App.AccessibilityOf(scene.Columns()[0]).ActiveDescendant)).Width;
            if (text > widest)
            {
                (widest, widestMonth) = (text, scene.Chosen()[0]);
            }
        }

        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        scene.Open();

        Assert.All(widths, w => Assert.Equal(first, w));
        Assert.Equal(first, Width());
        Assert.Equal(widest, first, 0.51f);
        Assert.Equal("September", widestMonth);

        float Width() => scene.App.Tree.GetRect(scene.Columns()[0].Node).Width;
    }

    /// <summary>
    /// A press on a row that takes another item before the release makes no click: the row is under the pointer again, but what was
    /// pressed is not (design §3.4, "行を使い回す列").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04, open, the month column focused; 9 rows made, so that 9 steps bring the same row back.
    ///
    /// Steps:
    /// - Press the mouse on April's row, press Down 9 times, and release the mouse at the same place; read the month and the row under
    ///   the pointer. Click that row; read the month.
    ///
    /// Expected:
    /// - December, the ninth after March, and the row pressed, now January's; then January.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task PressedRowThatTakesAnotherItem_MakesNoClick()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        scene.Open();
        Element column = scene.Columns()[0];
        Element april = scene.RowNamed(column, "April");
        (int x, int y) = scene.App.CenterOf(april);
        Mouse(PointerInputKind.Down, PointerButtons.Left);
        for (int i = 0; i < 9; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
        }

        Mouse(PointerInputKind.Up, PointerButtons.None);
        (string? month, string? under) = (scene.Chosen()[0], scene.App.AccessibilityOf(april).Name);
        bool same = scene.App.CenterOf(april) == (x, y);
        Mouse(PointerInputKind.Down, PointerButtons.Left);
        Mouse(PointerInputKind.Up, PointerButtons.None);

        Assert.Equal(("December", "January", true), (month, under, same));
        Assert.Equal("January", scene.Chosen()[0]);

        void Mouse(PointerInputKind kind, PointerButtons buttons)
        {
            scene.App.Input.Handle(
                new PointerInput(
                    kind,
                    x,
                    y,
                    PointerButton.Left,
                    buttons,
                    KeyModifiers.None,
                    0,
                    scene.App.Time.Elapsed,
                    PointerType.Mouse,
                    Vector2.Zero
                )
            );
            _ = scene.App.PumpAndSettle();
        }
    }

    /// <summary>
    /// The options: the month's skeleton, columns hidden (a hidden day keeps the day opened with, or the month's last), and the
    /// errors of the options.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-31 with no day column and the month skeleton "M".
    ///
    /// Steps:
    /// - Read the field's texts; open; read the columns; press Down and Enter; read the value. Make a picker with Min after Max, one
    ///   with no column, and options with the month skeleton "MM".
    ///
    /// Expected:
    /// - "1", "2000"; Select date Month, Year; 2000-02-29. ArgumentException for each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Options_HideColumnsAndChooseTheMonthsForm()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 31));
        await using Scene scene = await Scene.StartAsync(() => DatePicker(value, new DatePickerOptions { ShowDay = false, MonthSkeleton = "M" }));
        string[] texts = scene.FieldTexts();
        scene.Open();
        string?[] names = scene.ColumnNames();
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["1", "2000"], texts);
        Assert.Equal(["Select date Month", "Year"], names);
        Assert.Equal(new DateOnly(2000, 2, 29), value.Peek());
        Assert.Throws<ArgumentException>(() =>
            Scope.Run(Scope.Create(() => { }, "throw"), () =>
                DatePicker(value, new DatePickerOptions { Min = new DateOnly(2000, 2, 1), Max = new DateOnly(2000, 1, 1) })
            )
        );
        Assert.Throws<ArgumentException>(() =>
            Scope.Run(Scope.Create(() => { }, "throw"), () =>
                DatePicker(
                    value,
                    new DatePickerOptions
                    {
                        ShowDay = false,
                        ShowMonth = false,
                        ShowYear = false,
                    }
                )
            )
        );
        Assert.Throws<ArgumentException>(() => new DatePickerOptions { MonthSkeleton = "MM" });
    }

    /// <summary>
    /// The looks: the field's receives the row of the texts, the panel's the columns over the buttons, the row's look each row's
    /// text with whether it is the value, once for each, of which the chosen one shows on the value's row alone, and the buttons'
    /// look each button with its text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04 whose looks record what they receive and wrap it in a box with a test id.
    ///
    /// Steps:
    /// - Read the field look's box; open; read the panel's box, the buttons the look received, the count of rows' looks with true
    ///   and with false, and the count of each that shows.
    ///
    /// Expected:
    /// - The field's box holds the field's texts; the panel's box holds the columns; Confirm and Cancel; as many with true as with
    ///   false, one of each for every row made (9 in each of the 3 columns); 3 chosen looks show, one a column, and the plain looks of the other
    ///   rows.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Looks_ReceiveTheirParts()
    {
        var buttons = new List<PickerButton>();
        (int chosen, int plain) = (0, 0);
        var options = new DatePickerOptions
        {
            Field = static row => Box(row).TestId("field"),
            Panel = static content => Box(content).TestId("panel"),
            Item = (text, selected) =>
            {
                _ = selected ? chosen++ : plain++;
                return Box(text).TestId(selected ? "chosen" : "plain");
            },
            Button = (kind, text) =>
            {
                buttons.Add(kind);
                return Box(text);
            },
        };
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4)), options));
        bool field = scene.App.Find("field").Node == scene.Picker.Node;
        scene.Open();
        bool panel = scene.App.Tree.IsInSubtree(scene.Columns()[0].Node, scene.App.Find("panel").Node);

        Assert.Equal((true, true), (field, panel));
        Assert.Equal([PickerButton.Confirm, PickerButton.Cancel], buttons);
        Assert.Equal((27, 27), (chosen, plain));
        Assert.Equal((3, 24), (Showing("chosen"), Showing("plain")));

        int Showing(string id) => scene.App.FindAll(id).Count(e => !(scene.App.Tree.Nodes.GetRef(e.Node).Input?.Invisible ?? false));
    }

    /// <summary>
    /// The popup closes, keeping the value, when another popup or a modal dialog opens and when the focus leaves it without a press.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-01-01; after it, a box that opens a popup and a box that opens a modal dialog with a focusable box.
    ///
    /// Steps:
    /// - Open, press Down, open the other popup; read the popup and the value; close the other popup. Do the same with the modal
    ///   dialog. Open, press Down, and move the focus to the box after the picker with no press; read the popup, the value, and the
    ///   focus.
    ///
    /// Expected:
    /// - Closed and 2000-01-01 each time; the box after the picker focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnotherPopup_AModal_AndTheFocusLeaving_CloseThePopup()
    {
        Signal<DateOnly?> value = Signal.Create<DateOnly?>(new DateOnly(2000, 1, 1));
        Signal<bool> other = Signal.Create(false);
        Signal<bool> modal = Signal.Create(false);
        await using Scene scene = await Scene.StartAsync(
            () => DatePicker(value),
            extra: () =>
                Column(
                    Box().Width(20).Height(20).Popup(other, static () => Box().Width(50).Height(20)),
                    Box().Width(20).Height(20).Popup(modal, static () => Box().Width(50).Height(20).Focusable(), new PopupOptions { IsModal = true })
                )
        );
        var seen = new List<(bool, DateOnly?)>();
        void OpenAndDown()
        {
            scene.Open();
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
        }

        foreach (Signal<bool> popup in new[] { other, modal })
        {
            OpenAndDown();
            popup.Set(true);
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.IsOpen(), value.Peek()));
            popup.Set(false);
            _ = scene.App.PumpAndSettle();
        }

        OpenAndDown();
        _ = scene.App.Focus(scene.After);
        _ = scene.App.PumpAndSettle();
        seen.Add((scene.IsOpen(), value.Peek()));

        DateOnly first = new(2000, 1, 1);
        Assert.Equal([(false, first), (false, first), (false, first)], seen);
        Assert.Equal(scene.After.Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The field is a button named by the form field's label (labelled-by), or without one by its value's texts folded; it is
    /// expandable, and expanded while its popup is open (the anchor's pseudo state Open).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04; another in a form field labelled "Due".
    ///
    /// Steps:
    /// - Read the first's role, name, Expandable, and Expanded; open it and read Expanded; press Esc. Read the second's name and
    ///   labelled-by.
    ///
    /// Expected:
    /// - Button, "March 4 2000", expandable and collapsed (IsExpanded false, not null); expanded. The second: labelled by "Due",
    ///   which names it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_IsAButton_NamedByTheLabelOrTheValue_AndExpandable()
    {
        FieldParts parts = default;
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        AccessibilityNodeInfo closed = scene.App.AccessibilityOf(scene.Picker);
        scene.Open();
        AccessibilityNodeInfo open = scene.App.AccessibilityOf(scene.Picker);
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        await using Scene labelled = await Scene.StartAsync(() =>
            Field(
                Elements.Text("Due"),
                () => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))),
                new FieldOptions
                {
                    Layout = p =>
                    {
                        parts = p;
                        return Column(p.Label!.Value, p.Control);
                    },
                }
            )
        );
        AccessibilityNodeInfo field = labelled.App.AccessibilityOf(labelled.App.FindByRole(SemanticsRole.Button)[0]);

        Assert.Equal((SemanticsRole.Button, "March 4 2000"), (closed.Role, closed.Name));
        Assert.Equal((false, true), (closed.IsExpanded, open.IsExpanded));
        Assert.Equal([parts.Label!.Value], field.LabelledBy);
        Assert.Equal("Due", field.Name);
    }

    /// <summary>
    /// Keys that move a column's value, crossing rows and moving the chosen look and the selection, allocate nothing while no
    /// assistive technology reads the window (design §13.1, "測るもの": the rolling column's scroll frame).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04, open, the month column focused, no accessibility tree; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: press Down or Up by the iteration's number, and
    ///   settle.
    ///
    /// Expected:
    /// - The month is April after a Down, and no accessibility tree is made; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnStep_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        scene.Open();
        void Step(int index)
        {
            _ = scene.App.Keyboard.Press((index & 1) == 0 ? Key.Down : Key.Up);
            _ = scene.App.PumpAndSettle();
        }

        Step(0);
        string? april = scene.ChosenInFocused();
        Step(1);
        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        Assert.Equal("April", april);
        Assert.False(scene.App.Tree.MainWindow.Accessibility.IsActive);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// Keys that move a column's value, crossing rows and moving the chosen look and the selection, allocate nothing, with the
    /// accessibility tree made (design §13.1, "測るもの": the rolling column's scroll frame).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04, open, the month column focused, the accessibility tree made; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: press Down or Up by the iteration's number, and
    ///   settle.
    ///
    /// Expected:
    /// - The month is April after a Down; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnStep_WithTheTree_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        scene.Open();
        _ = scene.App.AccessibilityTree();
        void Step(int index)
        {
            _ = scene.App.Keyboard.Press((index & 1) == 0 ? Key.Down : Key.Up);
            _ = scene.App.PumpAndSettle();
        }

        Step(0);
        string? april = scene.Chosen()[0];
        Step(1);
        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        Assert.Equal("April", april);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// The wheel over a column, a notch's step and the steps of small deltas added up, allocates nothing, with the accessibility tree
    /// made (design §13.1, "測るもの": the rolling column's scroll frame).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 2000-03-04, open, the accessibility tree made; warmed up with the iterations.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: over the month column, wheel 100, -100, 50, or
    ///   -50 by the iteration's number modulo 4 (a notch, or more than a row's length, less than a notch), and settle.
    ///
    /// Expected:
    /// - The month is April after the first wheel; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnWheel_WithTheTree_AllocatesNothing()
    {
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(2000, 3, 4))));
        scene.Open();
        _ = scene.App.AccessibilityTree();
        (int x, int y) = scene.App.CenterOf(scene.Columns()[0]);
        void Step(int index) =>
            scene.Wheel(
                x,
                y,
                (index & 3) switch
                {
                    0 => 100f,
                    1 => -100f,
                    2 => 50f,
                    _ => -50f,
                }
            );

        Step(0);
        string? april = scene.Chosen()[0];
        Step(1);
        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        Assert.Equal("April", april);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    /// <summary>
    /// Keys that bring rows to items never shown before, whose texts are shaped in the frame, allocate nothing, with the accessibility
    /// tree made (design §3.4, "行を使い回す列", "測ること").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 1000-03-04 whose years are 1000 to 9999, open, the year column focused, the accessibility tree made; warmed up with
    ///   40 steps.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: press Down, and settle.
    ///
    /// Expected:
    /// - The year is 1001 after the first Down; 0 bytes in every window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnStep_ToItemsNeverShown_AllocatesNothing()
    {
        var options = new DatePickerOptions { Min = new DateOnly(1000, 1, 1), Max = new DateOnly(9999, 12, 31) };
        await using Scene scene = await Scene.StartAsync(() => DatePicker(Signal.Create<DateOnly?>(new DateOnly(1000, 3, 4)), options));
        scene.Open();
        _ = scene.App.AccessibilityTree();
        _ = scene.App.Focus(scene.Columns()[2]);
        void Step(int index)
        {
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
        }

        Step(0);
        string? year = scene.Chosen()[2];
        for (int i = 0; i < 40; i++)
        {
            Step(i);
        }

        Assert.Equal("1001", year);
        PerformanceAssert.DoesNotAllocate(1_000, Step);
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app, Element before, Element picker, Element after) => (App, Before, Picker, After) = (app, before, picker, after);

        public HeadlessApp App { get; }

        public Element Before { get; }

        public Element Picker { get; }

        public Element After { get; }

        public static async Task<Scene> StartAsync(Func<Element> picker, LocaleData? locale = null, Func<Element>? extra = null)
        {
            Element before = default;
            Element made = default;
            Element after = default;
            HeadlessApp app = await HeadlessApp.StartAsync(
                () =>
                {
                    before = Box().Width(20).Height(20).Focusable();
                    made = picker();
                    after = Box().Width(20).Height(20).Focusable();
                    return extra is null ? Column(before, made, after) : Column(before, made, after, extra());
                },
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 900,
                    Height = 700,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app, before, made, after);
        }

        // Opens the picker from its field.
        public void Open()
        {
            _ = App.Focus(Picker);
            _ = App.Keyboard.Press(Key.Enter);
            _ = App.PumpAndSettle();
        }

        public bool IsOpen() => App.FindByRole(SemanticsRole.ListBox).Count > 0;

        public IReadOnlyList<Element> Columns() => App.FindByRole(SemanticsRole.ListBox);

        public string?[] ColumnNames() => [.. Columns().Select(c => App.Tree.PartAccessibilityOf(c.Node)?.Name)];

        // The name of each column's selected row.
        public string?[] Chosen() =>
            [
                .. Columns()
                    .Select(c =>
                    {
                        for (NodeHandle row = App.Tree.Nodes.GetRef(c.Node).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
                        {
                            if (App.Tree.PartAccessibilityOf(row) is { } info && (info.States & SemanticsStates.Selected) != 0)
                            {
                                return info.Name;
                            }
                        }

                        return null;
                    }),
            ];

        // The chosen row's name in the focused column, read from the rows' parts: the accessibility tree is not made.
        public string? ChosenInFocused()
        {
            for (
                NodeHandle row = App.Tree.Nodes.GetRef(App.Tree.MainWindow.Focus.Focused).FirstChild;
                !row.IsNone;
                row = App.Tree.Nodes.GetRef(row).NextSibling
            )
            {
                if (App.Tree.PartAccessibilityOf(row) is { } info && (info.States & SemanticsStates.Selected) != 0)
                {
                    return info.Name;
                }
            }

            return null;
        }

        // The names of a column's rows, in their order.
        public string?[] RowNames(Element column)
        {
            var names = new List<string?>();
            for (NodeHandle row = App.Tree.Nodes.GetRef(column.Node).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
            {
                names.Add(App.Tree.PartAccessibilityOf(row)?.Name);
            }

            return [.. names];
        }

        // The text a row shows: the leaf of its look that is not hidden.
        public string ShownText(Element row) => App.Tree.Nodes.GetRef(ShownLeaf(row)).Text!.Text.ToString();

        public NodeHandle ShownLeaf(Element row)
        {
            for (NodeHandle look = App.Tree.Nodes.GetRef(row.Node).FirstChild; !look.IsNone; look = App.Tree.Nodes.GetRef(look).NextSibling)
            {
                if (!(App.Tree.Nodes.GetRef(look).Input?.Invisible ?? false))
                {
                    NodeHandle at = look;
                    while (App.Tree.Nodes.GetRef(at).Text is null)
                    {
                        at = App.Tree.Nodes.GetRef(at).FirstChild;
                    }

                    return at;
                }
            }

            throw new InvalidOperationException("The row shows no look.");
        }

        public Element RowNamed(Element column, string name)
        {
            for (NodeHandle row = App.Tree.Nodes.GetRef(column.Node).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
            {
                if (App.Tree.PartAccessibilityOf(row)?.Name == name)
                {
                    return new Element(App.Tree, row);
                }
            }

            throw new InvalidOperationException($"No row {name}.");
        }

        public string? FocusedName() => App.Tree.PartAccessibilityOf(App.Tree.MainWindow.Focus.Focused)?.Name;

        public bool OkDisabled() => App.AccessibilityOf(App.FindByRole(SemanticsRole.Button, "OK")[0]).IsDisabled;

        // The texts of the field, in their order.
        public string[] FieldTexts()
        {
            var texts = new List<string>();
            Collect(Picker.Node, texts);
            return [.. texts];
        }

        public void Wheel(int x, int y, float delta)
        {
            App.Input.Handle(
                new PointerInput(
                    PointerInputKind.Wheel,
                    x,
                    y,
                    PointerButton.None,
                    PointerButtons.None,
                    KeyModifiers.None,
                    0,
                    App.Time.Elapsed,
                    PointerType.Mouse,
                    new Vector2(0, delta)
                )
            );
            _ = App.PumpAndSettle();
        }

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }

        private void Collect(NodeHandle node, List<string> texts)
        {
            // The field's leaves are its texts.
            if (App.Tree.Nodes.GetRef(node).Text is { } leaf)
            {
                texts.Add(leaf.Text.ToString());
            }

            for (NodeHandle child = App.Tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = App.Tree.Nodes.GetRef(child).NextSibling)
            {
                Collect(child, texts);
            }
        }
    }
}
