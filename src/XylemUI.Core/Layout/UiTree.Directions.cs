namespace XylemUI;

/// <content>
/// The direction the layout runs in (row P03b, design §3.5). A node with a direction written on it has an entry here and the others
/// pay nothing; the direction resolved for each node is in its <see cref="LayoutStyle"/>, which the layout reads, and is written only
/// when a subtree is put in the tree and when a direction above it changes.
/// </content>
internal sealed partial class UiTree
{
    // The directions written on nodes, by the node. Made at the first: until then an attach or a free reads this field alone.
    private Dictionary<NodeHandle, Direction>? _directions;

    // The signals of the nodes whose direction a part follows, and how many watch each (WatchDirection), by the node.
    private Dictionary<NodeHandle, (Signal<Direction?> Signal, int Watches)>? _directionSignals;

    /// <summary>
    /// Gets the number of nodes with a direction written on them: tests check that a freed node takes its entry out with it.
    /// </summary>
    internal int WrittenDirections => _directions?.Count ?? 0;

    /// <summary>
    /// Gets the number of nodes whose direction was resolved to another value: tests check that a change stops at a node with a
    /// direction of its own, and that a subtree put back where it was walks none.
    /// </summary>
    internal long DirectionsResolved { get; private set; }

    /// <summary>
    /// Writes the direction a node and the nodes below it are laid out in, up to the nodes below with a direction of their own.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="value">The direction, or <see langword="null"/> to follow the node above again.</param>
    internal void SetDirection(NodeHandle node, Direction? value)
    {
        NodeHandle parent = Nodes.GetRef(node).Parent;
        if (value is { } written)
        {
            (_directions ??= [])[node] = written;
        }
        else if (_directions?.Remove(node) != true)
        {
            return;
        }

        bool before = Nodes.GetRef(node).Layout.Style.RightToLeft;
        ResolveDirections(node, value ?? (parent.IsNone ? null : Nodes.GetRef(parent).Layout.Style.GivenDirection));
        if (!parent.IsNone && Nodes.GetRef(node).Layout.Style.RightToLeft != before)
        {
            // The parent reads the child's direction (AlignItems.SelfStart), as it reads the rest of its style (SetStyle).
            Invalidation.MarkStages(this, parent, DirtyFlags.Layout);
        }
    }

    /// <summary>
    /// Returns the direction written on a node or above it (<see cref="LayoutStyle.GivenDirection"/>), which tells when it changes, for
    /// as long as the scope this is called in lives.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The direction; <see langword="null"/> where none is written.</returns>
    internal IReadOnlySignal<Direction?> WatchDirection(NodeHandle node)
    {
        _directionSignals ??= [];
        (Signal<Direction?> Signal, int Watches) entry = _directionSignals.TryGetValue(node, out (Signal<Direction?>, int) found)
            ? found
            : (Signal.Create(Nodes.GetRef(node).Layout.Style.GivenDirection), 0);
        _directionSignals[node] = entry with { Watches = entry.Watches + 1 };
        Scope.OnCleanup(() => UnwatchDirection(node));
        return entry.Signal;
    }

    private void UnwatchDirection(NodeHandle node)
    {
        (Signal<Direction?> Signal, int Watches) entry = _directionSignals![node];
        if (entry.Watches == 1)
        {
            _ = _directionSignals.Remove(node);
        }
        else
        {
            _directionSignals[node] = entry with { Watches = entry.Watches - 1 };
        }
    }

    // A subtree put under a parent: its nodes agree with its root, down to the nodes with a direction of their own, so the root alone
    // tells whether the parent gives another one.
    private void DirectionAttached(NodeHandle parent, NodeHandle child)
    {
        if (_directions is not { } written)
        {
            return;
        }

        Direction? given = Nodes.GetRef(parent).Layout.Style.GivenDirection;
        if (given != Nodes.GetRef(child).Layout.Style.GivenDirection && !written.ContainsKey(child))
        {
            ResolveDirections(child, given);
        }
    }

    // Writes the direction of a node, and of the nodes below it that take it from there.
    private void ResolveDirections(NodeHandle node, Direction? given)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.Layout.Style.GivenDirection == given)
        {
            return;
        }

        DirectionsResolved++;
        bool turned = n.Layout.Style.RightToLeft != (given == Direction.Rtl);

        // From the app's own style, as SetStyle writes it: a value the developer tools try stays over it, and does not become the app's.
        LayoutStyle style = WrittenStyleOf(node) with { GivenDirection = given };
        LayOverWritten(node, ref style);
        n.Layout.Style = style;
        if (turned)
        {
            n.Versions.LayoutStyle++;
            Invalidation.Invalidate(this, node, ChangeKind.Size);
        }

        // A text leaf follows the direction where there is one, and its locale where there is none (design §3.5, "途中の段").
        if (Nodes.GetRef(node).Text is { } leaf && leaf.SetPlacement(leaf.Alignment, LeafRunsRightToLeft(node, leaf)))
        {
            Invalidation.Invalidate(this, node, ChangeKind.Layout);
        }

        // A content just placed takes the direction once its place is in the tree (ArriveContents).
        if (!IsNewPlace(node))
        {
            for (NodeHandle child = Nodes.GetRef(node).FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
            {
                if (!_directions!.ContainsKey(child))
                {
                    ResolveDirections(child, given);
                }
                else if (turned)
                {
                    // It keeps its own direction, but its parent places it from the other side: an absolutely positioned child that is
                    // clean keeps its place (AbsoluteMemo).
                    Invalidation.MarkStages(this, child, DirtyFlags.Layout);
                }
            }
        }

        if (_directionSignals is { } signals && signals.TryGetValue(node, out (Signal<Direction?> Signal, int Watches) watched))
        {
            watched.Signal.Set(given);
        }
    }

    // Whether a leaf's text runs right to left: by the direction written on it or above it, else by the locale it was made under.
    private bool LeafRunsRightToLeft(NodeHandle node, TextLeaf leaf) =>
        Nodes.GetRef(node).Layout.Style.GivenDirection is { } given ? given == Direction.Rtl : leaf.LocaleLeaves?.Text.RightToLeft == true;
}
