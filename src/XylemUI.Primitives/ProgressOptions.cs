using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The state, the look, and the value text of a progress (design §13.1, "The status and notification group", "Progress").
/// </summary>
public sealed record ProgressOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ProgressOptions";
        }

        var text = RecordText.Begin("ProgressOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the state, paused or in error; <see langword="null"/> for <see cref="ProgressState.Normal"/>.
    /// </summary>
    public IReadOnlySignal<ProgressState>? State { get; init; }

    /// <summary>
    /// Gets what makes the look, a bar or a ring, once, from what the progress shows: a node of the current tree with no parent;
    /// <see langword="null"/> for no look, which a theme gives.
    /// </summary>
    public Func<ProgressView, Element>? Indicator { get; init; }

    /// <summary>
    /// Gets the text that assistive technology reads for a value from 0 to 1; <see langword="null"/> reads the value as a percent in
    /// the window's locale (<see cref="LocaleData.PercentFormat"/>).
    /// </summary>
    public Func<double, string>? ValueText { get; init; }
}
