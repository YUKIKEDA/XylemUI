using XylemUI.Primitives;

namespace XylemUI.Markdown;

/// <summary>
/// Compares blocks by what they show, so that a reading of the Markdown keeps the blocks that did not change, with their
/// identities (design §13.1, "流れて来る文字").
/// </summary>
internal static class SameBlocks
{
    /// <summary>
    /// Reads whether two blocks show the same.
    /// </summary>
    /// <param name="a">The one.</param>
    /// <param name="b">The other.</param>
    /// <returns><see langword="true"/> when they are of one kind with the same content.</returns>
    public static bool Same(Block a, Block b) =>
        (a, b) switch
        {
            (ParagraphBlock x, ParagraphBlock y) => Same(x.Text, y.Text),
            (HeadingBlock x, HeadingBlock y) => x.Level == y.Level && Same(x.Text, y.Text),
            (ListBlock x, ListBlock y) => x.Start == y.Start && Same(x.Items, y.Items),
            (ListItemBlock x, ListItemBlock y) => x.Checked == y.Checked && Same(x.Blocks, y.Blocks),
            (QuoteBlock x, QuoteBlock y) => Same(x.Blocks, y.Blocks),
            (CodeBlock x, CodeBlock y) => x.Language == y.Language && x.Text == y.Text,
            (TableBlock x, TableBlock y) => SameValues(x.Columns, y.Columns) && SameRows(x.Rows, y.Rows),
            (TableCellBlock x, TableCellBlock y) => Same(x.Text, y.Text),
            (RuleBlock, RuleBlock) => true,
            _ => false,
        };

    private static bool Same(InlineText a, InlineText b) => a.Text == b.Text && SameValues(a.Runs, b.Runs);

    private static bool Same<T>(IReadOnlyList<T> a, IReadOnlyList<T> b)
        where T : Block
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!Same(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameValues<T>(IReadOnlyList<T> a, IReadOnlyList<T> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool SameRows(IReadOnlyList<TableBlockRow> a, IReadOnlyList<TableBlockRow> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!Same(a[i].Cells, b[i].Cells))
            {
                return false;
            }
        }

        return true;
    }
}
