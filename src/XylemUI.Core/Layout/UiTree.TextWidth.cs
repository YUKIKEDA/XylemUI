using XylemUI.Text;

namespace XylemUI;

/// <content>
/// The width of a text that is no node, for a part whose width follows texts it has not made (design §13.1, "多段の Select
/// （Cascader）").
/// </content>
internal sealed partial class UiTree
{
    // The one leaf the texts are measured in: its text and caches are written again for each text, and their arrays are reused.
    private TextLeaf? _measured;

    /// <summary>
    /// Gets a value indicating whether the leaf <see cref="TextWidth"/> measures in holds a shaped text: tests check that it keeps
    /// nothing of the texts.
    /// </summary>
    internal bool MeasuringLeafHoldsAResult => _measured?.Shaped?.Valid ?? false;

    /// <summary>
    /// Returns the width of a text on one line, as a text leaf made here under a node takes at its max-content width: the same
    /// style the node gives its leaves, the language given, the same shaping, font fallback, and rounding
    /// (design §3.2, "Text leaves"). It keeps nothing of the text, draws nothing, and, once its arrays have grown, allocates
    /// nothing; a new language, font, or style is read on each call.
    /// </summary>
    /// <param name="parent">The node whose text style the text takes.</param>
    /// <param name="text">The text.</param>
    /// <param name="language">The text's language, which chooses its fonts (design §4.5): a leaf takes its locale's.</param>
    /// <returns>The width, in logical pixels; 0 for an empty text.</returns>
    /// <exception cref="InvalidOperationException">The tree has no <see cref="TextContext"/>.</exception>
    [UiThreadOnly]
    internal float TextWidth(NodeHandle parent, ReadOnlySpan<char> text, TextLanguage language)
    {
        TextContext context = Text ?? throw new InvalidOperationException("The UI tree has no text context, so it cannot measure a text.");
        TextLeaf leaf = _measured ??= new TextLeaf(Elements.DefaultTextStyle(language));
        TextStyleKey key = TextStyleGivenBy(parent).Resolve(TextStyleKey.Of(Elements.DefaultTextStyle(language)), TextStyleFields.None, float.NaN);
        _ = leaf.SetStyle(key);
        _ = leaf.SetContent(text);
        float width = LayoutEngine.MaxContentWidth(context, leaf);

        // The results go, and their arrays stay for the next text.
        leaf.DropCaches();
        return width;
    }
}
