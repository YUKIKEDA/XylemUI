using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The message, the cancel button's text, and the dialog's options of <see cref="DialogHost.ProgressAsync"/> (design §13.1, "The
/// status and notification group", "The progress dialog").
/// </summary>
public sealed record ProgressDialogOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ProgressDialogOptions";
        }

        var text = RecordText.Begin("ProgressDialogOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the message under the title, which describes the work; <see langword="null"/> for none.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// Gets the text of the cancel button; <see langword="null"/> for the primitives' "Cancel" in the window's locale.
    /// </summary>
    public string? CancelLabel { get; init; }

    /// <summary>
    /// Gets the backdrop, the motions, and the margin of this dialog (design §13.1, "The dialog and flyout group", PR #1107's
    /// question 8); <see langword="null"/> for those of <see cref="DialogPresenter.Dialog"/>. Its <see cref="DialogOptions.Kind"/>
    /// is not read, and its <see cref="DialogOptions.DismissOnBackdropPress"/> closes nothing: the dialog closes only when the work
    /// ends.
    /// </summary>
    public DialogOptions? Dialog { get; init; }
}
