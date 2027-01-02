using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The identity of a block of a <see cref="Document"/>, which stays the same across edits and across a maker's new reading of the
/// same content (design §13.1, "文書の形"), so that a position in the block (<see cref="DocumentPosition"/>) stays where it was.
/// </summary>
/// <param name="Value">The number, unique in the process.</param>
public readonly record struct BlockId(long Value)
{
    private static long _last;

    /// <summary>
    /// Returns the next identity: one counter for the process, so that the blocks of two documents never share one.
    /// </summary>
    /// <returns>The identity.</returns>
    internal static BlockId Next() => new(Interlocked.Increment(ref _last));

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "BlockId";
        }

        var text = RecordText.Begin("BlockId");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A block of a <see cref="Document"/>: a paragraph, a heading, a list, an item of a list, a quote, a block of code, a table, a cell
/// of a table, or a rule (design §13.1, "文書の形").
/// </summary>
public abstract class Block
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Block"/> class, with a new identity; it is not yet in a document.
    /// </summary>
    private protected Block() => Id = BlockId.Next();

    /// <summary>
    /// Gets the block's identity, which stays the same across edits.
    /// </summary>
    public BlockId Id { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the block holds a link, in its own text or in a block inside it: counted once, the first time
    /// it is asked, and kept, since a block does not change (design §13.1, "作っていないブロックのリンク", "文書の側の費用").
    /// </summary>
    internal bool HasLinks
    {
        get
        {
            if (_links == 0)
            {
                _links = FindLinks() ? (byte)2 : (byte)1;
            }

            return _links == 2;
        }
    }

    // Whether the block holds a link, 0 before it is counted, 1 for no, and 2 for yes.
    private byte _links;

    // Counts the block's links: its text's runs, or the blocks inside it.
    private bool FindLinks()
    {
        switch (this)
        {
            case ParagraphBlock paragraph:
                return paragraph.Text.HasLinks;
            case HeadingBlock heading:
                return heading.Text.HasLinks;
            case TableCellBlock cell:
                return cell.Text.HasLinks;
            case ListBlock list:
                foreach (ListItemBlock item in list.Items)
                {
                    if (item.HasLinks)
                    {
                        return true;
                    }
                }

                return false;
            case ListItemBlock item:
                return AnyLinks(item.Blocks);
            case QuoteBlock quote:
                return AnyLinks(quote.Blocks);
            case TableBlock table:
                foreach (TableBlockRow row in table.Rows)
                {
                    foreach (TableCellBlock cell in row.Cells)
                    {
                        if (cell.HasLinks)
                        {
                            return true;
                        }
                    }
                }

                return false;
            default:
                return false;
        }
    }

    private static bool AnyLinks(IReadOnlyList<Block> blocks)
    {
        foreach (Block block in blocks)
        {
            if (block.HasLinks)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets or sets the document the block is in, at any depth; <see langword="null"/> while it is in none.
    /// </summary>
    internal Document? Owner { get; set; }

    /// <summary>
    /// Copies a list of child blocks into an array the block keeps, refusing a null one.
    /// </summary>
    /// <param name="blocks">The blocks.</param>
    /// <param name="name">The name of the parameter that gave them.</param>
    /// <returns>The copy.</returns>
    private protected static Block[] Children(ReadOnlySpan<Block> blocks, string name)
    {
        var copy = blocks.ToArray();
        foreach (Block block in copy)
        {
            ArgumentNullException.ThrowIfNull(block, name);
        }

        return copy;
    }
}

/// <summary>
/// A paragraph: text with the marks of its runs.
/// </summary>
/// <param name="text">The text.</param>
public sealed class ParagraphBlock(InlineText text) : Block
{
    /// <summary>
    /// Gets the text.
    /// </summary>
    public InlineText Text { get; } = text ?? throw new ArgumentNullException(nameof(text));
}

/// <summary>
/// A heading of level 1 to 6.
/// </summary>
public sealed class HeadingBlock : Block
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HeadingBlock"/> class, a heading.
    /// </summary>
    /// <param name="level">The level, from 1, the highest, to 6.</param>
    /// <param name="text">The text.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not from 1 to 6.</exception>
    public HeadingBlock(int level, InlineText text)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 6);
        Level = level;
        Text = text ?? throw new ArgumentNullException(nameof(text));
    }

    /// <summary>
    /// Gets the level, from 1, the highest, to 6.
    /// </summary>
    public int Level { get; }

    /// <summary>
    /// Gets the text.
    /// </summary>
    public InlineText Text { get; }
}

/// <summary>
/// A list: its items, marked with a bullet, or numbered from <see cref="Start"/>.
/// </summary>
public sealed class ListBlock : Block
{
    private readonly ListItemBlock[] _items;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListBlock"/> class, a list.
    /// </summary>
    /// <param name="start">The number of the first item; <see langword="null"/> marks the items with a bullet.</param>
    /// <param name="items">The items.</param>
    public ListBlock(int? start, params ReadOnlySpan<ListItemBlock> items)
    {
        Start = start;
        _items = items.ToArray();
        foreach (ListItemBlock item in _items)
        {
            ArgumentNullException.ThrowIfNull(item, nameof(items));
        }
    }

    /// <summary>
    /// Gets the number of the first item; <see langword="null"/> marks the items with a bullet.
    /// </summary>
    public int? Start { get; }

    /// <summary>
    /// Gets the items.
    /// </summary>
    public IReadOnlyList<ListItemBlock> Items => _items;
}

/// <summary>
/// An item of a list: blocks, and a check box when <see cref="Checked"/> is not <see langword="null"/>.
/// </summary>
public sealed class ListItemBlock : Block
{
    private readonly Block[] _blocks;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListItemBlock"/> class, an item.
    /// </summary>
    /// <param name="checked">Whether the item's box is checked; <see langword="null"/> gives it no box.</param>
    /// <param name="blocks">The blocks of the item.</param>
    public ListItemBlock(bool? @checked, params ReadOnlySpan<Block> blocks)
    {
        Checked = @checked;
        _blocks = Children(blocks, nameof(blocks));
    }

    /// <summary>
    /// Gets whether the item's box is checked; <see langword="null"/> when it has no box.
    /// </summary>
    public bool? Checked { get; }

    /// <summary>
    /// Gets the blocks of the item.
    /// </summary>
    public IReadOnlyList<Block> Blocks => _blocks;
}

/// <summary>
/// A quote: the blocks it quotes.
/// </summary>
public sealed class QuoteBlock : Block
{
    private readonly Block[] _blocks;

    /// <summary>
    /// Initializes a new instance of the <see cref="QuoteBlock"/> class, a quote.
    /// </summary>
    /// <param name="blocks">The blocks it quotes.</param>
    public QuoteBlock(params ReadOnlySpan<Block> blocks) => _blocks = Children(blocks, nameof(blocks));

    /// <summary>
    /// Gets the blocks it quotes.
    /// </summary>
    public IReadOnlyList<Block> Blocks => _blocks;
}

/// <summary>
/// A block of code: its text, and the name of its language.
/// </summary>
/// <param name="language">The name of the language, as the source writes it; empty when it names none.</param>
/// <param name="text">The code, whose lines end with LF, CR, or CR LF.</param>
public sealed class CodeBlock(string language, string text) : Block
{
    /// <summary>
    /// Gets the name of the language, as the source writes it; empty when it names none.
    /// </summary>
    public string Language { get; } = language ?? throw new ArgumentNullException(nameof(language));

    /// <summary>
    /// Gets the code, whose lines end with LF, CR, or CR LF.
    /// </summary>
    public string Text { get; } = text ?? throw new ArgumentNullException(nameof(text));
}

/// <summary>
/// A table: its columns' alignments and its rows, of which the first is the header.
/// </summary>
public sealed class TableBlock : Block
{
    private readonly TextAlignment[] _columns;
    private readonly TableBlockRow[] _rows;

    /// <summary>
    /// Initializes a new instance of the <see cref="TableBlock"/> class, a table.
    /// </summary>
    /// <param name="columns">The alignment of each column's text, in the order of the columns.</param>
    /// <param name="rows">The rows; the first is the header.</param>
    /// <exception cref="ArgumentException">A row has more cells than there are columns.</exception>
    public TableBlock(ReadOnlySpan<TextAlignment> columns, params ReadOnlySpan<TableBlockRow> rows)
    {
        _columns = columns.ToArray();
        _rows = rows.ToArray();
        foreach (TableBlockRow row in _rows)
        {
            ArgumentNullException.ThrowIfNull(row, nameof(rows));
            if (row.Cells.Count > _columns.Length)
            {
                throw new ArgumentException("A row has more cells than the table has columns.", nameof(rows));
            }
        }
    }

    /// <summary>
    /// Gets the alignment of each column's text, in the order of the columns.
    /// </summary>
    public IReadOnlyList<TextAlignment> Columns => _columns;

    /// <summary>
    /// Gets the rows; the first is the header.
    /// </summary>
    public IReadOnlyList<TableBlockRow> Rows => _rows;
}

/// <summary>
/// A row of a <see cref="TableBlock"/>: its cells, in the order of the columns. A row with fewer cells than columns leaves the last
/// ones empty.
/// </summary>
public sealed class TableBlockRow
{
    private readonly TableCellBlock[] _cells;

    /// <summary>
    /// Initializes a new instance of the <see cref="TableBlockRow"/> class, a row.
    /// </summary>
    /// <param name="cells">The cells, in the order of the columns.</param>
    public TableBlockRow(params ReadOnlySpan<TableCellBlock> cells)
    {
        _cells = cells.ToArray();
        foreach (TableCellBlock cell in _cells)
        {
            ArgumentNullException.ThrowIfNull(cell, nameof(cells));
        }
    }

    /// <summary>
    /// Gets the cells, in the order of the columns.
    /// </summary>
    public IReadOnlyList<TableCellBlock> Cells => _cells;
}

/// <summary>
/// A cell of a table: a block of its own, so that a position in its text (<see cref="DocumentPosition"/>) names it.
/// </summary>
/// <param name="text">The text.</param>
public sealed class TableCellBlock(InlineText text) : Block
{
    /// <summary>
    /// Gets the text.
    /// </summary>
    public InlineText Text { get; } = text ?? throw new ArgumentNullException(nameof(text));
}

/// <summary>
/// A rule that parts the blocks before it from those after it.
/// </summary>
public sealed class RuleBlock : Block;
