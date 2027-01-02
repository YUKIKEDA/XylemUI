using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// One field made by <see cref="Primitive.Field"/> (design §13.1, "文字の入力の組", "フォームの枠"): the node it relates to, the message
/// it shows, and what runs its validation.
/// </summary>
internal sealed class FieldEntry
{
    private readonly FieldOptions _options;
    private readonly FieldContext _context;
    private IReadOnlySignal<PrimitiveStrings>? _strings;
    private FormState? _form;
    private NodeHandle _message;
    private NodeHandle _help;
    private bool _describes;

    /// <summary>
    /// Initializes a new instance of the <see cref="FieldEntry"/> class.
    /// </summary>
    /// <param name="options">The field's options.</param>
    internal FieldEntry(FieldOptions options)
    {
        _options = options;
        _context = new FieldContext(options.Required);
    }

    /// <summary>
    /// Gets the tree of the field's nodes.
    /// </summary>
    internal UiTree Tree { get; private set; } = null!;

    /// <summary>
    /// Gets the node the field relates to: the node a part attached, else the control.
    /// </summary>
    internal NodeHandle Target { get; private set; }

    /// <summary>
    /// Gets the field's validation; <see langword="null"/> for none.
    /// </summary>
    internal FieldValidation? Validation => _options.Validation;

    /// <summary>
    /// Gets or sets the place of the field among those its form registered, which orders fields of no common root.
    /// </summary>
    internal int Order { get; set; }

    /// <summary>
    /// Makes the field's nodes.
    /// </summary>
    /// <param name="label">The label, or none.</param>
    /// <param name="control">Makes the control, in which the parts find the field.</param>
    /// <returns>The field, laid out.</returns>
    internal Element Build(Element label, Func<Element> control)
    {
        _form = FormState.Key.Use();
        _context.Label = label;
        Element made = FieldContext.Current.Provide(_context, control);
        _context.Built();
        if (made.IsNone)
        {
            throw new ArgumentException("The control of a field is a node.", nameof(control));
        }

        Tree = made.Tree!;
        Element target = _context.Target.IsNone ? made : _context.Target;
        if (!target.IsIn(made.Window))
        {
            throw new ArgumentException("The node a part attaches to a field is a node of the field's window.", nameof(control));
        }

        Target = target.Node;
        FieldValidation? validation = _options.Validation;
        validation?.Bind(this);
        Scope.OnCleanup(() => validation?.Unbind(this));
        if (validation is not null && _options.Required)
        {
            // The strings of the window's locale, read where the field is declared (design §2.13).
            _strings = PrimitiveStrings.Use();
        }

        Computed<Shown> shown = Computed.Create(Show);
        Element? message = null;
        if (validation is not null || _options.Message is not null || _context.Problems is not null)
        {
            Element text = Elements.Text(() => shown.Get().Text ?? string.Empty);
            _message = text.Node;

            // A change of the message is read out when the person is idle (design §13.1, "読み上げ").
            Tree.SetPartAccessibility(_message, new AccessibilityInfo { Live = SemanticsLive.Polite });
            message = text;
        }

        if (!label.IsNone)
        {
            _ = target.LabelledBy(label);
        }

        if (_options.Help is { } help)
        {
            _help = help.Node;
            _ = target.DescribedBy(help);
        }

        // The node's error message is the message for good; the tree hands it on only while the node is invalid (design §4.4.1,
        // "Relations"; PR #1231's question 3), so that an error that comes and goes changes no relation.
        if (message is { } shownMessage)
        {
            _ = target.ErrorMessage(shownMessage);
        }

        _ = Effect.Create(() => Relate(shown.Get()));

        Computed<FieldMessageKind> kind = Computed.Create(() => shown.Get().Kind);
        if (validation is not null)
        {
            validation.Watch(Changed);
            _ = target.On(FocusEventKind.FocusOut, EventPhase.Bubble, Left);
        }

        _context.OnSubmitted = _form is null && validation is not null ? Submitted : null;
        if (_form is { } form)
        {
            form.Register(this);
            Scope.OnCleanup(() => form.Unregister(this));
        }

        Computed<bool>? showing = message is null ? null : Computed.Create(() => shown.Get().Text is not null);
        var parts = new FieldParts(label.IsNone ? null : label, made, message, _options.Help, kind, _options.Required) { Showing = showing };
        return _options.Layout is { } layout ? layout(parts) : Stacked(parts);
    }

    /// <summary>
    /// Returns the error of an empty value when the field needs a value; <see langword="null"/> when it does not.
    /// </summary>
    /// <returns>The text of the window's locale.</returns>
    internal string? RequiredError() => _strings?.Get().FieldRequiredError;

    /// <summary>
    /// Returns whether a part shows an error now, read without tracking.
    /// </summary>
    /// <returns><see langword="true"/> when one of the errors the parts reported is not <see langword="null"/>.</returns>
    internal bool HasProblem()
    {
        if (_context.Problems is not { } problems)
        {
            return false;
        }

        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            foreach (IReadOnlySignal<string?> problem in problems)
            {
                if (problem.Get() is not null)
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }

    /// <summary>
    /// Runs the field's validation, for its form.
    /// </summary>
    /// <returns><see langword="true"/> when the field shows no error of a part or of its validation.</returns>
    internal bool Run() => _options.Validation is { } validation ? validation.Run() : !HasProblem();

    /// <summary>
    /// Moves the focus to the node the field relates to, or to the first node inside it that takes the focus.
    /// </summary>
    internal void FocusTarget()
    {
        if (Tree.Nodes.IsAlive(Target))
        {
            _ = Tree.WindowOfPart(Target).Focus.FocusFirstIn(Target);
        }
    }

    /// <summary>
    /// Takes the field's message out of the layout while the field shows none, so that an empty message keeps no line (Issue
    /// #2410), as a Fluent field hides its message's row.
    /// </summary>
    /// <param name="parts">The field's parts.</param>
    internal static void HideEmptyMessage(FieldParts parts)
    {
        if (parts is { Message: { } message, Showing: { } showing })
        {
            _ = Effect.Create(() => ThemeLayout.Show(message, showing.Get()));
        }
    }

    // The nodes stacked in a column: the label, the control, the message, and the help (design §13.1, "並べ方").
    private static Element Stacked(FieldParts parts)
    {
        HideEmptyMessage(parts);
        Span<Element> children = [default, default, default, default];
        int count = 0;
        if (parts.Label is { } label)
        {
            children[count++] = label;
        }

        children[count++] = parts.Control;
        if (parts.Message is { } message)
        {
            children[count++] = message;
        }

        if (parts.Help is { } help)
        {
            children[count++] = help;
        }

        return Column(children[..count]);
    }

    // The message shown: the first error a part reports, else the validation's error, else the app's message (design §13.1,
    // "見せる誤りの選び方").
    private Shown Show()
    {
        if (_context.Problems is { } problems)
        {
            foreach (IReadOnlySignal<string?> problem in problems)
            {
                if (problem.Get() is { } error)
                {
                    return new Shown(FieldMessageKind.Error, error);
                }
            }
        }

        if (_options.Validation?.Error.Get() is { } invalid)
        {
            return new Shown(FieldMessageKind.Error, invalid);
        }

        return _options.Message?.Get() is { Text: { } text } given ? new Shown(given.Kind, text) : default;
    }

    // Gives the node the states and the relations of the message shown: an error makes it invalid, which hands on its error message;
    // another message describes it before the help (design §13.1, "described-by の順").
    private void Relate(Shown shown)
    {
        if (!Tree.Nodes.IsAlive(Target))
        {
            return;
        }

        bool error = shown.Kind == FieldMessageKind.Error;
        _context.ShowError(error);
        SemanticsStates states = _options.Required ? SemanticsStates.Required : SemanticsStates.None;
        Tree.SetAddedAccessibilityStates(Target, error ? states | SemanticsStates.Invalid : states);
        if (_message.IsNone)
        {
            return;
        }

        bool describes = !error && shown.Text is not null;
        if (describes == _describes)
        {
            return;
        }

        _describes = describes;
        if (describes)
        {
            // The message goes before the help: the help is taken out and added again after it.
            if (!_help.IsNone)
            {
                Tree.RemoveAccessibilityRelation(Target, AccessibilityRelation.DescribedBy, _help);
            }

            Tree.AddAccessibilityRelation(Target, AccessibilityRelation.DescribedBy, _message);
            if (!_help.IsNone)
            {
                Tree.AddAccessibilityRelation(Target, AccessibilityRelation.DescribedBy, _help);
            }
        }
        else
        {
            Tree.RemoveAccessibilityRelation(Target, AccessibilityRelation.DescribedBy, _message);
        }
    }

    // When the validation runs by itself: its own timing, else its form's, else at sending.
    private ValidationTiming Timing => _options.Validation?.Timing ?? _form?.Timing ?? ValidationTiming.OnSubmit;

    // A change of the value runs the validation at each change, or after it found an error or the focus left (design §13.1, "いつ
    // 見せるか"; question 4 of the first implementation, https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7625860349).
    private void Changed()
    {
        if (_options.Validation is { } validation && (Timing == ValidationTiming.OnChange || validation.Touched))
        {
            _ = validation.Run();
        }
    }

    // The focus left a node inside the node the field relates to; it runs the validation when the focus is outside that node now. The
    // event's own nodes are not read: what counts is where the focus is when the handler runs, which is still inside the node when the
    // focus moved inside it and when only the window stopped being active (it keeps its focused node), the two cases that are not a
    // blur (PR #1231's question 2).
    private void Left(in FocusEvent e)
    {
        if (Timing != ValidationTiming.OnBlur || _options.Validation is not { } validation || Inside(Tree.WindowOfPart(Target).Focus.Focused))
        {
            return;
        }

        _ = validation.Run();
        validation.Touched = true;
    }

    // Outside a form, a field of one line inside the field that sends its text runs the validation first (design §13.1, "`Form` の外の
    // `Field`"; question 3 of the first implementation).
    private void Submitted() => _ = _options.Validation?.Run();

    private bool Inside(NodeHandle node)
    {
        for (NodeHandle at = node; !at.IsNone && Tree.Nodes.IsAlive(at); at = Tree.Nodes.GetRef(at).Parent)
        {
            if (at == Target)
            {
                return true;
            }
        }

        return false;
    }

    // A message: its kind, and its text, null for none. Not a record, whose text would keep PrintMembers in every app (design §0.1,
    // "record の文字").
    private readonly struct Shown(FieldMessageKind kind, string? text) : IEquatable<Shown>
    {
        public FieldMessageKind Kind { get; } = kind;

        public string? Text { get; } = text;

        public bool Equals(Shown other) => Kind == other.Kind && string.Equals(Text, other.Text, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is Shown other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Kind, Text);
    }
}
