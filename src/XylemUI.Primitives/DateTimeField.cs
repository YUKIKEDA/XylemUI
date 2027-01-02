using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The segmented date and time fields (design §13.1, "The date and time group", "区切られた欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a segmented field of a date and a time (design §13.1, "The date and time group", "区切られた欄"): a segment for each field
    /// of the locale's short date joined with its time (<c>yMd</c> and <c>jm</c>, or <c>jms</c> with
    /// <see cref="DateTimeFieldOptions.ShowSeconds"/>), with the pattern's text between them. Tab stops at the field once, at its
    /// first segment, or its last when the focus comes back with Shift+Tab; the left and the right arrows move between the segments,
    /// the up and the down arrows step the segment, digits type it and move on when it is full, Backspace and Delete empty it, and
    /// a day period also takes the character that tells am from pm. Enter and the focus leaving the field read the segments: a
    /// date and time in the range and not on a disabled day becomes the value. Segments that make no value stay as they are, the
    /// value does not change, and the problem is written to <see cref="DateTimeFieldOptions.Problem"/> and marks the field invalid.
    /// Control+V reads the text of a date and a time into the segments; Control+C writes the segments' value as text. A press beside
    /// the segments gives the first one the focus. A button after the segments, and Alt+Down, Alt+Up, and F4, open a calendar of one
    /// day (<see cref="DateTimeFieldOptions.ShowCalendarButton"/>): the day chosen writes the date's segments and keeps the time's, an
    /// empty time then takes the focus, and a field whose segments are all filled is read. The field has no look of its own.
    /// </summary>
    /// <param name="value">The date and time, with the Kind Unspecified, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates it takes, the seconds and the hours, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException"><see cref="DateTimeFieldOptions.Min"/> is after
    /// <see cref="DateTimeFieldOptions.Max"/>, or <see cref="DateTimeFieldOptions.Calendar"/> gives a Min, a Max, or a DayDisabled of
    /// its own.</exception>
    public static Element DateTimeField(Signal<DateTime?> value, DateTimeFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(DateTimeField));
        return new SegmentedFieldState(SegmentedFieldMode.DateTime, options).Build(value, null, null);
    }

    /// <summary>
    /// Makes two segmented fields of a date and a time, the start and the end of a range (design §13.1, "The date and time group",
    /// "日付と時刻の範囲"). Enter in either and the focus leaving the two read both: two values in order, each as
    /// <see cref="DateTimeField"/> takes it, are written; an end before the start is <see cref="DateInputError.EndBeforeStart"/>, is
    /// not swapped, and marks the end's field invalid, and neither value is written while either field has a problem. Otherwise as
    /// <see cref="DateTimeField"/>.
    /// </summary>
    /// <param name="start">The start, with the Kind Unspecified, <see langword="null"/> for none, written both ways.</param>
    /// <param name="end">The end, with the Kind Unspecified, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates they take, the seconds and the hours, and the looks; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The two fields in a row.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="start"/> or <paramref name="end"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException"><see cref="DateTimeFieldOptions.Min"/> is after
    /// <see cref="DateTimeFieldOptions.Max"/>, or <see cref="DateTimeFieldOptions.Calendar"/> gives a Min, a Max, or a DayDisabled of
    /// its own.</exception>
    public static Element DateTimeRangeField(Signal<DateTime?> start, Signal<DateTime?> end, DateTimeFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        RequireScope(nameof(DateTimeRangeField));
        return new SegmentedFieldState(SegmentedFieldMode.Range, options).Build(start, end, null);
    }

    // What a segmented field holds.
    private enum SegmentedFieldMode : byte
    {
        DateTime,
        Range,
        Time,
    }

    // One segmented field, or the two of a range: their segments, their nodes, and what they read last.
    private sealed partial class SegmentedFieldState
    {
        // The hint of an empty segment of the time (design §13.1, "区切られた欄"; Issue #1002, PR 3's question 7).
        private const string TimeHint = "--";

        private readonly SegmentedFieldMode _mode;
        private readonly DateTimeFieldOptions _options;
        private readonly Signal<DateInputProblem?> _problem;
        private UiTree _tree = null!;
        private IClipboard? _clipboard;
        private IReadOnlySignal<LocaleData> _locale = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private IReadOnlySignal<bool>? _use24;
        private Side[] _sides = [];
        private NodeHandle _root;

        // The form field around the field, or none, and the short date with a year of four digits its messages write.
        private FieldContext? _field;
        private DateFormatter? _fourDigits;
        private LocaleData? _fourDigitsLocale;

        // The start the length of the range counts from, where the end moves along (DateTimeFieldOptions.MovesEnd).
        private DateTime? _movedFrom;

        // Whether the values were written by a reading, whose report the reaction that shows them then keeps.
        private bool _keepReport;

        /// <summary>
        /// Gets or sets, for a time picker's field, whether its popup is open: the field's group is then expandable, expanded while
        /// it is open, and assistive technology's Expand and Collapse open and close it (design §13.1, "TimePicker", "a11y").
        /// </summary>
        public IReadOnlySignal<bool>? Expanded { get; set; }

        /// <summary>
        /// Gets or sets what assistive technology's Expand asks of a time picker's field.
        /// </summary>
        public Action? Expand { get; set; }

        /// <summary>
        /// Gets or sets what assistive technology's Collapse asks of a time picker's field.
        /// </summary>
        public Action? Collapse { get; set; }

        /// <summary>
        /// Gets or sets what makes a time picker's button that opens its popup, after the segments: at the end of a theme's box
        /// (<see cref="DateTimeFieldOptions.SideDress"/>), or beside the segments with none. It is made again with the segments.
        /// </summary>
        public Func<Element>? Button { get; set; }

        public SegmentedFieldState(SegmentedFieldMode mode, DateTimeFieldOptions? options)
        {
            _mode = mode;
            _options = options ?? new DateTimeFieldOptions();
            if (_options is { Min: { } min, Max: { } max } && min > max)
            {
                throw new ArgumentException("The Min of a date and time field is not after its Max.", nameof(options));
            }

            VerifyCalendar(_options);
            _problem = _options.Problem ?? Signal.Create<DateInputProblem?>(null);
        }

        public Element Build(Signal<DateTime?>? first, Signal<DateTime?>? second, Signal<TimeOnly?>? time)
        {
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();
            _field = FieldContext.Current.Use();
            if (_options.Use24HourFormat is null && Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? use24))
            {
                _use24 = use24;
            }

            _sides = second is null ? [new Side(first, time)] : [new Side(first, null) { KeepsDay = _options.KeepsStartDay }, new Side(second, null)];

            // The segments are made again when the locale or the hours change, so that they follow the new pattern.
            IReadOnlySignal<IReadOnlyList<FormatKey>> key = Computed.Create<IReadOnlyList<FormatKey>>(() =>
                [new FormatKey(_locale.Get(), _options.Use24HourFormat ?? _use24?.Get() ?? false)]
            );
            Element row = Row();
            _tree = row.Tree!;
            _ = Clipboard.Current.TryUseInside(out _clipboard);
            _root = row.Node;
            row = row.For(key, static k => k, k => Fields(k.Get()));
            if (HasCalendar)
            {
                MakeCalendar();
            }

            // A time picker's popup opens and closes from the node that holds the segments: the group that reads expanded.
            if (Expand is { } expand && Collapse is { } collapse)
            {
                row = row.OnExpand(expand).OnCollapse(collapse);
            }

            _ = Effect.Create(ShowValues);
            if (Expanded is { } expanded)
            {
                _ = Effect.Create(() =>
                {
                    _ = expanded.Get();
                    foreach (Side side in _sides)
                    {
                        if (side.Segments is not null)
                        {
                            DescribeRoot(side);
                        }
                    }
                });
            }

            // The read is on the node the form field relates to, added before the form field's own handler of the focus leaving, also
            // when the app's look wraps the row: it reads the segments first, so that a validation that runs when the focus leaves
            // runs once, on the value read (design §13.1, "フォーカスが離れた時と Enter の順").
            _ = row.On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut).OnAction<EditorActions.ReadInput>(ReadNow);

            // A form field relates to the node that holds the segments, which stays when they are made again (design §13.1, "行 B9 の
            // `Field` との結び方"): the group of one field, or of a range's two when a form field names them (question 4 of the hookup).
            if (_field is { } wrapping)
            {
                if (_sides.Length == 2)
                {
                    _tree.SetPartAccessibility(_root, new AccessibilityInfo { Role = SemanticsRole.Group });
                }

                wrapping.TakePart(row);
                wrapping.ReportProblem(Computed.Create(ProblemText));
            }

            Element field = _options.Field?.Invoke(row) ?? row;
            if (_options.SideDress is null)
            {
                TakeBlankPresses(field);
            }

            return field
                .PartKeyContext(PrimitiveKeyBindings.DateTimeFieldContext)
                .OnActionsOf<TextAction>(TextAct)
                .OnActionsOf<SliderAction>(SliderAct)
                .OnActionsOf<SelectAction>(FieldSelectAct)
                .OnTextInput(EventPhase.Bubble, TextInput)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn);
        }

        // The fields of a locale and a form of the hours: one, or the start and the end of a range.
        private Element Fields(FormatKey key)
        {
            var fields = new Element[_sides.Length];
            for (int i = 0; i < _sides.Length; i++)
            {
                fields[i] = SideField(_sides[i], i, key);
            }

            SyncTabStops();
            KeepStart();
            return fields.Length == 1 ? fields[0] : Row(fields);
        }

        // A field's segments and the pattern's text between them.
        private Element SideField(Side side, int index, FormatKey key)
        {
            LocaleData locale = key.Locale;
            string time = _options.ShowSeconds ? "jms" : "jm";
            DateFormatter format =
                _mode == SegmentedFieldMode.Time || side.KeepsDay
                    ? DateFormatter.FromSkeleton(locale, time, key.Use24HourFormat)
                    : DateFormatter.FromSkeletons(locale, "yMd", time, key.Use24HourFormat);
            var segments = new DateTimeSegments(format, locale.Names);
            segments.Load(side.Peek());
            side.Edited = false;
            side.Format = format;
            side.Segments = segments;
            side.Nodes = new NodeHandle[segments.Count];
            side.Texts = new NodeHandle[segments.Count];
            side.Empty = _options.SegmentDress is null ? [] : new Signal<bool>[segments.Count];
            ReadOnlySpan<DatePatternItem> items = segments.Items;
            var pieces = new Element[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                int segment = segments.SegmentOfItem(i);
                if (segment < 0)
                {
                    // Not read, as React Aria's literal segments (useDateSegment.ts): NVDA reads the texts of a dialog as it opens,
                    // where each would be a "/" or a ":" alone.
                    Element literal = Elements.Text(Unbroken(items[i].Literal));
                    _tree.SetPartAccessibility(literal.Node, Roles.Excluded);
                    pieces[i] = literal;
                    continue;
                }

                Element text = Elements.Text(string.Empty);
                Element made = _options.Segment?.Invoke(PublicKind(segments.KindOf(segment)), text) ?? Box(text);
                int at = segment;
                made = made.Focusable()
                    .TabStop(false)
                    .OnIncrement(() => StepSegment(side, at, up: true))
                    .OnDecrement(() => StepSegment(side, at, up: false));

                made = made.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => Activate(side, segment));
                if (_options.SegmentDress is { } dress)
                {
                    Signal<bool> empty = Signal.Create(true);
                    side.Empty[segment] = empty;
                    dress(made, empty);
                }

                _tree.SetPartAccessibility(
                    made.Node,
                    new AccessibilityInfo { Role = SemanticsRole.SpinButton, Name = SegmentName(segments.KindOf(segment), Untracked(_strings)) }
                );
                _tree.SetAccessibilityRange(made.Node, new SegmentRange(this, segments, segment));
                side.Nodes[segment] = made.Node;
                side.Texts[segment] = text.Node;
                pieces[i] = made;
            }

            Element field = Row(pieces);
            side.Root = field.Node;

            // A side that keeps its day shows the time alone, so it has no calendar to open (Issue #2289, with #2300's editor).
            Element? button = HasCalendar ? (side.KeepsDay ? null : CalendarButton(side)) : Button?.Invoke();
            side.Button = button?.Node ?? default;
            Element boxed =
                _options.SideDress is { } box ? box(index, field, button)
                : button is { } beside ? Row(field, beside)
                : field;
            if (_options.SideDress is not null)
            {
                TakeBlankPresses(boxed);
            }

            side.Box = boxed.Node;
            side.Active = 0;

            side.Index = index;
            Render(side);
            DescribeRoot(side);
            return boxed;
        }

        // A literal of the pattern with each space (U+0020) as a no-break space (U+00A0). Each literal is a leaf of its own, so a
        // space at its end would be the end of a line, which hangs past it and takes no width (design §4.1, "折り返し"): en's ", "
        // between the date and the time would show as "," and fr's " " as nothing (Issue #1538). A no-break space is no break
        // opportunity (UAX #14's GL), so it keeps its width, and it draws as the same space.
        private static string Unbroken(string literal) => literal.Replace(' ', '\u00A0');

        private static DateTimeSegment PublicKind(SegmentKind kind) =>
            kind switch
            {
                SegmentKind.Year => DateTimeSegment.Year,
                SegmentKind.Month => DateTimeSegment.Month,
                SegmentKind.Day => DateTimeSegment.Day,
                SegmentKind.DayPeriod => DateTimeSegment.DayPeriod,
                SegmentKind.Hour12 or SegmentKind.Hour24 => DateTimeSegment.Hour,
                SegmentKind.Minute => DateTimeSegment.Minute,
                _ => DateTimeSegment.Second,
            };

        // Writes the values to the segments, and forgets what the last reading found wrong.
        private void ShowValues()
        {
            foreach (Side side in _sides)
            {
                DateTime? value = side.Get();
                if (side.Segments is { } segments)
                {
                    segments.Load(value);
                    side.Edited = false;
                    Render(side);
                }
            }

            KeepStart();
            if (_keepReport)
            {
                _keepReport = false;
                return;
            }

            Report(null, false, false);
        }

        // Takes the start shown as the one the length counts from.
        private void KeepStart() =>
            _movedFrom =
                _options.MovesEnd && _sides[0] is { Segments: not null } side && side.Read(out DateTime start) == SegmentsRead.Value ? start : null;

        // Moves the end by as much as the start was changed since the last time, so that the length stays (design §13.1, "予定表",
        // "入力の画面"). A side that is empty or incomplete moves nothing; the next start that is a time counts from the same one.
        private void MoveEnd()
        {
            if (!_options.MovesEnd || !_sides[0].Edited || _sides[0].Read(out DateTime start) != SegmentsRead.Value)
            {
                return;
            }

            DateTime? from = _movedFrom;
            _movedFrom = start;
            Side side = _sides[1];
            if (from is not { } before || start == before || side.Read(out DateTime end) != SegmentsRead.Value)
            {
                return;
            }

            long moved = Math.Clamp(end.Ticks + (start - before).Ticks, 0, DateTime.MaxValue.Ticks);
            side.Segments!.Load(new DateTime(moved));
            side.Edited = true;
            Render(side);
        }

        // Writes each segment's text, or its hint while empty, and marks what assistive technology reads of it. The field's own
        // information changes only with what a reading reports (Report), so a value written allocates nothing.
        private void Render(Side side)
        {
            for (int i = 0; i < side.Segments!.Count; i++)
            {
                WriteSegment(side, i);
                DescribeSegment(side, i);
            }
        }

        // Writes what changed when a key changed one segment: its text and what assistive technology reads of it, and of the day
        // when the month or the year changed, whose range follows them.
        private void Changed(Side side, int segment)
        {
            side.Edited = true;
            WriteSegment(side, segment);
            DescribeSegment(side, segment);
            DateTimeSegments segments = side.Segments!;
            if (segments.KindOf(segment) is SegmentKind.Month or SegmentKind.Year)
            {
                for (int i = 0; i < segments.Count; i++)
                {
                    if (segments.KindOf(i) == SegmentKind.Day)
                    {
                        DescribeSegment(side, i);
                    }
                }
            }
        }

        private void WriteSegment(Side side, int segment)
        {
            DateTimeSegments segments = side.Segments!;
            Span<char> buffer = stackalloc char[32];
            int length = segments.WriteText(segment, buffer);
            ReadOnlySpan<char> text = length > 0 ? buffer[..length] : HintOf(segments.KindOf(segment), Untracked(_strings));
            _tree.SetText(side.Texts[segment], text);
            if (side.Empty.Length > 0)
            {
                side.Empty[segment].Set(length == 0);
            }
        }

        private static string HintOf(SegmentKind kind, PrimitiveStrings strings) =>
            kind switch
            {
                SegmentKind.Year => strings.DateFieldYearHint,
                SegmentKind.Month => strings.DateFieldMonthHint,
                SegmentKind.Day => strings.DateFieldDayHint,
                _ => TimeHint,
            };

        // What assistive technology reads of a field (design §13.1, "区切られた欄", "a11y", chosen after spike S3): a group, named in a
        // range, required and invalid.
        // One field's group is the node that holds its segments, which stays when they are made again, so that a form field keeps it.
        private void DescribeRoot(Side side)
        {
            SemanticsStates states = (Required ? SemanticsStates.Required : 0) | (side.Invalid ? SemanticsStates.Invalid : 0);
            if (Expanded is { } expanded)
            {
                states |= SemanticsStates.Expandable | (Untracked(expanded) ? SemanticsStates.Expanded : 0);
            }

            PrimitiveStrings strings = Untracked(_strings);
            string? name = _sides.Length == 2 ? (side.Index == 0 ? strings.DateRangeStartLabel : strings.DateRangeEndLabel) : null;
            _tree.SetPartAccessibility(
                _sides.Length == 1 ? _root : side.Root,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.Group,
                    Name = name,
                    Description =
                        side.KeepsDay && side.Peek() is { } kept
                            ? DateFormatter.FromSkeleton(Untracked(_locale), "yMd", use24HourFormat: false).Format(kept)
                            : null,
                    States = states,
                }
            );
        }

        // What assistive technology reads of a segment: a spin button named by its kind (year, month, hour...), its text the value,
        // its number in its range.
        // The value of a segment changed: its node of the accessibility tree reads it again from the segment's range (SegmentRange),
        // which allocates nothing while no assistive technology reads the window, as a slider's thumb (design §13.1, "Slider").
        private void DescribeSegment(Side side, int segment) => _tree.MarkAccessibilitySelf(side.Nodes[segment]);

        private static string SegmentName(SegmentKind kind, PrimitiveStrings strings) =>
            kind switch
            {
                SegmentKind.Year => strings.DateTimeYearLabel,
                SegmentKind.Month => strings.DateTimeMonthLabel,
                SegmentKind.Day => strings.DateTimeDayLabel,
                SegmentKind.DayPeriod => strings.DateTimeDayPeriodLabel,
                SegmentKind.Hour12 or SegmentKind.Hour24 => strings.TimePickerHourLabel,
                SegmentKind.Minute => strings.TimePickerMinuteLabel,
                _ => strings.DateTimeSecondLabel,
            };

        // Whether empty fields are a problem: the field's option or the form field's (design §13.1, "必須").
        private bool Required => _options.Required || _field?.Required == true;

        // The keys of the text that the field takes (design §13.1, "キーと文字"; Issue #1002, PR 3's question 12): the left and the
        // right arrows move between the segments, Backspace and Delete empty one, Control+V and Control+C paste and copy, and Enter
        // reads the fields.
        private void TextAct(in ActionEvent<TextAction> e)
        {
            if (!Find(e.TargetNode, out Side? side))
            {
                e.Propagate();
                return;
            }

            switch (e.Action)
            {
                case TextActions.MoveLeft:
                    Move(side, -1);
                    break;
                case TextActions.MoveRight:
                    Move(side, 1);
                    break;
                case TextActions.DeleteBackward or TextActions.DeleteForward:
                    side.Segments!.Clear(side.Active);
                    Changed(side, side.Active);
                    break;
                case TextActions.Paste:
                    Paste(side);
                    break;
                case TextActions.Copy:
                    Copy(side);
                    break;
                case TextActions.Submit:
                    // The form field's validation runs after the reading, on the value read (question 5 of the hookup).
                    Read();
                    _field?.Submitted();
                    _options.Submitted?.Invoke();
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // The up and the down arrows step the segment (design §13.1, "キーと文字").
        private void SliderAct(in ActionEvent<SliderAction> e)
        {
            if (!Find(e.TargetNode, out Side? side) || e.Action.Step is not (SliderStep.Increase or SliderStep.Decrease))
            {
                e.Propagate();
                return;
            }

            StepSegment(side, side.Active, e.Action.Step == SliderStep.Increase);
        }

        private void StepSegment(Side side, int segment, bool up)
        {
            side.Segments!.Step(segment, up, _tree.WindowOfPart(_root).Time.GetLocalNow().DateTime);
            Changed(side, segment);
        }

        // Digits type the segment and move on when it is full; a day period takes the character that tells am from pm.
        private void TextInput(in TextInputEvent e)
        {
            if (!Find(e.TargetNode, out Side? side))
            {
                return;
            }

            DateTimeSegments segments = side.Segments!;
            foreach (char character in e.Text)
            {
                int segment = side.Active;
                if (segments.KindOf(segment) == SegmentKind.DayPeriod)
                {
                    if (segments.TypeDayPeriod(character))
                    {
                        Changed(side, segment);
                    }

                    continue;
                }

                int digit = ParseText.DigitValue(character, side.Format!.Zero);
                if (digit < 0)
                {
                    continue;
                }

                bool full = segments.TypeDigit(segment, digit);
                Changed(side, segment);
                if (full)
                {
                    Move(side, 1);
                }
            }

            e.StopPropagation();
        }

        // Moves to the segment before or after the active one; the ends stay.
        private void Move(Side side, int by)
        {
            int to = side.Active + by;
            if (to < 0 || to >= side.Segments!.Count)
            {
                return;
            }

            Activate(side, to);
            _ = _tree.WindowOfPart(_root).Focus.Focus(side.Nodes[to]);
        }

        private static void Activate(Side side, int segment)
        {
            side.Active = segment;
            side.Segments!.ResetTyping();
        }

        // Reads the text of a date and a time (or of a time) on the clipboard into the segments; text that is not one leaves them and
        // is Unreadable (design §13.1, "文字の解析の使い所").
        private void Paste(Side side)
        {
            if (_clipboard?.GetText() is not { Length: > 0 } text)
            {
                return;
            }

            DateTime? read = null;
            if (_mode == SegmentedFieldMode.Time || side.KeepsDay)
            {
                if (side.Format!.TryParse(text, out TimeOnly time))
                {
                    read = DateTime.MinValue.Add(time.ToTimeSpan());
                }
            }
            else if (side.Format!.TryParse(text, out DateTime value))
            {
                read = value;
            }

            if (read is null)
            {
                Report(new DateInputProblem(DateInputError.Unreadable), side.Index == 0, side.Index == 1);
                return;
            }

            side.Segments!.Load(read);
            side.Edited = true;
            Render(side);
        }

        // Writes the segments' value as the field's text (Issue #1002, PR 3's question 11); segments that make no value write
        // nothing.
        private void Copy(Side side)
        {
            if (side.Read(out DateTime value) != SegmentsRead.Value)
            {
                return;
            }

            string text =
                _mode == SegmentedFieldMode.Time || side.KeepsDay
                    ? side.Format!.Of(TimeOnly.FromDateTime(value)).ToString()
                    : side.Format!.Format(value);
            _ = _clipboard?.SetText(text);
        }

        /// <summary>
        /// Reads the fields (design §13.1, "キーと文字"): on Enter, when the focus leaves them, and before a time picker opens its
        /// popup. A range reads both and writes them only when neither has a problem (Issue #1002, PR 3's question 6); a field none
        /// of whose segments was edited keeps its value.
        /// </summary>
        internal void Read()
        {
            MoveEnd();
            bool range = _sides.Length == 2;
            DateInputProblem? first = Check(_sides[0], out DateTime? start, out bool startEmpty);
            bool startWrong = first is not null;
            DateTime? end = null;
            bool endEmpty = true;
            bool endWrong = false;
            if (range)
            {
                DateInputProblem? second = Check(_sides[1], out end, out endEmpty);
                endWrong = second is not null;
                first ??= second;
            }

            bool allEmpty = startEmpty && endEmpty;
            if (range && first is null && !allEmpty)
            {
                if (start is null || end is null)
                {
                    // One side of a range alone is unreadable, as a calendar date picker's range (PR #1216's question 4).
                    first = new DateInputProblem(DateInputError.Unreadable);
                    (startWrong, endWrong) = (start is null, end is null);
                }
                else if (end < start)
                {
                    first = new DateInputProblem(DateInputError.EndBeforeStart);
                    endWrong = true;
                }
            }

            if (allEmpty && Required)
            {
                first = new DateInputProblem(DateInputError.Empty);
                (startWrong, endWrong) = (true, range);
            }

            if (first is not null)
            {
                Report(first, startWrong, endWrong);
                return;
            }

            Write(_sides[0], start);
            if (range)
            {
                Write(_sides[1], end);
            }

            Report(null, false, false);
        }

        // What is wrong with a field's segments, or null; the value read, null when its segments are all empty.
        private DateInputProblem? Check(Side side, out DateTime? value, out bool empty)
        {
            value = null;
            empty = false;
            switch (side.Read(out DateTime read))
            {
                case SegmentsRead.Empty:
                    empty = true;
                    return null;
                case SegmentsRead.Unreadable:
                    return new DateInputProblem(DateInputError.Unreadable);
            }

            value = read;
            if (_mode == SegmentedFieldMode.Time)
            {
                return null;
            }

            var day = DateOnly.FromDateTime(read);
            (DateOnly min, DateOnly max) = Range();
            if (day < min || day > max)
            {
                return new DateInputProblem(DateInputError.OutOfRange, day);
            }

            return _options.DayDisabled?.Invoke(day) == true ? new DateInputProblem(DateInputError.DisabledDay, day) : null;
        }

        // The first and the last date the field takes: the options', or 100 years around today.
        private (DateOnly Min, DateOnly Max) Range()
        {
            DateOnly today = DateOnly.FromDateTime(_tree.WindowOfPart(_root).Time.GetLocalNow().DateTime);
            return (_options.Min ?? YearsAway(today, -100), _options.Max ?? YearsAway(today, 100));
        }

        // The text of the problem found, which the form field shows: the app's, or the strings of the window's locale with the dates
        // in the locale's short date with a year of four digits (design §13.1, "誤り"). It is written when the problem or the locale
        // changes, not in a frame.
        // A data grid reads the segments before it commits its editing, as the focus leaving would (design §13.1, "確定の前に読む").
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
                DateFormatter date = DateFormatter.FromSkeleton(locale, "yMd", use24HourFormat: false);
                (_fourDigits, _fourDigitsLocale) = (date.WithMinimumYearDigits(4), locale);
            }

            (DateOnly min, DateOnly max) = Range();
            return DateInputText.Of(problem, _strings.Get(), _fourDigits, min, max);
        }

        // Writes a value read from an edited field, so that showing it keeps what the reading reports.
        private void Write(Side side, DateTime? value)
        {
            bool edited = side.Edited;
            side.Edited = false;
            if (edited && side.Peek() != value)
            {
                _keepReport = true;
                side.Set(value);
            }
        }

        // Writes what was found wrong and marks the fields it was found in invalid to assistive technology.
        private void Report(DateInputProblem? problem, bool start, bool end)
        {
            _problem.Set(problem);

            // A data grid's editor refuses to commit with the reason, at once, before the grid's commit that follows the read in the
            // same dispatch (design §13.1, "編集の公開の形").
            _options.InputError?.Set(problem is null ? null : ProblemText());
            for (int i = 0; i < _sides.Length; i++)
            {
                bool invalid = i == 0 ? start : end;
                if (_sides[i].Invalid != invalid)
                {
                    _sides[i].Invalid = invalid;
                    if (_options.Invalid is { } marks)
                    {
                        (i == 0 ? marks.Start : marks.End).Set(invalid);
                    }

                    if (_sides[i].Segments is not null)
                    {
                        DescribeRoot(_sides[i]);
                    }
                }
            }
        }

        // The focus coming to a segment makes it the active one and the one stop of Tab in its field.
        private void FocusIn(in FocusEvent e)
        {
            if (Find(e.TargetNode, out Side? side))
            {
                int segment = Array.IndexOf(side.Nodes, e.TargetNode);
                if (segment >= 0)
                {
                    Activate(side, segment);
                }
            }

            SyncTabStops();
        }

        // The presses on the blank part are a theme's box's, or the whole field's with no theme, the app's look included.
        private void TakeBlankPresses(Element box)
        {
            NodeHandle node = box.Node;
            _ = box.KeepsFocusOnPress().On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => BlankPressed(e, node));
        }

        // A left press on a field's blank part, which is its box and the pattern's text between the segments, gives its first segment
        // the focus and starts its typing again (design §13.1, "区切られた欄", "余白の押下"), as a press on a text field's box gives the
        // text the focus (TextField.cs, FramePressed). A press on a segment or another focusable node is that node's, and one on a
        // time picker's button leaves the focus where it is.
        private void BlankPressed(in PointerEvent e, NodeHandle box)
        {
            if (e.Button != PointerButton.Left)
            {
                return;
            }

            for (NodeHandle node = e.TargetNode; !node.IsNone && node != box; node = _tree.Nodes.GetRef(node).Parent)
            {
                if (IsButton(node) || _tree.WindowOfPart(_root).Focus.CanFocus(node))
                {
                    return;
                }
            }

            // The field of a range the press is in: the end's in its own box, or with no theme from where its segments start.
            Side side = _sides[0];
            if (_sides.Length == 2 && Within(_sides[1].Root, box) && (!Within(side.Root, box) || e.Position.X >= _tree.WindowBoxOf(_sides[1].Root).X))
            {
                side = _sides[1];
            }

            if (_tree.WindowOfPart(_root).Focus.Focused == side.Nodes[0])
            {
                Activate(side, 0);
                return;
            }

            _ = _tree.WindowOfPart(_root).Focus.Focus(side.Nodes[0]);
        }

        // The focus leaving the fields for a node outside them reads them.
        private void FocusOut(in FocusEvent e)
        {
            // The focus going into the open calendar reads nothing, so that an empty time is not found wrong before a day is chosen;
            // the focus leaving the calendar for a node outside the fields reads them (PopupFocusOut).
            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            if (InPopup(focused))
            {
                return;
            }

            if (_options.MovesEnd && !Within(focused, _sides[0].Root))
            {
                MoveEnd();
            }

            if (!Within(focused, _root))
            {
                Left();
            }
        }

        // The focus left the fields: they are read, and Tab comes back at their first or last segment.
        private void Left()
        {
            Read();
            foreach (Side side in _sides)
            {
                side.Active = 0;
            }

            SyncTabStops();
        }

        // The stops of Tab (Issue #1002, PR 3's question 3, as Qt's QDateTimeEdit::focusInEvent, qdatetimeedit.cpp lines 1312 to
        // 1358 at v6.10.3): while the focus is in a field, the segment that has it alone, so that Tab leaves the field; while it is
        // outside, the first and the last segment, so that Tab comes in at the first and Shift+Tab at the last.
        private void SyncTabStops()
        {
            NodeHandle focused = _tree.WindowOfPart(_root).Focus.Focused;
            foreach (Side side in _sides)
            {
                if (side.Segments is null)
                {
                    continue;
                }

                int inside = Array.IndexOf(side.Nodes, focused);
                for (int i = 0; i < side.Nodes.Length; i++)
                {
                    bool stop = inside >= 0 ? i == inside : i == 0 || i == side.Nodes.Length - 1;
                    _tree.SetTabStop(side.Nodes[i], stop);
                }
            }
        }

        // The field a node is in.
        private bool Find(NodeHandle node, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Side? found)
        {
            foreach (Side side in _sides)
            {
                if (side.Segments is not null && Within(node, side.Root))
                {
                    found = side;
                    return true;
                }
            }

            found = null;
            return false;
        }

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

        // A segment's value in its range and its text, read by the accessibility tree when it writes the segment's node (design §13.1,
        // "区切られた欄", "a11y"): an empty segment's text is its hint, and its value its least, as a rating with no value gives 0.
        private sealed class SegmentRange(SegmentedFieldState owner, DateTimeSegments segments, int segment) : IAccessibilityRange
        {
            public SemanticsRange? Range
            {
                get
                {
                    (int min, int max) = segments.RangeOf(segment);
                    return new SemanticsRange(min, max, Math.Clamp(segments.ValueOf(segment) ?? min, min, max), 1);
                }
            }

            public string? ValueText => segments.TextOf(segment) ?? HintOf(segments.KindOf(segment), Untracked(owner._strings));

            public string? Name => null;
        }

        // The locale and the form of the hours the segments were made for.
        private readonly record struct FormatKey(LocaleData Locale, bool Use24HourFormat)
        {
            public override string ToString()
            {
                if (!RecordText.IsEnabled)
                {
                    return "FormatKey";
                }

                var text = RecordText.Begin("FormatKey");
                return RecordText.End(text, PrintMembers(text));
            }
        }

        // One field: its value's signal, its segments, and its nodes.
        private sealed class Side(Signal<DateTime?>? dateTime, Signal<TimeOnly?>? time)
        {
            public DateFormatter? Format { get; set; }

            public DateTimeSegments? Segments { get; set; }

            public NodeHandle[] Nodes { get; set; } = [];

            public NodeHandle[] Texts { get; set; } = [];

            // Whether each segment is empty, for a theme's look of its segments; none without one.
            public Signal<bool>[] Empty { get; set; } = [];

            public NodeHandle Root { get; set; }

            // A time picker's button or the calendar's, or none.
            public NodeHandle Button { get; set; }

            // The field's box, which the calendar opens against.
            public NodeHandle Box { get; set; }

            public int Index { get; set; }

            public int Active { get; set; }

            public bool Invalid { get; set; }

            // Whether a segment was edited since the segments last showed the value: a reading writes only an edited field, so that
            // the focus passing through keeps the value the app wrote, though the segments show less of it.
            public bool Edited { get; set; }

            // Whether the segments are of the time alone, and the day is the value's (DateTimeFieldOptions.KeepsStartDay).
            public bool KeepsDay { get; init; }

            // Reads the segments, with the day of the value where they have none.
            public SegmentsRead Read(out DateTime value)
            {
                SegmentsRead read = Segments!.Read(out value);
                if (KeepsDay && read == SegmentsRead.Value && Peek() is { } kept)
                {
                    value = kept.Date + value.TimeOfDay;
                }

                return read;
            }

            public DateTime? Get() => dateTime is not null ? dateTime.Get() : ToClock(time!.Get());

            public DateTime? Peek() => dateTime is not null ? dateTime.Peek() : ToClock(time!.Peek());

            public void Set(DateTime? value)
            {
                if (dateTime is not null)
                {
                    dateTime.Set(value);
                }
                else
                {
                    time!.Set(value is { } v ? TimeOnly.FromDateTime(v) : null);
                }
            }

            private static DateTime? ToClock(TimeOnly? time) => time is { } t ? DateTime.MinValue.Add(t.ToTimeSpan()) : null;
        }
    }
}
