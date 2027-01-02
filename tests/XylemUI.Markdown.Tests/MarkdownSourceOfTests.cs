using XylemUI.Primitives;
using XylemUI.Testing.XUnit;

namespace XylemUI.Markdown.Tests;

// "Markdown としてコピー" (design §13.1, "選択とコピー", row DV5): SourceOf writes the part between two positions from the document, so
// that a mark the range cuts closes at its edge, with the rules of MarkdownWriter for each kind of block.
public sealed class MarkdownSourceOfTests
{
    /// <summary>
    /// An image with a size is written as an img tag, so that a copy keeps its size; read again, it gives the same image.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The paragraph "x " and an img tag with the source "a b.png", the text "say \"hi\" &amp;", the width 120 and the height 80.5.
    ///
    /// Steps:
    /// - Take the whole paragraph, and read what it gives as a new document.
    ///
    /// Expected:
    /// - "x &lt;img src=\"a b.png\" alt=\"say &amp;quot;hi&amp;quot; &amp;amp;\" width=\"120\" height=\"80.5\"&gt;", which reads as the
    ///   same image.
    /// </remarks>
    [UiFact]
    public void ImageWithASize_IsWrittenAsATag()
    {
        (MarkdownDocument markdown, BlockId p) = One("x <img src=\"a b.png\" alt=\"say &quot;hi&quot; &amp;\" width=\"120\" height=\"80.5\">");

        string source = markdown.SourceOf(new(p, 0), new(p, 3));

        Assert.Equal("x <img src=\"a b.png\" alt=\"say &quot;hi&quot; &amp;\" width=\"120\" height=\"80.5\">", source);
        (MarkdownDocument again, _) = One(source);
        Assert.Equal(
            new InlineImage("a b.png", "say \"hi\" &", 120, 80.5f),
            Assert.IsType<ParagraphBlock>(Assert.Single(again.Document.Blocks)).Text.Runs.Single(run => run.Image is not null).Image
        );
    }

    /// <summary>
    /// A part of a strong run is written with its marks on both sides; the white space at its edge goes outside them.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The paragraph "very **important** words".
    ///
    /// Steps:
    /// - Take offsets 7 to 11 ("port"), 4 to 12 (" importa"), and 0 to 20 (all).
    ///
    /// Expected:
    /// - "**port**"; " **importa**"; "very **important** words".
    /// </remarks>
    [UiFact]
    public void PartOfAMark_IsClosedAtTheEdge()
    {
        (MarkdownDocument markdown, BlockId p) = One("very **important** words");

        Assert.Equal("**port**", markdown.SourceOf(new(p, 7), new(p, 11)));
        Assert.Equal(" **importa**", markdown.SourceOf(new(p, 4), new(p, 12)));
        Assert.Equal("very **important** words", markdown.SourceOf(new(p, 0), new(p, 20)));
    }

    /// <summary>
    /// Nested marks, a link, code, and an image are written from their runs; the characters of marks in text are escaped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The paragraph "***a*** [b **c**](https://x.test/) `d` ![e](f.png) 2\*3".
    ///
    /// Steps:
    /// - Take the whole paragraph, in reverse order.
    ///
    /// Expected:
    /// - The same Markdown.
    /// </remarks>
    [UiFact]
    public void Marks_LinksCodeAndImages_AreWritten()
    {
        (MarkdownDocument markdown, BlockId p) = One(@"***a*** [b **c**](https://x.test/) `d` ![e](f.png) 2\*3");
        int length = Assert.IsType<ParagraphBlock>(markdown.Document.Blocks[0]).Text.Text.Length;

        Assert.Equal(@"***a*** [b **c**](https://x.test/) `d` ![e](f.png) 2\*3", markdown.SourceOf(new(p, length), new(p, 0)));
    }

    /// <summary>
    /// Blocks are written with their prefixes: a heading's "#", a quote's "&gt; ", a list's markers and boxes, and code in a fence.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A heading, a quote, an ordered list from 3 with a task list inside, and a block of code.
    ///
    /// Steps:
    /// - Take from offset 2 of the heading to offset 3 of the code.
    ///
    /// Expected:
    /// - The heading's part with "#", the quote, the list with its numbers and the inner boxes, and the code's first 3 characters
    ///   in a fence with its language.
    /// </remarks>
    [UiFact]
    public void Blocks_AreWrittenWithTheirPrefixes()
    {
        var markdown = new MarkdownDocument("# Title\n\n> q1\n>\n> q2\n\n3. a\n4. b\n   - [x] c\n\n```cs\nvar x;\n```");
        IReadOnlyList<Block> blocks = markdown.Document.Blocks;

        string written = markdown.SourceOf(new(blocks[0].Id, 2), new(blocks[3].Id, 3));

        Assert.Equal("# tle\n\n> q1\n>\n> q2\n\n3. a\n4. b\n   - [x] c\n\n```cs\nvar\n```", written);
    }

    /// <summary>
    /// A part of a table writes the header row, the alignments, and the rows it touches, with the cells outside it empty.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A table of a header and two rows, aligned none and right.
    ///
    /// Steps:
    /// - Take from offset 1 of the second row's first cell to the end of its second cell.
    ///
    /// Expected:
    /// - An empty header row, the alignments, and "| 2 | b\|c |".
    /// </remarks>
    [UiFact]
    public void PartOfATable_KeepsItsHeaderAndAlignments()
    {
        var markdown = new MarkdownDocument("| h | i |\n|---|--:|\n| 1 | a |\n| x2 | b\\|c |");
        TableBlock table = Assert.IsType<TableBlock>(markdown.Document.Blocks[0]);
        TableCellBlock first = table.Rows[2].Cells[0];
        TableCellBlock second = table.Rows[2].Cells[1];

        string written = markdown.SourceOf(new(first.Id, 1), new(second.Id, second.Text.Text.Length));

        Assert.Equal("|  |  |\n| --- | --: |\n| 2 | b\\|c |", written);
    }

    /// <summary>
    /// An image keeps the marks of its run, a link around it among them; a '!' just before a link is escaped, so that the link does
    /// not read as an image.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The paragraph "[![a](b.png)](https://x.test/) **![c](d.png)** wow\![e](https://y.test/)".
    ///
    /// Steps:
    /// - Take the whole paragraph, and read what it gives as a new document.
    ///
    /// Expected:
    /// - The same Markdown, which reads as the same runs: the first image links, the second is strong, and the last is a link
    ///   after the text "wow!".
    /// </remarks>
    [UiFact]
    public void ImageInALinkOrAMark_AndABangBeforeALink_AreWritten()
    {
        const string Source = @"[![a](b.png)](https://x.test/) **![c](d.png)** wow\![e](https://y.test/)";
        (MarkdownDocument markdown, BlockId p) = One(Source);
        InlineText text = Assert.IsType<ParagraphBlock>(markdown.Document.Blocks[0]).Text;

        string written = markdown.SourceOf(new(p, 0), new(p, text.Text.Length));

        Assert.Equal(Source, written);
        (MarkdownDocument again, _) = One(written);
        InlineText read = Assert.IsType<ParagraphBlock>(again.Document.Blocks[0]).Text;
        Assert.Equal(text.Text, read.Text);
        Assert.Equal(text.Runs, read.Runs);
        Assert.Contains(read.Runs, run => run.Image is { Source: "b.png" } && run.Link == "https://x.test/");
        Assert.Contains(read.Runs, run => run.Image is { Source: "d.png" } && (run.Marks & InlineMarks.Strong) != 0);
        Assert.EndsWith("wow!e", read.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A pipe in code in a table's cell is escaped, so that the cell does not end there.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table "| h |" with the cell "`a\|b`".
    ///
    /// Steps:
    /// - Take the cell's text, and read what it gives as a new document.
    ///
    /// Expected:
    /// - "|  |\n| --- |\n| `a\|b` |" (the header is not in the range), which reads as one cell with the code "a|b".
    /// </remarks>
    [UiFact]
    public void PipeInCodeInACell_IsEscaped()
    {
        var markdown = new MarkdownDocument("| h |\n|---|\n| `a\\|b` |");
        TableCellBlock cell = Assert.IsType<TableBlock>(markdown.Document.Blocks[0]).Rows[1].Cells[0];
        Assert.Equal("a|b", cell.Text.Text);

        string written = markdown.SourceOf(new(cell.Id, 0), new(cell.Id, cell.Text.Text.Length));

        Assert.Equal("|  |\n| --- |\n| `a\\|b` |", written);
        TableCellBlock again = Assert.IsType<TableBlock>(new MarkdownDocument(written).Document.Blocks[0]).Rows[1].Cells[0];
        Assert.Equal("a|b", again.Text.Text);
        Assert.Equal([new InlineRun(0, 3, InlineMarks.Code, null)], again.Text.Runs);
    }

    /// <summary>
    /// SourceOf refuses a position in a block that is not the document's, and an offset outside the block's text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The paragraph "ab".
    ///
    /// Steps:
    /// - Ask with a paragraph made apart, and with offset 3 of the paragraph.
    ///
    /// Expected:
    /// - ArgumentException both times.
    /// </remarks>
    [UiFact]
    public void SourceOf_RefusesPositionsOutsideTheDocument()
    {
        (MarkdownDocument markdown, BlockId p) = One("ab");
        var other = new ParagraphBlock(new InlineText("x"));

        _ = Assert.Throws<ArgumentException>(() => markdown.SourceOf(new(other.Id, 0), new(p, 0)));
        _ = Assert.Throws<ArgumentException>(() => markdown.SourceOf(new(p, 0), new(p, 3)));
    }

    private static (MarkdownDocument Markdown, BlockId Paragraph) One(string text)
    {
        var markdown = new MarkdownDocument(text);
        return (markdown, Assert.IsType<ParagraphBlock>(Assert.Single(markdown.Document.Blocks)).Id);
    }
}
