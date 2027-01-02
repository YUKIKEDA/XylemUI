using System.Buffers;
using System.Text.RegularExpressions;
using XylemUI.Text;

namespace XylemUI.Primitives;

/// <summary>
/// What a search by a regular expression ended with (design §13.1, "本格的なコードエディタ", row CE1b).
/// </summary>
internal enum RegexOutcome : byte
{
    /// <summary>The whole text was searched.</summary>
    Found,

    /// <summary>The pattern is not a regular expression.</summary>
    Invalid,

    /// <summary>The search reached its time limit; what it found is dropped.</summary>
    TooLong,

    /// <summary>The search was stopped, because the text or the query changed.</summary>
    Stopped,
}

/// <summary>
/// The matches a search by a regular expression found: their starts and lengths in the text, in order. A match can be empty.
/// </summary>
/// <param name="outcome">What the search ended with.</param>
/// <param name="starts">The starts, of which the first <paramref name="count"/> are matches.</param>
/// <param name="lengths">The lengths, in the same order.</param>
/// <param name="count">The number of matches.</param>
internal readonly struct RegexFound(RegexOutcome outcome, int[] starts, int[] lengths, int count)
{
    /// <summary>Gets what the search ended with.</summary>
    public RegexOutcome Outcome { get; } = outcome;

    /// <summary>Gets the starts of the matches.</summary>
    public ReadOnlySpan<int> Starts => starts.AsSpan(0, count);

    /// <summary>Gets the lengths of the matches.</summary>
    public ReadOnlySpan<int> Lengths => lengths.AsSpan(0, count);

    /// <summary>Gets the number of matches.</summary>
    public int Count => count;

    /// <summary>Gets the matches as the search bar takes them (<see cref="FindMatches.Take"/>).</summary>
    public FoundText Found => new(starts, count, 0, lengths);
}

/// <summary>
/// The search of a code field by a regular expression (design §13.1, "本格的なコードエディタ", row CE1b): the interpreted .NET engine,
/// line by line unless the pattern can match a line break, with a limit on the time of the whole search. It runs on a thread of the
/// pool over a snapshot of the text.
/// </summary>
internal static class RegexSearch
{
    /// <summary>
    /// Returns whether a pattern can match a line break, and is matched over the whole text rather than one line at a time: it holds a
    /// line feed, or <c>\n</c>, <c>\r</c>, or <c>\W</c> (VS Code 1.151.1, <c>textModelSearch.ts</c>, lines 69 to 99,
    /// <c>isMultilineRegexSource</c>).
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>Whether it is matched over the whole text.</returns>
    public static bool SpansLines(string pattern)
    {
        for (int i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] == '\n')
            {
                return true;
            }

            if (pattern[i] == '\\' && ++i < pattern.Length && pattern[i] is 'n' or 'r' or 'W')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Makes the regular expression of a pattern, interpreted, with each of its matches limited in time.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="matchCase">Whether an uppercase letter and its lowercase one differ.</param>
    /// <param name="limit">The longest time of the whole search, which also limits each match (<see cref="Regex.MatchTimeout"/>).</param>
    /// <returns>The expression; <see langword="null"/> when the pattern is not one.</returns>
    public static TimedRegex? Make(string pattern, bool matchCase, TimeSpan limit)
    {
        try
        {
            return new TimedRegex(pattern, matchCase, SpansLines(pattern), limit);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds the matches of a regular expression in a text: in each line without its line break, or in the whole text when it spans
    /// lines (<see cref="TimedRegex.SpansLines"/>). An empty match inside a pair of surrogates is
    /// skipped, as VS Code steps over the pair.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="regex">The expression, from <see cref="Make"/>.</param>
    /// <param name="stopped">Whether to stop, asked between lines.</param>
    /// <param name="time">The clock the whole search is limited by.</param>
    /// <returns>The matches.</returns>
    public static RegexFound Find(TextBufferSnapshot text, TimedRegex regex, Func<bool> stopped, TimeProvider time)
    {
        var found = new Writer(time);
        long end = time.GetTimestamp() + (long)(regex.MatchTimeout.TotalSeconds * time.TimestampFrequency);
        try
        {
            if (regex.SpansLines)
            {
                return found.End(Whole(text, regex, ref found, end) ? RegexOutcome.Found : RegexOutcome.TooLong);
            }

            char[] line = ArrayPool<char>.Shared.Rent(256);
            try
            {
                for (int i = 0; i < text.LineCount; i++)
                {
                    if (stopped())
                    {
                        return found.End(RegexOutcome.Stopped);
                    }

                    int start = text.LineStart(i);
                    int length = LineLength(text, i, start);
                    if (line.Length < length)
                    {
                        ArrayPool<char>.Shared.Return(line);
                        line = ArrayPool<char>.Shared.Rent(length);
                    }

                    Span<char> read = line.AsSpan(0, length);
                    text.CopyTo(start, read);
                    if (!found.AddAll(regex, read, start, end))
                    {
                        return found.End(RegexOutcome.TooLong);
                    }
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(line);
            }

            return found.End(RegexOutcome.Found);
        }
        catch (RegexMatchTimeoutException)
        {
            return found.End(RegexOutcome.TooLong);
        }
    }

    // Finds the matches over the whole text with each line break as a line feed, as VS Code searches a pattern that spans lines
    // (textModelSearch.ts, lines 112 to 200: LineFeedCounter): then $ matches before every line break, and \W matches a CRLF break as
    // one character. A text without a carriage return is searched as it is; one with a CRLF is copied into pooled memory, and the offsets
    // of the matches are moved back by the CRLF breaks before them. A lone CR is a line break of the buffer and becomes a line feed too.
    private static bool Whole(TextBufferSnapshot text, Regex regex, ref Writer found, long end)
    {
        char[] copy = ArrayPool<char>.Shared.Rent(Math.Max(1, text.Length));
        try
        {
            Span<char> all = copy.AsSpan(0, text.Length);
            text.CopyTo(0, all);
            if (all.IndexOf('\r') < 0)
            {
                return found.AddAll(regex, all, 0, end);
            }

            // The offsets in the copy of the line feeds that were CRLF breaks, in order.
            var shortened = new List<int>();
            int length = 0;
            for (int i = 0; i < all.Length; i++)
            {
                char c = all[i];
                if (c == '\r')
                {
                    if (i + 1 < all.Length && all[i + 1] == '\n')
                    {
                        shortened.Add(length);
                        i++;
                    }

                    c = '\n';
                }

                all[length++] = c;
            }

            int first = found.Count;
            bool done = found.AddAll(regex, all[..length], 0, end);
            found.MoveBack(first, shortened);
            return done;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(copy);
        }
    }

    // The length of a line without its line break.
    private static int LineLength(TextBufferSnapshot text, int line, int start)
    {
        if (line + 1 >= text.LineCount)
        {
            return text.Length - start;
        }

        int next = text.LineStart(line + 1);
        Span<char> tail = stackalloc char[2];
        int two = Math.Min(2, next - start);
        text.CopyTo(next - two, tail[..two]);
        return next - start - (two == 2 && tail[0] == '\r' && tail[1] == '\n' ? 2 : 1);
    }

    // The matches as they are found, in arrays that grow.
    private struct Writer(TimeProvider time)
    {
        private readonly TimeProvider _time = time;
        private int[] _starts = [];
        private int[] _lengths = [];
        private int _count;

        // Adds the matches in a part of the text; false when the time of the search ran out, which is read after each match and at the
        // part's end.
        public bool AddAll(Regex regex, ReadOnlySpan<char> text, int offset, long end)
        {
            foreach (ValueMatch match in regex.EnumerateMatches(text))
            {
                if (_time.GetTimestamp() > end)
                {
                    return false;
                }

                int at = match.Index;
                if (match.Length == 0 && at > 0 && at < text.Length && char.IsSurrogatePair(text[at - 1], text[at]))
                {
                    continue;
                }

                if (_count == _starts.Length)
                {
                    int size = Math.Max(16, _count * 2);
                    Array.Resize(ref _starts, size);
                    Array.Resize(ref _lengths, size);
                }

                _starts[_count] = offset + at;
                _lengths[_count++] = match.Length;
            }

            return _time.GetTimestamp() <= end;
        }

        public readonly int Count => _count;

        // Moves the matches from the one given on by the CRLF breaks before their starts and inside them, from the offsets in the copy of
        // the shortened line feeds, as VS Code's findLineFeedCountBeforeOffset does.
        public readonly void MoveBack(int first, List<int> shortened)
        {
            for (int i = first; i < _count; i++)
            {
                int start = _starts[i];
                int before = Before(shortened, start);
                int inside = Before(shortened, start + _lengths[i]) - before;
                _starts[i] = start + before;
                _lengths[i] += inside;
            }
        }

        // The number of offsets below the one given.
        private static int Before(List<int> offsets, int offset)
        {
            int index = offsets.BinarySearch(offset);
            return index >= 0 ? index : ~index;
        }

        public readonly RegexFound End(RegexOutcome outcome) =>
            outcome == RegexOutcome.Found ? new(outcome, _starts, _lengths, _count) : new(outcome, [], [], 0);
    }
}

/// <summary>
/// A regular expression of the code field's search (row CE1b), interpreted, whose matches are limited in time. It is made with the
/// constructor of <see cref="Regex"/> that takes no options, and sets the limit itself: every constructor that takes
/// <see cref="RegexOptions"/> keeps the NonBacktracking engine in the executable, which this search never runs
/// (<c>.cursor/rules/aot.mdc</c>). The case and the lines are inline options of the pattern, <c>(?i)</c> and <c>(?m)</c>, which mean
/// the same as <see cref="RegexOptions.IgnoreCase"/> and <see cref="RegexOptions.Multiline"/>; the culture is the invariant one, as
/// every XylemUI app runs with the invariant globalization.
/// </summary>
internal sealed class TimedRegex : Regex
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimedRegex"/> class.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="matchCase">Whether an uppercase letter and its lowercase one differ.</param>
    /// <param name="spansLines">Whether the pattern is matched over the whole text, with <c>^</c> and <c>$</c> at each line.</param>
    /// <param name="limit">The longest time of one match.</param>
    /// <exception cref="ArgumentException">The pattern is not a regular expression.</exception>
    public TimedRegex(string pattern, bool matchCase, bool spansLines, TimeSpan limit)
        : base(Prefix(matchCase, spansLines) + pattern)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero);
        internalMatchTimeout = limit;
        SpansLines = spansLines;
    }

    /// <summary>
    /// Gets a value indicating whether the pattern is matched over the whole text, with <c>^</c> and <c>$</c> at each line.
    /// </summary>
    public bool SpansLines { get; }

    private static string Prefix(bool matchCase, bool spansLines) =>
        (matchCase, spansLines) switch
        {
            (true, false) => string.Empty,
            (true, true) => "(?m)",
            (false, false) => "(?i)",
            (false, true) => "(?im)",
        };
}
