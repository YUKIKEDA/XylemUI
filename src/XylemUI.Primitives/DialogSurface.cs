using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The parts of an awaited dialog that a <see cref="DialogPresenter"/> lays out (design §13.1, "The dialog and flyout group").
/// </summary>
/// <param name="Title">The title's text node; <see langword="null"/> for none.</param>
/// <param name="Message">The message's text node; <see langword="null"/> for none.</param>
/// <param name="Content">The content the request made; <see langword="null"/> for none.</param>
/// <param name="Buttons">The row of buttons, made with <see cref="DialogPresenter.Button"/>.</param>
/// <param name="Kind">What the dialog is to assistive technology.</param>
public readonly record struct DialogSurface(Element? Title, Element? Message, Element? Content, Element Buttons, DialogKind Kind)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DialogSurface";
        }

        var text = RecordText.Begin("DialogSurface");
        return RecordText.End(text, PrintMembers(text));
    }
}
