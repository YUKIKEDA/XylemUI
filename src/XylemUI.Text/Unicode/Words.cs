using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using XylemUI.RecordTextSwitches.Text;

namespace XylemUI.Text.Unicode;

/// <summary>
/// Word boundaries (UAX #29, Unicode 18.0.0, the default rules WB1 to WB999; design §4.9, "The keys"): where a caret moves and a
/// deletion stops when a text field moves by word. With no dictionary, ideographs and hiragana are a word each, and a run of
/// katakana is one word.
/// </summary>
internal static class Words
{
    // The halves of the regional indicators (U+1F1E6 to U+1F1FF): U+D83C, and U+DDE6 to U+DDFF.
    private static readonly SearchValues<char> RegionalHalves = SearchValues.Create(
        "\uD83C\uDDE6\uDDE7\uDDE8\uDDE9\uDDEA\uDDEB\uDDEC\uDDED\uDDEE\uDDEF\uDDF0\uDDF1\uDDF2\uDDF3\uDDF4\uDDF5\uDDF6\uDDF7\uDDF8\uDDF9\uDDFA\uDDFB\uDDFC\uDDFD\uDDFE\uDDFF"
    );

    // What AsciiStarts reads an ASCII character as.
    private static readonly AsciiKind[] AsciiKinds = MakeAsciiKinds();

    // The last run of a dictionary's characters that RunBreaks cut on this thread, and its breaks.
    [ThreadStatic]
    private static char[]? _runText;

    [ThreadStatic]
    private static int _runLength;

    [ThreadStatic]
    private static int[]? _runBreaks;

    [ThreadStatic]
    private static int _runBreakCount;

    // Rises each time RunBreaks cuts another run, so that a WordRun knows whether the kept breaks are still its run's.
    [ThreadStatic]
    private static int _runVersion;

#if DEBUG
    // The characters RunBreaks has read on this thread, to find a run, compare it with the kept one, and cut it: tests count the
    // work of a walk through a long run with it.
    [ThreadStatic]
    private static long _runRead;

    // The steps searching the runs' breaks has taken on this thread: tests count with it that a walk takes a few a word.
    [ThreadStatic]
    private static long _runSteps;
#endif

#if DEBUG
    // The code points the rules have read on this thread: tests count the work of a walk with it. Only a debug build counts, so
    // that the shipped build has none of it.
    [ThreadStatic]
    private static long _read;
#endif

    /// <summary>
    /// Writes where the words of an ASCII part of a text start (<see cref="NextBoundary(ReadOnlySpan{char}, int)"/>, without the segments that are
    /// <see cref="IsSpaceOrPunctuation"/>), and stops at the first segment that the rules have to read: one with a character that is not
    /// ASCII in it or after it, one with a mark between two letters or digits ("a.b"), and the text's last.
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="start">A word boundary.</param>
    /// <param name="end">A word boundary after it, where the part ends.</param>
    /// <param name="into">Where the starts go, with room for one at each character.</param>
    /// <param name="count">The number of starts in it.</param>
    /// <returns>The boundary reached: the part's end, or the start of a segment that the rules have to read.</returns>
    public static int AsciiStarts(ReadOnlySpan<char> text, int start, int end, Span<int> into, ref int count)
    {
        ReadOnlySpan<AsciiKind> kinds = AsciiKinds;
        int found = count;
        int last = Math.Min(end, text.Length - 1);
        while (start < last && text[start] < kinds.Length)
        {
            AsciiKind kind = kinds[text[start]];
            int next = start + 1;
            if (kind == AsciiKind.Letter)
            {
                while (next < text.Length && text[next] < kinds.Length && (text[next] == '_' || kinds[text[next]] == AsciiKind.Letter))
                {
                    next++;
                }

                if (next == text.Length || text[next] >= kinds.Length)
                {
                    break;
                }

                // A mark in a word joins it to a letter or a digit after the mark, which may have marks of its own.
                if (
                    kinds[text[next]] == AsciiKind.Mark
                    && (next + 1 == text.Length || text[next + 1] >= kinds.Length || kinds[text[next + 1]] is AsciiKind.Letter or AsciiKind.Joiner)
                )
                {
                    break;
                }

                into[found++] = start;
            }
            else
            {
                while (text[start] == ' ' && next < text.Length && text[next] == ' ')
                {
                    next++;
                }

                if (kind == AsciiKind.Joiner || (next < text.Length && text[next] >= kinds.Length))
                {
                    break;
                }

                if (kind == AsciiKind.Symbol)
                {
                    into[found++] = start;
                }
            }

            start = next;
        }

        count = found;
        return start;
    }

    /// <summary>
    /// Returns the next word boundary after a boundary.
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="start">A word boundary: 0, or a position this method returned.</param>
    /// <returns>The next boundary; the text's length at its end.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is not inside the text.</exception>
    public static int NextBoundary(ReadOnlySpan<char> text, int start)
    {
        var run = default(WordRun);
        return NextBoundary(text, start, ref run);
    }

    /// <summary>
    /// Returns the next word boundary after a boundary, as <see cref="NextBoundary(ReadOnlySpan{char}, int)"/>, for a walk through a
    /// text that does not change during it: the run of Thai, Lao, Khmer, or Burmese that the walk is in is found and cut once, not at
    /// each word, so that a walk through a long run reads it a few times, not once a word (design §4.15).
    /// </summary>
    /// <param name="text">The text, in UTF-16; the same at each call of the walk.</param>
    /// <param name="start">A word boundary: 0, or a position this method returned.</param>
    /// <param name="run">The walk's run: <see langword="default"/> at the walk's start.</param>
    /// <returns>The next boundary; the text's length at its end.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is not inside the text.</exception>
    public static int NextBoundary(ReadOnlySpan<char> text, int start, ref WordRun run)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(start, text.Length);
        WordDictionary dictionary = WordDictionaries.Of(text[start]);
        if (dictionary == WordDictionary.None)
        {
            return RulesNextBoundary(text, start);
        }

        // In a run of Thai, Lao, Khmer, or Burmese, the words are the dictionary's (design §4.15). After the run's last break the
        // rules decide where the word that ends the run ends: at the run's end, or after the marks that follow it.
        ReadOnlySpan<int> breaks = RunBreaks(text, start, dictionary, ref run);
        int after = After(breaks, start - run.Start);
        return after < breaks.Length ? run.Start + breaks[after] : RulesNextBoundary(text, RulesAtOrBefore(text, run.End - 1));
    }

    // NextBoundary by the rules of UAX #29 alone.
    private static int RulesNextBoundary(ReadOnlySpan<char> text, int start)
    {
        uint first = At(text, start, out int length);
        int position = start + length;

        // What the rules read on the left: the code point just before the position as it is (WB3 to WB3d), the last code point
        // that WB4 does not skip and the one before it (WB6 to WB16), and the regional indicators that end the text so far.
        uint raw = first;
        WordBreak left = UnicodeData.Word(first);
        WordBreak beforeLeft = WordBreak.Other;
        int regional = left == WordBreak.Regional_Indicator ? 1 : 0;
        while (position < text.Length)
        {
            uint next = At(text, position, out length);
            WordBreak right = UnicodeData.Word(next);
            WordBreak rawLeft = UnicodeData.Word(raw);
            if (rawLeft == WordBreak.CR && right == WordBreak.LF)
            {
                // WB3
            }
            else if (rawLeft is WordBreak.Newline or WordBreak.CR or WordBreak.LF)
            {
                break; // WB3a
            }
            else if (right is WordBreak.Newline or WordBreak.CR or WordBreak.LF)
            {
                break; // WB3b
            }
            else if (rawLeft == WordBreak.ZWJ && UnicodeData.IsPictographic(next))
            {
                // WB3c
            }
            else if (rawLeft == WordBreak.WSegSpace && right == WordBreak.WSegSpace)
            {
                // WB3d
            }
            else if (right is WordBreak.Extend or WordBreak.Format or WordBreak.ZWJ)
            {
                // WB4: X (Extend | Format | ZWJ)* → X. The left the other rules read stays.
                raw = next;
                position += length;
                continue;
            }
            else if (IsBreak(beforeLeft, left, right, After(text, position + length), regional))
            {
                break;
            }

            raw = next;
            position += length;
            beforeLeft = left;
            left = right;
            regional = right == WordBreak.Regional_Indicator ? regional + 1 : 0;
        }

        return position;
    }

    /// <summary>
    /// Returns the word boundary before a position.
    /// </summary>
    /// <remarks>
    /// It finds the nearest boundary before the position from the code points around each position it tries, then walks the
    /// boundaries from it, so it takes time in proportion to the words just before the position, not to the line: a held
    /// Control+Left on a long line reads each word about once (Issue #2061).
    /// </remarks>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="index">The position, from 1 to the text's length.</param>
    /// <returns>The last boundary before the position: 0 if there is none other.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not from 1 to the text's length.</exception>
    public static int PreviousBoundary(ReadOnlySpan<char> text, int index)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(index, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, text.Length);
        WordDictionary dictionary = WordDictionaries.Of(text[index - 1]);
        if (dictionary != WordDictionary.None)
        {
            // The last of the run's start and its dictionary breaks before the position.
            var run = default(WordRun);
            ReadOnlySpan<int> breaks = RunBreaks(text, index - 1, dictionary, ref run);
            int before = After(breaks, index - 1 - run.Start) - 1;
            return before >= 0 ? run.Start + breaks[before] : RulesAtOrBefore(text, run.Start);
        }

        int previous = AtOrBefore(text, index - 1);
        for (int position = previous; position < index; )
        {
            previous = position;
            position = NextBoundary(text, position);
        }

        return previous;
    }

    /// <summary>
    /// Returns the word boundary at or before a position: where a walk with <see cref="NextBoundary(ReadOnlySpan{char}, int)"/> may start to find the words
    /// after the position, without reading the text before them (Issue #2061).
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="index">The position, from 0 to the text's length.</param>
    /// <returns>The position when it is a boundary; the last boundary before it otherwise.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the text.</exception>
    public static int AtOrBefore(ReadOnlySpan<char> text, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, text.Length);

        // Inside a run of Thai, Lao, Khmer, or Burmese: the last of its start and its dictionary breaks, with the run cut once.
        if (index > 0 && index < text.Length)
        {
            WordDictionary dictionary = WordDictionaries.Of(text[index]);
            if (dictionary != WordDictionary.None && WordDictionaries.Of(text[index - 1]) == dictionary)
            {
                var run = default(WordRun);
                ReadOnlySpan<int> breaks = RunBreaks(text, index, dictionary, ref run);
                int before = After(breaks, index - run.Start) - 1;
                return before >= 0 ? run.Start + breaks[before] : RulesAtOrBefore(text, run.Start);
            }
        }

        int position = index;
        while (!IsBoundary(text, position))
        {
            position--;
        }

        return position;
    }

    /// <summary>
    /// Returns whether a position is a word boundary, from the code points around it: the two on its sides as they are (WB3 to
    /// WB4), the two before it and the one after it that WB4 does not skip (WB6 to WB13b), and the regional indicators before it
    /// (WB15, WB16).
    /// </summary>
    /// <param name="text">The text, in UTF-16.</param>
    /// <param name="index">The position, from 0 to the text's length.</param>
    /// <returns><see langword="true"/> at the start, the end, and between two words; <see langword="false"/> inside a word and
    /// between the two halves of a surrogate pair.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the text.</exception>
    public static bool IsBoundary(ReadOnlySpan<char> text, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, text.Length);
        if (index == 0 || index == text.Length)
        {
            return true; // WB1, WB2
        }

        // Inside a run of Thai, Lao, Khmer, or Burmese, a boundary is one of the dictionary's breaks (design §4.15).
        WordDictionary dictionary = WordDictionaries.Of(text[index]);
        if (dictionary != WordDictionary.None && WordDictionaries.Of(text[index - 1]) == dictionary)
        {
            var run = default(WordRun);
            ReadOnlySpan<int> breaks = RunBreaks(text, index, dictionary, ref run);
            int after = After(breaks, index - run.Start);
            return after > 0 && breaks[after - 1] == index - run.Start;
        }

        return RulesIsBoundary(text, index);
    }

    // AtOrBefore by the rules of UAX #29 alone.
    private static int RulesAtOrBefore(ReadOnlySpan<char> text, int index)
    {
        int position = index;
        while (position > 0 && position < text.Length && !RulesIsBoundary(text, position))
        {
            position--;
        }

        return position;
    }

    // IsBoundary by the rules of UAX #29 alone, at a position inside the text.
    private static bool RulesIsBoundary(ReadOnlySpan<char> text, int index)
    {
        if (char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
        {
            return false;
        }

        int before = PreviousStart(text, index);
        uint raw = At(text, before, out _);
        uint next = At(text, index, out int length);
        WordBreak rawLeft = UnicodeData.Word(raw);
        WordBreak right = UnicodeData.Word(next);
        if (rawLeft == WordBreak.CR && right == WordBreak.LF)
        {
            return false; // WB3
        }

        if (rawLeft is WordBreak.Newline or WordBreak.CR or WordBreak.LF || right is WordBreak.Newline or WordBreak.CR or WordBreak.LF)
        {
            return true; // WB3a, WB3b
        }

        if (
            (rawLeft == WordBreak.ZWJ && UnicodeData.IsPictographic(next)) // WB3c
            || (rawLeft == WordBreak.WSegSpace && right == WordBreak.WSegSpace) // WB3d
            || right is WordBreak.Extend or WordBreak.Format or WordBreak.ZWJ // WB4
        )
        {
            return false;
        }

        (WordBreak left, int leftStart) = Skipped(text, before, rawLeft);
        WordBreak beforeLeft = WordBreak.Other;
        if (leftStart > 0)
        {
            int start = PreviousStart(text, leftStart);
            beforeLeft = Skipped(text, start, UnicodeData.Word(At(text, start, out _))).Word;
        }

        int regional = left == WordBreak.Regional_Indicator && right == WordBreak.Regional_Indicator ? RegionalBefore(text, index) : 0;
        return IsBreak(beforeLeft, left, right, After(text, index + length), regional);
    }

#if DEBUG
    /// <summary>
    /// Gets the code points the rules have read on this thread, for the tests that check that a walk by word reads each word about
    /// once; in a debug build only.
    /// </summary>
    internal static long CodePointsRead => _read;

    /// <summary>
    /// Gets the characters that finding, comparing, and cutting the runs of Thai, Lao, Khmer, and Burmese have read on this thread;
    /// in a debug build only.
    /// </summary>
    internal static long RunCharactersRead => _runRead;

    /// <summary>
    /// Gets the steps that searching the breaks of the runs of Thai, Lao, Khmer, and Burmese has taken on this thread; in a debug
    /// build only.
    /// </summary>
    internal static long RunBreakSteps => _runSteps;
#endif

    // The index of the first of a run's breaks, which rise, that is after a position relative to the run's start; the count of the
    // breaks when none is. A binary search, so that a walk or a move by word through a long run takes a few steps a word.
    private static int After(ReadOnlySpan<int> breaks, int relative)
    {
        int low = 0;
        int high = breaks.Length;
        while (low < high)
        {
#if DEBUG
            _runSteps++;
#endif
            int middle = (int)((uint)(low + high) >> 1);
            if (breaks[middle] <= relative)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    // The dictionary breaks of the run of a dictionary's characters around a position, relative to the run's start, and the run.
    // A walk's run that holds the position and whose breaks are still the kept ones is taken as it is. Otherwise the run is found,
    // and the last run cut on this thread, kept with its characters, is compared with it: a held Control+Right, or the word starts
    // of a line walked again, reuse its breaks (design §4.15, "単語の移動と選択").
    private static ReadOnlySpan<int> RunBreaks(ReadOnlySpan<char> text, int index, WordDictionary dictionary, ref WordRun run)
    {
        if (run.Version != 0 && run.Version == _runVersion && index >= run.Start && index < run.End)
        {
            return (_runBreaks ?? []).AsSpan(0, _runBreakCount);
        }

        int runStart = index;
        while (runStart > 0 && WordDictionaries.Of(text[runStart - 1]) == dictionary)
        {
            runStart--;
        }

        int runEnd = DictionaryBreaks.RunEnd(text, index, dictionary);
        ReadOnlySpan<char> characters = text[runStart..runEnd];
#if DEBUG
        _runRead += 2 * characters.Length;
#endif
        char[] kept = _runText ??= new char[64];
        int[] breaks = _runBreaks ??= new int[16];
        if (_runVersion == 0 || !characters.SequenceEqual(kept.AsSpan(0, _runLength)))
        {
            if (kept.Length < characters.Length)
            {
                kept = _runText = new char[Math.Max(characters.Length, kept.Length * 2)];
            }

            characters.CopyTo(kept);
            _runLength = characters.Length;
            int count = 0;
            DictionaryBreaks.Find(dictionary, characters, 0, characters.Length, ref breaks, ref count);
            _runBreaks = breaks;
            _runBreakCount = count;
            _runVersion++;
#if DEBUG
            _runRead += characters.Length;
#endif
        }

        run = new WordRun(runStart, runEnd, _runVersion);
        return breaks.AsSpan(0, _runBreakCount);
    }

    // The properties of the code point at a position, counted in a debug build.
    private static uint At(ReadOnlySpan<char> text, int index, out int length)
    {
#if DEBUG
        _read++;
#endif
        return UnicodeData.Properties(UnicodeData.CodePointAt(text, index, out length));
    }

    // The start of the code point that ends at `index`.
    private static int PreviousStart(ReadOnlySpan<char> text, int index) =>
        index >= 2 && char.IsLowSurrogate(text[index - 1]) && char.IsHighSurrogate(text[index - 2]) ? index - 2 : index - 1;

    // The code point WB4 leaves for the one at a position, of the given word break, and where it starts: the code point itself, or
    // the last before it that is not Extend, Format, or ZWJ. WB4 does not reach over the text's start or a line break: the first of
    // the run after it is then its own.
    private static (WordBreak Word, int Start) Skipped(ReadOnlySpan<char> text, int start, WordBreak word)
    {
        while (word is WordBreak.Extend or WordBreak.Format or WordBreak.ZWJ && start > 0)
        {
            int previous = PreviousStart(text, start);
            WordBreak before = UnicodeData.Word(At(text, previous, out _));
            if (before is WordBreak.Newline or WordBreak.CR or WordBreak.LF)
            {
                break;
            }

            (word, start) = (before, previous);
        }

        return (word, start);
    }

    // The regional indicators that end the text before a position, as WB4 leaves them (Extend, Format, and ZWJ between them are
    // skipped). A run of nothing but regional indicators is counted with a vectorized search; a run with others between them is
    // read a code point at a time.
    private static int RegionalBefore(ReadOnlySpan<char> text, int index)
    {
        int from = text[..index].LastIndexOfAnyExcept(RegionalHalves) + 1;
        ReadOnlySpan<char> run = text[from..index];
        if (
            BitConverter.IsLittleEndian
            && run.Length > 0
            && run.Length % 2 == 0
            && (
                from == 0
                || UnicodeData.Word(At(text, PreviousStart(text, from), out _)) is not (WordBreak.Extend or WordBreak.Format or WordBreak.ZWJ)
            )
            && MemoryMarshal.Cast<char, uint>(run).IndexOfAnyExceptInRange(0xDDE6D83Cu, 0xDDFFD83Cu) < 0
            && run.Count('\uD83C') == run.Length / 2
        )
        {
            // Each pair of halves is one regional indicator: the high half of every one is in its first half.
            return run.Length / 2;
        }

        int count = 0;
        for (int k = index; k > 0; )
        {
            int start = PreviousStart(text, k);
            WordBreak word = UnicodeData.Word(At(text, start, out _));
            if (word == WordBreak.Regional_Indicator)
            {
                count++;
            }
            else if (word is not (WordBreak.Extend or WordBreak.Format or WordBreak.ZWJ))
            {
                break;
            }

            k = start;
        }

        return count;
    }

    // The word break of the first code point at or after a position that WB4 does not skip; Other at the end.
    private static WordBreak After(ReadOnlySpan<char> text, int position)
    {
        while (position < text.Length)
        {
            WordBreak word = UnicodeData.Word(At(text, position, out int length));
            if (word is not (WordBreak.Extend or WordBreak.Format or WordBreak.ZWJ))
            {
                return word;
            }

            position += length;
        }

        return WordBreak.Other;
    }

    // Rules WB5 to WB999 between the left and the right that WB4 leaves, with the one before the left, the one after the right, and
    // the regional indicators that end the left.
    private static bool IsBreak(WordBreak beforeLeft, WordBreak left, WordBreak right, WordBreak afterRight, int regional)
    {
        if (IsLetter(left) && IsLetter(right))
        {
            return false; // WB5
        }

        if (IsLetter(left) && IsMidLetter(right) && IsLetter(afterRight))
        {
            return false; // WB6
        }

        if (IsLetter(beforeLeft) && IsMidLetter(left) && IsLetter(right))
        {
            return false; // WB7
        }

        if (left == WordBreak.Hebrew_Letter && right == WordBreak.Single_Quote)
        {
            return false; // WB7a
        }

        if (left == WordBreak.Hebrew_Letter && right == WordBreak.Double_Quote && afterRight == WordBreak.Hebrew_Letter)
        {
            return false; // WB7b
        }

        if (beforeLeft == WordBreak.Hebrew_Letter && left == WordBreak.Double_Quote && right == WordBreak.Hebrew_Letter)
        {
            return false; // WB7c
        }

        if (
            (left == WordBreak.Numeric || IsLetter(left))
            && (right == WordBreak.Numeric || IsLetter(right))
            && (left == WordBreak.Numeric || right == WordBreak.Numeric)
        )
        {
            return false; // WB8, WB9, WB10
        }

        if (beforeLeft == WordBreak.Numeric && IsMidNumber(left) && right == WordBreak.Numeric)
        {
            return false; // WB11
        }

        if (left == WordBreak.Numeric && IsMidNumber(right) && afterRight == WordBreak.Numeric)
        {
            return false; // WB12
        }

        if (left == WordBreak.Katakana && right == WordBreak.Katakana)
        {
            return false; // WB13
        }

        if ((IsLetter(left) || left is WordBreak.Numeric or WordBreak.Katakana or WordBreak.ExtendNumLet) && right == WordBreak.ExtendNumLet)
        {
            return false; // WB13a
        }

        if (left == WordBreak.ExtendNumLet && (IsLetter(right) || right is WordBreak.Numeric or WordBreak.Katakana))
        {
            return false; // WB13b
        }

        // WB15, WB16: a pair of regional indicators is one word. WB999 breaks everywhere else.
        return !(right == WordBreak.Regional_Indicator && regional % 2 == 1);
    }

    // AHLetter.
    private static bool IsLetter(WordBreak word) => word is WordBreak.ALetter or WordBreak.Hebrew_Letter;

    // MidLetter | MidNumLetQ.
    private static bool IsMidLetter(WordBreak word) => word is WordBreak.MidLetter or WordBreak.MidNumLet or WordBreak.Single_Quote;

    // MidNum | MidNumLetQ.
    private static bool IsMidNumber(WordBreak word) => word is WordBreak.MidNum or WordBreak.MidNumLet or WordBreak.Single_Quote;

    /// <summary>
    /// Returns whether a segment between two word boundaries is spaces and punctuation alone: a segment that a move by word passes
    /// over, as Flutter's <c>moveByWordBoundary</c> does (<c>text_painter.dart</c> lines 228 to 268).
    /// </summary>
    /// <param name="segment">The segment, in UTF-16.</param>
    /// <returns><see langword="true"/> when no code point of it is other than a space or punctuation.</returns>
    public static bool IsSpaceOrPunctuation(ReadOnlySpan<char> segment)
    {
        foreach (Rune rune in segment.EnumerateRunes())
        {
            if (!Rune.IsWhiteSpace(rune) && !Rune.IsPunctuation(rune))
            {
                return false;
            }
        }

        return true;
    }

    private static AsciiKind[] MakeAsciiKinds()
    {
        var kinds = new AsciiKind[128];
        for (int i = 0; i < kinds.Length; i++)
        {
            char c = (char)i;
            kinds[i] = c switch
            {
                // CR stays with the LF after it, and an underscore with the letters on its sides.
                '\r' or '_' => AsciiKind.Joiner,
                ':' or '.' or ',' or ';' or '\'' or '"' => AsciiKind.Mark,
                _ when char.IsAsciiLetterOrDigit(c) => AsciiKind.Letter,
                _ when char.IsWhiteSpace(c) || char.IsPunctuation(c) => AsciiKind.Gap,
                _ => AsciiKind.Symbol,
            };
        }

        return kinds;
    }

    private enum AsciiKind : byte
    {
        // A space, a control that is one, or punctuation: no word, and a segment of its own but for a run of spaces.
        Gap,

        // Punctuation that may stand inside a word.
        Mark,

        // A letter or a digit.
        Letter,

        // What joins the character after it.
        Joiner,

        // Any other character: a word of its own.
        Symbol,
    }
}

/// <summary>
/// The run of Thai, Lao, Khmer, or Burmese that a walk by word is in (<see cref="Words.NextBoundary(ReadOnlySpan{char}, int, ref WordRun)"/>):
/// where it starts and ends, and which cut of the thread's kept run its breaks are.
/// </summary>
/// <param name="Start">The run's start.</param>
/// <param name="End">The run's end.</param>
/// <param name="Version">The cut of the kept run; 0 for no run.</param>
internal readonly record struct WordRun(int Start, int End, int Version)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "WordRun";
        }

        var text = RecordText.Begin("WordRun");
        return RecordText.End(text, PrintMembers(text));
    }
}
