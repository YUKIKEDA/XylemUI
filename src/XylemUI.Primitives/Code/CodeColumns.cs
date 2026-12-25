using XylemUI.Text.Unicode;

namespace XylemUI.Primitives;

/// <summary>
/// The columns of code, which its tab stops are counted in (design §13.1, "文書とコードの表示", "コードの欄").
/// </summary>
internal static class CodeColumns
{
    /// <summary>
    /// Returns the columns the character at a position takes: up to the next stop for a tab, two for a wide character, none for one that
    /// joins the character before it, and one for any other.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The position.</param>
    /// <param name="column">The column it is at.</param>
    /// <param name="tabSize">The columns from one tab stop to the next.</param>
    /// <param name="length">The character's length: 2 for a surrogate pair.</param>
    /// <returns>The columns.</returns>
    public static int WidthAt(ReadOnlySpan<char> text, int index, int column, int tabSize, out int length)
    {
        char c = text[index];
        if (c < 0x300)
        {
            length = 1;
            return c == '\t' ? tabSize - (column % tabSize) : 1;
        }

        int codePoint = UnicodeData.CodePointAt(text, index, out length);
        uint properties = UnicodeData.Properties(codePoint);
        if (UnicodeData.Grapheme(properties) is GraphemeClusterBreak.Extend or GraphemeClusterBreak.ZWJ or GraphemeClusterBreak.SpacingMark)
        {
            return 0;
        }

        // The property holds the halfwidth forms too, which take one.
        return UnicodeData.IsEastAsian(properties) && codePoint is not ((>= 0xFF61 and <= 0xFFDC) or (>= 0xFFE8 and <= 0xFFEE)) ? 2 : 1;
    }
}
