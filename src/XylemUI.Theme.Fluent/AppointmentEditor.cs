using XylemUI.Primitives;
using XylemUI.RecordTextSwitches.ThemeFluent;

namespace XylemUI.Theme.Fluent;

/// <summary>
/// The standard editor of <see cref="Fluent.Schedule{TKey}"/> (row SC5, design §13.1, "予定表", "入力の画面"): a dialog with the title, the
/// switch of the whole days, the start and the end, the resources of a timeline, the category, and the buttons that save, delete, and
/// cancel.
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
        return draft with { Resources = Resources() };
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
        Element times = Elements.Box(Elements.Show(_allDay, () => Fluent.Field(default, Days), () => Fluent.Field(default, Times)));
        Element refusals = Elements.Column().For(_refusals, static refusal => refusal.Number, refusal => Reason(refusal.Get().Text));

        // The recurrence of row SC7 goes between the times and the category (design §13.1, "予定表の繰り返し").
        List<Element> all = [title, allDay, times];
        if (_editing.Resources.Count > 0)
        {
            all.Add(ResourceField());
        }

        if (_editing.Categories.Count > 0)
        {
            all.Add(Category());
        }

        all.Add(refusals);
        Element fields = Elements.Column([.. all]);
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

    private Element Times() =>
        Fluent.DateTimeRangeField(
            _start,
            _end,
            new DateTimeFieldOptions
            {
                Required = true,
                MovesEnd = true,
                SideDress = (index, box, _) => Side(index, box),
            }
        );

    private Element Days() =>
        Fluent.CalendarDatePicker(
            _days,
            new CalendarDatePickerOptions
            {
                Required = true,
                MovesEnd = true,
                SideDress = Side,
            }
        );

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
