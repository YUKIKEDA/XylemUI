using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text a <see cref="DialogHost.PromptAsync"/> starts with, the rule that checks the text, and the texts of its buttons
/// (design §13.1, "The dialog and flyout group", "The dialog that asks for a value").
/// </summary>
public sealed record PromptOptions
{
    private readonly string _initialText = string.Empty;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "PromptOptions";
        }

        var text = RecordText.Begin("PromptOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text of the field when the dialog opens, which the field selects as it takes the focus; empty by default.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string InitialText
    {
        get => _initialText;
        init => _initialText = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Gets the rule that checks the text when the button that confirms, or Enter, is pressed: <see langword="null"/> from it accepts
    /// the text, and a text is the error the field shows, which keeps the dialog open; after an error, the rule runs again at each
    /// change of the text (the rule of a field's validation, design §13.1, "検証の手助け"). <see langword="null"/> accepts any text.
    /// </summary>
    public Func<string, string?>? Validate { get; init; }

    /// <summary>
    /// Gets the text of the button that confirms; <see langword="null"/> for the primitives' "OK" in the window's locale.
    /// </summary>
    public string? ConfirmLabel { get; init; }

    /// <summary>
    /// Gets the text of the cancel button; <see langword="null"/> for the primitives' "Cancel" in the window's locale.
    /// </summary>
    public string? CancelLabel { get; init; }

    /// <summary>
    /// Gets the backdrop, the motions, the margin, and the backdrop's press of this dialog (design §13.1, "The dialog and flyout
    /// group", PR #1107's question 8); <see langword="null"/> for those of <see cref="DialogPresenter.Dialog"/>. Its
    /// <see cref="DialogOptions.Kind"/> is not read: the dialog's own kind holds.
    /// </summary>
    public DialogOptions? Dialog { get; init; }
}
