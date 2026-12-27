using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace XylemUI.Desktop.Tests;

// The time picker (row B12, design §13.1, "The date and time group", "DatePicker と TimePicker", "TimePicker") in a headless window
// of the "en" locale, whose clock starts at 2000-01-01 00:00 (TestTime.Start): the field's popup state, the reading before the
// popup opens, the columns of 12 and 24 hours, the minutes' step, the seconds, and the time written.
public sealed class TimePickerTests
{
    /// <summary>
    /// The field is a segmented field of the time whose group is expandable, expanded while the popup is open; Alt+Down reads the
    /// field before the popup opens, and the popup is a dialog named "Select time" whose columns follow the locale's jm with the
    /// value's rows in the middle.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of no value.
    ///
    /// Steps:
    /// - Read the group's Expanded. Paste "3:05 PM" into the hour segment and press Alt+Down; read the value, the group's Expanded,
    ///   the dialog's name and its first content, the columns' names and chosen rows, and the focus. Press Esc; read the group's Expanded and the focus.
    ///
    /// Expected:
    /// - False; 15:05, true, "Select time", the text of the time in the field's format (Issue #1934), Hour, Minute, AM/PM, 3, 05, PM, the Hour column focused; false, the hour segment focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Open_ReadsTheFieldAndMarksItExpanded()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => TimePicker(value));
        bool? closed = scene.Expanded();
        Element hour = scene.App.FindByRole(SemanticsRole.SpinButton)[0];
        _ = scene.App.Clipboard.SetText("3:05 PM");
        _ = scene.App.Focus(hour);
        _ = scene.App.Keyboard.Press(Key.V, KeyModifiers.Control);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        (TimeOnly? read, bool? open, string? name) = (value.Peek(), scene.Expanded(), scene.DialogName());
        (string?[] names, string?[] chosen) = (scene.ColumnNames(), scene.Chosen());
        bool column = scene.App.Tree.Focus.Focused == scene.Columns()[0].Node;
        AccessibilityNode first = scene.App.AccessibilityTree().Find(scene.App.FindByRole(SemanticsRole.Dialog)[0].Node)!.Children[0];
        (SemanticsRole role, string? opened) = (first.Role, first.Name);
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(false, closed);
        Assert.Equal((SemanticsRole.Text, "3:05\u202fPM"), (role, opened));
        Assert.Equal((new TimeOnly(15, 5), true, "Select time"), (read, open, name));
        Assert.Equal(["Hour", "Minute", "AM/PM"], names);
        Assert.Equal(["3", "05", "PM"], chosen);
        Assert.True(column);
        Assert.Equal((false, true), (scene.Expanded(), scene.App.Tree.Focus.Focused == hour.Node));
    }

    /// <summary>
    /// Confirming writes the columns' time: 12 in the 12-hour column with AM is midnight, and the day period's column does not loop;
    /// in 24 hours the hours run from 0 to 23 and there is no day period, and the seconds have a column of their own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 01:30; another of 23:59:58 in 24 hours with seconds.
    ///
    /// Steps:
    /// - Open the first, press Up (12), Right twice, Up (AM stays at the end), and Enter; read the value. Open the second; read the
    ///   columns' names and chosen rows; press Down (0, round the end), Right twice, Down twice (0) and Enter; read the value.
    ///
    /// Expected:
    /// - 00:30. Hour, Minute, Second; 23, 59, 58; 00:59:00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Confirm_WritesTheTime_In12And24Hours()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(1, 30));
        Signal<TimeOnly?> other = Signal.Create<TimeOnly?>(new TimeOnly(23, 59, 58));
        await using Scene scene = await Scene.StartAsync(() =>
            Column(TimePicker(value), TimePicker(other, new TimePickerOptions { Use24HourFormat = true, ShowSeconds = true }))
        );
        Element[] groups = [.. scene.App.FindByRole(SemanticsRole.Group)];

        scene.Open(groups[0]);
        foreach (Key key in new[] { Key.Up, Key.Right, Key.Right, Key.Up, Key.Enter })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
        }

        TimeOnly? midnight = value.Peek();
        scene.Open(groups[1]);
        (string?[] names, string?[] chosen) = (scene.ColumnNames(), scene.Chosen());
        foreach (Key key in new[] { Key.Down, Key.Right, Key.Right, Key.Down, Key.Down, Key.Enter })
        {
            _ = scene.App.Keyboard.Press(key);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal(new TimeOnly(0, 30), midnight);
        Assert.Equal(["Hour", "Minute", "Second"], names);
        Assert.Equal(["23", "59", "58"], chosen);
        Assert.Equal(new TimeOnly(0, 59, 0), other.Peek());
    }

    /// <summary>
    /// The minute column holds the multiples of the step; a minute between them opens on the multiple before it, and the step must
    /// be from 1 to 59.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 10:07 whose minutes step by 15.
    ///
    /// Steps:
    /// - Open; read the names of the minute column's rows, the count of its selected rows and of its rows that show the chosen look,
    ///   and its chosen row; press Enter and read the value. Make options with steps 0 and 60.
    ///
    /// Expected:
    /// - 00, 15, 30, 45, among 9 rows (the viewport's 7 and one on either side); one selected row, one chosen look; 00; 10:00.
    ///   ArgumentOutOfRangeException for each.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task MinuteIncrement_OffersItsMultiples()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(10, 7));
        await using Scene scene = await Scene.StartAsync(() => TimePicker(value, new TimePickerOptions { MinuteIncrement = 15 }));
        scene.Open(scene.App.FindByRole(SemanticsRole.Group)[0]);
        Element minutes = scene.Columns()[1];
        var rows = new List<string?>();
        for (NodeHandle row = scene.App.Tree.Nodes.GetRef(minutes.Node).FirstChild; !row.IsNone; row = scene.App.Tree.Nodes.GetRef(row).NextSibling)
        {
            rows.Add(scene.App.Tree.PartAccessibilityOf(row)?.Name);
        }

        (int selected, int shown) = scene.Marked(minutes);
        string? chosen = scene.Chosen()[1];
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["00", "15", "30", "45"], rows.Distinct().Order());
        Assert.Equal((9, 1, 1), (rows.Count, selected, shown));
        Assert.Equal(("00", new TimeOnly(10, 0)), (chosen, value.Peek()));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimePickerOptions { MinuteIncrement = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimePickerOptions { MinuteIncrement = 60 });
    }

    /// <summary>
    /// A column of two items shows each in more rows than one, and the row at the middle position alone is selected and shows the
    /// chosen look, as WinUI's looping selector marks its midpoint (the owner's answer to the review of PR #1296, point B1); it is the
    /// column's active descendant.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 10:00 whose minutes step by 30 (00 and 30).
    ///
    /// Steps:
    /// - Open; read the count of the minute column's rows, of its selected rows, of its rows that show the chosen look, and its
    ///   chosen row; read the active descendant of each column. Focus the minute column, press Down, and read them again.
    ///
    /// Expected:
    /// - 9 rows (the viewport's 7 and one on either side), 1 selected, 1 chosen look, 00; after
    ///   Down 1, 1, and 30. The active descendants are 10, 00, AM, and then 10, 30, AM.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FewItems_TheMiddleRowAloneIsSelected()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(10, 0));
        await using Scene scene = await Scene.StartAsync(() => TimePicker(value, new TimePickerOptions { MinuteIncrement = 30 }));
        scene.Open(scene.App.FindByRole(SemanticsRole.Group)[0]);
        Element minutes = scene.Columns()[1];
        int rows = 0;
        for (NodeHandle row = scene.App.Tree.Nodes.GetRef(minutes.Node).FirstChild; !row.IsNone; row = scene.App.Tree.Nodes.GetRef(row).NextSibling)
        {
            rows++;
        }

        (int Selected, int Shown) before = scene.Marked(minutes);
        string? first = scene.Chosen()[1];
        string?[] active = scene.Active();
        _ = scene.App.Focus(minutes);
        _ = scene.App.Keyboard.Press(Key.Down);
        _ = scene.App.PumpAndSettle();

        Assert.Equal((9, (1, 1), "00"), (rows, before, first));
        Assert.Equal(((1, 1), "30"), (scene.Marked(minutes), scene.Chosen()[1]));
        Assert.Equal(["10", "00", "AM"], active);
        Assert.Equal(["10", "30", "AM"], scene.Active());
    }

    /// <summary>
    /// Assistive technology that asks to bring a row of a column into view (UIA's ScrollIntoView) chooses no time, as in the date
    /// picker (design §3.4, "行を使い回す列"; Issue #1934).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 10:30, open: the columns of the hour, the minute, and AM and PM.
    ///
    /// Steps:
    /// - In each column, ten times, bring the first row into view, then ten times the last; settle each time. Read the
    ///   columns' chosen rows after each ten.
    ///
    /// Expected:
    /// - 10, 30, AM, each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task RowsBroughtIntoViewFromOutside_KeepTheValue()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(10, 30));
        await using Scene scene = await Scene.StartAsync(() => TimePicker(value));
        scene.Open(scene.App.FindByRole(SemanticsRole.Group)[0]);

        // Read after each walk: a walk down would take back what a walk up turned.
        var read = new List<string?[]>();
        foreach (Element column in scene.Columns())
        {
            foreach (bool last in new[] { false, true })
            {
                for (int i = 0; i < 10; i++)
                {
                    NodeHandle row = last ? scene.App.Tree.Nodes.GetRef(column.Node).LastChild : scene.App.Tree.Nodes.GetRef(column.Node).FirstChild;
                    scene.App.Tree.Focus.BringIntoView(row);
                    _ = scene.App.PumpAndSettle();
                }

                read.Add(scene.Chosen());
            }
        }

        Assert.Equal(6, read.Count);
        Assert.All(read, static chosen => Assert.Equal(["10", "30", "AM"], chosen));
    }

    /// <summary>
    /// A column turned on and on goes round its positions: near the end of the 100 copies of its items it moves back to the middle,
    /// and each step still shows the next item in another row, also where the rows made are no whole copies of the items (design §3.4,
    /// "行を使い回す列").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 10:00 with a minute increment of 20, open, the minute column (3 items, 300 positions, 9 rows made) focused.
    ///
    /// Steps:
    /// - Press Down 200 times, past the 150 positions from the middle to the end; after each read the column's active descendant and
    ///   its name.
    ///
    /// Expected:
    /// - 20, 40, 00, and so on in turn; each step's row is another node than the one before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ColumnTurnedPastItsEnd_ShowsTheNextItemInAnotherRow()
    {
        await using Scene scene = await Scene.StartAsync(() =>
            TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(10, 0)), new TimePickerOptions { MinuteIncrement = 20 })
        );
        scene.Open(scene.App.FindByRole(SemanticsRole.Group)[0]);
        Element minutes = scene.Columns()[1];
        _ = scene.App.Focus(minutes);
        string[] items = ["00", "20", "40"];
        NodeHandle before = scene.App.AccessibilityOf(minutes).ActiveDescendant.Node;
        for (int i = 1; i <= 200; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
            Element row = scene.App.AccessibilityOf(minutes).ActiveDescendant;

            Assert.Equal((i, items[i % 3], true), (i, scene.App.AccessibilityOf(row).Name, row.Node != before));
            before = row.Node;
        }
    }

    /// <summary>
    /// Assistive technology's Expand and Collapse on the field's group open and close the popup.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of no value, the accessibility tree made.
    ///
    /// Steps:
    /// - Expand the group; read the popup; Collapse it; read the popup.
    ///
    /// Expected:
    /// - Open, the clock's time (00:00, 12 AM) in the middle; closed, the value still none.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task ExpandAndCollapse_OpenAndCloseThePopup()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(null);
        await using Scene scene = await Scene.StartAsync(() => TimePicker(value));
        _ = scene.App.AccessibilityTree();
        Element group = scene.App.FindByRole(SemanticsRole.Group)[0];

        scene.App.Tree.Accessibility.SetExpanded(scene.App.Tree.Accessibility.Find(group.Node)!, open: true);
        _ = scene.App.PumpAndSettle();
        (bool open, string?[] chosen) = (scene.IsOpen(), scene.Chosen());
        scene.App.Tree.Accessibility.SetExpanded(scene.App.Tree.Accessibility.Find(group.Node)!, open: false);
        _ = scene.App.PumpAndSettle();

        Assert.True(open);
        Assert.Equal(["12", "00", "AM"], chosen);
        Assert.Equal((false, null), (scene.IsOpen(), value.Peek()));
    }

    /// <summary>
    /// Tab past the popup's cancel button closes it and moves the focus on past the whole field, not to the field's next segment;
    /// Shift+Tab before the first column closes it and gives the focus back to the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 13:05 (three segments: hour, minute, AM/PM) and a focusable box after it.
    ///
    /// Steps:
    /// - Open the popup from the hour; press Tab five times (three columns, OK, Cancel, then past it); read the popup and the
    ///   focus. Open it again; press Shift+Tab; read the popup and whether the focus is in the field.
    ///
    /// Expected:
    /// - Closed, the box after the picker focused; closed, the focus in the field; the value still 13:05.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_PastTheEnds_ClosesThePopup()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(13, 5));
        Element after = default;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            after = Box().Focusable().Width(20).Height(20);
            return Row(TimePicker(value), after);
        });
        Element group = scene.App.FindByRole(SemanticsRole.Group)[0];

        scene.Open(group);
        for (int i = 0; i < 5; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
        }

        (bool open, bool past) = (scene.IsOpen(), scene.App.Tree.Focus.Focused == after.Node);
        scene.Open(group);
        _ = scene.App.Keyboard.Press(Key.Tab, KeyModifiers.Shift);
        _ = scene.App.PumpAndSettle();
        NodeHandle focused = scene.App.Tree.Focus.Focused;
        bool inField = false;
        for (NodeHandle at = focused; !at.IsNone; at = scene.App.Tree.Nodes.GetRef(at).Parent)
        {
            inField |= at == group.Node;
        }

        Assert.Equal((false, true), (open, past));
        Assert.Equal((false, true), (scene.IsOpen(), inField));
        Assert.Equal(new TimeOnly(13, 5), value.Peek());
    }

    /// <summary>
    /// F4 and Alt+Up in a segment of the field open the popup, as Alt+Down does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 13:05.
    ///
    /// Steps:
    /// - In the hour segment press F4; read the popup; press Esc. Press Alt+Up; read the popup; press Esc.
    ///
    /// Expected:
    /// - Open both times.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task F4AndAltUp_InTheField_OpenThePopup()
    {
        await using Scene scene = await Scene.StartAsync(() => TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(13, 5))));
        Element hour = scene.App.FindByRole(SemanticsRole.SpinButton)[0];
        var opened = new List<bool>();
        foreach ((Key key, KeyModifiers modifiers) in new[] { (Key.F4, KeyModifiers.None), (Key.Up, KeyModifiers.Alt) })
        {
            _ = scene.App.Focus(hour);
            _ = scene.App.Keyboard.Press(key, modifiers);
            _ = scene.App.PumpAndSettle();
            opened.Add(scene.IsOpen());
            _ = scene.App.Keyboard.Press(Key.Escape);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal([true, true], opened);
    }

    /// <summary>
    /// The button after the segments opens the popup for the pointer: a press on it reads the field and opens the columns, the focus
    /// coming back to the segment it was in; it is no stop of Tab, and assistive technology reads its name and whether the popup is
    /// open, and opens and closes it; a disabled picker's does nothing (Issue #2091).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 13:05 in 24 hours, a focusable box after it, and a disabled picker.
    ///
    /// Steps:
    /// - Read the button's name, state, and actions. Focus the minute, type 7, and press the button; read the popup, the value, the
    ///   button's state, and the focus. Press the button again; read the popup and the focus. Press Tab; read the focus.
    /// - With the focus in the box, press the button; press Esc; read the focus. Expand and Collapse the button; read the popup
    ///   after each. Press the disabled picker's button; read the popup.
    ///
    /// Expected:
    /// - "Open time picker", collapsed. Open, 13:07, expanded, the hour column focused; closed, the minute focused; the box.
    /// - The hour; open, closed; closed.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Button_OpensAndClosesThePopup()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(13, 5));
        var hours = new TimePickerOptions { Use24HourFormat = true };
        Element after = default;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            after = Box().Focusable().Width(20).Height(20);
            return Column(TimePicker(value, hours), after, TimePicker(Signal.Create<TimeOnly?>(null), hours).Disabled(true));
        });
        Element button = scene.App.FindByRole(SemanticsRole.Button)[0];
        Element disabled = scene.App.FindByRole(SemanticsRole.Button)[1];
        IReadOnlyList<Element> segments = scene.App.FindByRole(SemanticsRole.SpinButton);
        (Element hour, Element minute) = (segments[0], segments[1]);
        bool? Expanded() => scene.App.AccessibilityOf(button).IsExpanded;
        void Press(Element at)
        {
            scene.App.Pointer.Click(at);
            _ = scene.App.PumpAndSettle();
        }

        (string? name, bool? closed) = (scene.App.AccessibilityOf(button).Name, Expanded());
        _ = scene.App.Focus(minute);
        _ = scene.App.Keyboard.Type("7");
        Press(button);
        (bool open, TimeOnly? read, bool? expanded) = (scene.IsOpen(), value.Peek(), Expanded());
        bool column = scene.App.Tree.Focus.Focused == scene.Columns()[0].Node;
        Press(button);
        (bool again, NodeHandle back) = (scene.IsOpen(), scene.App.Tree.Focus.Focused);
        _ = scene.App.Keyboard.Press(Key.Tab);
        NodeHandle tabbed = scene.App.Tree.Focus.Focused;
        Press(button);
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        NodeHandle first = scene.App.Tree.Focus.Focused;
        _ = scene.App.AccessibilityTree();
        scene.App.Tree.Accessibility.SetExpanded(scene.App.Tree.Accessibility.Find(button.Node)!, open: true);
        _ = scene.App.PumpAndSettle();
        bool expand = scene.IsOpen();
        scene.App.Tree.Accessibility.SetExpanded(scene.App.Tree.Accessibility.Find(button.Node)!, open: false);
        _ = scene.App.PumpAndSettle();
        bool collapse = scene.IsOpen();
        Press(disabled);

        Assert.Equal(("Open time picker", false), (name, closed));
        Assert.Equal((true, new TimeOnly(13, 7), true, true), (open, read, expanded, column));
        Assert.Equal((false, minute.Node, after.Node), (again, back, tabbed));
        Assert.Equal(hour.Node, first);
        Assert.Equal((true, false, false), (expand, collapse, scene.IsOpen()));
    }

    /// <summary>
    /// The popup closes, keeping the value, on a press outside it, when the focus leaves it without a press, and when another popup
    /// or a modal dialog opens.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 13:05; after it, a focusable box, a box that opens a popup, and a box that opens a modal dialog with a focusable
    ///   box.
    ///
    /// Steps:
    /// - Open, press Down, and press the focusable box; read the popup and the value. Open, press Down, and move the focus to the
    ///   box with no press; read them. Open, press Down, and open the other popup; read them; close it. Do the same with the modal.
    ///
    /// Expected:
    /// - Closed and 13:05 each time.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task OutsidePress_TheFocusLeaving_AndAnotherPopup_CloseThePopup()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(13, 5));
        Signal<bool> other = Signal.Create(false);
        Signal<bool> modal = Signal.Create(false);
        Element after = default;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            after = Box().Focusable().Width(20).Height(20);
            return Row(
                TimePicker(value),
                after,
                Box().Width(20).Height(20).Popup(other, static () => Box().Width(50).Height(20)),
                Box().Width(20).Height(20).Popup(modal, static () => Box().Width(50).Height(20).Focusable(), new PopupOptions { IsModal = true })
            );
        });
        Element group = scene.App.FindByRole(SemanticsRole.Group)[0];
        var seen = new List<(bool, TimeOnly?)>();
        void OpenAndDown()
        {
            scene.Open(group);
            _ = scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
        }

        OpenAndDown();
        scene.App.Pointer.Click(after);
        _ = scene.App.PumpAndSettle();
        seen.Add((scene.IsOpen(), value.Peek()));
        OpenAndDown();
        _ = scene.App.Focus(after);
        _ = scene.App.PumpAndSettle();
        seen.Add((scene.IsOpen(), value.Peek()));
        foreach (Signal<bool> popup in new[] { other, modal })
        {
            OpenAndDown();
            popup.Set(true);
            _ = scene.App.PumpAndSettle();
            seen.Add((scene.IsOpen(), value.Peek()));
            popup.Set(false);
            _ = scene.App.PumpAndSettle();
        }

        TimeOnly kept = new(13, 5);
        Assert.Equal([(false, kept), (false, kept), (false, kept), (false, kept)], seen);
    }

    /// <summary>
    /// The columns follow the locale's jm: in "ko" the day period comes before the hour, and confirming writes each column to its
    /// part, not by its place.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 13:05 in "ko".
    ///
    /// Steps:
    /// - Open; read the chosen rows. Press Up in the first column (the day period) and Enter; read the value.
    ///
    /// Expected:
    /// - 오후, 1, 05; 01:05.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Ko_PutsTheDayPeriodFirst_AndWritesEachPart()
    {
        Signal<TimeOnly?> value = Signal.Create<TimeOnly?>(new TimeOnly(13, 5));
        await using Scene scene = await Scene.StartAsync(() => TimePicker(value), CldrLocales.Ko);
        scene.Open(scene.App.FindByRole(SemanticsRole.Group)[0]);
        string?[] chosen = scene.Chosen();
        _ = scene.App.Keyboard.Press(Key.Up);
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["오후", "1", "05"], chosen);
        Assert.Equal(new TimeOnly(1, 5), value.Peek());
    }

    /// <summary>
    /// Opened from the last segment (AM/PM), Tab past the popup's cancel button closes it and moves the focus past the field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A picker of 13:05 and a focusable box after it.
    ///
    /// Steps:
    /// - In the AM/PM segment press Alt+Down; press Tab five times; read the popup and the focus.
    ///
    /// Expected:
    /// - Closed, the box after the picker focused.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Tab_FromTheLastSegment_GoesPastTheField()
    {
        Element after = default;
        await using Scene scene = await Scene.StartAsync(() =>
        {
            after = Box().Focusable().Width(20).Height(20);
            return Row(TimePicker(Signal.Create<TimeOnly?>(new TimeOnly(13, 5))), after);
        });
        _ = scene.App.Focus(scene.App.FindByRole(SemanticsRole.SpinButton)[2]);
        _ = scene.App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
        _ = scene.App.PumpAndSettle();
        bool opened = scene.IsOpen();
        for (int i = 0; i < 5; i++)
        {
            _ = scene.App.Keyboard.Press(Key.Tab);
            _ = scene.App.PumpAndSettle();
        }

        Assert.Equal((true, false, true), (opened, scene.IsOpen(), scene.App.Tree.Focus.Focused == after.Node));
    }

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app) => App = app;

        public HeadlessApp App { get; }

        // The name of the active descendant of each column.
        public string?[] Active() =>
            [.. Columns().Select(c => App.AccessibilityOf(c).ActiveDescendant).Select(row => row.IsNone ? null : App.AccessibilityOf(row).Name)];

        // The count of a column's selected rows, and of its rows that show the chosen look (the row's second look is not hidden).
        public (int Selected, int Shown) Marked(Element column)
        {
            (int selected, int shown) = (0, 0);
            for (NodeHandle row = App.Tree.Nodes.GetRef(column.Node).FirstChild; !row.IsNone; row = App.Tree.Nodes.GetRef(row).NextSibling)
            {
                if (App.Tree.PartAccessibilityOf(row) is { } info && (info.States & SemanticsStates.Selected) != 0)
                {
                    selected++;
                }

                NodeHandle chosen = App.Tree.Nodes.GetRef(row).LastChild;
                if (!chosen.IsNone && !(App.Tree.Nodes.GetRef(chosen).Input?.Invisible ?? false))
                {
                    shown++;
                }
            }

            return (selected, shown);
        }

        public static async Task<Scene> StartAsync(Func<Element> picker, LocaleData? locale = null)
        {
            HeadlessApp app = await HeadlessApp.StartAsync(
                picker,
                new HeadlessOptions
                {
                    SupportedLocales = [locale ?? CldrLocales.En],
                    Width = 900,
                    Height = 700,
                }
            );
            _ = app.PumpAndSettle();
            return new Scene(app);
        }

        // Opens the popup of a field from its first segment.
        public void Open(Element group)
        {
            _ = App.Tree.Focus.FocusFirstIn(group.Node);
            _ = App.Keyboard.Press(Key.Down, KeyModifiers.Alt);
            _ = App.PumpAndSettle();
        }

        public bool? Expanded() => App.AccessibilityOf(App.FindByRole(SemanticsRole.Group)[0]).IsExpanded;

        public bool IsOpen() => App.FindByRole(SemanticsRole.Dialog).Count > 0;

        public string? DialogName() => App.AccessibilityOf(App.FindByRole(SemanticsRole.Dialog)[0]).Name;

        public IReadOnlyList<Element> Columns() => App.FindByRole(SemanticsRole.ListBox);

        public string?[] ColumnNames() => [.. Columns().Select(c => App.Tree.PartAccessibilityOf(c.Node)?.Name)];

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

        public ValueTask DisposeAsync()
        {
            _ = App.PumpAndSettle();
            return App.DisposeAsync();
        }
    }
}
