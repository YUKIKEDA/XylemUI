using System.Text.RegularExpressions;

namespace XylemUI.Primitives.Tests;

// The text a match is replaced with (row CE1b, design §13.1, "本格的なコードエディタ"): VS Code's replace pattern with .NET's ${name},
// and the case of the match kept. It reads no font, so it runs on every OS.
public sealed class ReplacePatternTests
{
    /// <summary>
    /// The replace text is read as VS Code reads it, with .NET's ${name}: groups by number up to 99, a number past the groups read as a
    /// shorter one and its digits, the whole match, $$, \n, \t, \\, the case changes before a group, and the rest kept as written.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text, a pattern, and a replace text.
    ///
    /// Steps:
    /// - Match the pattern in the text and build the replacement.
    ///
    /// Expected:
    /// - The replacement given.
    /// </remarks>
    /// <param name="text">The text matched.</param>
    /// <param name="pattern">The pattern.</param>
    /// <param name="replace">The replace text.</param>
    /// <param name="expected">The replacement.</param>
    [Theory]
    [InlineData("ab", "(a)(b)", "$2$1", "ba")]
    [InlineData("ab", "(a)b", "$12", "a2")]
    [InlineData("ab", "ab", "$12", "$12")]
    [InlineData("abcdefghijkl", "(a)(b)(c)(d)(e)(f)(g)(h)(i)(j)(k)(l)", "$12$10", "lj")]
    [InlineData("ab", "ab", "[$0|$&]", "[ab|ab]")]
    [InlineData("ab", "(a)b", "$$1", "$1")]
    [InlineData("ab", "(?<x>a)b", "${x}-${1}", "a-a")]
    [InlineData("ab", "(?<x>a)b", "${y}", "${y}")]
    [InlineData("ab", "(a)b", "${5}", "${5}")]
    [InlineData("ab", "(a)(?<x>z)?b", "[${x}]", "[]")]
    [InlineData("ab", "ab", "1\\n2\\t3\\\\4", "1\n2\t3\\4")]
    [InlineData("ab", "ab", "\\q$q", "\\q$q")]
    [InlineData("ab", "ab", "x\\", "x\\")]
    [InlineData("ab", "ab", "x$", "x$")]
    [InlineData("foo bar", "(\\w+) (\\w+)", "\\u$1 \\U$2", "Foo BAR")]
    [InlineData("FOO BAR", "(\\w+) (\\w+)", "\\l$1 \\L$2", "fOO bar")]
    [InlineData("abc", "(abc)", "\\u\\l\\U$1", "AbC")]
    [InlineData("abc", "(abc)", "\\u-$1", "-Abc")]
    public void Build_ReadsTheReplaceText(string text, string pattern, string replace, string expected)
    {
        Match match = Regex.Match(text, pattern);

        Assert.Equal(expected, ReplacePattern.Parse(replace).Build(match, preserveCase: false));
    }

    /// <summary>
    /// A replace text that takes no group is a static value: it keeps the case of the match when that is asked, and one that takes a group
    /// does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The match "Foo" and the replace texts "bar\n" and "$0bar".
    ///
    /// Steps:
    /// - Build each with the case kept.
    ///
    /// Expected:
    /// - "Bar\n", and "Foobar" as written.
    /// </remarks>
    [Fact]
    public void Build_KeepsTheCaseOnlyOfAStaticValue()
    {
        Match match = Regex.Match("Foo", "Foo");

        Assert.False(ReplacePattern.Parse("bar\\n").TakesGroups);
        Assert.Equal("Bar\n", ReplacePattern.Parse("bar\\n").Build(match, preserveCase: true));
        Assert.True(ReplacePattern.Parse("$0bar").TakesGroups);
        Assert.Equal("Foobar", ReplacePattern.Parse("$0bar").Build(match, preserveCase: true));
        Assert.Equal("$1\\n", ReplacePattern.Plain("$1\\n").Build(match, preserveCase: false));
    }

    /// <summary>
    /// The case of the text replaced is kept as VS Code keeps it: all upper, all lower, the first letter's, and each part between
    /// hyphens or between underscores when both texts have as many.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A text replaced and a replacement.
    ///
    /// Steps:
    /// - Keep the case.
    ///
    /// Expected:
    /// - The text given.
    /// </remarks>
    /// <param name="matched">The text replaced.</param>
    /// <param name="replacement">The replacement.</param>
    /// <param name="expected">The replacement with the case kept.</param>
    [Theory]
    [InlineData("FOO", "bar", "BAR")]
    [InlineData("foo", "BAR", "bar")]
    [InlineData("Foo", "bar", "Bar")]
    [InlineData("fOO", "Bar", "bar")]
    [InlineData("Foo-BAR", "baz-qux", "Baz-QUX")]
    [InlineData("foo_Bar", "baz_qux", "baz_Qux")]
    [InlineData("Foo-Bar", "baz-qux-x", "Baz-qux-x")]
    [InlineData("Foo-B_r", "b-a_z", "B-a_z")]
    [InlineData("", "bar", "bar")]
    [InlineData("123", "bar", "BAR")]
    [InlineData("Foo", "", "")]
    public void WithCaseOf_KeepsTheCaseAsVsCode(string matched, string replacement, string expected) =>
        Assert.Equal(expected, ReplacePattern.WithCaseOf(matched, replacement));
}
