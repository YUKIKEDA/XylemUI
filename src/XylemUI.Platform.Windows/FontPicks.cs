using System.Buffers;
using System.Globalization;
using System.Text;
using XylemUI.Text;

namespace XylemUI.Platform.Windows;

/// <summary>
/// What DirectWrite's font fallback picked for the characters a provider asked about, so that it is asked once for a character in a
/// language and a request (design §4.5, "選んだフォントの記憶", Issue #1968).
/// </summary>
/// <remarks>
/// <para>
/// DirectWrite picks the font of most characters without looking at their neighbours, so those are kept by the character alone, in
/// pages of 256. The others (a mark, a joiner, a variation selector) take a font that depends on what is around them: a sequence with
/// one of them, from the character it stands on, is kept as a string.
/// </para>
/// <para>
/// The memory is bounded: when a new page or a new sequence would pass the limit, everything is forgotten and asked for again. The
/// provider forgets everything too when its fonts change. Used on the provider's thread. A read allocates nothing.
/// </para>
/// </remarks>
internal sealed class FontPicks
{
    /// <summary>
    /// The most pages kept, over every language and request: 256 characters of 2 bytes each, about 0.5 MB in all.
    /// </summary>
    internal const int MostPages = 1024;

    /// <summary>
    /// The most sequences kept, over every language and request.
    /// </summary>
    internal const int MostSequences = 1024;

    /// <summary>
    /// The longest sequence kept, in UTF-16 characters. A longer one is asked for each time.
    /// </summary>
    internal const int LongestSequence = 32;

    // The marks of a page: a character not seen yet, and one whose font depends on its neighbours. Any other value is the place of
    // the pick in the table's list, plus one.
    private const ushort Unknown = 0;
    private const ushort Dependent = ushort.MaxValue;

    private readonly Dictionary<(TextLanguage Language, FontRequest Request), Table> _tables = [];
    private (TextLanguage Language, FontRequest Request) _lastKey;
    private Table? _last;

    /// <summary>
    /// Gets the number of pages kept.
    /// </summary>
    internal int Pages { get; private set; }

    /// <summary>
    /// Gets the number of sequences kept.
    /// </summary>
    internal int Sequences { get; private set; }

    /// <summary>
    /// Forgets every pick: the fonts changed.
    /// </summary>
    public void Clear()
    {
        _tables.Clear();
        _last = null;
        Pages = 0;
        Sequences = 0;
    }

    /// <summary>
    /// Finds the font of the characters from <paramref name="start"/>, as far as it is known. The match can end before DirectWrite's
    /// would, never at another font.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the first character to match.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="request">The font the text asks for.</param>
    /// <param name="match">The match found.</param>
    /// <returns>Whether the font of the first character is known.</returns>
    public bool TryFind(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request, out FontMatch match)
    {
        match = default;
        if (TableOf(language, request, add: false) is not { } table)
        {
            return false;
        }

        ushort pick = Unknown;
        int last = start;
        int at = start;
        while (at < text.Length)
        {
            int character = CharacterAt(text, at, out int length);
            ushort found = table.Find(character);
            if (found == Unknown && DependsOnNeighbours(character))
            {
                found = Dependent;
            }

            if (found == Dependent)
            {
                // The character before belongs to the sequence.
                at = last;
                break;
            }

            if (found == Unknown || (pick != Unknown && found != pick))
            {
                break;
            }

            pick = found;
            last = at;
            at += length;
        }

        if (at > start)
        {
            (Font? font, float scale) = table.Picks[pick - 1];
            match = new FontMatch(font, at - start, scale);
            return true;
        }

        int end = EndOfSequence(text, start);
        return end > start
            && end - start <= LongestSequence
            && table.Sequences.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text[start..end], out match);
    }

    /// <summary>
    /// Keeps what DirectWrite answered for the characters from <paramref name="start"/>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the first character of the match.</param>
    /// <param name="language">The language of the text.</param>
    /// <param name="request">The font the text asked for.</param>
    /// <param name="match">The answer.</param>
    public void Add(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request, FontMatch match)
    {
        Table table = TableOf(language, request, add: true)!;
        ushort pick = 0;
        int matchEnd = start + match.Length;
        int at = start;
        while (at < matchEnd)
        {
            int end = EndOfSequence(text, at);
            if (end > at)
            {
                // A sequence that goes on past the match is kept only when the answer starts with it: DirectWrite cut it there, and the
                // next answer is for its rest.
                if ((at == start || end <= matchEnd) && end - at <= LongestSequence)
                {
                    if (Sequences == MostSequences)
                    {
                        Clear();
                        table = TableOf(language, request, add: true)!;
                        pick = 0;
                    }

                    if (table.Sequences.TryAdd(new string(text[at..end]), match with { Length = Math.Min(matchEnd, end) - at }))
                    {
                        Sequences++;
                    }
                }

                at = end;
                continue;
            }

            int character = CharacterAt(text, at, out int length);
            at += length;
            if (table.PageOf(character) is null)
            {
                if (Pages == MostPages)
                {
                    Clear();
                    table = TableOf(language, request, add: true)!;
                    pick = 0;
                }

                table.AddPage(character);
                Pages++;
            }

            if (pick == 0)
            {
                pick = table.PlaceOf(match);
            }

            table.PageOf(character)![character & 0xFF] = pick;
        }
    }

    // The end of the sequence that starts at an index: the character there with the marks, the joiners, and the selectors after it, and
    // the character after a joiner or a selector, which takes its font. The index itself when the character there stands alone.
    private static int EndOfSequence(ReadOnlySpan<char> text, int start)
    {
        int character = CharacterAt(text, start, out int length);
        bool any = DependsOnNeighbours(character);
        bool takesNext = any && TakesNext(character);
        int at = start + length;
        while (at < text.Length)
        {
            character = CharacterAt(text, at, out length);
            if (DependsOnNeighbours(character))
            {
                any = true;
                takesNext = TakesNext(character);
            }
            else if (takesNext)
            {
                takesNext = false;
            }
            else
            {
                break;
            }

            at += length;
        }

        return any ? at : start;
    }

    // Whether the font of a character depends on the characters around it: a mark, a format character (the zero width joiner), a half
    // of a surrogate pair, a character Unicode has not assigned, an emoji's skin tone, the Arabic tatweel, which lengthens the letter
    // before it, and the halfwidth voiced marks of Japanese, which stand on the kana before them. Every other assigned character
    // below U+20000, but for the long ranges of Han, Hangul, Tangut, cuneiform, and hieroglyphs, of which the ends were tried, was
    // put after and before 33 characters of other scripts, in five languages, and kept its font (Issue #1968, Windows 11 26300).
    private static bool DependsOnNeighbours(int character)
    {
        if (character is < 0x300 and not 0xAD)
        {
            return false;
        }

        if (character is 0x640 or 0xFF9E or 0xFF9F or (>= 0x1F3FB and <= 0x1F3FF) || !Rune.IsValid(character))
        {
            return true;
        }

        return Rune.GetUnicodeCategory(new Rune(character))
            is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark
                or UnicodeCategory.Format
                or UnicodeCategory.OtherNotAssigned;
    }

    // Whether the character after this one can take its font: a format character (the zero width joiner) and a variation selector.
    private static bool TakesNext(int character) =>
        character is (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF)
        || (Rune.IsValid(character) && Rune.GetUnicodeCategory(new Rune(character)) == UnicodeCategory.Format);

    // The character at an index and its length; half of a surrogate pair is itself.
    private static int CharacterAt(ReadOnlySpan<char> text, int at, out int length)
    {
        char first = text[at];
        if (char.IsSurrogate(first) && Rune.DecodeFromUtf16(text[at..], out Rune rune, out length) == OperationStatus.Done)
        {
            return rune.Value;
        }

        length = 1;
        return first;
    }

    // The table of a language and a request; the last one asked for is found without a lookup.
    private Table? TableOf(TextLanguage language, in FontRequest request, bool add)
    {
        if (_last is not null && _lastKey.Language == language && _lastKey.Request == request)
        {
            return _last;
        }

        (TextLanguage Language, FontRequest Request) key = (language, request);
        if (!_tables.TryGetValue(key, out Table? table))
        {
            if (!add)
            {
                return null;
            }

            table = new Table();
            _tables.Add(key, table);
        }

        (_lastKey, _last) = (key, table);
        return table;
    }

    // The picks of one language and request: the fonts, the characters by their page (the code point without its last 8 bits), and
    // the sequences.
    private sealed class Table
    {
        private readonly Dictionary<int, ushort[]> _pages = [];
        private int _lastPage = -1;
        private ushort[]? _last;

        public List<(Font? Font, float Scale)> Picks { get; } = [];

        public Dictionary<string, FontMatch> Sequences { get; } = new(StringComparer.Ordinal);

        public ushort Find(int character) => PageOf(character) is { } page ? page[character & 0xFF] : Unknown;

        public ushort[]? PageOf(int character)
        {
            int index = character >> 8;
            if (index != _lastPage && _pages.TryGetValue(index, out ushort[]? page))
            {
                (_lastPage, _last) = (index, page);
            }

            return index == _lastPage ? _last : null;
        }

        public void AddPage(int character) => _pages.Add(character >> 8, new ushort[256]);

        // The place of a pick in the list, plus one.
        public ushort PlaceOf(FontMatch match)
        {
            int at = Picks.IndexOf((match.Font, match.Scale));
            if (at < 0)
            {
                at = Picks.Count;
                Picks.Add((match.Font, match.Scale));
            }

            return checked((ushort)(at + 1));
        }
    }
}
