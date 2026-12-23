using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The boundaries of long runs that the rules looking back read (Issue #1190): what Graphemes, Words, and LineBreaker find in them,
// now that a run is walked once and not once a position. The conformance files hold only short runs.
public sealed class LongRunBoundaryTests
{
    private const string Flag = "\U0001F1EF";

    /// <summary>
    /// A run of regional indicators is cut into pairs, walked back by grapheme cluster or broken into lines.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 1,001 regional indicators U+1F1EF.
    ///
    /// Steps:
    /// - Walk the clusters back from the end with Graphemes.PreviousBoundary; find the line break opportunities.
    ///
    /// Expected:
    /// - Pairs from the start and the last one alone: boundaries at 0, 4, 8, ..., 2,000, 2,002; the same opportunities but 0.
    /// </remarks>
    [Fact]
    public void RegionalIndicators_ARunOfThem_AreCutIntoPairs()
    {
        string text = string.Concat(Enumerable.Repeat(Flag, 1_001));
        int[] expected = [.. Enumerable.Range(0, 501).Select(k => 4 * k), text.Length];

        var walked = new List<int> { text.Length };
        for (int position = text.Length; position > 0; )
        {
            position = Graphemes.PreviousBoundary(text, position);
            walked.Add(position);
        }

        walked.Reverse();
        Assert.Equal(expected, walked);
        Assert.Equal([.. expected.Skip(1)], new LineBreaker().Find(text).ToArray().Select(b => b.Position).ToArray());
    }

    /// <summary>
    /// A letter and a long run of combining marks are one cluster, and a run of InCB Extend after a linker joins the consonants
    /// around it (GB9c).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a" and 10,000 U+0301; ka, virama (U+094D, an InCB linker), 1,000 nuktas (U+093C, InCB Extend), ka.
    ///
    /// Steps:
    /// - Graphemes.PreviousBoundary from the end of each.
    ///
    /// Expected:
    /// - 0 for both: each is one cluster; in a debug build, which counts, the first reads at most twice its length looking back (the
    ///   walk before #1190 read about 50 million code points).
    /// </remarks>
    [Fact]
    public void CombiningMarks_ALongRun_StayInOneCluster()
    {
        string marks = "a" + new string('\u0301', 10_000);
        string conjunct = "\u0915\u094D" + new string('\u093C', 1_000) + "\u0915";

#if DEBUG
        long before = Graphemes.LookedBack;
#endif
        Assert.Equal(0, Graphemes.PreviousBoundary(marks, marks.Length));
#if DEBUG
        Assert.InRange(Graphemes.LookedBack - before, 0, 2 * marks.Length);
#endif
        Assert.Equal(0, Graphemes.PreviousBoundary(conjunct, conjunct.Length));
    }

    /// <summary>
    /// On random texts of the code points the rules looking back read, the boundary before each position is the last one a walk
    /// from the text's start finds: the straight way, which reads every run from its start.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 texts of 1 to 60 code points drawn with a fixed seed from: a, a regional indicator, U+0301, ZWJ, an extended
    ///   pictographic (U+1F600), ka (U+0915), virama (U+094D), nukta (U+093C), a space, CR, LF.
    ///
    /// Steps:
    /// - At each position from 1 to the length, call Graphemes.PreviousBoundary and Words.PreviousBoundary; walk each from 0 with
    ///   NextBoundary.
    ///
    /// Expected:
    /// - Each answer is the walk's last boundary before the position.
    /// </remarks>
    [Fact]
    public void PreviousBoundary_OnRandomTexts_IsTheWalksFromTheStart()
    {
        string[] pieces = ["a", Flag, "\u0301", "\u200D", "\U0001F600", "\u0915", "\u094D", "\u093C", " ", "\r", "\n"];
        var random = new Random(1190);
        for (int sample = 0; sample < 200; sample++)
        {
            var text = new System.Text.StringBuilder();
            int count = random.Next(1, 61);
            for (int i = 0; i < count; i++)
            {
                _ = text.Append(pieces[random.Next(pieces.Length)]);
            }

            string value = text.ToString();
            List<int> clusters = Walk(value, Graphemes.NextBoundary);
            List<int> words = Walk(value, Words.NextBoundary);
            for (int index = 1; index <= value.Length; index++)
            {
                Assert.Equal(clusters.FindLast(b => b < index), Graphemes.PreviousBoundary(value, index));
                Assert.Equal(words.FindLast(b => b < index), Words.PreviousBoundary(value, index));
            }
        }
    }

    /// <summary>
    /// On random texts of letters, regional indicators, and spaces, the line break opportunities are those the rules give when
    /// each run of regional indicators is read from its start (LB7, LB18, LB28, LB30a, LB31).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 texts of 1 to 60 code points drawn with a fixed seed from: a, a regional indicator, a space.
    ///
    /// Steps:
    /// - Find the opportunities; work them out from the rules, counting the regional indicators before each position from the
    ///   start of their run.
    ///
    /// Expected:
    /// - The same positions, the end last.
    /// </remarks>
    [Fact]
    public void LineBreaker_OnRandomRegionalIndicators_BreaksBetweenPairs()
    {
        string[] pieces = ["a", Flag, " "];
        var random = new Random(1190);
        for (int sample = 0; sample < 200; sample++)
        {
            var kinds = new List<int>();
            var text = new System.Text.StringBuilder();
            int count = random.Next(1, 61);
            for (int i = 0; i < count; i++)
            {
                int kind = random.Next(pieces.Length);
                kinds.Add(kind);
                _ = text.Append(pieces[kind]);
            }

            var expected = new List<int>();
            int position = pieces[kinds[0]].Length;
            for (int i = 1; i < kinds.Count; i++)
            {
                (int left, int right) = (kinds[i - 1], kinds[i]);
                int run = 0;
                for (int k = i - 1; k >= 0 && kinds[k] == 1; k--)
                {
                    run++;
                }

                bool kept = right == 2 || (left == 0 && right == 0) || (left == 1 && right == 1 && run % 2 == 1);
                if (!kept)
                {
                    expected.Add(position);
                }

                position += pieces[right].Length;
            }

            expected.Add(position);
            Assert.Equal(expected, new LineBreaker().Find(text.ToString()).ToArray().Select(b => b.Position));
        }
    }

    // The boundaries a walk from 0 finds, 0 and the end included.
    private static List<int> Walk(string text, Func<ReadOnlySpan<char>, int, int> next)
    {
        var boundaries = new List<int> { 0 };
        for (int position = 0; position < text.Length; )
        {
            position = next(text, position);
            boundaries.Add(position);
        }

        return boundaries;
    }

    /// <summary>
    /// The word boundary before a position is found from the line break before it: after LF, CR, and the Newline characters, but
    /// not between CR and LF.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "one two\r\nthree four", and the same with LF, U+2028, and a CR alone.
    ///
    /// Steps:
    /// - Words.PreviousBoundary from the end, from the start of "three", and from between CR and LF.
    ///
    /// Expected:
    /// - The start of "four"; the line break's start (the CR or the character); between CR and LF, the CR's start too.
    /// </remarks>
    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\u2028")]
    [InlineData("\r")]
    public void Words_AfterALineBreak_AreFoundFromIt(string newline)
    {
        string text = "one two" + newline + "three four";
        int three = 7 + newline.Length;

        Assert.Equal(text.Length - 4, Words.PreviousBoundary(text, text.Length));
        Assert.Equal(7, Words.PreviousBoundary(text, three));
        if (newline == "\r\n")
        {
            Assert.Equal(7, Words.PreviousBoundary(text, 8));
        }
    }
}
