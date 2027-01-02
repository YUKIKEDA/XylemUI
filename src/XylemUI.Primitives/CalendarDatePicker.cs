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

        // The first day of the range while the popup is open and waits for its end, read alone from the start field before it
        // opened or pressed in the calendar: the end field stays empty over the range of that day alone (design §13.1, "欄"). Only
        // two fields wait: one field of a range that cannot be typed in shows the value as it is, and its close keeps no report.
        private readonly Signal<DateOnly?> _awaitFrom = Signal.Create<DateOnly?>(null);
        private readonly Signal<DateInputProblem?> _problem;
        private UiTree _tree = null!;
        private IReadOnlySignal<LocaleData> _locale = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private PopupBlock _block = null!;
        private CalendarState? _calendar;
        private NodeHandle _popupRoot;
        private NodeHandle _start;
        private NodeHandle _end;

        // The format of the short date the fields write and read, and the locale it was made for.
        private DateFormatter? _format;
        private LocaleData? _formatLocale;

        // The form field around the picker, or none, and the short date with a year of four digits its messages write.
        private FieldContext? _field;
        private DateFormatter? _fourDigits;
        private LocaleData? _fourDigitsLocale;

        // Which fields the last reading found wrong.
        private bool _startInvalid;
        private bool _endInvalid;

        // The first day the length of the range counts from, where the end moves along (CalendarDatePickerOptions.MovesEnd).
        private DateOnly? _movedFrom;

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

        // Whether an empty value is a problem: the picker's option or the form field's (design §13.1, "必須").
        private bool Required => _options.Required || _field?.Required == true;

        public Element Build()
        {
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();
            _field = FieldContext.Current.Use();

            // The text fields are made outside the form field: the picker reads their text before the form field's validation runs
            // on Enter (Submit), and relates the form field to its own node (design §13.1, "行 B9 の `Field` との結び方").
            Element fields = FieldContext.Current.Provide(null, Fields);

            // The read is on the node the form field relates to, added before the form field's own handler of the focus leaving: it
            // reads the text first, so that a validation that runs when the focus leaves runs once, on the value read (design §13.1,
            // "フォーカスが離れた時と Enter の順").
            _ = fields.On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut).OnAction<EditorActions.ReadInput>(ReadNow);
            _ = Effect.Create(() => MarkFields(_strings.Get()));
            if (_field is { } field)
            {
                // One field relates the form field to its text field, not to the frame a theme puts around it, which has no role
                // (question 4 of the hookup); two relate it to the row of both.
                field.Attach(TwoFields ? fields : new Element(_tree, _start));
                field.ReportProblem(Computed.Create(ProblemText));
            }

            // A theme's button sits in the last field's box (Fields); the primitive's own sits beside the fields.
            Element row = _options.ButtonContent is null ? Row(fields, OpenButton(Elements.Text("▾"))) : fields;
            Element anchor = _options.Field?.Invoke(row) ?? row;

            // The app holds the anchor: its Focus() gives the start field the focus (design §7.1, "`Element.Focus()` と `IsFocused()`").
            if (anchor.Node != _start)
            {
                _tree.SetFocusTarget(anchor.Node, _start);
            }

            // The information the app gives the anchor of a range goes to the row of the two fields, a group then, as a form field's
            // label names it, not to the start field (design §4.4.1, "枠に付けた情報"). The anchor may be the row itself.
            // The owner's decision: https://github.com/YUKIKEDA/XylemUI/pull/2045#issuecomment-8089630269
            if (TwoFields)
            {
                _tree.SetAccessibleTarget(anchor.Node, fields.Node);
            }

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

            // The popup closing ends the wait for the end: the end field then writes the end of the range of the start alone, kept
            // by Esc (design §13.1, "欄", PR #1003's question 6), so that the fields and the value agree; what the last reading
            // reported stays.
            _ = Effect.Create(() =>
            {
                if (!_open.Get() && _awaitFrom.Peek() is not null)
                {
                    _keepReport = true;
                    _awaitFrom.Set(null);
                }
            });
            return anchor.PartKeyContext(PrimitiveKeyBindings.DatePickerContext).OnActionsOf<SelectAction>(FieldAction);
        }

        // The button that opens the calendar. It takes no focus, as Avalonia's (CalendarDatePicker.xaml line 126 at 12.1.4): the keys
        // open the calendar from the field. Assistive technology's Expand and Collapse open and close it.
        private Element OpenButton(Element content) => FieldButton(content, Toggle, ButtonAccessibility).OnExpand(Open).OnCollapse(Close);

        // The button to assistive technology: a button named by the strings that expands, expanded while the popup is open.
        private AccessibilityInfo ButtonAccessibility() =>
            new()
            {
                Role = SemanticsRole.Button,
                Name = _strings.Get().OpenCalendarLabel,
                States = SemanticsStates.Expandable | (_open.Get() ? SemanticsStates.Expanded : 0),
            };

        // The text fields: one, or the start and the end of a range that is typed, in a group that a form field relates to. They are
        // made once, so that a form field keeps the node it relates to; their hint and their names follow the locale.
        private Element Fields()
        {
            var settings = new TextFieldOptions
            {
                PlaceholderSource = _options.AllowTextInput ? () => Hint(FormatOf(_locale.Get()), _strings.Get()) : null,
                ReadOnly = !_options.AllowTextInput,
                OnSubmit = _ => Submit(),
            };

            // A theme's text field puts itself in its box, whose node is not the focusable field's: the field is taken when it is made.
            Element start = TextField(
                _startText,
                settings with
                {
                    FieldMade = field => (_tree, _start) = (field.Tree!, field.Node),
                    Dress = _options.FieldDress?.Invoke(0),
                    Trailing = TwoFields ? null : ThemeButton(),
                }
            );
            if (!_options.AllowTextInput)
            {
                // A field that cannot be typed in opens the calendar on a press (design §13.1, PR #1003's question 26).
                _ = start.OnClick(Open);
            }

            if (!TwoFields)
            {
                return start;
            }

            Element end = TextField(
                _endText,
                settings with
                {
                    FieldMade = field => _end = field.Node,
                    Dress = _options.FieldDress?.Invoke(1),
                    Trailing = ThemeButton(),
                }
            );
            if (_options.SideDress is { } side)
            {
                (start, end) = (side(0, start), side(1, end));
            }

            Element fields = Row(start, end);
            if (_field is not null)
            {
                // The form field's label names the two fields together (question 4 of the hookup to row B9).
                _tree.SetPartAccessibility(fields.Node, new AccessibilityInfo { Role = SemanticsRole.Group });
            }

            return fields;
        }

        // The theme's button in the last field's box, after its text; none for the primitive's own.
        private Func<Element>? ThemeButton() => _options.ButtonContent is { } content ? () => OpenButton(content()) : null;

        // Enter reads the fields, then runs the form field's validation, which then sees the value read (question 5 of the hookup).
        private void Submit()
        {
            Read();
            _field?.Submitted();
            _options.Submitted?.Invoke();
        }

        // The first and the last day the picker takes: the calendar's, or 100 years around today.
        private (DateOnly Min, DateOnly Max) Range()
        {
            DateOnly today = DateOnly.FromDateTime(_tree.WindowOfPart(_start).Time.GetLocalNow().DateTime);
            CalendarOptions? calendar = _options.Calendar;
            return (calendar?.Min ?? YearsAway(today, -100), calendar?.Max ?? YearsAway(today, 100));
        }

        // The text of the problem found, which the form field shows: the app's, or the strings of the window's locale with the dates
        // in a year of four digits (design §13.1, "誤り"). It is written when the problem or the locale changes, not in a frame.
        // A data grid reads the fields before it commits its editing, as the focus leaving would (design §13.1, "確定の前に読む").
        private void ReadNow(in ActionEvent<EditorActions.ReadInput> e)
        {
            Read();
            e.Propagate();
        }

        private string? ProblemText()
        {
            if (_problem.Get() is not { } problem)
            {
                return null;
            }

            if (_options.Message is { } message)
            {
                return message(problem);
            }

            LocaleData locale = _locale.Get();
            if (_fourDigits is null || _fourDigitsLocale != locale)
            {
                (_fourDigits, _fourDigitsLocale) = (FormatOf(locale).WithMinimumYearDigits(4), locale);
            }

            (DateOnly min, DateOnly max) = Range();
            return DateInputText.Of(problem, _strings.Get(), _fourDigits, min, max);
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

        // The popup: the calendar of the picker's mode in the app's panel, a group named by the picker (design §13.1, PR #1003's
        // question 26). It is not modal: the window behind it can still be used.
        private Element Popup()
        {
            (CalendarOptions? options, Action<Element, CalendarPart>? part) = (_options.Calendar, null);
            if (_options.CalendarLook is { } look)
            {
                (options, part) = look(_options.Calendar);
            }

            CalendarState state = new(_single is not null ? CalendarMode.Single : CalendarMode.Range, options, part)
            {
                OnChosen = Chosen,
                AwaitingEndFrom = _awaitFrom.Peek(),
                OnAwaitingEnd = TwoFields ? from => _awaitFrom.Set(from) : null,
            };
            Element calendar = _single is not null ? state.Build(single: _single) : state.Build(range: _range);
            _calendar = state;

            // A box of the picker's own holds the panel, so that the popup's context and information do not take the calendar's.
            Element panel = Box(_options.Panel?.Invoke(calendar) ?? calendar);
            _popupRoot = panel.Node;
            // A group, not a dialog: in a dialog Narrator goes on from the chosen day and reads the buttons and the other days
            // (Issue #2408).
            _tree.SetPartAccessibility(
                _popupRoot,
                new AccessibilityInfo { Role = SemanticsRole.Group, Name = Untracked(_strings).DatePickerHelpText }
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
                    _movedFrom = range?.Start;
                    _startText.Set(range is { } r ? format.Of(r.Start).ToString() : string.Empty);
                    bool waiting = _awaitFrom.Get() is { } from && range == new DateRange(from, from);
                    _endText.Set(range is { } e && !waiting ? format.Of(e.End).ToString() : string.Empty);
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
        // TogglePopUp reads its text first (CalendarDatePicker.cs lines 685 to 698), except a range's start typed alone
        // (ReadStartAlone).
        private void Read()
        {
            DateFormatter format = FormatOf(Untracked(_locale));
            if (!_options.AllowTextInput)
            {
                bool none = _single is not null ? _single.Peek() is null : _range!.Peek() is null;
                Report(none && Required ? new DateInputProblem(DateInputError.Empty) : null, none && Required, false);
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
                Report(Required ? new DateInputProblem(DateInputError.Empty) : null, Required, false);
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

        // Moves the end by as many days as the start typed is from the one before, so that the length stays (design §13.1, "予定表",
        // "入力の画面"). A side that is no date moves nothing.
        private void MoveEnd()
        {
            DateFormatter format = FormatOf(Untracked(_locale));
            if (!_options.MovesEnd || !TwoFields || !format.TryParse(_startText.Peek(), out DateOnly start))
            {
                return;
            }

            DateOnly? from = _movedFrom;
            _movedFrom = start;
            if (from is { } before && start != before && format.TryParse(_endText.Peek(), out DateOnly end))
            {
                _endText.Set(format.Of(ScheduleDate(end, start.DayNumber - before.DayNumber)).ToString());
            }
        }

        // Reads the two fields of a range: an empty side is unreadable, as Flutter's _validateDate takes a null date
        // (date_picker.dart lines 3392 to 3399), unless both are empty, which clears the value.
        private void ReadRange(DateFormatter format, Signal<DateRange?> value)
        {
            MoveEnd();
            string startText = _startText.Peek();
            string endText = _endText.Peek();
            if (string.IsNullOrWhiteSpace(startText) && string.IsNullOrWhiteSpace(endText))
            {
                Write(value, null);
                _startText.Set(string.Empty);
                _endText.Set(string.Empty);
                Report(Required ? new DateInputProblem(DateInputError.Empty) : null, Required, false);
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

            (DateOnly min, DateOnly max) = Range();
            if (day < min || day > max)
            {
                return new DateInputProblem(DateInputError.OutOfRange, day);
            }

            return _options.Calendar?.DayDisabled?.Invoke(day) == true ? new DateInputProblem(DateInputError.DisabledDay, day) : null;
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

            // A data grid's editor refuses to commit with the reason, at once, before the grid's commit that follows the read in the
            // same dispatch (design §13.1, "編集の公開の形").
            _options.InputError?.Set(problem is null ? null : ProblemText());
            if (_startInvalid == start && _endInvalid == end)
            {
                return;
            }

            (_startInvalid, _endInvalid) = (start, end);
            MarkFields(Untracked(_strings));
            if (_options.Invalid is { } invalid)
            {
                invalid.Start.Set(start);
                invalid.End.Set(end);
            }
        }

        // The fields' names, required, and invalid.
        private void MarkFields(PrimitiveStrings strings)
        {
            MarkField(_start, TwoFields ? strings.DateRangeStartLabel : null, _startInvalid);
            if (!_end.IsNone)
            {
                MarkField(_end, strings.DateRangeEndLabel, _endInvalid);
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
                | (Required ? SemanticsStates.Required : 0)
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

            if (!InFields(_tree.WindowOfPart(_start).Focus.Focused) && _tree.WindowOfPart(_start).Focus.CanFocus(_start))
            {
                _ = _tree.WindowOfPart(_start).Focus.Focus(_start);
            }

            if (!ReadStartAlone())
            {
                Read();
            }

            _open.Set(true);
        }

        // Before the calendar of a range opens, an empty end field with a start typed reads the start alone: the range of that day
        // is written and the calendar waits for the end, with the end field empty and not invalid (design §13.1, "欄"; the owner's
        // decision, Issue #1002's comment 7667212471). Flutter's range picker shows the calendar from a typed start the same way, with
        // no check (date_picker.dart lines 1558 to 1582 at 3.47.8). False when the fields are read as a whole.
        private bool ReadStartAlone()
        {
            string startText = _startText.Peek();
            if (!TwoFields || string.IsNullOrWhiteSpace(startText) || !string.IsNullOrWhiteSpace(_endText.Peek()))
            {
                return false;
            }

            DateFormatter format = FormatOf(Untracked(_locale));
            if (Check(format, startText, out DateOnly start) is { } problem)
            {
                Report(problem, true, false);
                return true;
            }

            _awaitFrom.Set(start);
            Write(_range!, new DateRange(start, start));
            _startText.Set(format.Of(start).ToString());
            Report(null, false, false);
            return true;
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
                    if (_calendar?.InGrid(_tree.WindowOfPart(_start).Focus.Focused) == true)
                    {
                        Close();
                        if (!_end.IsNone && _tree.WindowOfPart(_start).Focus.CanFocus(_end))
                        {
                            _ = _tree.WindowOfPart(_start).Focus.Focus(_end);
                        }

                        _ = _tree.WindowOfPart(_start).Actions.Dispatch(_tree.WindowOfPart(_start).Focus.KeyTarget, new FocusActions.Next());
                    }
                    else
                    {
                        _ = _tree.WindowOfPart(_start).Focus.MoveInTabOrder(backward: false);
                    }

                    break;
                case SelectStep.CloseAndFocusPrevious:
                    if (_calendar?.IsFirstStop(_tree.WindowOfPart(_start).Focus.Focused) == true)
                    {
                        Close();
                    }
                    else
                    {
                        _ = _tree.WindowOfPart(_start).Focus.MoveInTabOrder(backward: true);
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
            // The focus going into the open popup reads nothing: the fields were read when it opened (Open). This is the author's
            // choice in PR #1359, not the owner's: reading again would mark the empty end field of a start read alone (ReadStartAlone).
            NodeHandle focused = _tree.WindowOfPart(_start).Focus.Focused;
            if (e.TargetNode == _start && focused == _end)
            {
                MoveEnd();
            }

            if (InFields(e.TargetNode) && !InFields(focused) && !(IsOpen && !focused.IsNone && Within(focused, _popupRoot)))
            {
                Read();
            }
        }

        // The focus moved out of the popup and the fields closes the popup (design §13.1, PR #1003's question 25).
        private void PopupFocusOut(in FocusEvent e)
        {
            NodeHandle focused = _tree.WindowOfPart(_start).Focus.Focused;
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
