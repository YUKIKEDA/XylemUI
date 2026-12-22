using XylemUI.Testing;

namespace XylemUI.Primitives.Tests;

// The scoring of the command palette's fuzzy search (design §13.1, "The command palette", "The fuzzy search"): the bonus table, the
// points of a path, the path taken and its ties, the long words, a comparison with a slow search that follows the design's sentences one
// by one, and no allocation. The expected values are worked out from the design by hand; the remarks show the sums.
public sealed class PaletteScoringTests
{
    private const string Lower = "azéß";
    private const string Upper = "AZÉ";
    private const string Letter = "あ漢";
    private const string Digit = "09½５";
    private const string Space = " \t\n\f\r\u0085\u00A0\u3000";
    private const string Separator = "/,:;|";

    // Punctuation, control characters, Japanese punctuation, a combining mark, and the two halves of an emoji.
    private const string Symbol = "-_.\\\v\0\u007F、・\u0301\uD83D\uDE00";

    /// <summary>
    /// Each pair of kinds has the bonus of the design's table, whichever characters of the two kinds stand for them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Samples of each of the seven kinds, ASCII and not.
    ///
    /// Steps:
    /// - For each sample of the kind before, and each sample of each kind, write the bonuses of the two characters.
    ///
    /// Expected:
    /// - The second character's bonus is the one in the table's row, in the order lower case, upper case, letter, digit, space,
    ///   separator, symbol.
    /// </remarks>
    /// <param name="before">The samples of the kind before.</param>
    /// <param name="row">The table's row.</param>
    [Theory]
    [InlineData(Space, new[] { 10, 10, 10, 10, 10, 0, 8 })]
    [InlineData(Separator, new[] { 9, 9, 9, 9, 10, 0, 8 })]
    [InlineData(Symbol, new[] { 8, 8, 8, 8, 10, 0, 8 })]
    [InlineData(Lower, new[] { 0, 5, 0, 5, 10, 0, 8 })]
    [InlineData(Upper, new[] { 0, 0, 0, 5, 10, 0, 8 })]
    [InlineData(Letter, new[] { 0, 0, 0, 5, 10, 0, 8 })]
    [InlineData(Digit, new[] { 0, 0, 0, 0, 10, 0, 8 })]
    public void WriteBonuses_EachPairOfKinds_FollowsTheTable(string before, int[] row)
    {
        string[] kinds = [Lower, Upper, Letter, Digit, Space, Separator, Symbol];
        foreach (char first in before)
        {
            for (int kind = 0; kind < kinds.Length; kind++)
            {
                foreach (char second in kinds[kind])
                {
                    byte bonus = Bonuses($"{first}{second}")[1];
                    Assert.True(row[kind] == bonus, $"U+{(int)first:X4} U+{(int)second:X4}: {bonus}, not {row[kind]}");
                }
            }
        }
    }

    /// <summary>
    /// The first character of a text counts as one after a space.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One text of one character for each sample of each kind.
    ///
    /// Steps:
    /// - Write its bonus.
    ///
    /// Expected:
    /// - The table's row of the space: 0 for a separator, 8 for a symbol, 10 for the others.
    /// </remarks>
    [Fact]
    public void WriteBonuses_TheFirstCharacter_CountsAsAfterASpace()
    {
        Assert.All(Lower + Upper + Letter + Digit + Space, static c => Assert.Equal(10, Bonuses($"{c}")[0]));
        Assert.All(Separator, static c => Assert.Equal(0, Bonuses($"{c}")[0]));
        Assert.All(Symbol, static c => Assert.Equal(8, Bonuses($"{c}")[0]));
    }

    /// <summary>
    /// The points of a path are summed from the left: twice the first bonus, the gap's cost down to 0, and the bonus of a run.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A word and a text with one path that the rule under test decides.
    ///
    /// Steps:
    /// - Score the word.
    ///
    /// Expected:
    /// - The design's examples: 36 − 8 + 26 = 54, and 36 + 26 = 62.
    /// - A run carries the first bonus once (<c>ab</c>: 36 + 26), and at least 4 (<c>xab</c>: 16 + 20); what lies before and after the
    ///   path costs nothing (<c>xxxxabxxxx</c>).
    /// - A bonus of 5 counts for its own character and not for the next (<c>xaBc</c>: 16 + 21 + 20).
    /// - A bonus of 8 raises the run (<c>xa-bc</c>: 16 + 24 + 24 + 24), and does not lower one of 10 (<c>a-b</c>: 36 + 26 + 26).
    /// - A gap costs 3, then 1 for each further character (36 − 3 + 16, 36 − 4 + 16), and stops at 0: 33 characters leave 1, 34 leave
    ///   0, and 40 leave 0.
    /// - A gap starts the run again at its character's bonus (<c>ax-bc</c>: 36 − 4 + 24 + 24; <c>axbc</c>: 36 − 3 + 16 + 20).
    /// </remarks>
    /// <param name="word">The word.</param>
    /// <param name="text">The text; <c>{n}</c> stands for n characters <c>x</c>.</param>
    /// <param name="points">The points.</param>
    /// <param name="path">The positions.</param>
    [Theory]
    [InlineData("sa", "editor: select all", 54, new[] { 8, 15 })]
    [InlineData("sa", "editor: save", 62, new[] { 8, 9 })]
    [InlineData("ab", "ab", 62, new[] { 0, 1 })]
    [InlineData("ab", "xab", 36, new[] { 1, 2 })]
    [InlineData("ab", "xxxxabxxxx", 36, new[] { 4, 5 })]
    [InlineData("abc", "xaBc", 57, new[] { 1, 2, 3 })]
    [InlineData("a-bc", "xa-bc", 88, new[] { 1, 2, 3, 4 })]
    [InlineData("a-b", "a-b", 88, new[] { 0, 1, 2 })]
    [InlineData("ab", "axb", 49, new[] { 0, 2 })]
    [InlineData("ab", "axxb", 48, new[] { 0, 3 })]
    [InlineData("ab", "a{33}b", 17, new[] { 0, 34 })]
    [InlineData("ab", "a{34}b", 16, new[] { 0, 35 })]
    [InlineData("ab", "a{40}b", 16, new[] { 0, 41 })]
    [InlineData("abc", "ax-bc", 80, new[] { 0, 3, 4 })]
    [InlineData("abc", "axbc", 69, new[] { 0, 2, 3 })]
    public void TryScore_ThePointsOfAPath_AreSummedFromTheLeft(string word, string text, int points, int[] path) =>
        AssertScore(word, Expand(text), points, path);

    /// <summary>
    /// Of the paths to one position the one with more points is kept, and each tie goes the way the design names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A word and a text where the rule under test decides the path.
    ///
    /// Steps:
    /// - Score the word.
    ///
    /// Expected:
    /// - <c>ab</c> in <c>axx ab</c>: the start of the word (36 + 26), not the first <c>a</c>.
    /// - A run and a gap with the same points: the gap. <c>a-a </c> has 36 − 4 + 26 = 58 from the first <c>a</c> and 32 + 26 = 58 from
    ///   the second.
    /// - Two gaps with the same points: the one from the left. <c>axx-axb</c> leaves 36 − 7 = 29 and 32 − 3 = 29.
    /// - Two gaps that both leave 0: the one from the left, where the right one would be higher below 0, and where it is 0 exactly.
    /// - Two last positions with the same points: the right one. <c>a-b b</c> has 36 − 3 + 24 = 57 and 36 − 5 + 26 = 57.
    /// - The path with more points is kept although the other carries a higher run: <c>axAbcd</c> keeps 36 − 4 + 16 = 48 over 26 + 21 =
    ///   47 at the <c>b</c>, and ends with 48 + 20 + 20 = 88, not 47 + 21 + 21 = 89.
    /// </remarks>
    /// <param name="word">The word.</param>
    /// <param name="text">The text; <c>{n}</c> stands for n characters <c>x</c>.</param>
    /// <param name="points">The points.</param>
    /// <param name="path">The positions.</param>
    [Theory]
    [InlineData("ab", "axx ab", 62, new[] { 4, 5 })]
    [InlineData("a ", "a-a ", 58, new[] { 0, 3 })]
    [InlineData("ab", "axx-axb", 45, new[] { 0, 6 })]
    [InlineData("ab", "a{29}a{19}b", 16, new[] { 0, 50 })]
    [InlineData("ab", "a{34}a{14}b", 16, new[] { 0, 50 })]
    [InlineData("ab", "a-b b", 57, new[] { 0, 4 })]
    [InlineData("abcd", "axAbcd", 88, new[] { 0, 3, 4, 5 })]
    public void TryScore_SeveralPaths_KeepsTheOneTheDesignNames(string word, string text, int points, int[] path) =>
        AssertScore(word, Expand(text), points, path);

    /// <summary>
    /// A word of one character takes the position with the most points, and the left one of two that are equal.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Texts that hold <c>a</c> at several positions.
    ///
    /// Steps:
    /// - Score <c>a</c>.
    ///
    /// Expected:
    /// - 16 and twice the bonus: 36 after the space, 32 after the symbol, 16 within a word; the leftmost of the best.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="points">The points.</param>
    /// <param name="at">The position.</param>
    [Theory]
    [InlineData("xa-a a", 36, 5)]
    [InlineData("a a", 36, 0)]
    [InlineData("xa-a-a", 32, 3)]
    [InlineData("xaxa", 16, 1)]
    [InlineData("a", 36, 0)]
    public void TryScore_OneCharacter_TakesTheBestPositionFromTheLeft(string text, int points, int at) => AssertScore("a", text, points, [at]);

    /// <summary>
    /// A word whose characters are not all in the text in its order does not match, and has no points.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A word out of order, one with a character too many, one missing from the text, one longer than the text (of 2 and of 65
    ///   characters), and an empty text.
    ///
    /// Steps:
    /// - Score the word.
    ///
    /// Expected:
    /// - <see langword="false"/>, and 0 points.
    /// </remarks>
    /// <param name="word">The word; <c>{n}</c> stands for n characters <c>x</c>.</param>
    /// <param name="text">The text, written the same way.</param>
    [Theory]
    [InlineData("ba", "ab")]
    [InlineData("aa", "xax")]
    [InlineData("c", "ab")]
    [InlineData("ab", "a")]
    [InlineData("{65}", "{64}")]
    [InlineData("{65}", "{64}ab")]
    [InlineData("a", "")]
    public void TryScore_ACharacterIsMissing_DoesNotMatch(string word, string text)
    {
        word = Expand(word);
        text = Expand(text);
        var scoring = new PaletteScoring(Math.Max(1, text.Length));

        Assert.False(scoring.TryScore(word, text, Bonuses(text), new int[PaletteScoring.MaxWord], out int score));
        Assert.Equal(0, score);
    }

    /// <summary>
    /// A word of 64 characters is scored on the best path, and one of 65 on the first places, with the positions of its first 64.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text <c>xa a</c> followed by 64 characters <c>b</c>, which is as long as the longest text; a path of 64 positions.
    ///
    /// Steps:
    /// - Score <c>a</c> followed by 63 characters <c>b</c>, then by 64.
    ///
    /// Expected:
    /// - 64: from the <c>a</c> after the space, 36 + 63 × 26 = 1,674.
    /// - 65: from the first <c>a</c>, 16, over a gap of two, 12 + 16 = 28, and 63 × 20 more: 1,288, not the best path's 1,700.
    /// </remarks>
    [Fact]
    public void TryScore_WordsOf64And65_TakeTheBestPathAndTheFirstPlaces()
    {
        string text = "xa a" + new string('b', 64);

        AssertScore("a" + new string('b', 63), text, 1_674, [.. Enumerable.Range(3, 64)]);
        AssertScore("a" + new string('b', 64), text, 1_288, [1, .. Enumerable.Range(4, 63)]);
    }

    /// <summary>
    /// The two halves of a surrogate pair are two characters, each a symbol.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An emoji after a letter, and before one.
    ///
    /// Steps:
    /// - Score the emoji with the letter after it.
    ///
    /// Expected:
    /// - Three positions: 16 + 2 × 8, then 16 + 8 twice, 80 in all.
    /// </remarks>
    [Fact]
    public void TryScore_ASurrogatePair_CountsAsTwoSymbols() => AssertScore("😀b", "x😀bc", 80, [1, 2, 3]);

    /// <summary>
    /// The scores and positions are those of a slow search that follows the design's sentences one by one, on random words and texts.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - One scoring, used for every round, whose longest text is the longest made; a fixed seed.
    /// - Texts of few different characters of every kind, some mostly <c>x</c>, so that the gaps grow past the points; every fourth is as
    ///   long as the longest. Every second word is taken from the text in order, so that it matches; the others are random.
    ///
    /// Steps:
    /// - For each round, write the bonuses and score the word, and do the same with <see cref="Reference"/>.
    ///
    /// Expected:
    /// - The same bonuses, answer, points, and positions; some words match, some do not.
    /// </remarks>
    /// <param name="rounds">The number of rounds.</param>
    /// <param name="longestWord">The longest word.</param>
    /// <param name="longestText">The longest text.</param>
    [Theory]
    [InlineData(5_000, 5, 12)]
    [InlineData(1_000, 8, 60)]
    [InlineData(30, 70, 90)]
    public void TryScore_RandomWordsAndTexts_MatchTheDesignFollowedStepByStep(int rounds, int longestWord, int longestText)
    {
        // A fixed seed: the same words and texts at each run.
        var random = new Random(1324);
        var scoring = new PaletteScoring(longestText);
        int[] path = new int[PaletteScoring.MaxWord];
        int matched = 0;
        for (int round = 0; round < rounds; round++)
        {
            string shown = RandomText(random, round % 4 == 0 ? longestText : random.Next(1, longestText + 1), random.Next(2) == 0);
            string text = shown.ToLowerInvariant();
            int length = random.Next(1, longestWord + 1);
            string word =
                round % 2 == 0
                    ? RandomText(random, length, false).ToLowerInvariant()
                    : string.Concat(
                        Enumerable.Range(0, text.Length).OrderBy(_ => random.Next()).Take(Math.Min(length, text.Length)).Order().Select(i => text[i])
                    );
            byte[] bonuses = Bonuses(shown);
            Assert.Equal(Reference.Bonuses(shown), bonuses.Select(static b => (int)b));
            (int[] Path, int Points)? expected = Reference.Score(word, text, Reference.Bonuses(shown));

            bool matches = scoring.TryScore(word, text, bonuses, path, out int score);

            string sample = $"round {round}: \"{word}\" in \"{shown}\"";
            Assert.True((expected is not null) == matches, sample);
            Assert.True((expected?.Points ?? 0) == score, $"{sample}: {score}, not {expected?.Points}");
            if (expected is { } best)
            {
                matched++;
                int count = Math.Min(word.Length, PaletteScoring.MaxWord);
                Assert.True(best.Path.AsSpan(0, count).SequenceEqual(path.AsSpan(0, count)), $"{sample}: {string.Join(' ', path[..count])}");
            }
        }

        Assert.InRange(matched, rounds / 2, rounds - 1);
    }

    /// <summary>
    /// Writing the bonuses and scoring words of every length allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A scoring, a text of 68 characters, and words of 1, 2, 64, and 65 characters that match, and one that does not, made before the
    ///   measurement.
    ///
    /// Steps:
    /// - Write the bonuses and score every word, 1,000 times, and in the helper's unmeasured window and the windows it runs again.
    ///
    /// Expected:
    /// - No allocation; four matches in each run.
    /// </remarks>
    [Fact]
    public void WriteBonusesAndTryScore_AllocateNothing()
    {
        string text = "xa a" + new string('b', 64);
        string[] words = ["a", "ab", "a" + new string('b', 63), "a" + new string('b', 64), "ba"];
        var scoring = new PaletteScoring(text.Length);
        byte[] bonuses = new byte[text.Length];
        int[] path = new int[PaletteScoring.MaxWord];
        int matches = 0;

        int runs = PerformanceAssert.DoesNotAllocate(1_000, _ =>
        {
            PaletteScoring.WriteBonuses(text, bonuses);
            foreach (string word in words)
            {
                matches += scoring.TryScore(word, text, bonuses, path, out int _) ? 1 : 0;
            }
        });

        Assert.Equal(4 * runs, matches);
    }

    private static void AssertScore(string word, string text, int points, int[] path)
    {
        var scoring = new PaletteScoring(text.Length);
        int[] actual = new int[Math.Min(word.Length, PaletteScoring.MaxWord)];

        Assert.True(scoring.TryScore(word, text.ToLowerInvariant(), Bonuses(text), actual, out int score));
        Assert.Equal(points, score);
        Assert.Equal(path, actual);
    }

    private static byte[] Bonuses(string text)
    {
        byte[] bonuses = new byte[text.Length];
        PaletteScoring.WriteBonuses(text, bonuses);
        return bonuses;
    }

    // Writes n characters x for each {n}.
    private static string Expand(string text)
    {
        while (text.IndexOf('{', StringComparison.Ordinal) is >= 0 and int open)
        {
            int close = text.IndexOf('}', StringComparison.Ordinal);
            int count = int.Parse(text.AsSpan(open + 1, close - open - 1), System.Globalization.CultureInfo.InvariantCulture);
            text = text[..open] + new string('x', count) + text[(close + 1)..];
        }

        return text;
    }

    private static string RandomText(Random random, int length, bool mostlyFiller)
    {
        const string Characters = "aabbABé漢1 :-\uD83D\uDE00";
        return string.Create(length, (random, mostlyFiller), static (span, with) =>
        {
            foreach (ref char c in span)
            {
                c = with.mostlyFiller && with.random.Next(8) != 0 ? 'x' : Characters[with.random.Next(Characters.Length)];
            }
        });
    }

    // The design's rules, each as it is written, with whole paths and no thought of the cost.
    private static class Reference
    {
        internal static int[] Bonuses(string text)
        {
            int[] bonuses = new int[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                char before = i == 0 ? ' ' : text[i - 1];
                bonuses[i] = text[i] switch
                {
                    ' ' => 10,
                    ':' => 0,
                    '-' or '\uD83D' or '\uDE00' => 8,
                    _ when before == ' ' => 10,
                    _ when before == ':' => 9,
                    _ when before is '-' or '\uD83D' or '\uDE00' => 8,
                    'A' or 'B' when before is 'a' or 'b' or 'x' or 'é' => 5,
                    '1' when before != '1' => 5,
                    _ => 0,
                };
            }

            return bonuses;
        }

        internal static (int[] Path, int Points)? Score(string word, string text, int[] bonuses)
        {
            if (word.Length > PaletteScoring.MaxWord)
            {
                return FirstPlaces(word, text) is { } first ? (first, Points(first, bonuses)) : null;
            }

            // The paths kept for the word's character, by the position it is put at.
            int[]?[] kept = [.. text.Select((c, at) => c == word[0] ? new[] { at } : null)];
            for (int i = 1; i < word.Length; i++)
            {
                int[]?[] before = kept;
                char character = word[i];
                kept = [.. text.Select((c, at) => c == character ? Keep(before, at, bonuses) : null)];
            }

            int[]? best = null;
            foreach (int[]? path in kept)
            {
                // The highest points; of the same points, the right position, except for a word of one character.
                if (
                    path is not null
                    && (
                        best is null
                        || Points(path, bonuses) > Points(best, bonuses)
                        || (word.Length > 1 && Points(path, bonuses) == Points(best, bonuses))
                    )
                )
                {
                    best = path;
                }
            }

            return best is null ? null : (best, Points(best, bonuses));
        }

        // The one path kept for a character put at a position, of the paths kept for the character before it.
        private static int[]? Keep(int[]?[] before, int at, int[] bonuses)
        {
            // Of the paths with a gap, the highest points; of the same points, the character before furthest to the left.
            int[]? apart = null;
            for (int k = 0; k < at - 1; k++)
            {
                if (before[k] is { } path && (apart is null || Points(path, at, bonuses) > Points(apart, at, bonuses)))
                {
                    apart = path;
                }
            }

            // The path without a gap, when it has more points than the one with a gap.
            int[]? run = at > 0 ? before[at - 1] : null;
            if (run is not null && (apart is null || Points(run, at, bonuses) > Points(apart, at, bonuses)))
            {
                return [.. run, at];
            }

            return apart is null ? null : [.. apart, at];
        }

        // The points of a path with one more position.
        private static int Points(int[] path, int at, int[] bonuses)
        {
            Span<int> longer = stackalloc int[path.Length + 1];
            path.CopyTo(longer);
            longer[^1] = at;
            return Points(longer, bonuses);
        }

        private static int Points(ReadOnlySpan<int> path, int[] bonuses)
        {
            int points = 16 + (2 * bonuses[path[0]]);
            int run = bonuses[path[0]];
            for (int i = 1; i < path.Length; i++)
            {
                int bonus = bonuses[path[i]];
                int skipped = path[i] - path[i - 1] - 1;
                if (skipped == 0)
                {
                    run = run < 4 ? 4 : run;
                    run = bonus >= 8 && bonus > run ? bonus : run;
                    points += 16 + Math.Max(run, bonus);
                }
                else
                {
                    points -= 3 + (skipped - 1);
                    points = points < 0 ? 0 : points;
                    points += 16 + bonus;
                    run = bonus;
                }
            }

            return points;
        }

        private static int[]? FirstPlaces(string word, string text)
        {
            var path = new List<int>();
            foreach (char c in word)
            {
                int at = text.IndexOf(c, path.Count == 0 ? 0 : path[^1] + 1);
                if (at < 0)
                {
                    return null;
                }

                path.Add(at);
            }

            return [.. path];
        }
    }
}
