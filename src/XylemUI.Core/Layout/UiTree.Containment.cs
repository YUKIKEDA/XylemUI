namespace XylemUI;

/// <content>
/// The stand-in sizes of the contained content (CSS's <c>contain-intrinsic-size</c>, design §3.2, "containment"): few nodes set
/// one, so they are kept beside the style, which every node holds. Freeing the node forgets its size.
/// </content>
internal sealed partial class UiTree
{
    // The stand-in content size of each node that set one, NaN on an axis that sets none; null until the first.
    private Dictionary<NodeHandle, OptionalSize>? _containIntrinsicSizes;

    /// <summary>
    /// Sets the size the layout takes for a node's content on an axis with size containment, in place of none (CSS's
    /// <c>contain-intrinsic-size</c>), and marks the node and its parent for layout as <see cref="SetStyle"/> does.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="size">The content box's size on each axis, NaN for none (CSS's <c>none</c>, a content size of 0).</param>
    internal void SetContainIntrinsicSize(NodeHandle node, OptionalSize size)
    {
        UiThread.VerifyAccess();
        OptionalSize old = ContainIntrinsicSizeOf(node);
        if (Maybe.Same(old.Width, size.Width) && Maybe.Same(old.Height, size.Height))
        {
            return;
        }

        if (float.IsNaN(size.Width) && float.IsNaN(size.Height))
        {
            _ = _containIntrinsicSizes?.Remove(node);
        }
        else
        {
            (_containIntrinsicSizes ??= [])[node] = size;
        }

        ref UiNode n = ref Nodes.GetRef(node);
        n.Versions.LayoutStyle++;
        NodeHandle parent = n.Parent;
        Invalidation.Invalidate(this, node, ChangeKind.Size);
        if (!parent.IsNone)
        {
            Invalidation.MarkStages(this, parent, DirtyFlags.Layout);
        }
    }

    /// <summary>
    /// Returns the stand-in size of a node's contained content (<see cref="SetContainIntrinsicSize"/>), NaN on an axis that sets
    /// none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The content box's size on each axis, or NaN.</returns>
    internal OptionalSize ContainIntrinsicSizeOf(NodeHandle node) =>
        _containIntrinsicSizes is { Count: > 0 } sizes && sizes.TryGetValue(node, out OptionalSize size) ? size : OptionalSize.None;

    // Forgets a freed node's stand-in size.
    private void ForgetContainIntrinsicSize(NodeHandle node)
    {
        if (_containIntrinsicSizes is { Count: > 0 } sizes)
        {
            _ = sizes.Remove(node);
        }
    }
}
