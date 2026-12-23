using System.Buffers;

namespace XylemUI.Text.Unicode;

/// <summary>
/// Finds the characters of a text that are drawn as emoji (UTS #51, "Presentation style"; design §4.5, "The font of an emoji"), which
/// a font provider looks for in the OS's emoji font first: a character whose default is the emoji, one that U+FE0F follows, one that a
/// skin tone follows, a keycap (<c>1</c>, U+FE0F, and U+20E3), and a flag. A character that U+FE0E follows, and one whose default is
/// the text with nothing after it, is text.
/// </summary>
internal static class EmojiPresentation
{
    private const char TextSelector = '\uFE0E';
    private const char EmojiSelector = '\uFE0F';
    private const char Keycap = '\u20E3';

    // The code units that every emoji sequence has one of: U+FE0F, the characters below U+10000 whose default is the emoji, and the
    // high surrogates of the ones above, which are U+1F004 to U+1FAFF. A search for them passes over other text many units at a time.
    private static readonly SearchValues<char> Marks = SearchValues.Create(FindMarks());

    /// <summary>
    /// Returns whether an emoji starts at a position of the text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The position, inside the text and at the start of a character.</param>
    /// <returns><see langword="true"/> when the character there is drawn as an emoji.</returns>
    public static bool StartsAt(ReadOnlySpan<char> text, int index)
    {
        int codePoint = UnicodeData.CodePointAt(text, index, out int length);
        int next = index + length;
        if (next < text.Length)
        {
            char after = text[next];
            if (after == TextSelector)
            {
                return false;
            }

            if (after == EmojiSelector && codePoint < 0x80)
            {
                return next + 1 < text.Length && text[next + 1] == Keycap && codePoint is '#' or '*' or (>= '0' and <= '9');
            }

            if (after == EmojiSelector || IsSkinTone(text, next))
            {
                return UnicodeData.IsPictographic(UnicodeData.Properties(codePoint));
            }
        }

        return codePoint >= 0x80 && UnicodeData.IsEmojiPresentation(UnicodeData.Properties(codePoint));
    }

    /// <summary>
    /// Returns whether the character at a position is an emoji by its default, not because of what follows it.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The position, inside the text and at the start of a character.</param>
    /// <returns><see langword="true"/> for a character with Emoji_Presentation.</returns>
    public static bool IsDefault(ReadOnlySpan<char> text, int index) =>
        UnicodeData.IsEmojiPresentation(UnicodeData.Properties(UnicodeData.CodePointAt(text, index, out _)));

    /// <summary>
    /// Returns where the first emoji of a range of the text starts. An emoji starts at a grapheme cluster's start: a character that a
    /// ZWJ joins to the one before it belongs to that one's cluster, which one font draws.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The range's start, at the start of a character.</param>
    /// <param name="end">The range's end.</param>
    /// <returns>The position, or <paramref name="end"/> when the range has none.</returns>
    public static int Find(ReadOnlySpan<char> text, int start, int end)
    {
        int at = start;
        while (at < end)
        {
            int mark = text[at..end].IndexOfAny(Marks);
            if (mark < 0)
            {
                // The mark may stand right after the range: a selector or a skin tone that makes an emoji of the last character.
                break;
            }

            mark += at;
            int before = CharacterBefore(text, start, mark);
            if (before >= 0 && StartsClusterAt(text, before))
            {
                return before;
            }

            if (StartsClusterAt(text, mark))
            {
                return mark;
            }

            at = mark + 1;
        }

        int last = end < text.Length ? CharacterBefore(text, start, end) : -1;
        return last >= 0 && StartsClusterAt(text, last) ? last : end;
    }

    /// <summary>
    /// Returns where the emoji that start at a position end: after the last of the emoji that follow one another there.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The position, where an emoji starts (<see cref="StartsAt"/>).</param>
    /// <returns>The end.</returns>
    public static int EndOfRun(ReadOnlySpan<char> text, int start)
    {
        int at = start;
        while (at < text.Length && (at == start || StartsAt(text, at)))
        {
            _ = UnicodeData.CodePointAt(text, at, out int length);
            at += length;
            while (at < text.Length && !Graphemes.IsBoundary(text, at))
            {
                _ = UnicodeData.CodePointAt(text, at, out length);
                at += length;
            }
        }

        return at;
    }

    // The boundary is looked at last, for the few characters that would start an emoji.
    private static bool StartsClusterAt(ReadOnlySpan<char> text, int index) => StartsAt(text, index) && Graphemes.IsBoundary(text, index);

    private static bool IsSkinTone(ReadOnlySpan<char> text, int index) =>
        text[index] == '\uD83C' && index + 1 < text.Length && text[index + 1] is >= '\uDFFB' and <= '\uDFFF';

    // The start of the character before a position, or -1 when the range starts there.
    private static int CharacterBefore(ReadOnlySpan<char> text, int start, int index)
    {
        if (index - 2 >= start && char.IsLowSurrogate(text[index - 1]) && char.IsHighSurrogate(text[index - 2]))
        {
            return index - 2;
        }

        return index - 1 >= start ? index - 1 : -1;
    }

    private static char[] FindMarks()
    {
        var marks = new List<char> { EmojiSelector, '\uD83C', '\uD83D', '\uD83E' };

        // The first and the last of them below U+10000 are U+231A and U+2B55 in Unicode 18.0; the blocks of symbols end at U+3300.
        for (int c = 0x2000; c < 0x3300; c++)
        {
            if (UnicodeData.IsEmojiPresentation(UnicodeData.Properties(c)))
            {
                marks.Add((char)c);
            }
        }

        return [.. marks];
    }
}
