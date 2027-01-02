using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The word boundaries found from the code points around a position (Issue #2061): Words.IsBoundary, Words.AtOrBefore, and
// Words.PreviousBoundary give what a walk from the text's start gives, and a walk by word over a long line reads each word about once.
public sealed class WordBoundaryNearTests
{
    /// <summary>
    /// On random texts of the code points every word break rule reads, each position is a boundary when a walk from the text's start
    /// finds it there, and the boundaries at or before and before each position are the walk's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 2,000 texts of 1 to 40 pieces drawn with a fixed seed from: letters (a, Hebrew alef, katakana ka, an ideograph), a digit,
    ///   the middle punctuation of WB6 to WB12 (an apostrophe, a period, a colon, a comma, a double quote), an underscore, a space,
    ///   an ideographic space, U+0301, a soft hyphen (Format), ZWJ, two extended pictographics (U+1F600, U+2640), two regional
    ///   indicators, a run of four of them, CR, LF, CR LF, U+2028, and the two halves of a regional indicator alone.
    ///
    /// Steps:
    /// - Walk each text from 0 with Words.NextBoundary. At each position from 0 to the length, call Words.IsBoundary and
    ///   Words.AtOrBefore, and from 1 Words.PreviousBoundary.
    ///
    /// Expected:
    /// - IsBoundary is true at the walk's boundaries alone; AtOrBefore is the walk's last boundary at or before the position, and
    ///   PreviousBoundary its last boundary before it.
    /// </remarks>
    [Fact]
    public void NearBoundaries_OnRandomTexts_AreTheWalksFromTheStart()
    {
        string[] pieces =
        [
            "a",
            "\u05D0",
            "\u30AB",
            "\u4E00",
            "1",
            "'",
            ".",
            ":",
            ",",
            "\"",
            "_",
            " ",
            "\u3000",
            "\u0301",
            "\u00AD",
            "\u200D",
            "\U0001F600",
            "\u2640",
            "\U0001F1EF",
            "\U0001F1F5",
            "\U0001F1EF\U0001F1F5\U0001F1EF\U0001F1F5",
            "\r",
            "\n",
            "\r\n",
            "\u2028",
            "\uD83C",
            "\uDDEF",
        ];
        var random = new Random(2061);
        for (int sample = 0; sample < 2_000; sample++)
        {
            var text = new System.Text.StringBuilder();
            int count = random.Next(1, 41);
            for (int i = 0; i < count; i++)
            {
                _ = text.Append(pieces[random.Next(pieces.Length)]);
            }

            string value = text.ToString();
            var walk = new List<int> { 0 };
            for (int position = 0; position < value.Length; )
            {
                position = Words.NextBoundary(value, position);
                walk.Add(position);
            }

            for (int index = 0; index <= value.Length; index++)
            {
                Assert.True(walk.Contains(index) == Words.IsBoundary(value, index), $"IsBoundary({index}) of {Escaped(value)}");
                Assert.Equal(walk.FindLast(b => b <= index), Words.AtOrBefore(value, index));
                if (index > 0)
                {
                    Assert.Equal(walk.FindLast(b => b < index), Words.PreviousBoundary(value, index));
                }
            }
        }
    }

#if DEBUG
    /// <summary>
    /// Over a long line of words, a walk back with Words.PreviousBoundary and a walk forward from Words.AtOrBefore at each word's end
    /// read each word about once; so do they over a long run of flags.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of "word " 20,000 times (100,000 code units); a line of 10,000 flags (40,000 code units); a debug build.
    ///
    /// Steps:
    /// - From the end, call Words.PreviousBoundary until 0, each time from the boundary it gave. From 0, call Words.AtOrBefore and
    ///   then Words.NextBoundary from it until the end, each time from the boundary it gave. Read the code points the rules read over
    ///   each walk.
    ///
    /// Expected:
    /// - Each walk reads at most 8 code points a code unit of the line; a walk that read the line again at each step would read
    ///   about a billion on the line of words. (The run of flags before a position is found with a vectorized search of its code
    ///   units, which the count leaves out.)
    /// </remarks>
    /// <param name="piece">The piece the line repeats.</param>
    /// <param name="count">How many times it repeats.</param>
    [Theory]
    [InlineData("word ", 20_000)]
    [InlineData("\U0001F1EF\U0001F1F5", 10_000)]
    public void Walks_OverALongLine_ReadEachWordAboutOnce(string piece, int count)
    {
        string line = string.Concat(Enumerable.Repeat(piece, count));

        long before = Words.CodePointsRead;
        for (int position = line.Length; position > 0; )
        {
            position = Words.PreviousBoundary(line, position);
        }

        long back = Words.CodePointsRead - before;
        before = Words.CodePointsRead;
        for (int position = 0; position < line.Length; )
        {
            position = Words.NextBoundary(line, Words.AtOrBefore(line, position));
        }

        long forward = Words.CodePointsRead - before;

        Assert.InRange(back, 0, 8L * line.Length);
        Assert.InRange(forward, 0, 8L * line.Length);
    }
#endif

    /// <summary>
    /// The walks a held word key makes allocate nothing, so the frames of the keys allocate no more than before (Issue #2061).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of "word " 2,000 times and a line of 1,000 flags; one walk of each kind first, unmeasured, so that compiling is not
    ///   counted.
    ///
    /// Steps:
    /// - Read the thread's allocated bytes, walk each line back with Words.PreviousBoundary and forward with Words.AtOrBefore and
    ///   Words.NextBoundary, checking Words.IsBoundary at each stop, and read the bytes again.
    ///
    /// Expected:
    /// - The bytes are the same.
    /// </remarks>
    [Fact]
    public void Walks_AllocateNothing()
    {
        string[] lines = [string.Concat(Enumerable.Repeat("word ", 2_000)), string.Concat(Enumerable.Repeat("\U0001F1EF\U0001F1F5", 1_000))];
        int stops = Walk(lines);

        PerformanceAssert.EndBackgroundGc();
        long before = GC.GetAllocatedBytesForCurrentThread();
        stops += Walk(lines);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(stops > 0);
        Assert.Equal(before, after);
    }

    private static int Walk(string[] lines)
    {
        int stops = 0;
        foreach (string line in lines)
        {
            for (int position = line.Length; position > 0; stops++)
            {
                position = Words.PreviousBoundary(line, position);
                stops += Words.IsBoundary(line, position) ? 0 : 1_000_000;
            }

            for (int position = 0; position < line.Length; stops++)
            {
                position = Words.NextBoundary(line, Words.AtOrBefore(line, position));
            }
        }

        return stops;
    }

    private static string Escaped(string text) => string.Concat(text.Select(c => c is >= ' ' and <= '~' ? c.ToString() : $"\\u{(int)c:X4}"));
}
