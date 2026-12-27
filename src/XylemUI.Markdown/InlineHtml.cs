using XylemUI.Primitives;

namespace XylemUI.Markdown;

/// <summary>
/// The HTML tags of text that the document's marks can show (design §13.1, "HTML"): <c>b</c>, <c>strong</c>, <c>i</c>, <c>em</c>,
/// <c>del</c>, <c>s</c>, <c>u</c>, <c>ins</c>, <c>code</c>, <c>br</c>, <c>a</c> with <c>href</c>, and <c>img</c> with <c>src</c> and
/// <c>alt</c>. It keeps the tags open in one block; what is still open when the block ends closes there.
/// </summary>
internal sealed class InlineHtml
{
    private readonly List<(string Name, InlineMarks Marks, string? Link)> _open = [];

    /// <summary>
    /// Closes every open tag, for the start of a new block.
    /// </summary>
    public void Reset() => _open.Clear();

    /// <summary>
    /// Takes one tag of text into the builder: a tag that it knows changes the marks or the link or adds a line break or an image;
    /// a tag of blocks and a comment show nothing; any other tag shows as text.
    /// </summary>
    /// <param name="text">The text that holds the tag.</param>
    /// <param name="at">Where the tag starts in <paramref name="text"/>.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="inline">The builder.</param>
    public void Take(string text, int at, HtmlTag tag, InlineBuilder inline)
    {
        if (tag.Kind == HtmlTagKind.Comment)
        {
            return;
        }

        if (!Knows(tag, inline))
        {
            inline.Append(text.AsSpan(at, tag.Length));
        }
    }

    /// <summary>
    /// Reads whether a tag is one of the tags of text.
    /// </summary>
    /// <param name="name">The tag's name, in lower case.</param>
    /// <returns><see langword="true"/> for a tag of text.</returns>
    public static bool IsText(string name) =>
        name is "b" or "strong" or "i" or "em" or "del" or "s" or "u" or "ins" or "code" or "br" or "a" or "img";

    private bool Knows(HtmlTag tag, InlineBuilder inline)
    {
        // A tag of blocks inside a paragraph has no meaning there; it shows nothing, as in a browser.
        if (tag.Kind is HtmlTagKind.Start or HtmlTagKind.End && HtmlReader.IsBlock(tag.Name))
        {
            return true;
        }

        if (tag.Kind == HtmlTagKind.End)
        {
            if (!IsText(tag.Name))
            {
                return false;
            }

            for (int i = _open.Count - 1; i >= 0; i--)
            {
                if (_open[i].Name == tag.Name)
                {
                    inline.Marks = _open[i].Marks;
                    inline.Link = _open[i].Link;
                    _open.RemoveRange(i, _open.Count - i);
                    break;
                }
            }

            // An end tag that nothing opened shows nothing, as in a browser.
            return true;
        }

        if (tag.Kind != HtmlTagKind.Start)
        {
            return false;
        }

        switch (tag.Name)
        {
            case "br":
                inline.Append('\n');
                return true;
            case "img":
                inline.AppendImage(
                    new InlineImage(tag.Attribute("src") ?? string.Empty, tag.Attribute("alt") ?? string.Empty, tag.Size("width"), tag.Size("height"))
                );
                return true;
            case "a":
                Open(tag, inline);
                if (tag.Attribute("href") is { } href)
                {
                    inline.Link = href;
                }

                return true;
            default:
                InlineMarks mark = tag.Name switch
                {
                    "b" or "strong" => InlineMarks.Strong,
                    "i" or "em" => InlineMarks.Emphasis,
                    "del" or "s" => InlineMarks.Strikethrough,
                    "u" or "ins" => InlineMarks.Underline,
                    "code" => InlineMarks.Code,
                    _ => InlineMarks.None,
                };
                if (mark == InlineMarks.None)
                {
                    return false;
                }

                Open(tag, inline);
                inline.Marks |= mark;
                return true;
        }
    }

    // A "/>" on a tag of text does not close it, as in HTML.
    private void Open(HtmlTag tag, InlineBuilder inline) => _open.Add((tag.Name, inline.Marks, inline.Link));
}
