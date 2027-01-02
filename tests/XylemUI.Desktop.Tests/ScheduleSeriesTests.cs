using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Desktop.Tests.ScheduleScene;

namespace XylemUI.Desktop.Tests;

// The question which occurrences of a repeating appointment a change applies to (row SC7, design §13.1, "予定表の繰り返し", "どの回に効くか
// を選ぶ"), in the window of ScheduleDragTests: the week of Sunday 2000-01-02. The series "a" is every Monday and Wednesday from
// Monday 1999-12-27, 9:00 to 11:00, unless the test says otherwise; its occurrences have the key "a" and their date. The app makes them
// anew from each change of the series.
public sealed class ScheduleSeriesTests
{
    private const string Rule = "FREQ=WEEKLY;BYDAY=MO,WE";
    private const string ThisOne = "This appointment";
    private const string Following = "This and following appointments";
    private const string All = "All appointments";
    private const string FixedDays = "The days of this repeat cannot be changed here.";

    private static readonly DateOnly First = new(1999, 12, 27);

    /// <summary>
    /// The view that the schedule shows.
    /// </summary>
    public enum Shown
    {
        /// <summary>
        /// The days' grid.
        /// </summary>
        Days,

        /// <summary>
        /// The month.
        /// </summary>
        Month,

        /// <summary>
        /// The timeline of the week.
        /// </summary>
        Timeline,
    }

    /// <summary>
    /// How the question ends with no change.
    /// </summary>
    public enum End
    {
        /// <summary>The Escape key.</summary>
        Escape,

        /// <summary>The cancel button.</summary>
        Cancel,

        /// <summary>The app no longer gives the occurrence.</summary>
        Removed,

        /// <summary>The app makes the occurrence read only.</summary>
        ReadOnly,

        /// <summary>The app changes the rule of the series.</summary>
        OtherSeries,

        /// <summary>The app takes the occurrence out of the series.</summary>
        NoSeries,

        /// <summary>The app shows other days.</summary>
        OtherDays,

        /// <summary>The app takes the schedule away.</summary>
        Gone,
    }

    /// <summary>
    /// A drag of an occurrence asks at its release, with the target where it was dropped, and the answer changes the occurrences chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a; the occurrence of Monday 2000-01-03.
    ///
    /// Steps:
    /// - Drag it a day and an hour on; read the dialog; press Down for each case, and Enter.
    ///
    /// Expected:
    /// - Nothing is asked of the app before the answer. The dialog is named by the question and has the three choices, the first of them
    ///   chosen and with the focus. The target stays a day to the right, and the box faint.
    /// - This one goes to the change function; the others go to the one of the series: from Tuesday 2000-01-04, 10:00 to 12:00, on
    ///   Tuesdays and Thursdays, with the earlier ones up to 2000-01-02; or from Tuesday 1999-12-28.
    /// - The focus is on the appointment on Tuesday from 10:00.
    /// </remarks>
    /// <param name="downs">How often Down is pressed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Drag_AsksWhichOccurrences(int downs)
    {
        await using var series = await SeriesScene.StartAsync(Rule);
        ScheduleScene scene = series.Scene;
        Element dragged = scene.Box("a");
        Rect box = scene.BoxOf("a");
        (int x, int y) = scene.Middle("a");
        Appointment<string> before = scene.Data.Peek()[0];

        scene.Drag((x, y), (x + 100, y + 48));
        (int, int) early = (scene.Changes.Count, series.Changes.Count);
        Rect target = Assert.Single(scene.Targets());
        float opacity = scene.OpacityOf(dragged);
        string title = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Dialog))).Name!;
        List<string> choices = series.Choices();
        AccessibilityNodeInfo first = series.FocusedChoice();
        series.Answer(downs);

        Assert.Equal((0, 0), early);
        Assert.Equal((box.X + 100, box.Y + 48, 0.4f), (target.X, target.Y, opacity));
        Assert.Equal("Which appointments do you want to change?", title);
        Assert.Equal([ThisOne, Following, All], choices);
        Assert.Equal((ThisOne, true), (first.Name, first.States.HasFlag(SemanticsStates.Checked)));
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Dialog));
        Assert.Empty(scene.Targets());
        DateTime tuesday = Monday.AddDays(1).ToDateTime(new TimeOnly(10, 0));
        Appointment<string> after = before with { Start = tuesday, End = tuesday.AddHours(2) };
        if (downs == 0)
        {
            Assert.Equal(new AppointmentChange<string>(before, after), Assert.Single(scene.Changes));
            Assert.Empty(series.Changes);
        }
        else
        {
            Assert.Empty(scene.Changes);
            Assert.Equal(
                downs == 1
                    ? new AppointmentSeriesChange<string>(
                        before,
                        RecurrenceScope.Following,
                        Draft(First, 9, Rule),
                        Draft(Monday.AddDays(1), 10, "FREQ=WEEKLY;BYDAY=TU,TH"),
                        Draft(First, 9, Rule + ";UNTIL=20000102")
                    )
                    : new AppointmentSeriesChange<string>(
                        before,
                        RecurrenceScope.All,
                        Draft(First, 9, Rule),
                        Draft(First.AddDays(1), 10, "FREQ=WEEKLY;BYDAY=TU,TH"),
                        null
                    ),
                Assert.Single(series.Changes)
            );
        }

        Assert.StartsWith("a, 10:00", scene.Focused.Name, StringComparison.Ordinal);
        Assert.Contains("Tuesday, January 4, 2000", scene.Focused.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// A drag of an occurrence's lower edge asks too, and the answer changes the length of the occurrences chosen.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, 9:00 to 11:00; the occurrence of Monday 2000-01-03.
    ///
    /// Steps:
    /// - Drag its lower edge an hour down; read the choices; press Down twice, and Enter.
    ///
    /// Expected:
    /// - The three choices. The function of the series gets all of them from 9:00 to 12:00, from the first date and with the rule they had;
    ///   the change function gets nothing.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Resize_AsksWhichOccurrences()
    {
        await using var series = await SeriesScene.StartAsync(Rule);
        ScheduleScene scene = series.Scene;
        Rect box = scene.BoxOf("a");
        int x = (int)(box.X + (box.Width / 2));
        int y = (int)(box.Y + box.Height) - 2;

        scene.Drag((x, y), (x, y + 48));
        List<string> choices = series.Choices();
        series.Answer(2);

        Assert.Equal([ThisOne, Following, All], choices);
        Assert.Empty(scene.Changes);
        AppointmentSeriesChange<string> change = Assert.Single(series.Changes);
        AppointmentDraft before = Draft(First, 9, Rule);
        Assert.Equal((RecurrenceScope.All, before, before with { End = before.End.AddHours(1) }), (change.Scope, change.Before, change.After));
    }

    /// <summary>
    /// The Delete key asks too, and what is chosen goes to the function of the one or of the series.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, and b on Monday, 12:00 to 13:00, in the days' grid, the month, or the timeline of the week; the focus on
    ///   Monday's a.
    ///
    /// Steps:
    /// - Press Delete, Down for each case, and Enter.
    ///
    /// Expected:
    /// - The dialog asks which to delete. This one goes to the delete function; the others to the one of the series with no appointment
    ///   after it, and the earlier ones up to 2000-01-02 for the following ones.
    /// - The focus goes to b.
    /// </remarks>
    /// <param name="downs">How often Down is pressed.</param>
    /// <param name="shown">Which view the schedule shows.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0, Shown.Days)]
    [InlineData(1, Shown.Days)]
    [InlineData(2, Shown.Days)]
    [InlineData(0, Shown.Month)]
    [InlineData(1, Shown.Month)]
    [InlineData(2, Shown.Month)]
    [InlineData(0, Shown.Timeline)]
    [InlineData(1, Shown.Timeline)]
    [InlineData(2, Shown.Timeline)]
    public async Task Delete_AsksWhichOccurrences(int downs, Shown shown)
    {
        await using var series = await SeriesScene.StartAsync(
            Rule,
            options =>
                shown == Shown.Days
                    ? options
                    : options with
                    {
                        View = Signal.Create(shown == Shown.Month ? ScheduleView.Month : ScheduleView.TimelineWeek),
                    },
            [At("b", 12, 13)]
        );
        ScheduleScene scene = series.Scene;
        Appointment<string> before = scene.Data.Peek()[0];
        _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Box("a").Node);

        scene.App.Keyboard.Press(Key.Delete);
        _ = scene.App.PumpAndSettle();
        string title = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Dialog))).Name!;
        int early = series.Deleted.Count + series.Changes.Count;
        series.Answer(downs);

        Assert.Equal(("Which appointments do you want to delete?", 0), (title, early));
        if (downs == 0)
        {
            Assert.Equal(before, Assert.Single(series.Deleted));
            Assert.Empty(series.Changes);
        }
        else
        {
            AppointmentDraft? earlier = downs == 1 ? Draft(First, 9, Rule + ";UNTIL=20000102") : null;
            RecurrenceScope scope = downs == 1 ? RecurrenceScope.Following : RecurrenceScope.All;
            Assert.Equal(new(before, scope, Draft(First, 9, Rule), null, earlier), Assert.Single(series.Changes));
            Assert.Empty(series.Deleted);
        }

        Assert.StartsWith("b, ", scene.Focused.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// A question that ends with no answer changes nothing, and puts the appointment back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, whose Monday was dragged to Tuesday or, in the second theory's half, is to be deleted.
    ///
    /// Steps:
    /// - Choose all, and end the question each way.
    ///
    /// Expected:
    /// - No function is called, and there is no dialog, no target, and no faint box. The focus is on Monday's a, or on the slot of its
    ///   time where the app took the occurrence away.
    /// </remarks>
    /// <param name="end">How it ends.</param>
    /// <param name="deletes">Whether the Delete key asked.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(End.Escape, false)]
    [InlineData(End.Escape, true)]
    [InlineData(End.Cancel, false)]
    [InlineData(End.Removed, false)]
    [InlineData(End.Removed, true)]
    [InlineData(End.ReadOnly, false)]
    [InlineData(End.OtherSeries, false)]
    [InlineData(End.OtherSeries, true)]
    [InlineData(End.NoSeries, false)]
    [InlineData(End.NoSeries, true)]
    [InlineData(End.OtherDays, false)]
    [InlineData(End.Gone, false)]
    public async Task Question_WithNoAnswer_ChangesNothing(End end, bool deletes)
    {
        await using var series = await SeriesScene.StartAsync(Rule);
        ScheduleScene scene = series.Scene;
        (int x, int y) = scene.Middle("a");
        IReadOnlyList<Appointment<string>> data = scene.Data.Peek();
        if (deletes)
        {
            _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Box("a").Node);
            scene.App.Keyboard.Press(Key.Delete);
            _ = scene.App.PumpAndSettle();
        }
        else
        {
            scene.Drag((x, y), (x + 100, y));
        }

        _ = Assert.Single(scene.App.FindByRole(SemanticsRole.Dialog));
        scene.App.Keyboard.Press(Key.Up);
        switch (end)
        {
            case End.Escape:
                scene.App.Keyboard.Press(Key.Escape);
                break;
            case End.Cancel:
                scene.App.Pointer.Click(scene.App.FindByRole(SemanticsRole.Button, "Cancel")[0]);
                break;
            case End.Removed:
                scene.Data.Set([.. data.Skip(1)]);
                break;
            case End.ReadOnly:
                scene.Data.Set([data[0] with { ReadOnly = true }, .. data.Skip(1)]);
                break;
            case End.OtherSeries:
                series.Series = Draft(First, 9, "FREQ=DAILY");
                scene.Data.Set([.. data]);
                break;
            case End.NoSeries:
                scene.Data.Set([data[0] with { Repeats = false }, .. data.Skip(1)]);
                break;
            case End.OtherDays:
                scene.Date.Set(Monday.AddDays(7));
                break;
            default:
                scene.Shown.Set(false);
                break;
        }

        _ = scene.App.PumpAndSettle();

        Assert.Equal((0, 0, 0), (scene.Changes.Count, series.Changes.Count, series.Deleted.Count));
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Dialog));
        Assert.Empty(scene.Targets());
        if (end is End.Gone or End.OtherDays)
        {
            return;
        }

        Assert.Equal(1f, scene.OpacityOf("a"));
        Assert.Equal(end == End.Removed ? SemanticsRole.GridCell : SemanticsRole.ListItem, scene.Focused.Role);
        Assert.Contains("Monday, January 3, 2000", scene.Focused.Name, StringComparison.Ordinal);
        Assert.Contains("9:00", scene.Focused.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// The occurrence that the app moves while the user is asked takes the target along, and the answer is for its new times.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, whose Monday was dragged to Tuesday.
    ///
    /// Steps:
    /// - Give Monday's occurrence an hour later; press Enter.
    ///
    /// Expected:
    /// - The target is an hour lower, and the change is from Monday 10:00 to Tuesday 10:00.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Question_FollowsTheOccurrence()
    {
        await using var series = await SeriesScene.StartAsync(Rule);
        ScheduleScene scene = series.Scene;
        (int x, int y) = scene.Middle("a");
        scene.Drag((x, y), (x + 100, y));
        Rect target = Assert.Single(scene.Targets());
        Appointment<string> moved = scene.Data.Peek()[0];
        moved = moved with { Start = moved.Start.AddHours(1), End = moved.End.AddHours(1) };

        scene.Data.Set([moved, .. scene.Data.Peek().Skip(1)]);
        _ = scene.App.PumpAndSettle();
        Rect lower = Assert.Single(scene.Targets());
        series.Answer(0);

        Assert.Equal((target.X, target.Y + 48), (lower.X, lower.Y));
        Assert.Equal(new(moved, moved with { Start = moved.Start.AddDays(1), End = moved.End.AddDays(1) }), Assert.Single(scene.Changes));
    }

    /// <summary>
    /// The answer asks the app again whether the occurrence may go to its new times: what the app refuses by then is not applied.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, whose Monday was dragged to Tuesday, in an app that takes no change to 10:00 or, for the other case, that takes
    ///   none once the user is asked.
    ///
    /// Steps:
    /// - Give Monday's occurrence an hour later, or leave the data; choose this one or all, and press Enter.
    ///
    /// Expected:
    /// - The app was asked last about the times that the answer is for. No function is called; there is no dialog and no target, and
    ///   the focus is on Monday's a, which is not faint.
    /// </remarks>
    /// <param name="moves">Whether the app moves the occurrence.</param>
    /// <param name="downs">How often Down is pressed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, 0)]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    public async Task Answer_ForTimesTheAppRefusesByThen_ChangesNothing(bool moves, int downs)
    {
        bool closed = false;
        List<AppointmentChange<string>> asked = [];
        await using var series = await SeriesScene.StartAsync(Rule, options =>
            options with
            {
                CanChange = change =>
                {
                    asked.Add(change);
                    return !closed && change.After.Start.Hour != 10;
                },
            }
        );
        ScheduleScene scene = series.Scene;
        (int x, int y) = scene.Middle("a");
        scene.Drag((x, y), (x + 100, y));
        _ = Assert.Single(scene.App.FindByRole(SemanticsRole.Dialog));
        Appointment<string> now = scene.Data.Peek()[0];
        if (moves)
        {
            now = now with { Start = now.Start.AddHours(1), End = now.End.AddHours(1) };
            scene.Data.Set([now, .. scene.Data.Peek().Skip(1)]);
            _ = scene.App.PumpAndSettle();
        }

        closed = !moves;
        asked.Clear();
        series.Answer(downs);

        Assert.Equal(new(now, now with { Start = now.Start.AddDays(1), End = now.End.AddDays(1) }), Assert.Single(asked));
        Assert.Equal((0, 0), (scene.Changes.Count, series.Changes.Count));
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Dialog));
        Assert.Empty(scene.Targets());
        Assert.Equal(1f, scene.OpacityOf("a"));
        Assert.Equal(scene.Box("a").Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// The app's own editor is asked for once the user has chosen the occurrences, with the first of them and their rule; one that is
    /// read only, or a question cancelled, is not chosen for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, in an app with its own editor and no function for the change of one.
    ///
    /// Steps:
    /// - Enter on Monday's occurrence, and Escape; Enter again, and the answer of the case. Make it read only, and press Enter.
    ///
    /// Expected:
    /// - The question about a change, and two requests: the first with the scope chosen, and the occurrence's own values without a
    ///   rule, those of the series from Monday, or those of its first; the second, with no question, with no scope.
    /// </remarks>
    /// <param name="downs">How often Down is pressed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task OwnEditor_GetsTheOccurrencesChosen(int downs)
    {
        List<AppointmentRequest<string>> asked = [];
        await using var series = await SeriesScene.StartAsync(Rule, options => options with { Change = null, OpenEditor = asked.Add });
        ScheduleScene scene = series.Scene;
        Appointment<string> monday = scene.Data.Peek()[0];
        _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Box("a").Node);
        scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        string title = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Dialog))).Name!;
        List<string> choices = series.Choices();
        scene.App.Keyboard.Press(Key.Escape);
        _ = scene.App.PumpAndSettle();
        int early = asked.Count;
        scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();
        series.Answer(downs);
        Appointment<string> fixedOne = monday with { ReadOnly = true };
        scene.Data.Set([fixedOne, .. scene.Data.Peek().Skip(1)]);
        _ = scene.App.PumpAndSettle();
        scene.App.Keyboard.Press(Key.Enter);
        _ = scene.App.PumpAndSettle();

        Assert.Equal(("Which appointments do you want to change?", 0), (title, early));
        Assert.Equal([ThisOne, Following, All], choices);
        var own = new AppointmentDraft(monday.Title, monday.Start, monday.End, false, monday.Category);
        AppointmentDraft draft = downs switch
        {
            0 => own,
            1 => series.Series with { Start = monday.Start, End = monday.End },
            _ => series.Series,
        };
        RecurrenceScope scope = downs switch
        {
            0 => RecurrenceScope.This,
            1 => RecurrenceScope.Following,
            _ => RecurrenceScope.All,
        };
        Assert.Equal([new(monday, draft) { Scope = scope }, new(fixedOne, own)], asked);
        Assert.Empty(scene.App.FindByRole(SemanticsRole.Dialog));
    }

    /// <summary>
    /// Only the choices that hold are offered, and one alone is taken without a question.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a with the rule, the first date, the scopes, and the functions of each case.
    ///
    /// Steps:
    /// - Drag Monday's occurrence by a day or an hour.
    ///
    /// Expected:
    /// - The choices of the case, in their order whatever the app's: no following ones on the first occurrence, nor for a rule of hours,
    ///   and no "this one" with no change function. For one choice no dialog, and the function of that choice is called.
    /// </remarks>
    /// <param name="rule">The rule.</param>
    /// <param name="first">The first date.</param>
    /// <param name="scopes">The scopes the app gives.</param>
    /// <param name="alone">Whether the app takes the change of one occurrence.</param>
    /// <param name="choices">The choices, or the scope taken.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(Rule, "2000-01-03", new[] { RecurrenceScope.This, RecurrenceScope.Following, RecurrenceScope.All }, true, new[] { ThisOne, All })]
    [InlineData(
        Rule,
        "1999-12-27",
        new[] { RecurrenceScope.All, RecurrenceScope.Following, RecurrenceScope.This },
        true,
        new[] { ThisOne, Following, All }
    )]
    [InlineData(Rule, "1999-12-27", new[] { RecurrenceScope.This, RecurrenceScope.Following }, true, new[] { ThisOne, Following })]
    [InlineData(Rule, "1999-12-27", new[] { RecurrenceScope.This, RecurrenceScope.Following, RecurrenceScope.All }, false, new[] { Following, All })]
    [InlineData(
        "FREQ=HOURLY",
        "1999-12-27",
        new[] { RecurrenceScope.This, RecurrenceScope.Following, RecurrenceScope.All },
        true,
        new[] { ThisOne, All }
    )]
    [InlineData(Rule, "1999-12-27", new[] { RecurrenceScope.This }, true, new[] { "This" })]
    [InlineData(Rule, "1999-12-27", new[] { RecurrenceScope.All }, true, new[] { "All" })]
    [InlineData(Rule, "2000-01-03", new[] { RecurrenceScope.This, RecurrenceScope.Following }, true, new[] { "This" })]
    public async Task Choices_AreThoseThatHold(string rule, string first, RecurrenceScope[] scopes, bool alone, string[] choices)
    {
        await using var series = await SeriesScene.StartAsync(
            rule,
            options => options with { Scopes = scopes, Change = alone ? options.Change : null },
            first: DateOnly.Parse(first, null)
        );
        ScheduleScene scene = series.Scene;
        (int x, int y) = scene.Middle("a");

        scene.Drag((x, y), (x, y + 48));

        if (choices.Length == 1)
        {
            Assert.Empty(scene.App.FindByRole(SemanticsRole.Dialog));
            Assert.Equal(choices[0] == "This" ? (1, 0) : (0, 1), (scene.Changes.Count, series.Changes.Count));
        }
        else
        {
            Assert.Equal(choices, series.Choices());
            Assert.Equal((choices[0], true), (series.FocusedChoice().Name, series.FocusedChoice().States.HasFlag(SemanticsStates.Checked)));
        }
    }

    /// <summary>
    /// A rule that the fields cannot show moves to another day one occurrence at a time, and to another hour as any.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a on the 3rd and the 5th of each month, from 1999-12-03.
    ///
    /// Steps:
    /// - Drag Monday's occurrence by a day, press Down, and Escape; drag it by an hour.
    /// - With all as the only scope, drag it by a day.
    ///
    /// Expected:
    /// - By a day, the dialog says why, the other choices are disabled, and Down leaves "this one" chosen. By an hour, all three can be
    ///   chosen, with no message. With all alone, no dialog and no change, and the reason next to the appointment.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FixedDays_MoveOneByOne()
    {
        const string Days = "FREQ=MONTHLY;BYMONTHDAY=3,5";
        await using (var series = await SeriesScene.StartAsync(Days, first: new DateOnly(1999, 12, 3)))
        {
            ScheduleScene scene = series.Scene;
            (int x, int y) = scene.Middle("a");

            scene.Drag((x, y), (x + 100, y));
            List<bool> enabled = series.Enabled();
            int reasons = scene.Find(FixedDays).Count;
            scene.App.Keyboard.Press(Key.Down);
            _ = scene.App.PumpAndSettle();
            string chosen = series.FocusedChoice().Name!;
            scene.App.Keyboard.Press(Key.Escape);
            _ = scene.App.PumpAndSettle();
            scene.Drag((x, y), (x, y + 48));

            Assert.Equal([true, false, false], enabled);
            Assert.Equal((1, ThisOne), (reasons, chosen));
            Assert.Equal([true, true, true], series.Enabled());
            Assert.Empty(scene.Find(FixedDays));
        }

        await using (
            var series = await SeriesScene.StartAsync(Days, static o => o with { Scopes = [RecurrenceScope.All] }, first: new DateOnly(1999, 12, 3))
        )
        {
            ScheduleScene scene = series.Scene;
            Rect box = scene.BoxOf("a");
            (int x, int y) = scene.Middle("a");

            scene.Drag((x, y), (x + 100, y));

            Assert.Empty(series.Choices());
            _ = Assert.Single(scene.Find(FixedDays));
            Assert.Equal((0, 0), (scene.Changes.Count, series.Changes.Count));
            Assert.Equal(box, scene.BoxOf("a"));
        }
    }

    /// <summary>
    /// The app's reason against a change of the series shows, and the appointment goes back.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, whose app refuses changes of the series with "Locked".
    ///
    /// Steps:
    /// - Drag Monday's occurrence to Tuesday, or press Delete on it, and choose all.
    ///
    /// Expected:
    /// - The reason shows; the box is where it was, with the focus.
    /// </remarks>
    /// <param name="deletes">Whether it is deleted.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refusal_ShowsTheReason(bool deletes)
    {
        await using var series = await SeriesScene.StartAsync(Rule, static options => options with { ChangeSeries = static _ => "Locked" });
        ScheduleScene scene = series.Scene;
        Rect box = scene.BoxOf("a");
        (int x, int y) = scene.Middle("a");
        if (deletes)
        {
            _ = scene.App.Tree.MainWindow.Focus.Focus(scene.Box("a").Node);
            scene.App.Keyboard.Press(Key.Delete);
            _ = scene.App.PumpAndSettle();
        }
        else
        {
            scene.Drag((x, y), (x + 100, y));
        }

        series.Answer(2);

        _ = Assert.Single(scene.Find("Locked"));
        Assert.Equal((box, 1f), (scene.BoxOf("a"), scene.OpacityOf("a")));
        Assert.Equal(scene.Box("a").Node, scene.App.Tree.MainWindow.Focus.Focused);
    }

    /// <summary>
    /// Nothing is asked for an appointment of no series, and one occurrence may go past the next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, and b, which has no series, on Monday, 12:00 to 13:00.
    ///
    /// Steps:
    /// - Drag b to Tuesday; press Delete on it.
    /// - Drag Monday's a to Friday, past Wednesday's, and press Enter.
    ///
    /// Expected:
    /// - b is changed and deleted with no dialog. a goes to Friday.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task One_IsChangedAlone()
    {
        await using var series = await SeriesScene.StartAsync(Rule, others: [At("b", 12, 13)]);
        ScheduleScene scene = series.Scene;
        (int x, int y) = scene.Middle("b");

        scene.Drag((x, y), (x + 100, y));
        scene.App.Keyboard.Press(Key.Delete);
        _ = scene.App.PumpAndSettle();
        int asked = scene.App.FindByRole(SemanticsRole.Dialog).Count;
        (x, y) = scene.Middle("a");
        scene.Drag((x, y), (x + 400, y));
        series.Answer(0);

        Assert.Equal(0, asked);
        Assert.Equal(At("b", 12, 13, 1), Assert.Single(series.Deleted));
        Assert.Equal(2, scene.Changes.Count);
        Assert.Equal(Monday.AddDays(4), DateOnly.FromDateTime(scene.Changes[1].After.Start));
        Assert.Empty(series.Changes);
    }

    /// <summary>
    /// With no function of one or the other, the schedule asks nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series a, without the function that tells the series or without the one that changes it.
    ///
    /// Steps:
    /// - Drag Monday's occurrence to Tuesday.
    ///
    /// Expected:
    /// - No dialog, and the change of the one.
    /// </remarks>
    /// <param name="tells">Whether the app tells the series.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HalfTheFunctions_AskNothing(bool tells)
    {
        await using var series = await SeriesScene.StartAsync(Rule, options =>
            tells ? options with { ChangeSeries = null } : options with { Series = null }
        );
        (int x, int y) = series.Scene.Middle("a");

        series.Scene.Drag((x, y), (x + 100, y));

        Assert.Empty(series.Scene.App.FindByRole(SemanticsRole.Dialog));
        _ = Assert.Single(series.Scene.Changes);
    }

    /// <summary>
    /// The scopes must leave a choice on the first occurrence.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Give the options no scope, and the following ones alone.
    ///
    /// Expected:
    /// - <see cref="ArgumentException"/> for both.
    /// </remarks>
    [UiFact]
    public void Scopes_WithNoneOfTheFirst_Throw()
    {
        _ = Assert.Throws<ArgumentException>(static () => new ScheduleOptions<string> { Scopes = [] });
        _ = Assert.Throws<ArgumentException>(static () => new ScheduleOptions<string> { Scopes = [RecurrenceScope.Following] });
    }

    private static AppointmentDraft Draft(DateOnly first, int hour, string rule)
    {
        DateTime start = first.ToDateTime(new TimeOnly(hour, 0));
        return new AppointmentDraft("a", start, start.AddHours(2), AllDay: false, null) { Recurrence = RecurrenceRule.Parse(rule) };
    }

    // The schedule of ScheduleScene with one series.
    private sealed class SeriesScene : IAsyncDisposable
    {
        private SeriesScene(AppointmentDraft series) => Series = series;

        public ScheduleScene Scene { get; private set; } = null!;

        public AppointmentDraft Series { get; set; }

        public List<AppointmentSeriesChange<string>> Changes { get; } = [];

        public List<Appointment<string>> Deleted { get; } = [];

        public static async Task<SeriesScene> StartAsync(
            string rule,
            Func<ScheduleOptions<string>, ScheduleOptions<string>>? options = null,
            IReadOnlyList<Appointment<string>>? others = null,
            DateOnly? first = null
        )
        {
            var made = new SeriesScene(Draft(first ?? First, 9, rule));
            made.Scene = await ScheduleScene.StartAsync([.. Occurrences(made.Series), .. others ?? []], given =>
            {
                given = given with
                {
                    Delete = appointment =>
                    {
                        made.Deleted.Add(appointment);
                        made.Scene.Data.Set([.. made.Scene.Data.Peek().Where(one => one.Key != appointment.Key)]);
                        return null;
                    },
                    Series = appointment =>
                        appointment.Repeats ? new AppointmentSeries(made.Series, DateOnly.Parse(appointment.Key[2..], null)) : null,
                    ChangeSeries = change =>
                    {
                        made.Changes.Add(change);
                        made.Scene.Data.Set([
                            .. Occurrences(change.Earlier),
                            .. Occurrences(change.After),
                            .. made.Scene.Data.Peek().Where(static one => !one.Repeats),
                        ]);
                        return null;
                    },
                };
                return options?.Invoke(given) ?? given;
            });
            return made;
        }

        public List<string> Choices() => [.. Radios().Select(radio => Scene.App.AccessibilityOf(radio).Name!)];

        public List<bool> Enabled() => [.. Radios().Select(radio => Scene.App.Tree.MainWindow.Focus.CanFocus(radio.Node))];

        public AccessibilityNodeInfo FocusedChoice() =>
            Scene.App.AccessibilityOf(Radios().Single(radio => radio.Node == Scene.App.Tree.MainWindow.Focus.Focused));

        // Moves down in the choices, and presses Enter.
        public void Answer(int downs)
        {
            for (int i = 0; i < downs; i++)
            {
                Scene.App.Keyboard.Press(Key.Down);
            }

            Scene.App.Keyboard.Press(Key.Enter);
            _ = Scene.App.PumpAndSettle();
        }

        public ValueTask DisposeAsync() => Scene.DisposeAsync();

        private IEnumerable<Element> Radios() => Scene.App.FindByRole(SemanticsRole.RadioButton);

        // Its occurrences of the week; a rule of hours gives Monday's.
        private static IEnumerable<Appointment<string>> Occurrences(AppointmentDraft? series)
        {
            if (series is null)
            {
                return [];
            }

            RecurrenceRule rule = series.Recurrence!;
            IReadOnlyList<DateOnly> dates = rule.HasDates
                ? rule.GetDates(DateOnly.FromDateTime(series.Start), new DateRange(Monday.AddDays(-1), Monday.AddDays(5)))
                : [Monday];
            return dates.Select(date =>
            {
                DateTime start = date.ToDateTime(TimeOnly.FromDateTime(series.Start));
                return new Appointment<string>($"a {date:yyyy-MM-dd}", series.Title, start, start + (series.End - series.Start)) { Repeats = true };
            });
        }
    }
}
