using XylemUI.Testing;

namespace XylemUI.Primitives.Tests;

// The command palette's fuzzy search (design §13.1, "The command palette", "The fuzzy search"): the scores of the design's examples,
// the best path against the first one, case and marks, the words of a query, and no allocation for a query and its scores.
public sealed class PaletteSearchTests
{
    /// <summary>
    /// The design's examples score as the design works them out, the length penalty taken off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search over the text given.
    ///
    /// Steps:
    /// - Set the query; score the text.
    ///
    /// Expected:
    /// - The text matches with the score given: <c>sa</c> is 54 on <c>editor: select all</c> and 62 on <c>editor: save</c>; the
    ///   best path of <c>ab</c> in <c>axx ab</c> takes the word's start (62), not the first <c>a</c> (46); <c>a</c> in <c>ça a</c>
    ///   takes the second <c>a</c> after the space (36), not nucleo's 16; each less 0.01 for each character of the text.
    /// </remarks>
    /// <param name="query">The query.</param>
    /// <param name="text">The text.</param>
    /// <param name="points">The score before the length penalty.</param>
    [Theory]
    [InlineData("sa", "editor: select all", 54)]
    [InlineData("sa", "editor: save", 62)]
    [InlineData("ab", "axx ab", 62)]
    [InlineData("a", "ça a", 36)]
    [InlineData("ed sa", "editor: save", 62 + 62)]
    public void TryScore_TheDesignsExamples_ScoreAsWorkedOut(string query, string text, int points)
    {
        var search = new PaletteSearch([text]);
        search.SetQuery(query);

        Assert.True(search.TryScore(0, out double score));
        Assert.Equal(points - (0.01 * text.Length), score, 6);
    }

    /// <summary>
    /// Case is ignored, and a word with a capital costs 0.9 for each matched character of the other case; a word with a mark does
    /// not match a text without it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Searches over <c>editor: save</c>, and over <c>café</c> and <c>cafe</c>.
    ///
    /// Steps:
    /// - Score <c>SA</c> and <c>Sa</c> on the first, and <c>fé</c> on <c>cafe</c>.
    ///
    /// Expected:
    /// - <c>SA</c>: 62 × 0.81 less 0.12; <c>Sa</c>: 62 × 0.9 less 0.12; <c>fé</c> does not match <c>cafe</c>.
    /// </remarks>
    [Fact]
    public void TryScore_CaseAndMarks_FollowTheRules()
    {
        var save = new PaletteSearch(["editor: save"]);
        save.SetQuery("SA");
        Assert.True(save.TryScore(0, out double upper));
        save.SetQuery("Sa");
        Assert.True(save.TryScore(0, out double mixed));
        var cafe = new PaletteSearch(["café", "cafe"]);
        cafe.SetQuery("fé");
        bool marked = cafe.TryScore(1, out _);

        Assert.Equal((62 * 0.81) - 0.12, upper, 6);
        Assert.Equal((62 * 0.9) - 0.12, mixed, 6);
        Assert.False(marked);
    }

    /// <summary>
    /// A word without a mark matches a text's letters read without their marks, and a letter that is no ASCII letter with a mark, or
    /// is outside the tables' ranges, matches itself alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search over the text given, which has one or more letters that are not ASCII.
    ///
    /// Steps:
    /// - Set the query; score the text.
    ///
    /// Expected:
    /// - Decomposed letters (é, Ä, ǖ, ẓ) and letters with a mark in their name (ø, ł, ß, ı) match; æ, þ, ə, the full-width ｅ, and
    ///   the ss of a ß do not; æ matches itself; a word with a mark matches a text with the same mark alone.
    /// </remarks>
    /// <param name="query">The query.</param>
    /// <param name="text">The text.</param>
    /// <param name="matches">Whether the text matches.</param>
    [Theory]
    [InlineData("fe", "café", true)]
    [InlineData("cafe", "CAFÉ", true)]
    [InlineData("andern", "Ändern", true)]
    [InlineData("u", "ǖ", true)]
    [InlineData("z", "ẓ", true)]
    [InlineData("smorrebrod", "smørrebrød", true)]
    [InlineData("lodz", "Łódź", true)]
    [InlineData("strase", "straße", true)]
    [InlineData("isik", "ışık", true)]
    [InlineData("strasse", "straße", false)]
    [InlineData("ae", "æ", false)]
    [InlineData("æ", "Æ", true)]
    [InlineData("th", "þ", false)]
    [InlineData("e", "ə", false)]
    [InlineData("e", "ｅ", false)]
    [InlineData("é", "É", true)]
    [InlineData("é", "e", false)]
    public void TryScore_Marks_ReadAsTheirLetters(string query, string text, bool matches)
    {
        var search = new PaletteSearch([text]);
        search.SetQuery(query);

        Assert.Equal(matches, search.TryScore(0, out _));
    }

    /// <summary>
    /// A query is tidied as zed tidies it, a text that misses a word does not match, an empty query matches all with 0, and the
    /// matched positions are those of the best path.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search over <c>editor: copy</c> and <c>editor: undo</c>.
    ///
    /// Steps:
    /// - Score <c>  ed  </c>, <c>editor::copy</c>, <c>ed_co</c>, <c>zz</c>, and the empty query; read the positions of <c>co</c>.
    ///
    /// Expected:
    /// - <c>ed</c> gives both texts the same score; <c>editor::copy</c> and <c>ed_co</c> match the first only; <c>zz</c> matches
    ///   neither; the empty query matches both with 0; <c>co</c> matched at 8 and 9.
    /// </remarks>
    [Fact]
    public void TryScore_Queries_AreTidiedAndSplitIntoWords()
    {
        var search = new PaletteSearch(["editor: copy", "editor: undo"]);
        search.SetQuery("  ed  ");
        Assert.True(search.TryScore(0, out double copy));
        Assert.True(search.TryScore(1, out double undo));
        Assert.Equal(copy, undo);

        search.SetQuery("editor::copy");
        Assert.True(search.TryScore(0, out _));
        Assert.False(search.TryScore(1, out _));
        search.SetQuery("ed_co");
        Assert.True(search.TryScore(0, out _));
        Assert.False(search.TryScore(1, out _));
        search.SetQuery("zz");
        Assert.False(search.TryScore(0, out _));
        search.SetQuery(string.Empty);
        Assert.True(search.IsEmpty);
        Assert.True(search.TryScore(1, out double empty));
        Assert.Equal(0, empty);

        search.SetQuery("co");
        Span<int> matched = stackalloc int[4];
        Assert.True(search.TryScore(0, matched, out _, out int count));
        Assert.Equal([8, 9], matched[..count].ToArray());
    }

    /// <summary>
    /// A character whose case is the text's costs nothing in a word with a capital, and a word with no capital costs nothing whatever the
    /// text's case is: the 0.9 is for the characters that differ alone.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search over <c>editor: Save</c>, whose <c>sa</c> scores 62 as in <c>editor: save</c>.
    ///
    /// Steps:
    /// - Score the query.
    ///
    /// Expected:
    /// - <c>Sa</c> and <c>sa</c>: 62 less 0.12. <c>SA</c>, one character of another case: 62 × 0.9 less 0.12. <c>sA</c>, two:
    ///   62 × 0.81 less 0.12.
    /// </remarks>
    /// <param name="query">The query.</param>
    /// <param name="factor">What the points are multiplied by.</param>
    [Theory]
    [InlineData("Sa", 1)]
    [InlineData("sa", 1)]
    [InlineData("SA", 0.9)]
    [InlineData("sA", 0.81)]
    public void TryScore_OnlyTheCharactersOfTheOtherCase_CostTheirNineTenths(string query, double factor)
    {
        var search = new PaletteSearch(["editor: Save"]);
        search.SetQuery(query);

        Assert.True(search.TryScore(0, out double score));
        Assert.Equal((62 * factor) - 0.12, score, 6);
    }

    /// <summary>
    /// A space after a backslash is a character of its word: the word matches only where the text has the space between its parts, in
    /// their order, while a space alone splits two words that match in any order.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search over <c>save as</c>, <c>as save</c>, and <c>saveas</c>.
    ///
    /// Steps:
    /// - Set the query <c>save as</c> and score the three; then <c>save\ as</c>, and read the positions in the first.
    ///
    /// Expected:
    /// - The two words match all three. The one word matches the first alone, at each of its seven characters, the space among them.
    /// </remarks>
    [Fact]
    public void SetQuery_ASpaceAfterABackslash_StaysInItsWord()
    {
        var search = new PaletteSearch(["save as", "as save", "saveas"]);
        bool[] Matching() => [search.TryScore(0, out _), search.TryScore(1, out _), search.TryScore(2, out _)];

        search.SetQuery("save as");
        bool[] twoWords = Matching();
        search.SetQuery("save\\ as");
        bool[] oneWord = Matching();
        int[] matched = new int[8];
        _ = search.TryScore(0, matched, out _, out int count);

        Assert.Equal([true, true, true], twoWords);
        Assert.Equal([true, false, false], oneWord);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], matched[..count]);
    }

    /// <summary>
    /// Setting a query and scoring 1,000 texts allocate nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A search over 1,000 texts of the form <c>group N: do thing N</c>, made before the measurement.
    ///
    /// Steps:
    /// - Set the query <c>do th</c> and score every text, 100 times.
    ///
    /// Expected:
    /// - No allocation.
    /// </remarks>
    [Fact]
    public void SetQueryAndTryScore_AllocateNothing()
    {
        string[] texts = [.. Enumerable.Range(0, 1000).Select(static i => $"group {i}: do thing {i}")];
        var search = new PaletteSearch(texts);

        _ = PerformanceAssert.DoesNotAllocate(100, run =>
        {
            search.SetQuery("do th");
            for (int i = 0; i < search.Count; i++)
            {
                _ = search.TryScore(i, out _);
            }
        });
    }
}
