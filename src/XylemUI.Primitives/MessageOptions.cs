using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The text of the button of <see cref="DialogHost.MessageAsync"/>.
/// </summary>
public sealed record MessageOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "MessageOptions";
        }

        var text = RecordText.Begin("MessageOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text of the button that closes the message; <see langword="null"/> for the primitives' "OK" in the window's locale.
    /// </summary>
    public string? CloseLabel { get; init; }

    /// <summary>
    /// Gets the backdrop, the motions, the margin, and the backdrop's press of this dialog (design §13.1, "The dialog and flyout
    /// group", PR #1107's question 8); <see langword="null"/> for those of <see cref="DialogPresenter.Dialog"/>. Its
    /// <see cref="DialogOptions.Kind"/> is not read: the dialog's own kind holds.
    /// </summary>
    public DialogOptions? Dialog { get; init; }
}
