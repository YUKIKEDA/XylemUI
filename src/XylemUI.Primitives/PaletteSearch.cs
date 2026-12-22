using System.Text;

namespace XylemUI.Primitives;

/// <summary>
/// The fuzzy search of the command palette (design §13.1, "The command palette", "The fuzzy search"): nucleo-matcher 0.3.1's scoring as
/// zed v1.25.3 uses it, written from the rules the design states. The texts and the work area are made once, when the palette opens;
/// a query and a score allocate nothing.
/// </summary>
internal sealed class PaletteSearch
{
    /// <summary>
    /// The longest word the best path is searched for; a longer word is scored on the path that takes each character at its first
    /// place (design §13.1, "The fuzzy search", "The limit of the size").
    /// </summary>
    internal const int MaxWord = 64;

    private const int ScoreMatch = 16;
    private const int GapStart = 3;
    private const int GapExtension = 1;
    private const int BonusBoundary = ScoreMatch / 2;
    private const int BonusWhite = BonusBoundary + 2;
    private const int BonusDelimiter = BonusBoundary + 1;
    private const int BonusCamel = BonusBoundary - GapStart;
    private const int BonusConsecutive = GapStart + GapExtension;
    private const int FirstCharMultiplier = 2;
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

    // The work area of one word: the scores and the consecutive bonuses of the row before and of this row, and the trace of the path.
    private readonly int[] _previous;
    private readonly int[] _current;
    private readonly byte[] _previousRun;
    private readonly byte[] _currentRun;
    private readonly byte[] _trace;
    private readonly int[] _path = new int[MaxWord];

    // The query, as the user typed it after the palette's tidying, and its words.
    private char[] _query = new char[64];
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
            Kind previous = Kind.White;
            for (int k = 0; k < text.Length; k++, at++)
            {
                char c = text[k];
                Kind kind = KindOf(c);
                _original[at] = c;
                _folded[at] = char.ToLowerInvariant(c);
                _plain[at] = PlainOf(_folded[at]);
                _bonus[at] = (byte)Bonus(previous, kind);
                previous = kind;
            }
        }

        _starts[texts.Count] = at;
        _previous = new int[longest];
        _current = new int[longest];
        _previousRun = new byte[longest];
        _currentRun = new byte[longest];
        _trace = new byte[longest * MaxWord];
    }

    // The seven kinds of character (design §13.1, "The fuzzy search", "The kinds of character").
    private enum Kind : byte
    {
        White,
        NonWord,
        Delimiter,
        Lower,
        Upper,
        Letter,
        Number,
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
            if (!TryScoreWord(word, start, end, out int wordScore))
            {
                score = 0;
                count = 0;
                return false;
            }

            sum += wordScore;
            int length = Math.Min(word.Length, MaxWord);
            for (int k = 0; k < length; k++)
            {
                int at = _path[k];
                if (word.HasUpper && _original[at] != _query[word.Start + k])
                {
                    mismatched++;
                }

                if (count < matched.Length)
                {
                    matched[count++] = at - start;
                }
            }
        }

        score = (sum * Math.Pow(CasePenalty, mismatched)) - (LengthPenalty * (end - start));
        return true;
    }

    private static Kind KindOf(char c)
    {
        if (char.IsAscii(c))
        {
            return c switch
            {
                >= 'a' and <= 'z' => Kind.Lower,
                >= 'A' and <= 'Z' => Kind.Upper,
                >= '0' and <= '9' => Kind.Number,
                ' ' or '\t' or '\n' or '\f' or '\r' => Kind.White,
                '/' or ',' or ':' or ';' or '|' => Kind.Delimiter,
                _ => Kind.NonWord,
            };
        }

        return char.IsLower(c) ? Kind.Lower
            : char.IsUpper(c) ? Kind.Upper
            : char.IsNumber(c) ? Kind.Number
            : char.IsLetter(c) ? Kind.Letter
            : char.IsWhiteSpace(c) ? Kind.White
            : Kind.NonWord;
    }

    // The bonus of a character after one of the kind before it (design §13.1, "The fuzzy search", "The bonus of a character").
    private static int Bonus(Kind previous, Kind kind)
    {
        if (kind > Kind.Delimiter)
        {
            switch (previous)
            {
                case Kind.White:
                    return BonusWhite;
                case Kind.Delimiter:
                    return BonusDelimiter;
                case Kind.NonWord:
                    return BonusBoundary;
                default:
                    break;
            }
        }

        if ((previous == Kind.Lower && kind == Kind.Upper) || (previous != Kind.Number && kind == Kind.Number))
        {
            return BonusCamel;
        }

        return kind switch
        {
            Kind.White => BonusWhite,
            Kind.NonWord => BonusBoundary,
            _ => 0,
        };
    }

    private static char PlainOf(char c) => c < Plain.Length ? Plain[c] : c;

    // The lower-case Latin letters with marks of Latin-1 Supplement to Latin Extended Additional, read as the ASCII letter their
    // canonical decomposition starts with; the other characters stay.
    private static char[] MakePlain()
    {
        var table = new char[0x1F00];
        for (int i = 0; i < table.Length; i++)
        {
            char c = (char)i;
            table[i] = c;
            if (i < 0xC0 || char.IsSurrogate(c))
            {
                continue;
            }

            string decomposed = c.ToString().Normalize(NormalizationForm.FormD);
            if (decomposed.Length > 1 && char.IsAsciiLetter(decomposed[0]))
            {
                table[i] = char.ToLowerInvariant(decomposed[0]);
            }
        }

        return table;
    }

    private void AddWord(int start, int length)
    {
        bool upper = false;
        bool normalize = true;
        for (int k = start; k < start + length; k++)
        {
            char c = _query[k];
            char lower = char.ToLowerInvariant(c);
            upper |= lower != c;
            normalize &= PlainOf(lower) == lower;
        }

        if (_wordCount == _words.Length)
        {
            Array.Resize(ref _words, _words.Length * 2);
        }

        _words[_wordCount++] = new Word(start, length, upper, normalize);
    }

    private char Needle(Word word, int k) => char.ToLowerInvariant(_query[word.Start + k]);

    private char[] Haystack(Word word) => word.Normalize ? _plain : _folded;

    // Scores one word in [start, end) and leaves the matched positions in _path.
    private bool TryScoreWord(Word word, int start, int end, out int score)
    {
        score = 0;
        int n = word.Length;
        if (n > end - start)
        {
            return false;
        }

        char[] text = Haystack(word);

        // The first place of each character in turn; the range ends after the last place of the word's last character.
        int first = Array.IndexOf(text, Needle(word, 0), start, end - start);
        if (first < 0)
        {
            return false;
        }

        int at = first;
        for (int k = 1; k < n; k++)
        {
            at = Array.IndexOf(text, Needle(word, k), at + 1, end - at - 1);
            if (at < 0)
            {
                return false;
            }
        }

        int last = Array.LastIndexOf(text, Needle(word, n - 1), end - 1, end - at);
        int rangeEnd = last + 1;
        if (n == 1)
        {
            int best = -1;
            for (int j = first; j < rangeEnd; j++)
            {
                if (text[j] == Needle(word, 0) && ScoreMatch + (_bonus[j] * FirstCharMultiplier) > best)
                {
                    best = ScoreMatch + (_bonus[j] * FirstCharMultiplier);
                    _path[0] = j;
                }
            }

            score = best;
            return true;
        }

        if (n > MaxWord)
        {
            score = GreedyScore(word, text, first);
            return true;
        }

        score = BestScore(word, text, first, rangeEnd);
        return true;
    }

    // The score of the path that takes each character at its first place after the one before, for a word longer than MaxWord; the
    // first MaxWord positions are left in _path.
    private int GreedyScore(Word word, char[] text, int first)
    {
        int score = ScoreMatch + (_bonus[first] * FirstCharMultiplier);
        int runBonus = _bonus[first];
        _path[0] = first;
        int at = first;
        for (int k = 1; k < word.Length; k++)
        {
            int next = Array.IndexOf(text, Needle(word, k), at + 1);
            int bonus = _bonus[next];
            if (next == at + 1)
            {
                if (bonus >= BonusBoundary && bonus > runBonus)
                {
                    runBonus = bonus;
                }

                bonus = Math.Max(Math.Max(bonus, runBonus), BonusConsecutive);
            }
            else
            {
                int gap = next - at - 1;
                score = Math.Max(0, score - GapStart - ((gap - 1) * GapExtension));
                runBonus = bonus;
            }

            score += ScoreMatch + bonus;
            if (k < MaxWord)
            {
                _path[k] = next;
            }

            at = next;
        }

        return score;
    }

    // The score of the best path of the word in [first, end), and its positions in _path (design §13.1, "The fuzzy search", "The
    // score of a path"). A row holds, for each column, the best score of the word's characters up to the row's one with that one at
    // the column (-1 where it cannot be), and the consecutive bonus that path carries.
    private int BestScore(Word word, char[] text, int first, int end)
    {
        int n = word.Length;
        int width = end - first;
        int[] previous = _previous;
        int[] current = _current;
        byte[] previousRun = _previousRun;
        byte[] currentRun = _currentRun;
        char c0 = Needle(word, 0);
        for (int j = 0; j < width; j++)
        {
            int b = _bonus[first + j];
            current[j] = text[first + j] == c0 ? ScoreMatch + (b * FirstCharMultiplier) : -1;
            currentRun[j] = (byte)b;
            _trace[j] = 0;
        }

        for (int i = 1; i < n; i++)
        {
            (previous, current) = (current, previous);
            (previousRun, currentRun) = (currentRun, previousRun);
            char c = Needle(word, i);
            int row = i * width;
            int gapRow = (i - 1) * width;

            // The gap of the row before at column x: its character matched before x and the columns after it up to x are skipped.
            int gap = -1;
            current[0] = -1;
            _trace[row] = 0;
            for (int j = 1; j < width; j++)
            {
                // Bring the gap to column j - 1: from a match at j - 2, or the gap at j - 2 extended.
                if (j >= 2)
                {
                    int fromMatch = previous[j - 2] < 0 ? -1 : Math.Max(0, previous[j - 2] - GapStart);
                    int extended = gap < 0 ? -1 : Math.Max(0, gap - GapExtension);
                    if (fromMatch > extended)
                    {
                        gap = fromMatch;
                        _trace[gapRow + j - 1] |= 2;
                    }
                    else
                    {
                        gap = extended;
                    }
                }

                _trace[row + j] = 0;
                if (text[first + j] != c)
                {
                    current[j] = -1;
                    continue;
                }

                int bonus = _bonus[first + j];
                int skip = gap < 0 ? -1 : gap + bonus;
                if (previous[j - 1] >= 0)
                {
                    int run = Math.Max((int)previousRun[j - 1], BonusConsecutive);
                    if (bonus >= BonusBoundary && bonus > run)
                    {
                        run = bonus;
                    }

                    int consecutive = previous[j - 1] + Math.Max(run, bonus);
                    if (consecutive > skip)
                    {
                        current[j] = consecutive + ScoreMatch;
                        currentRun[j] = (byte)run;
                        _trace[row + j] = 1;
                        continue;
                    }
                }

                current[j] = skip < 0 ? -1 : skip + ScoreMatch;
                currentRun[j] = (byte)bonus;
            }
        }

        // The best end; of equal ones the last, as nucleo takes.
        int bestColumn = -1;
        int best = -1;
        for (int j = 0; j < width; j++)
        {
            if (current[j] >= 0 && current[j] >= best)
            {
                best = current[j];
                bestColumn = j;
            }
        }

        // Walk the path back: a consecutive match goes to the column before; a skip goes back along the gap to the match it started at.
        int column = bestColumn;
        for (int i = n - 1; ; i--)
        {
            _path[i] = first + column;
            if (i == 0)
            {
                break;
            }

            if ((_trace[(i * width) + column] & 1) != 0)
            {
                column--;
                continue;
            }

            int x = column - 1;
            while ((_trace[((i - 1) * width) + x] & 2) == 0)
            {
                x--;
            }

            column = x - 1;
        }

        return best;
    }

    // A word of the query: where it is in the query, whether it has a capital, and whether the texts are read without their marks.
    private readonly record struct Word(int Start, int Length, bool HasUpper, bool Normalize);
}
