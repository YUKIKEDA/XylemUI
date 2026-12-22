using System.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The fuzzy search of the command palette (design §13.1, "The command palette", "The fuzzy search"): the query and its words, the
/// texts they are compared with, and the score of a text, a sum over its words (<see cref="PaletteScoring"/>). The texts and the work
/// area are made once, when the palette opens; a query and a score allocate nothing.
/// </summary>
internal sealed class PaletteSearch
{
    private const double CasePenalty = 0.9;
    private const double LengthPenalty = 0.01;

    // The characters of Latin letters with marks that the search reads as their ASCII letters, made once from .NET's decomposition.
    private static readonly char[] Plain = MakePlain();

    // The texts, one after the other: text i is [_starts[i], _starts[i + 1]).
    private readonly char[] _original;
    private readonly char[] _folded;
    private readonly char[] _plain;
    private readonly byte[] _bonus;
    private readonly int[] _starts;

    private readonly PaletteScoring _scoring;
    private readonly int[] _path = new int[PaletteScoring.MaxWord];

    // The query, as the user typed it after the palette's tidying, and its words.
    private char[] _query = new char[64];
    private char[] _foldedQuery = new char[64];
    private int _queryLength;
    private Word[] _words = new Word[32];
    private int _wordCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaletteSearch"/> class over the texts.
    /// </summary>
    /// <param name="texts">The texts the queries are matched against.</param>
    internal PaletteSearch(IReadOnlyList<string> texts)
    {
        int total = 0;
        int longest = 1;
        foreach (string text in texts)
        {
            total += text.Length;
            longest = Math.Max(longest, text.Length);
        }

        _original = new char[total];
        _folded = new char[total];
        _plain = new char[total];
        _bonus = new byte[total];
        _starts = new int[texts.Count + 1];
        int at = 0;
        for (int i = 0; i < texts.Count; i++)
        {
            _starts[i] = at;
            string text = texts[i];
            for (int k = 0; k < text.Length; k++, at++)
            {
                char c = text[k];
                _original[at] = c;
                _folded[at] = char.ToLowerInvariant(c);
                _plain[at] = PlainOf(_folded[at]);
            }

            PaletteScoring.WriteBonuses(text, _bonus.AsSpan(_starts[i], text.Length));
        }

        _starts[texts.Count] = at;
        _scoring = new PaletteScoring(longest);
    }

    /// <summary>
    /// Gets the number of texts.
    /// </summary>
    internal int Count => _starts.Length - 1;

    /// <summary>
    /// Gets a value indicating whether the query has no word: every text then matches with the score 0.
    /// </summary>
    internal bool IsEmpty => _wordCount == 0;

    /// <summary>
    /// Sets the query: trims it, reads an underscore as a space, drops a colon after a colon and a space after a space, and splits it
    /// into words at the spaces (a space after a backslash stays in its word).
    /// </summary>
    /// <param name="query">The text the user typed.</param>
    internal void SetQuery(ReadOnlySpan<char> query)
    {
        query = query.Trim();
        if (_query.Length < query.Length)
        {
            _query = new char[Math.Max(query.Length, _query.Length * 2)];
            _foldedQuery = new char[_query.Length];
        }

        _queryLength = 0;
        _wordCount = 0;
        int wordStart = 0;
        bool escaped = false;
        char last = '\0';
        for (int i = 0; i < query.Length; i++)
        {
            char c = query[i] == '_' ? ' ' : query[i];
            if (c == ':' && last == ':')
            {
                continue;
            }

            last = c;
            if (char.IsWhiteSpace(c) && !escaped)
            {
                if (_queryLength > wordStart)
                {
                    AddWord(wordStart, _queryLength - wordStart);
                }

                wordStart = _queryLength;
                continue;
            }

            if (escaped && c == ' ')
            {
                // The backslash before the space was kept as a character of the word: the space takes its place.
                _query[_queryLength - 1] = ' ';
                escaped = false;
                continue;
            }

            escaped = c == '\\';
            _query[_queryLength++] = c;
        }

        if (_queryLength > wordStart)
        {
            AddWord(wordStart, _queryLength - wordStart);
        }
    }

    /// <summary>
    /// Scores a text against the query: the sum of its words' scores, times 0.9 for each matched character whose case differs from a
    /// word with a capital, less 0.01 for each character of the text.
    /// </summary>
    /// <param name="text">The index of the text.</param>
    /// <param name="score">The score, when the text matches.</param>
    /// <returns>Whether every word of the query matches the text.</returns>
    internal bool TryScore(int text, out double score) => TryScore(text, default, out score, out _);

    /// <summary>
    /// Scores a text against the query, and writes where its characters matched.
    /// </summary>
    /// <param name="text">The index of the text.</param>
    /// <param name="matched">Receives the matched positions in the text, word after word; as many as fit.</param>
    /// <param name="score">The score, when the text matches.</param>
    /// <param name="count">The number of positions written.</param>
    /// <returns>Whether every word of the query matches the text.</returns>
    internal bool TryScore(int text, Span<int> matched, out double score, out int count)
    {
        int start = _starts[text];
        int end = _starts[text + 1];
        count = 0;
        score = 0;
        if (_wordCount == 0)
        {
            return true;
        }

        int sum = 0;
        int mismatched = 0;
        for (int w = 0; w < _wordCount; w++)
        {
            Word word = _words[w];
            ReadOnlySpan<char> haystack = (word.Normalize ? _plain : _folded).AsSpan(start, end - start);
            ReadOnlySpan<char> needle = _foldedQuery.AsSpan(word.Start, word.Length);
            if (!_scoring.TryScore(needle, haystack, _bonus.AsSpan(start, end - start), _path, out int wordScore))
            {
                score = 0;
                count = 0;
                return false;
            }

            sum += wordScore;
            int length = Math.Min(word.Length, PaletteScoring.MaxWord);
            for (int k = 0; k < length; k++)
            {
                int at = _path[k];
                if (word.HasUpper && _original[start + at] != _query[word.Start + k])
                {
                    mismatched++;
                }

                if (count < matched.Length)
                {
                    matched[count++] = at;
                }
            }
        }

        score = (sum * Math.Pow(CasePenalty, mismatched)) - (LengthPenalty * (end - start));
        return true;
    }

    private void AddWord(int start, int length)
    {
        bool upper = false;
        bool normalize = true;
        for (int k = start; k < start + length; k++)
        {
            char c = _query[k];
            char lower = char.ToLowerInvariant(c);
            _foldedQuery[k] = lower;
            upper |= lower != c;
            normalize &= PlainOf(lower) == lower;
        }

        if (_wordCount == _words.Length)
        {
            Array.Resize(ref _words, _words.Length * 2);
        }

        _words[_wordCount++] = new Word(start, length, upper, normalize);
    }

    // A word of the query: where it is in the query, whether it has a capital, and whether the texts are read without their marks.
    private readonly record struct Word(int Start, int Length, bool HasUpper, bool Normalize);
}
