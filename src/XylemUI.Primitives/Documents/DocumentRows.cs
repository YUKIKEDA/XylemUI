using System.Runtime.InteropServices;

namespace XylemUI.Primitives;

/// <summary>
/// The kind of a row of the document view (design §13.1, "文書の表示", "行").
/// </summary>
internal enum DocumentRowKind : byte
{
    /// <summary>A block with content: a paragraph, a heading, a block of code, a rule, or a whole table.</summary>
    Content,

    /// <summary>A list's row of length 0, the parent of its items' rows in the accessibility tree.</summary>
    List,

    /// <summary>A list's item's row of length 0, the parent of its blocks' rows in the accessibility tree.</summary>
    Item,

    /// <summary>A quote's row of length 0, the parent of its blocks' rows in the accessibility tree.</summary>
    Quote,
}

/// <summary>
/// A block that holds others, as the rows in it see it (design §13.1, "文書の表示", "行"): what the rows read of it, and the blocks
/// around it. It holds no block object, nor the number of its children (<see cref="DocumentRowPlaces.CountOf"/> counts them): a change
/// below the block copies it with the same identity, and its rows stay as they are.
/// </summary>
/// <param name="Id">The block's identity.</param>
/// <param name="Kind">The block's kind: a list, an item, or a quote.</param>
/// <param name="Start">A list's first number, or <see langword="null"/> for bullets and for the other kinds.</param>
/// <param name="Checked">An item's check box, or <see langword="null"/> for none and for the other kinds.</param>
/// <param name="Parent">The block around it, or <see langword="null"/> at the top.</param>
internal sealed record DocumentRowParent(BlockId Id, DocumentRowKind Kind, int? Start, bool? Checked, DocumentRowParent? Parent)
{
    /// <summary>
    /// Gets the number of lists around the block, the block itself counted when it is one.
    /// </summary>
    public int ListDepth { get; } = (Parent?.ListDepth ?? 0) + (Kind == DocumentRowKind.List ? 1 : 0);

    /// <summary>
    /// Gets the number of quotes around the block, the block itself counted when it is one.
    /// </summary>
    public int QuoteDepth { get; } = (Parent?.QuoteDepth ?? 0) + (Kind == DocumentRowKind.Quote ? 1 : 0);
}

/// <summary>
/// A row of the document view (design §13.1, "文書の表示", "行"): a block with content, or the row of length 0 of a list, an item, or
/// a quote, which comes before its children's rows. A table is one row.
/// </summary>
/// <param name="Key">The block's identity.</param>
/// <param name="Content">The block of a row with content; <see langword="null"/> for a row of length 0.</param>
/// <param name="Parent">The block around it, or <see langword="null"/> at the top.</param>
/// <param name="Self">The block of a row of length 0, as the rows in it see it; <see langword="null"/> for a row with content.</param>
internal readonly record struct DocumentRow(BlockId Key, Block? Content, DocumentRowParent? Parent, DocumentRowParent? Self)
{
    /// <summary>
    /// Gets the row's kind.
    /// </summary>
    public DocumentRowKind Kind => Self?.Kind ?? DocumentRowKind.Content;
}

/// <summary>
/// The rows of a document, its tree of blocks walked depth first (design §13.1, "文書の表示", "行の並び"): kept in one list signal
/// keyed by the blocks' identities and never made again as a whole. A change of blocks at the top replaces their rows alone, and a
/// block put in the place of the block of its identity replaces that block's rows alone, so that one character typed in an item of a
/// long list replaces one row.
/// </summary>
internal sealed class DocumentRows
{
    // The number of rows of each block that has one: its own and those of the blocks in it.
    private readonly Dictionary<BlockId, int> _counts = [];

    // The rows a change makes, kept between changes so that one allocates only what its rows hold.
    private readonly List<DocumentRow> _made = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRows"/> class, the rows of the blocks at the top of a document.
    /// </summary>
    /// <param name="blocks">The blocks at the top.</param>
    public DocumentRows(IReadOnlyList<Block> blocks)
    {
        for (int i = 0; i < blocks.Count; i++)
        {
            _ = Add(blocks[i], null);
        }

        Rows = Signal.CreateList<DocumentRow, BlockId>(CollectionsMarshal.AsSpan(_made), static row => row.Key);
        _made.Clear();
    }

    /// <summary>
    /// Gets the rows, keyed by their blocks' identities.
    /// </summary>
    public ListSignal<DocumentRow, BlockId> Rows { get; }

    /// <summary>
    /// Returns the number of rows of a block that has one: its own and those of the blocks in it.
    /// </summary>
    /// <param name="id">The block's identity.</param>
    /// <returns>The number of rows.</returns>
    public int CountOf(BlockId id) => _counts[id];

    /// <summary>
    /// Puts blocks at the top in the place of others, as <see cref="Document.Replace(int, int, ReadOnlySpan{Block})"/> does: the rows of
    /// <paramref name="removed"/> go, and the rows of <paramref name="blocks"/> come in their place.
    /// </summary>
    /// <param name="at">The first block taken out, or the block the new ones go before when none is; <see langword="null"/> for the
    /// end.</param>
    /// <param name="removed">The blocks taken out, which follow one another from <paramref name="at"/>.</param>
    /// <param name="blocks">The blocks put in, which may hold some of <paramref name="removed"/> again.</param>
    public void ReplaceTop(BlockId? at, ReadOnlySpan<Block> removed, ReadOnlySpan<Block> blocks)
    {
        int start = at is { } id ? Rows.IndexOf(id) : Rows.Count;
        int count = 0;
        foreach (Block block in removed)
        {
            count += _counts[block.Id];
        }

        Forget(start, count);
        foreach (Block block in blocks)
        {
            _ = Add(block, null);
        }

        Rows.Splice(start, count, CollectionsMarshal.AsSpan(_made));
        _made.Clear();
    }

    /// <summary>
    /// Puts a block in the place of the block of its identity, at any depth, as <see cref="Document.Replace(BlockId, Block)"/> does: the
    /// rows of the old block go, and those of the new one come in their place, with the same blocks around them.
    /// The rows of the blocks around it stay; only the counts of their rows change.
    /// </summary>
    /// <param name="block">The block, which has the identity of the one it replaces.</param>
    public void Replace(Block block)
    {
        int start = Rows.IndexOf(block.Id);
        DocumentRow old = Rows[start];
        int count = _counts[block.Id];
        Forget(start, count);
        int made = Add(block, old.Parent);
        Rows.Splice(start, count, CollectionsMarshal.AsSpan(_made));
        _made.Clear();
        if (made != count)
        {
            for (DocumentRowParent? parent = old.Parent; parent is not null; parent = parent.Parent)
            {
                _counts[parent.Id] += made - count;
            }
        }
    }

    /// <summary>
    /// Puts blocks in the place of a range of the children of a list, an item, or a quote, as the document's splice of children does
    /// (design §13.1, "子の差し替え"; row RT1a): the rows of the children taken out go, the rows of the new ones come in their place, and
    /// the rows of the other children, which are the same blocks, stay. An item put before the others of a long list adds its rows alone.
    /// </summary>
    /// <param name="parent">The list, the item, or the quote.</param>
    /// <param name="index">The place of the first child taken out, or of the child the new ones go before when none is.</param>
    /// <param name="removed">The children taken out, which follow one another from <paramref name="index"/>.</param>
    /// <param name="blocks">The children put in.</param>
    public void ReplaceChildren(BlockId parent, int index, ReadOnlySpan<Block> removed, ReadOnlySpan<Block> blocks)
    {
        int row = Rows.IndexOf(parent);
        DocumentRow own = Rows[row];
        DocumentRowParent self = own.Self ?? throw new ArgumentException("The block holds no blocks.", nameof(parent));

        // The rows of the children before the range: each child's rows follow one another after the parent's own row.
        int at = row + 1;
        for (int i = 0; i < index; i++)
        {
            at += _counts[Rows[at].Key];
        }

        int count = 0;
        foreach (Block block in removed)
        {
            count += _counts[block.Id];
        }

        Forget(at, count);
        int made = 0;
        foreach (Block block in blocks)
        {
            made += Add(block, self);
        }

        Rows.Splice(at, count, CollectionsMarshal.AsSpan(_made));
        _made.Clear();
        if (made != count)
        {
            for (DocumentRowParent? around = self; around is not null; around = around.Parent)
            {
                _counts[around.Id] += made - count;
            }
        }
    }

    // Adds the rows of a block and of the blocks in it to the rows made, depth first; returns their number.
    private int Add(Block block, DocumentRowParent? parent)
    {
        int first = _made.Count;
        switch (block)
        {
            case ListBlock list:
                var self = new DocumentRowParent(list.Id, DocumentRowKind.List, list.Start, null, parent);
                _made.Add(new DocumentRow(list.Id, null, parent, self));
                for (int i = 0; i < list.Items.Count; i++)
                {
                    _ = Add(list.Items[i], self);
                }

                break;
            case ListItemBlock item:
                AddChildren(item.Id, DocumentRowKind.Item, item.Blocks, item.Checked, parent);
                break;
            case QuoteBlock quote:
                AddChildren(quote.Id, DocumentRowKind.Quote, quote.Blocks, null, parent);
                break;
            default:
                _made.Add(new DocumentRow(block.Id, block, parent, null));
                break;
        }

        int count = _made.Count - first;
        _counts[block.Id] = count;
        return count;
    }

    // Adds the row of length 0 of an item or a quote, and then the rows of its blocks.
    private void AddChildren(BlockId id, DocumentRowKind kind, IReadOnlyList<Block> children, bool? @checked, DocumentRowParent? parent)
    {
        var self = new DocumentRowParent(id, kind, null, @checked, parent);
        _made.Add(new DocumentRow(id, null, parent, self));
        for (int i = 0; i < children.Count; i++)
        {
            _ = Add(children[i], self);
        }
    }

    // Drops the counts of the rows that go.
    private void Forget(int start, int count)
    {
        for (int i = start; i < start + count; i++)
        {
            _ = _counts.Remove(Rows[i].Key);
        }
    }
}
