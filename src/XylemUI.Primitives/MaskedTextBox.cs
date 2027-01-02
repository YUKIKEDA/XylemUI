using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

public static partial class Primitive
{
    /// <summary>
    /// Makes a masked text box (design §13.1, "文字の入力の組", "MaskedTextBox"): a text field of one line whose text follows a mask in
    /// the grammar of WinForms' MaskedTextBox. Typing, pasting, the input method's commit, and assistive technology's SetValue pass
    /// the mask: a character goes to the first edit position from the caret, the caret after it, and the filled positions after it
    /// move along; a character that is the next literal passes it; a character its position does not take is dropped and told to
    /// <see cref="MaskedTextBoxOptions.OnRejected"/>. Backspace over a literal moves the caret only. The positions not filled show
    /// the prompt character, which is no part of the text (a ghost text, <see cref="TextDecorationWriter.Ghost"/>). The value is the
    /// raw text, the characters of the edit positions; the formatted text, with the literals, goes to
    /// <see cref="MaskedTextBoxOptions.Formatted"/> and is the value assistive technology reads. Left with a required position empty
    /// on Enter or as the focus leaves it, the box is invalid, and a form field around it shows the problem; an empty box is one
    /// only when it is required.
    /// </summary>
    /// <remarks>
    /// The mask's characters (MaskedTextProvider's): <c>0</c> a digit, required; <c>9</c> a digit or a space; <c>#</c> a digit,
    /// <c>+</c>, <c>-</c>, or a space; <c>L</c> a letter, required; <c>?</c> a letter or a space; <c>&amp;</c> any character,
    /// required; <c>C</c> any character or a space; <c>A</c> a letter or a digit, required; <c>a</c> a letter, a digit, or a space;
    /// <c>.</c>, <c>,</c>, <c>:</c>, and <c>/</c> the window locale's decimal, group, time, and date separators, and <c>$</c> the
    /// symbol of <see cref="MaskedTextBoxOptions.CurrencyCode"/>; <c>&gt;</c> upper case, <c>&lt;</c> lower case, and <c>|</c> no
    /// conversion for the letters that follow; <c>\</c> the next character as a literal; any other character a literal. A space typed
    /// at an edit position leaves it empty.
    /// </remarks>
    /// <param name="mask">The mask.</param>
    /// <param name="raw">The raw text: the characters of the edit positions up to the last filled one, a space for each empty one below
    /// it. An app's write is placed in the edit positions in order; a character its position does not take is dropped, and the box
    /// writes the raw text it placed back.</param>
    /// <param name="options">The second value, the prompt, the characters taken, and the problems; or <see langword="null"/> for the
    /// defaults.</param>
    /// <returns>The box's element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mask"/> or <paramref name="raw"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The mask has no edit position.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element MaskedTextBox(string mask, Signal<string> raw, MaskedTextBoxOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(raw);
        options ??= new MaskedTextBoxOptions();
        if (MaskPattern.Parse(mask, MaskSymbols.Invariant, options.PromptChar, options.AsciiOnly).EditCount == 0)
        {
            throw new ArgumentException("The mask of a masked text box has an edit position.", nameof(mask));
        }

        RequireScope(nameof(MaskedTextBox));
        return new MaskedTextBoxState(mask, raw, options).Build();
    }

    // One masked text box: its text field, its mask in the window's locale, and what it found wrong.
    private sealed class MaskedTextBoxState(string mask, Signal<string> raw, MaskedTextBoxOptions options)
    {
        private readonly Signal<string> _text = Signal.Create(string.Empty);
        private readonly Signal<string> _formatted = Signal.Create(string.Empty);
        private readonly Signal<bool> _focused = Signal.Create(false);
        private readonly Signal<MaskError?> _problem = Signal.Create<MaskError?>(null);
        private MaskPattern _pattern = null!;
        private LocaleData? _patternLocale;
        private IReadOnlySignal<LocaleData> _locale = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private FieldContext? _field;
        private UiTree _tree = null!;
        private NodeHandle _node;

        // The raw text the box wrote or placed last: a value of the signal that differs from it is the app's.
        private string? _placed;

        // Whether the field is marked invalid now.
        private bool _invalid;

        private bool Required => options.Required || _field?.Required == true;

        public Element Build()
        {
            _locale = Localization.Data.Use();
            _strings = PrimitiveStrings.Use();
            _field = FieldContext.Current.Use();
            _pattern = PatternOf(Untracked(_locale));

            // The text field is made outside the form field, as a number box's is: the box checks its text before the form field's
            // validation runs on Enter, and relates the form field to the field's own node.
            TextFormatter format = (in TextEdit before, in TextEdit after) => _pattern.Edit(in before, in after, options.OnRejected);
            var settings = new TextFieldOptions
            {
                Formatters = [format],
                Decorate = Decorate,
                FieldMade = Made,
                Dress = options.Dress,
            };
            Element box = FieldContext.Current.Provide(null, () => TextField(_text, settings));
            if (_field is { } field)
            {
                field.ReportProblem(Computed.Create(ProblemText));
            }

            // The app's raw text and the locale: the text is placed again from the raw text in the mask of the locale.
            _ = Effect.Create(Place);

            // The field's text: the raw and the formatted text follow it, and a problem shown is checked again.
            _ = Effect.Create(Follow);
            MarkField();
            return box;
        }

        // The field's node: the keys, the focus, and the value assistive technology reads.
        private void Made(Element field)
        {
            _tree = field.Tree!;
            _node = field.Node;
            _ = field
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .OnAction<TextActions.Submit>(Submit);
            _tree.SetAccessibilityValue(_node, _formatted);
            _field?.TakePart(field);
        }

        // Places the app's raw text, and the text of the raw text the box holds when the locale's separators change.
        private void Place()
        {
            string value = raw.Get();
            LocaleData locale = _locale.Get();
            bool relocated = locale != _patternLocale;
            if (relocated)
            {
                _pattern = PatternOf(locale);
            }

            if (value == _placed && !relocated)
            {
                return;
            }

            bool app = value != _placed;
            string text = _pattern.FromRaw(value);
            _placed = _pattern.RawOf(text);
            _text.Set(text);
            if (_placed != value)
            {
                raw.Set(_placed);
            }

            if (app)
            {
                Report(null);
            }
        }

        // Writes the raw and the formatted text of the field's text, and checks a problem shown again.
        private void Follow()
        {
            string text = _text.Get();
            string now = _pattern.RawOf(text);
            string formatted = _pattern.FormattedOf(text);
            _formatted.Set(formatted);
            options.Formatted?.Set(formatted);
            if (now != _placed)
            {
                _placed = now;
                raw.Set(now);
            }

            if (_problem.Peek() is not null)
            {
                Check();
            }
        }

        // The prompt after the text (design §13.1, question 56): the mask's positions the text does not cover, the prompt character
        // for each edit position; spaces for it while the field has no focus, with HidePromptOnLeave.
        private void Decorate(string text, IReadOnlyList<AtomicRange> ranges, ref TextDecorationWriter writer)
        {
            bool hidden = options.HidePromptOnLeave && !_focused.Get();
            string ghost = _pattern.Ghost(_pattern.CoveredBy(text), hidden);
            if (ghost.Length > 0)
            {
                writer.Ghost(text.Length, ghost, default);
            }

            // A look that changes nothing over the text, so that the leaf has ranges whether a prompt is left or not: a leaf whose
            // ranges come and go makes new ones at each change (TextLeaf.TakeRanges), as the keystroke that fills the mask and the
            // Backspace after it would.
            writer.Style(0, text.Length, default);
        }

        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode == _node)
            {
                _focused.Set(true);
            }
        }

        // The focus leaving the field checks its text; a window that stops being active keeps it.
        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == _node && _tree.WindowOfPart(_node).Focus.Focused != _node)
            {
                _focused.Set(false);
                Check();
            }
        }

        // Enter checks the text, then runs the form field's validation; the key goes on, to a dialog's default button.
        private void Submit(in ActionEvent<TextActions.Submit> e)
        {
            Check();
            _field?.Submitted();
            e.Propagate();
        }

        // The problem of the text (design §13.1, question 42): an edit position it requires left empty; an empty box only when it is
        // required.
        private void Check()
        {
            string text = _text.Peek();
            bool empty = _pattern.RawOf(text).Length == 0;
            Report(
                empty ? (Required ? MaskError.Empty : null)
                : !_pattern.IsComplete(text) ? MaskError.Incomplete
                : null
            );
        }

        // Writes what was found wrong and marks the field invalid to assistive technology.
        private void Report(MaskError? problem)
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

        // The field's information: an edit, required and invalid (design §13.1, "a11y の役"). A box outside a form field marks itself
        // invalid and shows no text (design §13.1, "`Field` の無い部品の誤り").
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
            _tree.SetPartAccessibility(_node, edit with { States = states });
        }

        // The text of the problem found, which the form field shows, in the window locale's strings.
        private string? ProblemText() =>
            _problem.Get() switch
            {
                MaskError.Empty => _strings.Get().FieldRequiredError,
                MaskError.Incomplete => _strings.Get().MaskIncompleteError,
                _ => null,
            };

        // The mask in a locale's separators: the decimal and group separators of its numbers, the time and date separators of its
        // patterns of hours and minutes and of the short date, and the symbol of the options' currency.
        private MaskPattern PatternOf(LocaleData locale)
        {
            _patternLocale = locale;
            return MaskPattern.Parse(mask, SymbolsOf(locale, options.CurrencyCode), options.PromptChar, options.AsciiOnly);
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

    /// <summary>
    /// A locale's separators for a mask (design §13.1, "MaskedTextBox", question 55): the decimal and group separators of LC2's
    /// numbers; the first literal between two fields of the patterns of the hours and minutes (<c>Hm</c>) and of the short date
    /// (<c>yMd</c>), as .NET takes DateTimeFormatInfo's TimeSeparator and DateSeparator from its patterns; and the symbol of a
    /// currency's code, or <c>$</c> with none.
    /// </summary>
    /// <param name="locale">The locale.</param>
    /// <param name="currency">The ISO 4217 code of the currency, or <see langword="null"/>.</param>
    /// <returns>The separators.</returns>
    internal static MaskSymbols SymbolsOf(LocaleData locale, string? currency)
    {
        NumberSymbols numbers = locale.Numbers;
        string time = SeparatorOf(DateFormatter.FromSkeleton(locale, "Hm", true), ":");
        string date = SeparatorOf(DateFormatter.FromSkeleton(locale, "yMd", false), "/");
        string symbol = currency is null ? "$" : NumberFormatter.CurrencySymbol(locale.CurrencyTable, currency, false).Symbol;
        return new MaskSymbols(numbers.Decimal, numbers.Group, time, date, symbol);
    }

    // The first literal of a pattern between two of its fields, or a default.
    private static string SeparatorOf(DateFormatter format, string fallback)
    {
        ReadOnlySpan<DatePatternItem> items = format.Items;
        for (int i = 1; i + 1 < items.Length; i++)
        {
            if (items[i].Symbol == '\0' && items[i - 1].Symbol != '\0' && items[i + 1].Symbol != '\0' && items[i].Literal.Length > 0)
            {
                return items[i].Literal;
            }
        }

        return fallback;
    }

    // What a masked text box found wrong.
    private enum MaskError : byte
    {
        Empty,
        Incomplete,
    }
}
