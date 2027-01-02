using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

/// <summary>
/// The search of a text (design §13.1, "文書とコードの表示", "検索の欄").
/// </summary>
public sealed class TextFinderTests
{
    /// <summary>
    /// The matches are those of a plain search of the whole text, also where a match lies over the parts the text is read in.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text of 100,000 characters of "a", "b", "A", and line ends, from a fixed seed.
    ///
    /// Steps:
    /// - Find "a", "ab", "aba", "aaaa", and 9,000 characters of the text from 40,000 on, with the case and without.
    ///
    /// Expected:
    /// - Each time the offsets a loop over string.IndexOf finds, which goes on after the end of each match.
    /// </remarks>
    [Fact]
    public void Find_IsAPlainSearchOfTheWholeText()
    {
        var random = new Random(1893);
        string text = string.Create(100_000, random, static (into, random) => random.GetItems("abA\n", into));
        TextBufferSnapshot snapshot = new TextBuffer(text).Snapshot();
        foreach (string query in (string[])["a", "ab", "aba", "aaaa", text.Substring(40_000, 9_000)])
        {
            foreach (bool matchCase in (bool[])[true, false])
            {
                StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                List<int> expected = [];
                for (int at = text.IndexOf(query, comparison); at >= 0; at = text.IndexOf(query, at + query.Length, comparison))
                {
                    expected.Add(at);
                }

                FoundText found = TextSearch.Find(snapshot, query, matchCase, wholeWord: false, room: 0, static () => false);

                Assert.NotEmpty(expected);
                Assert.Equal(expected, found.Starts[..found.Count]);
                Assert.Equal(query.Length, found.Length);
            }
        }
    }

    /// <summary>
    /// A whole word has no letter, digit, or underscore next to it; a query that starts or ends with another character asks nothing of
    /// that side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Find each query as a whole word.
    ///
    /// Expected:
    /// - The offsets of the case.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="query">The query.</param>
    /// <param name="expected">The offsets.</param>
    [Theory]
    [InlineData("cat concat cats cat_ cat1 (cat) cat", "cat", new[] { 0, 27, 32 })]
    [InlineData("caaat aa", "aa", new[] { 6 })]
    [InlineData("a.b xa.by", ".", new[] { 1, 6 })]
    [InlineData("été t", "t", new[] { 4 })]
    [InlineData("\U00020000x x", "x", new[] { 4 })]
    public void Find_WholeWord_LooksAtTheCharactersAround(string text, string query, int[] expected)
    {
        FoundText found = TextSearch.Find(new TextBuffer(text).Snapshot(), query, matchCase: false, wholeWord: true, room: 0, static () => false);

        Assert.Equal(expected, found.Starts[..found.Count]);
    }

    /// <summary>
    /// The matches follow edits at any places: one that an edit touches is gone, the ones after it move, and the others stay.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 200 matches of 3 characters, 10 apart.
    ///
    /// Steps:
    /// - 2,000 edits at places from a fixed seed, each of 0 to 12 characters replaced by 0 to 12.
    ///
    /// Expected:
    /// - After each, the matches are those of a list that is written anew for each edit, and the first match from a place, and the
    ///   first that ends after it, are that list's.
    /// </remarks>
    [Fact]
    public void Matches_FollowTheEdits()
    {
        var random = new Random(1893);
        List<int> model = [.. Enumerable.Range(0, 200).Select(static i => i * 10)];
        var matches = new FindMatches();
        matches.Take(new FoundText([.. model], model.Count, 3));
        int length = 2_000;
        for (int i = 0; i < 2_000; i++)
        {
            int start = random.Next(length + 1);
            int oldEnd = Math.Min(length, start + random.Next(13));
            int newEnd = start + random.Next(13);
            _ = model.RemoveAll(at => at + 3 > start && at < oldEnd);
            model = [.. model.Select(at => at >= oldEnd ? at + newEnd - oldEnd : at)];
            length += newEnd - oldEnd;

            matches.Changed(start, oldEnd, newEnd);

            Assert.Equal(model.Select(static at => new TextSelection(at, at + 3)), Enumerable.Range(0, matches.Count).Select(at => matches[at]));
            int from = random.Next(length + 1);
            int first = model.FindIndex(at => at >= from);
            Assert.Equal(first < 0 ? model.Count : first, matches.FirstFrom(from));
            int around = model.FindIndex(at => at + 3 > from);
            Assert.Equal(around < 0 ? model.Count : around, matches.FirstEndingAfter(from));
        }
    }

    /// <summary>
    /// One search runs at a time, on the pool; what it found in an older text, or for an older query, is thrown away, and the matches
    /// from before stay, moved with the edits, until the search of the text now is done.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "x ab ab"; a pool and a UI queue that run when the test says.
    ///
    /// Steps:
    /// - Look for "ab", and run both. Put "ab " at the start, and then another at the start; run the pool's work and the UI queue once;
    ///   run both again. Look for nothing.
    ///
    /// Expected:
    /// - 2 matches, told once. After the edits the two have moved by 6, with one work in the pool; the first run takes nothing and
    ///   starts one more, which finds 4. At the end none, at once.
    /// </remarks>
    [Fact]
    public void Search_RunsOnThePool_AndKeepsOnlyWhatIsOfTheTextNow()
    {
        var buffer = new TextBuffer("x ab ab");
        var pool = new Queue<Action>();
        var ui = new QueueContext();
        int told = 0;
        var finder = new TextFinder(buffer, () => told++) { Worker = pool.Enqueue };
        buffer.Changed += change => finder.Changed(change);
        ui.Run(() =>
        {
            finder.Search("ab", matchCase: false, wholeWord: false);
            Assert.True(finder.Searching);
            Step();
            Assert.Equal((1, false), (told, finder.Searching));
            Assert.Equal([2, 5], Starts());

            buffer.Replace(0, 0, "ab ");
            buffer.Replace(0, 0, "ab ");
            Assert.Single(pool);
            Assert.Equal([8, 11], Starts());
            Step();
            Assert.Equal((1, true), (told, finder.Searching));
            Assert.Equal([8, 11], Starts());
            Step();
            Assert.Equal((2, false), (told, finder.Searching));
            Assert.Equal([0, 3, 8, 11], Starts());

            finder.Search(string.Empty, matchCase: false, wholeWord: false);
            Assert.Empty(pool);
            Assert.Equal(3, told);
            Assert.Empty(Starts());
        });

        int[] Starts() => [.. Enumerable.Range(0, finder.Matches.Count).Select(i => finder.Matches[i].Start)];

        void Step()
        {
            pool.Dequeue()();
            ui.Drain();
        }
    }

    /// <summary>
    /// A search runs on a thread of the pool unless it is given another, and its matches come on the UI thread.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The text "ab ab"; a UI queue.
    ///
    /// Steps:
    /// - Look for "ab"; run the UI queue until the matches come.
    ///
    /// Expected:
    /// - None at once; then 2, told on the thread that runs the queue.
    /// </remarks>
    [Fact]
    public void Search_OfItsOwn_RunsOnThePool()
    {
        var ui = new QueueContext();
        int told = 0;
        var finder = new TextFinder(new TextBuffer("ab ab"), () => told = Environment.CurrentManagedThreadId);
        ui.Run(() =>
        {
            finder.Search("ab", matchCase: false, wholeWord: false);
            Assert.Equal((0, true), (finder.Matches.Count, finder.Searching));

            Assert.True(
                SpinWait.SpinUntil(
                    () =>
                    {
                        ui.Drain();
                        return !finder.Searching;
                    },
                    TimeSpan.FromSeconds(60)
                )
            );
        });

        Assert.Equal((2, Environment.CurrentManagedThreadId), (finder.Matches.Count, told));
    }
}
