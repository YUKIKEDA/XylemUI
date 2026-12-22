namespace XylemUI.Primitives;

/// <summary>
/// The score of one word of a query in one text (design §13.1, "The command palette", "The fuzzy search"): the kinds of character, the
/// bonus of each character, and the points of the best path. One instance holds the work area of a palette and is used again for every
/// word and text; a score allocates nothing.
/// </summary>
/// <param name="longestText">The length of the longest text it scores, in UTF-16 code units; at least 1.</param>
internal sealed class PaletteScoring(int longestText)
{
    /// <summary>
    /// The longest word the best path is searched for; a longer word is scored on the path that takes each character at its first
    /// place.
    /// </summary>
    internal const int MaxWord = 64;

    /// <summary>
    /// Writes the bonus of each character of a text, which depends on its kind and on the kind of the character before it alone.
    /// </summary>
    /// <param name="text">The text as it is shown, before it is folded to lower case or read without its marks.</param>
    /// <param name="bonuses">Receives the bonuses; as long as <paramref name="text"/>.</param>
    internal static void WriteBonuses(ReadOnlySpan<char> text, Span<byte> bonuses) => throw new NotImplementedException();

    /// <summary>
    /// Scores a word in a text on the best path, and writes the positions it matched.
    /// </summary>
    /// <param name="word">The word, in lower case; at least one character.</param>
    /// <param name="text">The text, in lower case, and read without its marks when the word is compared that way: a character of the
    /// word matches an equal one.</param>
    /// <param name="bonuses">The bonuses of the text (<see cref="WriteBonuses"/>).</param>
    /// <param name="path">Receives the position in <paramref name="text"/> of each of the word's first <see cref="MaxWord"/> characters,
    /// in order, when the word matches; at least that long.</param>
    /// <param name="score">The points, before the reductions for case and for length; 0 when the word does not match.</param>
    /// <returns>Whether the word matches the text.</returns>
    internal bool TryScore(ReadOnlySpan<char> word, ReadOnlySpan<char> text, ReadOnlySpan<byte> bonuses, Span<int> path, out int score) =>
        throw new NotImplementedException(longestText.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
