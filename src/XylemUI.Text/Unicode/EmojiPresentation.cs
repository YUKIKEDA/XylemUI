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

    // The first and the last character below U+10000 whose default is the emoji, in Unicode 18.0 (EmojiPresentationTests).
    private const char FirstSymbol = '\u231A';
    private const char LastSymbol = '\u2B55';

    // The high surrogates of U+1F000 to U+1FBFF.
    private const char FirstSurrogate = '\uD83C';
    private const char LastSurrogate = '\uD83E';

    // The characters that one pair of searches reads (IndexOfMark).
    private const int Block = 256;

    // The ranges the two searches look for. SearchValues, and not IndexOfAnyInRange: that one allocated 96 bytes a call when the code
    // around it is not optimized, as in a Debug build.
    private static readonly SearchValues<char> Symbols = Range(FirstSymbol, LastSymbol);
    private static readonly SearchValues<char> SurrogatesToSelectors = Range(FirstSurrogate, EmojiSelector);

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
            int mark = IndexOfMark(text[at..end]);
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

    /// <summary>
    /// Returns the search for a range of characters, which the runtime makes a vectorized compare of the range.
    /// </summary>
    /// <param name="first">The first character of the range.</param>
    /// <param name="last">The last character of the range.</param>
    /// <returns>The search.</returns>
    internal static SearchValues<char> Range(char first, char last)
    {
        var characters = new char[last - first + 1];
        for (int i = 0; i < characters.Length; i++)
        {
            characters[i] = (char)(first + i);
        }

        return SearchValues.Create(characters);
    }

    // The first mark: a code unit that every emoji sequence has one of. The marks are U+FE0F, the characters below U+10000 whose default
    // is the emoji, and the high surrogates of the ones above, which are U+1F004 to U+1FAFF. Two searches for a range, which the runtime
    // does with the widest vectors of the CPU, pass over Latin and Japanese; only what they stop at is looked up. They go by blocks, so
    // that the search again after a mark that starts no emoji does not read the whole rest of a long text again.
    private static int IndexOfMark(ReadOnlySpan<char> text)
    {
        for (int at = 0; at < text.Length; at += Block)
        {
            ReadOnlySpan<char> block = text[at..Math.Min(at + Block, text.Length)];
            int symbol = IndexOfSymbol(block);
            int other = IndexOfSurrogateOrSelector(symbol < 0 ? block : block[..symbol]);
            if (other >= 0 || symbol >= 0)
            {
                return at + (other >= 0 ? other : symbol);
            }
        }

        return -1;
    }

    // The first character below U+10000 whose default is the emoji. Others lie between them, as U+25A0 and U+2460.
    private static int IndexOfSymbol(ReadOnlySpan<char> text)
    {
        int at = 0;
        while (true)
        {
            int next = text[at..].IndexOfAny(Symbols);
            if (next < 0)
            {
                return -1;
            }

            at += next;
            if (UnicodeData.IsEmojiPresentation(UnicodeData.Properties(text[at])))
            {
                return at;
            }

            at++;
        }
    }

    // The first U+FE0F or high surrogate of an emoji. Between them lie the low surrogates, the private use area, and few letters.
    private static int IndexOfSurrogateOrSelector(ReadOnlySpan<char> text)
    {
        int at = 0;
        while (true)
        {
            int next = text[at..].IndexOfAny(SurrogatesToSelectors);
            if (next < 0)
            {
                return -1;
            }

            at += next;
            if (text[at] is <= LastSurrogate or EmojiSelector)
            {
                return at;
            }

            at++;
        }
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
}
