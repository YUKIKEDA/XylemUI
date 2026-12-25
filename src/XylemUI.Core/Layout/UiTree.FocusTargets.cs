namespace XylemUI;

/// <content>
/// The nodes that pass the focus on: a part's frame, which the app holds, to the field inside it, which takes the focus (design §7.1,
/// "`Element.Focus()` と `IsFocused()`"). Freeing the node forgets its target.
/// </content>
internal sealed partial class UiTree
{
    // The node that takes the focus for each node that cannot; null until the first.
    private Dictionary<NodeHandle, NodeHandle>? _focusTargets;

    /// <summary>
    /// Makes <see cref="ElementExtensions.Focus"/> on a node that cannot take the focus give it to another node: a part's frame to its
    /// field (design §7.1, "`Element.Focus()` と `IsFocused()`"). A node with no target costs one look at an empty table.
    /// </summary>
    /// <param name="node">The node the app holds, such as the frame.</param>
    /// <param name="target">The node that takes the focus, such as the field.</param>
    internal void SetFocusTarget(NodeHandle node, NodeHandle target) => (_focusTargets ??= [])[node] = target;

    /// <summary>
    /// Finds the node that takes the focus for a node that cannot (<see cref="SetFocusTarget"/>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="target">The node that takes the focus, when there is one.</param>
    /// <returns>Whether the node has one.</returns>
    internal bool TryGetFocusTarget(NodeHandle node, out NodeHandle target)
    {
        if (_focusTargets is not { Count: > 0 } targets)
        {
            target = default;
            return false;
        }

        return targets.TryGetValue(node, out target);
    }
}
