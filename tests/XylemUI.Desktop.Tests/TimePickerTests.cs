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
    ///   the dialog's name, the columns' names and chosen rows, and the focus. Press Esc; read the group's Expanded and the focus.
    ///
    /// Expected:
    /// - False; 15:05, true, "Select time", Hour, Minute, AM/PM, 3, 05, PM, the Hour column focused; false, the hour segment focused.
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
        _ = scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(false, closed);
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
    /// - Open; read the minute column's rows, in the order of their names, and its chosen row; press Enter and read the value. Make options with steps 0 and 60.
    ///
    /// Expected:
    /// - 00, 15, 30, 45; 00; 10:00. ArgumentOutOfRangeException for each.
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
            string? name = scene.App.Tree.PartAccessibilityOf(row)?.Name;
            if (!rows.Contains(name))
            {
                rows.Add(name);
            }
        }

        string? chosen = scene.Chosen()[1];
        _ = scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(["00", "15", "30", "45"], rows.Order());
        Assert.Equal(("00", new TimeOnly(10, 0)), (chosen, value.Peek()));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimePickerOptions { MinuteIncrement = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimePickerOptions { MinuteIncrement = 60 });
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

    private sealed class Scene : IAsyncDisposable
    {
        private Scene(HeadlessApp app) => App = app;

        public HeadlessApp App { get; }

        public static async Task<Scene> StartAsync(Func<Element> picker)
        {
            HeadlessApp app = await HeadlessApp.StartAsync(
                picker,
                new HeadlessOptions
                {
                    SupportedLocales = [CldrLocales.En],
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
