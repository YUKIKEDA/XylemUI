using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The order and the look of a dialog's buttons (design §13.1, "The dialog and flyout group", "The button row").
/// </summary>
public sealed record DialogButtonsOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DialogButtonsOptions";
        }

        var text = RecordText.Begin("DialogButtonsOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the order of the buttons by their kinds; the order of the OS the app runs on by default.
    /// </summary>
    public DialogButtonOrder Order { get; init; } = DialogButtonOrder.Platform;

    /// <summary>
    /// Gets what makes each button from what it looks like and what a press runs; <see langword="null"/> makes
    /// <see cref="Primitive.Button(string, Action)"/>. The first node of the element made that takes the focus is the button's node,
    /// which the first focus and Enter look for: return a <see cref="Primitive.Button(Element, Action)"/>, or an element that only
    /// wraps one.
    /// </summary>
    public Func<DialogButtonLook, Action, Element>? Button { get; init; }
}
