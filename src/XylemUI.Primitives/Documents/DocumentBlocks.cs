using XylemUI.Text;
using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <summary>
/// Makes the nodes of a document's blocks (design §13.1, "文書の表示"), with their roles in the accessibility tree (design §13.1,
/// "a11y" of the document's view).
/// </summary>
internal static class DocumentBlocks
{
    /// <summary>
    /// Gets the information of the view: a document.
    /// </summary>
    public static AccessibilityInfo DocumentInfo { get; } = new() { Role = SemanticsRole.Document };

    /// <summary>
    /// Gets the information of a row of the view, which is no node of the accessibility tree: a list's item would be read there, and
    /// the row's block is the document's child.
    /// </summary>
    public static AccessibilityInfo NoNode { get; } = new() { Role = SemanticsRole.None };

    /// <summary>
    /// Gets the information of a paragraph.
    /// </summary>
    public static AccessibilityInfo ParagraphInfo { get; } = new() { Role = SemanticsRole.Paragraph };

    private static readonly AccessibilityInfo CodeInfo = new() { Role = SemanticsRole.Code };

    private static readonly AccessibilityInfo ListInfo = new() { Role = SemanticsRole.List };

    private static readonly AccessibilityInfo ExcludedInfo = new() { Excluded = true };

    private static readonly AccessibilityInfo CheckedInfo = new()
    {
        Role = SemanticsRole.CheckBox,
        States = SemanticsStates.Checkable | SemanticsStates.Checked | SemanticsStates.ReadOnly,
    };

    private static readonly AccessibilityInfo UncheckedInfo = new()
    {
        Role = SemanticsRole.CheckBox,
        States = SemanticsStates.Checkable | SemanticsStates.ReadOnly,
    };

    // The information of a heading of each level, from 1.
    private static readonly AccessibilityInfo[] Headings =
    [
        .. Enumerable.Range(1, 6).Select(static level => new AccessibilityInfo { Role = SemanticsRole.Heading, Level = level }),
    ];

    /// <summary>
    /// Makes a row of the view: the block, made again when the document puts another block in its place with the same identity.
    /// </summary>
    /// <param name="item">The block's signal.</param>
    /// <param name="parts">What the view's blocks share.</param>
    /// <returns>The row.</returns>
    public static Element MakeRow(IReadOnlySignal<Block> item, DocumentParts parts) =>
        Column()
            .For(Computed.Create<IReadOnlyList<Block>>(() => [item.Get()]), static block => block, block => Make(block.Get(), parts))
            .Accessible(NoNode);

    /// <summary>
    /// Returns the information of a heading.
    /// </summary>
    /// <param name="level">The heading's level, from 1 to 6.</param>
    /// <returns>The information.</returns>
    public static AccessibilityInfo HeadingInfo(int level) => Headings[level - 1];

    /// <summary>
    /// Makes a block as the node of its kind. A paragraph is a box around its text: the role takes no name from its content, so the
    /// text is a node of its own under it, as AccessKit's paragraph holds its runs.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <param name="parts">What the blocks share.</param>
    /// <returns>The block's node.</returns>
    public static Element Make(Block block, DocumentParts parts) =>
        block switch
        {
            ParagraphBlock paragraph => Box(TextOf(paragraph.Text, parts, default)).Accessible(ParagraphInfo),
            HeadingBlock heading => TextOf(heading.Text, parts, parts.Look.Heading(heading.Level)).Accessible(HeadingInfo(heading.Level)),
            ListBlock list => List(list, parts),
            ListItemBlock item => Blocks(item.Blocks, parts),
            QuoteBlock quote => parts.Look.Quote(Blocks(quote.Blocks, parts)).Accessible(parts.QuoteInfo),
            CodeBlock code => Code(code, parts.Look),
            TableBlock table => Table(table, parts),
            TableCellBlock cell => TextOf(cell.Text, parts, default),
            _ => parts.Look.Rule().Accessible(Roles.Separator),
        };

    // The blocks of a list's item or of a quote, down a column.
    private static Element Blocks(IReadOnlyList<Block> blocks, DocumentParts parts)
    {
        var children = new Element[blocks.Count];
        for (int i = 0; i < children.Length; i++)
        {
            children[i] = Make(blocks[i], parts);
        }

        return Column(children).Gap(parts.Look.BlockGap);
    }

    // A list: each item after its mark, the bullet or the number, which the accessibility tree leaves out, or the box of an item
    // that has one, which it reads as a check box that cannot change.
    private static Element List(ListBlock list, DocumentParts parts)
    {
        DocumentLook look = parts.Look;
        int count = list.Items.Count;
        var items = new Element[count];
        for (int i = 0; i < count; i++)
        {
            ListItemBlock item = list.Items[i];
            Element mark = item.Checked switch
            {
                true => Elements.Text("☑").Accessible(CheckedInfo),
                false => Elements.Text("☐").Accessible(UncheckedInfo),
                null => Elements.Text(list.Start is int start ? $"{start + i}." : "•").Accessible(ExcludedInfo),
            };
            var info = new AccessibilityInfo
            {
                Role = SemanticsRole.ListItem,
                PositionInSet = i + 1,
                SizeOfSet = count,
            };
            items[i] = Elements.Row(mark, Blocks(item.Blocks, parts).FlexGrow(1)).Gap(look.BlockGap).Accessible(info);
        }

        return Column(items).Gap(look.BlockGap).Accessible(ListInfo);
    }

    // A block of code: its text, which does not wrap, in a box that scrolls across.
    private static Element Code(CodeBlock code, DocumentLook look)
    {
        SpanStyle style = look.CodeBlock;
        string text = code.Text;
        return Box(
                Elements.Text(
                    (ref NodeTextWriter writer) =>
                    {
                        using (writer.Style(style))
                        {
                            writer.Write(text);
                        }
                    }
                )
            )
            .Overflow(Overflow.Scroll, Overflow.Visible)
            .Accessible(CodeInfo);
    }

    // A table: a grid of a column for each of the table's, as wide as its widest cell, whose rows take its columns (a subgrid), so
    // that each row is a row of the accessibility tree; in a box that scrolls across, so that a table wider than the view scrolls
    // by itself. The first row is the header.
    private static Element Table(TableBlock table, DocumentParts parts)
    {
        DocumentLook look = parts.Look;
        int columns = table.Columns.Count;
        var rows = new Element[table.Rows.Count];
        for (int r = 0; r < rows.Length; r++)
        {
            bool header = r == 0;
            IReadOnlyList<TableCellBlock> cells = table.Rows[r].Cells;
            var children = new Element[cells.Count];
            for (int c = 0; c < cells.Count; c++)
            {
                var info = new AccessibilityInfo
                {
                    Role = header ? SemanticsRole.ColumnHeader : SemanticsRole.Cell,
                    Table = new SemanticsTable { ColumnIndex = c + 1 },
                };
                children[c] = TextOf(cells[c].Text, parts, header ? look.HeaderCell : default)
                    .TextAlignment(table.Columns[c])
                    .GridColumn(c + 1)
                    .Accessible(info);
            }

            rows[r] = Grid([Track.Subgrid()], [], children)
                .GridColumn(1, Math.Max(columns, 1))
                .Accessible(
                    new AccessibilityInfo
                    {
                        Role = SemanticsRole.Row,
                        Table = new SemanticsTable { RowIndex = r + 1 },
                    }
                );
        }

        Element grid = Grid([Track.Repeat(Math.Max(columns, 1), Track.Auto)], [], rows).Gap(look.CellGap);

        var tableInfo = new AccessibilityInfo
        {
            Role = SemanticsRole.Table,
            Table = new SemanticsTable { RowCount = table.Rows.Count, ColumnCount = columns },
        };
        return Box(grid).Overflow(Overflow.Scroll, Overflow.Visible).Accessible(tableInfo);
    }

    // The text of a block in the style around it, each run in the style of its marks; an image as its alternative text, and a link
    // as a range of a link in the look's link style. The links' targets are made once here, since the writer runs at each write.
    private static Element TextOf(InlineText text, DocumentParts parts, SpanStyle outer)
    {
        DocumentLook look = parts.Look;
        object?[]? targets = parts.LinkTargets(text);
        return Elements.Text((ref NodeTextWriter writer) => Write(ref writer, text, look, targets, outer));
    }

    private static void Write(ref NodeTextWriter writer, InlineText text, DocumentLook look, object?[]? targets, SpanStyle outer)
    {
        using (writer.Style(outer))
        {
            WriteRuns(ref writer, text, look, targets, outer, 0, text.Text.Length);
        }
    }

    /// <summary>
    /// Writes the part of a text from one offset to another inside the style around it, each run in the style of its marks: an
    /// image as its alternative text, and a link in the look's link style, as a range of a link where it has a target.
    /// </summary>
    /// <param name="writer">The writer, in the style around the text.</param>
    /// <param name="text">The text.</param>
    /// <param name="look">The look.</param>
    /// <param name="targets">The links' targets, one for each run; <see langword="null"/> for links that take no pointer.</param>
    /// <param name="outer">The style around the text.</param>
    /// <param name="from">The first offset written.</param>
    /// <param name="to">The offset after the last one written.</param>
    public static void WriteRuns(
        ref NodeTextWriter writer,
        InlineText text,
        DocumentLook look,
        object?[]? targets,
        in SpanStyle outer,
        int from,
        int to
    )
    {
        ReadOnlySpan<char> chars = text.Text;
        int at = from;
        for (int i = 0; i < text.Runs.Count; i++)
        {
            InlineRun run = text.Runs[i];
            int start = Math.Max(run.Start, from);
            int end = Math.Min(run.Start + run.Length, to);
            if (end <= start)
            {
                if (run.Start >= to)
                {
                    break;
                }

                continue;
            }

            writer.Write(chars[at..start]);
            InlineRun part = run with { Start = start, Length = end - start };
            switch (targets?[i])
            {
                case Uri uri:
                    using (writer.Link(uri))
                    {
                        WriteRun(ref writer, part, chars, look, outer, link: true);
                    }

                    break;
                case PointerHandler click:
                    using (writer.Link(click))
                    {
                        WriteRun(ref writer, part, chars, look, outer, link: true);
                    }

                    break;
                default:
                    WriteRun(ref writer, part, chars, look, outer, link: run.Link is not null);
                    break;
            }

            at = end;
        }

        writer.Write(chars[at..to]);
    }

    private static void WriteRun(
        ref NodeTextWriter writer,
        in InlineRun run,
        ReadOnlySpan<char> chars,
        DocumentLook look,
        in SpanStyle outer,
        bool link
    )
    {
        SpanStyle style = RunStyle(run, look, outer);
        if (link && style.Decoration is { } own && look.Link.Decoration is { } linked)
        {
            // A struck or underlined link keeps the link's lines with its own.
            style = style with { Decoration = own with { Lines = own.Lines | linked.Lines } };
        }

        using (writer.Style(link ? look.Link : default))
        using (writer.Style(style))
        {
            writer.Write(run.Image is { } image ? image.Alternative : chars.Slice(run.Start, run.Length));
        }
    }

    /// <summary>
    /// Returns the style of a run, over the style around it: code first, then bold, italic, and the lines, then the run's own style,
    /// whose values win over the look's.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="look">The look.</param>
    /// <param name="outer">The style around the run.</param>
    /// <returns>The style.</returns>
    public static SpanStyle RunStyle(in InlineRun run, DocumentLook look, in SpanStyle outer)
    {
        InlineMarks marks = run.Marks;
        InlineStyle? own = run.Style;
        SpanStyle style = (marks & InlineMarks.Code) != 0 ? look.Code : default;
        if ((marks & (InlineMarks.Strong | InlineMarks.Emphasis)) != 0 || own?.FontFamily is not null)
        {
            FontRequest font = style.Font ?? outer.Font ?? FontRequest.Default;
            if (own?.FontFamily is { } family)
            {
                font = font with { Family = family };
            }

            if ((marks & InlineMarks.Strong) != 0)
            {
                font = font with { Weight = FontWeight.Bold };
            }

            if ((marks & InlineMarks.Emphasis) != 0)
            {
                font = font with { Slant = FontSlant.Italic };
            }

            style = style with { Font = font };
        }

        DecorationLines lines = DecorationLines.None;
        if ((marks & InlineMarks.Strikethrough) != 0)
        {
            lines |= DecorationLines.LineThrough;
        }

        if ((marks & InlineMarks.Underline) != 0)
        {
            lines |= DecorationLines.Underline;
        }

        if (lines != DecorationLines.None)
        {
            style = style with { Decoration = new TextDecoration(lines) };
        }

        return own is null
            ? style
            : style with
            {
                Color = own.Color ?? style.Color,
                Background = own.Background ?? style.Background,
                Size = own.Size ?? style.Size,
            };
    }
}
