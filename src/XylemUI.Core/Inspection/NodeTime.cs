using System.Runtime.InteropServices;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// How long a node's layout and drawing took while <see cref="NodeTimes"/> measured. The times are in milliseconds.
/// </summary>
/// <param name="Node">The node.</param>
/// <param name="Self">The time of the node alone, its children's taken off.</param>
/// <param name="Total">The time with its children's.</param>
/// <param name="Count">How many times it was laid out or drawn.</param>
/// <param name="Max">The longest of them, with its children's.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct NodeTime(NodeHandle Node, double Self, double Total, int Count, double Max)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NodeTime";
        }

        var text = RecordText.Begin("NodeTime");
        return RecordText.End(text, PrintMembers(text));
    }
}
