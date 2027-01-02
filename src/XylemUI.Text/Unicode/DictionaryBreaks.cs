using System.Runtime.CompilerServices;

namespace XylemUI.Text.Unicode;

/// <summary>
/// The word breaks inside a run of Thai, Lao, Khmer, or Burmese (design §4.15, "切れ目を探す処理"): a port of the dictionary
/// engines of ICU4C (<c>icu4c/source/common/dictbe.cpp</c>, release-79.1, Unicode License V3; <c>LICENSE-ICU.txt</c>). The four
/// engines are one procedure with the sets of their script: of the words that start at a position, the one that the most words
/// follow (up to three), and a word the dictionary does not have joined to the one before it until a place where one may start.
/// </summary>
internal static class DictionaryBreaks
{
    // The constants of the engines, the same for the four (dictbe.cpp lines 179 to 198, 428 to 441, 625 to 638, and 818 to 831).
    // Every character of the runs is in the Basic Multilingual Plane, so the engines' lengths in code points and in code units
    // are the same.
    private const int Lookahead = 3;
    private const int RootCombineThreshold = 3;
    private const int PrefixCombineThreshold = 3;
    private const int MinWordSpan = 4;
    private const char Paiyannoi = '\u0E2F';
    private const char Maiyamok = '\u0E46';

    /// <summary>
    /// Returns the end of the run of a dictionary's characters that starts at a position, as ICU4C's <c>findBreaks</c>.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The position, whose character the dictionary reads.</param>
    /// <param name="dictionary">The dictionary of that character.</param>
    /// <returns>The end of the run.</returns>
    public static int RunEnd(ReadOnlySpan<char> text, int start, WordDictionary dictionary)
    {
        int end = start;
        while (end < text.Length && WordDictionaries.Of(text[end]) == dictionary)
        {
            end++;
        }

        return end;
    }

    /// <summary>
    /// Writes the word breaks inside a run of a dictionary's characters, in order, as ICU4C's <c>divideUpDictionaryRange</c>: not
    /// the run's start nor its end.
    /// </summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="text">The text.</param>
    /// <param name="rangeStart">The start of the run.</param>
    /// <param name="rangeEnd">The end of the run (<see cref="RunEnd"/>).</param>
    /// <param name="breaks">Where the breaks go; grown when it is full.</param>
    /// <param name="count">The number of breaks in it, which the call adds to.</param>
    public static void Find(WordDictionary dictionary, ReadOnlySpan<char> text, int rangeStart, int rangeEnd, ref int[] breaks, ref int count)
    {
        // Not enough characters for two words. Thai's engine counts the span's characters past its start and the others its length
        // (dictbe.cpp lines 240 to 244, 480, 673, and 879), so a Thai run needs one character more.
        if (rangeEnd - rangeStart < MinWordSpan + (dictionary == WordDictionary.Thai ? 1 : 0))
        {
            return;
        }

        int first = count;
        var words = default(PossibleWords);
        for (int i = 0; i < Lookahead; i++)
        {
            words[i].Offset = -1;
        }

        uint wordsFound = 0;
        int position = rangeStart;
        int current;
        while ((current = position) < rangeEnd)
        {
            int cpWordLength = 0;
            int cuWordLength = 0;
            ref PossibleWord word = ref words[(int)(wordsFound % Lookahead)];
            int candidates = word.Candidates(dictionary, text, ref position, rangeEnd);

            // Exactly one word: take it.
            if (candidates == 1)
            {
                cuWordLength = word.AcceptMarked(ref position);
                cpWordLength = cuWordLength;
                wordsFound++;
            }
            else if (candidates > 1)
            {
                // More than one: the one that the most words follow.
                if (position < rangeEnd)
                {
                    ref PossibleWord second = ref words[(int)((wordsFound + 1) % Lookahead)];
                    ref PossibleWord third = ref words[(int)((wordsFound + 2) % Lookahead)];
                    while (true)
                    {
                        if (second.Candidates(dictionary, text, ref position, rangeEnd) > 0)
                        {
                            // Followed by another word: the first is a good candidate.
                            word.MarkCurrent();
                            if (position >= rangeEnd)
                            {
                                break;
                            }

                            bool thirdFound = false;
                            while (true)
                            {
                                // A third word: stop at once.
                                if (third.Candidates(dictionary, text, ref position, rangeEnd) > 0)
                                {
                                    word.MarkCurrent();
                                    thirdFound = true;
                                    break;
                                }

                                if (!second.BackUp(ref position))
                                {
                                    break;
                                }
                            }

                            if (thirdFound)
                            {
                                break;
                            }
                        }

                        if (!word.BackUp(ref position))
                        {
                            break;
                        }
                    }
                }

                cuWordLength = word.AcceptMarked(ref position);
                cpWordLength = cuWordLength;
                wordsFound++;
            }

            // After a short word or none, a text that no word starts is joined to it, up to a place where one may start.
            if (position < rangeEnd && cpWordLength < RootCombineThreshold)
            {
                ref PossibleWord next = ref words[(int)(wordsFound % Lookahead)];
                if (next.Candidates(dictionary, text, ref position, rangeEnd) <= 0 && (cuWordLength == 0 || next.Prefix < PrefixCombineThreshold))
                {
                    int remaining = rangeEnd - (current + cuWordLength);
                    int chars = 0;
                    while (true)
                    {
                        char pc = text[position++];
                        chars++;
                        remaining--;
                        if (remaining <= 0)
                        {
                            break;
                        }

                        char uc = text[position];
                        if (EndsWord(dictionary, pc) && BeginsWord(dictionary, uc))
                        {
                            // Maybe: if a word of the dictionary starts there.
                            int found = words[(int)((wordsFound + 1) % Lookahead)].Candidates(dictionary, text, ref position, rangeEnd);
                            position = current + cuWordLength + chars;
                            if (found > 0)
                            {
                                break;
                            }
                        }
                    }

                    // A word for the text passed over, if there was none.
                    if (cuWordLength <= 0)
                    {
                        wordsFound++;
                    }

                    cuWordLength += chars;
                }
                else
                {
                    position = current + cuWordLength;
                }
            }

            // Never stop before a mark.
            while (position < rangeEnd && WordDictionaries.IsMark(dictionary, text[position]))
            {
                position++;
                cuWordLength++;
            }

            // Thai's suffixes, PAIYANNOI and MAIYAMOK, when no word follows.
            if (dictionary == WordDictionary.Thai && position < rangeEnd && cuWordLength > 0)
            {
                char uc;
                if (words[(int)(wordsFound % Lookahead)].Candidates(dictionary, text, ref position, rangeEnd) <= 0 && IsSuffix(uc = text[position]))
                {
                    if (uc == Paiyannoi && !IsSuffix(text[position - 1]))
                    {
                        position++;
                        cuWordLength++;
                        uc = position < text.Length ? text[position] : '\0';
                    }

                    if (uc == Maiyamok && text[position - 1] != Maiyamok)
                    {
                        position++;
                        cuWordLength++;
                    }
                }
                else
                {
                    position = current + cuWordLength;
                }
            }

            if (cuWordLength > 0)
            {
                Push(ref breaks, ref count, current + cuWordLength);
            }
        }

        // No break at the end of the run.
        if (count > first && breaks[count - 1] >= rangeEnd)
        {
            count--;
        }
    }

    private static void Push(ref int[] breaks, ref int count, int position)
    {
        if (count == breaks.Length)
        {
            Array.Resize(ref breaks, Math.Max(16, count * 2));
        }

        breaks[count++] = position;
    }

    private static bool IsSuffix(char c) => c is Paiyannoi or Maiyamok;

    // The characters a word may end with, of those of the dictionary (the engines' fEndWordSet).
    private static bool EndsWord(WordDictionary dictionary, char c) =>
        dictionary switch
        {
            WordDictionary.Thai => c is not ('\u0E31' or (>= '\u0E40' and <= '\u0E44')),
            WordDictionary.Lao => c is not (>= '\u0EC0' and <= '\u0EC4'),
            WordDictionary.Khmer => c != '\u17D2',
            _ => true,
        };

    // The characters a word may start with (the engines' fBeginWordSet).
    private static bool BeginsWord(WordDictionary dictionary, char c) =>
        dictionary switch
        {
            WordDictionary.Thai => c is (>= '\u0E01' and <= '\u0E2E') or (>= '\u0E40' and <= '\u0E44'),
            WordDictionary.Lao => c is (>= '\u0E81' and <= '\u0EAE') or (>= '\u0EDC' and <= '\u0EDD') or (>= '\u0EC0' and <= '\u0EC4'),
            WordDictionary.Khmer => c is >= '\u1780' and <= '\u17B3',
            _ => c is >= '\u1000' and <= '\u102A',
        };

    // The words that start at a position, as ICU4C's PossibleWord: their lengths, shortest first, the one looked at, and the one
    // preferred. The list of a position is kept until another position asks.
    private struct PossibleWord
    {
        public int Offset;
        public int Prefix;
        private int _count;
        private int _mark;
        private int _current;
        private Lengths _lengths;

        // The words at the position, the longest selected, with the position after it; the number of words.
        public int Candidates(WordDictionary dictionary, ReadOnlySpan<char> text, ref int position, int rangeEnd)
        {
            int start = position;
            if (start != Offset)
            {
                Offset = start;
                _count = WordDictionaries.Matches(dictionary, text[start..rangeEnd], _lengths, out Prefix);
            }

            if (_count > 0)
            {
                position = start + _lengths[_count - 1];
            }

            _current = _count - 1;
            _mark = _current;
            return _count;
        }

        // The marked word: the position after it, and its length.
        public readonly int AcceptMarked(ref int position)
        {
            position = Offset + _lengths[_mark];
            return _lengths[_mark];
        }

        // The next shorter word, with the position after it, if there is one.
        public bool BackUp(ref int position)
        {
            if (_current > 0)
            {
                position = Offset + _lengths[--_current];
                return true;
            }

            return false;
        }

        public void MarkCurrent() => _mark = _current;
    }

    [InlineArray(WordDictionaries.MaxMatches)]
    private struct Lengths
    {
        private int _element;
    }

    [InlineArray(Lookahead)]
    private struct PossibleWords
    {
        private PossibleWord _element;
    }
}
