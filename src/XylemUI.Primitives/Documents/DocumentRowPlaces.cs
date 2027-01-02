namespace XylemUI.Primitives;

/// <summary>
/// The place of a row's block among its parent's children, counted when asked (design §13.1, "後ろの番号"): the rows hold no place, so
/// that a block put before others renumbers no row. The rows asked for are neighbours (those that show, and the next one a scroll makes),
/// so the last answer of each parent is kept with the document's version, and the next question walks from its place to the near
/// neighbour: a scroll step costs a few comparisons, and a first question one walk over the parent's children.
/// </summary>
/// <param name="document">The document the rows are of.</param>
internal sealed class DocumentRowPlaces(Document document)
{
    // The last answer of each of a few parents, the one asked for least lately replaced by a new parent's: rows that show alternate
    // between a list's items and the blocks in them, so the list, asked every other row, keeps its place to walk from while the items
    // come and go. A parent's children are read again when the version changes.
    private const int Kept = 8;
    private readonly Answer[] _answers = new Answer[Kept];
    private long _asked;

    /// <summary>
    /// Returns the place of a row's block among its parent's children, from 0; -1 for a block at the top, which is in no set.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>The place.</returns>
    public int PlaceOf(in DocumentRow row)
    {
        if (row.Parent is not { } parent)
        {
            return -1;
        }

        int version = document.CurrentVersion;
        ref Answer answer = ref AnswerOf(parent.Id, version);
        IReadOnlyList<Block> children = answer.Children!;
        int from = answer.Place;

        // Out from the last place in both ways, so that the next row and the one before are found at once.
        for (int step = 0; from + step < children.Count || from - step >= 0; step++)
        {
            if (from + step < children.Count && children[from + step].Id == row.Key)
            {
                return answer.Place = from + step;
            }

            if (step > 0 && from - step >= 0 && children[from - step].Id == row.Key)
            {
                return answer.Place = from - step;
            }
        }

        throw new InvalidOperationException("The row's block is not among its parent's children.");
    }

    /// <summary>
    /// Returns the number of the blocks in a row's set: its parent's children; 0 for a block at the top, which is in no set.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>The number.</returns>
    public int CountOf(in DocumentRow row) =>
        row.Parent is { } parent ? AnswerOf(parent.Id, document.CurrentVersion).Children!.Count : 0;

    // The answer kept for a parent, its children read again at another version, or one made in the place of the oldest.
    private ref Answer AnswerOf(BlockId parent, int version)
    {
        _asked++;
        int least = 0;
        for (int i = 0; i < Kept; i++)
        {
            ref Answer kept = ref _answers[i];
            if (kept.Asked < _answers[least].Asked)
            {
                least = i;
            }

            if (kept.Children is not null && kept.Parent == parent)
            {
                kept.Asked = _asked;
                if (kept.Version != version)
                {
                    IReadOnlyList<Block> children = ChildrenOf(parent);
                    kept = new Answer(parent, version, children, Math.Min(kept.Place, children.Count), _asked);
                }

                return ref kept;
            }
        }

        ref Answer made = ref _answers[least];
        made = new Answer(parent, version, ChildrenOf(parent), 0, _asked);
        return ref made;
    }

    private IReadOnlyList<Block> ChildrenOf(BlockId parent)
    {
        if (!document.TryGetBlock(parent, out Block? block))
        {
            throw new InvalidOperationException("The row's parent is not in the document.");
        }

        return block switch
        {
            ListBlock list => list.Items,
            ListItemBlock item => item.Blocks,
            QuoteBlock quote => quote.Blocks,
            _ => throw new InvalidOperationException("The row's parent holds no blocks."),
        };
    }

    // The last place found among a parent's children, in the version they were read in.
    private struct Answer(BlockId parent, int version, IReadOnlyList<Block> children, int place, long asked)
    {
        public readonly BlockId Parent = parent;
        public readonly int Version = version;
        public readonly IReadOnlyList<Block>? Children = children;
        public int Place = place;

        // When the answer was last asked for, to replace the one asked for least lately.
        public long Asked = asked;
    }
}
