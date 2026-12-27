using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// One of the four edges of a dock's window (design §13.1, "ドッキング").
/// </summary>
/// <param name="Content">The tree of the edge's groups; <see langword="null"/> when the edge shows no panel.</param>
/// <param name="Size">The edge's width (left and right) or height (top and bottom), in logical pixels; it stays when the window
/// resizes (answer 2-14), and 0 before a panel was first put there.</param>
/// <param name="AutoHidden">The tools folded to the edge, in the order of their names (question 3).</param>
public sealed record DockEdge(DockNode? Content, double Size, IReadOnlyList<string> AutoHidden)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockEdge";
        }

        var text = RecordText.Begin("DockEdge");
        return RecordText.End(text, PrintMembers(text));
    }
}
