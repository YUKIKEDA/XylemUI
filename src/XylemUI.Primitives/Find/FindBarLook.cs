using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the look of a bar that finds a text reads and calls (design §13.1, "文書とコードの表示", "検索の欄"). The look puts a
/// <see cref="Primitive.TextField"/> on <paramref name="Query"/>; the part gives it the focus, looks for each text typed, and takes the
/// keys of <see cref="FindActions"/>.
/// </summary>
/// <param name="Query">The text to find.</param>
/// <param name="MatchCase">Whether uppercase and lowercase letters differ.</param>
/// <param name="WholeWord">Whether whole words alone are found.</param>
/// <param name="Current">The number of the match that is selected, from 1; 0 when none is.</param>
/// <param name="Count">The number of matches.</param>
/// <param name="Next">Goes to the next match.</param>
/// <param name="Previous">Goes to the match before.</param>
/// <param name="Close">Closes the bar and gives the focus back to the text.</param>
public sealed record FindBarLook(
    Signal<string> Query,
    Signal<bool> MatchCase,
    Signal<bool> WholeWord,
    IReadOnlySignal<int> Current,
    IReadOnlySignal<int> Count,
    Action Next,
    Action Previous,
    Action Close
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "FindBarLook";
        }

        var text = RecordText.Begin("FindBarLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
