using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The standard editor of <see cref="Fluent.Schedule{TKey}"/> (row SC5, design §13.1, "予定表", "入力の画面"): a dialog with the title, the
/// switch of the whole days, the start and the end, the resources of a timeline, the recurrence, the category, and the buttons that
/// save, delete, and cancel.
/// </summary>
internal sealed class AppointmentEditor
{
    // The times of an appointment of whole days that is given times: 9:00 to 10:00, from the midnights of its first and last day.
    private static readonly TimeSpan DayStart = TimeSpan.FromHours(9);
    private static readonly TimeSpan DayEnd = TimeSpan.FromHours(10);

    private readonly IReadOnlySignal<FluentTheme> _theme;
    private readonly PrimitiveStrings _strings;
    private readonly AppointmentEditing _editing;
    private readonly FormState _form = new();
    private readonly Signal<string> _title;
    private readonly Signal<bool> _allDay;
    private readonly Signal<DateTime?> _start = Signal.Create<DateTime?>(null);
    private readonly Signal<DateTime?> _end = Signal.Create<DateTime?>(null);
    private readonly Signal<DateRange?> _days = Signal.Create<DateRange?>(null);
    private readonly Signal<AppointmentCategory?> _category;
    private readonly Signal<RecurrenceRule?> _rule;

    // The day of the start, which the recurrence field moves on to the rule's first date, and the one the editor opened with.
    private readonly Signal<DateOnly> _firstDay;
    private readonly DateOnly _openedDay;

    // The resources chosen, of the timeline's; the draft's own keys of others stay with it.
    private readonly SelectionModel<string> _resources = new(SelectionMode.Multiple);

    // Why the app refused, the last time alone. The number tells one refusal from another with the same text, so that each is read.
    private readonly Signal<IReadOnlyList<Refusal>> _refusals = Signal.Create<IReadOnlyList<Refusal>>([]);

    // What the values made as the editor opened, by which a save knows that nothing was changed.
    private readonly AppointmentDraft _opened;

    // The times that come back when the switch of the whole days is turned off, from the midnights of the first and the last day.
    private (TimeSpan Start, TimeSpan End) _times = (DayStart, DayEnd);

    private AppointmentEditor(IReadOnlySignal<FluentTheme> theme, PrimitiveStrings strings, AppointmentEditing editing)
    {
        (_theme, _strings, _editing) = (theme, strings, editing);
        AppointmentDraft draft = editing.Draft;
        _title = Signal.Create(draft.Title);
        _allDay = Signal.Create(draft.AllDay);
        _category = Signal.Create(draft.Category);
        foreach (string key in draft.Resources)
        {
            _resources.Select(key);
        }

        _rule = Signal.Create(draft.Recurrence);
        _openedDay = DateOnly.FromDateTime(draft.Start);
        _firstDay = Signal.Create(_openedDay);
        if (draft.AllDay)
        {
            _days.Set(DaysOf(draft.Start, draft.End));
        }
        else
        {
            _start.Set(draft.Start);
            _end.Set(draft.End);
        }

        _opened = Draft();
    }

    private enum Choice : byte
    {
        Cancel,
        Save,
        Delete,
    }

    /// <summary>
    /// Returns what opens the editor, for a schedule made now.
    /// </summary>
    /// <param name="theme">The theme the editor follows.</param>
    /// <returns>The function, which may be called once the schedule is made.</returns>
    public static Action<AppointmentEditing> Use(IReadOnlySignal<FluentTheme> theme)
    {
        DialogHost dialogs = Dialogs.Use();
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        return editing => new AppointmentEditor(theme, strings.Get(), editing).Open(dialogs);
    }

    private async void Open(DialogHost dialogs)
    {
        var buttons = new List<DialogButton<Choice>> { new(_strings.ScheduleSaveLabel, Choice.Save) { IsDefault = true } };
        if (_editing.Delete is not null)
        {
            // Not marked as destructive, which would give the first focus to the button that cancels: the title has it (the owner's
            // answer, Issue #2094's comment 8094302298).
            buttons.Add(new(_strings.ScheduleDeleteLabel, Choice.Delete, DialogButtonKind.Negative));
        }

        buttons.Add(new(_strings.CancelButtonLabel, Choice.Cancel, DialogButtonKind.Cancel));
        string title = _editing.IsNew ? _strings.ScheduleNewLabel : _strings.ScheduleEditLabel;
        try
        {
            var request = new DialogRequest<Choice>(title, buttons) { Content = Content };
            _ = await dialogs.Show(request, choice => (Accept(choice), choice), CancellationToken.None).ConfigureAwait(true);
        }
        finally
        {
            _editing.Closed();
        }
    }

    // Asks the app for what a button does. Returns whether the dialog closes.
    private bool Accept(Choice choice)
    {
        string? reason = null;
        if (choice == Choice.Save)
        {
            if (!_form.Validate())
            {
                return false;
            }

            AppointmentDraft draft = Draft();
            reason = _editing.Save(draft == _opened ? _editing.Draft : draft);
        }
        else if (choice == Choice.Delete)
        {
            reason = _editing.Delete!();
        }

        if (reason is null)
        {
            return true;
        }

        IReadOnlyList<Refusal> last = _refusals.Get();
        _refusals.Set([new Refusal(last.Count == 0 ? 0 : last[0].Number + 1, reason)]);
        return false;
    }

    // What the fields hold now. A field that holds no time or days was found wrong before this is asked for (Accept).
    private AppointmentDraft Draft()
    {
        string title = _title.Get();
        AppointmentCategory? category = _category.Get();
        AppointmentDraft draft = _allDay.Get()
            ? new AppointmentDraft(title, Midnight(_days.Get()!.Value.Start), MidnightAfter(_days.Get()!.Value.End), AllDay: true, category)
            : new AppointmentDraft(title, _start.Get()!.Value, _end.Get()!.Value, AllDay: false, category);
        return draft with { Resources = Resources(), Recurrence = _rule.Get() };
    }

    // The keys chosen, in the order of the timeline's resources, after the draft's keys that the timeline does not have; the draft's
    // own list while they are the same keys in any order, so that an appointment saved with no change is equal to what it was, also
    // where a drag put a key in the place of another.
    private IReadOnlyList<string> Resources()
    {
        IReadOnlyList<string> had = _editing.Draft.Resources;
        if (_editing.Resources.Count == 0)
        {
            return had;
        }

        var known = new HashSet<string>(_editing.Resources.Select(static resource => resource.Key));
        List<string> keys =
        [
            .. had.Where(key => !known.Contains(key)),
            .. _resources.SelectedKeys(_editing.Resources, static resource => resource.Key),
        ];
        return keys.Count == had.Count && new HashSet<string>(had).SetEquals(keys) ? had : keys;
    }

    private static DateTime Midnight(DateOnly day) => day.ToDateTime(TimeOnly.MinValue);

    private static DateTime MidnightAfter(DateOnly day) => day == DateOnly.MaxValue ? DateTime.MaxValue : Midnight(day.AddDays(1));

    // The days that times touch: an end at a midnight is not in the day it starts, but where the start is there too.
    private static DateRange DaysOf(DateTime start, DateTime end) =>
        new(DateOnly.FromDateTime(start), DateOnly.FromDateTime(end > start ? end.AddTicks(-1) : start));

    private Element Content() => Primitive.Form(_form, Fields);

    private Element Fields()
    {
        Element title = Fluent.Field(Elements.Text(_strings.ScheduleTitleLabel), () => Fluent.TextField(_title));
        Element allDay = Fluent.Switch(Elements.Text(_strings.ScheduleAllDayLabel), _allDay, () => Turn(_allDay.Get())).AlignSelf(AlignItems.Start);
        Element times = Elements.Box(Elements.Show(_allDay, Days, Times));
        Element refusals = Elements.Column().For(_refusals, static refusal => refusal.Number, refusal => Reason(refusal.Get().Text));

        var rows = new List<Element> { title, allDay, times };
        if (_editing.Resources.Count > 0)
        {
            rows.Add(ResourceField());
        }

        if (_editing.Repeats is { } repeats)
        {
            rows.Add(repeats(new RepeatLook(), _rule, _firstDay));
            _ = Effect.Create(FollowStart);
            _ = Effect.Create(FollowRule);
        }

        if (_editing.Categories.Count > 0)
        {
            rows.Add(Category());
        }

        rows.Add(refusals);
        Element fields = Elements.Column([.. rows]);
        _ = Effect.Create(() => fields.Gap(_theme.Get().Spacing.SpacingVerticalM));
        return fields;
    }

    // Gives the days the times had, or the times the days have, once a press has turned the switch.
    private void Turn(bool allDay)
    {
        if (allDay)
        {
            if (_start.Get() is { } start && _end.Get() is { } end)
            {
                DateRange days = DaysOf(start, end);
                _times = (start - Midnight(days.Start), end - Midnight(days.End));
                _days.Set(days);
            }
        }
        else if (_days.Get() is { } days)
        {
            DateTime start = Midnight(days.Start) + _times.Start;
            DateTime end = Midnight(days.End) + _times.End;

            // An appointment over a midnight whose days are now one ends in the next.
            _start.Set(start);
            _end.Set(end < start ? end.AddDays(1) : end);
        }
    }

    // The day of the start, or none while its field has none.
    private DateOnly? StartDay() =>
        _allDay.Get() ? _days.Get()?.Start
        : _start.Get() is { } start ? DateOnly.FromDateTime(start)
        : null;

    // Gives the recurrence field the day the user gave the start.
    private void FollowStart()
    {
        if (StartDay() is { } day)
        {
            _firstDay.Set(day);
        }
    }

    // Moves the times by as many days as the recurrence field moved the start.
    private void FollowRule()
    {
        DateOnly day = _firstDay.Get();
        Primitive.Untracked(() =>
        {
            if (StartDay() is not { } from || from == day)
            {
                return;
            }

            int days = day.DayNumber - from.DayNumber;
            if (_allDay.Get())
            {
                _days.Set(new DateRange(day, Primitive.ScheduleDate(_days.Get()!.Value.End, days)));
                return;
            }

            _start.Set(day.ToDateTime(TimeOnly.FromDateTime(_start.Get()!.Value)));
            if (_end.Get() is { } end)
            {
                long ticks = end.Ticks + (days * TimeSpan.TicksPerDay);
                _end.Set(new DateTime(Math.Clamp(ticks, DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks)));
            }
        });
    }

    private Element Times() => ByRule(TimesOf);

    private Element Days() => ByRule(keepsStart => keepsStart ? LastDay() : AllDays());

    // Makes the fields again when the user gives another rule to one that the recurrence field cannot show. Such a rule holds the day of
    // the start, which is then text: on another day the two would not fit.
    private Element ByRule(Func<bool, Element> make)
    {
        Computed<bool> keepsStart = Computed.Create(() => _rule.Get() is { IsEditable: false });
        return Elements.Box(Elements.Show(keepsStart, () => make(true), () => make(false)));
    }

    private Element TimesOf(bool keepsStart) =>
        Fluent.Field(default, () =>
            Fluent.DateTimeRangeField(
                _start,
                _end,
                new DateTimeFieldOptions
                {
                    Required = true,
                    MovesEnd = true,
                    KeepsStartDay = keepsStart,
                    SideDress = (index, box, _) => Side(index, keepsStart && index == 0 ? Elements.Row(StartText(), box) : box),
                }
            )
        );

    private Element AllDays() =>
        Fluent.Field(default, () =>
            Fluent.CalendarDatePicker(
                _days,
                new CalendarDatePickerOptions
                {
                    Required = true,
                    MovesEnd = true,
                    SideDress = Side,
                }
            )
        );

    // The whole days from a first one that stays: its text, and the field of the last.
    private Element LastDay()
    {
        Signal<DateOnly?> last = Signal.Create<DateOnly?>(null);
        _ = Effect.Create(() => last.Set(_days.Get()?.End));
        _ = Effect.Create(() =>
        {
            if (last.Get() is { } day)
            {
                _days.Set(new DateRange(_openedDay, day));
            }
        });
        IReadOnlySignal<LocaleData> locale = Localization.Data.Use();

        // The start has nothing that takes the focus, so the field of the end reads its day too.
        Element end = Fluent.Field(Elements.Text(_strings.ScheduleEndLabel), () =>
            Fluent
                .CalendarDatePicker(
                    last,
                    new CalendarDatePickerOptions
                    {
                        Required = true,
                        Calendar = new CalendarOptions { Min = _openedDay },
                    }
                )
                .Accessible(Computed.Create(() => new AccessibilityInfo { Description = $"{_strings.DateRangeStartLabel} {StartDay(locale.Get())}" }))
        );
        _ = Effect.Create(() => end.Margin(_theme.Get().Spacing.SpacingHorizontalS, 0, 0, 0));
        Element start = Side(0, StartText())
            .Accessible(
                Computed.Create(() =>
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Group,
                        Name = _strings.DateRangeStartLabel,
                        Description = StartDay(locale.Get()),
                    }
                )
            );
        return Elements.Row(start, end);
    }

    private string StartDay(LocaleData locale) => DateFormatter.FromSkeleton(locale, "yMd", use24HourFormat: false).Of(_openedDay).ToString();

    // The day of the start as text, of the height of a field's box. Assistive technology reads it as the description of the start's
    // group: as a text of its own, NVDA would read it with the dialog's name.
    private Element StartText()
    {
        IReadOnlySignal<LocaleData> locale = Localization.Data.Use();
        Element text = Elements.Text(() => StartDay(locale.Get())).Accessible(new AccessibilityInfo { Excluded = true });
        _ = Effect.Create(() => text.Margin(0, 0, _theme.Get().Spacing.SpacingHorizontalS, 0));
        return Elements.Row(text).AlignItems(AlignItems.Center).MinHeight(32);
    }

    // A side's box under its label, which looks as a field's. Assistive technology reads the side's own name, "Start Date" and
    // "End Date", which the label's word is part of.
    private Element Side(int index, Element box)
    {
        Element label = Elements.Text(index == 0 ? _strings.ScheduleStartLabel : _strings.ScheduleEndLabel);
        _ = label.Accessible(new AccessibilityInfo { Excluded = true });
        _ = Effect.Create(() =>
        {
            FluentSpacing s = _theme.Get().Spacing;

            // The end's box is this far after the start's.
            float before = index == 0 ? 0 : s.SpacingHorizontalS;
            _ = label.Padding(0, s.SpacingVerticalXXS, 0, s.SpacingVerticalXXS).Margin(before, 0, 0, s.SpacingVerticalXXS);
        });
        return Elements.Column(label, box);
    }

    // The timeline's resources, any of which may be chosen: a list with a check box on each row, in the order the app gives them.
    private Element ResourceField() =>
        Fluent.Field(Elements.Text(_strings.ScheduleResourcesLabel), () =>
            Fluent
                .ListBox(
                    Signal.Create(_editing.Resources),
                    static resource => resource.Key,
                    _resources,
                    static look => Elements.Text(() => look.Item.Get().Name).TextTrimming(TextTrimming.End)
                )
                .MaxHeight(160)
        );

    private Element Category()
    {
        var choices = new List<AppointmentCategory?> { null };
        choices.AddRange(_editing.Categories);
        if (_editing.Draft.Category is { } own && !choices.Contains(own))
        {
            choices.Add(own);
        }

        string NameOf(AppointmentCategory? category) => category?.Name ?? _strings.ScheduleNoCategoryLabel;
        return Fluent.Field(Elements.Text(_strings.ScheduleCategoryLabel), () =>
            Fluent.Select(_category, choices, one => Named(one, NameOf(one)), new SelectOptions<AppointmentCategory?> { TextOf = NameOf })
        );
    }

    // A category's name after a dot of its color, which high contrast does without.
    private Element Named(AppointmentCategory? category, string name)
    {
        Element text = Elements.Text(name);
        if (category is null)
        {
            return text;
        }

        Computed<bool> colored = Computed.Create(() => _theme.Get().Variant != ThemeVariant.HighContrast);
        Element dot = Elements.Show(colored, () =>
        {
            Element made = Elements.Box().Width(12).Height(12).Background(category.Color).FlexShrink(0);
            _ = Effect.Create(() =>
            {
                FluentTheme t = _theme.Get();
                _ = made.CornerRadius(t.Radii.BorderRadiusCircular).Margin(0, 0, t.Spacing.SpacingHorizontalS, 0);
            });
            return made;
        });
        return Elements.Row(dot, text).AlignItems(AlignItems.Center);
    }

    // Why the app refused, which is read out as it comes and shown where a short window had scrolled it away.
    private Element Reason(string reason)
    {
        Element bar = Fluent.InfoBar(Signal.Create(true), new InfoBarContent(reason) { Severity = InfoSeverity.Error, IsClosable = false });

        // As far above the buttons as below the category.
        _ = Effect.Create(() => bar.Margin(0, 0, 0, _theme.Get().Spacing.SpacingVerticalM));
        ThemeLayout.BringIntoView(bar);
        return bar;
    }

    // The theme's recurrence field.
    private sealed class RepeatLook : ScheduleRepeatLook
    {
        public override Element Field(Signal<RecurrenceRule?> value, Signal<DateOnly> start, RecurrenceFieldOptions options) =>
            Fluent.RecurrenceField(value, start, options);
    }

    private readonly record struct Refusal(int Number, string Text)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Refusal";
            }

            var text = RecordText.Begin("Refusal");
            return RecordText.End(text, PrintMembers(text));
        }
    }
}
