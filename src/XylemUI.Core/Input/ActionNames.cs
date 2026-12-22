namespace XylemUI;

/// <summary>
/// Makes a phrase for people from the name of an action (design §13.1).
/// </summary>
internal static class ActionNames
{
    private const string NamespaceSeparator = "::";

    private static readonly char[] WordSeparators = ['_', ' '];

    /// <summary>
    /// Returns the name of an action as words in lower case, with one space between them.
    /// </summary>
    /// <param name="name">The action's name: its namespaces and the action, joined by <c>::</c>.</param>
    /// <returns>
    /// The phrase. Each <c>::</c> is a colon after the word before it, and an abbreviation, two or more
    /// capitals in a row, stays in capitals, with the <c>s</c> of its plural. An empty name gives an empty text.
    /// </returns>
    internal static string Humanize(string name)
    {
        var words = new List<string>();
        string[] parts = name.Split(NamespaceSeparator);
        AddWords(parts[0], words);
        foreach (string part in parts.AsSpan(1))
        {
            EndNamespace(words);
            AddWords(part, words);
        }

        return string.Join(' ', words);
    }

    private static void EndNamespace(List<string> words)
    {
        if (words.Count == 0)
        {
            words.Add(":");
        }
        else
        {
            words[^1] += ":";
        }
    }

    private static void AddWords(string part, List<string> words)
    {
        foreach (string run in part.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            int start = 0;
            for (int end = 1; end <= run.Length; end++)
            {
                if (end == run.Length || IsWordStart(run, end))
                {
                    words.Add(ToWord(run[start..end]));
                    start = end;
                }
            }
        }
    }

    // A capital inside a row of capitals starts a word only when a lower-case letter follows it, the F of XMLFile, and that letter is
    // not the plural of the row, the s of LEDs.
    private static bool IsWordStart(string run, int index) =>
        char.IsUpper(run[index]) && (!char.IsUpper(run[index - 1]) || (IsLowerAt(run, index + 1) && !IsPluralAt(run, index + 1)));

    private static bool IsPluralAt(string run, int index) => run[index] == 's' && !IsLowerAt(run, index + 1);

    private static bool IsLowerAt(string run, int index) => index < run.Length && char.IsLower(run[index]);

    // IsWordStart leaves capitals only at the start of a word, so its first two characters tell an abbreviation.
    private static string ToWord(string text) => text.Length > 1 && char.IsUpper(text[0]) && char.IsUpper(text[1]) ? text : text.ToLowerInvariant();
}
