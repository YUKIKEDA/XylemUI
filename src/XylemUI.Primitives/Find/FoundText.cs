using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a search found (design §13.1, "文書とコードの表示", "検索の欄"), for <see cref="FindMatches.Take"/>.
/// </summary>
/// <param name="Starts">Where each match starts, in order; there may be room after the first <paramref name="Count"/>.</param>
/// <param name="Count">The number of matches.</param>
/// <param name="Length">The length of each, in UTF-16 code units.</param>
internal readonly record struct FoundText(int[] Starts, int Count, int Length)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FoundText";
        }

        var text = RecordText.Begin("FoundText");
        return RecordText.End(text, PrintMembers(text));
    }
}
