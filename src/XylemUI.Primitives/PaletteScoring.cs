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

    private const int MatchPoints = 16;

    // A gap costs 3 for its first character and 1 for each one after it: its length and 2 more.
    private const int GapOpening = 2;

    private const int LeastRunBonus = 4;
    private const int LeastBonusThatRaisesARun = 8;

    // How the path kept at a position came there. Neither Adjacent nor FromFirst: from the last Leads of the word's character before it
    // that lies left of the gap.
    private const byte Adjacent = 1;
    private const byte FromFirst = 2;

    // The position is a better start for a gap than every position left of it.
    private const byte Leads = 4;

    // The paths of one character of the word, by position; the next character's take their place.
    private readonly Ending[] _endings = new Ending[longestText];

    // The marks above, one row of the text's length for each character of the word.
    private readonly byte[] _marks = new byte[longestText * MaxWord];

    private enum Kind
    {
        Lower,
        Upper,
        Letter,
        Digit,
        Space,
        Separator,
        Symbol,
    }

    // The design's table: a row for the kind of the character before, a column for the kind of the character, in the order of Kind.
    // csharpier-ignore
    private static ReadOnlySpan<byte> BonusTable =>
        [
            0, 5, 0, 5, 10, 0, 8, // Lower
            0, 0, 0, 5, 10, 0, 8, // Upper
            0, 0, 0, 5, 10, 0, 8, // Letter
            0, 0, 0, 0, 10, 0, 8, // Digit
            10, 10, 10, 10, 10, 0, 8, // Space
            9, 9, 9, 9, 10, 0, 8, // Separator
            8, 8, 8, 8, 10, 0, 8, // Symbol
        ];

    /// <summary>
    /// Writes the bonus of each character of a text, which depends on its kind and on the kind of the character before it alone.
    /// </summary>
    /// <param name="text">The text as it is shown, before it is folded to lower case or read without its marks.</param>
    /// <param name="bonuses">Receives the bonuses; as long as <paramref name="text"/>.</param>
    internal static void WriteBonuses(ReadOnlySpan<char> text, Span<byte> bonuses)
    {
        const int Kinds = (int)Kind.Symbol + 1;
        Kind before = Kind.Space;
        for (int i = 0; i < text.Length; i++)
        {
            Kind kind = KindOf(text[i]);
            bonuses[i] = BonusTable[((int)before * Kinds) + (int)kind];
            before = kind;
        }
    }

    /// <summary>
    /// Scores a word in a text on the best path, and writes the positions it matched.
    /// </summary>
    /// <param name="word">The word, in lower case; at least one character.</param>
    /// <param name="text">The text, in lower case, and read without its marks when the word is compared that way: a character of the
    /// word matches an equal one.</param>
    /// <param name="bonuses">The bonuses of the text (<see cref="WriteBonuses"/>).</param>
    /// <param name="path">Receives the position in <paramref name="text"/> of each of the word's first <see cref="MaxWord"/> characters,
    /// in order, when the word matches; at least that long. What it holds after a word that does not match means nothing.</param>
    /// <param name="score">The points, before the reductions for case and for length; 0 when the word does not match.</param>
    /// <returns>Whether the word matches the text.</returns>
    internal bool TryScore(ReadOnlySpan<char> word, ReadOnlySpan<char> text, ReadOnlySpan<byte> bonuses, Span<int> path, out int score)
    {
        score = 0;
        if (word.Length > text.Length || !TryFirstPlaces(word, text, path))
        {
            return false;
        }

        score = word.Length switch
        {
            1 => ScoreCharacter(word[0], text, bonuses, path),
            <= MaxWord => ScoreBestPath(word, text, bonuses, path),
            _ => ScoreFirstPlaces(word, text, bonuses),
        };
        return true;
    }

    // Finds each character of the word at its first place after the one before it, which is all that a match asks for.
    private static bool TryFirstPlaces(ReadOnlySpan<char> word, ReadOnlySpan<char> text, Span<int> path)
    {
        int next = 0;
        for (int i = 0; i < word.Length; i++)
        {
            int skipped = text[next..].IndexOf(word[i]);
            if (skipped < 0)
            {
                return false;
            }

            next += skipped;
            if (i < MaxWord)
            {
                path[i] = next;
            }

            next++;
        }

        return true;
    }

    private static int ScoreCharacter(char character, ReadOnlySpan<char> text, ReadOnlySpan<byte> bonuses, Span<int> path)
    {
        int best = path[0];
        for (int at = best + 1; at < text.Length; at++)
        {
            if (text[at] == character && bonuses[at] > bonuses[best])
            {
                best = at;
            }
        }

        path[0] = best;
        return Ending.AtStart(bonuses[best]).Points;
    }

    private static int ScoreFirstPlaces(ReadOnlySpan<char> word, ReadOnlySpan<char> text, ReadOnlySpan<byte> bonuses)
    {
        int at = text.IndexOf(word[0]);
        var ending = Ending.AtStart(bonuses[at]);
        for (int i = 1; i < word.Length; i++)
        {
            int skipped = text[(at + 1)..].IndexOf(word[i]);
            at += skipped + 1;
            ending = skipped == 0 ? ending.Continued(bonuses[at]) : Ending.AfterGap(Math.Max(0, ending.Points - skipped - GapOpening), bonuses[at]);
        }

        return ending.Points;
    }

    private static Kind KindOf(char c)
    {
        if (char.IsAscii(c))
        {
            return c switch
            {
                >= 'a' and <= 'z' => Kind.Lower,
                >= 'A' and <= 'Z' => Kind.Upper,
                >= '0' and <= '9' => Kind.Digit,
                ' ' or '\t' or '\n' or '\f' or '\r' => Kind.Space,
                '/' or ',' or ':' or ';' or '|' => Kind.Separator,
                _ => Kind.Symbol,
            };
        }

        return char.IsLower(c) ? Kind.Lower
            : char.IsUpper(c) ? Kind.Upper
            : char.IsNumber(c) ? Kind.Digit
            : char.IsLetter(c) ? Kind.Letter
            : char.IsWhiteSpace(c) ? Kind.Space
            : Kind.Symbol;
    }

    // Keeps one path for each pair of a character of the word and a position, one character of the word at a time. The path comes in with
    // the first places, and leaves with the positions of the path taken.
    private int ScoreBestPath(ReadOnlySpan<char> word, ReadOnlySpan<char> text, ReadOnlySpan<byte> bonuses, Span<int> path)
    {
        Span<Ending> endings = _endings.AsSpan(0, text.Length);

        // The last position that leaves room for the rest of the word.
        int last = text.Length - word.Length;
        for (int at = path[0]; at <= last; at++)
        {
            endings[at] = text[at] == word[0] ? Ending.AtStart(bonuses[at]) : default;
        }

        _marks.AsSpan(path[0], last + 1 - path[0]).Clear();
        for (int i = 1; i < word.Length; i++)
        {
            last++;
            Advance(
                word[i],
                path[i - 1],
                text[..(last + 1)],
                bonuses,
                endings,
                _marks.AsSpan((i - 1) * text.Length, text.Length),
                _marks.AsSpan(i * text.Length, text.Length)
            );
        }

        int end = path[word.Length - 1];
        for (int at = end + 1; at < text.Length; at++)
        {
            if (endings[at].Points >= endings[end].Points)
            {
                end = at;
            }
        }

        int score = endings[end].Points;
        TraceBack(word.Length, text.Length, end, path);
        return score;
    }

    // Replaces the endings of the character before with those of this one. "first" is the leftmost ending of the character before.
    private static void Advance(
        char character,
        int first,
        ReadOnlySpan<char> text,
        ReadOnlySpan<byte> bonuses,
        Span<Ending> endings,
        Span<byte> marksBefore,
        Span<byte> marks
    )
    {
        // The ending of the character before just left of the position; its own place is already written over.
        Ending left = endings[first];

        // Of the endings with at least one character between them and the position, the most points a gap leaves, counted as if the gap
        // reached back to the start of the text: a gap costs 1 for each character, so the order of two endings is the same at every
        // position to their right. 0 while there is none.
        int lead = 0;
        for (int at = first + 1; at < text.Length; at++)
        {
            Ending above = endings[at];
            Ending ending = default;
            byte mark = 0;
            if (text[at] == character)
            {
                if (lead > 0)
                {
                    // The gap is at - 1 - k characters for an ending at k, and lead holds its points + k.
                    int rest = lead - (at - 1) - GapOpening;
                    mark = rest > 0 ? (byte)0 : FromFirst;
                    ending = Ending.AfterGap(Math.Max(0, rest), bonuses[at]);
                }

                if (left.Points > 0)
                {
                    Ending continued = left.Continued(bonuses[at]);
                    if (continued.Points > ending.Points)
                    {
                        ending = continued;
                        mark = Adjacent;
                    }
                }
            }

            endings[at] = ending;
            marks[at] = mark;
            if (left.Points > 0 && left.Points + at - 1 > lead)
            {
                lead = left.Points + at - 1;
                marksBefore[at - 1] |= Leads;
            }

            left = above;
        }
    }

    // Follows the marks from the last character's position to the first's. path[i] is the first place of a character until it is written.
    private void TraceBack(int wordLength, int textLength, int end, Span<int> path)
    {
        int at = end;
        for (int i = wordLength - 1; i > 0; i--)
        {
            byte mark = _marks[(i * textLength) + at];
            path[i] = at;
            if ((mark & Adjacent) != 0)
            {
                at--;
            }
            else if ((mark & FromFirst) != 0)
            {
                // Every start of the gap leaves 0, and the leftmost one is taken.
                at = path[i - 1];
            }
            else
            {
                ReadOnlySpan<byte> before = _marks.AsSpan((i - 1) * textLength, textLength);
                at -= 2;
                while ((before[at] & Leads) == 0)
                {
                    at--;
                }
            }
        }

        path[0] = at;
    }

    // A path up to one of its characters: its points, and the bonus it carries for a character that follows without a gap. A path has at
    // least 16 points, so 0 means that no path ends here.
    private readonly struct Ending(int points, int runBonus)
    {
        internal int Points { get; } = points;

        private int RunBonus { get; } = runBonus;

        internal static Ending AtStart(int bonus) => new(MatchPoints + (2 * bonus), bonus);

        internal static Ending AfterGap(int left, int bonus) => new(left + MatchPoints + bonus, bonus);

        internal Ending Continued(int bonus)
        {
            int run = Math.Max(RunBonus, LeastRunBonus);
            if (bonus >= LeastBonusThatRaisesARun)
            {
                run = Math.Max(run, bonus);
            }

            return new(Points + MatchPoints + Math.Max(run, bonus), run);
        }
    }
}
