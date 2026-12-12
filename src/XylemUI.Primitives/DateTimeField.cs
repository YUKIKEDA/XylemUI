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
    /// Control+V reads the text of a date and a time into the segments; Control+C writes the segments' value as text. The field has
    /// no look of its own.
    /// </summary>
    /// <param name="value">The date and time, with the Kind Unspecified, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The dates it takes, the seconds and the hours, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException"><see cref="DateTimeFieldOptions.Min"/> is after
    /// <see cref="DateTimeFieldOptions.Max"/>.</exception>
    public static Element DateTimeField(Signal<DateTime?> value, DateTimeFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(DateTimeField));
        return new SegmentedFieldState(SegmentedFieldMode.DateTime, options, SegmentedShape.Default).Build(value, null, null);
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
    /// <see cref="DateTimeFieldOptions.Max"/>.</exception>
    public static Element DateTimeRangeField(Signal<DateTime?> start, Signal<DateTime?> end, DateTimeFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        RequireScope(nameof(DateTimeRangeField));
        return new SegmentedFieldState(SegmentedFieldMode.Range, options, SegmentedShape.Default).Build(start, end, null);
    }

    /// <summary>
    /// Makes a segmented field of a time (design §13.1, "The date and time group", "3 つ目が公開するもの"): the segments of the locale's
    /// <c>jm</c>, or <c>jms</c> with <see cref="DateTimeFieldOptions.ShowSeconds"/>, as <see cref="DateTimeField"/> makes those of a
    /// date and a time; the dates of the options are not read. A time picker holds it (row B12's fourth PR).
    /// </summary>
    /// <param name="value">The time, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The seconds and the hours, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The field.</returns>
    internal static Element TimeField(Signal<TimeOnly?> value, DateTimeFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(TimeField));
        return new SegmentedFieldState(SegmentedFieldMode.Time, options, SegmentedShape.Default).Build(null, null, value);
    }

    /// <summary>
    /// Makes a segmented field in one of the shapes spike S3 compares (design §13.1, "スパイク").
    /// </summary>
    /// <param name="value">The date and time.</param>
    /// <param name="options">The options.</param>
    /// <param name="shape">The shape of the field's accessibility.</param>
    /// <returns>The field.</returns>
    internal static Element DateTimeFieldOfShape(Signal<DateTime?> value, DateTimeFieldOptions? options, SegmentedShape shape)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(DateTimeField));
        return new SegmentedFieldState(SegmentedFieldMode.DateTime, options, shape).Build(value, null, null);
    }

    // What a segmented field holds.
    private enum SegmentedFieldMode : byte
    {
        DateTime,
        Range,
        Time,
    }

    // One segmented field, or the two of a range: their segments, their nodes, and what they read last.
    private sealed class SegmentedFieldState
    {
        // The hint of an empty segment of the time (design §13.1, "区切られた欄"; Issue #1002, PR 3's question 7).
        private const string TimeHint = "--";

        private readonly SegmentedFieldMode _mode;
        private readonly DateTimeFieldOptions _options;
        private readonly SegmentedShape _shape;
        private readonly Signal<DateInputProblem?> _problem;
        private UiTree _tree = null!;
        private IReadOnlySignal<LocaleData> _locale = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private IReadOnlySignal<bool>? _use24;
        private Side[] _sides = [];
        private NodeHandle _root;

        // Whether the values were written by a reading, whose report the reaction that shows them then keeps.
        private bool _keepReport;

        public SegmentedFieldState(SegmentedFieldMode mode, DateTimeFieldOptions? options, SegmentedShape shape)
        {
            (_mode, _shape) = (mode, shape);
            _options = options ?? new DateTimeFieldOptions();
            if (_options is { Min: { } min, Max: { } max } && min > max)
            {
                throw new ArgumentException("The Min of a date and time field is not after its Max.", nameof(options));
            }

            _problem = _options.Problem ?? Signal.Create<DateInputProblem?>(null);
        }

        public Element Build(Signal<DateTime?>? first, Signal<DateTime?>? second, Signal<TimeOnly?>? time)
        {
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();
            if (_options.Use24HourFormat is null && Localization.Use24HourFormat.TryUse(out IReadOnlySignal<bool>? use24))
            {
                _use24 = use24;
            }

            _sides = second is null ? [new Side(first, time)] : [new Side(first, null), new Side(second, null)];

            // The segments are made again when the locale or the hours change, so that they follow the new pattern.
            IReadOnlySignal<IReadOnlyList<FormatKey>> key = Computed.Create<IReadOnlyList<FormatKey>>(() =>
                [new FormatKey(_locale.Get(), _options.Use24HourFormat ?? _use24?.Get() ?? false)]
            );
            Element row = Row();
            _tree = row.Tree!;
            _root = row.Node;
            row = row.For(key, static k => k, k => Fields(k.Get()));
            _ = Effect.Create(ShowValues);
            Element field = _options.Field?.Invoke(row) ?? row;
            return field
                .PartKeyContext(PrimitiveKeyBindings.DateTimeFieldContext)
                .OnActionsOf<TextAction>(TextAct)
                .OnActionsOf<SliderAction>(SliderAct)
                .OnTextInput(EventPhase.Bubble, TextInput)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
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

            return fields.Length == 1 ? fields[0] : Row(fields);
        }

        // A field's segments and the pattern's text between them.
        private Element SideField(Side side, int index, FormatKey key)
        {
            LocaleData locale = key.Locale;
            string time = _options.ShowSeconds ? "jms" : "jm";
            DateFormatter format =
                _mode == SegmentedFieldMode.Time
                    ? DateFormatter.FromSkeleton(locale, time, key.Use24HourFormat)
                    : DateFormatter.FromSkeletons(locale, "yMd", time, key.Use24HourFormat);
            var segments = new DateTimeSegments(format, locale.Names);
            segments.Load(side.Peek());
            side.Format = format;
            side.Segments = segments;
            side.Nodes = new NodeHandle[segments.Count];
            side.Texts = new NodeHandle[segments.Count];
            ReadOnlySpan<DatePatternItem> items = segments.Items;
            var pieces = new Element[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                int segment = segments.SegmentOfItem(i);
                if (segment < 0)
                {
                    pieces[i] = Elements.Text(items[i].Literal);
                    continue;
                }

                Element text = Elements.Text(string.Empty);
                Element made = _options.Segment?.Invoke(PublicKind(segments.KindOf(segment)), text) ?? Box(text);
                if (_shape != SegmentedShape.WholeValue)
                {
                    int at = segment;
                    made = made.Focusable()
                        .TabStop(false)
                        .OnIncrement(() => StepSegment(side, at, up: true))
                        .OnDecrement(() => StepSegment(side, at, up: false));
                }

                made = made.On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent _) => Activate(side, segment));
                side.Nodes[segment] = made.Node;
                side.Texts[segment] = text.Node;
                pieces[i] = made;
            }

            Element field = Row(pieces);
            side.Root = field.Node;
            side.Active = 0;
            if (_shape == SegmentedShape.WholeValue)
            {
                field = field.Focusable();
            }

            side.Index = index;
            Render(side);
            return field;
        }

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
                    Render(side);
                }
            }

            if (_keepReport)
            {
                _keepReport = false;
                return;
            }

            Report(null, false, false);
        }

        // Writes each segment's text, or its hint while empty, and what assistive technology reads.
        private void Render(Side side)
        {
            DateTimeSegments segments = side.Segments!;
            PrimitiveStrings strings = Untracked(_strings);
            Span<char> buffer = stackalloc char[32];
            for (int i = 0; i < segments.Count; i++)
            {
                int length = segments.WriteText(i, buffer);
                ReadOnlySpan<char> text = length > 0 ? buffer[..length] : HintOf(segments.KindOf(i), strings);
                _tree.SetText(side.Texts[i], text);
            }

            Describe(side);
        }

        private static string HintOf(SegmentKind kind, PrimitiveStrings strings) =>
            kind switch
            {
                SegmentKind.Year => strings.DateFieldYearHint,
                SegmentKind.Month => strings.DateFieldMonthHint,
                SegmentKind.Day => strings.DateFieldDayHint,
                _ => TimeHint,
            };

        // What assistive technology reads of a field, in the shape of spike S3 (design §13.1, "区切られた欄", "a11y").
        private void Describe(Side side)
        {
            DateTimeSegments segments = side.Segments!;
            SemanticsStates states = (Required ? SemanticsStates.Required : 0) | (side.Invalid ? SemanticsStates.Invalid : 0);
            string? name =
                _sides.Length == 2 ? (side.Index == 0 ? Untracked(_strings).DateRangeStartLabel : Untracked(_strings).DateRangeEndLabel) : null;
            SemanticsRole input = _mode == SegmentedFieldMode.Time ? SemanticsRole.TimeInput : SemanticsRole.DateTimeInput;
            if (_shape == SegmentedShape.WholeValue)
            {
                _tree.SetPartAccessibility(
                    side.Root,
                    new AccessibilityInfo
                    {
                        Role = input,
                        Name = name,
                        Value = WholeText(side),
                        States = states,
                    }
                );
                return;
            }

            SemanticsRole rootRole = _shape == SegmentedShape.InputWithSpinButtons ? input : SemanticsRole.Group;
            _tree.SetPartAccessibility(
                side.Root,
                new AccessibilityInfo
                {
                    Role = rootRole,
                    Name = name,
                    States = states,
                }
            );
            PrimitiveStrings strings = Untracked(_strings);
            for (int i = 0; i < segments.Count; i++)
            {
                (int min, int max) = segments.RangeOf(i);
                int? value = segments.ValueOf(i);
                _tree.SetPartAccessibility(
                    side.Nodes[i],
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.SpinButton,
                        Name = SegmentName(segments.KindOf(i), strings),
                        Value = segments.TextOf(i) ?? HintOf(segments.KindOf(i), strings),
                        Range = value is { } v ? new SemanticsRange(min, max, Math.Clamp(v, min, max), 1) : null,
                    }
                );
            }
        }

        // The whole text of a field, its hints in the empty segments.
        private string WholeText(Side side)
        {
            DateTimeSegments segments = side.Segments!;
            PrimitiveStrings strings = Untracked(_strings);
            var text = new System.Text.StringBuilder();
            ReadOnlySpan<DatePatternItem> items = segments.Items;
            for (int i = 0; i < items.Length; i++)
            {
                int segment = segments.SegmentOfItem(i);
                _ = segment < 0 ? text.Append(items[i].Literal) : text.Append(segments.TextOf(segment) ?? HintOf(segments.KindOf(segment), strings));
            }

            return text.ToString();
        }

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

        private bool Required => _options.Required;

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
                    Render(side);
                    break;
                case TextActions.Paste:
                    Paste(side);
                    break;
                case TextActions.Copy:
                    Copy(side);
                    break;
                case TextActions.Submit:
                    Read();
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
            side.Segments!.Step(segment, up, _tree.Time.GetLocalNow().DateTime);
            Render(side);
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
                    _ = segments.TypeDayPeriod(character);
                    continue;
                }

                int digit = ParseText.DigitValue(character, side.Format!.Zero);
                if (digit >= 0 && segments.TypeDigit(segment, digit))
                {
                    Render(side);
                    Move(side, 1);
                }
            }

            Render(side);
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
            if (_shape != SegmentedShape.WholeValue)
            {
                _ = _tree.Focus.Focus(side.Nodes[to]);
            }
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
            if (_tree.Clipboard?.GetText() is not { Length: > 0 } text)
            {
                return;
            }

            DateTime? read = null;
            if (_mode == SegmentedFieldMode.Time)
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
            Render(side);
        }

        // Writes the segments' value as the field's text (Issue #1002, PR 3's question 11); segments that make no value write
        // nothing.
        private void Copy(Side side)
        {
            if (side.Segments!.Read(out DateTime value) != SegmentsRead.Value)
            {
                return;
            }

            string text = _mode == SegmentedFieldMode.Time ? side.Format!.Of(TimeOnly.FromDateTime(value)).ToString() : side.Format!.Format(value);
            _ = _tree.Clipboard?.SetText(text);
        }

        // Reads the fields (design §13.1, "キーと文字"): on Enter and when the focus leaves them. A range reads both and writes them
        // only when neither has a problem (Issue #1002, PR 3's question 6).
        private void Read()
        {
            var values = new DateTime?[_sides.Length];
            DateInputProblem? first = null;
            bool[] wrong = new bool[2];
            bool allEmpty = true;
            for (int i = 0; i < _sides.Length; i++)
            {
                DateInputProblem? problem = Check(_sides[i], out values[i], out bool empty);
                allEmpty &= empty;
                if (problem is not null)
                {
                    first ??= problem;
                    wrong[i] = true;
                }
            }

            if (_sides.Length == 2 && first is null && !allEmpty)
            {
                if (values[0] is null || values[1] is null)
                {
                    // One side of a range alone is unreadable, as a calendar date picker's range (PR #1216's question 4).
                    first = new DateInputProblem(DateInputError.Unreadable);
                    wrong[0] = values[0] is null;
                    wrong[1] = values[1] is null;
                }
                else if (values[1] < values[0])
                {
                    first = new DateInputProblem(DateInputError.EndBeforeStart);
                    wrong[1] = true;
                }
            }

            if (allEmpty && Required)
            {
                first = new DateInputProblem(DateInputError.Empty);
                wrong[0] = true;
                wrong[1] = _sides.Length == 2;
            }

            if (first is not null)
            {
                Report(first, wrong[0], wrong[1]);
                return;
            }

            for (int i = 0; i < _sides.Length; i++)
            {
                Write(_sides[i], values[i]);
            }

            Report(null, false, false);
        }

        // What is wrong with a field's segments, or null; the value read, null when its segments are all empty.
        private DateInputProblem? Check(Side side, out DateTime? value, out bool empty)
        {
            value = null;
            empty = false;
            switch (side.Segments!.Read(out DateTime read))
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
            DateOnly today = DateOnly.FromDateTime(_tree.Time.GetLocalNow().DateTime);
            if (day < (_options.Min ?? YearsAway(today, -100)) || day > (_options.Max ?? YearsAway(today, 100)))
            {
                return new DateInputProblem(DateInputError.OutOfRange, day);
            }

            return _options.DayDisabled?.Invoke(day) == true ? new DateInputProblem(DateInputError.DisabledDay, day) : null;
        }

        // Writes a value read from a field, so that showing it keeps what the reading reports.
        private void Write(Side side, DateTime? value)
        {
            if (side.Peek() != value)
            {
                _keepReport = true;
                side.Set(value);
            }
        }

        // Writes what was found wrong and marks the fields it was found in invalid to assistive technology.
        private void Report(DateInputProblem? problem, bool start, bool end)
        {
            _problem.Set(problem);
            for (int i = 0; i < _sides.Length; i++)
            {
                bool invalid = i == 0 ? start : end;
                if (_sides[i].Invalid != invalid)
                {
                    _sides[i].Invalid = invalid;
                    if (_sides[i].Segments is not null)
                    {
                        Describe(_sides[i]);
                    }
                }
            }
        }

        // The focus coming to a segment makes it the active one and the one stop of Tab in its field.
        private void FocusIn(in FocusEvent e)
        {
            if (Find(e.TargetNode, out Side? side) && _shape != SegmentedShape.WholeValue)
            {
                int segment = Array.IndexOf(side.Nodes, e.TargetNode);
                if (segment >= 0)
                {
                    Activate(side, segment);
                }
            }

            SyncTabStops();
        }

        // The focus leaving the fields for a node outside them reads them.
        private void FocusOut(in FocusEvent e)
        {
            if (!Within(_tree.Focus.Focused, _root))
            {
                Read();
                foreach (Side side in _sides)
                {
                    side.Active = 0;
                }

                SyncTabStops();
            }
        }

        // The stops of Tab (Issue #1002, PR 3's question 3, as Qt's QDateTimeEdit::focusInEvent, qdatetimeedit.cpp lines 1312 to
        // 1358 at v6.10.3): while the focus is in a field, the segment that has it alone, so that Tab leaves the field; while it is
        // outside, the first and the last segment, so that Tab comes in at the first and Shift+Tab at the last.
        private void SyncTabStops()
        {
            if (_shape == SegmentedShape.WholeValue)
            {
                return;
            }

            NodeHandle focused = _tree.Focus.Focused;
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

        // The field a node is in, the field itself in the shape whose segments take no focus.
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

        // The locale and the form of the hours the segments were made for.
        private readonly record struct FormatKey(LocaleData Locale, bool Use24HourFormat)
        {
            public override string ToString() => "FormatKey";
        }

        // One field: its value's signal, its segments, and its nodes.
        private sealed class Side(Signal<DateTime?>? dateTime, Signal<TimeOnly?>? time)
        {
            public DateFormatter? Format { get; set; }

            public DateTimeSegments? Segments { get; set; }

            public NodeHandle[] Nodes { get; set; } = [];

            public NodeHandle[] Texts { get; set; } = [];

            public NodeHandle Root { get; set; }

            public int Index { get; set; }

            public int Active { get; set; }

            public bool Invalid { get; set; }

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

/// <summary>
/// The shapes of a segmented field's accessibility that spike S3 compares (design §13.1, "区切られた欄", "a11y").
/// </summary>
internal enum SegmentedShape : byte
{
    /// <summary>(a) The field a group, each segment a spin button.</summary>
    GroupOfSpinButtons,

    /// <summary>(b) The field one date and time input, its whole text the value, the segments not exposed.</summary>
    WholeValue,

    /// <summary>(c) The field a date and time input with a spin button for each segment.</summary>
    InputWithSpinButtons,

    /// <summary>The shape the parts use until S3 decides one.</summary>
    Default = GroupOfSpinButtons,
}
