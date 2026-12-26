using XylemUI.Testing.XUnit;

namespace XylemUI.Primitives.Tests;

// The values behind a recurrence field (design §13.1, "予定表の繰り返し", "決まりを入れる欄"): what the user's choices make of the rule and
// the start. 2027-01-04 is a Monday.
public sealed class RecurrenceFieldModelTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);

    /// <summary>
    /// Choosing a kind fills its parts from the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field of no rule in "en", with the start of each case.
    ///
    /// Steps:
    /// - Choose the kind.
    ///
    /// Expected:
    /// - The rule names the start's weekday, date, or month and date, and does not end; a start on the 31st gives day 31, not the last
    ///   day; "weekdays" gives Monday to Friday. The start stays.
    /// </remarks>
    /// <param name="kind">The kind.</param>
    /// <param name="start">The start.</param>
    /// <param name="expected">The rule's text.</param>
    [UiTheory]
    [InlineData((int)RecurrenceKind.Daily, "2027-01-04", "FREQ=DAILY")]
    [InlineData((int)RecurrenceKind.Weekdays, "2027-01-04", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR")]
    [InlineData((int)RecurrenceKind.Weekly, "2027-01-04", "FREQ=WEEKLY;BYDAY=MO")]
    [InlineData((int)RecurrenceKind.Monthly, "2027-01-31", "FREQ=MONTHLY;BYMONTHDAY=31")]
    [InlineData((int)RecurrenceKind.Yearly, "2027-02-28", "FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=28")]
    public void Kind_Chosen_FillsFromTheStart(int kind, string start, string expected)
    {
        using var field = new Harness(null, DateOnly.Parse(start, null));

        field.Model.Kind.Set((RecurrenceKind)kind);

        Assert.Equal(RecurrenceRule.Parse(expected), field.Value.Peek());
        Assert.Equal(DateOnly.Parse(start, null), field.Start.Peek());
        Assert.Null(field.Problem.Peek());
    }

    /// <summary>
    /// Naming the day by its weekday takes the start's week, the last one from day 29 on.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A monthly field in "en", with the start of each case.
    ///
    /// Steps:
    /// - Choose the weekday, then the last day.
    ///
    /// Expected:
    /// - The start's week and weekday; then the last day of the month, with the start moved on to it.
    /// </remarks>
    /// <param name="start">The start.</param>
    /// <param name="expected">The rule's text.</param>
    /// <param name="last">The start after the last day is chosen.</param>
    [UiTheory]
    [InlineData("2027-01-07", "FREQ=MONTHLY;BYDAY=1TH", "2027-01-31")]
    [InlineData("2027-01-08", "FREQ=MONTHLY;BYDAY=2FR", "2027-01-31")]
    [InlineData("2027-01-28", "FREQ=MONTHLY;BYDAY=4TH", "2027-01-31")]
    [InlineData("2027-01-29", "FREQ=MONTHLY;BYDAY=-1FR", "2027-01-31")]
    public void DayWay_Chosen_NamesTheStartsDay(string start, string expected, string last)
    {
        using var field = new Harness(null, DateOnly.Parse(start, null));
        field.Model.Kind.Set(RecurrenceKind.Monthly);

        field.Model.DayWay.Set(RecurrenceDayWay.Weekday);
        RecurrenceRule? byWeekday = field.Value.Peek();
        field.Model.DayWay.Set(RecurrenceDayWay.LastDay);

        Assert.Equal(RecurrenceRule.Parse(expected), byWeekday);
        Assert.Equal(RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=-1"), field.Value.Peek());
        Assert.Equal(DateOnly.Parse(last, null), field.Start.Peek());
    }

    /// <summary>
    /// The end takes 10 times, or the day of the tenth.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A weekly field in "en" that starts on Monday 2027-01-04.
    ///
    /// Steps:
    /// - Choose the end by a date, then by a number.
    ///
    /// Expected:
    /// - 2027-03-08, the tenth Monday; then 10.
    /// </remarks>
    [UiFact]
    public void EndWay_Chosen_TakesTheTenthTime()
    {
        using var field = new Harness(RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO"), Monday);

        field.Model.EndWay.Set(RecurrenceEndWay.Date);
        RecurrenceEnd byDate = field.Value.Peek()!.End;
        field.Model.EndWay.Set(RecurrenceEndWay.Count);

        Assert.Equal(RecurrenceEnd.On(new DateOnly(2027, 3, 8)), byDate);
        Assert.Equal(RecurrenceEnd.After(10), field.Value.Peek()!.End);
    }

    /// <summary>
    /// A rule the user makes that does not fit the start moves the start on to its first date.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A weekly field in "en" of Monday that starts on Monday 2027-01-04.
    ///
    /// Steps:
    /// - Choose Wednesday alone.
    ///
    /// Expected:
    /// - The rule of Wednesday, and the start on 2027-01-06.
    /// </remarks>
    [UiFact]
    public void Days_NotOfTheStart_MoveTheStart()
    {
        using var field = new Harness(RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO"), Monday);

        field.Model.Days.Set(new HashSet<DayOfWeek> { DayOfWeek.Wednesday });

        Assert.Equal(RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=WE"), field.Value.Peek());
        Assert.Equal(new DateOnly(2027, 1, 6), field.Start.Peek());
    }

    /// <summary>
    /// A start the app moves takes the one day of the rule with it; a rule of several weekdays stays, and the start moves on to it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field in "en" of the rule of each case that starts on 2027-01-04.
    ///
    /// Steps:
    /// - Set the start.
    ///
    /// Expected:
    /// - The rule and the start of the case.
    /// </remarks>
    /// <param name="rule">The rule before.</param>
    /// <param name="moved">The start set.</param>
    /// <param name="expected">The rule after.</param>
    /// <param name="start">The start after.</param>
    [UiTheory]
    [InlineData("FREQ=WEEKLY;BYDAY=MO", "2027-01-06", "FREQ=WEEKLY;BYDAY=WE", "2027-01-06")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,WE", "2027-01-05", "FREQ=WEEKLY;BYDAY=MO,WE", "2027-01-06")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", "2027-01-09", "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", "2027-01-11")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=4", "2027-02-10", "FREQ=MONTHLY;BYMONTHDAY=10", "2027-02-10")]
    [InlineData("FREQ=MONTHLY;BYDAY=1MO", "2027-01-13", "FREQ=MONTHLY;BYDAY=2WE", "2027-01-13")]
    [InlineData("FREQ=YEARLY;BYMONTH=1;BYMONTHDAY=4", "2027-03-05", "FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=5", "2027-03-05")]
    public void Start_MovedByTheApp_TakesTheRulesOneDay(string rule, string moved, string expected, string start)
    {
        using var field = new Harness(RecurrenceRule.Parse(rule), Monday);

        field.Start.Set(DateOnly.Parse(moved, null));

        Assert.Equal(RecurrenceRule.Parse(expected), field.Value.Peek());
        Assert.Equal(DateOnly.Parse(start, null), field.Start.Peek());
    }

    /// <summary>
    /// A wrong part says what is wrong and leaves the last correct rule; a correct one clears it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field in "en" of <c>FREQ=WEEKLY;BYDAY=MO;COUNT=5</c> that starts on 2027-01-04.
    ///
    /// Steps:
    /// - Choose no weekday; choose Monday again; empty the interval; write 0; write 2.
    /// - End on 2027-01-03.
    ///
    /// Expected:
    /// - NoDays, none, Empty, OutOfRange, none, with the rule unchanged until the interval is 2.
    /// - EndBeforeStart, with the rule still ending after 5.
    /// </remarks>
    [UiFact]
    public void Part_Wrong_KeepsTheLastCorrectRule()
    {
        RecurrenceRule rule = RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=MO;COUNT=5");
        using var field = new Harness(rule, Monday);

        field.Model.Days.Set(new HashSet<DayOfWeek>());
        Assert.Equal((RecurrenceProblem.NoDays, rule), (field.Problem.Peek(), field.Value.Peek()));
        field.Model.Days.Set(new HashSet<DayOfWeek> { DayOfWeek.Monday });
        Assert.Null(field.Problem.Peek());
        field.Model.Interval.Set(null);
        Assert.Equal((RecurrenceProblem.Empty, rule), (field.Problem.Peek(), field.Value.Peek()));
        field.Model.Interval.Set(0);
        Assert.Equal((RecurrenceProblem.OutOfRange, rule), (field.Problem.Peek(), field.Value.Peek()));
        field.Model.Interval.Set(2);
        Assert.Null(field.Problem.Peek());
        Assert.Equal(rule with { Interval = 2 }, field.Value.Peek());

        field.Model.EndWay.Set(RecurrenceEndWay.Date);
        RecurrenceRule? ended = field.Value.Peek();
        field.Model.EndDate.Set(new DateOnly(2027, 1, 3));
        Assert.Equal((RecurrenceProblem.EndBeforeStart, ended), (field.Problem.Peek(), field.Value.Peek()));
    }

    /// <summary>
    /// A day no month has is a problem of its own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A yearly field in "en" that starts on 2027-02-10.
    ///
    /// Steps:
    /// - Write 30 as the date.
    ///
    /// Expected:
    /// - NoDate, and the rule of February 10.
    /// </remarks>
    [UiFact]
    public void Date_NoYearHas_IsNoDate()
    {
        using var field = new Harness(null, new DateOnly(2027, 2, 10));
        field.Model.Kind.Set(RecurrenceKind.Yearly);

        field.Model.DayOfMonth.Set(30);

        Assert.Equal(RecurrenceProblem.NoDate, field.Problem.Peek());
        Assert.Equal(RecurrenceRule.Parse("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=10"), field.Value.Peek());
    }

    /// <summary>
    /// A field that opens writes neither the rule nor the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A start on Tuesday 2027-01-05, which none of the rules fits.
    ///
    /// Steps:
    /// - Make a field of the rule; read how often the two signals changed, the kind shown, and the interval and the end shown.
    ///
    /// Expected:
    /// - No change. The kind of the case; <see langword="null"/> for a rule the fields cannot show.
    /// </remarks>
    /// <param name="rule">The rule.</param>
    /// <param name="kind">The kind shown, or -1 for none.</param>
    [UiTheory]
    [InlineData("FREQ=WEEKLY", (int)RecurrenceKind.Weekly)]
    [InlineData("FREQ=WEEKLY;BYDAY=MO", (int)RecurrenceKind.Weekly)]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", (int)RecurrenceKind.Weekdays)]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TU,WE,TH,FR", (int)RecurrenceKind.Weekly)]
    [InlineData("FREQ=MONTHLY", (int)RecurrenceKind.Monthly)]
    [InlineData("FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU;COUNT=3", (int)RecurrenceKind.Yearly)]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=1,15", -1)]
    [InlineData("FREQ=HOURLY", -1)]
    public void Field_Opened_WritesNothing(string rule, int kind)
    {
        RecurrenceRule given = RecurrenceRule.Parse(rule);
        using var field = new Harness(given, new DateOnly(2027, 1, 5));

        Assert.Same(given, field.Value.Peek());
        Assert.Equal(new DateOnly(2027, 1, 5), field.Start.Peek());
        Assert.Equal(kind < 0 ? null : (RecurrenceKind?)kind, field.Model.Kind.Peek());
        Assert.Null(field.Problem.Peek());
    }

    /// <summary>
    /// A rule the fields cannot show stays until the user chooses a kind, also when the app moves the start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field in "en" of <c>FREQ=MONTHLY;BYMONTHDAY=1,15</c> that starts on 2027-01-15.
    ///
    /// Steps:
    /// - Set the start to 2027-01-20; choose "weekly".
    ///
    /// Expected:
    /// - The same rule and the start set; then the weekly rule of Wednesday.
    /// </remarks>
    [UiFact]
    public void Rule_TheFieldsCannotShow_StaysUntilAKindIsChosen()
    {
        RecurrenceRule given = RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=1,15");
        using var field = new Harness(given, new DateOnly(2027, 1, 15));

        field.Start.Set(new DateOnly(2027, 1, 20));
        Assert.Same(given, field.Value.Peek());
        Assert.Equal(new DateOnly(2027, 1, 20), field.Start.Peek());
        field.Model.Kind.Set(RecurrenceKind.Weekly);

        Assert.Equal(RecurrenceRule.Parse("FREQ=WEEKLY;BYDAY=WE"), field.Value.Peek());
    }

    /// <summary>
    /// "Never" clears a rule the fields cannot show.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field in "en" of <c>FREQ=MONTHLY;BYMONTHDAY=1,15</c> that starts on 2027-01-15.
    ///
    /// Steps:
    /// - Choose "never".
    ///
    /// Expected:
    /// - No rule.
    /// </remarks>
    [UiFact]
    public void Never_OverARuleTheFieldsCannotShow_ClearsIt()
    {
        using var field = new Harness(RecurrenceRule.Parse("FREQ=MONTHLY;BYMONTHDAY=1,15"), new DateOnly(2027, 1, 15));

        field.Model.Kind.Set(RecurrenceKind.None);

        Assert.Null(field.Value.Peek());
    }

    /// <summary>
    /// The weeks count from the first day shown once the user chooses a kind, and from the rule's own day until then.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field in "en", whose weeks start on Sunday, of <c>FREQ=WEEKLY;INTERVAL=2;BYDAY=MO;WKST=MO</c>, starting on 2027-01-04.
    ///
    /// Steps:
    /// - Set the interval to 3; choose "daily", then "weekly".
    ///
    /// Expected:
    /// - The week starts on Monday, then on Sunday.
    /// </remarks>
    [UiFact]
    public void WeekStart_KeptUntilAKindIsChosen()
    {
        using var field = new Harness(RecurrenceRule.Parse("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO;WKST=MO"), Monday);

        field.Model.Interval.Set(3);
        DayOfWeek kept = field.Value.Peek()!.WeekStart;
        field.Model.Kind.Set(RecurrenceKind.Daily);
        field.Model.Kind.Set(RecurrenceKind.Weekly);

        Assert.Equal((DayOfWeek.Monday, DayOfWeek.Sunday), (kept, field.Value.Peek()!.WeekStart));
    }

    /// <summary>
    /// A rule the app writes shows in the parts, and choosing "never" clears the rule.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A field in "en" of no rule that starts on 2027-01-04.
    ///
    /// Steps:
    /// - Set the value to <c>FREQ=DAILY;INTERVAL=4;COUNT=7</c>; read the parts; choose "never".
    ///
    /// Expected:
    /// - Daily, 4, and 7 times; then <see langword="null"/>.
    /// </remarks>
    [UiFact]
    public void Value_WrittenByTheApp_ShowsInTheParts()
    {
        using var field = new Harness(null, Monday);

        field.Value.Set(RecurrenceRule.Parse("FREQ=DAILY;INTERVAL=4;COUNT=7"));

        Assert.Equal(RecurrenceKind.Daily, field.Model.Kind.Peek());
        Assert.Equal((4.0, RecurrenceEndWay.Count, 7.0), (field.Model.Interval.Peek(), field.Model.EndWay.Peek(), field.Model.Count.Peek()));
        field.Model.Kind.Set(RecurrenceKind.None);
        Assert.Null(field.Value.Peek());
    }

    // A model over signals, with its effect.
    private sealed class Harness : IDisposable
    {
        private readonly Effect _effect;

        public Harness(RecurrenceRule? rule, DateOnly start)
        {
            (Value, Start) = (Signal.Create(rule), Signal.Create(start));
            Model = new RecurrenceFieldModel(Value, Start, Problem, Signal.Create(CldrLocales.En), firstDay: null, Moved.Add);
            _effect = Effect.Create(Model.Update);
        }

        public Signal<RecurrenceRule?> Value { get; }

        public Signal<DateOnly> Start { get; }

        public Signal<RecurrenceProblem?> Problem { get; } = Signal.Create<RecurrenceProblem?>(null);

        public List<DateOnly> Moved { get; } = [];

        public RecurrenceFieldModel Model { get; }

        public void Dispose() => _effect.Dispose();
    }
}
