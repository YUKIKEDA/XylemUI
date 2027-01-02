using XylemUI.Primitives;
using XylemUI.Testing;
using XylemUI.Testing.XUnit;
using static XylemUI.Theme.Fluent.Tests.FluentHeadless;

namespace XylemUI.Theme.Fluent.Tests;

// The Fluent recurrence field (design §13.1, "予定表の繰り返し", "決まりを入れる欄"): the keys, and what assistive technology reads of it.
// 2027-01-04 is a Monday.
public sealed class FluentRecurrenceTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);

    /// <summary>
    /// The field is a group with its name and its rule in words, and each part under it has a name; the weekdays have their full
    /// names, and the parts of the other kinds are not read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in "en" of a field with "every 2 weeks on Monday and Wednesday, 10 times".
    ///
    /// Steps:
    /// - Read the groups, the lists, the spin boxes, the radio buttons, and the buttons.
    ///
    /// Expected:
    /// - A group "Repeat" described by the sentence; the one list "Repeat"; the boxes "Every", described by "weeks", and "After",
    ///   by "times"; the three ends; seven buttons from "Sunday" to "Saturday", of which Monday and Wednesday are checked.
    /// - Neither the two units nor the sentence is a text of its own, which a dialog's message would take.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_NamesItsParts_AndDescribesItselfWithTheRule()
    {
        await using HeadlessApp app = await StartAsync(Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=10"), Signal.Create(Monday));

        AccessibilityNodeInfo group = app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Group, "Repeat")));
        Assert.Equal("Every 2 weeks on Monday and Wednesday, 10 times", group.Description);
        Assert.Equal(["Repeat"], Names(app, SemanticsRole.ComboBox));
        Assert.Equal(
            [("Every", "weeks"), ("After", "times")],
            app.FindByRole(SemanticsRole.SpinButton).Select(app.AccessibilityOf).Select(static b => (b.Name, b.Description))
        );
        Assert.Empty(Names(app, SemanticsRole.Text).Intersect(["weeks", "times", group.Description]));
        Assert.Equal(["Never", "On a date", "After"], Names(app, SemanticsRole.RadioButton));
        var days = app.FindByRole(SemanticsRole.Button)
            .Select(app.AccessibilityOf)
            .Where(static b => b.States.HasFlag(SemanticsStates.Checkable))
            .ToList();
        Assert.Equal(["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"], days.Select(static d => d.Name));
        Assert.Equal(["Monday", "Wednesday"], days.Where(static d => d.States.HasFlag(SemanticsStates.Checked)).Select(static d => d.Name));
    }

    /// <summary>
    /// A field the app names keeps its role and its sentence: they are the part's information, which the app's goes over value by
    /// value (Issue #2540).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in "en" of a field with "every 2 weeks on Monday and Wednesday, 10 times", to which the app gives the name
    ///   "Repeats".
    ///
    /// Steps:
    /// - Read the group; set the interval to 3 and read it again.
    ///
    /// Expected:
    /// - A group "Repeats" described by the rule's sentence, of 2 weeks and then of 3.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Field_NamedByTheApp_KeepsItsRoleAndSentence()
    {
        Signal<RecurrenceRule?> value = Rule("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;COUNT=10");
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Fluent.RecurrenceField(value, Signal.Create(Monday)).Accessible(new AccessibilityInfo { Name = "Repeats" }),
            Options(Light) with
            {
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        Assert.Equal("Every 2 weeks on Monday and Wednesday, 10 times", Group().Description);

        value.Set(Rule("FREQ=WEEKLY;INTERVAL=3;BYDAY=MO,WE;COUNT=10").Peek());
        _ = app.PumpAndSettle();
        Assert.Equal("Every 3 weeks on Monday and Wednesday, 10 times", Group().Description);

        AccessibilityNodeInfo Group() => app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Group, "Repeats")));
    }

    /// <summary>
    /// The keys alone choose a kind and a weekday: the arrows change the kind and the focus stays on the list, Tab goes through the
    /// parts shown and stops once at the weekdays, the arrows go through them, and Space on the one weekday chosen makes the rule wrong without changing it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in "en" of a field with no rule, whose start is a Monday.
    ///
    /// Steps:
    /// - Tab; Down three times (daily, every weekday, weekly); read the rule and the focus. Tab twice; Right; read the focus
    ///   after each. Space; read the problem and the rule. Space again.
    ///
    /// Expected:
    /// - Weekly on Monday with the focus on the list "Repeat"; the box "Every", "Sunday", and "Monday"; NoDays with the same rule; no problem.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Keys_ChooseAKindAndAWeekday()
    {
        Signal<RecurrenceRule?> value = Signal.Create<RecurrenceRule?>(null);
        var problem = Signal.Create<RecurrenceProblem?>(null);
        await using HeadlessApp app = await StartAsync(value, Signal.Create(Monday), new RecurrenceFieldOptions { Problem = problem });

        Press(app, Key.Tab);
        for (int i = 0; i < 3; i++)
        {
            Press(app, Key.Down);
        }

        RecurrenceRule? chosen = value.Peek();
        Assert.Equal((SemanticsRole.ComboBox, "Repeat"), Focused(app));
        Assert.Equal((RecurrenceFrequency.Weekly, "Monday"), (chosen!.Frequency, string.Join(' ', chosen.DaysOfWeek)));

        Press(app, Key.Tab);
        (SemanticsRole Role, string? Name) interval = Focused(app);
        Press(app, Key.Tab);
        (SemanticsRole Role, string? Name) row = Focused(app);
        Press(app, Key.Right);
        Assert.Equal(
            ((SemanticsRole.SpinButton, "Every"), (SemanticsRole.Button, "Sunday"), (SemanticsRole.Button, "Monday")),
            (interval, row, Focused(app))
        );
        Press(app, Key.Space);
        Assert.Equal((RecurrenceProblem.NoDays, chosen), (problem.Peek(), value.Peek()));
        Press(app, Key.Space);
        Assert.Equal(((RecurrenceProblem?)null, chosen), (problem.Peek(), value.Peek()));
    }

    /// <summary>
    /// While no weekday is chosen, the group of the weekdays is described by the reason.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in "en" of a field that repeats weekly on Monday.
    ///
    /// Steps:
    /// - Press the button "Monday"; read the groups.
    ///
    /// Expected:
    /// - The group "On" is described by "Choose at least one day."; the other groups are not. The field's group has no description
    ///   and the sentence is not read, since the rule it says is not the one shown; nothing is announced for it.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Problem_DescribesThePartItIsOf()
    {
        await using HeadlessApp app = await StartAsync(Rule("FREQ=WEEKLY;BYDAY=MO"), Signal.Create(Monday));

        (int x, int y) = app.CenterOf(Assert.Single(app.FindByRole(SemanticsRole.Button, "Monday")));
        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        var wrong = app.FindByRole(SemanticsRole.Group)
            .Select(app.AccessibilityOf)
            .Where(static g => g.Description?.Contains("Choose at least one day.", StringComparison.Ordinal) == true)
            .Select(static g => g.Name);
        Assert.Equal(["On"], wrong);
        Assert.True(string.IsNullOrEmpty(app.AccessibilityOf(Assert.Single(app.FindByRole(SemanticsRole.Group, "Repeat"))).Description));
        Assert.Empty(app.FindByRole(SemanticsRole.Text, "Every week on Monday"));
        Assert.Empty(app.Announcements);
    }

    /// <summary>
    /// A rule that does not fit the start moves the start, and the new day is read once.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in "en" of a field that repeats weekly on Monday and Wednesday, whose start is a Monday.
    ///
    /// Steps:
    /// - Press the button "Monday".
    ///
    /// Expected:
    /// - The start is Wednesday 2027-01-06; one announcement of the priority Normal, "The start moved to Jan 6, 2027".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task StartMovedByTheRule_IsReadOnce()
    {
        var start = Signal.Create(Monday);
        await using HeadlessApp app = await StartAsync(Rule("FREQ=WEEKLY;BYDAY=MO,WE"), start);

        (int x, int y) = app.CenterOf(Assert.Single(app.FindByRole(SemanticsRole.Button, "Monday")));
        app.Pointer.Move(x, y);
        app.Pointer.Down();
        app.Pointer.Up();
        _ = app.PumpAndSettle();

        Assert.Equal(new DateOnly(2027, 1, 6), start.Peek());
        Assert.Equal([new HeadlessAnnouncement("The start moved to Jan 6, 2027", AnnouncePriority.Normal)], app.Announcements);
    }

    /// <summary>
    /// An app that overrides one of the theme's parts keeps the look of the others.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in "en" of three fields that end on a day: the theme's, one whose parts derive from the theme's and override
    ///   the date, and one whose parts derive from the primitives' and override the date.
    ///
    /// Steps:
    /// - Read what each made of the date, and the size of each one's list and of the box of the interval.
    ///
    /// Expected:
    /// - The app's date is made once in the second and the third field. The second has the sizes of the first; the
    ///   third, whose list and box have no look, has not.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Parts_ThatOverrideTheDate_KeepTheLookOfTheOthers()
    {
        var kept = new ThemedParts();
        var plain = new PlainParts();
        const string Ends = "FREQ=DAILY;UNTIL=20271231";
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () =>
                Elements.Column(
                    Fluent.RecurrenceField(Rule(Ends), Signal.Create(Monday)),
                    Fluent.RecurrenceField(Rule(Ends), Signal.Create(Monday), new RecurrenceFieldOptions { Parts = kept }),
                    Fluent.RecurrenceField(Rule(Ends), Signal.Create(Monday), new RecurrenceFieldOptions { Parts = plain })
                ),
            Options(Light) with
            {
                Width = 480,
                Height = 1400,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();

        Assert.Equal((1, 1), (kept.Dates, plain.Dates));
        foreach (SemanticsRole role in new[] { SemanticsRole.ComboBox, SemanticsRole.SpinButton })
        {
            var sizes = app.FindByRole(role, role == SemanticsRole.ComboBox ? "Repeat" : "Every")
                .Select(app.AccessibilityOf)
                .Select(static part => (part.Bounds.Width, part.Bounds.Height))
                .ToList();
            Assert.Equal(3, sizes.Count);
            Assert.Equal(sizes[0], sizes[1]);
            Assert.NotEqual(sizes[0], sizes[2]);
        }
    }

    /// <summary>
    /// Two fields in one form keep their own values.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A wrapped app in "en" of two fields, one that repeats daily and one monthly on a day.
    ///
    /// Steps:
    /// - Tab to the first field's list; Down.
    ///
    /// Expected:
    /// - The first rule is weekly on the five weekdays; the second is as it was.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task TwoFields_KeepTheirOwnValues()
    {
        Signal<RecurrenceRule?> first = Rule("FREQ=DAILY");
        Signal<RecurrenceRule?> second = Rule("FREQ=MONTHLY;BYMONTHDAY=4");
        RecurrenceRule? before = second.Peek();
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            () => Elements.Column(Fluent.RecurrenceField(first, Signal.Create(Monday)), Fluent.RecurrenceField(second, Signal.Create(Monday))),
            Options(Light) with
            {
                Width = 480,
                Height = 900,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();

        Press(app, Key.Tab);
        Press(app, Key.Down);

        Assert.Equal((RecurrenceFrequency.Weekly, 5), (first.Peek()!.Frequency, first.Peek()!.DaysOfWeek.Count));
        Assert.Equal(before, second.Peek());
    }

    /// <summary>
    /// The sample shows every part of its field in its window: the NVDA test walks them there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The root function of samples/Recurrence in a window of the sample's options, in "en".
    ///
    /// Steps:
    /// - Settle; read the boxes of the list, the box of the interval, the seven weekdays, and the three ends.
    ///
    /// Expected:
    /// - Each has a height and lies within the window.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Sample_ShowsEveryPart()
    {
        WindowOptions window = global::Recurrence.RecurrenceApp.Options;
        await using HeadlessApp app = await HeadlessApp.StartAsync(
            global::Recurrence.RecurrenceApp.Root,
            Options(Light) with
            {
                Width = window.Width,
                Height = window.Height,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();

        var parts = new[] { SemanticsRole.ComboBox, SemanticsRole.SpinButton, SemanticsRole.RadioButton }
            .SelectMany(role => app.FindByRole(role))
            .Concat(app.FindByRole(SemanticsRole.Button).Where(e => app.AccessibilityOf(e).States.HasFlag(SemanticsStates.Checkable)))
            .Select(app.AccessibilityOf)
            .ToList();

        Assert.Equal(12, parts.Count);
        Assert.All(parts, part =>
        {
            Assert.True(part.Bounds.Height > 10, $"{part.Name} is {part.Bounds.Height} tall.");
            Assert.InRange(part.Bounds.Y, 0, window.Height - part.Bounds.Height);
        });
    }

    private static Signal<RecurrenceRule?> Rule(string rrule) => Signal.Create<RecurrenceRule?>(RecurrenceRule.Parse(rrule));

    private static async Task<HeadlessApp> StartAsync(Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions? options = null)
    {
        HeadlessApp app = await HeadlessApp.StartAsync(
            () => Elements.Column(Fluent.RecurrenceField(value, start, options)),
            Options(Light) with
            {
                Width = 480,
                Height = 520,
                SupportedLocales = [CldrLocales.En],
            }
        );
        _ = app.PumpAndSettle();
        return app;
    }

    private static void Press(HeadlessApp app, Key key)
    {
        _ = app.Keyboard.Press(key);
        _ = app.PumpAndSettle();
    }

    private static (SemanticsRole Role, string? Name) Focused(HeadlessApp app)
    {
        AccessibilityNodeInfo info = app.AccessibilityOf(new Element(app.Tree, app.Tree.MainWindow.Focus.Focused));
        return (info.Role, info.Name);
    }

    private static IEnumerable<string?> Names(HeadlessApp app, SemanticsRole role) => app.FindByRole(role).Select(e => app.AccessibilityOf(e).Name);

    private sealed class ThemedParts : FluentRecurrenceFieldParts
    {
        public int Dates { get; private set; }

        public override Element Date(Signal<DateOnly?> value, CalendarDatePickerOptions options)
        {
            Dates++;
            return Primitive.CalendarDatePicker(value, options);
        }
    }

    private sealed class PlainParts : RecurrenceFieldParts
    {
        public int Dates { get; private set; }

        public override Element Date(Signal<DateOnly?> value, CalendarDatePickerOptions options)
        {
            Dates++;
            return base.Date(value, options);
        }
    }
}
