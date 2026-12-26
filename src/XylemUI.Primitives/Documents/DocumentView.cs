using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The view of a document (design §13.1, "文書の表示").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes the view of a document (design §13.1, "文書の表示"): a box that scrolls down, with the blocks at the top of the document's
    /// tree in a virtualized list keyed by their <see cref="Block.Id"/>, so that only the blocks that show, and those within the cache
    /// extent, are made, and a change of the document makes again only the blocks it changes. A paragraph, a heading, a list and its
    /// items, a quote, a block of code, a table, and a rule each show as their kind, with their role in the accessibility tree; the
    /// view is a document. A table wider than the view scrolls across by itself. The view has no look of its own: headings and
    /// strong runs are bold, emphasized runs italic, struck runs struck through, and underlined runs underlined; an image shows its
    /// alternative text.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The view's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DocumentView(Document document) => DocumentView(document, DocumentLook.Plain, null);

    /// <summary>
    /// Makes the view of a document with a look, which the theme gives, and the list's state, which the tests read.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="look">The look.</param>
    /// <param name="state">The list's state; <see langword="null"/> for a new one.</param>
    /// <returns>The view's box.</returns>
    internal static Element DocumentView(Document document, DocumentLook look, VirtualListState? state)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(look);
        RequireScope(nameof(DocumentView));
        return Box()
            .Overflow(Overflow.Visible, Overflow.Scroll)
            .Gap(look.BlockGap)
            .Accessible(DocumentBlocks.DocumentInfo)
            .VirtualFor(document.TopBlocks, item => DocumentBlocks.MakeRow(item, look), state);
    }
}
