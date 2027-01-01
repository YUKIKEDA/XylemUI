using XylemUI.Primitives;
using XylemUI.Testing.XUnit;

namespace XylemUI.Markdown.Tests;

// The Markdown document as its text changes (design §13.1, "Markdown", row DV5): the constructor reads at once; Text and Append read
// on a background thread, and each reading changes only the blocks that changed, keeping the identities of the others; SourceOf gives
// the Markdown between two positions.
public sealed class MarkdownDocumentTests
{
    /// <summary>
    /// The constructor reads the text before it returns.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make a document of "# a\n\nb" and read its blocks at once.
    ///
    /// Expected:
    /// - A heading and a paragraph; Text is the text given.
    /// </remarks>
    [UiFact]
    public void Constructor_ReadsAtOnce()
    {
        var markdown = new MarkdownDocument("# a\n\nb");

        Assert.Collection(markdown.Document.Blocks, b => Assert.IsType<HeadingBlock>(b), b => Assert.IsType<ParagraphBlock>(b));
        Assert.Equal("# a\n\nb", markdown.Text);
    }

    /// <summary>
    /// Text that streams in changes only the last block, which keeps its identity, and adds the new ones; the blocks before keep
    /// their instances and identities.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of "# a\n\nb".
    ///
    /// Steps:
    /// - Append "c", wait for the reading; append "\n\nd", wait.
    ///
    /// Expected:
    /// - Text follows each append at once. After the first: the heading is the same instance, the paragraph "bc" has the old
    ///   paragraph's identity. After the second: the same two and a new paragraph "d".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Append_ChangesOnlyTheLastBlock_AndKeepsIdentities()
    {
        var markdown = new MarkdownDocument("# a\n\nb");
        Block heading = markdown.Document.Blocks[0];
        BlockId paragraph = markdown.Document.Blocks[1].Id;

        markdown.Append("c");
        Assert.Equal("# a\n\nbc", markdown.Text);
        await markdown.WhenRead();

        Assert.Same(heading, markdown.Document.Blocks[0]);
        Assert.Equal(paragraph, markdown.Document.Blocks[1].Id);
        Assert.Equal("bc", Assert.IsType<ParagraphBlock>(markdown.Document.Blocks[1]).Text.Text);

        markdown.Append("\n\nd");
        await markdown.WhenRead();

        Assert.Equal(3, markdown.Document.Blocks.Count);
        Assert.Same(heading, markdown.Document.Blocks[0]);
        Assert.Equal(paragraph, markdown.Document.Blocks[1].Id);
        Assert.Equal("d", Assert.IsType<ParagraphBlock>(markdown.Document.Blocks[2]).Text.Text);
    }

    /// <summary>
    /// Text added while a reading runs is read once after it, and the document ends with the whole text.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of "".
    ///
    /// Steps:
    /// - Append "a", " b", " c" one after another without waiting, then wait.
    ///
    /// Expected:
    /// - One paragraph "a b c".
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AppendsDuringAReading_AreReadAfterIt()
    {
        var markdown = new MarkdownDocument();

        markdown.Append("a");
        markdown.Append(" b");
        markdown.Append(" c");
        await markdown.WhenRead();

        Assert.Equal("a b c", Assert.IsType<ParagraphBlock>(Assert.Single(markdown.Document.Blocks)).Text.Text);
    }

    /// <summary>
    /// A new Text keeps the blocks at the start and the end that did not change, and takes out the ones that went.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of "a\n\nb\n\nc\n\nd".
    ///
    /// Steps:
    /// - Set Text to "a\n\nx\n\nd", wait.
    ///
    /// Expected:
    /// - "a" and "d" are the same instances; "x" has the identity of "b"; "c" is gone.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task Text_KeepsTheSameBlocks_AtBothEnds()
    {
        var markdown = new MarkdownDocument("a\n\nb\n\nc\n\nd");
        Block[] before = [.. markdown.Document.Blocks];

        markdown.Text = "a\n\nx\n\nd";
        await markdown.WhenRead();

        IReadOnlyList<Block> after = markdown.Document.Blocks;
        Assert.Equal(3, after.Count);
        Assert.Same(before[0], after[0]);
        Assert.Equal(before[1].Id, after[1].Id);
        Assert.Equal("x", Assert.IsType<ParagraphBlock>(after[1]).Text.Text);
        Assert.Same(before[3], after[2]);
    }

    /// <summary>
    /// A definition of a link added at the end changes how a paragraph before it reads.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A document of "see [a]\n\n".
    ///
    /// Steps:
    /// - Append "[a]: https://x.test/", wait.
    ///
    /// Expected:
    /// - The paragraph "see a", with "a" linked to "https://x.test/", and the same identity as before.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LaterDefinition_ChangesTheBlockBefore()
    {
        var markdown = new MarkdownDocument("see [a]\n\n");
        BlockId id = markdown.Document.Blocks[0].Id;

        markdown.Append("[a]: https://x.test/");
        await markdown.WhenRead();

        ParagraphBlock paragraph = Assert.IsType<ParagraphBlock>(Assert.Single(markdown.Document.Blocks));
        Assert.Equal(id, paragraph.Id);
        Assert.Equal("see a", paragraph.Text.Text);
        Assert.Equal([new InlineRun(4, 1, InlineMarks.None, "https://x.test/")], paragraph.Text.Runs);
    }

    /// <summary>
    /// A text longer than 10,000 characters is read on a background thread: the document is empty until the reading ends.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make documents of 10,000 and of 10,001 characters of one paragraph; read their blocks at once; wait for the second.
    ///
    /// Expected:
    /// - The first has its paragraph at once; the second has none, then its paragraph.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task LongText_IsReadInTheBackground()
    {
        var at = new MarkdownDocument(new string('a', MarkdownDocument.ReadAtOnceLength));
        var after = new MarkdownDocument(new string('a', MarkdownDocument.ReadAtOnceLength + 1));

        _ = Assert.Single(at.Document.Blocks);
        Assert.Empty(after.Document.Blocks);
        await after.WhenRead();
        Assert.Equal(MarkdownDocument.ReadAtOnceLength + 1, Assert.IsType<ParagraphBlock>(Assert.Single(after.Document.Blocks)).Text.Text.Length);
    }

    /// <summary>
    /// A line break inside a paragraph is a space by default, and a line break with softBreaksAsLineBreaks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Read "a\nb" both ways.
    ///
    /// Expected:
    /// - "a b"; "a\nb".
    /// </remarks>
    [UiFact]
    public void SoftBreaks_AreSpaces_OrLineBreaks()
    {
        Assert.Equal("a b", Assert.IsType<ParagraphBlock>(new MarkdownDocument("a\nb").Document.Blocks[0]).Text.Text);
        Assert.Equal("a\nb", Assert.IsType<ParagraphBlock>(new MarkdownDocument("a\nb", softBreaksAsLineBreaks: true).Document.Blocks[0]).Text.Text);
    }
}
