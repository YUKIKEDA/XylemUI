using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// How many segments of a segmented button are chosen, and which can be (design §13.1, "The button group").
/// </summary>
/// <typeparam name="T">The type of a segment's value.</typeparam>
public sealed record SegmentedButtonOptions<T>
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "SegmentedButtonOptions";
        }

        var text = RecordText.Begin("SegmentedButtonOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets a value indicating whether several segments can be chosen; by default one is chosen at a time (Flutter's
    /// <c>multiSelectionEnabled</c>).
    /// </summary>
    public bool MultiSelect { get; init; }

    /// <summary>
    /// Gets a value indicating whether a press can leave no segment chosen; by default it cannot (Flutter's
    /// <c>emptySelectionAllowed</c>).
    /// </summary>
    public bool AllowEmpty { get; init; }

    /// <summary>
    /// Gets whether a segment can be chosen; <see langword="null"/>, the default, lets every segment be chosen. A segment that
    /// cannot is disabled: it takes no focus, and the arrows pass it. The function runs in a computation of its own for each segment,
    /// so the signals it reads enable and disable the segment again.
    /// </summary>
    public Func<T, bool>? Enabled { get; init; }
}
