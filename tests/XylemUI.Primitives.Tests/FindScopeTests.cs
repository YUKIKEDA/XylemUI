using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

// The range a code field's search is kept in (row CE1b, design §13.1, "本格的なコードエディタ", the detailed behaviors 2 and 4): the range a
// selection makes, the matches in it alone, and the range following the edits. It reads no font, so it runs on every OS.
public sealed class FindScopeTests
{
    /// <summary>
    /// A selection over lines keeps the search in their whole lines, without the last when the selection ends at its start; one in a
    /// line keeps its characters; a caret makes none, as VS Code's find in selection.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a selection.
    ///
    /// Steps:
    /// - Take the range of the selection.
    ///
    /// Expected:
    /// - The range given, its end before the last line's break; none for a caret.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="anchor">The selection's anchor.</param>
    /// <param name="caret">Its caret.</param>
    /// <param name="expected">The range as "start:end", or "none".</param>
    [Theory]
    [InlineData("aa\nbb\ncc\ndd", 4, 4, "none")]
    [InlineData("aa\nbb\ncc\ndd", 4, 5, "4:5")]
    [InlineData("aa\nbb\ncc\ndd", 4, 9, "3:8")]
    [InlineData("aa\nbb\ncc\ndd", 9, 4, "3:8")]
    [InlineData("aa\nbb\ncc\ndd", 4, 10, "3:11")]
    [InlineData("aa\r\nbb\r\ncc", 1, 5, "0:6")]
    [InlineData("aa\r\nbb\r\ncc", 1, 8, "0:6")]
    public void ScopeOf_TakesWholeLinesOverLines(string text, int anchor, int caret, string expected)
    {
        (int Start, int End)? scope = TextFinder.ScopeOf(new TextBuffer(text).Snapshot(), new TextSelection(anchor, caret));

        Assert.Equal(expected, scope is { } range ? $"{range.Start}:{range.End}" : "none");
    }

    /// <summary>
    /// In a range the search counts only the matches in it, and reads the range's characters alone, so that a match across its edge is
    /// not found and <c>^</c> matches at its start; without the range it looks in the whole text again.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text; a pool and a UI queue that run when the test says.
    ///
    /// Steps:
    /// - In "ab\nab\nab", keep the search in the second line and look for "ab"; then in the whole text.
    /// - In "xabc", keep it in 1 to 3 and look for "^ab" as a regular expression, then for "abc".
    ///
    /// Expected:
    /// - "3:2", then "0:2 3:2 6:2"; "1:2", then none.
    /// </remarks>
    [Fact]
    public void Finder_FindsInTheRangeAlone()
    {
        var ui = new QueueContext();
        var pool = new Queue<Action>();
        var lines = new TextFinder(new TextBuffer("ab\nab\nab"), static () => { }) { Worker = pool.Enqueue };
        var edge = new TextFinder(new TextBuffer("xabc"), static () => { }) { Worker = pool.Enqueue };
        ui.Run(() =>
        {
            lines.SearchIn((3, 5));
            lines.Search("ab", matchCase: true, wholeWord: false);
            Step();
            Assert.Equal("3:2", Matches(lines));

            lines.SearchIn(null);
            Step();
            Assert.Equal("0:2 3:2 6:2", Matches(lines));

            edge.SearchIn((1, 3));
            edge.Search("^ab", matchCase: true, wholeWord: false, regex: true);
            Step();
            Assert.Equal("1:2", Matches(edge));

            edge.Search("abc", matchCase: true, wholeWord: false);
            Step();
            Assert.Equal(string.Empty, Matches(edge));
        });

        static string Matches(TextFinder finder) =>
            string.Join(' ', Enumerable.Range(0, finder.Matches.Count).Select(i => $"{finder.Matches[i].Start}:{finder.Matches[i].Length}"));

        void Step()
        {
            pool.Dequeue()();
            ui.Drain();
        }
    }

    /// <summary>
    /// The range follows the edits: text put at its start stays out and text put at its end comes in, as VS Code's range grows when
    /// typed at its edges; an edit before it moves it, and one that takes out an edge puts that edge at the edit.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A finder kept in 3 to 5 of a text of 8 characters.
    ///
    /// Steps:
    /// - Put "zz" at 5; put "y" at 3; take out 0 to 1; take out 1 to 3.
    ///
    /// Expected:
    /// - 3:7; 3:8; 2:7; 1:5.
    /// </remarks>
    [Fact]
    public void Scope_FollowsTheEdits()
    {
        var finder = new TextFinder(new TextBuffer("abcdefgh"), static () => { });
        finder.SearchIn((3, 5));
        var steps = new (TextBufferChange Change, string Expected)[]
        {
            (new TextBufferChange(5, 0, 2), "3:7"),
            (new TextBufferChange(3, 0, 1), "3:8"),
            (new TextBufferChange(0, 1, 0), "2:7"),
            (new TextBufferChange(1, 2, 0), "1:5"),
        };

        foreach ((TextBufferChange change, string expected) in steps)
        {
            finder.Changed(change);
            Assert.Equal(expected, $"{finder.Scope!.Value.Start}:{finder.Scope!.Value.End}");
        }
    }
}
