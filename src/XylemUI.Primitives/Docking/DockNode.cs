using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// A node of a dock's tree (design §13.1, "ドッキング", answer 2-7 of Issue #2060): a <see cref="DockSplit"/> or a
/// <see cref="DockGroup"/>.
/// </summary>
public abstract record DockNode
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DockNode"/> class.
    /// </summary>
    private protected DockNode() { }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockNode";
        }

        var text = RecordText.Begin(GetType().Name);
        return RecordText.End(text, PrintMembers(text));
    }
}
