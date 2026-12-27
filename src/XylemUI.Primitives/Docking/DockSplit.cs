using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A node of a dock's tree that divides its room between two or more children (design §13.1, "ドッキング").
/// </summary>
/// <param name="Axis">The way the children run: <see cref="SemanticsOrientation.Horizontal"/> side by side, else top to bottom.</param>
/// <param name="Children">The children, at least two, none of them a split of the same axis.</param>
/// <param name="Sizes">Each child's share of the room, above 0 and adding up to 1 (answer 2-14: shares stay when the window resizes).</param>
public sealed record DockSplit(SemanticsOrientation Axis, IReadOnlyList<DockNode> Children, IReadOnlyList<double> Sizes) : DockNode
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockSplit";
        }

        var text = RecordText.Begin("DockSplit");
        return RecordText.End(text, PrintMembers(text));
    }
}
