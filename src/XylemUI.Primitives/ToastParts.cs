using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The parts of a toast that its <see cref="ToastHostOptions.Panel"/> lays out (design §13.1, "The status and notification group",
/// "Toast"): the toast made them and named them for assistive technology, and the panel places and paints them.
/// </summary>
/// <param name="Title">The text of the title.</param>
/// <param name="Message">The text of the message; <see langword="null"/> for none.</param>
/// <param name="Action">The button of the action, which closes the toast and runs it; <see langword="null"/> for none.</param>
/// <param name="CloseButton">The close button, an empty button named Close in the window's language, which the panel gives its
/// glyph.</param>
/// <param name="Severity">The severity, which chooses the color and the icon.</param>
public readonly record struct ToastParts(Element Title, Element? Message, Element? Action, Element CloseButton, InfoSeverity Severity)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ToastParts";
        }

        var text = RecordText.Begin("ToastParts");
        return RecordText.End(text, PrintMembers(text));
    }
}
