using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;
using static XylemUI.Theme.Fluent.Tests.ScheduleEditorScene;

namespace XylemUI.Theme.Fluent.Tests;

// The standard editor of the Fluent schedule for appointments that repeat (row SC7, design §13.1, "予定表の繰り返し"): the question
// before it opens, the recurrence field, and what the app is given. The series A is each Monday from 1999-12-27, 9:00 to 10:00.
public sealed class FluentScheduleSeriesEditorTests
{
    private const string Mondays = "FREQ=WEEKLY;BYDAY=MO";
    private const string TwoDays = "FREQ=MONTHLY;BYMONTHDAY=3,27";
    private static readonly DateTime First = Monday.AddDays(-7);

    /// <summary>
    /// An occurrence asks which ones to change before the editor opens; the editor has the first of them with their rule, and its save
    /// changes them. The occurrence alone has no recurrence field.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series A, whose occurrence of Monday 2000-01-03 was moved alone to 14:00.
    ///
    /// Steps:
    /// - Press the occurrence twice; press Down for each case, and Enter. Type another title, and press Enter.
    ///
    /// Expected:
    /// - The question, then the editor, with the field "Repeat" for the following ones and all.
    /// - This one goes to the change function, at 14:00 to 15:00. The others go to the function of the series with the rule's own times:
    ///   from 2000-01-03 with the earlier ones up to the day before; or from 1999-12-27.
    /// - The focus is on an appointment.
    /// </remarks>
    /// <param name="downs">How often Down is pressed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Edit_ChangesTheOccurrencesChosen(int downs)
    {
        await using var series = await SeriesScene.StartAsync(Mondays);
        ScheduleEditorScene scene = series.Scene;
        Appointment<string> moved = scene.Data.Peek()[0] with { Start = Monday.AddHours(14), End = Monday.AddHours(15) };
        scene.Data.Set([moved, .. scene.Data.Peek().Skip(1)]);
        scene.Settle();
        scene.OpenBox("A");
        string? question = scene.Dialog;
        series.Answer(downs);
        (string? Dialog, int Fields) editor = (scene.Dialog, scene.App.FindByRole(SemanticsRole.ComboBox, "Repeat").Count);
        scene.Press(Key.A, KeyModifiers.Control);
        scene.Type("Plan");
        scene.Press(Key.Enter);

        Assert.Equal("Which appointments do you want to change?", question);
        Assert.Equal(("Edit appointment", downs == 0 ? 0 : 1), editor);
        Assert.Null(scene.Dialog);
        AppointmentDraft first = series.First;
        if (downs == 0)
        {
            Assert.Equal(new AppointmentChange<string>(moved, moved with { Title = "Plan" }), Assert.Single(scene.Changes));
            Assert.Empty(series.Changes);
        }
        else
        {
            RecurrenceRule rule = first.Recurrence!;
            AppointmentSeriesChange<string> expected =
                downs == 1
                    ? new(
                        moved,
                        RecurrenceScope.Following,
                        first,
                        first with
                        {
                            Title = "Plan",
                            Start = Monday.AddHours(9),
                            End = Monday.AddHours(10),
                        },
                        first with
                        {
                            Recurrence = rule with { End = RecurrenceEnd.On(DateOnly.FromDateTime(Monday).AddDays(-1)) },
                        }
                    )
                    : new(moved, RecurrenceScope.All, first, first with { Title = "Plan" }, null);
            Assert.Equal(expected, Assert.Single(series.Changes));
            Assert.Empty(scene.Changes);
        }

        Assert.Equal(SemanticsRole.ListItem, scene.Focused.Role);
        Assert.StartsWith("Plan, ", scene.Focused.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// The button that deletes takes the occurrences chosen before the editor opened, and asks nothing more.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series A.
    ///
    /// Steps:
    /// - Press Monday's occurrence twice; press Down for each case, and Enter. Press Delete.
    ///
    /// Expected:
    /// - No dialog is left. The occurrence went to the delete function; or the function of the series was called with nothing after the
    ///   change, and for the following ones with the earlier ones.
    /// </remarks>
    /// <param name="downs">How often Down is pressed.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Delete_TakesTheOccurrencesChosen(int downs)
    {
        await using var series = await SeriesScene.StartAsync(Mondays);
        ScheduleEditorScene scene = series.Scene;
        Appointment<string> occurrence = scene.Data.Peek()[0];
        scene.OpenBox("A");
        series.Answer(downs);
        scene.PressButton("Delete");

        Assert.Null(scene.Dialog);
        Assert.Equal(downs == 0 ? [occurrence] : [], scene.Deleted);
        Assert.Equal(
            downs == 0 ? [] : [(occurrence, downs == 1 ? RecurrenceScope.Following : RecurrenceScope.All, null, downs == 1)],
            series.Changes.Select(static one => (one.Occurrence, one.Scope, one.After, one.Earlier is not null))
        );
    }

    /// <summary>
    /// The question can be cancelled, which opens nothing, and the editor after it too, which changes nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series A.
    ///
    /// Steps:
    /// - Press Monday's occurrence twice; Escape. Press it twice again; answer with all; Escape. Do it again, and press Save.
    ///
    /// Expected:
    /// - No dialog after each, no function was called, and the focus is on A.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Cancelled_ChangesNothing()
    {
        await using var series = await SeriesScene.StartAsync(Mondays);
        ScheduleEditorScene scene = series.Scene;
        foreach (string way in new[] { "question", "editor", "unchanged" })
        {
            scene.OpenBox("A");
            if (way != "question")
            {
                series.Answer(2);
            }

            scene.Press(way == "unchanged" ? Key.Enter : Key.Escape);

            Assert.Null(scene.Dialog);
            Assert.StartsWith("A, ", scene.Focused.Name, StringComparison.Ordinal);
        }

        Assert.Equal((0, 0, 0), (scene.Changes.Count, series.Changes.Count, scene.Deleted.Count));
    }

    /// <summary>
    /// An appointment of one time is given a rule, and a series loses its own; both go to the function of the series. A new
    /// appointment goes to the one that makes it with its rule.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series A, and B on Tuesday, 9:00 to 10:00.
    ///
    /// Steps:
    /// - Open B, choose "Daily", and press Save. Open A for the following ones, choose "Never", and press Save. Trace a new one, choose "Daily", and
    ///   press Save.
    ///
    /// Expected:
    /// - Two changes of all: B before without a rule and after with a daily one; and the A of 2000-01-03 without a rule, with the earlier ones up to the
    ///   day before. One made, daily.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Rule_IsGivenAndTakenAway()
    {
        Appointment<string> other = new("b", "B", Monday.AddHours(33), Monday.AddHours(34));
        await using var series = await SeriesScene.StartAsync(Mondays, others: [other]);
        ScheduleEditorScene scene = series.Scene;
        AppointmentDraft first = series.First;
        Appointment<string> occurrence = scene.Data.Peek()[0];

        scene.OpenBox("B");
        series.ChooseKind(1);
        scene.PressButton("Save");
        scene.OpenBox("A");
        series.Answer(1);
        series.ChooseKind(-3);
        scene.PressButton("Save");
        scene.Press(Key.Escape);
        (int x, int y) = scene.TuesdayNine();
        scene.PressTwice(x, y + 96);
        series.ChooseKind(1);
        scene.PressButton("Save");

        var draft = new AppointmentDraft("B", other.Start, other.End, false, null);
        var daily = new RecurrenceRule(RecurrenceFrequency.Daily) { WeekStart = DayOfWeek.Sunday };
        var single = new AppointmentDraft("A", occurrence.Start, occurrence.End, false, null);
        RecurrenceRule earlier = first.Recurrence! with { End = RecurrenceEnd.On(DateOnly.FromDateTime(Monday).AddDays(-1)) };
        Assert.Equal(
            [
                new(other, RecurrenceScope.All, draft, draft with { Recurrence = daily }, null),
                new(occurrence, RecurrenceScope.Following, first, single, first with { Recurrence = earlier }),
            ],
            series.Changes
        );
        Assert.Equal(daily, Assert.Single(scene.Created).Recurrence);
    }

    /// <summary>
    /// The start and the rule keep together: a rule that does not fit moves the times, with their length, and another start changes the
    /// one weekday of the rule.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series A, or one of whole days, opened for all, which starts on Monday 1999-12-27.
    ///
    /// Steps:
    /// - Press the weekday Wednesday, then Monday; or give the start the 28th, a Tuesday. Press Save.
    ///
    /// Expected:
    /// - The first one is on Wednesday the 29th, or on Tuesday the 28th, at the same hours and as long as before, and the rule names that
    ///   weekday alone.
    /// </remarks>
    /// <param name="allDay">Whether they last whole days.</param>
    /// <param name="types">Whether the start is given.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task StartAndRule_KeepTogether(bool allDay, bool types)
    {
        await using var series = await SeriesScene.StartAsync(Mondays, allDay: allDay);
        ScheduleEditorScene scene = series.Scene;
        AppointmentDraft first = series.First;
        scene.OpenBox("A");
        series.Answer(2);
        if (types)
        {
            scene.PressSegment("Day", 0);
            scene.Type("28");
            scene.Press(Key.Enter);
        }
        else
        {
            scene.PressButton("Wednesday");
            scene.PressButton("Monday");
        }

        scene.PressButton("Save");

        int days = types ? 1 : 2;
        AppointmentDraft after = Assert.Single(series.Changes).After!;
        Assert.Equal((first.Start.AddDays(days), first.End.AddDays(days)), (after.Start, after.End));
        Assert.Equal([types ? DayOfWeek.Tuesday : DayOfWeek.Wednesday], after.Recurrence!.DaysOfWeek);
    }

    /// <summary>
    /// The editor does not save while a part of the recurrence is wrong, and puts the focus in it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The series A, opened for all.
    ///
    /// Steps:
    /// - Press the weekday Monday, the only one chosen; press Save. Press Wednesday, and Save.
    ///
    /// Expected:
    /// - The dialog stays with no function called, "Choose at least one day." shown, and the focus on a weekday; then one change.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task WrongRule_IsNotSaved()
    {
        await using var series = await SeriesScene.StartAsync(Mondays);
        ScheduleEditorScene scene = series.Scene;
        scene.OpenBox("A");
        series.Answer(2);
        scene.PressButton("Monday");
        scene.PressButton("Save");
        (string? Dialog, int Changes, int Texts) wrong = (
            scene.Dialog,
            series.Changes.Count,
            scene.App.FindByRole(SemanticsRole.Text, "Choose at least one day.").Count
        );
        (SemanticsRole Role, string? Name) focused = scene.Focused;
        scene.PressButton("Wednesday");
        scene.PressButton("Save");

        Assert.Equal(("Edit appointment", 0, 1), wrong);
        Assert.Equal(SemanticsRole.Button, focused.Role);
        Assert.EndsWith("day", focused.Name, StringComparison.Ordinal);
        Assert.Null(scene.Dialog);
        _ = Assert.Single(series.Changes);
    }

    /// <summary>
    /// A rule that the fields cannot show stays as it is with another hour, and holds the day of the start, which is text, with no
    /// calendar to open on the start (Issue #2289); another rule frees it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A on the 3rd and the 27th of each month, 9:00 to 10:00, opened for all: from 1999-12-27.
    ///
    /// Steps:
    /// - Count the buttons "Open calendar"; press Alt+Down on the start's hour, and count the grids it added. Give the start 10
    ///   o'clock, and press Save. Open it again, choose the next kind, and look.
    ///
    /// Expected:
    /// - One day to change, the end's, and the start's group described by its day; one calendar button, the end's, and no grid from
    ///   the start; then one change, to 10:00 to 11:00 with the same rule.
    /// - With the other rule, two days to change and two calendar buttons.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FixedDays_HoldTheStart()
    {
        await using var series = await SeriesScene.StartAsync(TwoDays);
        ScheduleEditorScene scene = series.Scene;
        AppointmentDraft first = series.First;
        scene.OpenBox("A");
        series.Answer(2);
        int days = scene.App.FindByRole(SemanticsRole.SpinButton, "Day").Count;
        string? kept = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Group, "Start Date"))).Description;
        int texts = scene.App.FindByRole(SemanticsRole.Text, "12/27/1999").Count;
        int buttons = scene.App.FindByRole(SemanticsRole.Button, "Open calendar").Count;
        scene.PressSegment("Hour", 0);
        int grids = scene.App.FindByRole(SemanticsRole.Grid).Count;
        scene.Press(Key.Down, KeyModifiers.Alt);
        grids = scene.App.FindByRole(SemanticsRole.Grid).Count - grids;
        scene.Type("10");
        scene.Press(Key.Enter);
        scene.PressButton("Save");
        scene.OpenBox("A");
        series.Answer(2);
        series.ChooseKind(1);

        Assert.Equal((1, "12/27/1999", 0, 1, 0), (days, kept, texts, buttons, grids));
        Assert.Equal(first with { Start = first.Start.AddHours(1), End = first.End.AddHours(1) }, Assert.Single(series.Changes).After);
        Assert.Equal(2, scene.App.FindByRole(SemanticsRole.SpinButton, "Day").Count);
        Assert.Equal(2, scene.App.FindByRole(SemanticsRole.Button, "Open calendar").Count);
    }

    /// <summary>
    /// Of whole days whose rule the fields cannot show, the last one alone is given. The first is text, which assistive technology reads
    /// as the description of the start's group and not as a text of the dialog.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A of whole days on the 3rd and the 27th of each month, opened for all: from 1999-12-27.
    ///
    /// Steps:
    /// - Read the group of the start; type 1999-12-28 in the one date field, and press Save.
    ///
    /// Expected:
    /// - The group "Start Date" is described by the 27th, and no text is the 27th. The field of the end is described by the name of that
    ///   group and the 27th, for a user who goes by Tab and reaches nothing in the group.
    /// - One change: two days from the 27th, with the same rule.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task FixedDays_TakeAnotherLastDay()
    {
        await using var series = await SeriesScene.StartAsync(TwoDays, allDay: true);
        ScheduleEditorScene scene = series.Scene;
        AppointmentDraft first = series.First;
        scene.OpenBox("A");
        series.Answer(2);
        string? kept = scene.App.AccessibilityOf(Assert.Single(scene.App.FindByRole(SemanticsRole.Group, "Start Date"))).Description;
        int texts = scene.App.FindByRole(SemanticsRole.Text, "12/27/1999").Count;
        Element end = Assert.Single(scene.App.FindByRole(SemanticsRole.Edit, "End"));
        string? described = scene.App.AccessibilityOf(end).Description;
        _ = end.Focus();
        scene.Settle();
        scene.Press(Key.A, KeyModifiers.Control);
        scene.Type("12/28/1999");
        scene.Press(Key.Enter);
        scene.PressButton("Save");

        Assert.Equal(("12/27/1999", 0, "Start Date 12/27/1999"), (kept, texts, described));
        Assert.Equal(first with { End = first.End.AddDays(1) }, Assert.Single(series.Changes).After);
    }

    /// <summary>
    /// The recurrence field is there where the app takes a rule and what repeats is known.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A schedule with A on Monday, that says it repeats or not, of no series, and with a function for a series or none.
    ///
    /// Steps:
    /// - Press A twice; Escape; press a free time twice.
    ///
    /// Expected:
    /// - The field "Repeat" is there for A only with the function and where A does not say that it repeats, and for a new one with the
    ///   function.
    /// </remarks>
    /// <param name="takes">Whether the app has the function of a series.</param>
    /// <param name="repeats">Whether A says that it repeats.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Field_IsWhereARuleIsTaken(bool takes, bool repeats)
    {
        Appointment<string> a = new("a", "A", Monday.AddHours(9), Monday.AddHours(10)) { Repeats = repeats };
        await using ScheduleEditorScene scene = await ScheduleEditorScene.StartAsync(
            [a],
            takes ? static options => options with { ChangeSeries = static _ => null } : null
        );
        scene.OpenBox("A");
        int existing = scene.App.FindByRole(SemanticsRole.ComboBox, "Repeat").Count;
        scene.Press(Key.Escape);
        (int x, int y) = scene.TuesdayNine();
        scene.PressTwice(x, y);

        Assert.Equal((takes && !repeats ? 1 : 0, takes ? 1 : 0), (existing, scene.App.FindByRole(SemanticsRole.ComboBox, "Repeat").Count));
    }

    /// <summary>
    /// The editor of a series in each variant, of a rule of months, of a part that is wrong, and of a rule the fields cannot show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - WARP; a schedule in a window of 960 by 800 with a series from Monday 1999-12-27, or from the first Monday of that month.
    ///
    /// Steps:
    /// - Open its editor for all; for the error, press the one weekday chosen, and move the pointer off it.
    ///
    /// Expected:
    /// - The frame matches the golden; for the error, the weekday is not checked.
    /// </remarks>
    /// <param name="variant">The variant of the OS's appearance.</param>
    /// <param name="name">The case.</param>
    /// <param name="rule">The rule.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData(ThemeVariant.Light, "light", Mondays)]
    [InlineData(ThemeVariant.Dark, "dark", Mondays)]
    [InlineData(ThemeVariant.HighContrast, "high-contrast", Mondays)]
    [InlineData(ThemeVariant.Light, "monthly", "FREQ=MONTHLY;BYDAY=1MO;COUNT=10")]
    [InlineData(ThemeVariant.Light, "error", Mondays)]
    [InlineData(ThemeVariant.Light, "fixed-days", TwoDays)]
    [InlineData(ThemeVariant.Light, "fixed-whole-days", TwoDays)]
    public async Task Editor_MatchesItsGolden(ThemeVariant variant, string name, string rule)
    {
        await using var series = await SeriesScene.StartAsync(
            rule,
            allDay: name == "fixed-whole-days",
            day: name == "monthly" ? new DateTime(1999, 12, 6) : null,
            appearance: variant switch
            {
                ThemeVariant.Light => Light,
                ThemeVariant.Dark => Dark,
                _ => new SystemAppearance(ColorScheme.Dark, true, null, Black),
            },
            draws: true
        );
        ScheduleEditorScene scene = series.Scene;
        scene.OpenBox("A");
        series.Answer(2);
        if (name == "error")
        {
            scene.PressButton("Monday");
            scene.App.Pointer.Move(2, 798);
            scene.Settle();
            Element monday = Assert.Single(scene.App.FindByRole(SemanticsRole.Button, "Monday"));
            Assert.Equal(SemanticsStates.Checkable, scene.App.AccessibilityOf(monday).States & (SemanticsStates.Checkable | SemanticsStates.Checked));
        }

        await scene.App.MatchesGoldenAsync($"fluent-schedule-series-editor-{name}.png");
    }

    // A schedule whose app has the series A and what it was asked for.
    private sealed class SeriesScene : IAsyncDisposable
    {
        private SeriesScene(AppointmentDraft first) => First = first;

        public ScheduleEditorScene Scene { get; private set; } = null!;

        public AppointmentDraft First { get; }

        public List<AppointmentSeriesChange<string>> Changes { get; } = [];

        public static async Task<SeriesScene> StartAsync(
            string rule,
            bool allDay = false,
            DateTime? day = null,
            IReadOnlyList<Appointment<string>>? others = null,
            SystemAppearance? appearance = null,
            bool draws = false
        )
        {
            DateTime from = day ?? FluentScheduleSeriesEditorTests.First;
            var first = new AppointmentDraft("A", from.AddHours(allDay ? 0 : 9), from.AddHours(allDay ? 24 : 10), allDay, null)
            {
                Recurrence = RecurrenceRule.Parse(rule),
            };
            var made = new SeriesScene(first);
            made.Scene = await ScheduleEditorScene.StartAsync(
                [.. Occurrences(first), .. others ?? []],
                options =>
                    options with
                    {
                        Series = one => one.Repeats ? new AppointmentSeries(first, DateOnly.Parse(one.Key[2..], null)) : null,
                        ChangeSeries = change =>
                        {
                            made.Changes.Add(change);

                            // The app of these tests keeps the series as it was where a rule is given or taken away.
                            if (change is { Before.Recurrence: not null, After: null or { Recurrence: not null } })
                            {
                                made.Scene.Data.Set([
                                    .. Occurrences(change.Earlier),
                                    .. Occurrences(change.After),
                                    .. made.Scene.Data.Peek().Where(static one => !one.Repeats),
                                ]);
                            }

                            return null;
                        },
                    },
                appearance: appearance,
                draws: draws,
                height: 800
            );
            return made;
        }

        // Moves down in the choices, and presses Enter.
        public void Answer(int downs)
        {
            for (int i = 0; i < downs; i++)
            {
                Scene.Press(Key.Down);
            }

            Scene.Press(Key.Enter);
        }

        // Moves in the list of the kinds, down or up.
        public void ChooseKind(int by)
        {
            _ = Assert.Single(Scene.App.FindByRole(SemanticsRole.ComboBox, "Repeat")).Focus();
            Scene.Settle();
            for (int i = 0; i < Math.Abs(by); i++)
            {
                Scene.Press(by < 0 ? Key.Up : Key.Down);
            }
        }

        public ValueTask DisposeAsync() => Scene.DisposeAsync();

        // Its occurrences of the week.
        private static IEnumerable<Appointment<string>> Occurrences(AppointmentDraft? series) =>
            series?.Recurrence is not { } rule
                ? []
                : rule.GetDates(
                        DateOnly.FromDateTime(series.Start),
                        new DateRange(DateOnly.FromDateTime(Monday).AddDays(-1), DateOnly.FromDateTime(Monday).AddDays(5))
                    )
                    .Select(date =>
                    {
                        DateTime start = date.ToDateTime(TimeOnly.FromDateTime(series.Start));
                        return new Appointment<string>($"a {date:yyyy-MM-dd}", series.Title, start, start + (series.End - series.Start))
                        {
                            AllDay = series.AllDay,
                            Repeats = true,
                        };
                    });
    }
}
