using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a field holds besides its label and its control (design §13.1, "文字の入力の組", "フォームの枠").
/// </summary>
public sealed record FieldOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FieldOptions";
        }

        var text = RecordText.Begin("FieldOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the help text below the control, which describes it after the message (design §13.1, "described-by の順");
    /// <see langword="null"/> for none.
    /// </summary>
    public Element? Help { get; init; }

    /// <summary>
    /// Gets the app's message: a warning, a success, or a message of no kind shows when the field has no error; an error shows after
    /// the parts' errors and the validation's error (design §13.1, "見せる誤りの選び方"). <see langword="null"/> for none.
    /// </summary>
    public IReadOnlySignal<FieldMessage?>? Message { get; init; }

    /// <summary>
    /// Gets the validation of the field's value, which the field registers with the nearest <see cref="Primitive.Form"/>;
    /// <see langword="null"/> for none. One validation is given to one field at a time.
    /// </summary>
    public FieldValidation? Validation { get; init; }

    /// <summary>
    /// Gets a value indicating whether the field needs a value: the node the field relates to is
    /// <see cref="SemanticsStates.Required"/>, the validation finds an empty value an error without its rule, and the parts that check
    /// for an empty value themselves read it from <see cref="FieldContext.Required"/>.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Gets the function that lays out the field's parts (design §13.1, "並べ方"); <see langword="null"/> stacks the label, the control,
    /// the message, and the help in a column. The parts carry their relations to assistive technology already.
    /// </summary>
    public Func<FieldParts, Element>? Layout { get; init; }
}
