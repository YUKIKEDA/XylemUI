using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// One change that has a node drawn or laid out again.
/// </summary>
/// <param name="Frame">The number of the window's frame that shows it.</param>
/// <param name="Node">The node.</param>
/// <param name="Change">What changed on it, as the tools name it.</param>
/// <param name="Causes">The writes that led to it, the oldest first.</param>
internal readonly record struct ChangeRecord(int Frame, NodeHandle Node, string Change, IReadOnlyList<ChangeCause> Causes)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ChangeRecord";
        }

        var text = RecordText.Begin("ChangeRecord");
        return RecordText.End(text, PrintMembers(text));
    }
}
