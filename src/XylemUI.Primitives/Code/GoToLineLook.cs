using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the look of a code field's bar to go to a line reads and calls (design §13.1, "文書とコードの表示", "行へ移動"). The look puts a
/// <see cref="Primitive.TextField"/> on <paramref name="Line"/>; the field gives it the focus, shows each line typed, and takes Enter
/// and Escape.
/// </summary>
/// <param name="Line">The text typed: a line's number, from 1.</param>
/// <param name="LineCount">The number of lines.</param>
/// <param name="Confirm">Moves the caret to the start of the line typed and closes the bar.</param>
/// <param name="Close">Closes the bar and scrolls back to where the text was.</param>
internal sealed record GoToLineLook(Signal<string> Line, IReadOnlySignal<int> LineCount, Action Confirm, Action Close)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "GoToLineLook";
        }

        var text = RecordText.Begin("GoToLineLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
