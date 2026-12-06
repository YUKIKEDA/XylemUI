using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A dialog <see cref="DialogHost.ShowAsync{T}"/> opens (design §13.1, "The dialog and flyout group", "API"): its title, its
/// buttons, and what it shows between them.
/// </summary>
/// <typeparam name="T">The type of the value it ends with.</typeparam>
/// <param name="Title">The title, which names the dialog.</param>
/// <param name="Buttons">The buttons, as <see cref="Primitive.DialogButtons{T}"/> takes them.</param>
public sealed record DialogRequest<T>(string Title, IReadOnlyList<DialogButton<T>> Buttons)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DialogRequest";
        }

        var text = RecordText.Begin("DialogRequest");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the message under the title, which describes the dialog; <see langword="null"/> for none.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// Gets what makes the content shown under the message, each time the dialog opens; <see langword="null"/> for none.
    /// </summary>
    public Func<Element>? Content { get; init; }

    /// <summary>
    /// Gets what the dialog is to assistive technology; a dialog by default.
    /// </summary>
    public DialogKind Kind { get; init; } = DialogKind.Dialog;

    /// <summary>
    /// Gets the value a dialog with no cancel button ends with when it is closed by other means: its owner's scope disposed, or the
    /// token cancelled; <see langword="default"/> by default. A dialog with a cancel button ends with that button's value then.
    /// </summary>
    public T DismissValue { get; init; } = default!;

    /// <summary>
    /// Gets the backdrop, the motions, the margin, and the backdrop's press of this dialog (design §13.1, "The dialog and flyout
    /// group", PR #1107's question 8); <see langword="null"/> for those of <see cref="DialogPresenter.Dialog"/>. Its
    /// <see cref="DialogOptions.Kind"/> is not read: the dialog's own kind holds.
    /// </summary>
    public DialogOptions? Dialog { get; init; }
}
