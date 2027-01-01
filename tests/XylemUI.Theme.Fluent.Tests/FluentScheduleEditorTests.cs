using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.D3D11;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The standard editor of the Fluent schedule (row SC5, design §13.1, "予定表", "入力の画面"), in the week of Sunday 2000-01-02 with the
// locale "en", whose slot is at 6:00 of the Saturday the clock starts at until a press moves it.
public sealed class FluentScheduleEditorTests
{
    private static readonly DateTime Monday = new(2000, 1, 3);
    private static readonly AppointmentCategory Work = new("Work", Color.FromRgb(0x0F6CBD));
    private static readonly AppointmentCategory Home = new("Home", Color.FromRgb(0x107C10));

    private static readonly HighContrastColors Black = new(
        Window: Color.FromRgb(0x000000),
        WindowText: Color.FromRgb(0xFFFFFF),
        Hotlight: Color.FromRgb(0x75E9FC),
        GrayText: Color.FromRgb(0xA6A6A6),
        Highlight: Color.FromRgb(0x8EE3F0),
        HighlightText: Color.FromRgb(0x263B50),
        ButtonFace: Color.FromRgb(0x000000),
        ButtonText: Color.FromRgb(0xFFFFFF)
    );

    public enum Opening
    {
        Enter,
        SecondPress,
        Trace,
    }

    public enum Closing
    {
        CancelButton,
        Escape,
    }

    /// <summary>
    /// Enter, a second press, and a trace open the editor of a new appointment with their times, whose title has the first focus. Its
    /// save gives the app the draft, whose title may be empty, and the focus goes back to the slot.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, whose box gives the places: Tuesday is one column to its right.
    ///
    /// Steps:
    /// - Press Tuesday 9:00, then Enter; or press it twice; or trace from it over 10:00.
    /// - Press Enter in the title.
    ///
    /// Expected:
    /// - A dialog named New appointment, with no button that deletes.
    /// - Create gets Tuesday 9:00 to 9:30, or to 10:30 of the trace, with an empty title and no category; the dialog is gone, and the
    ///   slot has the focus.
    /// </remarks>
    /// <param name="opening">What opens the editor.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Opening.Enter)]
    [InlineData(Opening.SecondPress)]
    [InlineData(Opening.Trace)]
    public async Task New_IsSaved(Opening opening)
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)]);
        (int x, int y) = scene.TuesdayNine();
        switch (opening)
        {
            case Opening.Enter:
                scene.App.Pointer.Click(x, y);
                scene.Press(Key.Enter);
                break;
            case Opening.SecondPress:
                scene.PressTwice(x, y);
                break;
            default:
                scene.App.Pointer.Move(x, y);
                scene.App.Pointer.Down();
                scene.App.Pointer.Move(x, y + 30);
                scene.App.Pointer.Move(x, y + 48);
                scene.App.Pointer.Up();
                scene.Settle();
                break;
        }

        Assert.Equal("New appointment", scene.Dialog);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Button, "Delete"));
        Assert.Equal((SemanticsRole.Edit, "Title"), scene.Focused);
        scene.Press(Key.Enter);

        DateTime nine = Monday.AddDays(1).AddHours(9);
        DateTime end = nine.AddMinutes(opening == Opening.Trace ? 90 : 30);
        Assert.Equal([new AppointmentDraft(string.Empty, nine, end, false, null)], scene.Created);
        Assert.Null(scene.Dialog);
        Assert.Equal(SemanticsRole.GridCell, scene.Focused.Role);
    }

    /// <summary>
    /// The keys alone change an appointment's title, its day, and its length, and the focus goes with it to its other day (Issue
    /// #1956's need, by the design's "予定をキーで動かす").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, with the focus.
    ///
    /// Steps:
    /// - Enter; type a title in place of A; Tab twice to the start, whose day becomes the 5th and whose hour 2 PM; Tab to the end,
    ///   whose hour becomes 4; Tab past it, and press Enter on the button that saves.
    ///
    /// Expected:
    /// - One change, from A to "Plan", Wednesday 14:00 to 16:00. The focus is on it, and it is selected.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_MoveAndResize()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)]);
        scene.FocusBox("A");
        scene.Press(Key.Enter);
        Assert.Equal("Edit appointment", scene.Dialog);
        scene.Press(Key.A, KeyModifiers.Control);
        scene.Type("Plan");
        scene.Press(Key.Tab);
        Assert.Equal((SemanticsRole.Switch, "All day"), scene.Focused);
        scene.Press(Key.Tab);
        Assert.Equal((SemanticsRole.SpinButton, "Month"), scene.Focused);
        scene.Press(Key.Right);
        scene.Type("5");
        scene.Press(Key.Right);
        scene.Type("2");
        scene.Press(Key.Right);
        scene.Type("p");
        scene.Press(Key.Tab);
        Assert.Equal((SemanticsRole.SpinButton, "Month"), scene.Focused);
        scene.Press(Key.Right);
        scene.Press(Key.Right);
        scene.Press(Key.Right);
        scene.Type("4");
        scene.Press(Key.Tab);
        while (scene.Focused != (SemanticsRole.Button, "Save"))
        {
            scene.Press(Key.Tab);
        }

        scene.Press(Key.Enter);

        Appointment<string> after = At("A", 14, 16, day: 2) with { Title = "Plan" };
        Assert.Equal([new AppointmentChange<string>(At("A", 9, 10), after)], scene.Changes);
        Assert.Null(scene.Dialog);
        Assert.Equal(SemanticsRole.ListItem, scene.Focused.Role);
        Assert.StartsWith("Plan, 2:00", scene.Focused.Name, StringComparison.Ordinal);
        Assert.Equal(after, scene.Selected.Peek());
    }

    /// <summary>
    /// A start changed moves the end along as the focus comes to the end's field, also when it was changed before; an end changed
    /// stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, its editor open.
    ///
    /// Steps:
    /// - Type 1 PM as the start and press the end's minute; type 30 there; press the start's hour, type 3, and press Save.
    ///
    /// Expected:
    /// - The end's hour reads 02 as the focus comes to it. The change is to 15:00 and 16:30.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartChanged_MovesTheEnd()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)]);
        scene.OpenBox("A");

        scene.PressSegment("Hour", 0);
        scene.Type("1");
        scene.PressSegment("AM/PM", 0);
        scene.Type("p");
        scene.PressSegment("Minute", 1);
        string? end = scene.App.AccessibilityOf(scene.App.FindByRole(SemanticsRole.SpinButton, "Hour")[1]).Value;
        scene.Type("30");
        scene.PressSegment("Hour", 0);
        scene.Type("3");
        scene.PressButton("Save");

        Assert.Equal("2", end);
        Assert.Equal([At("A", 15, 16.5)], scene.Changes.Select(static change => change.After));
    }

    /// <summary>
    /// The first day of whole days typed anew moves the last one along.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Trip, all of Monday the 3rd to Wednesday the 5th, its editor open.
    ///
    /// Steps:
    /// - Type January 4 as the start's day, in place of its text, and press Tab, then Save.
    ///
    /// Expected:
    /// - The end's field has the 6th as the focus comes to it. The change is to all of the 4th to the 6th, whose end is the 7th.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FirstDayChanged_MovesTheLast()
    {
        await using Scene scene = await Scene.StartAsync([AllDay("Trip", 0, 3)]);
        scene.OpenBox("Trip");

        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Edit, "Start Date")));
        scene.Press(Key.A, KeyModifiers.Control);
        scene.Type("1/4/2000");
        scene.Press(Key.Tab);
        string? end = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Edit, "End Date"))).Value;
        scene.PressButton("Save");

        Assert.Equal("1/6/2000", end);
        Assert.Equal([AllDay("Trip", 1, 4)], scene.Changes.Select(static change => change.After));
    }

    /// <summary>
    /// An end before the start is an error of the field: Enter there and the button that saves leave the editor open and ask the app
    /// for nothing; Enter in a field of a right time does not save either.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, its editor open.
    ///
    /// Steps:
    /// - Press the end's hour and Enter; type 8 and press Enter; press Save.
    ///
    /// Expected:
    /// - The editor is open each time. After 8, "The end is before the start." shows, and after Save the focus is in the fields of the times.
    /// - No change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task EndBeforeStart_IsNotSaved()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)]);
        scene.OpenBox("A");

        scene.PressSegment("Hour", 1);
        scene.Press(Key.Enter);
        Assert.NotNull(scene.Dialog);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Text, "The end is before the start."));
        scene.PressSegment("Hour", 1);
        scene.Type("8");
        scene.Press(Key.Enter);
        _ = Assert.Single(scene.App.FindByRole(SemanticsRole.Text, "The end is before the start."));
        scene.PressButton("Save");

        Assert.NotNull(scene.Dialog);
        Assert.Equal(SemanticsRole.SpinButton, scene.Focused.Role);
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// What the app refuses keeps the editor open and shows the app's text as an alert, a new one each time, for a new appointment,
    /// a change, and a deletion.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00; an app that refuses everything with "Full".
    ///
    /// Steps:
    /// - Open the editor of Tuesday 9:00, press Save twice, and cancel.
    /// - Open the one of A, type a title, press Save, then Delete.
    ///
    /// Expected:
    /// - One alert named Full after each of the four presses, of another node each time; the editor stays open with its values.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Refused_StaysOpen()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)], refuse: "Full");
        List<Handle<UiNode>> alerts = [];
        void Read()
        {
            Assert.NotNull(scene.Dialog);
            alerts.Add(Assert.Single(scene.App.FindByRole(SemanticsRole.Alert, "Full")).Node);
        }

        (int x, int y) = scene.TuesdayNine();
        scene.PressTwice(x, y);
        scene.PressButton("Save");
        Read();
        scene.PressButton("Save");
        Read();
        scene.PressButton("Cancel");
        scene.OpenBox("A");
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Alert));
        scene.Type("B");
        scene.PressButton("Save");
        Read();
        scene.PressButton("Delete");
        Read();

        Assert.Equal(4, alerts.Distinct().Count());
        Assert.Equal((2, 1, 1), (scene.Created.Count, scene.Changes.Count, scene.Deleted.Count));
        Assert.Contains(
            "B",
            scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Edit, "Title"))).Value!,
            StringComparison.Ordinal
        );
    }

    /// <summary>
    /// The button that cancels and Escape change nothing, and the focus goes back to the appointment.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, its editor open.
    ///
    /// Steps:
    /// - Type a title; press Cancel, or Escape.
    ///
    /// Expected:
    /// - No request to the app, no dialog, and the focus on A.
    /// </remarks>
    /// <param name="closing">What closes the editor.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Closing.CancelButton)]
    [InlineData(Closing.Escape)]
    public async Task Cancelled_ChangesNothing(Closing closing)
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)]);
        scene.OpenBox("A");
        scene.Type("B");
        if (closing == Closing.Escape)
        {
            scene.Press(Key.Escape);
        }
        else
        {
            scene.PressButton("Cancel");
        }

        Assert.Null(scene.Dialog);
        Assert.Equal((0, 0, 0), (scene.Created.Count, scene.Changes.Count, scene.Deleted.Count));
        Assert.StartsWith("A, ", scene.Focused.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// The button that deletes asks the app at once, and the next appointment of the day takes the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A and B on Monday, one after the other.
    ///
    /// Steps:
    /// - Open the editor of A and press Delete.
    ///
    /// Expected:
    /// - A is deleted with no other question, the dialog is gone, and B has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Delete_AsksTheApp()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10), At("B", 11, 12)]);
        scene.OpenBox("A");
        scene.PressButton("Delete");

        Assert.Equal([At("A", 9, 10)], scene.Deleted);
        Assert.Null(scene.Dialog);
        Assert.StartsWith("B, ", scene.Focused.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// A save with nothing changed closes the editor and asks the app for nothing, whatever the times are.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A of 9:00 to 10:00; one of whole days; one of whole days that ends as it starts, which its fields show as one day; and one
    ///   with seconds, which its fields do not show.
    ///
    /// Steps:
    /// - Open its editor, go through the fields of the start and the end with Tab, and press Save.
    ///
    /// Expected:
    /// - No change, and no dialog.
    /// </remarks>
    /// <param name="kind">Which appointment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Unchanged_AsksForNothing(int kind)
    {
        Appointment<string> one = kind switch
        {
            0 => At("A", 9, 10),
            1 => AllDay("A", 0, 2),
            2 => AllDay("A", 0, 0),
            _ => At("A", 9, 10) with { Start = Monday.AddHours(9).AddSeconds(20) },
        };
        await using Scene scene = await Scene.StartAsync([one]);
        scene.OpenBox("A");
        for (int i = 0; i < 4; i++)
        {
            scene.Press(Key.Tab);
        }

        scene.PressButton("Save");

        Assert.Null(scene.Dialog);
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// The switch of the whole days gives the days the times touch, and turned back gives the times there were; an appointment that
    /// had none gets 9:00 to 10:00.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A of Monday 22:00 to Tuesday 1:00, one that ends at midnight, or one of all of Monday and Tuesday.
    ///
    /// Steps:
    /// - Open its editor and press the switch, as many times as the case says; press Save.
    ///
    /// Expected:
    /// - Once on the first: all of Monday and Tuesday. Once on the second: all of Monday. Twice on the first: no change. Once on the
    ///   third: Monday 9:00 to Tuesday 10:00.
    /// </remarks>
    /// <param name="allDay">Whether the appointment is of whole days.</param>
    /// <param name="from">The hour it starts, or its first day.</param>
    /// <param name="to">The hour it ends, or the day after its last.</param>
    /// <param name="presses">How many times the switch is pressed.</param>
    /// <param name="start">The hour the change starts, from Monday's midnight; the same as <paramref name="end"/> for no change.</param>
    /// <param name="end">The hour the change ends.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, 22, 25, 1, 0, 48)]
    [InlineData(false, 22, 24, 1, 0, 24)]
    [InlineData(false, 22, 25, 2, 0, 0)]
    [InlineData(true, 0, 2, 1, 9, 34)]
    public async Task AllDay_KeepsTheTimes(bool allDay, int from, int to, int presses, int start, int end)
    {
        Appointment<string> one = allDay ? AllDay("A", from, to) : At("A", from, to);
        await using Scene scene = await Scene.StartAsync([one]);
        scene.OpenByKey("A");
        for (int i = 0; i < presses; i++)
        {
            scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Switch, "All day")));
            scene.Settle();
        }

        scene.PressButton("Save");

        Appointment<string>[] expected = start == end ? [] : [At("A", start, end) with { AllDay = !allDay }];
        Assert.Equal(expected, scene.Changes.Select(static change => change.After));
    }

    /// <summary>
    /// The days of an appointment over a midnight that are made one while the switch is on give it an end in the next day when the
    /// switch is turned off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A of Monday 22:00 to Tuesday 1:00, its editor open.
    ///
    /// Steps:
    /// - Press the switch; type Monday as the last day; press the switch and Save.
    ///
    /// Expected:
    /// - The times are what they were: no change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AllDay_OfOneDay_EndsInTheNext()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 22, 25)]);
        scene.OpenByKey("A");
        void Turn()
        {
            scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Switch, "All day")));
            scene.Settle();
        }

        Turn();
        scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.Edit, "End Date")));
        scene.Press(Key.A, KeyModifiers.Control);
        scene.Type("1/3/2000");
        Turn();
        scene.PressButton("Save");

        Assert.Null(scene.Dialog);
        Assert.Empty(scene.Changes);
    }

    /// <summary>
    /// The choice of the category has none first, then the app's, then the appointment's own when it is none of them; without
    /// categories there is no choice, and the appointment keeps its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A of the category Travel; an app with the categories Work and Home, or with none.
    ///
    /// Steps:
    /// - Open its editor and the choice, and choose Home; without categories, type a title. Press Save.
    ///
    /// Expected:
    /// - The choices None, Work, Home, and Travel; the change has Home.
    /// - Without categories: no choice, and the change has Travel.
    /// </remarks>
    /// <param name="hasCategories">Whether the app gives categories.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Category_IsChosen(bool hasCategories)
    {
        var travel = new AppointmentCategory("Travel", Color.FromRgb(0xCA5010));
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10) with { Category = travel }], o =>
            hasCategories ? o : o with { Categories = [] }
        );
        scene.OpenBox("A");
        if (hasCategories)
        {
            scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.ComboBox, "Category")));
            scene.Settle();
            Assert.Equal(
                ["None", "Work", "Home", "Travel"],
                scene.App.FindByRole(SemanticsRole.ListBoxItem).Select(e => scene.App.AccessibilityOf(e).Name)
            );
            scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.ListBoxItem, "Home")));
            scene.Settle();
        }
        else
        {
            Assert.Empty(scene.App.FindByRole(SemanticsRole.ComboBox));
            scene.Type("B");
        }

        scene.PressButton("Save");

        Assert.Equal([hasCategories ? Home : travel], scene.Changes.Select(static change => change.After.Category));
    }

    /// <summary>
    /// A schedule with resources lets any of them be chosen in the order the app gives them, and keeps the keys of others; one with
    /// none has no choice, and the appointment keeps its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A of Bob and of x, a key the app does not give; a timeline of the week with Ann, Bob, and Cid, or the week of days with none.
    ///
    /// Steps:
    /// - Open A's editor; with resources, read the choices, choose Cid and Ann, and leave Bob out; without, type a title. Press Save.
    ///
    /// Expected:
    /// - The choices Ann, Bob, and Cid, Bob's chosen; the change has x, Ann, and Cid.
    /// - Without resources: no choice, and the change has A's own list.
    /// </remarks>
    /// <param name="hasResources">Whether the app gives resources.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Resources_AreChosen(bool hasResources)
    {
        string[] own = ["b", "x"];
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10) with { Resources = own }], o =>
            hasResources ? Timeline(o) with { Resources = static () => [new("a", "Ann"), new("b", "Bob"), new("c", "Cid")] } : o
        );
        scene.OpenBox("A");
        if (hasResources)
        {
            IReadOnlyList<Element> items = scene.App.FindByRole(SemanticsRole.ListBoxItem);
            Assert.Equal(["Ann", "Bob", "Cid"], items.Select(e => scene.App.AccessibilityOf(e).Name));
            Assert.Equal([false, true, false], items.Select(e => scene.App.AccessibilityOf(e).States.HasFlag(SemanticsStates.Selected)));
            foreach (string name in new[] { "Cid", "Ann", "Bob" })
            {
                scene.App.Pointer.Click(Assert.Single(scene.App.FindByRole(SemanticsRole.ListBoxItem, name)));
                scene.Settle();
            }
        }
        else
        {
            Assert.Empty(scene.App.FindByRole(SemanticsRole.ListBoxItem));
            scene.Type("B");
        }

        scene.PressButton("Save");

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        if (hasResources)
        {
            Assert.Equal(["x", "a", "c"], change.After.Resources);
        }
        else
        {
            Assert.Same(own, change.After.Resources);
        }
    }

    /// <summary>
    /// An appointment whose resources a drag put in an order that is not the app's is saved unchanged with no change.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A of Ann and Bob, in a timeline of the week with Ann, Bob, and Cid.
    ///
    /// Steps:
    /// - Drag A from Ann's row to Cid's and release; open A's editor and press Save.
    ///
    /// Expected:
    /// - One change, from the drag, with Cid and Bob in that order; none from the editor, and no dialog.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Resources_InTheOrderOfADrag_AreSavedUnchanged()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10) with { Resources = ["a", "b"] }], o =>
            Timeline(o) with
            {
                Resources = static () => [new("a", "Ann"), new("b", "Bob"), new("c", "Cid")],
            }
        );
        Rect[] boxes =
        [
            .. scene
                .App.FindByRole(SemanticsRole.ListItem)
                .Where(e => scene.App.AccessibilityOf(e).Name!.StartsWith("A, ", StringComparison.Ordinal))
                .Select(e => scene.App.Tree.WindowBoxOf(e.Node))
                .OrderBy(static box => box.Y),
        ];
        (int x, int y) = ((int)(boxes[0].X + (boxes[0].Width / 4)), (int)(boxes[0].Y + (boxes[0].Height / 2)));
        int cid = y + (int)(2 * (boxes[1].Y - boxes[0].Y));

        scene.App.Pointer.Move(x, y);
        scene.App.Pointer.Down();
        scene.App.Pointer.Move(x, y + 10);
        scene.App.Pointer.Move(x, cid);
        scene.App.Pointer.Up();
        scene.Settle();
        scene.OpenBox("A");
        scene.PressButton("Save");

        AppointmentChange<string> change = Assert.Single(scene.Changes);
        Assert.Equal(["c", "b"], change.After.Resources);
        Assert.Null(scene.Dialog);
    }

    /// <summary>
    /// The editor opens only for what the app takes, and not where the app has its own: each function lets its own part open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, read only or not, in a schedule with the functions of the case, and with those of a series, which open nothing:
    ///   the editor saves with the function for a change.
    ///
    /// Steps:
    /// - Press A twice; close a dialog there is; press Tuesday 9:00 twice.
    ///
    /// Expected:
    /// - The dialogs of the case, and with an <c>OpenEditor</c> two calls of it and no dialog, for an appointment that is read only
    ///   too.
    /// </remarks>
    /// <param name="change">Whether the app has a function for a change.</param>
    /// <param name="create">Whether the app has a function for a new appointment.</param>
    /// <param name="own">Whether the app has an editor of its own.</param>
    /// <param name="readOnly">Whether A is read only.</param>
    /// <param name="existing">Whether the dialog opens for A.</param>
    /// <param name="made">Whether the dialog opens for a new appointment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, true, false, false, true, true)]
    [InlineData(true, false, false, false, true, false)]
    [InlineData(false, true, false, false, false, true)]
    [InlineData(false, false, false, false, false, false)]
    [InlineData(true, true, false, true, false, true)]
    [InlineData(true, true, true, false, false, false)]
    [InlineData(true, true, true, true, false, false)]
    public async Task Opens_ForWhatTheAppTakes(bool change, bool create, bool own, bool readOnly, bool existing, bool made)
    {
        List<AppointmentRequest<string>> asked = [];
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10) with { ReadOnly = readOnly }], o =>
            o with
            {
                Change = change ? o.Change : null,
                Create = create ? o.Create : null,
                OpenEditor = own ? asked.Add : null,
                Series = static _ => null,
                ChangeSeries = static _ => null,
            }
        );
        (int x, int y) = scene.TuesdayNine();
        scene.OpenBox("A");
        string? first = scene.Dialog;
        if (first is not null)
        {
            scene.Press(Key.Escape);
        }

        scene.PressTwice(x, y);

        Assert.Equal((existing ? "Edit appointment" : null, made ? "New appointment" : null), (first, scene.Dialog));
        Assert.Equal(own ? 2 : 0, asked.Count);
    }

    /// <summary>
    /// The focus goes with the appointment the editor moved or deleted, not to one that came to its day in the same update, whose box
    /// does not take the edited one's place (Issue #2074's reuse of the boxes).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, with the focus, and B on Tuesday at the same hours. The app writes each change and each deletion
    ///   together with a new appointment, C, at A's times.
    ///
    /// Steps:
    /// - Open the editor of A with Enter. Give the start the 5th and press Save; or press Delete.
    ///
    /// Expected:
    /// - After the change, A on Wednesday has the focus and is selected. After the deletion, C has not, and nothing is selected.
    /// </remarks>
    /// <param name="deletes">Whether A is deleted.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherComes_TheFocusStaysWithTheEdited(bool deletes)
    {
        Scene scene = null!;
        scene = await Scene.StartAsync([At("A", 9, 10), At("B", 9, 10, day: 1)], given =>
            given with
            {
                Change = change =>
                {
                    scene.Data.Set([change.After, At("B", 9, 10, day: 1), At("C", 9, 10)]);
                    return null;
                },
                Delete = _ =>
                {
                    scene.Data.Set([At("B", 9, 10, day: 1), At("C", 9, 10)]);
                    return null;
                },
            }
        );
        await using Scene ends = scene;
        scene.FocusBox("A");
        scene.Press(Key.Enter);
        if (deletes)
        {
            scene.PressButton("Delete");
        }
        else
        {
            scene.PressSegment("Day", 0);
            scene.Type("5");
            scene.PressButton("Save");
        }

        Assert.Null(scene.Dialog);
        string focused = scene.Focused.Name ?? string.Empty;
        if (deletes)
        {
            Assert.False(focused.StartsWith('C'), focused);
            Assert.Null(scene.Selected.Get());
        }
        else
        {
            Assert.StartsWith("A", focused, StringComparison.Ordinal);
            Assert.Equal(At("A", 9, 10, day: 2), scene.Selected.Get());
        }
    }

    /// <summary>
    /// The focus does not come back to an appointment that took the place of the edited one while the editor was open.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, its editor opened with Enter: the mouse is not on A, which would keep its box too.
    ///
    /// Steps:
    /// - Write data that has C at A's times in place of A; press Escape.
    ///
    /// Expected:
    /// - The dialog is closed, and C does not have the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AnotherInItsPlace_DoesNotTakeTheFocus()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)]);
        scene.OpenByKey("A");
        scene.Data.Set([At("C", 9, 10)]);
        scene.Settle();
        scene.Press(Key.Escape);

        Assert.Null(scene.Dialog);
        string focused = scene.Focused.Name ?? string.Empty;
        Assert.False(focused.StartsWith('C'), focused);
    }

    /// <summary>
    /// Where the app takes no new appointment, the keys stretch no times from the slot: there is nothing to ask for them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule with a function for a change; with or without one for a new appointment.
    ///
    /// Steps:
    /// - Press Tuesday 9:00, then Shift+Down; read the slot's name before and after.
    ///
    /// Expected:
    /// - The name differs only with the function for a new appointment.
    /// </remarks>
    /// <param name="create">Whether the app has a function for a new appointment.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ShiftArrow_StretchesOnlyWithCreate(bool create)
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)], o => create ? o : o with { Create = null });
        (int x, int y) = scene.TuesdayNine();
        scene.App.Pointer.Click(x, y);
        scene.Settle();
        string? before = scene.Focused.Name;
        scene.Press(Key.Down, KeyModifiers.Shift);

        Assert.NotNull(before);
        Assert.Equal(create, before != scene.Focused.Name);
    }

    /// <summary>
    /// The editor of an appointment that goes from the app's data stays open, and its save still asks the app.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on Monday, 9:00 to 10:00, its editor open.
    ///
    /// Steps:
    /// - Take A out of the data; type a title and press Save.
    ///
    /// Expected:
    /// - The dialog is open until Save, which asks for one change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppointmentGone_KeepsTheEditor()
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)]);
        scene.OpenBox("A");
        scene.Data.Set([]);
        scene.Settle();
        Assert.NotNull(scene.Dialog);
        scene.Type("B");
        scene.PressButton("Save");

        Assert.Null(scene.Dialog);
        _ = Assert.Single(scene.Changes);
    }

    /// <summary>
    /// In a month, Enter and a second press on a free day open the editor of a new appointment of that whole day (row SC3's
    /// "開く時と消す時").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The month of January 2000, with A on Monday the 3rd, whose box gives the places: Tuesday is one column to its right.
    ///
    /// Steps:
    /// - Press Tuesday, then Enter; or press it twice. Press Enter in the title.
    ///
    /// Expected:
    /// - A dialog named New appointment, whose switch All day is on.
    /// - Create gets the whole of Tuesday with an empty title; the dialog is gone, and Tuesday has the focus.
    /// </remarks>
    /// <param name="opening">What opens the editor.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Opening.Enter)]
    [InlineData(Opening.SecondPress)]
    public async Task Month_NewDay_IsSaved(Opening opening)
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10)], Month);
        (int x, int y) = scene.TuesdayNine();
        if (opening == Opening.Enter)
        {
            scene.App.Pointer.Click(x, y);
            scene.Press(Key.Enter);
        }
        else
        {
            scene.PressTwice(x, y);
        }

        Assert.Equal("New appointment", scene.Dialog);
        Assert.Equal((SemanticsRole.Edit, "Title"), scene.Focused);
        Assert.True(
            scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Switch, "All day"))).States.HasFlag(SemanticsStates.Checked)
        );
        scene.Press(Key.Enter);

        Assert.Equal([new AppointmentDraft(string.Empty, Monday.AddDays(1), Monday.AddDays(2), true, null)], scene.Created);
        Assert.Null(scene.Dialog);
        Assert.Equal(SemanticsRole.GridCell, scene.Focused.Role);
        Assert.Contains("January 4", scene.Focused.Name!, StringComparison.Ordinal);
    }

    /// <summary>
    /// In a month and in a timeline, the editor of an appointment moves it to another day, where the focus goes with it, and deletes it, after which
    /// the next one of its day has the focus.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The month of January 2000, or the timeline of the week, with A and B on Monday the 3rd. The 5th is out of the timeline's view.
    ///
    /// Steps:
    /// - Press Enter on A; type the 5th as the start's day and press Save, or press Delete.
    ///
    /// Expected:
    /// - One change to the 5th at the same times, with the focus on A; or one deletion, with the focus on B.
    /// </remarks>
    /// <param name="timeline">Whether it is the timeline.</param>
    /// <param name="deletes">Whether the button that deletes is pressed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task MonthOrTimeline_Appointment_IsMovedOrDeleted(bool timeline, bool deletes)
    {
        await using Scene scene = await Scene.StartAsync([At("A", 9, 10), At("B", 11, 12)], timeline ? Timeline : Month);
        scene.OpenByKey("A");
        Assert.Equal("Edit appointment", scene.Dialog);
        if (deletes)
        {
            scene.PressButton("Delete");
        }
        else
        {
            scene.PressSegment("Day", 0);
            scene.Type("5");
            scene.PressButton("Save");
        }

        Assert.Null(scene.Dialog);
        Assert.Equal<Appointment<string>>(deletes ? [] : [At("A", 9, 10, day: 2)], scene.Changes.Select(static change => change.After));
        Assert.Equal<Appointment<string>>(deletes ? [At("A", 9, 10)] : [], scene.Deleted);
        Assert.Equal(SemanticsRole.ListItem, scene.Focused.Role);
        Assert.StartsWith(deletes ? "B" : "A", scene.Focused.Name!, StringComparison.Ordinal);
    }

    /// <summary>
    /// An appointment in the list of all of a month's day opens in the editor, and Escape gives the focus back to the day's button.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The month of January 2000, with twelve appointments on Monday the 3rd, more than its lines.
    ///
    /// Steps:
    /// - Press the day's button of the others; press the last appointment of the list twice; press Escape.
    ///
    /// Expected:
    /// - The editor has the title of that appointment. After Escape no dialog is open, and the button has the focus.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Month_ListOfADay_OpensTheEditor()
    {
        await using Scene scene = await Scene.StartAsync([.. Enumerable.Range(0, 12).Select(static i => At($"T{i:00}", 8 + i, 9 + i))], Month);
        Element more = scene
            .App.FindByRole(SemanticsRole.Button)
            .Single(e => scene.App.AccessibilityOf(e).Name!.Contains("January 3", StringComparison.Ordinal));
        string name = scene.App.AccessibilityOf(more).Name!;
        scene.App.Pointer.Click(more);
        scene.Settle();
        scene.OpenBox("T11");

        Assert.Equal("Edit appointment", scene.Dialog);
        Assert.Equal("T11", scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Edit, "Title"))).Value);
        scene.Press(Key.Escape);
        Assert.Null(scene.Dialog);
        Assert.Equal((SemanticsRole.Button, name), scene.Focused);
    }

    /// <summary>
    /// The editor in each variant, with whole days, with an error of the times, with what the app refused, and with the resources of
    /// a timeline.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a schedule in a window of 960 by 640 with Dentist on Monday, 14:00 to 15:00 of the category Home and Room 2, or all of
    ///   Monday; for the resources, a timeline of the week with Room 1, Room 2, and Room 3.
    ///
    /// Steps:
    /// - Open its editor; type an end of 1 PM and press Enter; or press Save with another title where the app refuses it.
    ///
    /// Expected:
    /// - The frame matches the golden.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="state">What shows: 0 the times, 1 whole days, 2 the error, 3 the refusal, 4 the resources.</param>
    /// <param name="golden">The golden's file name.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, 0, "fluent-schedule-editor-light.png")]
    [InlineData(ThemeVariant.Dark, 0, "fluent-schedule-editor-dark.png")]
    [InlineData(ThemeVariant.HighContrast, 0, "fluent-schedule-editor-high-contrast.png")]
    [InlineData(ThemeVariant.Light, 1, "fluent-schedule-editor-all-day.png")]
    [InlineData(ThemeVariant.Light, 2, "fluent-schedule-editor-error.png")]
    [InlineData(ThemeVariant.Light, 3, "fluent-schedule-editor-refused.png")]
    [InlineData(ThemeVariant.Light, 4, "fluent-schedule-editor-resources-light.png")]
    [InlineData(ThemeVariant.Dark, 4, "fluent-schedule-editor-resources-dark.png")]
    [InlineData(ThemeVariant.HighContrast, 4, "fluent-schedule-editor-resources-high-contrast.png")]
    public async Task Editor_MatchesItsGolden(ThemeVariant variant, int state, string golden)
    {
        Appointment<string> dentist = (state == 1 ? AllDay("Dentist", 0, 1) : At("Dentist", 14, 15)) with { Category = Home, Resources = ["b"] };
        await using Scene scene = await Scene.StartAsync(
            [dentist],
            state == 4 ? o => Timeline(o) with { Resources = static () => [new("a", "Room 1"), new("b", "Room 2"), new("c", "Room 3")] } : null,
            refuse: state == 3 ? "The room is taken at that time." : null,
            appearance: variant switch
            {
                ThemeVariant.Light => Light,
                ThemeVariant.Dark => Dark,
                _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
            },
            draws: true
        );
        scene.OpenBox("Dentist");
        if (state == 2)
        {
            scene.PressSegment("Hour", 1);
            scene.Type("1");
            scene.Press(Key.Enter);
        }
        else if (state == 3)
        {
            scene.Press(Key.End);
            scene.Type(" and lunch");
            scene.Press(Key.Enter);
        }

        await scene.App.MatchesGoldenAsync(golden);
    }

    private static ScheduleOptions<string> Month(ScheduleOptions<string> options) => options with { View = Signal.Create(ScheduleView.Month) };

    private static ScheduleOptions<string> Timeline(ScheduleOptions<string> options) =>
        options with
        {
            View = Signal.Create(ScheduleView.TimelineWeek),
        };

    private static Appointment<string> At(string key, double from, double to, int day = 0) =>
        new(key, key, Monday.AddDays(day).AddHours(from), Monday.AddDays(day).AddHours(to));

    private static Appointment<string> AllDay(string key, int from, int to) =>
        new(key, key, Monday.AddDays(from), Monday.AddDays(to)) { AllDay = true };

    // A schedule whose app has every function of the editor, with what it was asked for.
    private sealed class Scene : IAsyncDisposable
    {
        private Scene(IReadOnlyList<Appointment<string>> data) => Data = Signal.Create(data);

        public HeadlessApp App { get; private set; } = null!;

        public Signal<IReadOnlyList<Appointment<string>>> Data { get; }

        public Signal<Appointment<string>?> Selected { get; } = Signal.Create<Appointment<string>?>(null);

        public List<AppointmentChange<string>> Changes { get; } = [];

        public List<AppointmentDraft> Created { get; } = [];

        public List<Appointment<string>> Deleted { get; } = [];

        // The name of the dialog that is open, or none.
        public string? Dialog => App.FindByRole(SemanticsRole.Dialog) is [var one] ? App.AccessibilityOf(one).Name : null;

        public (SemanticsRole Role, string? Name) Focused
        {
            get
            {
                SemanticsRole[] roles =
                [
                    SemanticsRole.Edit,
                    SemanticsRole.Switch,
                    SemanticsRole.SpinButton,
                    SemanticsRole.ComboBox,
                    SemanticsRole.Button,
                    SemanticsRole.ListItem,
                    SemanticsRole.GridCell,
                ];
                foreach (Element element in roles.SelectMany(role => App.FindByRole(role)))
                {
                    if (element.Node == App.Tree.Focus.Focused)
                    {
                        AccessibilityNodeInfo info = App.AccessibilityOf(element);
                        return (info.Role, info.Name);
                    }
                }

                return default;
            }
        }

        public static async Task<Scene> StartAsync(
            IReadOnlyList<Appointment<string>> data,
            Func<ScheduleOptions<string>, ScheduleOptions<string>>? options = null,
            string? refuse = null,
            SystemAppearance? appearance = null,
            bool draws = false
        )
        {
            var scene = new Scene(data);
            string? Answer(IReadOnlyList<Appointment<string>> after)
            {
                if (refuse is null)
                {
                    scene.Data.Set(after);
                }

                return refuse;
            }

            var given = new ScheduleOptions<string>
            {
                Date = Signal.Create(DateOnly.FromDateTime(Monday)),
                Selected = scene.Selected,
                Categories = [Work, Home],
                Change = change =>
                {
                    scene.Changes.Add(change);
                    return Answer([.. scene.Data.Peek().Select(a => a.Key == change.After.Key ? change.After : a)]);
                },
                Create = draft =>
                {
                    scene.Created.Add(draft);
                    var made = new Appointment<string>("new", draft.Title, draft.Start, draft.End)
                    {
                        AllDay = draft.AllDay,
                        Category = draft.Category,
                    };
                    return Answer([.. scene.Data.Peek(), made]);
                },
                Delete = one =>
                {
                    scene.Deleted.Add(one);
                    return Answer([.. scene.Data.Peek().Where(a => a.Key != one.Key)]);
                },
            };
            given = options?.Invoke(given) ?? given;
            HeadlessOptions window = Options(appearance ?? Light) with { Width = 960, Height = 640, SupportedLocales = [CldrLocales.En] };
            scene.App = await HeadlessApp.StartAsync(
                () => Fluent.Schedule(_ => scene.Data.Get(), given).Width(960).Height(640),
                draws ? window with { Renderer = () => new WarpRenderer() } : window
            );
            scene.Settle();
            return scene;
        }

        public void Settle() => _ = App.PumpAndSettle();

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            _ = App.Keyboard.Press(key, modifiers);
            Settle();
        }

        public void Type(string text)
        {
            _ = App.Keyboard.Type(text);
            Settle();
        }

        public void PressButton(string name)
        {
            App.Pointer.Click(Assert.Single(App.FindByRole(SemanticsRole.Button, name)));
            Settle();
        }

        // A segment of the start (0) or of the end (1).
        public void PressSegment(string name, int side)
        {
            App.Pointer.Click(App.FindByRole(SemanticsRole.SpinButton, name)[side]);
            Settle();
        }

        public void PressTwice(int x, int y)
        {
            App.Pointer.Click(x, y);
            App.Pointer.Down(clickCount: 2);
            App.Pointer.Up();
            Settle();
        }

        public void FocusBox(string title)
        {
            (int x, int y) = Middle(title);
            App.Pointer.Click(x, y);
            Settle();
        }

        public void OpenBox(string title)
        {
            (int x, int y) = Middle(title);
            PressTwice(x, y);
        }

        // For an appointment at hours the schedule does not show yet: the focus scrolls to it.
        public void OpenByKey(string title)
        {
            _ = ElementOf(title).Focus();
            Settle();
            Press(Key.Enter);
        }

        // Tuesday 9:00, one column to the right of A, which starts at Monday 9:00.
        public (int X, int Y) TuesdayNine()
        {
            Rect box = BoxOf("A");
            return ((int)(box.X + (box.Width * 1.5f)), (int)box.Y + 6);
        }

        public ValueTask DisposeAsync()
        {
            Settle();
            return App.DisposeAsync();
        }

        private Element ElementOf(string title) =>
            App.FindByRole(SemanticsRole.ListItem).First(e => App.AccessibilityOf(e).Name!.StartsWith(title, StringComparison.Ordinal));

        private Rect BoxOf(string title) => App.Tree.WindowBoxOf(ElementOf(title).Node);

        private (int X, int Y) Middle(string title)
        {
            Rect box = BoxOf(title);
            return ((int)(box.X + (box.Width / 2)), (int)(box.Y + (Math.Min(box.Height, 40) / 2)));
        }
    }
}
