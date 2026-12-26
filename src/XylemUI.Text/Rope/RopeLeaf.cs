namespace XylemUI.Text;

/// <summary>
/// A chunk of the text of a <see cref="TextBuffer"/>. Its edges are never inside a CR LF or a surrogate pair.
/// </summary>
/// <param name="text">The chunk, which the leaf owns.</param>
internal sealed class RopeLeaf(char[] text) : RopeNode(text.Length, CountBreaks(text), 0)
{
    private readonly char[] _text = text;

    /// <summary>
    /// Gets the leaf of an empty text. No other leaf is empty.
    /// </summary>
    public static RopeLeaf Empty { get; } = new([]);

    /// <summary>
    /// Gets the chunk.
    /// </summary>
    public ReadOnlySpan<char> Text => _text;

    /// <summary>
    /// Counts the line ends of a text: each LF, each CR, and each CR LF once.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of line ends.</returns>
    public static int CountBreaks(ReadOnlySpan<char> text)
    {
        int breaks = text.Count('\n');
        int returns = text.Count('\r');
        return returns == 0 ? breaks : breaks + returns - text.Count("\r\n");
    }
}
