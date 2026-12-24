using System.Text;

namespace XylemUI.Tools.EmojiTableGen;

/// <summary>
/// The names and the search words of the emoji in one locale, as the class the tool writes for it holds them (design §13.1,
/// "絵文字の選択", "表の形"). Each distinct name and word is once in <see cref="Words"/>, a line each. An emoji refers to them by their
/// places, each in two characters of printable ASCII (<see cref="Digits"/>), so that the source of a table is as short as its bytes.
/// A locale that inherits from another holds the emoji it says something else of, and marks the others as inherited.
/// </summary>
internal sealed class NameTable
{
    /// <summary>The number of characters a digit of a place is one of: the printable ASCII from the space.</summary>
    public const int Digits = 95;

    /// <summary>One start of a word in this many is written, and the words between are counted from it.</summary>
    public const int WordsPerStart = 16;

    /// <summary>The count of the words of an emoji whose words are inherited.</summary>
    public const int Inherited = Digits - 1;

    private NameTable(
        string tag,
        string? parent,
        string toneSeparator,
        IReadOnlyList<string> groups,
        IReadOnlyList<string> words,
        IReadOnlyList<int> starts,
        string names,
        string keywords
    )
    {
        Tag = tag;
        Parent = parent;
        ToneSeparator = toneSeparator;
        Groups = groups;
        Words = words;
        WordStarts = starts;
        Names = names;
        Keywords = keywords;
    }

    /// <summary>
    /// Gets the locale's tag.
    /// </summary>
    public string Tag { get; }

    /// <summary>
    /// Gets the tag of the locale it inherits from, or <see langword="null"/> for none.
    /// </summary>
    public string? Parent { get; }

    /// <summary>
    /// Gets what stands between an emoji's name and its skin tone's.
    /// </summary>
    public string ToneSeparator { get; }

    /// <summary>
    /// Gets the names of the groups, or none when they are inherited.
    /// </summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>
    /// Gets the distinct names and words, in ordinal order.
    /// </summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>
    /// Gets where the words 0, 16, 32, and so on start in the UTF-8 of the words with a line feed between them.
    /// </summary>
    public IReadOnlyList<int> WordStarts { get; }

    /// <summary>
    /// Gets the names: for each emoji, then for each of the five skin tones, one more than the name's place in the words, and 0 for
    /// an inherited name.
    /// </summary>
    public string Names { get; }

    /// <summary>
    /// Gets the search words: for each emoji, their number in one character and their places, or <see cref="Inherited"/>.
    /// </summary>
    public string Keywords { get; }

    /// <summary>
    /// Makes the table of a locale.
    /// </summary>
    /// <param name="tag">The locale's tag.</param>
    /// <param name="parent">The tag of the locale it inherits from, or <see langword="null"/>.</param>
    /// <param name="toneSeparator">What stands between a name and a skin tone's name.</param>
    /// <param name="groups">The names of the groups, or none when they are inherited.</param>
    /// <param name="emoji">What the locale says of each emoji, then of each skin tone, and <see langword="null"/> for what it
    /// inherits.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">The locale has more words than two characters can tell apart.</exception>
    public static NameTable Make(string tag, string? parent, string toneSeparator, IReadOnlyList<string> groups, IReadOnlyList<Annotation?> emoji)
    {
        int count = emoji.Count - EmojiList.SkinTones.Count;
        var distinct = new SortedSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < emoji.Count; i++)
        {
            if (emoji[i] is { } said)
            {
                _ = distinct.Add(said.Name);

                // The words of a skin tone find nothing: the picker lists the tones under their emoji.
                if (i < count)
                {
                    distinct.UnionWith(said.Words);
                }
            }
        }

        string[] words = [.. distinct];
        if (words.Length >= Digits * Digits)
        {
            throw new InvalidDataException(tag + " has more words than the table can tell apart.");
        }

        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        var starts = new List<int>();
        int at = 0;
        for (int i = 0; i < words.Length; i++)
        {
            places.Add(words[i], i);
            if (i % WordsPerStart == 0)
            {
                starts.Add(at);
            }

            at += Encoding.UTF8.GetByteCount(words[i]) + 1;
        }

        var names = new StringBuilder();
        var keywords = new StringBuilder();
        for (int i = 0; i < emoji.Count; i++)
        {
            Annotation? said = emoji[i];
            Two(names, said is null ? 0 : places[said.Name] + 1);
            if (i >= count)
            {
                continue;
            }

            if (said is null)
            {
                One(keywords, Inherited);
                continue;
            }

            if (said.Words.Count >= Inherited)
            {
                throw new InvalidDataException(tag + " has more words for one emoji than the table can count.");
            }

            One(keywords, said.Words.Count);
            foreach (string word in said.Words)
            {
                Two(keywords, places[word]);
            }
        }

        return new NameTable(tag, parent, toneSeparator, groups, words, starts, names.ToString(), keywords.ToString());
    }

    private static void One(StringBuilder text, int digit) => text.Append((char)(' ' + digit));

    private static void Two(StringBuilder text, int value)
    {
        One(text, value / Digits);
        One(text, value % Digits);
    }
}
