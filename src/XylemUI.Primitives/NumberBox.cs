using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The number box (design §13.1, "文字の入力の組", "NumberBox").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a number box (design §13.1, "文字の入力の組", "NumberBox"): a text field of one line that reads a number. Enter and the
    /// focus leaving the field read the text the user changed: a number in the range becomes the value, and the text then shows it
    /// in the box's format; empty text clears the value. Text left as the value's is not read, so the app's value stays as written. Text that is no number, or a number outside the range, stays as typed, the value does not
    /// change, and the problem marks the field invalid and goes to the form field around it. Up and Down move the value by
    /// <see cref="NumberBoxOptions.Step"/>, Page Up and Page Down by <see cref="NumberBoxOptions.LargeStep"/>, and Home and End to the
    /// ends of the range when they are given; a notch of the wheel moves it while the field has the focus. A move writes the value at
    /// once and stops at the range's ends. Esc puts back the value's text over text not read yet. The box is a spin button to
    /// assistive technology, with its value, its range, and its text. It has no look of its own.
    /// </summary>
    /// <param name="value">The value, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The range, the steps, the format, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The number box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options' <see cref="NumberBoxOptions.Min"/> is above their
    /// <see cref="NumberBoxOptions.Max"/>.</exception>
    /// <exception cref="ArgumentException">The options give <see cref="NumberBoxOptions.Range"/> with
    /// <see cref="NumberBoxOptions.Min"/> or <see cref="NumberBoxOptions.Max"/>.</exception>
    public static Element NumberBox(Signal<double?> value, NumberBoxOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        options ??= new NumberBoxOptions();
        if (options is { Min: { } min, Max: { } max } && min > max)
        {
            throw new ArgumentOutOfRangeException(nameof(options), min, "The Min of a number box is not above its Max.");
        }

        if (options.Range is not null && (options.Min is not null || options.Max is not null))
        {
            throw new ArgumentException("A number box takes its range from Range or from Min and Max, not from both.", nameof(options));
        }

        RequireScope(nameof(NumberBox));
        return new NumberBoxState(value, options).Build();
    }

    // One number box: its text field, its buttons, and what it read last.
    private sealed class NumberBoxState(Signal<double?> value, NumberBoxOptions options) : IAccessibilityRange
    {
        private readonly Signal<string> _text = Signal.Create(string.Empty);
        private readonly Signal<NumberProblem?> _problem = Signal.Create<NumberProblem?>(null);

        // The fraction digits of the step, or of the large step when it has more, which the default format shows and a move rounds
        // to (design §13.1, "解析と書式"; Fluent v9's precision from step, useSpinButton.tsx lines 83 to 85).
        private readonly int _digits = Math.Max(DigitsOf(options.Step), options.LargeStep is { } large ? DigitsOf(large) : 0);
        private UiTree _tree = null!;
        private IReadOnlySignal<LocaleData> _locale = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private FieldContext? _field;
        private NodeHandle _node;

        // The text the box wrote last, for the value: text that differs from it was typed and not read yet.
        private string _written = string.Empty;

        // The default format, and the locale it was made for.
        private NumberFormatter? _format;
        private LocaleData? _formatLocale;

        // Whether the value was written by a reading, whose report the reaction that shows the value then keeps.
        private bool _keepReport;

        // Whether the field is marked invalid now.
        private bool _invalid;

        // The wheel's delta that adds up to a notch.
        private float _wheel;

        private double LargeStep => options.LargeStep ?? RangeMath.TenOf(options.Step);

        // Whether an empty value is a problem: the box's option or the form field's (design §13.1, "必須").
        private bool Required => options.Required || _field?.Required == true;

        // Whether a move past an end goes on from the other: only with both ends (design §13.1, "端で回る").
        private bool Wraps => options.Wrap && Min is not null && Max is not null;

        // The ends of the range now: the signal's when the options give one. They are read without following the signal, so that
        // the accessibility tree reading the range in a computation makes no dependency; the buttons and the problem's text follow
        // it through TrackedRange.
        private double? Min => options.Range is { } range ? Untracked(range).Min : options.Min;

        private double? Max => options.Range is { } range ? Untracked(range).Max : options.Max;

        private NumberBoxRange TrackedRange() => options.Range is { } range ? range.Get() : new NumberBoxRange(options.Min, options.Max);

        public SemanticsRange? Range
        {
            get
            {
                double min = Min ?? double.MinValue;
                double max = Max ?? double.MaxValue;
                double now = value.Peek() ?? Min ?? 0;
                return new SemanticsRange(min, max, Math.Clamp(now, min, max), options.Step, LargeStep);
            }
        }

        // The text in the box's format, as the screen shows it (design §13.1, "a11y の値の文字", question 38).
        public string? ValueText => _text.Peek();

        public string? Name => null;

        public Element Build()
        {
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();
            _field = FieldContext.Current.Use();

            // The text field is made outside the form field: the box reads its text before the form field's validation runs on Enter,
            // and relates the form field to the field's own node (design §13.1, "`Field` が関係を付けるノード").
            var settings = new TextFieldOptions
            {
                InputKind = TextInputKind.Number,
                KeyContext = PrimitiveKeyBindings.NumberBoxContext,
                FieldMade = Made,
                Trailing = options.SpinButtons ? Buttons : null,
                Dress = options.Dress,
                DefaultName = options.DefaultName,
            };
            Element box = FieldContext.Current.Provide(null, () => TextField(_text, settings));
            if (_field is { } field)
            {
                field.ReportProblem(Computed.Create(ProblemText));
            }

            // The value shown: the text follows the value and the locale, and a value written clears what was found wrong.
            _ = Effect.Create(ShowValue);

            // A range that changes keeps the box and its text: the value is moved into it, and the accessibility tree reads the
            // range again (WinUI's OnMinimumPropertyChanged and OnMaximumPropertyChanged, NumberBox.cpp lines 277 to 293, which
            // coerce the value at lines 459 to 476).
            if (options.Range is { } range)
            {
                _ = Effect.Create(() =>
                {
                    NumberBoxRange now = range.Get();
                    if (
                        value.Peek() is { } number
                        && Math.Clamp(number, now.Min ?? double.MinValue, now.Max ?? double.MaxValue) is var clamped
                        && clamped != number
                    )
                    {
                        value.Set(clamped);
                    }

                    _tree.MarkAccessibilitySelf(_node);
                });
            }

            // The accessibility tree reads the value and the text again when they change.
            _ = Effect.Create(() =>
            {
                _ = _text.Get();
                _ = value.Get();
                _tree.MarkAccessibilitySelf(_node);
            });
            MarkField();
            return box;
        }

        // The field's node: the keys, the focus, the wheel, and assistive technology's actions are read there, before the form field
        // reads the focus leaving it (design §13.1, "フォーカスが離れた時と Enter の順").
        private void Made(Element field)
        {
            _tree = field.Tree!;
            _node = field.Node;
            _ = field
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .On(PointerEventKind.Wheel, EventPhase.Bubble, Wheel)
                .OnActionsOf<SliderAction>(Act)
                .OnAction<TextActions.Submit>(Submit)
                .OnAction<NumberBoxActions.Revert>(Revert)
                .OnSetRangeValue(set => Set(Clamp(set)))
                .OnIncrement(() => Move(options.Step))
                .OnDecrement(() => Move(-options.Step));
            _tree.SetAccessibilityRange(_node, this);
            _field?.Attach(field);
        }

        // The buttons that increase and decrease the value (design §13.1, "増減のボタン"): repeat buttons that take no focus and keep it
        // in the field, disabled at the end they move to unless the box wraps (WinUI's NumberBox.cpp lines 680 to 708, Fluent v9's
        // useSpinButton.tsx lines 312 to 336).
        private Element Buttons()
        {
            Element up = Button(NumberBoxButton.Increase, options.Step, () => !Wraps && TrackedRange().Max is { } max && value.Get() >= max);
            Element down = Button(NumberBoxButton.Decrease, -options.Step, () => !Wraps && TrackedRange().Min is { } min && value.Get() <= min);
            return Column(up, down);
        }

        private Element Button(NumberBoxButton which, double step, Func<bool> atEnd)
        {
            Element content = options.ButtonContent?.Invoke(which) ?? Elements.Text(which == NumberBoxButton.Increase ? "▴" : "▾");
            Element button = RepeatButton(content, () => Move(step)).Focusable(false).KeepsFocusOnPress().Disabled(Computed.Create(atEnd));
            UiTree tree = button.Tree!;
            NodeHandle node = button.Node;
            _ = Effect.Create(() =>
            {
                PrimitiveStrings strings = _strings.Get();
                string name = which == NumberBoxButton.Increase ? strings.NumberBoxIncreaseLabel : strings.NumberBoxDecreaseLabel;
                tree.SetPartAccessibility(node, Roles.Button with { Name = name });
            });
            return options.SpinButton?.Invoke(which, button) ?? button;
        }

        private void ShowValue()
        {
            double? now = value.Get();
            LocaleData locale = _locale.Get();
            Show(now, locale);
            if (_keepReport)
            {
                _keepReport = false;
                return;
            }

            Report(null);
        }

        // Writes the value's text in the box's format.
        private void Show(double? now, LocaleData locale)
        {
            _written = now is { } number ? FormatOf(number, locale) : string.Empty;
            _text.Set(_written);
        }

        // Enter reads the text, then runs the form field's validation, which then sees the value read; the key goes on, to a
        // dialog's default button (design §13.1, the table of the keys).
        private void Submit(in ActionEvent<TextActions.Submit> e)
        {
            Read();
            _field?.Submitted();
            e.Propagate();
        }

        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == _node && _tree.WindowOf(_node).Focus.Focused != _node)
            {
                Read();
            }
        }

        // Esc puts back the value's text over text not read yet, and stops; with none, it goes on (design §13.1, question 14).
        private void Revert(in ActionEvent<NumberBoxActions.Revert> e)
        {
            if (_text.Peek() == _written)
            {
                e.Propagate();
                return;
            }

            _text.Set(_written);
            if (_problem.Peek() is { Kind: not NumberError.Empty })
            {
                Report(null);
            }
        }

        // Reads the text (design §13.1, "値と確定"): empty clears the value; a number in the range becomes it; anything else stays.
        // Text the user has not changed from the value's is not read, so that an app's value with more digits than the format
        // shows, or outside the range, stays as the app wrote it, as Fluent v9 commits at a blur only text typed since
        // (useSpinButton.tsx lines 154 to 157 and 240 to 245). An empty required box is still reported.
        private void Read()
        {
            string text = _text.Peek();
            if (text == _written)
            {
                Report(Required && text.Length == 0 ? new NumberProblem(NumberError.Empty, 0) : null);
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                Write(null);
                Show(null, Untracked(_locale));
                Report(Required ? new NumberProblem(NumberError.Empty, 0) : null);
                return;
            }

            if (Parse(text) is not { } parsed)
            {
                Report(new NumberProblem(NumberError.Unreadable, 0));
                return;
            }

            // The value read is rounded to the step's digits, as Fluent v9 rounds it (useSpinButton.tsx line 249), so that it is what
            // the default format shows.
            double read = Round(parsed);
            if (read < (Min ?? double.NegativeInfinity) || read > (Max ?? double.PositiveInfinity))
            {
                Report(new NumberProblem(NumberError.OutOfRange, read));
                return;
            }

            Write(read);
            Show(read, Untracked(_locale));
            Report(null);
        }

        // Writes a value read from the text, so that showing it keeps what the reading reports.
        private void Write(double? read)
        {
            if (value.Peek() != read)
            {
                _keepReport = true;
                value.Set(read);
            }
        }

        // Up, Down, Page Up, Page Down, Home, and End (design §13.1, the table of the keys). Home and End with no end go on, to the
        // field's moves to the line's ends.
        private void Act(in ActionEvent<SliderAction> e)
        {
            switch (e.Action.Step)
            {
                case SliderStep.Increase:
                    Move(options.Step);
                    break;
                case SliderStep.Decrease:
                    Move(-options.Step);
                    break;
                case SliderStep.IncreaseLarge:
                    Move(LargeStep);
                    break;
                case SliderStep.DecreaseLarge:
                    Move(-LargeStep);
                    break;
                case SliderStep.ToMinimum when Min is { } min:
                    Set(min);
                    break;
                case SliderStep.ToMaximum when Max is { } max:
                    Set(max);
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // A notch of the wheel while the field has the focus moves the value by a step, up for a turn away (design §13.1, "値と
        // 確定"; Avalonia's ButtonSpinner.cs line 204); without the focus, the wheel goes on to the scrolling.
        private void Wheel(in PointerEvent e)
        {
            float delta = e.WheelDelta.Y;
            if (delta == 0 || _tree.WindowOf(_node).Focus.Focused != _node)
            {
                return;
            }

            e.StopPropagation();
            if (MathF.Abs(delta) >= WheelNotch)
            {
                _wheel = 0;
                Move(-Math.Sign(delta) * options.Step);
                return;
            }

            _wheel += delta;
            if (MathF.Abs(_wheel) >= WheelNotch)
            {
                int sign = Math.Sign(_wheel);
                _wheel = 0;
                Move(-sign * options.Step);
            }
        }

        // Moves the value from the text that reads, else from the value, else from Min or 0 (design §13.1, the third PR's question 4; Fluent v9's
        // useSpinButton.tsx lines 126 to 131): rounded to the step's digits, past an end to the other when the box wraps (WinUI's
        // NumberBox.cpp lines 607 to 622), else stopped at the end.
        private void Move(double by)
        {
            double? from = Parse(_text.Peek()) ?? value.Peek();
            double moved = Round((from ?? Min ?? 0) + by);

            if (Wraps && moved > Max!.Value)
            {
                moved = Min!.Value;
            }
            else if (Wraps && moved < Min!.Value)
            {
                moved = Max!.Value;
            }

            Set(Clamp(moved));
        }

        // Writes a moved value at once, the text in the box's format, and clears what was found wrong (design §13.1, "値と確定").
        private void Set(double to)
        {
            if (value.Peek() != to)
            {
                value.Set(to);
                return;
            }

            Show(to, Untracked(_locale));
            Report(null);
        }

        private double Clamp(double number) => Math.Clamp(number, Min ?? double.MinValue, Max ?? double.MaxValue);

        private double Round(double number) => _digits <= 15 ? Math.Round(number, _digits, MidpointRounding.AwayFromZero) : number;

        // Reads a text: the app's function, else the format; with expressions on, an expression of such numbers (design §13.1, "式").
        private double? Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (ParseNumber(text.AsSpan().Trim()) is { } number)
            {
                return number;
            }

            return options.AcceptsExpression ? NumberBoxExpression.Compute(text, ParseNumber) : null;
        }

        private double? ParseNumber(ReadOnlySpan<char> text)
        {
            if (options.Parse is { } parse)
            {
                return parse(text);
            }

            NumberFormatter format = options.Formatter ?? DefaultFormat(Untracked(_locale));
            return format.TryParse(text, out double number) && double.IsFinite(number) ? number : null;
        }

        private string FormatOf(double number, LocaleData locale) =>
            options.Format is { } format ? format(number) : (options.Formatter ?? DefaultFormat(locale)).Format(number);

        // The window locale's decimal format with the fraction digits of the step (design §13.1, "解析と書式", the third PR's question 3).
        private NumberFormatter DefaultFormat(LocaleData locale)
        {
            if (_format is null || _formatLocale != locale)
            {
                int digits = Math.Min(_digits, 15);
                (_format, _formatLocale) = (
                    NumberFormatter.Decimal(locale, new NumberOptions { MinimumFractionDigits = digits, MaximumFractionDigits = digits }),
                    locale
                );
            }

            return _format;
        }

        // Writes what was found wrong and marks the field invalid to assistive technology.
        private void Report(NumberProblem? problem)
        {
            _problem.Set(problem);
            if (_invalid == problem is not null)
            {
                return;
            }

            _invalid = problem is not null;
            options.Invalid?.Set(_invalid);
            MarkField();
        }

        // The field's information: a spin button with the edit's placeholder and states, required and invalid (design §13.1, "a11y の
        // 役"). A field outside a form field marks itself invalid and shows no text (design §13.1, "`Field` の無い部品の誤り").
        private void MarkField()
        {
            if (_node.IsNone || !_tree.Nodes.IsAlive(_node))
            {
                return;
            }

            AccessibilityInfo edit = _tree.PartAccessibilityOf(_node) ?? Roles.Edit;
            SemanticsStates states =
                (edit.States & ~(SemanticsStates.Invalid | SemanticsStates.Required))
                | (Required ? SemanticsStates.Required : 0)
                | (_invalid ? SemanticsStates.Invalid : 0);
            _tree.SetPartAccessibility(_node, edit with { Role = SemanticsRole.SpinButton, States = states });
        }

        // The text of the problem found, which the form field shows, in the window locale's strings and the box's format. It is
        // written when the problem or the locale changes, not in a frame.
        private string? ProblemText()
        {
            if (_problem.Get() is not { } problem)
            {
                return null;
            }

            PrimitiveStrings strings = _strings.Get();
            LocaleData locale = _locale.Get();
            NumberBoxRange range = TrackedRange();
            return problem.Kind switch
            {
                NumberError.Empty => strings.FieldRequiredError,
                NumberError.Unreadable => strings.NumberUnreadableError,
                _ => (range.Min, range.Max) switch
                {
                    ({ } min, { } max) => strings.NumberOutOfRangeError(FormatOf(problem.Read, locale), FormatOf(min, locale), FormatOf(max, locale)),
                    ({ } min, null) => strings.NumberBelowMinError(FormatOf(problem.Read, locale), FormatOf(min, locale)),
                    (null, { } max) => strings.NumberAboveMaxError(FormatOf(problem.Read, locale), FormatOf(max, locale)),
                    _ => null,
                },
            };
        }

        // The fraction digits of a step: 1 for 0.1, 2 for 0.25, 0 for 5 (16 for one that has more than 15, which is not rounded to).
        private static int DigitsOf(double step)
        {
            // From 2^52 on, every double is a whole number, and decimal would overflow from about 7.9e28.
            if (step >= 4503599627370496d)
            {
                return 0;
            }

            decimal exact = (decimal)step;
            int digits = 0;
            while (exact != decimal.Truncate(exact) && digits <= 15)
            {
                exact *= 10;
                digits++;
            }

            return digits;
        }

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
    }

    // What a number box found wrong in its text, and the number read when it is outside the range.
    private readonly struct NumberProblem(NumberError kind, double read) : IEquatable<NumberProblem>
    {
        public NumberError Kind { get; } = kind;

        public double Read { get; } = read;

        public bool Equals(NumberProblem other) => Kind == other.Kind && Read.Equals(other.Read);

        public override bool Equals(object? obj) => obj is NumberProblem other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Kind, Read);
    }

    private enum NumberError : byte
    {
        Empty,
        Unreadable,
        OutOfRange,
    }
}
