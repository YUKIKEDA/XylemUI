using System.Text.RegularExpressions;
using XylemUI.Text;

namespace XylemUI.Primitives.Tests;

// The replace of a code field's search (row CE1b, design §13.1, "本格的なコードエディタ", "検索の正規表現と置き換え"): groups, the line breaks of
// the replacement written as the line's, matches of length 0, a pattern over the whole text of CRLF breaks, the case of the match, one
// undo for Replace All, and one match replaced. It reads no font, so it runs on every OS.
public sealed class TextReplacerTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Replace All writes each match's groups into the replacement, as one edit that one undo takes back whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three lines "a=1", "b=2", "c=3"; the search <c>(\w)=(\w)</c>; the replacement <c>$2=$1</c>.
    ///
    /// Steps:
    /// - Replace All, then undo once.
    ///
    /// Expected:
    /// - "1=a", "2=b", "3=c", and 3 replaced; after one undo the text is as before.
    /// </remarks>
    [Fact]
    public void ReplaceAll_WritesTheGroups_AndUndoesAtOnce()
    {
        (TextBuffer buffer, CodeEditor editor, int replaced) = ReplaceAll("a=1\nb=2\nc=3", @"(\w)=(\w)", "$2=$1");

        Assert.Equal(3, replaced);
        Assert.Equal("1=a\n2=b\n3=c", TextOf(buffer));
        Assert.True(editor.Undo());
        Assert.Equal("a=1\nb=2\nc=3", TextOf(buffer));
        Assert.False(editor.CanUndo);
    }

    /// <summary>
    /// A line break that the replacement's <c>\n</c> or a typed break makes is written as the break of the line the match starts on, as
    /// Enter writes it: CRLF in a text of CRLF, and in a text of mixed breaks each line's own.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text and a search of "x"; a replacement with a line break, as <c>\n</c> or typed as CRLF or LF.
    ///
    /// Steps:
    /// - Replace All.
    ///
    /// Expected:
    /// - The text given: each new break is the break of the match's line, the last line taking the one before it.
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="replacement">The replacement.</param>
    /// <param name="expected">The text after.</param>
    [Theory]
    [InlineData("x\r\nx\r\nx", @"a\nb", "a\r\nb\r\na\r\nb\r\na\r\nb")]
    [InlineData("x\r\nx\r\nx", "a\nb", "a\r\nb\r\na\r\nb\r\na\r\nb")]
    [InlineData("x\nx\r\nx", "a\r\nb", "a\nb\na\r\nb\r\na\r\nb")]
    [InlineData("x\rx\nx", @"a\nb", "a\rb\ra\nb\na\nb")]
    public void ReplaceAll_WritesTheLinesBreak(string text, string replacement, string expected)
    {
        (TextBuffer buffer, _, int replaced) = ReplaceAll(text, "x", replacement);

        Assert.Equal(3, replaced);
        Assert.Equal(expected, TextOf(buffer));
    }

    /// <summary>
    /// Matches of length 0 are replaced, as in VS Code: <c>^</c> comments every line out, in a text of LF breaks and of CRLF breaks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Three lines; the search <c>^</c>; the replacement "// ".
    ///
    /// Steps:
    /// - Replace All.
    ///
    /// Expected:
    /// - Each line starts with "// "; 3 replaced.
    /// </remarks>
    /// <param name="lineBreak">The text's line break.</param>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void ReplaceAll_ReplacesMatchesOfLengthZero(string lineBreak)
    {
        string text = string.Join(lineBreak, "a", "b", "c");

        (TextBuffer buffer, _, int replaced) = ReplaceAll(text, "^", "// ");

        Assert.Equal(3, replaced);
        Assert.Equal(string.Join(lineBreak, "// a", "// b", "// c"), TextOf(buffer));
    }

    /// <summary>
    /// A pattern that spans lines is matched over the whole text with each break as a line feed, and its match replaced where it is in
    /// the text of CRLF breaks: <c>$&amp;</c> gives the match with its break as the line's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "ax\r\nbx\r\nc"; the search <c>x$\r?\n</c>.
    ///
    /// Steps:
    /// - Replace All with "y\n", and in another text with "[$&amp;]".
    ///
    /// Expected:
    /// - "ay\r\nby\r\nc", and "a[x\r\n]b[x\r\n]c".
    /// </remarks>
    /// <param name="replacement">The replacement.</param>
    /// <param name="expected">The text after.</param>
    [Theory]
    [InlineData(@"y\n", "ay\r\nby\r\nc")]
    [InlineData("[$&]", "a[x\r\n]b[x\r\n]c")]
    public void ReplaceAll_OverTheWholeTextOfCrlf(string replacement, string expected)
    {
        (TextBuffer buffer, _, int replaced) = ReplaceAll("ax\r\nbx\r\nc", @"x$\r?\n", replacement);

        Assert.Equal(2, replaced);
        Assert.Equal(expected, TextOf(buffer));
    }

    /// <summary>
    /// With the case preserved, a plain search's replacement takes each match's case, as VS Code's buildReplaceStringWithCasePreserved
    /// does.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "FOO Foo foo"; the plain search "foo", case-blind; the replacement "bar"; the case preserved.
    ///
    /// Steps:
    /// - Replace All.
    ///
    /// Expected:
    /// - "BAR Bar bar".
    /// </remarks>
    [Fact]
    public void ReplaceAll_PreservesTheCaseOfAPlainMatch()
    {
        var buffer = new TextBuffer("FOO Foo foo");
        var editor = new CodeEditor(buffer, tabSize: 4, spaces: true, static _ => { });
        var matches = new FindMatches();
        matches.Take(TextSearch.Find(buffer.Snapshot(), "foo", matchCase: false, wholeWord: false, room: 0, static () => false));
        TextReplacer replacer = TextReplacer.Make(buffer.Snapshot(), regex: null, "bar", preserveCase: true);

        Assert.Equal(3, editor.ReplaceAll(matches, replacer.Build, Start));

        Assert.Equal("BAR Bar bar", TextOf(buffer));
    }

    /// <summary>
    /// One match is replaced in a group of undo of its own, with its groups, and the caret goes after the replacement.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a1 b2"; the search <c>(\w)(\d)</c>; the replacement <c>$2$1</c>.
    ///
    /// Steps:
    /// - Replace the second match, then undo.
    ///
    /// Expected:
    /// - "a1 2b" with the caret at 5; after undo "a1 b2".
    /// </remarks>
    [Fact]
    public void ReplaceMatch_ReplacesOne()
    {
        var buffer = new TextBuffer("a1 b2");
        var editor = new CodeEditor(buffer, tabSize: 4, spaces: true, static _ => { });
        Regex regex = RegexSearch.Make(@"(\w)(\d)", matchCase: true, TimeSpan.FromSeconds(10))!;
        TextReplacer replacer = TextReplacer.Make(buffer.Snapshot(), regex, "$2$1", preserveCase: false);

        Assert.True(editor.ReplaceMatch(3, 2, replacer.Build(3, 2)!, Start));

        Assert.Equal("a1 2b", TextOf(buffer));
        Assert.Equal(TextSelection.Collapsed(5), editor.Selection);
        Assert.True(editor.Undo());
        Assert.Equal("a1 b2", TextOf(buffer));
    }

    /// <summary>
    /// The replacer builds nothing where the expression does not match with the length given, so that a match the text no longer has
    /// is left as it is.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "ab"; the search <c>ab</c>.
    ///
    /// Steps:
    /// - Build the replacement at 0 with the length 1, and at 1.
    ///
    /// Expected:
    /// - Null both times.
    /// </remarks>
    [Fact]
    public void Build_IsNullWhereTheExpressionDoesNotMatch()
    {
        var buffer = new TextBuffer("ab");
        Regex regex = RegexSearch.Make("ab", matchCase: true, TimeSpan.FromSeconds(10))!;
        TextReplacer replacer = TextReplacer.Make(buffer.Snapshot(), regex, "x", preserveCase: false);

        Assert.Null(replacer.Build(0, 1));
        Assert.Null(replacer.Build(1, 1));
    }

    private static (TextBuffer Buffer, CodeEditor Editor, int Replaced) ReplaceAll(string text, string pattern, string replacement)
    {
        var buffer = new TextBuffer(text);
        var editor = new CodeEditor(buffer, tabSize: 4, spaces: true, static _ => { });
        Regex regex = RegexSearch.Make(pattern, matchCase: true, TimeSpan.FromSeconds(10))!;
        RegexFound found = RegexSearch.Find(buffer.Snapshot(), regex, static () => false, TimeProvider.System);
        var matches = new FindMatches();
        matches.Take(found.Found);
        TextReplacer replacer = TextReplacer.Make(buffer.Snapshot(), regex, replacement, preserveCase: false);
        int replaced = editor.ReplaceAll(matches, replacer.Build, Start);
        return (buffer, editor, replaced);
    }

    private static string TextOf(TextBuffer buffer) => buffer.GetText(0, buffer.Length);
}
