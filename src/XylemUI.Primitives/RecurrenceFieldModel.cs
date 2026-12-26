namespace XylemUI.Primitives;

/// <summary>
/// What a recurrence field's list offers.
/// </summary>
internal enum RecurrenceKind
{
    /// <summary>Does not repeat.</summary>
    None,

    /// <summary>Every some days.</summary>
    Daily,

    /// <summary>Every week on the locale's days that are not its weekend.</summary>
    Weekdays,

    /// <summary>Every some weeks on the days chosen.</summary>
    Weekly,

    /// <summary>Every some months on one day.</summary>
    Monthly,

    /// <summary>Every some years on one day.</summary>
    Yearly,
}

/// <summary>
/// How a monthly or a yearly rule names its day.
/// </summary>
internal enum RecurrenceDayWay
{
    /// <summary>By the date.</summary>
    Date,

    /// <summary>By the weekday of one week of the month.</summary>
    Weekday,

    /// <summary>The last day of the month.</summary>
    LastDay,
}

/// <summary>
/// How a rule ends.
/// </summary>
internal enum RecurrenceEndWay
{
    /// <summary>It does not end.</summary>
    Never,

    /// <summary>On a day.</summary>
    Date,

    /// <summary>After a number of dates.</summary>
    Count,
}

/// <summary>
/// The values of a recurrence field's parts, and the rule they make (design §13.1, "予定表の繰り返し", "決まりを入れる欄"). The rule and the
/// start are the app's signals. One effect takes what changed since it ran last, in one order: the rule from outside, the kind, how
/// the day and the end are named, the start; then it makes the rule of the parts and writes it. It holds what it took and wrote,
/// so that its own writes are not taken for the user's.
/// </summary>
internal sealed class RecurrenceFieldModel
{
    private const int DefaultCount = 10;

    private readonly Signal<RecurrenceRule?> _value;
    private readonly Signal<DateOnly> _start;
    private readonly Signal<RecurrenceProblem?> _problem;
    private readonly IReadOnlySignal<LocaleData> _locale;
    private readonly DayOfWeek? _firstDay;
    private readonly Action<DateOnly>? _startMoved;

    private bool _loaded;
    private RecurrenceRule? _tookValue;
    private DateOnly _tookStart;
    private RecurrenceKind? _tookKind;
    private RecurrenceDayWay? _tookDay;
    private RecurrenceEndWay? _tookEnd;

    // The rule the parts made last; a part the user did not touch writes nothing, so that opening a field changes no value.
    private RecurrenceRule? _made;
    private DayOfWeek _weekStart;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecurrenceFieldModel"/> class.
    /// </summary>
    /// <param name="value">The app's rule.</param>
    /// <param name="start">The app's start.</param>
    /// <param name="problem">What is wrong, written here.</param>
    /// <param name="locale">The locale.</param>
    /// <param name="firstDay">The day the weeks start with, or none for the locale's.</param>
    /// <param name="startMoved">Told the new start when the rule moves it.</param>
    public RecurrenceFieldModel(
        Signal<RecurrenceRule?> value,
        Signal<DateOnly> start,
        Signal<RecurrenceProblem?> problem,
        IReadOnlySignal<LocaleData> locale,
        DayOfWeek? firstDay,
        Action<DateOnly>? startMoved
    ) => (_value, _start, _problem, _locale, _firstDay, _startMoved) = (value, start, problem, locale, firstDay, startMoved);

    /// <summary>Gets the kind chosen; <see langword="null"/> while the rule is one the parts cannot show.</summary>
    public Signal<RecurrenceKind?> Kind { get; } = Signal.Create<RecurrenceKind?>(RecurrenceKind.None);

    /// <summary>Gets the number of units between two dates; <see langword="null"/> for an empty box.</summary>
    public Signal<double?> Interval { get; } = Signal.Create<double?>(1);

    /// <summary>Gets the weekdays of a weekly rule.</summary>
    public Signal<IReadOnlySet<DayOfWeek>> Days { get; } = Signal.Create<IReadOnlySet<DayOfWeek>>(new HashSet<DayOfWeek>());

    /// <summary>Gets how the day of a monthly or yearly rule is named.</summary>
    public Signal<RecurrenceDayWay?> DayWay { get; } = Signal.Create<RecurrenceDayWay?>(RecurrenceDayWay.Date);

    /// <summary>Gets the date in the month.</summary>
    public Signal<double?> DayOfMonth { get; } = Signal.Create<double?>(1);

    /// <summary>Gets the week of the month.</summary>
    public Signal<RecurrenceWeek> Week { get; } = Signal.Create(RecurrenceWeek.First);

    /// <summary>Gets the weekday of the week of the month.</summary>
    public Signal<DayOfWeek> Weekday { get; } = Signal.Create(DayOfWeek.Monday);

    /// <summary>Gets the month of a yearly rule, from 1.</summary>
    public Signal<int> Month { get; } = Signal.Create(1);

    /// <summary>Gets how the rule ends.</summary>
    public Signal<RecurrenceEndWay?> EndWay { get; } = Signal.Create<RecurrenceEndWay?>(RecurrenceEndWay.Never);

    /// <summary>Gets the last day.</summary>
    public Signal<DateOnly?> EndDate { get; } = Signal.Create<DateOnly?>(null);

    /// <summary>Gets the problem of the last day's own text, which leaves <see cref="EndDate"/> as it was.</summary>
    public Signal<DateInputProblem?> EndDateProblem { get; } = Signal.Create<DateInputProblem?>(null);

    /// <summary>Gets the number of dates.</summary>
    public Signal<double?> Count { get; } = Signal.Create<double?>(DefaultCount);

    /// <summary>
    /// Returns the day the weeks shown start with.
    /// </summary>
    /// <param name="locale">The locale, whose own first day is taken when the app gives none.</param>
    /// <returns>The day.</returns>
    public DayOfWeek FirstDay(LocaleData locale) => _firstDay ?? locale.FirstDayOfWeek;

    /// <summary>
    /// Takes what changed and writes the rule. It runs in an effect.
    /// </summary>
    public void Update()
    {
        LocaleData locale = _locale.Get();
        RecurrenceRule? value = _value.Get();
        DateOnly start = _start.Get();
        RecurrenceKind? kind = Kind.Get();
        RecurrenceDayWay? day = DayWay.Get();
        RecurrenceEndWay? end = EndWay.Get();
        _ = (Interval.Get(), Days.Get(), DayOfMonth.Get(), Week.Get(), Weekday.Get(), Month.Get());
        _ = (EndDate.Get(), EndDateProblem.Get(), Count.Get());

        if (!_loaded || value != _tookValue)
        {
            Load(value, start, locale);
            return;
        }

        if (kind != _tookKind && kind is { } chosen)
        {
            Choose(chosen, start, locale);
            end = EndWay.Peek();
        }
        else if (day != _tookDay)
        {
            _tookDay = day;
            FillDay(day, start);
        }
        else if (start != _tookStart)
        {
            Follow(start);
        }

        bool moved = start != _tookStart;
        _tookStart = start;
        if (Kind.Peek() is null)
        {
            _problem.Set(null);
            return;
        }

        if (end != _tookEnd)
        {
            _tookEnd = end;
            FillEnd(end, start, locale);
        }

        Write(start, moved, locale);
    }

    /// <summary>
    /// Returns a rule with the day it leaves to the start written out, which the sentence says.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The rule with its day, or the rule itself when it names one or the parts cannot show it.</returns>
    public RecurrenceRule Complete(RecurrenceRule rule)
    {
        DateOnly start = _start.Get();
        if (!rule.IsEditable || rule.DaysOfWeek.Count > 0)
        {
            return rule;
        }

        return rule.Frequency switch
        {
            RecurrenceFrequency.Weekly => rule with { DaysOfWeek = [start.DayOfWeek] },
            RecurrenceFrequency.Monthly => rule with { DayOfMonth = rule.DayOfMonth ?? start.Day },
            RecurrenceFrequency.Yearly => rule with { Month = rule.Month ?? start.Month, DayOfMonth = rule.DayOfMonth ?? start.Day },
            _ => rule,
        };
    }

    // Shows a rule from outside. It is not written back: a rule that leaves its day to the start keeps saying so until the user edits.
    private void Load(RecurrenceRule? rule, DateOnly start, LocaleData locale)
    {
        (_loaded, _tookValue, _tookStart) = (true, rule, start);
        _weekStart = rule?.WeekStart ?? FirstDay(locale);
        RecurrenceKind? kind = KindOf(rule, locale);
        FillFromStart(start);
        Interval.Set(rule is { IsEditable: true } ? rule.Interval : 1);
        if (rule is { IsEditable: true })
        {
            if (rule.DaysOfWeek.Count > 0)
            {
                Days.Set(new HashSet<DayOfWeek>(rule.DaysOfWeek));
                Weekday.Set(rule.DaysOfWeek[0]);
            }

            Month.Set(rule.Month ?? start.Month);
            if (rule.Week is { } week)
            {
                Week.Set(week);
                DayWay.Set(RecurrenceDayWay.Weekday);
            }
            else if (rule.DayOfMonth == -1)
            {
                DayWay.Set(RecurrenceDayWay.LastDay);
            }
            else if (rule.DayOfMonth is { } date)
            {
                DayOfMonth.Set(date);
            }
        }

        RecurrenceEnd end = rule?.End ?? RecurrenceEnd.Never;
        EndWay.Set(
            end.Date is not null ? RecurrenceEndWay.Date
            : end.Count is not null ? RecurrenceEndWay.Count
            : RecurrenceEndWay.Never
        );
        EndDate.Set(end.Date);
        Count.Set(end.Count ?? DefaultCount);
        EndDateProblem.Set(null);
        Kind.Set(kind);
        (_tookKind, _tookDay, _tookEnd) = (kind, DayWay.Peek(), EndWay.Peek());
        _made = Make(locale, out _);
        _problem.Set(null);
    }

    // The user chose a kind: its parts take their first values from the start, and the weeks count from the first day shown.
    private void Choose(RecurrenceKind kind, DateOnly start, LocaleData locale)
    {
        bool wasOther = _tookKind is null or RecurrenceKind.None;
        _tookKind = kind;
        _weekStart = FirstDay(locale);
        Interval.Set(1);
        FillFromStart(start);
        _tookDay = RecurrenceDayWay.Date;
        if (wasOther)
        {
            EndWay.Set(RecurrenceEndWay.Never);
        }
    }

    private void FillFromStart(DateOnly start)
    {
        Days.Set(new HashSet<DayOfWeek> { start.DayOfWeek });
        DayWay.Set(RecurrenceDayWay.Date);
        DayOfMonth.Set(start.Day);
        Month.Set(start.Month);
        FillWeek(start);
    }

    private void FillWeek(DateOnly start)
    {
        Week.Set(start.Day > 28 ? RecurrenceWeek.Last : (RecurrenceWeek)((start.Day - 1) / 7));
        Weekday.Set(start.DayOfWeek);
    }

    private void FillDay(RecurrenceDayWay? way, DateOnly start)
    {
        if (way == RecurrenceDayWay.Weekday)
        {
            FillWeek(start);
        }
        else if (way == RecurrenceDayWay.Date)
        {
            DayOfMonth.Set(start.Day);
        }
    }

    // The user moved the start: the one day the rule names moves with it.
    private void Follow(DateOnly start)
    {
        if (Days.Peek().Count == 1)
        {
            Days.Set(new HashSet<DayOfWeek> { start.DayOfWeek });
        }

        FillWeek(start);
        DayOfMonth.Set(start.Day);
        Month.Set(start.Month);
    }

    // The end takes its first value: 10 times, or the day of the tenth.
    private void FillEnd(RecurrenceEndWay? way, DateOnly start, LocaleData locale)
    {
        if (way == RecurrenceEndWay.Count)
        {
            Count.Set(DefaultCount);
        }
        else if (way == RecurrenceEndWay.Date)
        {
            EndDateProblem.Set(null);
            EndDate.Set(Make(locale, out _, withEnd: false) is { } rule ? DateOfTime(rule, start, DefaultCount) : start);
        }
    }

    // The date of a rule's n-th time from a start. It looks one longer range after the other, so that a rule of a short period
    // does not list the dates of many years.
    private static DateOnly DateOfTime(RecurrenceRule rule, DateOnly start, int n)
    {
        if (rule.FirstDate(start) is not { } first)
        {
            return start;
        }

        for (long days = 64; ; days *= 4)
        {
            var last = DateOnly.FromDayNumber((int)long.Min(first.DayNumber + days, DateOnly.MaxValue.DayNumber));
            IReadOnlyList<DateOnly> dates = rule.GetDates(first, new DateRange(first, last));
            if (dates.Count >= n || last == DateOnly.MaxValue)
            {
                return dates.Count == 0 ? first : dates[int.Min(n, dates.Count) - 1];
            }
        }
    }

    private void Write(DateOnly start, bool moved, LocaleData locale)
    {
        RecurrenceRule? made = Make(locale, out RecurrenceProblem? problem);
        DateOnly? first = start;
        if (problem is null && made is not null)
        {
            first = (made with { End = RecurrenceEnd.Never }).FirstDate(start);
            problem =
                first is null ? RecurrenceProblem.NoDate
                : made.End.Date is { } last && last < first ? RecurrenceProblem.EndBeforeStart
                : null;
        }

        _problem.Set(problem);
        if (problem is not null)
        {
            return;
        }

        // A rule the parts could not show has made none, so "never" chosen over it is told by the value. A rule that was opened and
        // not touched stays, and its start with it, also when the two do not fit.
        bool edited = made != _made || (made is null && _value.Peek() is not null);
        if ((edited || moved) && first is { } fits && fits != start)
        {
            _tookStart = fits;
            _start.Set(fits);
            _startMoved?.Invoke(fits);
        }

        if (edited)
        {
            (_made, _tookValue) = (made, made);
            _value.Set(made);
        }
    }

    // The rule of the parts, and what is wrong with them.
    private RecurrenceRule? Make(LocaleData locale, out RecurrenceProblem? problem, bool withEnd = true)
    {
        problem = null;
        RecurrenceKind kind = Kind.Peek() ?? RecurrenceKind.None;
        if (kind == RecurrenceKind.None)
        {
            return null;
        }

        int interval = 1;
        if (kind != RecurrenceKind.Weekdays && !Whole(Interval.Peek(), int.MaxValue, ref problem, out interval))
        {
            return null;
        }

        var rule = new RecurrenceRule(
            kind switch
            {
                RecurrenceKind.Daily => RecurrenceFrequency.Daily,
                RecurrenceKind.Monthly => RecurrenceFrequency.Monthly,
                RecurrenceKind.Yearly => RecurrenceFrequency.Yearly,
                _ => RecurrenceFrequency.Weekly,
            }
        )
        {
            Interval = interval,
            WeekStart = _weekStart,
        };
        if (kind == RecurrenceKind.Weekdays)
        {
            rule = rule with { DaysOfWeek = Primitive.WeekdaysOf(locale) };
        }
        else if (kind == RecurrenceKind.Weekly)
        {
            if (Days.Peek().Count == 0)
            {
                problem = RecurrenceProblem.NoDays;
                return null;
            }

            rule = rule with { DaysOfWeek = [.. Days.Peek().Order()] };
        }
        else if (kind != RecurrenceKind.Daily)
        {
            if (WithDay(rule, ref problem) is not { } named)
            {
                return null;
            }

            rule = kind == RecurrenceKind.Yearly ? named with { Month = Month.Peek() } : named;
        }

        return withEnd ? WithEnd(rule, ref problem) : rule;
    }

    private RecurrenceRule? WithDay(RecurrenceRule rule, ref RecurrenceProblem? problem) =>
        DayWay.Peek() switch
        {
            RecurrenceDayWay.Weekday => rule with { Week = Week.Peek(), DaysOfWeek = [Weekday.Peek()] },
            RecurrenceDayWay.LastDay => rule with { DayOfMonth = -1 },
            _ => Whole(DayOfMonth.Peek(), 31, ref problem, out int day) ? rule with { DayOfMonth = day } : null,
        };

    private RecurrenceRule? WithEnd(RecurrenceRule rule, ref RecurrenceProblem? problem)
    {
        switch (EndWay.Peek())
        {
            case RecurrenceEndWay.Count:
                return Whole(Count.Peek(), int.MaxValue, ref problem, out int count) ? rule with { End = RecurrenceEnd.After(count) } : null;
            case RecurrenceEndWay.Date:
                if (EndDateProblem.Peek() is { } wrong)
                {
                    problem = wrong.Kind == DateInputError.Empty ? RecurrenceProblem.Empty : RecurrenceProblem.OutOfRange;
                    return null;
                }

                if (EndDate.Peek() is not { } date)
                {
                    problem = RecurrenceProblem.Empty;
                    return null;
                }

                return rule with
                {
                    End = RecurrenceEnd.On(date),
                };
            default:
                return rule;
        }
    }

    private static bool Whole(double? number, int max, ref RecurrenceProblem? problem, out int whole)
    {
        whole = 1;
        if (number is not { } value)
        {
            problem = RecurrenceProblem.Empty;
            return false;
        }

        if (value < 1 || value > max || value != Math.Floor(value))
        {
            problem = RecurrenceProblem.OutOfRange;
            return false;
        }

        whole = (int)value;
        return true;
    }

    // The kind that shows a rule; null for a rule the parts cannot show.
    private static RecurrenceKind? KindOf(RecurrenceRule? rule, LocaleData locale) =>
        rule switch
        {
            null => RecurrenceKind.None,
            { IsEditable: false } => null,
            { Frequency: RecurrenceFrequency.Daily } => RecurrenceKind.Daily,
            { Frequency: RecurrenceFrequency.Monthly } => RecurrenceKind.Monthly,
            { Frequency: RecurrenceFrequency.Yearly } => RecurrenceKind.Yearly,
            _ => rule.Interval == 1 && Primitive.IsWeekdays(rule.DaysOfWeek, locale) ? RecurrenceKind.Weekdays : RecurrenceKind.Weekly,
        };
}
