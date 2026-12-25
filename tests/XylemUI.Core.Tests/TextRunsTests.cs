using XylemUI.Testing;

namespace XylemUI.Tests;

// The text runs of a text in AccessKit's form (row P02g2, design §4.4.1, "The shape P02g2 adds"): one run for each visual line, a line
// over 255 characters split into runs that continue it, characters that are grapheme clusters with their UTF-8 lengths, the word
// starts the field gives, one empty run for an empty text, and the run and character of a place in the text.
public sealed class TextRunsTests
{
    /// <summary>
    /// Each visual line is one run; a hard line break is the last character of the line it ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "ab\ncd" in two lines, starting at 0 and 3, with words.
    ///
    /// Steps:
    /// - Build the runs; read each run's range, value, lengths, and word starts.
    ///
    /// Expected:
    /// - Two runs: 0 to 3 with "ab\n", three characters of 1 byte, a word at 0; and 3 to 5 with "cd", two of 1 byte, a word at 0. Neither
    ///   continues on the next.
    /// </remarks>
    [Fact]
    public void Lines_AreRuns_AndAHardBreakEndsItsLine()
    {
        var runs = new TextRuns();

        runs.Build("ab\ncd", [0, 3], words: true);

        Assert.Equal(2, runs.Count);
        Assert.Equal((0, 3, false), (runs[0].Start, runs[0].End, runs[0].ContinuesOnNext));
        Assert.Equal("ab\n"u8.ToArray(), runs.Value(runs[0]).ToArray());
        Assert.Equal([1, 1, 1], runs.CharacterLengths(runs[0]).ToArray());
        Assert.Equal([0], runs.WordStarts(runs[0]).ToArray());
        Assert.Equal((3, 5, false), (runs[1].Start, runs[1].End, runs[1].ContinuesOnNext));
        Assert.Equal("cd"u8.ToArray(), runs.Value(runs[1]).ToArray());
        Assert.Equal([1, 1], runs.CharacterLengths(runs[1]).ToArray());
        Assert.Equal([0], runs.WordStarts(runs[1]).ToArray());
    }

    /// <summary>
    /// A character is a grapheme cluster, the unit the caret moves by, and its length is its UTF-8 bytes: a family emoji is one character.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "é👨‍👩‍👧x" (an é of one code point, a family of three people joined by zero-width joiners, and x) in one line.
    ///
    /// Steps:
    /// - Build the runs; read the lengths.
    ///
    /// Expected:
    /// - Three characters: 2 bytes, 18 bytes (three emoji of 4 and two joiners of 3), and 1 byte.
    /// </remarks>
    [Fact]
    public void Characters_AreGraphemeClusters_InUtf8Bytes()
    {
        var runs = new TextRuns();
        const string text = "\u00E9\U0001F468\u200D\U0001F469\u200D\U0001F467x";

        runs.Build(text, [0], words: false);

        Assert.Equal([2, 18, 1], runs.CharacterLengths(runs[0]).ToArray());
    }

    /// <summary>
    /// The words start where Ctrl+Left stops: a segment of spaces and punctuation alone starts none; a hidden text gives none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "Hello, world." in one line.
    ///
    /// Steps:
    /// - Build the runs with the words; build them again without.
    ///
    /// Expected:
    /// - The words start at the characters 0 and 7; then at none.
    /// </remarks>
    [Fact]
    public void Words_StartWhereCtrlLeftStops()
    {
        var runs = new TextRuns();

        runs.Build("Hello, world.", [0], words: true);
        byte[] shown = runs.WordStarts(runs[0]).ToArray();
        runs.Build("Hello, world.", [0], words: false);

        Assert.Equal([0, 7], shown);
        Assert.Empty(runs.WordStarts(runs[0]).ToArray());
    }

    /// <summary>
    /// A line over 255 characters is split into runs of at most 255, each but the last continuing on the next.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 600 "a".
    ///
    /// Steps:
    /// - Build the runs.
    ///
    /// Expected:
    /// - Three runs of 255, 255, and 90 characters; the first two continue on the next, the last does not.
    /// </remarks>
    [Fact]
    public void ALongLine_IsSplitInRunsThatContinueIt()
    {
        var runs = new TextRuns();

        runs.Build(new string('a', 600), [0], words: false);

        Assert.Equal(3, runs.Count);
        Assert.Equal(
            [(255, true), (255, true), (90, false)],
            new[] { runs[0], runs[1], runs[2] }.Select(run => (run.CharacterCount, run.ContinuesOnNext)).ToArray()
        );
    }

    /// <summary>
    /// A cluster of more than 255 bytes is split at its code points, and one of more than 255 code points goes on in the next run: no
    /// run holds more than 255 characters, and no character more than 255 bytes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "b" then one cluster of "a" and 300 combining acute accents (U+0301, 2 bytes each), in one line.
    ///
    /// Steps:
    /// - Build the runs; read each run's characters and lengths; locate the text's end.
    ///
    /// Expected:
    /// - Two runs of 255 and 47 characters, the first continuing on the next; every length is at most 255; the runs' bytes are the
    ///   text's 602; the end is after the second run's last character.
    /// </remarks>
    [Fact]
    public void AVeryLongCluster_IsSplitSoThatNothingOverflowsAByte()
    {
        var runs = new TextRuns();
        string text = "ba" + new string('\u0301', 300);

        runs.Build(text, [0], words: false);

        Assert.Equal([(255, true), (47, false)], new[] { runs[0], runs[1] }.Select(run => (run.CharacterCount, run.ContinuesOnNext)).ToArray());
        Assert.All(new[] { runs[0], runs[1] }.SelectMany(run => runs.CharacterLengths(run).ToArray()), length => Assert.InRange(length, 1, 255));
        Assert.Equal(602, runs[0].ByteCount + runs[1].ByteCount);
        Assert.Equal((1, 47), runs.Locate(text.Length));
    }

    /// <summary>
    /// An empty text has one empty run, so that the field has a text range and a caret at 0.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The empty text.
    ///
    /// Steps:
    /// - Build the runs; locate the place 0.
    ///
    /// Expected:
    /// - One run with no character and no byte; the place is the run 0's character 0.
    /// </remarks>
    [Fact]
    public void AnEmptyText_HasOneEmptyRun()
    {
        var runs = new TextRuns();

        runs.Build(string.Empty, [], words: true);

        Assert.Equal(1, runs.Count);
        Assert.Equal((0, 0), (runs[0].CharacterCount, runs[0].ByteCount));
        Assert.Equal((0, 0), runs.Locate(0));
    }

    /// <summary>
    /// The caret after a last line break is on an empty run of its own, and a run's character maps back to its place in the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "ab" and a hard line break in one line: LF, VT, FF, CR, NEL, U+2028, or U+2029.
    ///
    /// Steps:
    /// - Build the runs; locate the place 3 (the text's end); map the run 0's character 2 and the run 1's character 0 back.
    ///
    /// Expected:
    /// - Two runs, the second empty at 3; the place 3 is (1, 0); the characters are at 2 and 3; the run 0's character 4 is none (-1).
    /// </remarks>
    /// <param name="lineBreak">The hard line break.</param>
    [Theory]
    [InlineData('\n')]
    [InlineData('\v')]
    [InlineData('\f')]
    [InlineData('\r')]
    [InlineData('\u0085')]
    [InlineData('\u2028')]
    [InlineData('\u2029')]
    public void ALastLineBreak_EndsInAnEmptyRun(char lineBreak)
    {
        var runs = new TextRuns();

        runs.Build("ab" + lineBreak, [0], words: false);

        Assert.Equal(2, runs.Count);
        Assert.Equal((3, 3, 0), (runs[1].Start, runs[1].End, runs[1].CharacterCount));
        Assert.Equal((1, 0), runs.Locate(3));
        Assert.Equal([2, 3, -1], new[] { runs.OffsetOf(0, 2), runs.OffsetOf(1, 0), runs.OffsetOf(0, 4) });
    }

    /// <summary>
    /// A place in the text is found as a run and a character in it, counted in grapheme clusters; the text's end is after the last.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "a👍b\ncd" in two lines (the second starting at 5; the thumb is 2 UTF-16 units).
    ///
    /// Steps:
    /// - Locate the places 0, 3 (after the thumb), 5 (the second line's start), and 7 (the text's end).
    ///
    /// Expected:
    /// - (0, 0), (0, 2), (1, 0), and (1, 2).
    /// </remarks>
    [Fact]
    public void APlace_IsARunAndACharacter()
    {
        var runs = new TextRuns();
        const string text = "a\U0001F44Db\ncd";
        runs.Build(text, [0, 5], words: false);

        Assert.Equal([(0, 0), (0, 2), (1, 0), (1, 2)], new[] { runs.Locate(0), runs.Locate(3), runs.Locate(5), runs.Locate(7) });
    }

    /// <summary>
    /// Building the runs of a text again allocates nothing once the buffers are large enough.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 100 lines of 40 characters, its line starts made before; the runs built once.
    ///
    /// Steps:
    /// - 1,000 iterations in the windows of <c>PerformanceAssert.DoesNotAllocate</c>: build the runs and locate the place of the iteration's number.
    ///
    /// Expected:
    /// - No allocation; 101 runs, the last the empty one after the last line break.
    /// </remarks>
    [Fact]
    public void BuildingAgain_AllocatesNothing()
    {
        string text = string.Concat(Enumerable.Repeat(new string('w', 19) + " " + new string('v', 19) + "\n", 100));
        int[] lines = [.. Enumerable.Range(0, 100).Select(i => i * 40)];
        var runs = new TextRuns();
        runs.Build(text, lines, words: true);

        PerformanceAssert.DoesNotAllocate(1_000, iteration =>
        {
            runs.Build(text, lines, words: true);
            _ = runs.Locate(iteration);
        });

        Assert.Equal(101, runs.Count);
    }
}
