using System.Globalization;
using System.Text;
using XylemUI.Primitives;

namespace XylemUI.Markdown;

/// <summary>
/// Reads a block of HTML into the document's blocks (design §13.1, "HTML"): <c>h1</c> to <c>h6</c>, <c>p</c>, <c>blockquote</c>,
/// <c>ul</c>, <c>ol</c>, <c>li</c>, <c>pre</c>, <c>hr</c>, and <c>table</c> with its rows and cells, and the tags of text that
/// <see cref="InlineHtml"/> knows. Any other tag shows as text, and a comment shows nothing. A tag still open where the HTML ends
/// closes there. White space between words is one space, as in a browser, except in <c>pre</c>.
/// </summary>
internal sealed class HtmlReader
{
    private readonly string _source;
    private readonly InlineBuilder _inline = new();
    private readonly InlineHtml _html = new();
    private readonly List<Frame> _frames = [];
    private TextKind _text;
    private int _level;

    private HtmlReader(string source, List<Block> into)
    {
        _source = source;
        _frames.Add(new Frame(FrameKind.Root, into));
    }

    private enum TextKind : byte
    {
        None,
        Paragraph,
        Heading,
        Cell,
    }

    private enum FrameKind : byte
    {
        Root,
        Quote,
        List,
        Item,
        Table,
    }

    /// <summary>
    /// Reads a block of HTML.
    /// </summary>
    /// <param name="html">The HTML.</param>
    /// <param name="into">The list that the blocks are added to.</param>
    public static void Read(string html, List<Block> into) => new HtmlReader(html, into).Run(0, html.Length);

    /// <summary>
    /// Reads whether a tag is one of the tags that the reader turns into blocks.
    /// </summary>
    /// <param name="name">The tag's name, in lower case.</param>
    /// <returns><see langword="true"/> for a tag of blocks.</returns>
    public static bool IsBlock(string name) =>
        name
            is "h1"
                or "h2"
                or "h3"
                or "h4"
                or "h5"
                or "h6"
                or "p"
                or "hr"
                or "pre"
                or "blockquote"
                or "ul"
                or "ol"
                or "li"
                or "table"
                or "tr"
                or "td"
                or "th"
                or "thead"
                or "tbody"
                or "tfoot";

    private Frame Top => _frames[^1];

    private void Run(int start, int end)
    {
        int i = start;
        while (i < end)
        {
            char c = _source[i];
            if (c == '<')
            {
                HtmlTag tag = HtmlTag.Read(_source, i, end);
                if (tag.Kind != HtmlTagKind.None)
                {
                    i = Tag(tag, i, end);
                    continue;
                }
            }

            i = Text(i, end);
        }

        Flush();
        while (_frames.Count > 1)
        {
            Pop();
        }
    }

    // Reads text up to the next '<' after the first character, with its entities and its white space as a browser shows them.
    private int Text(int at, int end)
    {
        int i = at;
        while (i < end && (i == at || _source[i] != '<'))
        {
            char c = _source[i];
            if (c is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                if (_text != TextKind.None && _inline.Length > 0 && _inline.Last is not (' ' or '\n'))
                {
                    _inline.Append(' ');
                }

                i++;
                continue;
            }

            if (c == '&' && Entity(i, end) is ({ } decoded, int length))
            {
                OpenText();
                _inline.Append(decoded);
                i += length;
                continue;
            }

            int run = i + 1;
            while (run < end && _source[run] is not (' ' or '\t' or '\n' or '\r' or '\f' or '<' or '&'))
            {
                run++;
            }

            OpenText();
            _inline.Append(_source.AsSpan(i, run - i));
            i = run;
        }

        return i;
    }

    private (string? Text, int Length) Entity(int at, int end)
    {
        int close = _source.AsSpan(at, Math.Min(end - at, 40)).IndexOf(';');
        if (close < 2)
        {
            return (null, 0);
        }

        ReadOnlySpan<char> name = _source.AsSpan(at + 1, close - 1);
        string? text;
        if (name[0] == '#')
        {
            bool hex = name.Length > 1 && name[1] is 'x' or 'X';
            ReadOnlySpan<char> digits = name[(hex ? 2 : 1)..];
            text =
                int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int code)
                && code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF)
                    ? char.ConvertFromUtf32(code)
                    : null;
        }
        else
        {
            text = Markdig.Helpers.EntityHelper.DecodeEntity(name);
        }

        return (text, text is null ? 0 : close + 1);
    }

    private int Tag(HtmlTag tag, int at, int end)
    {
        int next = at + tag.Length;
        if (tag.Kind == HtmlTagKind.Comment)
        {
            return next;
        }

        bool start = tag.Kind == HtmlTagKind.Start;
        bool isTag = tag.Kind is HtmlTagKind.Start or HtmlTagKind.End;
        switch (isTag ? tag.Name : string.Empty)
        {
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                Flush();
                if (start)
                {
                    StartText(TextKind.Heading);
                    _level = tag.Name[1] - '0';
                }

                return next;
            case "p":
                Flush();
                if (start)
                {
                    StartText(TextKind.Paragraph);
                }

                return next;
            case "hr":
                Flush();
                if (start)
                {
                    BlocksForText().Add(new RuleBlock());
                }

                return next;
            case "pre":
                Flush();
                return start ? Pre(next, end) : next;
            case "blockquote":
                Flush();
                if (start)
                {
                    Push(FrameKind.Quote);
                }
                else
                {
                    PopTo(FrameKind.Quote);
                }

                return next;
            case "ul" or "ol":
                Flush();
                if (start)
                {
                    int? first = null;
                    if (tag.Name == "ol")
                    {
                        first = int.TryParse(tag.Attribute("start"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : 1;
                    }

                    Push(FrameKind.List).Start = first;
                }
                else
                {
                    PopTo(FrameKind.List);
                }

                return next;
            case "li":
                Flush();
                if (start)
                {
                    if (Top.Kind == FrameKind.Item)
                    {
                        Pop();
                    }

                    if (Top.Kind != FrameKind.List)
                    {
                        Push(FrameKind.List);
                    }

                    Push(FrameKind.Item);
                }
                else
                {
                    PopTo(FrameKind.Item);
                }

                return next;
            case "table":
                Flush();
                if (start)
                {
                    Push(FrameKind.Table);
                }
                else
                {
                    PopTo(FrameKind.Table);
                }

                return next;
            case "tr":
                Flush();
                if (Table() is { } row)
                {
                    row.EndRow();
                    if (start)
                    {
                        row.Row = [];
                    }
                }

                return next;
            case "td" or "th":
                Flush();
                if (start && Table() is { } cell)
                {
                    cell.Row ??= [];
                    StartText(TextKind.Cell);
                }

                return next;
            case "thead" or "tbody" or "tfoot":
                return next;
            default:
                if (!(isTag && InlineHtml.IsText(tag.Name)) || start)
                {
                    OpenText();
                }

                _html.Take(_source, at, tag, _inline);
                return next;
        }
    }

    // The text of a pre, to its end tag or the end of the HTML: the tags in it are dropped and the entities read; a line break
    // right after the start tag is not part of it, as in HTML.
    private int Pre(int at, int end)
    {
        int close = _source.AsSpan(at, end - at).IndexOf("</pre", StringComparison.OrdinalIgnoreCase);
        int contentEnd = close < 0 ? end : at + close;
        var text = new StringBuilder();
        int i = at;
        if (i < contentEnd && _source[i] == '\r')
        {
            i++;
        }

        if (i < contentEnd && _source[i] == '\n')
        {
            i++;
        }

        while (i < contentEnd)
        {
            char c = _source[i];
            if (c == '<' && HtmlTag.Read(_source, i, contentEnd) is { Kind: not HtmlTagKind.None } tag)
            {
                i += tag.Length;
                continue;
            }

            if (c == '&' && Entity(i, contentEnd) is ({ } decoded, int length))
            {
                _ = text.Append(decoded);
                i += length;
                continue;
            }

            if (c != '\r')
            {
                _ = text.Append(c);
            }

            i++;
        }

        if (text.Length > 0 && text[^1] == '\n')
        {
            text.Length--;
        }

        BlocksForText().Add(new CodeBlock(string.Empty, text.ToString()));
        if (close < 0)
        {
            return end;
        }

        HtmlTag endTag = HtmlTag.Read(_source, contentEnd, end);
        return endTag.Kind == HtmlTagKind.End ? contentEnd + endTag.Length : contentEnd + 5;
    }

    private void StartText(TextKind kind)
    {
        _text = kind;
        _html.Reset();
    }

    // Starts a paragraph for text or a tag of text that comes outside any block.
    private void OpenText()
    {
        if (_text == TextKind.None)
        {
            if (Top.Kind == FrameKind.List)
            {
                Push(FrameKind.Item);
            }

            StartText(TextKind.Paragraph);
        }
    }

    private void Flush()
    {
        if (_text == TextKind.None)
        {
            return;
        }

        TextKind kind = _text;
        _text = TextKind.None;
        _inline.TrimEnd();
        InlineText text = _inline.Build();
        if (kind == TextKind.Cell && Table() is { Row: { } row })
        {
            row.Add(new TableCellBlock(text));
        }
        else if (kind != TextKind.Paragraph || text.Text.Length > 0)
        {
            BlocksForText().Add(kind == TextKind.Heading ? new HeadingBlock(_level, text) : new ParagraphBlock(text));
        }
    }

    // The blocks that text goes into: those of the innermost frame that holds blocks; text inside a table outside its cells goes
    // before the table, as a browser shows it.
    private List<Block> BlocksForText()
    {
        for (int i = _frames.Count - 1; i >= 0; i--)
        {
            Frame frame = _frames[i];
            if (frame.Kind is FrameKind.Root or FrameKind.Quote or FrameKind.Item)
            {
                return frame.Blocks;
            }

            if (frame.Kind == FrameKind.List)
            {
                Push(FrameKind.Item);
                return Top.Blocks;
            }
        }

        return _frames[0].Blocks;
    }

    // The table whose rows and cells are being read: cells hold text only, so a cell's tags open no frame.
    private Frame? Table() => Top.Kind == FrameKind.Table ? Top : null;

    private Frame Push(FrameKind kind)
    {
        var frame = new Frame(kind, []);
        _frames.Add(frame);
        return frame;
    }

    private void PopTo(FrameKind kind)
    {
        int index = _frames.FindLastIndex(frame => frame.Kind == kind);
        if (index <= 0)
        {
            // An end tag that nothing opened shows nothing, as in a browser.
            return;
        }

        while (_frames.Count > index)
        {
            Pop();
        }
    }

    private void Pop()
    {
        Frame frame = _frames[^1];
        _frames.RemoveAt(_frames.Count - 1);
        switch (frame.Kind)
        {
            case FrameKind.Quote:
                BlocksForText().Add(new QuoteBlock([.. frame.Blocks]));
                break;
            case FrameKind.Item:
                if (Top.Kind == FrameKind.List)
                {
                    Top.Items.Add(new ListItemBlock(null, [.. frame.Blocks]));
                }
                else
                {
                    BlocksForText().AddRange(frame.Blocks);
                }

                break;
            case FrameKind.List:
                BlocksForText().Add(new ListBlock(frame.Start, [.. frame.Items]));
                break;
            case FrameKind.Table:
                frame.EndRow();
                int columns = 0;
                foreach (TableBlockRow row in frame.Rows)
                {
                    columns = Math.Max(columns, row.Cells.Count);
                }

                if (frame.Rows.Count > 0)
                {
                    BlocksForText().Add(new TableBlock(new TextAlignment[columns], [.. frame.Rows]));
                }

                break;
            default:
                break;
        }
    }

    private sealed class Frame(FrameKind kind, List<Block> blocks)
    {
        public FrameKind Kind { get; } = kind;

        public List<Block> Blocks { get; } = blocks;

        public List<ListItemBlock> Items { get; } = [];

        public List<TableBlockRow> Rows { get; } = [];

        public int? Start { get; set; }

        public List<TableCellBlock>? Row { get; set; }

        public void EndRow()
        {
            if (Row is { Count: > 0 })
            {
                Rows.Add(new TableBlockRow([.. Row]));
            }

            Row = null;
        }
    }
}
