using System.Buffers;

namespace XylemUI.Text.Unicode;

/// <summary>
/// The languages whose words a built-in dictionary finds (design §4.15, row T26): each is the characters of one script whose line
/// break class is SA, as ICU4C's dictionary engines take them (<c>dictbe.cpp</c>, release-79.1).
/// </summary>
internal enum WordDictionary : byte
{
    /// <summary>No dictionary: the character is not one that a dictionary reads.</summary>
    None,

    /// <summary>Thai.</summary>
    Thai,

    /// <summary>Lao.</summary>
    Lao,

    /// <summary>Khmer.</summary>
    Khmer,

    /// <summary>Burmese (the Myanmar script).</summary>
    Burmese,
}

/// <summary>
/// The word dictionaries of Thai, Lao, Khmer, and Burmese, made by tools/UnicodeTableGen from ICU4C's word lists into one minimized
/// automaton each (design §4.15, "辞書の表"; the layout is the one of the tool's Dafsa). Every character the dictionaries read is in
/// the Basic Multilingual Plane, so a length in code units is one in code points.
/// </summary>
internal static partial class WordDictionaries
{
    /// <summary>
    /// The most words that <see cref="Matches(WordDictionary, ReadOnlySpan{char}, Span{int}, out int)"/> returns at one position, as ICU4C's POSSIBLE_WORD_LIST_MAX.
    /// </summary>
    public const int MaxMatches = 20;

    /// <summary>
    /// Gets the characters that a dictionary reads (<see cref="Of"/> is not <see cref="WordDictionary.None"/>), to find the first in a
    /// text at once.
    /// </summary>
    public static SearchValues<char> Characters { get; } = MakeCharacters();

    /// <summary>
    /// Returns the dictionary that reads a character: that of its script when its line break class is SA.
    /// </summary>
    /// <param name="c">The character.</param>
    /// <returns>The dictionary, or <see cref="WordDictionary.None"/>.</returns>
    public static WordDictionary Of(char c)
    {
        if (c < 0x0E00)
        {
            return WordDictionary.None;
        }

        if (In(ThaiCharacters, c))
        {
            return WordDictionary.Thai;
        }

        if (In(LaoCharacters, c))
        {
            return WordDictionary.Lao;
        }

        if (In(KhmerCharacters, c))
        {
            return WordDictionary.Khmer;
        }

        return In(BurmeseCharacters, c) ? WordDictionary.Burmese : WordDictionary.None;
    }

    /// <summary>
    /// Gets a value indicating whether a character of a dictionary's script is a mark (general category M), before which the
    /// dictionary never ends a word; U+0020 is one too, as in ICU4C.
    /// </summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="c">The character.</param>
    /// <returns>Whether it is a mark.</returns>
    public static bool IsMark(WordDictionary dictionary, char c) =>
        c == ' '
        || dictionary switch
        {
            WordDictionary.Thai => In(ThaiMarks, c),
            WordDictionary.Lao => In(LaoMarks, c),
            WordDictionary.Khmer => In(KhmerMarks, c),
            WordDictionary.Burmese => In(BurmeseMarks, c),
            _ => false,
        };

    /// <summary>
    /// Finds the words of a dictionary that start a text, as ICU4C's <c>BytesDictionaryMatcher::matches</c>: it reads a character at
    /// a time while a word may go on, and returns the lengths of the words it met on the way, shortest first.
    /// </summary>
    /// <param name="dictionary">The dictionary; not <see cref="WordDictionary.None"/>.</param>
    /// <param name="text">The text from the position, of at least one character; no more than <paramref name="lengths"/>.Length
    /// words are written.</param>
    /// <param name="lengths">Where the lengths go.</param>
    /// <param name="prefix">The characters read: the longest that starts a word, and one more when the text goes on and the
    /// dictionary has no word that way.</param>
    /// <returns>The number of words.</returns>
    public static int Matches(WordDictionary dictionary, ReadOnlySpan<char> text, Span<int> lengths, out int prefix) =>
        dictionary switch
        {
            WordDictionary.Thai => Matches(ThaiAutomaton, ThaiLetters, ThaiOffset, ThaiZwnj, ThaiZwj, text, lengths, out prefix),
            WordDictionary.Lao => Matches(LaoAutomaton, LaoLetters, LaoOffset, LaoZwnj, LaoZwj, text, lengths, out prefix),
            WordDictionary.Khmer => Matches(KhmerAutomaton, KhmerLetters, KhmerOffset, KhmerZwnj, KhmerZwj, text, lengths, out prefix),
            WordDictionary.Burmese => Matches(BurmeseAutomaton, BurmeseLetters, BurmeseOffset, BurmeseZwnj, BurmeseZwj, text, lengths, out prefix),
            _ => throw new ArgumentOutOfRangeException(nameof(dictionary)),
        };

    private static int Matches(
        ReadOnlySpan<byte> automaton,
        ReadOnlySpan<byte> letters,
        int offset,
        byte zwnj,
        byte zwj,
        ReadOnlySpan<char> text,
        Span<int> lengths,
        out int prefix
    )
    {
        int count = 0;
        int read = 0;
        int state = 0;
        while (read < text.Length)
        {
            char c = text[read++];
            int letter =
                c == '\u200C' ? zwnj
                : c == '\u200D' ? zwj
                : (uint)(c - offset) < 256 ? letters[c - offset]
                : 0;
            if (letter == 0 || !Follow(automaton, state, letter - 1, out int flags, out int target))
            {
                break;
            }

            if ((flags & EndsWord) != 0 && count < lengths.Length)
            {
                lengths[count++] = read;
            }

            if ((flags & NoEdge) != 0)
            {
                break;
            }

            state = target;
        }

        prefix = read;
        return count;
    }

    // The low bits of an edge's number (the tool's Dafsa): the target follows the edge, it ends a word, it has no edge. Without the
    // first and the last, the bits above them are the zigzag of the target's offset less that of the edge's label byte.
    private const int NextState = 1;
    private const int EndsWord = 2;
    private const int NoEdge = 4;

    // The edge of a state with a label: the low bits of its number, and the offset of its target. A state's edges are in the
    // order of their labels, so the walk stops at a greater one.
    private static bool Follow(ReadOnlySpan<byte> automaton, int state, int label, out int flags, out int target)
    {
        int at = state;
        while (true)
        {
            int labelAt = at;
            int edge = automaton[at++];
            ulong number = 0;
            int shift = 0;
            while (true)
            {
                byte b = automaton[at++];
                number |= (ulong)(b & 0x7F) << shift;
                shift += 7;
                if ((b & 0x80) == 0)
                {
                    break;
                }
            }

            int own = edge & 0x7F;
            if (own == label)
            {
                flags = (int)(number & 7);
                target =
                    (flags & NextState) != 0 ? at
                    : (flags & NoEdge) != 0 ? -1
                    : labelAt + (int)Unzigzag(number >> 3);
                return true;
            }

            if (own > label || (edge & 0x80) != 0)
            {
                flags = 0;
                target = -1;
                return false;
            }
        }
    }

    private static long Unzigzag(ulong value) => (long)(value >> 1) ^ -(long)(value & 1);

    private static SearchValues<char> MakeCharacters()
    {
        var characters = new List<char>();
        foreach (
            string ranges in new[] { ThaiCharacters.ToString(), LaoCharacters.ToString(), KhmerCharacters.ToString(), BurmeseCharacters.ToString() }
        )
        {
            for (int i = 0; i < ranges.Length; i += 2)
            {
                for (char c = ranges[i]; c <= ranges[i + 1]; c++)
                {
                    characters.Add(c);
                }
            }
        }

        return SearchValues.Create(characters.ToArray());
    }

    // A set as the first and the last characters of its ranges, in order (the tool's AppendRanges).
    private static bool In(ReadOnlySpan<char> ranges, char c)
    {
        for (int i = 0; i < ranges.Length; i += 2)
        {
            if (c < ranges[i])
            {
                return false;
            }

            if (c <= ranges[i + 1])
            {
                return true;
            }
        }

        return false;
    }
}
