using System.Text.RegularExpressions;
using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

// The search of a code field by a regular expression (row CE1b, design §13.1, "本格的なコードエディタ"): which patterns span lines, the
// matches line by line and over the whole text, matches of length 0, line breaks as line feeds over the whole text, a wrong pattern, and the time
// limit. It reads no font, so it runs on every OS.
public sealed class RegexSearchTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A pattern spans lines when it holds a line feed, or \n, \r, or \W, as in VS Code; an escaped backslash before "n" does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A pattern.
    ///
    /// Steps:
    /// - Ask whether it spans lines.
    ///
    /// Expected:
    /// - The answer given.
    /// </remarks>
    /// <param name="pattern">The pattern.</param>
    /// <param name="expected">Whether it spans lines.</param>
    [Theory]
    [InlineData("ab", false)]
    [InlineData(@"a\nb", true)]
    [InlineData(@"a\r", true)]
    [InlineData(@"a\Wb", true)]
    [InlineData("a\nb", true)]
    [InlineData(@"a\\n", false)]
    [InlineData(@"\w\s", false)]
    [InlineData(@"a\", false)]
    public void SpansLines_AsVsCode(string pattern, bool expected) => Assert.Equal(expected, RegexSearch.SpansLines(pattern));

    /// <summary>
    /// The matches are found in each line without its line break, or over the whole text when the pattern spans lines, case-blind unless
    /// the case is matched; matches of length 0 are found, once at each place, and not inside a pair of surrogates. Over the whole text
    /// each line break is a line feed, as in VS Code: $ matches before a CRLF break once, \W and \n match it as one character, \r
    /// matches none, and the matches keep their offsets and lengths in the text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a pattern.
    ///
    /// Steps:
    /// - Make the expression and find its matches.
    ///
    /// Expected:
    /// - The starts and lengths given.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="matchCase">Whether the case is matched.</param>
    /// <param name="expected">The matches, each its start and length.</param>
    [Theory]
    [InlineData("ab\nab", "b", true, "1:1 4:1")]
    [InlineData("ab\r\nab", "b$", true, "1:1 5:1")]
    [InlineData("aB", "b", false, "1:1")]
    [InlineData("aB", "b", true, "")]
    [InlineData("a\nb\n", "^", true, "0:0 2:0 4:0")]
    [InlineData("\U0001F600", "x*", true, "0:0 2:0")]
    [InlineData("a\nb", @"a\nb", true, "0:3")]
    [InlineData("a b\na\nb", @"a\Wb", true, "0:3 4:3")]
    [InlineData("x\r\ny", @"x$\r?\n", true, "0:3")]
    [InlineData("x\r\ny\r\n", @"^y$\r", true, "")]
    [InlineData("a\r\nb", @"a\Wb", true, "0:4")]
    [InlineData("a\r\nb\nc\rd", @"\w\n", true, "0:3 3:2 5:2")]
    [InlineData("a\r\nb\r\nc", @"^\w$\n?", true, "0:3 3:3 6:1")]
    public void Find_FindsTheMatches(string text, string pattern, bool matchCase, string expected)
    {
        TimedRegex regex = RegexSearch.Make(pattern, matchCase, Long)!;

        RegexFound found = RegexSearch.Find(new TextBuffer(text).Snapshot(), regex, static () => false, TimeProvider.System);

        Assert.Equal(RegexOutcome.Found, found.Outcome);
        Assert.Equal(expected, Written(found));
    }

    /// <summary>
    /// A wrong pattern makes no expression.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The pattern "(", and "a(" over lines.
    ///
    /// Steps:
    /// - Make the expressions.
    ///
    /// Expected:
    /// - None.
    /// </remarks>
    [Fact]
    public void Make_RefusesAWrongPattern()
    {
        Assert.Null(RegexSearch.Make("(", matchCase: true, Long));
        Assert.Null(RegexSearch.Make(@"a(\n", matchCase: true, Long));
    }

    /// <summary>
    /// A search that reaches its time limit ends as too long and keeps none of its matches, the expression's own limit stopping a match
    /// that backtracks; one asked to stop ends as stopped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line with a match at its start and then 40 "a" and "!"; the pattern "^x|(a+)+$", which backtracks exponentially over the "a";
    ///   a limit of 50 ms.
    ///
    /// Steps:
    /// - Find the matches; find them again, asked to stop at once.
    ///
    /// Expected:
    /// - The expression's limit is 50 ms; too long, no matches; stopped, no matches.
    /// </remarks>
    [Fact]
    public void Find_EndsAtTheTimeLimit()
    {
        TextBufferSnapshot text = new TextBuffer("x\n" + new string('a', 40) + "!").Snapshot();
        TimedRegex regex = RegexSearch.Make("^x|(a+)+$", matchCase: true, TimeSpan.FromMilliseconds(50))!;

        RegexFound tooLong = RegexSearch.Find(text, regex, static () => false, TimeProvider.System);
        RegexFound stopped = RegexSearch.Find(text, RegexSearch.Make("a", matchCase: true, Long)!, static () => true, TimeProvider.System);

        Assert.Equal(TimeSpan.FromMilliseconds(50), regex.MatchTimeout);
        Assert.Equal((RegexOutcome.TooLong, 0), (tooLong.Outcome, tooLong.Count));
        Assert.Equal((RegexOutcome.Stopped, 0), (stopped.Outcome, stopped.Count));
    }

    /// <summary>
    /// The limit is on the whole search, not on each match: a search whose matches are each quick but together take longer than the limit
    /// ends as too long.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 100 lines of "a"; a clock that moves 1 ms each time it is read; a limit of 20 ms.
    ///
    /// Steps:
    /// - Find "a".
    ///
    /// Expected:
    /// - Too long, no matches.
    /// </remarks>
    [Fact]
    public void Find_LimitsTheWholeSearch()
    {
        TextBufferSnapshot text = new TextBuffer(string.Concat(Enumerable.Repeat("a\n", 100))).Snapshot();
        TimedRegex regex = RegexSearch.Make("a", matchCase: true, TimeSpan.FromMilliseconds(20))!;

        RegexFound found = RegexSearch.Find(text, regex, static () => false, new StepClock());

        Assert.Equal((RegexOutcome.TooLong, 0), (found.Outcome, found.Count));
    }

    /// <summary>
    /// Matches of their own lengths, some of length 0, follow edits as the matches of plain text do: one that an edit touches, or that
    /// is empty inside the text replaced, is gone; the ones after it move; an empty one at a place where text is inserted stays before it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 matches 10 apart, of lengths 0 to 4 from a fixed seed.
    ///
    /// Steps:
    /// - 2,000 edits at places from a fixed seed, each of 0 to 12 characters replaced by 0 to 12.
    ///
    /// Expected:
    /// - After each, the matches are those of a list that is written anew for each edit, and the first match from a place, and the
    ///   first that ends after it, are that list's.
    /// </remarks>
    [Fact]
    public void Matches_OfTheirOwnLengths_FollowTheEdits()
    {
        var random = new Random(2494);
        List<(int At, int Length)> model = [.. Enumerable.Range(0, 200).Select(i => (i * 10, random.Next(5)))];
        var matches = new FindMatches();
        matches.Take(new FoundText([.. model.Select(static m => m.At)], model.Count, 0, [.. model.Select(static m => m.Length)]));
        int length = 2_000;
        for (int i = 0; i < 2_000; i++)
        {
            int start = random.Next(length + 1);
            int oldEnd = Math.Min(length, start + random.Next(13));
            int newEnd = start + random.Next(13);
            _ = model.RemoveAll(m => m.At + m.Length > start && m.At < oldEnd);
            model = [.. model.Select(m => m.At >= oldEnd && !(m.Length == 0 && m.At == start) ? (m.At + newEnd - oldEnd, m.Length) : m)];
            length += newEnd - oldEnd;

            matches.Changed(start, oldEnd, newEnd);

            Assert.Equal(
                model.Select(static m => new TextSelection(m.At, m.At + m.Length)),
                Enumerable.Range(0, matches.Count).Select(at => matches[at])
            );
            int from = random.Next(length + 1);
            int first = model.FindIndex(m => m.At >= from);
            Assert.Equal(first < 0 ? model.Count : first, matches.FirstFrom(from));
            int around = model.FindIndex(m => m.At + m.Length > from);
            Assert.Equal(around < 0 ? model.Count : around, matches.FirstEndingAfter(from));
        }
    }

    /// <summary>
    /// The finder looks for a regular expression on the pool, with matches of their own lengths; with whole words alone it keeps the
    /// matches that are whole words; a pattern that is not one finds nothing and tells why, and a later search that finds clears it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "ab abb xabb"; a pool and a UI queue that run when the test says.
    ///
    /// Steps:
    /// - Look for "ab+" as a regular expression; then with whole words alone; then for "("; then for "b".
    ///
    /// Expected:
    /// - 0:2, 3:3, 8:3; then 0:2 and 3:3; then none, the pattern not valid; then 1, 4, 5, 9, and 10 of length 1, with no problem.
    /// </remarks>
    [Fact]
    public void Finder_LooksForARegularExpression()
    {
        var buffer = new TextBuffer("ab abb xabb");
        var pool = new Queue<Action>();
        var ui = new QueueContext();
        var finder = new TextFinder(buffer, static () => { }) { Worker = pool.Enqueue };
        ui.Run(() =>
        {
            finder.Search("ab+", matchCase: true, wholeWord: false, regex: true);
            Step();
            Assert.Equal("0:2 3:3 8:3", Matches());

            finder.Search("ab+", matchCase: true, wholeWord: true, regex: true);
            Step();
            Assert.Equal("0:2 3:3", Matches());

            finder.Search("(", matchCase: true, wholeWord: false, regex: true);
            Step();
            Assert.Equal((RegexOutcome.Invalid, string.Empty), (finder.Problem, Matches()));

            finder.Search("b", matchCase: true, wholeWord: false, regex: true);
            Step();
            Assert.Equal((RegexOutcome.Found, "1:1 4:1 5:1 9:1 10:1"), (finder.Problem, Matches()));
        });

        string Matches() =>
            string.Join(' ', Enumerable.Range(0, finder.Matches.Count).Select(i => $"{finder.Matches[i].Start}:{finder.Matches[i].Length}"));

        void Step()
        {
            pool.Dequeue()();
            ui.Drain();
        }
    }

    /// <summary>
    /// A search by a regular expression that runs out of its time finds nothing and tells so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 100 lines of "a"; a clock that moves 1 ms each time it is read; a limit of 20 ms.
    ///
    /// Steps:
    /// - Look for "a" as a regular expression.
    ///
    /// Expected:
    /// - No match, and the search took too long.
    /// </remarks>
    [Fact]
    public void Finder_TellsASearchThatTookTooLong()
    {
        var buffer = new TextBuffer(string.Concat(Enumerable.Repeat("a\n", 100)));
        var pool = new Queue<Action>();
        var ui = new QueueContext();
        var finder = new TextFinder(buffer, static () => { })
        {
            Worker = pool.Enqueue,
            Limit = TimeSpan.FromMilliseconds(20),
            Time = new StepClock(),
        };
        ui.Run(() =>
        {
            finder.Search("a", matchCase: true, wholeWord: false, regex: true);
            pool.Dequeue()();
            ui.Drain();
        });

        Assert.Equal((RegexOutcome.TooLong, 0), (finder.Problem, finder.Matches.Count));
    }

    private static string Written(RegexFound found)
    {
        var parts = new string[found.Count];
        for (int i = 0; i < found.Count; i++)
        {
            parts[i] = $"{found.Starts[i]}:{found.Lengths[i]}";
        }

        return string.Join(' ', parts);
    }

    // A clock that moves 1 ms each time it is read.
    private sealed class StepClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1_000;

        public override long GetTimestamp() => ++_now;
    }
}
