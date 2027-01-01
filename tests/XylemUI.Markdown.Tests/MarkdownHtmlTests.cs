using XylemUI.Primitives;
using XylemUI.Testing.XUnit;

namespace XylemUI.Markdown.Tests;

// The HTML in Markdown (design §13.1, "HTML", row DV5): the common tags read as the document's blocks and marks, any other tag shows
// as text, a comment shows nothing, and a tag still open closes at the end of its block.
public sealed class MarkdownHtmlTests
{
    /// <summary>
    /// Each tag of text in a paragraph reads as its mark.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read a paragraph with b, strong, i, em, del, s, u, ins, and code, one letter in each.
    ///
    /// Expected:
    /// - One run of each, with the mark of its tag.
    /// </remarks>
    [UiFact]
    public void TextTags_ReadAsMarks()
    {
        InlineText text = Paragraph("<b>a</b><strong>b</strong><i>c</i><em>d</em><del>e</del><s>f</s><u>g</u><ins>h</ins><code>i</code>");

        Assert.Equal("abcdefghi", text.Text);
        Assert.Equal(
            [
                new InlineRun(0, 2, InlineMarks.Strong),
                new InlineRun(2, 2, InlineMarks.Emphasis),
                new InlineRun(4, 2, InlineMarks.Strikethrough),
                new InlineRun(6, 2, InlineMarks.Underline),
                new InlineRun(8, 1, InlineMarks.Code),
            ],
            text.Runs
        );
    }

    /// <summary>
    /// A link, a line break, and an image read from their tags and attributes; a style or class is not read.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "&lt;a href=\"https://x.test/?a=1&amp;amp;b=2\" class=\"c\"&gt;l&lt;/a&gt;&lt;br&gt;&lt;img src='p.png' alt=\"P\" style=\"s\"&gt;".
    ///
    /// Expected:
    /// - "l\n\uFFFC": "l" links to the address with its entity read, and the image is "p.png" with the text "P".
    /// </remarks>
    [UiFact]
    public void LinkBreakAndImage_ReadFromTheirAttributes()
    {
        InlineText text = Paragraph("<a href=\"https://x.test/?a=1&amp;b=2\" class=\"c\">l</a><br><img src='p.png' alt=\"P\" style=\"s\">");

        Assert.Equal("l\n\uFFFC", text.Text);
        Assert.Equal(
            [
                new InlineRun(0, 1, InlineMarks.None, "https://x.test/?a=1&b=2"),
                new InlineRun(2, 1, InlineMarks.None, null, new InlineImage("p.png", "P")),
            ],
            text.Runs
        );
    }

    /// <summary>
    /// An img tag's width and height give the image its size in pixels; a value that is not a size gives none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read img tags with the width and height "120" and " 80.5px ", "50%" and "0", "-3" and "1e3", "Infinity" and "x".
    ///
    /// Expected:
    /// - Sizes 120 by 80.5; then no size for any of the others, the source and the text still read.
    /// </remarks>
    [UiFact]
    public void ImageSize_ReadsFromWidthAndHeight()
    {
        InlineText text = Paragraph(
            "<img src=\"a.png\" alt=\"A\" width=\"120\" height=\" 80.5px \">"
                + "<img src=\"b.png\" width=\"50%\" height=\"0\">"
                + "<img src=\"c.png\" width=\"-3\" height=\"1e3\">"
                + "<img src=\"d.png\" width=\"Infinity\" height=\"x\">"
        );

        Assert.Equal(
            [
                new InlineImage("a.png", "A", 120, 80.5f),
                new InlineImage("b.png", string.Empty),
                new InlineImage("c.png", string.Empty),
                new InlineImage("d.png", string.Empty),
            ],
            text.Runs.Select(run => run.Image)
        );
    }

    /// <summary>
    /// A tag that the document cannot show stays as text, a script among them, and a comment shows nothing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "a &lt;span x=1&gt;b&lt;/span&gt; &lt;script&gt;c&lt;/script&gt;&lt;!-- d --&gt;e".
    ///
    /// Expected:
    /// - The text "a &lt;span x=1&gt;b&lt;/span&gt; &lt;script&gt;c&lt;/script&gt;e" with no runs.
    /// </remarks>
    [UiFact]
    public void UnknownTags_ShowAsText_AndCommentsNot()
    {
        InlineText text = Paragraph("a <span x=1>b</span> <script>c</script><!-- d -->e");

        Assert.Equal("a <span x=1>b</span> <script>c</script>e", text.Text);
        Assert.Empty(text.Runs);
    }

    /// <summary>
    /// A tag of text that is not closed closes at the end of its block, and the next block is without its mark.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "&lt;b&gt;a\n\nb".
    ///
    /// Expected:
    /// - "a" strong, "b" without runs.
    /// </remarks>
    [UiFact]
    public void UnclosedTag_ClosesAtTheEndOfItsBlock()
    {
        Block[] blocks = Read("x <b>a\n\nb");

        Assert.Equal([new InlineRun(2, 1, InlineMarks.Strong)], Assert.IsType<ParagraphBlock>(blocks[0]).Text.Runs);
        Assert.Empty(Assert.IsType<ParagraphBlock>(blocks[1]).Text.Runs);
    }

    /// <summary>
    /// A block of HTML reads as the document's blocks: headings, paragraphs, a quote, lists, a rule, code, and a table.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read one block of HTML with h2, p (its white space spread over lines), blockquote, ol start=2 with two items, hr, pre with
    ///   an entity, and a table of a header row and a row.
    ///
    /// Expected:
    /// - Heading 2 "T"; the paragraph "a b" with "b" strong; a quote of the paragraph "q"; a list from 2 of "x" and "y"; a rule;
    ///   code "" with "&lt;i&gt;\n  j"; a table of 2 columns whose rows are "h1", "h2" and "c1", "c2".
    /// </remarks>
    [UiFact]
    public void HtmlBlock_ReadsAsBlocks()
    {
        Block[] blocks = Read(
            "<h2>T</h2>\n<p>a\n   <b>b</b></p>\n<blockquote><p>q</p></blockquote>\n<ol start=\"2\"><li>x</li><li>y</ol>\n<hr>\n"
                + "<pre><code>&lt;i&gt;\n  j\n</code></pre>\n<table><thead><tr><th>h1</th><th>h2</th></tr></thead><tr><td>c1<td>c2</table>\n"
        );

        Assert.Collection(
            blocks,
            b => Assert.Equal((2, "T"), (Assert.IsType<HeadingBlock>(b).Level, ((HeadingBlock)b).Text.Text)),
            b =>
            {
                InlineText text = Assert.IsType<ParagraphBlock>(b).Text;
                Assert.Equal("a b", text.Text);
                Assert.Equal([new InlineRun(2, 1, InlineMarks.Strong)], text.Runs);
            },
            b => Assert.Equal("q", Assert.IsType<ParagraphBlock>(Assert.Single(Assert.IsType<QuoteBlock>(b).Blocks)).Text.Text),
            b =>
            {
                ListBlock list = Assert.IsType<ListBlock>(b);
                Assert.Equal(2, list.Start);
                Assert.Equal(["x", "y"], list.Items.Select(item => Assert.IsType<ParagraphBlock>(Assert.Single(item.Blocks)).Text.Text));
            },
            b => Assert.IsType<RuleBlock>(b),
            b => Assert.Equal((string.Empty, "<i>\n  j"), (Assert.IsType<CodeBlock>(b).Language, ((CodeBlock)b).Text)),
            b =>
            {
                TableBlock table = Assert.IsType<TableBlock>(b);
                Assert.Equal(2, table.Columns.Count);
                Assert.Equal(
                    [
                        ["h1", "h2"],
                        ["c1", "c2"],
                    ],
                    table.Rows.Select(row => row.Cells.Select(cell => cell.Text.Text).ToArray())
                );
            }
        );
    }

    /// <summary>
    /// In a block of HTML, a tag the document cannot show stays as text, and a list without its end tag closes where the HTML ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "&lt;div&gt;\n&lt;ul&gt;&lt;li&gt;a\n" as a block of HTML.
    ///
    /// Expected:
    /// - The paragraph "&lt;div&gt;", then a list of one item "a".
    /// </remarks>
    [UiFact]
    public void HtmlBlock_UnknownTagsShow_AndOpenTagsClose()
    {
        Block[] blocks = Read("<div>\n<ul><li>a\n");

        Assert.Equal("<div>", Assert.IsType<ParagraphBlock>(blocks[0]).Text.Text);
        ListBlock list = Assert.IsType<ListBlock>(blocks[1]);
        Assert.Equal("a", Assert.IsType<ParagraphBlock>(Assert.Single(Assert.Single(list.Items).Blocks)).Text.Text);
    }

    private static Block[] Read(string markdown) => [.. new MarkdownDocument(markdown).Document.Blocks];

    private static InlineText Paragraph(string markdown) => Assert.IsType<ParagraphBlock>(Assert.Single(Read(markdown))).Text;
}
