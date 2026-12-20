namespace XylemUI.Primitives;

/// <summary>
/// The parts of a field that its <see cref="FieldOptions.Layout"/> lays out (design §13.1, "`Layout` に渡す形"): the field made them
/// and related them to assistive technology, and the layout places and wraps them.
/// </summary>
public readonly struct FieldParts
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FieldParts"/> struct.
    /// </summary>
    /// <param name="label">The label, or <see langword="null"/>.</param>
    /// <param name="control">The control.</param>
    /// <param name="message">The node of the message, or <see langword="null"/>.</param>
    /// <param name="help">The help, or <see langword="null"/>.</param>
    /// <param name="messageKind">The kind of the message shown.</param>
    /// <param name="required">Whether the field needs a value.</param>
    internal FieldParts(
        Element? label,
        Element control,
        Element? message,
        Element? help,
        IReadOnlySignal<FieldMessageKind> messageKind,
        bool required
    )
    {
        Label = label;
        Control = control;
        Message = message;
        Help = help;
        MessageKind = messageKind;
        Required = required;
    }

    /// <summary>
    /// Gets the label; <see langword="null"/> for a field made with no label.
    /// </summary>
    public Element? Label { get; }

    /// <summary>
    /// Gets the control the field wraps.
    /// </summary>
    public Element Control { get; }

    /// <summary>
    /// Gets the node of the message, a text that assistive technology reads politely when it changes (design §13.1, "読み上げ");
    /// <see langword="null"/> for a field that can show no message: one with no validation, no message of the app, and no part that
    /// reports its errors.
    /// </summary>
    public Element? Message { get; }

    /// <summary>
    /// Gets the help; <see langword="null"/> for none.
    /// </summary>
    public Element? Help { get; }

    /// <summary>
    /// Gets the kind of the message the field shows now, chosen in the order of design §13.1, "見せる誤りの選び方";
    /// <see cref="FieldMessageKind.None"/> while it shows none or one of no kind.
    /// </summary>
    public IReadOnlySignal<FieldMessageKind> MessageKind { get; }

    /// <summary>
    /// Gets a value indicating whether the field needs a value (<see cref="FieldOptions.Required"/>).
    /// </summary>
    public bool Required { get; }

    /// <summary>
    /// Gets whether the field shows a message now, which a theme's layout reads to hide the message's row while it is empty;
    /// <see langword="null"/> when <see cref="Message"/> is.
    /// </summary>
    internal IReadOnlySignal<bool>? Showing { get; init; }
}
