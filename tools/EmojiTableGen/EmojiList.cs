using System.Globalization;
using System.Text;

namespace XylemUI.Tools.EmojiTableGen;

/// <summary>
/// The emoji of Unicode's emoji-test.txt that a picker lists (design §13.1, "絵文字の選択"): the fully qualified ones with no skin tone,
/// in the file's order, and for each whether it takes a skin tone. An emoji that takes one has a sequence for each of the five tones
/// in the file. <see cref="NoTones"/> takes none. <see cref="AfterFirst"/> puts it after the first scalar, in the place of the
/// variation selector there. <see cref="AfterFirstAndAtEnd"/> puts it there and at the end, for two people. The tool stops when a
/// sequence of the file follows none of these.
/// </summary>
internal sealed class EmojiList
{
    /// <summary>The emoji takes no skin tone.</summary>
    public const int NoTones = 0;

    /// <summary>The skin tone goes after the first scalar.</summary>
    public const int AfterFirst = 1;

    /// <summary>The skin tone goes after the first scalar and at the end.</summary>
    public const int AfterFirstAndAtEnd = 2;

    private const string Emotion = "Smileys & Emotion";
    private const string Body = "People & Body";
    private const string GroupLine = "# group: ";
    private const string VersionLine = "# Version: ";

    private EmojiList(string version, IReadOnlyList<string> groups, IReadOnlyList<Emoji> emoji)
    {
        Version = version;
        Groups = groups;
        Emoji = emoji;
    }

    /// <summary>
    /// Gets the five skin tones, from the lightest.
    /// </summary>
    public static IReadOnlyList<string> SkinTones { get; } = ["\U0001F3FB", "\U0001F3FC", "\U0001F3FD", "\U0001F3FE", "\U0001F3FF"];

    /// <summary>
    /// Gets the version the file states, such as 18.0.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets the English headings of the groups that have an emoji: the file's, but its first two are one group, whose name CLDR has in
    /// each language, and Component is none, having no emoji that is fully qualified.
    /// </summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>
    /// Gets the emoji, group by group.
    /// </summary>
    public IReadOnlyList<Emoji> Emoji { get; }

    /// <summary>
    /// Reads the file.
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The list.</returns>
    /// <exception cref="InvalidDataException">The file holds something the tool does not know how to read.</exception>
    public static EmojiList Read(string text)
    {
        string version = string.Empty;
        string group = string.Empty;
        var groups = new List<string>();
        var plain = new List<(string Text, int Group)>();
        var sequences = new HashSet<string>(StringComparer.Ordinal);
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith(VersionLine, StringComparison.Ordinal))
            {
                version = line[VersionLine.Length..].Trim();
            }
            else if (line.StartsWith(GroupLine, StringComparison.Ordinal))
            {
                group = line[GroupLine.Length..].Trim();
                group = group is Emotion or Body ? "Smileys & People" : group;
            }

            int semicolon = line.IndexOf(';', StringComparison.Ordinal);
            int comment = line.IndexOf('#', StringComparison.Ordinal);
            if (semicolon < 0 || comment < semicolon || line[(semicolon + 1)..comment].Trim() != "fully-qualified")
            {
                continue;
            }

            string sequence = Sequence(line[..semicolon]);
            if (!sequences.Add(sequence))
            {
                throw new InvalidDataException("emoji-test.txt has the sequence of \"" + line + "\" twice.");
            }

            if (SkinTones.Any(tone => sequence.Contains(tone, StringComparison.Ordinal)))
            {
                continue;
            }

            if (groups.Count == 0 || groups[^1] != group)
            {
                groups.Add(group);
            }

            plain.Add((sequence, groups.Count - 1));
        }

        var bare = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string sequence in sequences)
        {
            string key = Bare(sequence);
            bare[key] = bare.GetValueOrDefault(key) + 1;
        }

        return new EmojiList(
            version,
            groups,
            [.. plain.Select(emoji => new Emoji(emoji.Text, emoji.Group, TonesOf(emoji.Text, sequences, bare[Bare(emoji.Text)])))]
        );
    }

    /// <summary>
    /// Returns the sequence of an emoji with a skin tone, as the picker makes it from the table.
    /// </summary>
    /// <param name="text">The emoji's sequence without a tone.</param>
    /// <param name="tones">Where the tone goes.</param>
    /// <param name="tone">The tone.</param>
    /// <returns>The sequence.</returns>
    public static string WithTone(string text, int tones, string tone)
    {
        int first = char.IsHighSurrogate(text[0]) ? 2 : 1;
        int rest = first < text.Length && text[first] == '\uFE0F' ? first + 1 : first;
        return text[..first] + tone + text[rest..] + (tones == AfterFirstAndAtEnd ? tone : string.Empty);
    }

    // same: how many sequences of the file are the emoji's with any skin tones, itself included. An emoji whose toned sequences
    // follow neither form would lose them without a word, so the tool stops on one.
    private static int TonesOf(string text, HashSet<string> sequences, int same)
    {
        foreach (int tones in (int[])[AfterFirst, AfterFirstAndAtEnd])
        {
            if (SkinTones.All(tone => sequences.Contains(WithTone(text, tones, tone))))
            {
                return tones;
            }
        }

        return same == 1 ? NoTones : throw new InvalidDataException("The skin tones of the emoji " + text + " go to a place the tool does not know.");
    }

    private static string Bare(string sequence)
    {
        string bare = sequence.Replace("\uFE0F", string.Empty, StringComparison.Ordinal);
        return SkinTones.Aggregate(bare, static (text, tone) => text.Replace(tone, string.Empty, StringComparison.Ordinal));
    }

    private static string Sequence(string codePoints)
    {
        var text = new StringBuilder();
        foreach (string point in codePoints.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            _ = text.Append(char.ConvertFromUtf32(int.Parse(point, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
        }

        return text.ToString();
    }
}
