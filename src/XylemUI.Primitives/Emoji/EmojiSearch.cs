using System.Globalization;
using System.Text;
using XylemUI.Text.Unicode;

namespace XylemUI.Primitives;

/// <summary>
/// The search of an emoji picker (design §13.1, "絵文字の選択", "検索"): the words typed are looked for in the names and the search words
/// of one locale and in the English ones. An emoji matches when every word typed is found in what one of the two languages says of
/// it. A word is found where a word of the text starts, and also inside a word in the scripts that do not put spaces between words
/// (Line_Break ID, CJ, and SA). A Latin letter with a mark in a text is also the letter without it, unless the word typed has such
/// a letter itself, as in the command palette's search (<see cref="LatinLetters"/>). The search keeps its arrays, so it allocates
/// nothing after the first.
/// </summary>
internal sealed class EmojiSearch
{
    /// <summary>The most words of a query that are looked for; the ones after them are left out.</summary>
    public const int MaxTerms = 32;

    // The first letter of the scripts without spaces, Thai's: the letters before it need no look at the properties.
    private const int FirstWithoutSpaces = 0xE01;

    // The words typed, in lower case, one after another, where each ends, and whether each has a letter with a mark.
    private readonly int[] _ends = new int[MaxTerms];
    private readonly bool[] _marked = new bool[MaxTerms];
    private int[] _typed = new int[64];
    private int _terms;

    // For each word of the table read, and for each emoji by its name and by its search words, a bit for each typed word found.
    private uint[] _found = [];
    private uint[] _byName = [];
    private uint[] _byKeyword = [];

    // The word of the table being read: its letters in lower case, the same without marks, and where a word typed may start.
    private int[] _entry = new int[128];
    private int[] _plain = new int[128];
    private bool[] _starts = new bool[128];

    /// <summary>
    /// Finds the emoji of a query.
    /// </summary>
    /// <param name="query">What was typed.</param>
    /// <param name="names">The names in the picker's language.</param>
    /// <param name="matches">Whether each emoji matches, written for all of <see cref="EmojiTable.Count"/>.</param>
    /// <returns>Whether the query has a word; without one every emoji matches.</returns>
    public bool Find(ReadOnlySpan<char> query, EmojiNames names, Span<bool> matches)
    {
        Read(query);
        if (_terms == 0)
        {
            matches[..EmojiTable.Count].Fill(true);
            return false;
        }

        matches[..EmojiTable.Count].Clear();
        if (_byName.Length == 0)
        {
            (_byName, _byKeyword) = (new uint[EmojiTable.Count], new uint[EmojiTable.Count]);
        }

        uint all = uint.MaxValue >> (MaxTerms - _terms);
        for (
            EmojiNames? language = names;
            language is not null;
            language = ReferenceEquals(language, EmojiNamesEn.Instance) ? null : EmojiNamesEn.Instance
        )
        {
            // A table without a parent may say nothing of an emoji, which then has nothing of the table read before.
            _byName.AsSpan().Clear();
            _byKeyword.AsSpan().Clear();
            Look(language);
            for (int i = 0; i < EmojiTable.Count; i++)
            {
                matches[i] |= (_byName[i] | _byKeyword[i]) == all;
            }
        }

        return true;
    }

    private static bool IsWord(Rune rune) =>
        Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    // The scripts that put no spaces between words, by Line_Break: ID and CJ (Han, kana) and SA (Thai, Lao, Khmer, Myanmar).
    private static bool HasNoSpaces(Rune rune) =>
        rune.Value >= FirstWithoutSpaces
        && UnicodeData.LineBreak(UnicodeData.Properties(rune.Value)) is LineBreakClass.ID or LineBreakClass.CJ or LineBreakClass.SA;

    private static int Lower(Rune rune) => Rune.ToLowerInvariant(rune).Value;

    private static int Plain(int letter) => letter <= char.MaxValue ? LatinLetters.Plain((char)letter) : letter;

    // Splits the query at what is no letter, digit, or mark, as the text's words are.
    private void Read(ReadOnlySpan<char> query)
    {
        _terms = 0;
        if (_typed.Length < query.Length)
        {
            _typed = new int[Math.Max(query.Length, _typed.Length * 2)];
        }

        int length = 0;
        int start = 0;
        bool marked = false;
        foreach (Rune rune in query.EnumerateRunes())
        {
            if (IsWord(rune))
            {
                int letter = Lower(rune);
                marked |= Plain(letter) != letter;
                _typed[length++] = letter;
            }
            else if (length > start)
            {
                _marked[_terms] = marked;
                _ends[_terms++] = start = length;
                marked = false;
                if (_terms == MaxTerms)
                {
                    return;
                }
            }
        }

        if (length > start)
        {
            _marked[_terms] = marked;
            _ends[_terms++] = length;
        }
    }

    // What a language says of each emoji: the root locale of its chain first, and over it what each nearer one says.
    private void Look(EmojiNames language)
    {
        if (language.Parent is { } parent)
        {
            Look(parent);
        }

        LookInWords(language);
        ReadOnlySpan<byte> names = language.Names;
        ReadOnlySpan<byte> keywords = language.Keywords;
        int at = 0;
        for (int i = 0; i < EmojiTable.Count; i++)
        {
            if (EmojiNames.Two(names, i * 2) is > 0 and int name)
            {
                _byName[i] = _found[name - 1];
            }

            int count = EmojiNames.One(keywords, at++);
            if (count == EmojiNames.Inherited)
            {
                continue;
            }

            uint found = 0;
            for (int word = 0; word < count; word++, at += 2)
            {
                found |= _found[EmojiNames.Two(keywords, at)];
            }

            _byKeyword[i] = found;
        }
    }

    // Looks for the typed words in each word of a table, once.
    private void LookInWords(EmojiNames language)
    {
        int count = language.WordCount;
        if (_found.Length < count)
        {
            _found = new uint[count];
        }

        ReadOnlySpan<byte> rest = language.Words;
        for (int word = 0; word < count; word++)
        {
            int end = rest.IndexOf((byte)'\n');
            ReadOnlySpan<byte> text = end < 0 ? rest : rest[..end];
            rest = end < 0 ? [] : rest[(end + 1)..];
            _found[word] = LookIn(text);
        }
    }

    private uint LookIn(ReadOnlySpan<byte> text)
    {
        if (_entry.Length < text.Length)
        {
            int size = text.Length * 2;
            (_entry, _plain, _starts) = (new int[size], new int[size], new bool[size]);
        }

        int length = 0;
        bool open = true;
        while (!text.IsEmpty)
        {
            // The tables are UTF-8 the tool wrote.
            _ = Rune.DecodeFromUtf8(text, out Rune rune, out int read);
            text = text[read..];
            bool spaceless = HasNoSpaces(rune);
            _starts[length] = open || spaceless;
            _entry[length] = Lower(rune);
            _plain[length] = Plain(_entry[length]);
            length++;
            open = spaceless || !IsWord(rune);
        }

        uint found = 0;
        int from = 0;
        for (int term = 0; term < _terms; term++)
        {
            ReadOnlySpan<int> typed = _typed.AsSpan(from.._ends[term]);
            from = _ends[term];
            ReadOnlySpan<int> entry = (_marked[term] ? _entry : _plain).AsSpan(0, length);
            for (int i = 0; i + typed.Length <= length; i++)
            {
                if (_starts[i] && entry[i] == typed[0] && entry.Slice(i, typed.Length).SequenceEqual(typed))
                {
                    found |= 1u << term;
                    break;
                }
            }
        }

        return found;
    }
}
