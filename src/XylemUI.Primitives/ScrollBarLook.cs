using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What the functions that make a scroll bar's pieces see of the bar (design §13.1, "The scroll group"): its orientation and its
/// state, which the theme draws.
/// </summary>
/// <param name="Orientation">Which way the bar runs: <see cref="SemanticsOrientation.Vertical"/> or
/// <see cref="SemanticsOrientation.Horizontal"/>.</param>
/// <param name="State">Whether the bar is hidden, thin, or expanded.</param>
public readonly record struct ScrollBarLook(SemanticsOrientation Orientation, IReadOnlySignal<ScrollBarState> State)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ScrollBarLook";
        }

        var text = RecordText.Begin("ScrollBarLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
