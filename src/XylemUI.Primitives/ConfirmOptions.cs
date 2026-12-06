using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The texts of the buttons of <see cref="DialogHost.ConfirmAsync"/>, and whether what it confirms destroys something.
/// </summary>
public sealed record ConfirmOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ConfirmOptions";
        }

        var text = RecordText.Begin("ConfirmOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the text of the button that confirms; <see langword="null"/> for the primitives' "OK" in the window's locale. A verb
    /// that says what it does, as "Remove", is clearer.
    /// </summary>
    public string? ConfirmLabel { get; init; }

    /// <summary>
    /// Gets the text of the cancel button; <see langword="null"/> for the primitives' "Cancel" in the window's locale.
    /// </summary>
    public string? CancelLabel { get; init; }

    /// <summary>
    /// Gets a value indicating whether what is confirmed destroys something: the cancel button takes the first focus (design §13.1,
    /// "The first focus"), and a theme paints the button that confirms apart.
    /// </summary>
    public bool IsDestructive { get; init; }

    /// <summary>
    /// Gets the backdrop, the motions, the margin, and the backdrop's press of this dialog (design §13.1, "The dialog and flyout
    /// group", PR #1107's question 8); <see langword="null"/> for those of <see cref="DialogPresenter.Dialog"/>. Its
    /// <see cref="DialogOptions.Kind"/> is not read: the dialog's own kind holds.
    /// </summary>
    public DialogOptions? Dialog { get; init; }
}
