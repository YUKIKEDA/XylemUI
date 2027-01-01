using XylemUI;
using XylemUI.Markdown;
using XylemUI.Primitives;
using static XylemUI.Elements;
using static XylemUI.Primitives.Primitive;

namespace Markdown;

/// <summary>
/// The app of row DV5 (design §13.1, "Markdown"): one Markdown text that uses each block, each mark, the four extensions (tables,
/// strikethrough, bare links, task lists), and the HTML tags, shown by the document view.
/// </summary>
public static class MarkdownApp
{
    /// <summary>
    /// The Markdown that the window shows.
    /// </summary>
    public const string Text = """
        # Markdown

        A paragraph with **strong**, *emphasis*, `code`, ~~strikethrough~~, a [link](https://example.com/), and a bare
        address: https://example.com/docs.

        ## Lists

        1. First
        2. Second
           - Nested
           - Items

        - [x] A finished task
        - [ ] A task to do

        > A quote, with a second paragraph.
        >
        > It holds blocks like the document does.

        ```csharp
        var document = new MarkdownDocument(text);
        document.Append(" more");
        ```

        | Name | Kind | Size |
        | --- | :-: | --: |
        | notes.txt | Text | 4 KB |
        | photo.png | Image | 2 MB |

        ---

        <h3>HTML</h3>
        <p>The common tags: <b>bold</b>, <i>italic</i>, <u>underline</u>, <del>deleted</del>, and <code>code</code>.<br>
        Other tags, such as <span>this one</span>, show as text.</p>
        """;

    /// <summary>
    /// Makes the root: the document of <see cref="Text"/>.
    /// </summary>
    /// <returns>The document view.</returns>
    public static Element Root() => DocumentView(new MarkdownDocument(Text).Document).Padding(24);
}
