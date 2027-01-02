using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace Documents;

/// <summary>
/// The app of the check of row DV4's document view with a screen reader (design §13.1, "文書の表示", a11y): a button "Start", which
/// takes the focus, and after it a document of a heading, a paragraph, a quote of one paragraph, and a paragraph, so that a screen
/// reader's object navigation goes from the button into the document and into the quote. With "--long", the document is instead
/// the long one of the check of reading all (<see cref="LongContent"/>).
/// </summary>
public static class DocumentsApp
{
    /// <summary>
    /// The gap between the blocks of the long document: each block, one line of text, then stands far taller than the view.
    /// </summary>
    public const float LongGap = 400;

    /// <summary>
    /// Makes the root: the button and the document's view.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root() => Root(longDocument: false);

    /// <summary>
    /// Makes the root: the button and the view of the document, or of the long document.
    /// </summary>
    /// <param name="longDocument">Whether the view shows <see cref="LongContent"/>.</param>
    /// <returns>The column.</returns>
    public static Element Root(bool longDocument) =>
        Column(
                Fluent.Button(Text("Start"), static () => { }),
                (
                    longDocument
                        ? DocumentView(LongContent(), new DocumentViewOptions { Look = new DocumentLook { BlockGap = LongGap } })
                        : DocumentView(Content())
                ).Height(240)
            )
            .Gap(12)
            .Padding(24);

    /// <summary>
    /// Makes the document: the heading "Notes", the paragraph "Before the quote.", a quote of the paragraph "Quoted words.", and the
    /// paragraph "After the quote.".
    /// </summary>
    /// <returns>The document.</returns>
    public static Document Content() =>
        new(
            new HeadingBlock(1, new InlineText("Notes")),
            new ParagraphBlock(new InlineText("Before the quote.")),
            new QuoteBlock(new ParagraphBlock(new InlineText("Quoted words."))),
            new ParagraphBlock(new InlineText("After the quote."))
        );

    /// <summary>
    /// Makes the long document of the check of reading all (row DV4's question on "全文を読む"): the heading "Long", then the
    /// paragraphs "Paragraph 1." to "Paragraph 12.", one line each, <see cref="LongGap"/> apart, so that the view makes only the
    /// first blocks while 10 lines, what NVDA reads ahead with its silent synthesizer, reach far past them.
    /// </summary>
    /// <returns>The document.</returns>
    public static Document LongContent() =>
        new([
            new HeadingBlock(1, new InlineText("Long")),
            .. Enumerable.Range(1, 12).Select(static i => new ParagraphBlock(new InlineText($"Paragraph {i}."))),
        ]);
}
