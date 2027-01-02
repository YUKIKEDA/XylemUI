using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a search found (design §13.1, "文書とコードの表示", "検索の欄"), for <see cref="FindMatches.Take"/>.
/// </summary>
/// <param name="Starts">Where each match starts, in order; there may be room after the first <paramref name="Count"/>.</param>
/// <param name="Count">The number of matches.</param>
/// <param name="Length">The length of each, in UTF-16 code units, when they all have one: the query's.</param>
/// <param name="Lengths">
/// The length of each match in the order of <paramref name="Starts"/>, when they differ, as a regular expression's do (row CE1b); a length
/// may be 0. <see langword="null"/> when <paramref name="Length"/> holds for all.
/// </param>
internal readonly record struct FoundText(int[] Starts, int Count, int Length, int[]? Lengths = null)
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
