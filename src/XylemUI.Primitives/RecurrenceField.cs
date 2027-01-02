using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The recurrence field (design §13.1, "予定表の繰り返し", "決まりを入れる欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a field that enters how an appointment repeats (design §13.1, "予定表の繰り返し", "決まりを入れる欄"): a list of six kinds,
    /// and below it the parts of the kind chosen, which take their first values from the start: the number of units between two
    /// dates, the weekdays or the day of the month or the year, and the end. A sentence below them says the rule
    /// (<see cref="RecurrenceText"/>), and assistive technology reads it as the group's description. While a part is wrong, it shows
    /// why, the sentence is hidden, <see cref="RecurrenceFieldOptions.Problem"/> says so, and the rule stays the last correct one. A rule the parts cannot
    /// show (<see cref="RecurrenceRule.IsEditable"/> is <see langword="false"/>) is kept as it is until the user chooses a kind. The
    /// field has no look of its own.
    /// </summary>
    /// <param name="value">The rule, <see langword="null"/> for an appointment that does not repeat, written both ways. Making the field
    /// does not write it.</param>
    /// <param name="start">The first day of the appointment, written both ways: when the user's rule does not fit it, the field moves it
    /// on to the rule's first date; when the app moves it, the one weekday, date, or month the rule names moves with it.</param>
    /// <param name="options">The settings; the defaults when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> or <paramref name="start"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    [UiThreadOnly]
    public static Element RecurrenceField(Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(start);
        RequireScope(nameof(RecurrenceField));
        return new RecurrenceFieldView(value, start, options ?? new RecurrenceFieldOptions()).Build();
    }

    // The parts of a recurrence field over its model. Each is made once and shown while the kind needs it, so that the focus and what
    // the user typed stay.
    private sealed class RecurrenceFieldView
    {
        private static readonly RecurrenceKind?[] Kinds =
        [
            RecurrenceKind.None,
            RecurrenceKind.Daily,
            RecurrenceKind.Weekdays,
            RecurrenceKind.Weekly,
            RecurrenceKind.Monthly,
            RecurrenceKind.Yearly,
        ];

        private static readonly RecurrenceWeek[] Weeks = Enum.GetValues<RecurrenceWeek>();
        private static readonly DayOfWeek[] Days = Enum.GetValues<DayOfWeek>();
        private static readonly int[] Months = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

        private readonly Signal<RecurrenceRule?> _value;
        private readonly Signal<RecurrenceProblem?> _problem;
        private readonly IReadOnlySignal<LocaleData> _locale;
        private readonly IReadOnlySignal<PrimitiveStrings> _strings;
        private readonly RecurrenceFieldParts _parts;
        private readonly RecurrenceFieldModel _model;
        private readonly IAnnouncer? _announcer;

        public RecurrenceFieldView(Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions options)
        {
            _value = value;
            _problem = options.Problem ?? Signal.Create<RecurrenceProblem?>(null);
            _ = Announcer.Current.TryUse(out _announcer);
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();
            _parts = options.Parts ?? new RecurrenceFieldParts();
            _model = new RecurrenceFieldModel(value, start, _problem, _locale, options.FirstDayOfWeek, SayMoved);
            _ = Effect.Create(_model.Update);
        }

        public Element Build()
        {
            FieldContext? field = FieldContext.Current.Use();
            Element root = FieldContext.Current.Provide(null, Fields);
            field?.TakePart(root);

            // The part's own name, which the label of the field around it comes before (design §4.4.1, "Folding on Windows").
            _ = Effect.Create(() =>
                root.Tree!.SetPartAccessibility(
                    root.Node,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Group,
                        Name = _strings.Get().RecurrenceLabel,
                        Description = Sentence(),
                    }
                )
            );
            return root;
        }

        private Element Fields()
        {
            Element kind = Part(
                s => s.RecurrenceLabel,
                () =>
                    _parts.Select(
                        _model.Kind,
                        Kinds,
                        one => Elements.Text(() => KindText(one)),
                        new SelectOptions<RecurrenceKind?> { TextOf = KindText }
                    ),
                static () => false
            );
            Element interval = Part(
                s => s.RecurrenceIntervalLabel,
                () => _parts.Line(Number(_model.Interval, s => s.RecurrenceIntervalLabel, int.MaxValue, UnitText), Unread(UnitText)),
                () => IsWrong(_model.Interval)
            );
            Element days = Part(s => s.RecurrenceDaysLabel, Weekdays, () => _problem.Get() == RecurrenceProblem.NoDays);
            Element day = Part(
                s => s.RecurrenceDayLabel,
                Day,
                () => _problem.Get() == RecurrenceProblem.NoDate || (_model.DayWay.Get() == RecurrenceDayWay.Date && IsWrong(_model.DayOfMonth))
            );
            Element end = Part(s => s.RecurrenceEndLabel, End, EndIsWrong);
            Element sentence = Unread(Sentence);
            Element root = _parts.Stack(kind, interval, days, day, end, sentence);
            _ = Effect.Create(() =>
            {
                RecurrenceKind? shown = _model.Kind.Get();
                bool repeats = shown is not (null or RecurrenceKind.None);
                _ = ThemeLayout.Show(interval, repeats && shown != RecurrenceKind.Weekdays);
                _ = ThemeLayout.Show(days, shown == RecurrenceKind.Weekly);
                _ = ThemeLayout.Show(day, shown is RecurrenceKind.Monthly or RecurrenceKind.Yearly);
                _ = ThemeLayout.Show(end, repeats);
                _ = ThemeLayout.Show(sentence, shown != RecurrenceKind.None && _problem.Get() is null);
            });
            return root;
        }

        // Makes parts that would each take the label's field, and gives the label to the group they are in.
        private static Element Grouped(Func<Element> make, Func<Element, Element>? around = null)
        {
            FieldContext? field = FieldContext.Current.Use();
            Element group = FieldContext.Current.Provide(null, make);
            field?.TakePart(group);
            return around is null ? group : FieldContext.Current.Provide(null, () => around(group));
        }

        // A part with its label, and the text of the problem while the problem is its own. The field is told of it too, so that a form
        // finds it (FormState.Validate).
        private Element Part(Func<PrimitiveStrings, string> label, Func<Element> control, Func<bool> isWrong)
        {
            Computed<string?> error = Computed.Create(() => _problem.Get() is { } problem && isWrong() ? ProblemText(problem) : null);
            return _parts.Field(
                Elements.Text(() => label(_strings.Get())),
                () =>
                {
                    FieldContext.Current.Use()?.ReportProblem(error);
                    return control();
                },
                new FieldOptions
                {
                    Message = Computed.Create<FieldMessage?>(() => error.Get() is { } text ? new FieldMessage(FieldMessageKind.Error, text) : null),
                }
            );
        }

        private Element Number(Signal<double?> value, Func<PrimitiveStrings, string> name, int max, Func<string>? unit = null)
        {
            Element box = _parts.Number(value, new NumberBoxOptions { Min = 1, Max = max });
            _ = box.Accessible(Computed.Create(() => new AccessibilityInfo { Name = name(_strings.Get()), Description = unit?.Invoke() }));
            return box;
        }

        // A text that assistive technology reads as the description of a part. NVDA takes a dialog's plain texts for its message, so a
        // text of its own would be read when the dialog opens, without the part it belongs to.
        private static Element Unread(Func<string> text) => Elements.Text(text).Accessible(Roles.Excluded);

        private Element Weekdays()
        {
            // The order follows the locale, so the row is made again with it.
            Computed<DayOfWeek> first = Computed.Create(() => _model.FirstDay(_locale.Get()));
            return Box()
                .Accessible(new AccessibilityInfo { Role = SemanticsRole.Group })
                .For(
                    Computed.Create<IReadOnlyList<DayOfWeek>>(() => [first.Get()]),
                    static d => d,
                    d =>
                    {
                        var days = new DayOfWeek[7];
                        for (int i = 0; i < 7; i++)
                        {
                            days[i] = (DayOfWeek)(((int)d.Get() + i) % 7);
                        }

                        return _parts.Weekdays(
                            _model.Days,
                            days,
                            one => Elements.Text(() => DayName(one, "E")),
                            (button, index) =>
                                button.Accessible(Computed.Create(() => new AccessibilityInfo { Name = DayName(days[index], "EEEE") })),
                            new SegmentedButtonOptions<DayOfWeek> { MultiSelect = true, AllowEmpty = true }
                        );
                    }
                );
        }

        // The day of a monthly or a yearly rule: a date, a weekday of a week, or the last day; a yearly one chooses its month first.
        private Element Day()
        {
            Element month = FieldContext.Current.Provide(null, () =>
                Named(_parts.Select(_model.Month, Months, m => Elements.Text(() => MonthName(m)), new SelectOptions<int> { TextOf = MonthName }), s =>
                    s.RecurrenceMonthLabel
                )
            );
            _ = Effect.Create(() => ThemeLayout.Show(month, _model.Kind.Get() == RecurrenceKind.Yearly));
            return Grouped(DayWays, ways => _parts.Above(month, ways));
        }

        private Element DayWays() => RadioGroup(_model.DayWay, () =>
            {
                Element date = Number(_model.DayOfMonth, s => s.RecurrenceDateLabel, 31);
                Element week = Named(
                    _parts.Select(_model.Week, Weeks, w => Elements.Text(() => WeekName(w)), new SelectOptions<RecurrenceWeek> { TextOf = WeekName }),
                    s => s.RecurrenceWeekLabel
                );
                Element weekday = Named(
                    _parts.Select(
                        _model.Weekday,
                        Days,
                        d => Elements.Text(() => DayName(d, "EEEE")),
                        new SelectOptions<DayOfWeek> { TextOf = d => DayName(d, "EEEE") }
                    ),
                    s => s.RecurrenceWeekdayLabel
                );
                ShowWhen(() => _model.DayWay.Get() == RecurrenceDayWay.Date, date);
                ShowWhen(() => _model.DayWay.Get() == RecurrenceDayWay.Weekday, week, weekday);
                return Column(
                    _parts.Line(Radio(RecurrenceDayWay.Date, s => s.RecurrenceDateLabel), date),
                    _parts.Line(Radio(RecurrenceDayWay.Weekday, s => s.RecurrenceWeekdayLabel), week, weekday),
                    Radio(RecurrenceDayWay.LastDay, s => s.RecurrenceLastDayLabel)
                );
            });

        private Element End() => Grouped(EndWays);

        private Element EndWays() => RadioGroup(_model.EndWay, () =>
            {
                Element date = Named(
                    _parts.Date(_model.EndDate, new CalendarDatePickerOptions { Required = true, Problem = _model.EndDateProblem }),
                    s => s.RecurrenceEndDateLabel
                );
                string Times() => _strings.Get().RecurrenceTimesLabel(Whole(_model.Count.Get()));
                Element count = Number(_model.Count, s => s.RecurrenceEndCountLabel, int.MaxValue, Times);
                Element times = Unread(Times);
                ShowWhen(() => _model.EndWay.Get() == RecurrenceEndWay.Date, date);
                ShowWhen(() => _model.EndWay.Get() == RecurrenceEndWay.Count, count, times);
                return Column(
                    Radio(RecurrenceEndWay.Never, s => s.RecurrenceEndNeverLabel),
                    _parts.Line(Radio(RecurrenceEndWay.Date, s => s.RecurrenceEndDateLabel), date),
                    _parts.Line(Radio(RecurrenceEndWay.Count, s => s.RecurrenceEndCountLabel), count, times)
                );
            });

        private Element Radio<T>(T value, Func<PrimitiveStrings, string> text)
            where T : notnull => _parts.Radio(value, Elements.Text(() => text(_strings.Get())));

        private Element Named(Element part, Func<PrimitiveStrings, string> name)
        {
            _ = part.Accessible(Computed.Create(() => new AccessibilityInfo { Name = name(_strings.Get()) }));
            return part;
        }

        private static void ShowWhen(Func<bool> shown, params Element[] parts) =>
            _ = Effect.Create(() =>
            {
                bool now = shown();
                foreach (Element part in parts)
                {
                    _ = ThemeLayout.Show(part, now);
                }
            });

        private bool IsWrong(Signal<double?> number) =>
            _problem.Get() is RecurrenceProblem.Empty or RecurrenceProblem.OutOfRange && !(number.Get() is >= 1 and var n && n == Math.Floor(n));

        private bool EndIsWrong() =>
            _problem.Get() == RecurrenceProblem.EndBeforeStart
            || (_problem.Get() is RecurrenceProblem.Empty or RecurrenceProblem.OutOfRange && !IsWrong(_model.Interval) && !DayIsWrong());

        private bool DayIsWrong() =>
            _model.Kind.Get() is RecurrenceKind.Monthly or RecurrenceKind.Yearly
            && _model.DayWay.Get() == RecurrenceDayWay.Date
            && IsWrong(_model.DayOfMonth);

        // The rule in words, and nothing while a part is wrong: the rule is then the last correct one, which the parts do not show. A
        // rule that leaves its day to the start is said with it.
        private string Sentence() =>
            _problem.Get() is null && _value.Get() is { } rule ? RecurrenceText(_model.Complete(rule), _strings.Get(), _locale.Get()) : string.Empty;

        private string KindText(RecurrenceKind? kind)
        {
            PrimitiveStrings s = _strings.Get();
            return kind switch
            {
                RecurrenceKind.None => s.RecurrenceNoneLabel,
                RecurrenceKind.Daily => s.RecurrenceDailyLabel,
                RecurrenceKind.Weekdays => s.RecurrenceWeekdaysLabel,
                RecurrenceKind.Weekly => s.RecurrenceWeeklyLabel,
                RecurrenceKind.Monthly => s.RecurrenceMonthlyLabel,
                RecurrenceKind.Yearly => s.RecurrenceYearlyLabel,
                _ => s.RecurrenceCustomLabel,
            };
        }

        private string UnitText()
        {
            PrimitiveStrings s = _strings.Get();
            int count = Whole(_model.Interval.Get());
            return _model.Kind.Get() switch
            {
                RecurrenceKind.Daily => s.RecurrenceUnitDaysLabel(count),
                RecurrenceKind.Monthly => s.RecurrenceUnitMonthsLabel(count),
                RecurrenceKind.Yearly => s.RecurrenceUnitYearsLabel(count),
                _ => s.RecurrenceUnitWeeksLabel(count),
            };
        }

        private string ProblemText(RecurrenceProblem problem)
        {
            PrimitiveStrings s = _strings.Get();
            return problem switch
            {
                RecurrenceProblem.Empty => s.RecurrenceEmptyMessage,
                RecurrenceProblem.OutOfRange => s.RecurrenceOutOfRangeMessage,
                RecurrenceProblem.NoDays => s.RecurrenceNoDaysMessage,
                RecurrenceProblem.NoDate => s.RecurrenceNoDateMessage,
                _ => s.RecurrenceEndBeforeStartMessage,
            };
        }

        // Reads the new start once, for a user who does not see that the field moved it. The model calls it in its effect, which must
        // not run again for a change of the words.
        private void SayMoved(DateOnly start) =>
            Primitive.Untracked(() =>
                _announcer?.Announce(_strings.Get().RecurrenceStartMovedAnnouncement(Name(start, "yMMMd")), AnnouncePriority.Normal)
            );

        private static int Whole(double? number) => number is >= 1 and <= int.MaxValue ? (int)number.Value : 1;

        private string WeekName(RecurrenceWeek week) => _strings.Get().RecurrenceWeekLabelOf(WeekKey(week));

        // 2000-01-02 is a Sunday.
        private string DayName(DayOfWeek day, string skeleton) => Name(new DateOnly(2000, 1, 2).AddDays((int)day), skeleton);

        private string MonthName(int month) => Name(new DateOnly(2000, month, 1), "MMMM");

        private string Name(DateOnly date, string skeleton) =>
            DateFormatter.FromSkeleton(_locale.Get(), skeleton, use24HourFormat: false).Of(date).ToString();
    }
}
