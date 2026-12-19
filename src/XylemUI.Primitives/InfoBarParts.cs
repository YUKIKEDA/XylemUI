using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The parts of an info bar that its <see cref="InfoBarOptions.Panel"/> lays out (design §13.1, "The status and notification group",
/// "InfoBar"): the info bar made them and named them for assistive technology, and the panel places and paints them.
/// </summary>
/// <param name="Title">The text of the title.</param>
/// <param name="Message">The text of the message; <see langword="null"/> for none.</param>
/// <param name="Action">The action; <see langword="null"/> for none.</param>
/// <param name="CloseButton">The close button, an empty button named Close in the window's language, which the panel gives its
/// glyph; <see langword="null"/> when the info bar cannot be closed.</param>
/// <param name="Severity">The severity, which chooses the color and the icon.</param>
public readonly record struct InfoBarParts(Element Title, Element? Message, Element? Action, Element? CloseButton, InfoSeverity Severity)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InfoBarParts";
        }

        var text = RecordText.Begin("InfoBarParts");
        return RecordText.End(text, PrintMembers(text));
    }
}
