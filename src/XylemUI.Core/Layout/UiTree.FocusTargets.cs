namespace XylemUI;

/// <content>
/// The nodes that pass the focus on: a part's frame, which the app holds, to the field inside it, which takes the focus (design §7.1,
/// "`Element.Focus()` と `IsFocused()`"). The accessibility information the app gives such a frame is read on that field (design
/// §4.4.1, "枠に付けた情報"). Freeing the node forgets its target.
/// </content>
internal sealed partial class UiTree
{
    /// <summary>
    /// The most frames one focus passes through to its field (<see cref="SetFocusTarget"/>): a part's frame in another part's frame.
    /// </summary>
    internal const int MaxFocusTargets = 4;

    // The node that takes the focus for each node that cannot; null until the first.
    private Dictionary<NodeHandle, NodeHandle>? _focusTargets;

    // The node a frame's information is read on where it is not the node the focus goes to (SetAccessibleTarget); null until the first.
    private Dictionary<NodeHandle, NodeHandle>? _accessibleTargets;

    // The app's information read on each node that a frame with the app's information names: the node's own over its frames'; null
    // until the first.
    private Dictionary<NodeHandle, AccessibilityInfo>? _framedInfo;

    /// <summary>
    /// Makes <see cref="ElementExtensions.Focus"/> on a node that cannot take the focus give it to another node: a part's frame to its
    /// field (design §7.1, "`Element.Focus()` と `IsFocused()`"). A node with no target costs one look at an empty table. The app's
    /// accessibility information of the node is read on the target, which the node holds (design §4.4.1, "枠に付けた情報").
    /// </summary>
    /// <param name="node">The node the app holds, such as the frame.</param>
    /// <param name="target">The node that takes the focus, such as the field.</param>
    internal void SetFocusTarget(NodeHandle node, NodeHandle target)
    {
        NodeHandle before = AccessibleTargetOf(node);
        (_focusTargets ??= [])[node] = target;
        FrameMoved(node, before);
    }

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

    /// <summary>
    /// Makes the app's accessibility information of a frame be read on a node other than the one its focus goes to: a date range's
    /// row of its two fields, where the focus goes to the first (design §4.4.1, "枠に付けた情報"). The frame holds the node, or is it;
    /// the node is a group while it has the app's information and no role of its own.
    /// </summary>
    /// <param name="node">The frame.</param>
    /// <param name="target">The node its information is read on.</param>
    internal void SetAccessibleTarget(NodeHandle node, NodeHandle target)
    {
        NodeHandle before = AccessibleTargetOf(node);
        (_accessibleTargets ??= [])[node] = target;
        FrameMoved(node, before);
    }

    // The app's information of a node: what its frames give it under its own, when a frame gives any (design §4.4.1, "枠に付けた情報").
    private AccessibilityInfo? FramedOrOwnInfo(NodeHandle node)
    {
        if (_framedInfo is { Count: > 0 } framed && framed.TryGetValue(node, out AccessibilityInfo? info))
        {
            return info;
        }

        return _a11y.Info.Count > 0 ? _a11y.Info.GetValueOrDefault(node) : null;
    }

    // Follows a change of a node's own information, of the app's or its part's: as a frame, its target reads it again; as a target,
    // it reads its frames again.
    private void FramedInfoChanged(NodeHandle node)
    {
        if (_focusTargets is not { Count: > 0 } && _accessibleTargets is not { Count: > 0 })
        {
            return;
        }

        if (_framedInfo is { Count: > 0 } framed && framed.ContainsKey(node))
        {
            ReadFrames(node);
        }

        NodeHandle target = AccessibleTargetOf(node);
        if (!target.IsNone)
        {
            ReadFrames(target);
        }
    }

    // A frame's target changed from before: the node it named reads its frames again without it, and the one it names now with it.
    // A frame the app gave nothing changes nothing.
    private void FrameMoved(NodeHandle frame, NodeHandle before)
    {
        if (_a11y.Info.Count == 0 || !_a11y.Info.ContainsKey(frame))
        {
            return;
        }

        NodeHandle now = AccessibleTargetOf(frame);
        if (before != now && !before.IsNone)
        {
            ReadFrames(before);
        }

        if (!now.IsNone)
        {
            ReadFrames(now);
        }
    }

    // The node a frame's information is read on: the one SetAccessibleTarget names, else the one its focus goes to through frames in
    // frames; none for a node that is no frame.
    private NodeHandle AccessibleTargetOf(NodeHandle node)
    {
        if (_accessibleTargets is { Count: > 0 } named && named.TryGetValue(node, out NodeHandle target))
        {
            return target;
        }

        if (_focusTargets is not { Count: > 0 } targets)
        {
            return default;
        }

        NodeHandle at = node;
        for (int hops = 0; hops < MaxFocusTargets && targets.TryGetValue(at, out NodeHandle next); hops++)
        {
            at = next;
        }

        return at == node ? default : at;
    }

    // Writes the app's information read on a node: its own over that of each frame above it that names it and is no node of the
    // accessibility tree (no role), the nearer frame first, and marks the node. A frame with a role of its own is its own node. A node
    // that SetAccessibleTarget names, also of itself, is a group while it has such information and no role of its own: a date range's
    // two fields are a group then, as in a form field.
    // Every value of the frame's information goes, and the nearer frame comes first: the owner's decisions,
    // https://github.com/YUKIKEDA/XylemUI/pull/2045#issuecomment-8089629810 and https://github.com/YUKIKEDA/XylemUI/pull/2045#issuecomment-8089630684.
    private void ReadFrames(NodeHandle target)
    {
        if (!Nodes.IsAlive(target))
        {
            _ = _framedInfo?.Remove(target);
            return;
        }

        AccessibilityInfo? read = _a11y.Info.GetValueOrDefault(target);
        bool group = read is not null && NamesAccessibleTarget(target, target);
        bool framed = group;
        for (NodeHandle at = Nodes.GetRef(target).Parent; !at.IsNone; at = Nodes.GetRef(at).Parent)
        {
            if (
                _a11y.Info.TryGetValue(at, out AccessibilityInfo? frame)
                && (frame.Role ?? PartAccessibilityOf(at)?.Role) is null
                && AccessibleTargetOf(at) == target
            )
            {
                read = read is null ? frame : read.Over(frame);
                framed = true;
                group |= NamesAccessibleTarget(at, target);
            }
        }

        if (group && (read!.Role ?? PartAccessibilityOf(target)?.Role) is null)
        {
            read = read with { Role = SemanticsRole.Group };
        }

        if (framed)
        {
            (_framedInfo ??= [])[target] = read!;
        }
        else
        {
            _ = _framedInfo?.Remove(target);
        }

        MarkAccessibility(target);
    }

    // Whether SetAccessibleTarget names the target for the frame.
    private bool NamesAccessibleTarget(NodeHandle frame, NodeHandle target) =>
        _accessibleTargets is { Count: > 0 } named && named.TryGetValue(frame, out NodeHandle at) && at == target;

    // Forgets what a freed node is as a frame and as a target.
    private void FreeFocusTarget(NodeHandle node)
    {
        if (_focusTargets is { Count: > 0 } focusTargets)
        {
            _ = focusTargets.Remove(node);
        }

        if (_accessibleTargets is { Count: > 0 } accessibleTargets)
        {
            _ = accessibleTargets.Remove(node);
        }

        if (_framedInfo is { Count: > 0 } framed)
        {
            _ = framed.Remove(node);
        }
    }
}
