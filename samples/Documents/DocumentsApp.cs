using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace Documents;

/// <summary>
/// The app of the check of row DV4's document view with a screen reader (design §13.1, "文書の表示", a11y): a button "Start", which
/// takes the focus, and after it a document of a heading, a paragraph, a quote of one paragraph, and a paragraph, so that a screen
/// reader's object navigation goes from the button into the document and into the quote.
/// </summary>
public static class DocumentsApp
{
    /// <summary>
    /// Makes the root: the button and the document's view.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root() =>
        Column(Fluent.Button(Text("Start"), static () => { }), DocumentView(Content()).Height(240)).Gap(12).Padding(24);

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
}
