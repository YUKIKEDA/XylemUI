namespace XylemUI.Primitives;

/// <summary>
/// A document: a tree of blocks, which <see cref="Primitive.DocumentView(Document, DocumentViewOptions?)"/> shows (design §13.1, "文書の形"). A block keeps its
/// <see cref="Block.Id"/> while it is in the document, so a <see cref="DocumentPosition"/> in it stays where it was when the other
/// blocks change. The makers of documents (Markdown, row DV5) change it on the UI thread; each change moves <see cref="Version"/>.
/// </summary>
public sealed class Document
{
    private readonly ListSignal<Block, BlockId> _blocks;
    private readonly Signal<int> _version = Signal.Create(0);

    // The indices of the top blocks that hold a link, in order, and the version they were found at (NextLinkBlock).
    private int[] _linkBlocks = [];
    private int _linkBlockCount;
    private int _linksVersion = -1;

    /// <summary>
    /// Initializes a new instance of the <see cref="Document"/> class, a document of the blocks.
    /// </summary>
    /// <param name="blocks">The blocks, at the top of the tree.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or a block is given twice.</exception>
    [UiThreadOnly]
    public Document(params ReadOnlySpan<Block> blocks)
    {
        foreach (Block block in blocks)
        {
            ArgumentNullException.ThrowIfNull(block, nameof(blocks));
        }

        _blocks = Signal.CreateList(blocks, static block => block.Id);
    }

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
    /// Puts blocks at the top before the one at the index.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <param name="blocks">The blocks.</param>
    internal void Insert(int index, ReadOnlySpan<Block> blocks) => Splice(index, 0, blocks);

    /// <summary>
    /// Takes out blocks at the top from the index on.
    /// </summary>
    /// <param name="index">The index of the first.</param>
    /// <param name="count">The number of blocks.</param>
    internal void Remove(int index, int count) => Splice(index, count, []);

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
        Splice(index, 1, [block]);
    }

    private void Splice(int index, int count, ReadOnlySpan<Block> blocks)
    {
        foreach (Block block in blocks)
        {
            ArgumentNullException.ThrowIfNull(block, nameof(blocks));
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
    }
}
