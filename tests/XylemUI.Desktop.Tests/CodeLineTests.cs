using XylemUI.Primitives;
using XylemUI.Text;

namespace XylemUI.Desktop.Tests;

// One line of a code field as it is drawn (row DV3, design §13.1, "文書とコードの表示"): its tabs, its cut, and the positions of both.
// Its language is made by HarfBuzz, which the Linux and macOS runs do not have (testing.mdc).
public sealed class CodeLineTests
{
    /// <summary>
    /// A tab shows as spaces to its next stop, counted in columns; positions go both ways, one inside a tab to its nearer side.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The line "a", tab, "漢", tab, "b"; tab stops of 4.
    ///
    /// Steps:
    /// - Write it; map each position to the text drawn, and each of that text back.
    ///
    /// Expected:
    /// - "a", 3 spaces, "漢", 2 spaces, "b"; 0, 1, 4, 5, 7, 8 and back.
    /// </remarks>
    [Fact]
    public void Tabs_ShowAsSpacesToTheirStops()
    {
        CodeLine line = Make();

        line.Write("a\t漢\tb", tabSize: 4);

        Assert.Equal("a   漢  b", line.Text.Leaf.Text.ToString());
        Assert.Equal([0, 1, 4, 5, 7, 8], Enumerable.Range(0, 6).Select(line.ToShown));
        Assert.Equal([0, 1, 1, 2, 2, 3, 4, 4, 5], Enumerable.Range(0, 9).Select(line.FromShown));
    }

    /// <summary>
    /// A line past 10,000 characters shows them and "…", no half of a pair at the cut; a position past the cut is at the "…".
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line of 9,999 characters, an emoji (two code units), and 10 more characters.
    ///
    /// Steps:
    /// - Write it; map its end, and the end of the text drawn.
    ///
    /// Expected:
    /// - 9,999 characters and "…"; both at 9,999.
    /// </remarks>
    [Fact]
    public void ALongLine_IsCutWithAnEllipsis()
    {
        CodeLine line = Make();
        string text = new string('n', 9_999) + "😀" + new string('n', 10);

        line.Write(text, tabSize: 4);

        Assert.Equal(new string('n', 9_999) + "…", line.Text.Leaf.Text.ToString());
        Assert.Equal(9_999, line.ToShown(text.Length));
        Assert.Equal(9_999, line.FromShown(10_000));
    }

    /// <summary>
    /// A character that would break the line, or that has no look, is shown by one that does not.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A line with NUL, a form feed, DEL, a next line, and a line separator.
    ///
    /// Steps:
    /// - Write it.
    ///
    /// Expected:
    /// - The pictures of the first three, and U+FFFD for the others.
    /// </remarks>
    [Fact]
    public void Controls_AreShownByPictures()
    {
        CodeLine line = Make();

        line.Write("\0\f\u007F\u0085\u2028", tabSize: 4);

        Assert.Equal("\u2400\u240C\u2421\uFFFD\uFFFD", line.Text.Leaf.Text.ToString());
    }

    private static CodeLine Make() => new(Elements.DefaultTextStyle(TextLanguage.FromTag("und")));
}
