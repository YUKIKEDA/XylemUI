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
    /// view is a document. A table wider than the view scrolls across by itself; an image shows its alternative text.
    /// </summary>
    /// <remarks>
    /// The look comes from <see cref="DocumentViewOptions.Look"/>. Without one, the view has no colors, sizes, or fonts of its own
    /// (<see cref="DocumentLook.Plain"/>): headings, header cells, and strong runs are bold, emphasized runs italic, and struck and
    /// underlined runs have their lines; a run of code is in the font of <see cref="DocumentLook.Code"/>, so it looks like the text
    /// around it until the app or the theme gives a fixed-width font; a rule is an empty box, which leaves only the gap between the
    /// blocks; a quote shows its blocks with no frame; a list shows its bullets, numbers, and check boxes as text.
    /// </remarks>
    /// <param name="document">The document.</param>
    /// <param name="options">How the view draws the document; <see langword="null"/> for the defaults.</param>
    /// <returns>The view's box.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element DocumentView(Document document, DocumentViewOptions? options = null) =>
        DocumentView(document, options?.Look ?? DocumentLook.Plain, options?.LinkClicked, null);

    /// <summary>
    /// Makes the view of a document with a look and the list's state, which the tests read.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="look">The look.</param>
    /// <param name="linkClicked">What a click on a link calls; <see langword="null"/> for the default.</param>
    /// <param name="state">The list's state; <see langword="null"/> for a new one.</param>
    /// <returns>The view's box.</returns>
    internal static Element DocumentView(Document document, DocumentLook look, Action<string>? linkClicked, VirtualListState? state)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(look);
        RequireScope(nameof(DocumentView));

        // The view registers the group of its actions when it is made, so that its keys are in the keymap (design §7, "使わない部品の
        // 動作を exe に入れない").
        PrimitiveGroups.DocumentView();
        var parts = new DocumentParts(look, linkClicked);
        Element view = Box().Overflow(Overflow.Visible, Overflow.Scroll);

        // The document's role is the part's, under the app's, so that an app that names the view keeps it (Issue #2527).
        view.Tree!.SetPartAccessibility(view.Node, DocumentBlocks.DocumentInfo);

        // Tab reaches the links of blocks far from the ones made: the document names the next block that holds one (design §13.1,
        // "作っていないブロックのリンク").
        var options = new VirtualOptions { NextTabStop = document.NextLinkBlock };
        return view.VirtualFor(document.TopBlocks, item => DocumentBlocks.MakeRow(item, parts), state, options).Gap(look.BlockGap);
    }
}
