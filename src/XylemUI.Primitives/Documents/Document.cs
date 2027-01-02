using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A document: a tree of blocks, which <see cref="Primitive.DocumentView(Document, DocumentViewOptions?)"/> shows (design §13.1, "文書の形"). A block keeps its
/// <see cref="Block.Id"/> while it is in the document, so a <see cref="DocumentPosition"/> in it stays where it was when the other
/// blocks change. An app changes it with <see cref="Replace(int, int, ReadOnlySpan{Block})"/> and
/// <see cref="Replace(BlockId, Block)"/> on the UI thread (design §13.1, "文書を変える口"); each change moves <see cref="Version"/>
/// and then raises <see cref="Changed"/>.
/// </summary>
/// <remarks>
/// A block is in one document at most: the document keeps it, and the blocks in it, while they are in its tree.
/// </remarks>
public sealed class Document
{
    private readonly ListSignal<Block, BlockId> _blocks;
    private readonly Signal<int> _version = Signal.Create(0);

    // Each block in the tree, at any depth, by its identity: the block, its parent's identity (the default for a block at the top),
    // and its place in the parent. A parent copied by Replace(BlockId, Block) keeps its identity, so its children's entries stay.
    private readonly Dictionary<BlockId, Entry> _entries = [];

    // The identities of the blocks a change puts in, while it checks them; empty between changes.
    private readonly HashSet<BlockId> _seen = [];
    private readonly List<IDocumentEditor> _editors = [];
    private bool _isTelling;

    // The indices of the top blocks that hold a link, in order, and the version they were found at (NextLinkBlock).
    private int[] _linkBlocks = [];
    private int _linkBlockCount;
    private int _linksVersion = -1;

    /// <summary>
    /// Initializes a new instance of the <see cref="Document"/> class, a document of the blocks. A block is in one document at most, a rule derived from the design (§13.1, "Id を保って中身を替える口"): a block of
    /// another document is refused, and a block taken out of one can go into another.
    /// </summary>
    /// <param name="blocks">The blocks, at the top of the tree.</param>
    /// <exception cref="ArgumentException">A block, or a block in one, is in another document.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or a block is given twice.</exception>
    [UiThreadOnly]
    public Document(params ReadOnlySpan<Block> blocks)
    {
        foreach (Block block in blocks)
        {
            ArgumentNullException.ThrowIfNull(block, nameof(blocks));
        }

        try
        {
            foreach (Block block in blocks)
            {
                var check = new NewBlocks(this, null, nameof(blocks), constructor: true);
                Walk(block, default, 0, 0, ref check);
            }
        }
        finally
        {
            _seen.Clear();
        }

        _blocks = Signal.CreateList(blocks, static block => block.Id);
        foreach (Block block in blocks)
        {
            var attach = new Attach(this);
            Walk(block, default, 0, 0, ref attach);
        }
    }

    /// <summary>
    /// Occurs after each change of the document, before the call that changed it returns, when <see cref="Blocks"/> and
    /// <see cref="Version"/> are already new. A handler does not change the document.
    /// </summary>
    public event Action<DocumentChange>? Changed;

    /// <summary>
    /// Gets the blocks at the top of the tree. A read in a computed value or an effect runs it again when they change.
    /// </summary>
    public IReadOnlyList<Block> Blocks => _blocks.Get();

    /// <summary>
    /// Gets a number that changes whenever the document's content changes.
    /// </summary>
    public IReadOnlySignal<int> Version => _version;

    /// <summary>
    /// Gets the blocks at the top, as the view's virtualized list reads them.
    /// </summary>
    internal ListSignal<Block, BlockId> TopBlocks => _blocks;

    /// <summary>
    /// Returns the index of the next top block after an index, or before it, that holds a link; -1 when none does (design §13.1,
    /// "作っていないブロックのリンク"): the document view's <see cref="VirtualOptions.NextTabStop"/>. The indices are found again at
    /// the first call after <see cref="Version"/> changes, from what each block counted once, and each call is a binary search.
    /// </summary>
    /// <param name="index">The index of a top block.</param>
    /// <param name="backward">Whether to look before it (Shift+Tab).</param>
    /// <returns>The index, or -1.</returns>
    internal int NextLinkBlock(int index, bool backward)
    {
        int version = _version.Peek();
        if (_linksVersion != version)
        {
            FindLinkBlocks();
            _linksVersion = version;
        }

        int at = Array.BinarySearch(_linkBlocks, 0, _linkBlockCount, index);
        int next =
            backward ? (at >= 0 ? at : ~at) - 1
            : at >= 0 ? at + 1
            : ~at;
        return next >= 0 && next < _linkBlockCount ? _linkBlocks[next] : -1;
    }

    private void FindLinkBlocks()
    {
        _linkBlockCount = 0;
        int count = _blocks.Count;
        for (int i = 0; i < count; i++)
        {
            if (!_blocks[i].HasLinks)
            {
                continue;
            }

            if (_linkBlockCount == _linkBlocks.Length)
            {
                Array.Resize(ref _linkBlocks, Math.Max(8, _linkBlocks.Length * 2));
            }

            _linkBlocks[_linkBlockCount++] = i;
        }
    }

    /// <summary>
    /// Puts blocks at the top in the place of others (design §13.1, "文書を変える口"). A block put in keeps the identity it was made
    /// with: a block of the document that is passed again keeps its own. A block is in one document at most, a rule derived from the design (§13.1, "Id を保って中身を替える口"): a block of
    /// another document is refused, and a block taken out of one can go into another.
    /// </summary>
    /// <param name="index">The index of the first block at the top to take out.</param>
    /// <param name="count">The number of blocks to take out; 0 to put the blocks in before the one at <paramref name="index"/>.</param>
    /// <param name="blocks">The blocks to put in; empty to take the blocks out.</param>
    /// <exception cref="ArgumentOutOfRangeException">The blocks to take out are not all at the top of the document.</exception>
    /// <exception cref="ArgumentException">
    /// A block, or a block in one, is in another document, or the document would hold two blocks of the same identity.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a handler of <see cref="Changed"/> calls it.
    /// </exception>
    [UiThreadOnly]
    public void Replace(int index, int count, ReadOnlySpan<Block> blocks) => Splice(index, count, blocks, null);

    /// <summary>
    /// Puts a block in the place of the block of an identity, at any depth, and gives it that identity (design §13.1, "Id を保って
    /// 中身を替える口"), so that a caret in the block stays in it. The blocks around it, up to the top, are made again with their
    /// identities; <see cref="Changed"/> names the one block at the top that holds it. A block is in one document at most, a rule derived from the design (§13.1, "Id を保って中身を替える口"): a block of
    /// another document is refused, and a block taken out of one can go into another.
    /// </summary>
    /// <param name="id">The identity of the block to replace.</param>
    /// <param name="block">The block to put in its place, which is in no document.</param>
    /// <exception cref="ArgumentException">
    /// No block of the document has the identity; the block, or a block in it, is in a document; the block cannot stand where the
    /// other was (a cell of a table is replaced by a cell, an item of a list by an item, and any other block by neither); or the
    /// document would hold two blocks of the same identity.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, or a handler of <see cref="Changed"/> calls it.
    /// </exception>
    [UiThreadOnly]
    public void Replace(BlockId id, Block block) => Replace(id, block, null);

    /// <summary>
    /// Puts blocks at the top before the one at the index.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="blocks">The blocks.</param>
    internal void Insert(int index, ReadOnlySpan<Block> blocks) => Splice(index, 0, blocks, null);

    /// <summary>
    /// Takes out blocks at the top from the index on.
    /// </summary>
    /// <param name="index">The index of the first.</param>
    /// <param name="count">The number of blocks.</param>
    internal void Remove(int index, int count) => Splice(index, count, [], null);

    /// <summary>
    /// Puts a block at the top in place of the one at the index, with that one's identity, so that the positions in it stay and the
    /// view makes its row again in place.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="block">The block.</param>
    internal void Replace(int index, Block block)
    {
        ArgumentNullException.ThrowIfNull(block);
        block.Id = _blocks[index].Id;
        Splice(index, 1, [block], null);
    }

    /// <summary>
    /// Lets an editor of the document know of the changes others make: before each, so that it ends what it holds back from the
    /// document (the text being composed), and after each, so that it drops its history and places its selection again.
    /// </summary>
    /// <param name="editor">The editor.</param>
    internal void AddEditor(IDocumentEditor editor) => _editors.Add(editor);

    /// <summary>
    /// Stops telling an editor of the changes.
    /// </summary>
    /// <param name="editor">The editor.</param>
    internal void RemoveEditor(IDocumentEditor editor) => _editors.Remove(editor);

    /// <summary>
    /// Gets the block of an identity, at any depth.
    /// </summary>
    /// <param name="id">The identity.</param>
    /// <param name="block">The block, when the document holds it.</param>
    /// <returns>Whether the document holds a block of the identity.</returns>
    internal bool TryGetBlock(BlockId id, [NotNullWhen(true)] out Block? block)
    {
        bool found = _entries.TryGetValue(id, out Entry entry);
        block = entry.Block;
        return found;
    }

    /// <summary>
    /// Gets the identity of the block at the top that holds the block of an identity, or is it.
    /// </summary>
    /// <param name="id">The identity of a block of the document.</param>
    /// <returns>The identity of the block at the top.</returns>
    internal BlockId TopOf(BlockId id)
    {
        while (_entries[id].Parent is { Value: not 0 } parent)
        {
            id = parent;
        }

        return id;
    }

    /// <summary>
    /// Puts blocks at the top in the place of others, for the app, a maker, or an editor.
    /// </summary>
    /// <param name="index">The index of the first block at the top to take out.</param>
    /// <param name="count">The number of blocks to take out.</param>
    /// <param name="blocks">The blocks to put in.</param>
    /// <param name="editor">The editor that makes the change, which is not told of it; <see langword="null"/> for the others.</param>
    internal void Splice(int index, int count, ReadOnlySpan<Block> blocks, IDocumentEditor? editor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _blocks.Count - count);
        foreach (Block block in blocks)
        {
            ArgumentNullException.ThrowIfNull(block, nameof(blocks));
        }

        RefuseWhileTelling();
        TellBefore(editor);
        try
        {
            foreach (Block block in blocks)
            {
                var check = new NewBlocks(this, null, nameof(blocks), constructor: false) { Start = index, End = index + count };
                Walk(block, default, 0, 0, ref check);
            }
        }
        finally
        {
            _seen.Clear();
        }

        for (int i = index; i < index + count; i++)
        {
            var detach = new Detach(this);
            Walk(_blocks[i], default, 0, 0, ref detach);
        }

        foreach (Block block in blocks)
        {
            var attach = new Attach(this);
            Walk(block, default, 0, 0, ref attach);
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            _blocks.Splice(index, count, blocks);
            _version.Set(_version.Peek() + 1);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }

        TellAfter(new DocumentChange(index, count, blocks.Length), editor);
    }

    /// <summary>
    /// Puts a block in the place of the block of an identity, at any depth, for the app or an editor.
    /// </summary>
    /// <param name="id">The identity of the block to replace.</param>
    /// <param name="block">The block, which is in no document.</param>
    /// <param name="editor">The editor that makes the change, which is not told of it; <see langword="null"/> for the others.</param>
    internal void Replace(BlockId id, Block block, IDocumentEditor? editor)
    {
        ArgumentNullException.ThrowIfNull(block);
        RefuseWhileTelling();

        // An editor that composes text writes it first: its block keeps its identity, so the lookup after it finds the block again.
        TellBefore(editor);
        if (!_entries.TryGetValue(id, out Entry old))
        {
            throw new ArgumentException("No block of the document has the identity.", nameof(id));
        }

        if (block.Owner is not null)
        {
            throw new ArgumentException("The block is in a document.", nameof(block));
        }

        bool fits = old.Block switch
        {
            TableCellBlock => block is TableCellBlock,
            ListItemBlock => block is ListItemBlock,
            _ => block is not (TableCellBlock or ListItemBlock),
        };
        if (!fits)
        {
            throw new ArgumentException("The block cannot stand where the block of the identity is.", nameof(block));
        }

        try
        {
            // The block itself takes the identity, so only the blocks in it are checked.
            _ = _seen.Add(id);
            var check = new NewBlocks(this, id, nameof(block), constructor: false);
            WalkChildren(block, ref check);
        }
        finally
        {
            _seen.Clear();
        }

        var detach = new Detach(this);
        Walk(old.Block, default, 0, 0, ref detach);
        block.Id = id;
        var attach = new Attach(this);
        Walk(block, old.Parent, old.Row, old.Slot, ref attach);

        // The blocks around it, up to the top, are made again with their identities; their other children stay as they are.
        Block current = block;
        Entry entry = old;
        while (entry.Parent.Value != 0)
        {
            Entry parent = _entries[entry.Parent];
            Block copy = WithChild(parent.Block, entry.Row, entry.Slot, current);
            copy.Id = parent.Block.Id;
            parent.Block.Owner = null;
            copy.Owner = this;
            _entries[copy.Id] = parent with { Block = copy };
            current = copy;
            entry = parent;
        }

        int index = _blocks.IndexOf(current.Id);
        ReactiveRuntime.EnterBatch();
        try
        {
            _blocks.Splice(index, 1, [current]);
            _version.Set(_version.Peek() + 1);
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }

        TellAfter(new DocumentChange(index, 1, 1), editor);
    }

    // Copies a block that holds others with one of them in the place of another.
    private static Block WithChild(Block parent, int row, int slot, Block child)
    {
        switch (parent)
        {
            case ListBlock list:
                var items = new ListItemBlock[list.Items.Count];
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = list.Items[i];
                }

                items[slot] = (ListItemBlock)child;
                return new ListBlock(list.Start, items);
            case ListItemBlock item:
                return new ListItemBlock(item.Checked, With(item.Blocks, slot, child));
            case QuoteBlock quote:
                return new QuoteBlock(With(quote.Blocks, slot, child));
            case TableBlock table:
                var rows = new TableBlockRow[table.Rows.Count];
                for (int i = 0; i < rows.Length; i++)
                {
                    rows[i] = table.Rows[i];
                }

                var cells = new TableCellBlock[rows[row].Cells.Count];
                for (int i = 0; i < cells.Length; i++)
                {
                    cells[i] = rows[row].Cells[i];
                }

                cells[slot] = (TableCellBlock)child;
                rows[row] = new TableBlockRow(cells);
                var columns = new TextAlignment[table.Columns.Count];
                for (int i = 0; i < columns.Length; i++)
                {
                    columns[i] = table.Columns[i];
                }

                return new TableBlock(columns, rows);
            default:
                throw new UnreachableException("Only a list, an item, a quote, and a table hold blocks.");
        }
    }

    private static Block[] With(IReadOnlyList<Block> blocks, int slot, Block child)
    {
        var copy = new Block[blocks.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            copy[i] = blocks[i];
        }

        copy[slot] = child;
        return copy;
    }

    // Visits a block and the blocks in it, depth first, each with its parent's identity and its place in the parent.
    private static void Walk<TVisitor>(Block block, BlockId parent, int row, int slot, ref TVisitor visitor)
        where TVisitor : struct, IVisitor
    {
        visitor.Visit(block, parent, row, slot);
        WalkChildren(block, ref visitor);
    }

    private static void WalkChildren<TVisitor>(Block block, ref TVisitor visitor)
        where TVisitor : struct, IVisitor
    {
        switch (block)
        {
            case ListBlock list:
                for (int i = 0; i < list.Items.Count; i++)
                {
                    Walk(list.Items[i], block.Id, 0, i, ref visitor);
                }

                break;
            case ListItemBlock item:
                for (int i = 0; i < item.Blocks.Count; i++)
                {
                    Walk(item.Blocks[i], block.Id, 0, i, ref visitor);
                }

                break;
            case QuoteBlock quote:
                for (int i = 0; i < quote.Blocks.Count; i++)
                {
                    Walk(quote.Blocks[i], block.Id, 0, i, ref visitor);
                }

                break;
            case TableBlock table:
                for (int r = 0; r < table.Rows.Count; r++)
                {
                    IReadOnlyList<TableCellBlock> cells = table.Rows[r].Cells;
                    for (int c = 0; c < cells.Count; c++)
                    {
                        Walk(cells[c], block.Id, r, c, ref visitor);
                    }
                }

                break;
        }
    }

    private void RefuseWhileTelling()
    {
        if (_isTelling)
        {
            throw new InvalidOperationException("A handler of Document.Changed cannot change the document.");
        }
    }

    // Lets the editors other than the one that makes the change end what they hold back, before it.
    private void TellBefore(IDocumentEditor? editor)
    {
        for (int i = 0; i < _editors.Count; i++)
        {
            if (_editors[i] != editor)
            {
                _editors[i].BeforeChange();
            }
        }
    }

    // Tells the other editors, and then the handlers, of a change.
    private void TellAfter(DocumentChange change, IDocumentEditor? editor)
    {
        _isTelling = true;
        try
        {
            for (int i = 0; i < _editors.Count; i++)
            {
                if (_editors[i] != editor)
                {
                    _editors[i].AfterChange(change);
                }
            }

            Changed?.Invoke(change);
        }
        finally
        {
            _isTelling = false;
        }
    }

    /// <summary>
    /// What <see cref="Walk"/> does with each block it visits.
    /// </summary>
    private interface IVisitor
    {
        /// <summary>
        /// Visits a block.
        /// </summary>
        /// <param name="block">The block.</param>
        /// <param name="parent">The identity of the block that holds it; the default for a block at the top.</param>
        /// <param name="row">The row of a cell in its table; 0 for any other block.</param>
        /// <param name="slot">The place of the block in its parent's blocks, items, or row.</param>
        void Visit(Block block, BlockId parent, int row, int slot);
    }

    private readonly record struct Entry(Block Block, BlockId Parent, int Row, int Slot)
    {
        /// <inheritdoc/>
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Entry";
            }

            var text = RecordText.Begin("Entry");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // Puts a block in the entries of the document.
    private readonly struct Attach(Document document) : IVisitor
    {
        public void Visit(Block block, BlockId parent, int row, int slot)
        {
            block.Owner = document;
            document._entries[block.Id] = new Entry(block, parent, row, slot);
        }
    }

    // Takes a block out of the entries of the document.
    private readonly struct Detach(Document document) : IVisitor
    {
        public void Visit(Block block, BlockId parent, int row, int slot)
        {
            block.Owner = null;
            _ = document._entries.Remove(block.Id);
        }
    }

    // Checks the blocks a change puts in: none is in another document (or, for Replace(BlockId, Block), in any), no two have the
    // same identity, and none has the identity of a block of the document that stays: one outside the blocks at the top from Start
    // to End, or, for Replace(BlockId, Block), outside the block it replaces.
    private struct NewBlocks(Document document, BlockId? replaced, string name, bool constructor) : IVisitor
    {
        public int Start { get; init; }

        public int End { get; init; }

        public readonly void Visit(Block block, BlockId parent, int row, int slot)
        {
            if (block.Owner is { } owner && (owner != document || replaced is not null))
            {
                throw new ArgumentException(replaced is null ? "A block is in another document." : "A block in the block is in a document.", name);
            }

            if (!document._seen.Add(block.Id))
            {
                if (constructor)
                {
                    throw new InvalidOperationException("A block is given twice.");
                }

                throw new ArgumentException("The document would hold two blocks of the same identity.", name);
            }

            if (!constructor && document._entries.ContainsKey(block.Id) && !Leaves(block.Id))
            {
                throw new ArgumentException("The document would hold two blocks of the same identity.", name);
            }
        }

        // Whether the block of the document with the identity is one the change takes out.
        private readonly bool Leaves(BlockId id)
        {
            if (replaced is BlockId target)
            {
                for (BlockId at = id; at.Value != 0; at = document._entries[at].Parent)
                {
                    if (at == target)
                    {
                        return true;
                    }
                }

                return false;
            }

            int index = document._blocks.IndexOf(document.TopOf(id));
            return index >= Start && index < End;
        }
    }
}

/// <summary>
/// An editor of a <see cref="Document"/> that is told of the changes others make (design §13.1, "変換中にアプリが文書を変えた時").
/// </summary>
internal interface IDocumentEditor
{
    /// <summary>
    /// Called before another changes the document: the editor commits the text being composed, as one edit of its own.
    /// </summary>
    void BeforeChange();

    /// <summary>
    /// Called after another changed the document: the editor drops its history and places its selection again.
    /// </summary>
    /// <param name="change">The change.</param>
    void AfterChange(DocumentChange change);
}
