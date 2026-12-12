using System.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The calendar date picker (design §13.1, "The date and time group", "CalendarDatePicker").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a calendar date picker of one day (design §13.1, "The date and time group", "CalendarDatePicker"): a text field that
    /// shows the day in the locale's short form (<c>yMd</c>) and a button that opens a calendar below them. Enter and the focus
    /// leaving the field read the text: a date in the range and not disabled becomes the value, and the text then shows it in the
    /// short form; empty text clears the value. Text that is not such a date stays as typed, the value does not change, and the
    /// problem is written to <see cref="CalendarDatePickerOptions.Problem"/> and marks the field invalid. Alt+Down, Alt+Up, F4, and
    /// a press of the button open and close the calendar, whose grid then takes the focus; choosing a day closes it, and the focus
    /// goes back to the field. The picker has no look of its own.
    /// </summary>
    /// <param name="value">The day chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The calendar, the typing, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The calendar's <see cref="CalendarOptions.Min"/> is after its
    /// <see cref="CalendarOptions.Max"/>.</exception>
    public static Element CalendarDatePicker(Signal<DateOnly?> value, CalendarDatePickerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(CalendarDatePicker));
        return new DatePickerState(value, null, options).Build();
    }

    /// <summary>
    /// Makes a calendar date picker of a range of days (design §13.1, "The date and time group", "CalendarDatePicker"): two text
    /// fields, the first day and the last, and a button that opens a calendar that chooses a range. Enter in either field and the
    /// focus leaving the two read both texts: two dates in order, in the range, with no disabled day between them, become the
    /// value; an end before the start is <see cref="DateInputError.EndBeforeStart"/> and is not swapped. The calendar closes when
    /// the range's end is chosen. With <see cref="CalendarDatePickerOptions.AllowTextInput"/> off, one read-only field shows the
    /// range in the locale's form of a range. Otherwise as <see cref="CalendarDatePicker(Signal{DateOnly?}, CalendarDatePickerOptions?)"/>.
    /// </summary>
    /// <param name="value">The range chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The calendar, the typing, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The calendar's <see cref="CalendarOptions.Min"/> is after its
    /// <see cref="CalendarOptions.Max"/>.</exception>
    public static Element CalendarDatePicker(Signal<DateRange?> value, CalendarDatePickerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(CalendarDatePicker));
        return new DatePickerState(null, value, options).Build();
    }

    // One calendar date picker: its fields, its button, the popup of its calendar, and what it read last.
    private sealed class DatePickerState
    {
        private readonly Signal<DateOnly?>? _single;
        private readonly Signal<DateRange?>? _range;
        private readonly CalendarDatePickerOptions _options;
        private readonly Signal<string> _startText = Signal.Create(string.Empty);
        private readonly Signal<string> _endText = Signal.Create(string.Empty);
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly Signal<DateInputProblem?> _problem;
        private UiTree _tree = null!;
        private IReadOnlySignal<LocaleData> _locale = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private PopupBlock _block = null!;
        private CalendarState? _calendar;
        private NodeHandle _popupRoot;
        private NodeHandle _button;
        private NodeHandle _start;
        private NodeHandle _end;

        // The format of the short date the fields write and read, and the locale it was made for.
        private DateFormatter? _format;
        private LocaleData? _formatLocale;

        // Which fields the last reading found wrong.
        private bool _startInvalid;
        private bool _endInvalid;

        // Whether the value was written by a reading, whose report the reaction that shows the value then keeps.
        private bool _keepReport;

        public DatePickerState(Signal<DateOnly?>? single, Signal<DateRange?>? range, CalendarDatePickerOptions? options)
        {
            (_single, _range) = (single, range);
            _options = options ?? new CalendarDatePickerOptions();
            if (_options.Calendar is { Min: { } min, Max: { } max } && min > max)
            {
                throw new ArgumentException("The Min of a calendar is not after its Max.", nameof(options));
            }

            _problem = _options.Problem ?? Signal.Create<DateInputProblem?>(null);
        }

        // Two fields: a range whose days are typed (Flutter's input of a range is two fields, date_picker.dart lines 3455 to 3490).
        private bool TwoFields => _range is not null && _options.AllowTextInput;

        private bool IsOpen => _block.Popup is { Closing: false };

        public Element Build()
        {
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();

            // The fields are made again when the locale changes, so that their hint shows the new order and separators.
            IReadOnlySignal<IReadOnlyList<LocaleData>> locale = Computed.Create<IReadOnlyList<LocaleData>>(() => [_locale.Get()]);
            Element fields = Row();
            _tree = fields.Tree!;
            fields = fields.For(locale, static l => l, l => Fields(l.Get()));

            // The button takes no focus, as Avalonia's (CalendarDatePicker.xaml line 126 at 12.1.4): the keys open the calendar
            // from the field. Assistive technology's Expand and Collapse open and close it.
            Element button = Box(Elements.Text("▾")).KeepsFocusOnPress().OnClick(Toggle).OnExpand(Open).OnCollapse(Close);
            _button = button.Node;
            Element row = Row(fields, button);
            Element anchor = _options.Field?.Invoke(row) ?? row;
            _block = PopupBlock.Create(
                _tree,
                anchor.Node,
                _open,
                Popup,
                new PopupOptions
                {
                    Placement = PopupPlacement.Below,
                    ConsumeOutsidePress = true,
                    Motion = _options.Motion,
                },
                _ => _calendar?.FocusEntry()
            );

            // The value shown: the field's text follows the value and the locale, and a value written clears what was found wrong.
            _ = Effect.Create(ShowValue);
            _ = Effect.Create(() =>
            {
                bool open = _open.Get();
                string name = _strings.Get().OpenCalendarLabel;
                _tree.SetPartAccessibility(
                    _button,
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Button,
                        Name = name,
                        States = SemanticsStates.Expandable | (open ? SemanticsStates.Expanded : 0),
                    }
                );
            });
            return anchor
                .PartKeyContext(PrimitiveKeyBindings.DatePickerContext)
                .OnActionsOf<SelectAction>(FieldAction)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        }

        // The text fields of a locale: one, or the start and the end of a range that is typed.
        private Element Fields(LocaleData locale)
        {
            PrimitiveStrings strings = Untracked(_strings);
            string hint = Hint(FormatOf(locale), strings);
            var settings = new TextFieldOptions
            {
                Placeholder = _options.AllowTextInput ? hint : null,
                ReadOnly = !_options.AllowTextInput,
                OnSubmit = _ => Read(),
            };
            Element start = TextField(_startText, settings);
            _start = start.Node;
            if (!_options.AllowTextInput)
            {
                // A field that cannot be typed in opens the calendar on a press (design §13.1, PR #1003's question 26).
                _ = start.OnClick(Open);
            }

            if (!TwoFields)
            {
                _end = default;
                MarkField(_start, null, _startInvalid);
                return start;
            }

            Element end = TextField(_endText, settings);
            _end = end.Node;
            MarkField(_start, strings.DateRangeStartLabel, _startInvalid);
            MarkField(_end, strings.DateRangeEndLabel, _endInvalid);
            return Row(start, end);
        }

        private DateFormatter FormatOf(LocaleData locale)
        {
            if (_format is null || _formatLocale != locale)
            {
                (_format, _formatLocale) = (DateFormatter.FromSkeleton(locale, "yMd", use24HourFormat: false), locale);
            }

            return _format;
        }

        // The hint of an empty field: the locale's short date with each field's letters, as Flutter's dateHelpText (mm/dd/yyyy in
        // en), built from the pattern so that the order and the separators are the locale's (design §13.1, PR #1003's question 13).
        private static string Hint(DateFormatter format, PrimitiveStrings strings)
        {
            var text = new StringBuilder();
            foreach (DatePatternItem item in format.Items)
            {
                _ = item.Symbol switch
                {
                    '\0' => text.Append(item.Literal),
                    'y' => text.Append(strings.DateFieldYearHint),
                    'M' or 'L' => text.Append(strings.DateFieldMonthHint),
                    'd' => text.Append(strings.DateFieldDayHint),
                    _ => text,
                };
            }

            return text.ToString();
        }

        // The popup: the calendar of the picker's mode in the app's panel, a dialog named by the picker (design §13.1, PR #1003's
        // question 26). It is not modal: the window behind it can still be used.
        private Element Popup()
        {
            CalendarState state = new(_single is not null ? CalendarMode.Single : CalendarMode.Range, _options.Calendar) { OnChosen = Chosen };
            Element calendar = _single is not null ? state.Build(single: _single) : state.Build(range: _range);
            _calendar = state;

            // A box of the picker's own holds the panel, so that the dialog's context and information do not take the calendar's.
            Element panel = Box(_options.Panel?.Invoke(calendar) ?? calendar);
            _popupRoot = panel.Node;
            _tree.SetPartAccessibility(
                _popupRoot,
                new AccessibilityInfo { Role = SemanticsRole.Dialog, Name = Untracked(_strings).DatePickerHelpText }
            );
            return panel
                .PartKeyContext(PrimitiveKeyBindings.DatePickerPopupContext)
                .OnActionsOf<SelectAction>(PopupAction)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, PopupFocusOut);
        }

        // Writes the value to the fields in the short form, and forgets what the last reading found wrong.
        private void ShowValue()
        {
            DateFormatter format = FormatOf(_locale.Get());
            if (_single is not null)
            {
                DateOnly? day = _single.Get();
                _startText.Set(day is { } d ? format.Of(d).ToString() : string.Empty);
            }
            else
            {
                DateRange? range = _range!.Get();
                if (TwoFields)
                {
                    _startText.Set(range is { } r ? format.Of(r.Start).ToString() : string.Empty);
                    _endText.Set(range is { } e ? format.Of(e.End).ToString() : string.Empty);
                }
                else
                {
                    _startText.Set(range is { } r ? format.OfRange(r.Start, r.End).ToString() : string.Empty);
                }
            }

            if (_keepReport)
            {
                _keepReport = false;
                return;
            }

            Report(null, false, false);
        }

        // Writes a value read from the fields, so that showing it keeps what the reading reports.
        private void Write<T>(Signal<T> signal, T read)
        {
            if (!EqualityComparer<T>.Default.Equals(signal.Peek(), read))
            {
                _keepReport = true;
                signal.Set(read);
            }
        }

        // Reads the fields (design §13.1, "欄"): on Enter, when the focus leaves them, and before the calendar opens, as Avalonia's
        // TogglePopUp reads its text first (CalendarDatePicker.cs lines 685 to 698).
        private void Read()
        {
            DateFormatter format = FormatOf(Untracked(_locale));
            if (!_options.AllowTextInput)
            {
                bool none = _single is not null ? _single.Peek() is null : _range!.Peek() is null;
                Report(none && _options.Required ? new DateInputProblem(DateInputError.Empty) : null, none && _options.Required, false);
                return;
            }

            if (_single is not null)
            {
                ReadOne(format, _single);
            }
            else
            {
                ReadRange(format, _range!);
            }
        }

        private void ReadOne(DateFormatter format, Signal<DateOnly?> value)
        {
            string text = _startText.Peek();
            if (string.IsNullOrWhiteSpace(text))
            {
                Write(value, null);
                _startText.Set(string.Empty);
                Report(_options.Required ? new DateInputProblem(DateInputError.Empty) : null, _options.Required, false);
                return;
            }

            DateInputProblem? problem = Check(format, text, out DateOnly day);
            if (problem is not null)
            {
                Report(problem, true, false);
                return;
            }

            Write(value, day);
            _startText.Set(format.Of(day).ToString());
            Report(null, false, false);
        }

        // Reads the two fields of a range: an empty side is unreadable, as Flutter's _validateDate takes a null date
        // (date_picker.dart lines 3392 to 3399), unless both are empty, which clears the value.
        private void ReadRange(DateFormatter format, Signal<DateRange?> value)
        {
            string startText = _startText.Peek();
            string endText = _endText.Peek();
            if (string.IsNullOrWhiteSpace(startText) && string.IsNullOrWhiteSpace(endText))
            {
                Write(value, null);
                _startText.Set(string.Empty);
                _endText.Set(string.Empty);
                Report(_options.Required ? new DateInputProblem(DateInputError.Empty) : null, _options.Required, false);
                return;
            }

            DateInputProblem? startProblem = Check(format, startText, out DateOnly start);
            DateInputProblem? endProblem = Check(format, endText, out DateOnly end);
            if (startProblem is null && endProblem is null)
            {
                if (end < start)
                {
                    endProblem = new DateInputProblem(DateInputError.EndBeforeStart);
                }
                else if (FirstDisabled(start, end) is { } disabled)
                {
                    // A range over a disabled day is refused, as the calendar refuses it (design §13.1, "範囲の作り方").
                    Report(new DateInputProblem(DateInputError.DisabledDay, disabled), true, true);
                    return;
                }
            }

            if (startProblem is not null || endProblem is not null)
            {
                Report(startProblem ?? endProblem, startProblem is not null, endProblem is not null);
                return;
            }

            Write(value, new DateRange(start, end));
            _startText.Set(format.Of(start).ToString());
            _endText.Set(format.Of(end).ToString());
            Report(null, false, false);
        }

        // What is wrong with a typed date, or null: unreadable, out of the range (not moved into it), or disabled (design §13.1,
        // "欄"; Flutter's InputDatePickerFormField checks the same, input_date_picker_form_field.dart lines 226 to 237).
        private DateInputProblem? Check(DateFormatter format, string text, out DateOnly day)
        {
            if (string.IsNullOrWhiteSpace(text) || !format.TryParse(text, out day))
            {
                day = default;
                return new DateInputProblem(DateInputError.Unreadable);
            }

            DateOnly today = DateOnly.FromDateTime(_tree.Time.GetLocalNow().DateTime);
            CalendarOptions? calendar = _options.Calendar;
            if (day < (calendar?.Min ?? YearsAway(today, -100)) || day > (calendar?.Max ?? YearsAway(today, 100)))
            {
                return new DateInputProblem(DateInputError.OutOfRange, day);
            }

            return calendar?.DayDisabled?.Invoke(day) == true ? new DateInputProblem(DateInputError.DisabledDay, day) : null;
        }

        // The first disabled day of a range, calling the predicate for each day of it (design §13.1, "使える日の範囲と使えない日").
        private DateOnly? FirstDisabled(DateOnly start, DateOnly end)
        {
            if (_options.Calendar?.DayDisabled is not { } disabled)
            {
                return null;
            }

            for (DateOnly day = start; day <= end; day = day.AddDays(1))
            {
                if (disabled(day))
                {
                    return day;
                }

                if (day == DateOnly.MaxValue)
                {
                    break;
                }
            }

            return null;
        }

        // Writes what was found wrong and marks the fields it was found in invalid to assistive technology.
        private void Report(DateInputProblem? problem, bool start, bool end)
        {
            _problem.Set(problem);
            if (_startInvalid == start && _endInvalid == end)
            {
                return;
            }

            (_startInvalid, _endInvalid) = (start, end);
            PrimitiveStrings strings = Untracked(_strings);
            MarkField(_start, TwoFields ? strings.DateRangeStartLabel : null, start);
            if (!_end.IsNone)
            {
                MarkField(_end, strings.DateRangeEndLabel, end);
            }
        }

        // A field's information: the edit the text field gives it, with its name, required, and invalid.
        private void MarkField(NodeHandle field, string? name, bool invalid)
        {
            if (field.IsNone || !_tree.Nodes.IsAlive(field))
            {
                return;
            }

            AccessibilityInfo edit = _tree.PartAccessibilityOf(field) ?? Roles.Edit;
            SemanticsStates states =
                (edit.States & ~(SemanticsStates.Invalid | SemanticsStates.Required))
                | (_options.Required ? SemanticsStates.Required : 0)
                | (invalid ? SemanticsStates.Invalid : 0);
            _tree.SetPartAccessibility(field, edit with { Name = name ?? edit.Name, States = states });
        }

        private void Toggle()
        {
            if (IsOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        // Opens the calendar from the field: the field takes the focus first, so that the popup gives it back to the field when it
        // closes (design §13.1, "開閉"), and its text is read.
        private void Open()
        {
            if (IsOpen)
            {
                return;
            }

            if (!InFields(_tree.Focus.Focused) && _tree.Focus.CanFocus(_start))
            {
                _ = _tree.Focus.Focus(_start);
            }

            Read();
            _open.Set(true);
        }

        private void Close() => _block.Dismiss();

        // A day chosen, or a range's end: the popup closes and gives the focus back to the field.
        private void Chosen() => _block.Dismiss();

        // The keys of the field: Alt+Down, Alt+Up, and F4 open and close the calendar (design §13.1, "開閉", as Select's).
        private void FieldAction(in ActionEvent<SelectAction> e)
        {
            if (e.Action.Step != SelectStep.Toggle || !InFields(e.TargetNode))
            {
                e.Propagate();
                return;
            }

            Toggle();
        }

        // The keys of the popup: Alt+Up and F4 close it; Tab moves through it, and past its last stop (the grid) or before its first
        // it closes, and the focus goes on from the field (design §13.1, PR #1003's question 25; APG's dialog keeps Tab in, but the
        // popup is not modal).
        private void PopupAction(in ActionEvent<SelectAction> e)
        {
            switch (e.Action.Step)
            {
                case SelectStep.Toggle:
                    Close();
                    break;
                case SelectStep.CloseAndFocusNext:
                    if (_calendar?.InGrid(_tree.Focus.Focused) == true)
                    {
                        Close();
                        if (!_end.IsNone && _tree.Focus.CanFocus(_end))
                        {
                            _ = _tree.Focus.Focus(_end);
                        }

                        _ = _tree.Actions.Dispatch(_tree.Focus.KeyTarget, new FocusActions.Next());
                    }
                    else
                    {
                        _ = _tree.Focus.MoveInTabOrder(backward: false);
                    }

                    break;
                case SelectStep.CloseAndFocusPrevious:
                    if (_calendar?.IsFirstStop(_tree.Focus.Focused) == true)
                    {
                        Close();
                    }
                    else
                    {
                        _ = _tree.Focus.MoveInTabOrder(backward: true);
                    }

                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // The focus leaving the fields for a node outside them reads them (design §13.1, "欄").
        private void FocusOut(in FocusEvent e)
        {
            if (InFields(e.TargetNode) && !InFields(_tree.Focus.Focused))
            {
                Read();
            }
        }

        // The focus moved out of the popup and the fields closes the popup (design §13.1, PR #1003's question 25).
        private void PopupFocusOut(in FocusEvent e)
        {
            NodeHandle focused = _tree.Focus.Focused;
            if (IsOpen && !focused.IsNone && !Within(focused, _popupRoot) && !InFields(focused))
            {
                _block.Dismiss();
            }
        }

        // Reads a signal without making the running computation depend on it.
        private static T Untracked<T>(IReadOnlySignal<T> signal)
        {
            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                return signal.Get();
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        private bool InFields(NodeHandle node) => !node.IsNone && (node == _start || node == _end);

        private bool Within(NodeHandle node, NodeHandle ancestor)
        {
            for (NodeHandle at = node; !at.IsNone && _tree.Nodes.IsAlive(at); at = _tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
