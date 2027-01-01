using System.Globalization;
using System.Text;
using XylemUI.Primitives;

namespace XylemUI.Markdown;

/// <summary>
/// Writes the part of a document between two positions as Markdown, for "Markdown としてコピー" (design §13.1, "選択とコピー"). It
/// writes from the document, not by cutting the text it was read from, so that a mark cut by the selection is closed where the
/// selection ends: of "**very important**", "important" alone writes "**important**".
/// </summary>
/// <remarks>
/// The blocks that the range touches are written in order, apart by an empty line: a paragraph as its text, a heading with its
/// "#", a block of code inside a fence with its language, a rule as "---". A quote puts "&gt; " before each line of its blocks; a
/// list writes each item it touches with its marker ("- ", or its number in the list and "."), its box ("[ ] ", "[x] "), and its
/// blocks indented under the marker, one item a line. A table writes its header row, the row of the columns' alignments, and the
/// rows it touches; a cell outside the range is empty, and the header row is empty when the range does not reach it, since a
/// table of Markdown needs one. In a block cut by the range only its part inside is written; a block whose part is empty is left
/// out. In text, each run's marks open and close around its part: a link as [text](address), strong as "**", emphasis as "*",
/// strikethrough as "~~", underline as the HTML tag u, and code in backticks; the white space at the edge of a marked part goes
/// outside its marks, so that they close. An image is written when its character is inside. The characters that Markdown would
/// read as marks are escaped with a backslash, and a line break is a backslash at the end of the line ("&lt;br&gt;" in a cell).
/// </remarks>
internal sealed class MarkdownWriter
{
    private readonly Dictionary<Block, (int First, int Last)> _spans = new(ReferenceEqualityComparer.Instance);
    private readonly List<Block> _leaves = [];
    private int _start;
    private int _startOffset;
    private int _end;
    private int _endOffset;

    private MarkdownWriter() { }

    private enum Mark : byte
    {
        Link,
        Strong,
        Emphasis,
        Strikethrough,
        Underline,
        Code,
    }

    /// <summary>
    /// Writes the part of a document between two positions.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="start">The one position.</param>
    /// <param name="end">The other; it may come before <paramref name="start"/>.</param>
    /// <returns>The Markdown.</returns>
    /// <exception cref="ArgumentException">A position names no block of the document that holds text, or an offset outside its
    /// text.</exception>
    public static string Write(Document document, DocumentPosition start, DocumentPosition end)
    {
        var writer = new MarkdownWriter();
        foreach (Block block in document.Blocks)
        {
            writer.Index(block);
        }

        (int a, int aOffset) = writer.Find(start, nameof(start));
        (int b, int bOffset) = writer.Find(end, nameof(end));
        if (a > b || (a == b && aOffset > bOffset))
        {
            (a, aOffset, b, bOffset) = (b, bOffset, a, aOffset);
        }

        (writer._start, writer._startOffset, writer._end, writer._endOffset) = (a, aOffset, b, bOffset);
        return writer.Blocks(document.Blocks);
    }

    private static int Length(Block leaf) =>
        leaf switch
        {
            ParagraphBlock paragraph => paragraph.Text.Text.Length,
            HeadingBlock heading => heading.Text.Text.Length,
            TableCellBlock cell => cell.Text.Text.Length,
            CodeBlock code => code.Text.Length,
            _ => -1,
        };

    // Numbers the blocks that hold text, and the rules, in the order of the document, and keeps each block's first and last.
    private (int First, int Last) Index(Block block)
    {
        int first = _leaves.Count;
        switch (block)
        {
            case ListBlock list:
                foreach (ListItemBlock item in list.Items)
                {
                    _ = Index(item);
                }

                break;
            case ListItemBlock item:
                IndexAll(item.Blocks);
                break;
            case QuoteBlock quote:
                IndexAll(quote.Blocks);
                break;
            case TableBlock table:
                foreach (TableBlockRow row in table.Rows)
                {
                    foreach (TableCellBlock cell in row.Cells)
                    {
                        _ = Index(cell);
                    }
                }

                break;
            default:
                _leaves.Add(block);
                break;
        }

        (int First, int Last) span = (first, _leaves.Count - 1);
        _spans[block] = span;
        return span;
    }

    private void IndexAll(IReadOnlyList<Block> blocks)
    {
        foreach (Block block in blocks)
        {
            _ = Index(block);
        }
    }

    private (int Leaf, int Offset) Find(DocumentPosition position, string name)
    {
        for (int i = 0; i < _leaves.Count; i++)
        {
            if (_leaves[i].Id == position.Block)
            {
                int length = Length(_leaves[i]);
                if (length < 0 || position.Offset < 0 || position.Offset > length)
                {
                    break;
                }

                return (i, position.Offset);
            }
        }

        throw new ArgumentException("The position is not inside the text of a block of this document.", name);
    }

    private bool Touches(Block block) => _spans[block] is var (first, last) && last >= _start && first <= _end && first <= last;

    // The part of a leaf's text inside the range.
    private (int From, int To) Part(Block leaf, int length)
    {
        int index = _spans[leaf].First;
        int from = index == _start ? _startOffset : 0;
        int to = index == _end ? _endOffset : length;
        return (from, to);
    }

    private string Blocks(IReadOnlyList<Block> blocks, bool inItem = false)
    {
        var text = new StringBuilder();
        foreach (Block block in blocks)
        {
            if (!Touches(block) || BlockText(block) is not { Length: > 0 } written)
            {
                continue;
            }

            if (text.Length > 0)
            {
                // A list right after the text of an item is tight, as it was read; anything else is apart by an empty line.
                _ = text.Append(inItem && block is ListBlock ? "\n" : "\n\n");
            }

            _ = text.Append(written);
        }

        return text.ToString();
    }

    private string BlockText(Block block)
    {
        switch (block)
        {
            case ParagraphBlock paragraph:
                return Inline(paragraph, paragraph.Text, cell: false, atLineStart: true);
            case HeadingBlock heading:
                string title = Inline(heading, heading.Text, cell: false, atLineStart: false);
                return title.Length == 0 ? string.Empty : new string('#', heading.Level) + " " + title;
            case CodeBlock code:
                (int from, int to) = Part(code, code.Text.Length);
                if (from == to)
                {
                    return string.Empty;
                }

                string fence = new('`', Math.Max(3, LongestRun(code.Text, '`') + 1));
                return fence + code.Language + "\n" + code.Text[from..to] + "\n" + fence;
            case RuleBlock:
                return "---";
            case QuoteBlock quote:
                return Prefix(Blocks(quote.Blocks), "> ", "> ", ">");
            case ListBlock list:
                return List(list);
            case TableBlock table:
                return Table(table);
            default:
                return string.Empty;
        }
    }

    private string List(ListBlock list)
    {
        var text = new StringBuilder();
        for (int i = 0; i < list.Items.Count; i++)
        {
            ListItemBlock item = list.Items[i];
            if (!Touches(item))
            {
                continue;
            }

            string marker = list.Start is { } start ? (start + i).ToString(CultureInfo.InvariantCulture) + ". " : "- ";
            string box = item.Checked switch
            {
                true => "[x] ",
                false => "[ ] ",
                null => string.Empty,
            };
            if (text.Length > 0)
            {
                _ = text.Append('\n');
            }

            _ = text.Append(Prefix(Blocks(item.Blocks, inItem: true), marker + box, new string(' ', marker.Length), string.Empty));
        }

        return text.ToString();
    }

    private string Table(TableBlock table)
    {
        int columns = table.Columns.Count;
        var text = new StringBuilder();
        for (int r = 0; r < table.Rows.Count; r++)
        {
            TableBlockRow row = table.Rows[r];
            bool touched = false;
            foreach (TableCellBlock cell in row.Cells)
            {
                touched |= Touches(cell);
            }

            if (r > 0 && !touched)
            {
                continue;
            }

            _ = text.Append('|');
            for (int c = 0; c < columns; c++)
            {
                TableCellBlock? cell = c < row.Cells.Count ? row.Cells[c] : null;
                string content = cell is not null && Touches(cell) ? Inline(cell, cell.Text, cell: true, atLineStart: false) : string.Empty;
                _ = text.Append(' ').Append(content).Append(" |");
            }

            _ = text.Append('\n');
            if (r == 0)
            {
                _ = text.Append('|');
                foreach (TextAlignment alignment in table.Columns)
                {
                    _ = text.Append(
                        alignment switch
                        {
                            TextAlignment.Center => " :-: |",
                            TextAlignment.End => " --: |",
                            _ => " --- |",
                        }
                    );
                }

                _ = text.Append('\n');
            }
        }

        return text.ToString().TrimEnd('\n');
    }

    // Puts a prefix before the first line and another before each of the rest; an empty line takes the third.
    private static string Prefix(string text, string first, string rest, string empty)
    {
        if (text.Length == 0)
        {
            return string.Empty;
        }

        var result = new StringBuilder();
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                _ = result.Append('\n');
            }

            _ = lines[i].Length == 0 && i > 0 ? result.Append(empty) : result.Append(i == 0 ? first : rest).Append(lines[i]);
        }

        return result.ToString();
    }

    private string Inline(Block leaf, InlineText inline, bool cell, bool atLineStart)
    {
        string text = inline.Text;
        (int from, int to) = Part(leaf, text.Length);
        if (from >= to)
        {
            return string.Empty;
        }

        var output = new StringBuilder();
        var open = new List<(Mark Mark, string? Link)>();
        var needed = new List<(Mark Mark, string? Link)>();
        string pendingSpace = string.Empty;
        int at = from;
        int runIndex = 0;
        IReadOnlyList<InlineRun> runs = inline.Runs;
        while (at < to)
        {
            while (runIndex < runs.Count && runs[runIndex].Start + runs[runIndex].Length <= at)
            {
                runIndex++;
            }

            InlineRun? run = runIndex < runs.Count && runs[runIndex].Start <= at ? runs[runIndex] : null;
            int segmentEnd = run is { } r ? Math.Min(to, r.Start + r.Length) : Math.Min(to, runIndex < runs.Count ? runs[runIndex].Start : to);
            Needed(run, needed);
            int same = 0;
            while (same < open.Count && same < needed.Count && open[same] == needed[same])
            {
                same++;
            }

            for (int i = open.Count - 1; i >= same; i--)
            {
                _ = output.Append(Closer(open[i]));
            }

            open.RemoveRange(same, open.Count - same);
            _ = output.Append(pendingSpace);
            pendingSpace = string.Empty;

            ReadOnlySpan<char> segment = text.AsSpan(at, segmentEnd - at);
            bool code = needed.Count > 0 && needed[^1].Mark == Mark.Code;
            if (same < needed.Count)
            {
                int lead = segment.Length - segment.TrimStart(' ').Length;
                _ = output.Append(' ', lead);
                segment = segment[lead..];
                for (int i = same; i < needed.Count; i++)
                {
                    if (needed[i].Mark == Mark.Link)
                    {
                        EscapeBang(output);
                    }

                    _ = output.Append(Opener(needed[i], code ? segment : default));
                    open.Add(needed[i]);
                }
            }

            // An image takes the marks of its run, a link and strong among them, as any other text does.
            if (run is { Image: { } image })
            {
                _ = output.Append(Image(image));
            }
            else
            {
                int trail = needed.Count > 0 ? segment.Length - segment.TrimEnd(' ').Length : 0;
                pendingSpace = new string(' ', trail);
                Write(output, segment[..^trail], code, cell, atLineStart);
                if (code)
                {
                    _ = output.Append(segment[..^trail].EndsWith('`') ? " " : string.Empty).Append('`', Fence(segment[..^trail]));
                    open.RemoveAt(open.Count - 1);
                }
            }

            at = segmentEnd;
        }

        for (int i = open.Count - 1; i >= 0; i--)
        {
            _ = output.Append(Closer(open[i]));
        }

        return output.Append(pendingSpace).ToString().TrimEnd(' ');
    }

    // A '!' written just before a link's '[' would make the link an image: it is escaped there.
    private static void EscapeBang(StringBuilder output)
    {
        if (output.Length == 0 || output[^1] != '!')
        {
            return;
        }

        int backslashes = 0;
        while (backslashes < output.Length - 1 && output[output.Length - 2 - backslashes] == '\\')
        {
            backslashes++;
        }

        if (backslashes % 2 == 0)
        {
            _ = output.Insert(output.Length - 1, '\\');
        }
    }

    private static void Needed(InlineRun? run, List<(Mark Mark, string? Link)> needed)
    {
        needed.Clear();
        if (run is not { } r)
        {
            return;
        }

        if (r.Link is { } link)
        {
            needed.Add((Mark.Link, link));
        }

        if ((r.Marks & InlineMarks.Strong) != 0)
        {
            needed.Add((Mark.Strong, null));
        }

        if ((r.Marks & InlineMarks.Emphasis) != 0)
        {
            needed.Add((Mark.Emphasis, null));
        }

        if ((r.Marks & InlineMarks.Strikethrough) != 0)
        {
            needed.Add((Mark.Strikethrough, null));
        }

        if ((r.Marks & InlineMarks.Underline) != 0)
        {
            needed.Add((Mark.Underline, null));
        }

        if ((r.Marks & InlineMarks.Code) != 0 && r.Image is null)
        {
            needed.Add((Mark.Code, null));
        }
    }

    private static string Opener((Mark Mark, string? Link) mark, ReadOnlySpan<char> code) =>
        mark.Mark switch
        {
            Mark.Link => "[",
            Mark.Strong => "**",
            Mark.Emphasis => "*",
            Mark.Strikethrough => "~~",
            Mark.Underline => "<u>",
            _ => new string('`', Fence(code)) + (code.StartsWith('`') ? " " : string.Empty),
        };

    private static string Closer((Mark Mark, string? Link) mark) =>
        mark.Mark switch
        {
            Mark.Link => "](" + Address(mark.Link!) + ")",
            Mark.Strong => "**",
            Mark.Emphasis => "*",
            Mark.Strikethrough => "~~",
            Mark.Underline => "</u>",
            _ => string.Empty,
        };

    private static int Fence(ReadOnlySpan<char> code) => LongestRun(code, '`') + 1;

    private static int LongestRun(ReadOnlySpan<char> text, char c)
    {
        int longest = 0;
        int run = 0;
        foreach (char x in text)
        {
            run = x == c ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }

    private static string Address(string address) =>
        address.AsSpan().IndexOfAny(" ()<>") >= 0
            ? "<" + address.Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal) + ">"
            : address;

    // An image with a size is written as an img tag, since Markdown's image has no size (derived: the size is kept on a copy).
    private static string Image(InlineImage image)
    {
        if (image.Width is not null || image.Height is not null)
        {
            var tag = new StringBuilder("<img src=\"");
            _ = tag.Append(AttributeValue(image.Source)).Append("\" alt=\"").Append(AttributeValue(image.Alternative)).Append('"');
            if (image.Width is { } width)
            {
                _ = tag.Append(" width=\"").Append(width.ToString(CultureInfo.InvariantCulture)).Append('"');
            }

            if (image.Height is { } height)
            {
                _ = tag.Append(" height=\"").Append(height.ToString(CultureInfo.InvariantCulture)).Append('"');
            }

            return tag.Append('>').ToString();
        }

        var alt = new StringBuilder();
        Write(alt, image.Alternative, code: false, cell: false, atLineStart: false);
        return "![" + alt + "](" + Address(image.Source) + ")";
    }

    private static string AttributeValue(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace("\n", "&#10;", StringComparison.Ordinal);

    // Writes text, escaping what Markdown would read as marks or as the start of a block.
    private static void Write(StringBuilder output, ReadOnlySpan<char> text, bool code, bool cell, bool atLineStart)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\n')
            {
                _ = output.Append(
                    code ? " "
                    : cell ? "<br>"
                    : "\\\n"
                );
                continue;
            }

            // A table's cell ends at a pipe even inside code (GFM, "Tables"): there it is escaped too.
            if (code && cell && c == '|')
            {
                _ = output.Append('\\');
            }

            if (!code)
            {
                bool lineStart = atLineStart && (output.Length == 0 || output[^1] == '\n');
                if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '~' or '|' or '&' || (lineStart && c is '#' or '-' or '+' or '='))
                {
                    _ = output.Append('\\');
                }
                else if (lineStart && char.IsAsciiDigit(c))
                {
                    int digits = i;
                    while (digits < text.Length && char.IsAsciiDigit(text[digits]))
                    {
                        digits++;
                    }

                    _ = output.Append(text[i..digits]);
                    i = digits - 1;
                    if (digits < text.Length && text[digits] is '.' or ')')
                    {
                        _ = output.Append('\\');
                    }

                    continue;
                }
            }

            _ = output.Append(c);
        }
    }
}
