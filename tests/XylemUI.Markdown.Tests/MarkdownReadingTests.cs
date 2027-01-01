using XylemUI.Primitives;
using XylemUI.Testing.XUnit;

namespace XylemUI.Markdown.Tests;

// What the Markdown reads as (design §13.1, "Markdown", row DV5): CommonMark's blocks and marks, the four extensions the design
// turns on (tables, strikethrough, bare links, task lists), and the unclosed marks of text that streams in.
public sealed class MarkdownReadingTests
{
    /// <summary>
    /// Headings, paragraphs, a rule, and the marks of text read as the blocks and runs of the document.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read an ATX heading, a setext heading, a paragraph with strong, emphasis, code, and strikethrough, and a rule.
    ///
    /// Expected:
    /// - Heading 1 "A", heading 2 "B", a paragraph "x y z w" with one run of each mark, and a rule.
    /// </remarks>
    [UiFact]
    public void Blocks_AndMarks_ReadAsTheDocument()
    {
        Block[] blocks = Read("# A\n\nB\n---\n\n**x** *y* `z` ~~w~~\n\n***\n");

        Assert.Collection(
            blocks,
            b => Assert.Equal((1, "A"), (Assert.IsType<HeadingBlock>(b).Level, ((HeadingBlock)b).Text.Text)),
            b => Assert.Equal((2, "B"), (Assert.IsType<HeadingBlock>(b).Level, ((HeadingBlock)b).Text.Text)),
            b =>
            {
                InlineText text = Assert.IsType<ParagraphBlock>(b).Text;
                Assert.Equal("x y z w", text.Text);
                Assert.Equal(
                    [
                        new InlineRun(0, 1, InlineMarks.Strong),
                        new InlineRun(2, 1, InlineMarks.Emphasis),
                        new InlineRun(4, 1, InlineMarks.Code),
                        new InlineRun(6, 1, InlineMarks.Strikethrough),
                    ],
                    text.Runs
                );
            },
            b => Assert.IsType<RuleBlock>(b)
        );
    }

    /// <summary>
    /// Nested marks add up, and a link marks its text with its address.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "***a*** [b **c**](https://x.test/) &amp;amp; \*".
    ///
    /// Expected:
    /// - The text "a b c &amp; *": "a" strong and emphasized, "b " linked, "c" linked and strong; the entity and the escape read as
    ///   their characters.
    /// </remarks>
    [UiFact]
    public void NestedMarks_AndLinks_AddUp()
    {
        InlineText text = Paragraph(@"***a*** [b **c**](https://x.test/) &amp; \*");

        Assert.Equal("a b c & *", text.Text);
        Assert.Equal(
            [
                new InlineRun(0, 1, InlineMarks.Strong | InlineMarks.Emphasis),
                new InlineRun(2, 2, InlineMarks.None, "https://x.test/"),
                new InlineRun(4, 1, InlineMarks.Strong, "https://x.test/"),
            ],
            text.Runs
        );
    }

    /// <summary>
    /// A bare address, an address in angle brackets, and an e-mail address in angle brackets are links.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "https://a.test/p and www.b.test and &lt;https://c.test&gt; and &lt;me@d.test&gt;".
    ///
    /// Expected:
    /// - Four linked ranges; the one that starts with "www." links to "http://www.b.test", the e-mail to "mailto:me@d.test".
    /// </remarks>
    [UiFact]
    public void BareAndAngledAddresses_AreLinks()
    {
        InlineText text = Paragraph("https://a.test/p and www.b.test and <https://c.test> and <me@d.test>");

        Assert.Equal("https://a.test/p and www.b.test and https://c.test and me@d.test", text.Text);
        Assert.Equal(["https://a.test/p", "http://www.b.test", "https://c.test", "mailto:me@d.test"], text.Runs.Select(run => run.Link));
        Assert.Equal("www.b.test", text.Text.Substring(text.Runs[1].Start, text.Runs[1].Length));
    }

    /// <summary>
    /// An image is one U+FFFC with its address and the text of its description.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "see ![a *b*](p.png \"t\") now".
    ///
    /// Expected:
    /// - "see \uFFFC now", with a run that names the image "p.png" and the text "a b".
    /// </remarks>
    [UiFact]
    public void Image_IsOneCharacter_WithItsDescription()
    {
        InlineText text = Paragraph("see ![a *b*](p.png \"t\") now");

        Assert.Equal("see \uFFFC now", text.Text);
        Assert.Equal([new InlineRun(4, 1, InlineMarks.None, null, new InlineImage("p.png", "a b"))], text.Runs);
    }

    /// <summary>
    /// A line break in a paragraph is a space, and a hard one (two spaces or a backslash at the end of the line) a line break.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "a\nb  \nc\\\nd".
    ///
    /// Expected:
    /// - "a b\nc\nd".
    /// </remarks>
    [UiFact]
    public void LineBreaks_SoftAreSpaces_HardAreBreaks() => Assert.Equal("a b\nc\nd", Paragraph("a\nb  \nc\\\nd").Text);

    /// <summary>
    /// Lists keep their start, items their blocks, and a task list item its check.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read a list of bullets with a nested ordered list that starts at 3, and a task list with one checked item.
    ///
    /// Expected:
    /// - A list without a start whose second item holds a paragraph and a list that starts at 3; a task list whose items are
    ///   checked false and true, the text without the box.
    /// </remarks>
    [UiFact]
    public void Lists_KeepTheirStart_AndChecks()
    {
        Block[] blocks = Read("- a\n- b\n\n  3. c\n  4. d\n\n---\n\n- [ ] e\n- [x] f\n");

        ListBlock bullets = Assert.IsType<ListBlock>(blocks[0]);
        Assert.Null(bullets.Start);
        Assert.Equal(2, bullets.Items.Count);
        Assert.Null(bullets.Items[0].Checked);
        ListBlock ordered = Assert.IsType<ListBlock>(bullets.Items[1].Blocks[1]);
        Assert.Equal(3, ordered.Start);
        Assert.Equal("d", Assert.IsType<ParagraphBlock>(ordered.Items[1].Blocks[0]).Text.Text);

        ListBlock tasks = Assert.IsType<ListBlock>(blocks[2]);
        Assert.Equal([false, true], tasks.Items.Select(item => item.Checked));
        Assert.Equal("e", Assert.IsType<ParagraphBlock>(tasks.Items[0].Blocks[0]).Text.Text);
    }

    /// <summary>
    /// A quote holds its blocks; a fenced block of code keeps the first word of its info string as its language, and an indented
    /// one has none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read a quote of a heading and a paragraph, a fenced block "```cs title" of two lines, and an indented block.
    ///
    /// Expected:
    /// - A quote of 2 blocks; code "cs" with "a\n  b"; code "" with "x".
    /// </remarks>
    [UiFact]
    public void QuotesAndCode_KeepTheirContent()
    {
        Block[] blocks = Read("> # h\n> p\n\n```cs title\na\n  b\n```\n\n    x\n");

        Assert.Equal(2, Assert.IsType<QuoteBlock>(blocks[0]).Blocks.Count);
        CodeBlock fenced = Assert.IsType<CodeBlock>(blocks[1]);
        Assert.Equal(("cs", "a\n  b"), (fenced.Language, fenced.Text));
        CodeBlock indented = Assert.IsType<CodeBlock>(blocks[2]);
        Assert.Equal((string.Empty, "x"), (indented.Language, indented.Text));
    }

    /// <summary>
    /// A table keeps its columns' alignment, the header as its first row, and the marks of its cells.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read a table of three columns aligned none, center, and right, with a row whose middle cell is strong.
    ///
    /// Expected:
    /// - Columns Start, Center, End; two rows; the cell "**b**" reads "b" with a strong run.
    /// </remarks>
    [UiFact]
    public void Table_KeepsAlignmentAndCells()
    {
        TableBlock table = Assert.IsType<TableBlock>(Read("| x | y | z |\n|---|:-:|--:|\n| a | **b** | c |\n")[0]);

        Assert.Equal([TextAlignment.Start, TextAlignment.Center, TextAlignment.End], table.Columns);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(["x", "y", "z"], table.Rows[0].Cells.Select(cell => cell.Text.Text));
        InlineText b = table.Rows[1].Cells[1].Text;
        Assert.Equal("b", b.Text);
        Assert.Equal([new InlineRun(0, 1, InlineMarks.Strong)], b.Runs);
    }

    /// <summary>
    /// A mark that is not closed yet, as text streams in, shows as text, and an unclosed fence makes code to the end.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "**bold" and "```py\nx = 1".
    ///
    /// Expected:
    /// - The paragraph "**bold" with no runs; code "py" with "x = 1".
    /// </remarks>
    [UiFact]
    public void UnclosedMarks_ShowAsText()
    {
        InlineText text = Paragraph("**bold");
        Assert.Equal("**bold", text.Text);
        Assert.Empty(text.Runs);

        CodeBlock code = Assert.IsType<CodeBlock>(Read("```py\nx = 1")[0]);
        Assert.Equal(("py", "x = 1"), (code.Language, code.Text));
    }

    private static Block[] Read(string markdown) => [.. new MarkdownDocument(markdown).Document.Blocks];

    private static InlineText Paragraph(string markdown) => Assert.IsType<ParagraphBlock>(Assert.Single(Read(markdown))).Text;
}
