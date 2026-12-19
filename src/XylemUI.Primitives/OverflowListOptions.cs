using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The name of an overflow list's button, where the list goes against it, and how it moves (design §13.1, "そのほかの組", "「+N」の一覧";
/// PR 4's question 2 of row B11).
/// </summary>
public sealed record OverflowListOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "OverflowListOptions";
        }

        var text = RecordText.Begin("OverflowListOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the name assistive technology reads for the button; <see langword="null"/>, the default, names it by its content.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets where the list goes against the button; below it from the left edge by default.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets how the list comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }
}
