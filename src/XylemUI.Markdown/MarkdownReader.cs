using System.Globalization;
using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax.Inlines;
using XylemUI.Primitives;
using Md = Markdig.Syntax;

namespace XylemUI.Markdown;

/// <summary>
/// Reads Markdown into the blocks of a <see cref="Document"/> with Markdig: CommonMark, with tables, strikethrough, bare links, and
/// task lists, and the common HTML tags (design §13.1, "Markdown"). It runs on any thread: it touches nothing but what it makes.
/// </summary>
internal static class MarkdownReader
{
    // The extensions that the design turns on (design §13.1, "読み取り").
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseEmphasisExtras(Markdig.Extensions.EmphasisExtras.EmphasisExtraOptions.Strikethrough)
        .UseAutoLinks()
        .UseTaskLists()
        .Build();

    /// <summary>
    /// Reads Markdown.
    /// </summary>
    /// <param name="source">The Markdown.</param>
    /// <param name="softBreaksAsLineBreaks">Whether a line break inside a paragraph is a line break; otherwise it is a space.</param>
    /// <returns>The blocks at the top.</returns>
    public static Block[] Read(string source, bool softBreaksAsLineBreaks)
    {
        Md.MarkdownDocument parsed = Markdig.Markdown.Parse(source, Pipeline);
        var blocks = new List<Block>();
        new Reader(softBreaksAsLineBreaks).Blocks(parsed, blocks);
        return [.. blocks];
    }

    private sealed class Reader(bool softBreaksAsLineBreaks)
    {
        private readonly InlineBuilder _inline = new();
        private readonly InlineHtml _html = new();
        private bool _skipSpace;
        private bool _inCell;

        public void Blocks(IEnumerable<Md.Block> blocks, List<Block> into)
        {
            foreach (Md.Block block in blocks)
            {
                OneBlock(block, into);
            }
        }

        private void OneBlock(Md.Block block, List<Block> into)
        {
            switch (block)
            {
                case Md.HeadingBlock heading:
                    into.Add(new HeadingBlock(heading.Level, Text(heading.Inline)));
                    break;
                case Md.ParagraphBlock paragraph:
                    into.Add(new ParagraphBlock(Text(paragraph.Inline)));
                    break;
                case Md.QuoteBlock quote:
                    into.Add(new QuoteBlock([.. Children(quote)]));
                    break;
                case Md.ListBlock list:
                    into.Add(List(list));
                    break;
                case Md.FencedCodeBlock fenced:
                    into.Add(new CodeBlock(fenced.Info ?? string.Empty, Lines(fenced)));
                    break;
                case Md.CodeBlock code:
                    into.Add(new CodeBlock(string.Empty, Lines(code)));
                    break;
                case Md.ThematicBreakBlock:
                    into.Add(new RuleBlock());
                    break;
                case Md.HtmlBlock html:
                    HtmlReader.Read(Lines(html), into);
                    break;
                case Table table:
                    into.Add(TableOf(table));
                    break;
                default:
                    // Link reference definitions and blank lines show nothing.
                    break;
            }
        }

        private List<Block> Children(Md.ContainerBlock container)
        {
            var children = new List<Block>();
            Blocks(container, children);
            return children;
        }

        private ListBlock List(Md.ListBlock list)
        {
            int? start = null;
            if (list.IsOrdered)
            {
                start = int.TryParse(list.OrderedStart, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 1;
            }

            var items = new List<ListItemBlock>();
            foreach (Md.Block child in list)
            {
                if (child is not Md.ListItemBlock item)
                {
                    continue;
                }

                bool? isChecked = item.Count > 0 && item[0] is Md.ParagraphBlock { Inline.FirstChild: TaskList task } ? task.Checked : null;
                items.Add(new ListItemBlock(isChecked, [.. Children(item)]));
            }

            return new ListBlock(start, [.. items]);
        }

        private static string Lines(Md.LeafBlock block)
        {
            var text = new StringBuilder();
            Markdig.Helpers.StringLine[] lines = block.Lines.Lines ?? [];
            for (int i = 0; i < block.Lines.Count; i++)
            {
                if (i > 0)
                {
                    _ = text.Append('\n');
                }

                _ = text.Append(lines[i].Slice.AsSpan());
            }

            return text.ToString();
        }

        private TableBlock TableOf(Table table)
        {
            int columns = 0;
            foreach (Md.Block row in table)
            {
                columns = Math.Max(columns, ((Md.ContainerBlock)row).Count);
            }

            var alignments = new TextAlignment[columns];
            for (int i = 0; i < columns && i < table.ColumnDefinitions.Count; i++)
            {
                alignments[i] = table.ColumnDefinitions[i].Alignment switch
                {
                    TableColumnAlign.Center => TextAlignment.Center,
                    TableColumnAlign.Right => TextAlignment.End,
                    _ => TextAlignment.Start,
                };
            }

            var rows = new List<TableBlockRow>();
            foreach (Md.Block row in table)
            {
                var cells = new List<TableCellBlock>();
                foreach (Md.Block cell in (Md.ContainerBlock)row)
                {
                    var container = (Md.ContainerBlock)cell;
                    _inCell = true;
                    cells.Add(new TableCellBlock(Text(container.Count > 0 && container[0] is Md.ParagraphBlock paragraph ? paragraph.Inline : null)));
                    _inCell = false;
                }

                rows.Add(new TableBlockRow([.. cells]));
            }

            return new TableBlock(alignments, [.. rows]);
        }

        private InlineText Text(ContainerInline? container)
        {
            _skipSpace = false;
            _html.Reset();
            if (container is not null)
            {
                Children(container);
            }

            _inline.TrimEnd();
            return _inline.Build();
        }

        // In a table's cell, "\|" is a pipe in code too: GFM splits the row's cells before it reads the code spans (spec, "Tables",
        // example 200), and Markdig keeps the backslash in the code's content.
        private void CodeContent(ReadOnlySpan<char> content)
        {
            if (!_inCell)
            {
                _inline.Append(content);
                return;
            }

            int pipe;
            while ((pipe = content.IndexOf("\\|", StringComparison.Ordinal)) >= 0)
            {
                _inline.Append(content[..pipe]);
                content = content[(pipe + 1)..];
                _inline.Append(content[..1]);
                content = content[1..];
            }

            _inline.Append(content);
        }

        private void Children(ContainerInline container)
        {
            foreach (Inline inline in container)
            {
                One(inline);
            }
        }

        private void One(Inline inline)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    ReadOnlySpan<char> content = literal.Content.AsSpan();
                    if (_skipSpace)
                    {
                        int skipped = content.Length - content.TrimStart(' ').Length;
                        _skipSpace = skipped == content.Length;
                        content = content[skipped..];
                    }

                    _inline.Append(content);
                    break;
                case HtmlEntityInline entity:
                    _inline.Append(entity.Transcoded.AsSpan());
                    break;
                case CodeInline code:
                    InlineMarks before = _inline.Marks;
                    _inline.Marks |= InlineMarks.Code;
                    CodeContent(code.Content.AsSpan());
                    _inline.Marks = before;
                    break;
                case LineBreakInline lineBreak:
                    _inline.Append(lineBreak.IsHard || softBreaksAsLineBreaks ? '\n' : ' ');
                    break;
                case EmphasisInline emphasis:
                    Emphasis(emphasis);
                    break;
                case LinkInline { IsImage: true } image:
                    _inline.AppendImage(new InlineImage(image.Url ?? string.Empty, PlainText(image)));
                    break;
                case LinkInline link:
                    string? linkBefore = _inline.Link;
                    _inline.Link = link.Url ?? string.Empty;
                    Children(link);
                    _inline.Link = linkBefore;
                    break;
                case AutolinkInline autolink:
                    string? autoBefore = _inline.Link;
                    _inline.Link = autolink.IsEmail ? "mailto:" + autolink.Url : autolink.Url;
                    _inline.Append(autolink.Url);
                    _inline.Link = autoBefore;
                    break;
                case HtmlInline html:
                    HtmlTag tag = HtmlTag.Read(html.Tag, 0, html.Tag.Length);
                    if (tag.Kind == HtmlTagKind.None)
                    {
                        _inline.Append(html.Tag);
                    }
                    else
                    {
                        _html.Take(html.Tag, 0, tag, _inline);
                    }

                    break;
                case TaskList:
                    _skipSpace = true;
                    break;
                case DelimiterInline delimiter:
                    // A '[' or "![" that no link closed: its text shows, and so does what follows it.
                    _inline.Append(delimiter.ToLiteral());
                    Children(delimiter);
                    break;
                case ContainerInline container:
                    Children(container);
                    break;
                default:
                    break;
            }
        }

        private void Emphasis(EmphasisInline emphasis)
        {
            InlineMarks mark = emphasis.DelimiterChar switch
            {
                '~' => InlineMarks.Strikethrough,
                _ when emphasis.DelimiterCount >= 2 => InlineMarks.Strong,
                _ => InlineMarks.Emphasis,
            };
            InlineMarks before = _inline.Marks;
            _inline.Marks |= mark;
            Children(emphasis);
            _inline.Marks = before;
        }

        // The text that stands for an image: what its description shows, without marks (CommonMark's `alt`).
        private static string PlainText(ContainerInline container)
        {
            var text = new StringBuilder();
            Collect(container, text);
            return text.ToString();

            static void Collect(ContainerInline container, StringBuilder text)
            {
                foreach (Inline inline in container)
                {
                    switch (inline)
                    {
                        case LiteralInline literal:
                            _ = text.Append(literal.Content.AsSpan());
                            break;
                        case HtmlEntityInline entity:
                            _ = text.Append(entity.Transcoded.AsSpan());
                            break;
                        case CodeInline code:
                            _ = text.Append(code.Content);
                            break;
                        case LineBreakInline:
                            _ = text.Append(' ');
                            break;
                        case AutolinkInline autolink:
                            _ = text.Append(autolink.Url);
                            break;
                        case DelimiterInline delimiter:
                            _ = text.Append(delimiter.ToLiteral());
                            Collect(delimiter, text);
                            break;
                        case ContainerInline inner:
                            Collect(inner, text);
                            break;
                        default:
                            break;
                    }
                }
            }
        }
    }
}
