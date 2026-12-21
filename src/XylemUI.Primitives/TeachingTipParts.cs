using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The parts of a teaching tip that its <see cref="TeachingTipOptions.Panel"/> lays out (design §13.1, "The status and notification
/// group", "TeachingTip"): the app's content and the close button the teaching tip made, which the panel places and paints.
/// </summary>
/// <param name="Content">The app's content, made each time the teaching tip opens.</param>
/// <param name="CloseButton">The close button, an empty button named Close in the window's language, which the panel gives its
/// glyph; <see langword="null"/> while light dismiss is on, when the teaching tip has none.</param>
public readonly record struct TeachingTipParts(Element Content, Element? CloseButton)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TeachingTipParts";
        }

        var text = RecordText.Begin("TeachingTipParts");
        return RecordText.End(text, PrintMembers(text));
    }
}
