using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A leaf of a dock's tree: a strip of tabs and the content of the selected one (design §13.1, "ドッキング").
/// </summary>
/// <param name="Panels">The panels, in the order of their tabs.</param>
/// <param name="Selected">The selected panel; empty only in the documents' group that stays when no document is open.</param>
/// <param name="Recent">The same panels, the most recently used first (answer 2-13); closing the selected panel selects the next.</param>
public sealed record DockGroup(IReadOnlyList<string> Panels, string Selected, IReadOnlyList<string> Recent) : DockNode
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockGroup";
        }

        var text = RecordText.Begin("DockGroup");
        return RecordText.End(text, PrintMembers(text));
    }
}
