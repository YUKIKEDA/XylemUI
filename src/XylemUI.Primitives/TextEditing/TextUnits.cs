using XylemUI.Text.Unicode;

namespace XylemUI.Primitives;

/// <summary>
/// The units a double and a triple click select in a text (design §4.9 and §4.10, "Pointer"): the word around a position, by
/// UAX #29's word boundaries, and the paragraph around it, between hard line breaks.
/// </summary>
internal static class TextUnits
{
    /// <summary>
    /// Returns the word around a position: the word boundaries on either side.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="offset">The position.</param>
    /// <returns>The word, from its start to its end; 0 to 0 in an empty text.</returns>
    public static TextSelection WordAt(ReadOnlySpan<char> text, int offset)
    {
        if (text.IsEmpty)
        {
            return default;
        }

        int at = Math.Clamp(offset, 0, text.Length - 1);
        int start = 0;
        var run = default(WordRun);
        for (int position = 0; position < text.Length; )
        {
            int end = Words.NextBoundary(text, position, ref run);
            if (at < end)
            {
                return new TextSelection(start, end);
            }

            start = position = end;
        }

        return new TextSelection(start, text.Length);
    }

    /// <summary>
    /// Returns where a move by word forward ends: the end of the next word of UAX #29 that is not spaces and punctuation alone
    /// (Flutter's <c>moveByWordBoundary</c>, <c>text_painter.dart</c> lines 228 to 268).
    /// </summary>
    /// <param name="text">The text, from a word boundary.</param>
    /// <param name="offset">Where the move starts.</param>
    /// <returns>The position; -1 when the text has no such word after the offset.</returns>
    public static int NextWord(ReadOnlySpan<char> text, int offset)
    {
        // From the boundary at or before the offset: NextBoundary starts at a boundary, and the words before it end before the offset,
        // so a held Control+Right reads each word about once (Issue #2061).
        var run = default(WordRun);
        for (int start = Words.AtOrBefore(text, offset); start < text.Length; )
        {
            int end = Words.NextBoundary(text, start, ref run);
            if (end > offset && !Words.IsSpaceOrPunctuation(text[start..end]))
            {
                return end;
            }

            start = end;
        }

        return -1;
    }

    /// <summary>
    /// Returns where a move by word backward ends: the start of the word before, as <see cref="NextWord"/> finds its end.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="offset">Where the move starts.</param>
    /// <returns>The position; -1 when the text has no such word before the offset.</returns>
    public static int PreviousWord(ReadOnlySpan<char> text, int offset)
    {
        for (int end = offset; end > 0; )
        {
            int start = Words.PreviousBoundary(text, end);
            if (!Words.IsSpaceOrPunctuation(text[start..end]))
            {
                return start;
            }

            end = start;
        }

        return -1;
    }

    /// <summary>
    /// Returns the paragraph around a position: from the line break before it to the one after it, the breaks left out.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="offset">The position.</param>
    /// <returns>The paragraph, from its start to its end.</returns>
    public static TextSelection ParagraphAt(ReadOnlySpan<char> text, int offset)
    {
        int at = Math.Clamp(offset, 0, text.Length);
        int start = at > 0 ? text[..at].LastIndexOf('\n') + 1 : 0;
        int end = text[at..].IndexOf('\n');
        return new TextSelection(start, end < 0 ? text.Length : at + end);
    }
}
