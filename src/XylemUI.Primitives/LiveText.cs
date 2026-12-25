namespace XylemUI.Primitives;

/// <summary>
/// The texts that a part shows only for a time and that assistive technology reads as they appear (design §4.4.1, the live regions).
/// </summary>
internal static class LiveText
{
    private static readonly AccessibilityInfo Read = new() { Live = SemanticsLive.Polite };

    /// <summary>
    /// Makes a text that is read, without cutting other speech, when it comes into the accessibility tree and when its words change;
    /// while it stays with the same words, nothing is read again. The setting is on the text's own node, whose role is Text: on a
    /// node with no role it would never reach the tree.
    /// </summary>
    /// <param name="content">Makes the words.</param>
    /// <returns>The text.</returns>
    public static Element Polite(Func<string> content)
    {
        Element text = Elements.Text(content);
        text.Tree!.SetPartAccessibility(text.Node, Read);
        return text;
    }
}
