namespace XylemUI;

/// <content>
/// The boxes that hide the children that do not fit (design §13.1, "The overflow").
/// </content>
internal sealed partial class UiTree
{
    // The boxes and their states, and the boxes whose last layout changed what the next batch writes, in an object of their own: few
    // boxes have one (as the accessibility tables, docs/benchmarks/p02g.md).
    private readonly OverflowRows _overflowRows = new();

    /// <summary>
    /// Returns the overflow state of a box that hides its children, or <see langword="null"/> for a node that does not.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The state.</returns>
    internal OverflowState? OverflowRowOf(NodeHandle node) =>
        _overflowRows.States.Count > 0 && _overflowRows.States.TryGetValue(node, out OverflowState? state) ? state : null;

    /// <summary>
    /// Throws <see cref="ArgumentException"/> when a style is not one a box that hides its children takes: a flex container that lays
    /// its children out in one line.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <param name="parameterName">The name of the parameter that gave it.</param>
    /// <exception cref="ArgumentException">The style is not a flex container, or it wraps its children.</exception>
    internal static void CheckOverflowRowStyle(in LayoutStyle style, string parameterName)
    {
        if (style.Algorithm is not LayoutAlgorithm.Flex flex)
        {
            throw new ArgumentException("The box that hides its children is a flex container.", parameterName);
        }

        if (flex.Props.Wrap != FlexWrap.NoWrap)
        {
            throw new ArgumentException("The box that hides its children lays them out in one line.", parameterName);
        }
    }

    /// <summary>
    /// Makes a flex container hide the children that do not fit, from <paramref name="from"/>, and write their number to
    /// <paramref name="state"/>; a state attached to another box is moved to this one, and the state the box had is detached. The
    /// box is laid out again.
    /// </summary>
    /// <param name="node">The box.</param>
    /// <param name="state">The state.</param>
    /// <param name="from">The end the box hides its children from.</param>
    internal void SetOverflowRow(NodeHandle node, OverflowState state, OverflowFrom from)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (state.Tree is { } previousTree && previousTree.Nodes.IsAlive(state.Node) && (previousTree != this || state.Node != node))
        {
            previousTree.ClearOverflowRow(state.Node);
        }

        if (_overflowRows.States.Remove(node, out OverflowState? replaced) && replaced != state)
        {
            replaced.Detach();
        }

        n.IsOverflowRow = true;
        _overflowRows.States[node] = state;
        state.Attach(this, node, from);
        Invalidation.MarkStages(this, node, DirtyFlags.Layout);
    }

    /// <summary>
    /// Marks a node as the button of the box above it that shows the hidden children: the box shows it only while it hides one.
    /// </summary>
    /// <param name="node">The node.</param>
    internal void SetOverflowButton(NodeHandle node)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.IsOverflowButton)
        {
            return;
        }

        n.IsOverflowButton = true;
        if (!n.Parent.IsNone)
        {
            Invalidation.MarkStages(this, n.Parent, DirtyFlags.Layout);
        }
    }

    /// <summary>
    /// Sets whether the box above a node keeps it shown when its children do not fit; the box is laid out again when it changes.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="keep">Whether the box keeps it.</param>
    internal void SetOverflowKeep(NodeHandle node, bool keep)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.OverflowKeep == keep)
        {
            return;
        }

        n.OverflowKeep = keep;
        if (!n.Parent.IsNone)
        {
            Invalidation.MarkStages(this, n.Parent, DirtyFlags.Layout);
        }
    }

    /// <summary>
    /// Notes what the layout of a box that hides its children gave it, for <see cref="PublishOverflow"/>: the number of hidden
    /// children, and whether a child was hidden or shown. Called by the layout pass, which writes no signal.
    /// </summary>
    /// <param name="node">The box.</param>
    /// <param name="hidden">The number of hidden children, the button not counted.</param>
    /// <param name="changed">Whether a child was hidden or shown.</param>
    internal void NoteOverflowLayout(NodeHandle node, int hidden, bool changed)
    {
        if (OverflowRowOf(node) is not { } state)
        {
            return;
        }

        state.ChildrenChanged |= changed;
        state.LaidOutCount = hidden;
        if (!state.Queued && (changed || hidden != state.HiddenCountValue))
        {
            state.Queued = true;
            _overflowRows.Laid.Add(node);
        }
    }

    /// <summary>
    /// Writes, in one batch after the layout pass, the number of hidden children of each box whose layout changed it (design §3.4.1),
    /// and moves the focus out of a child the layout hid: from an item to the box's button, from the button to the item shown nearest it, or
    /// nowhere when neither can take it (design §13.1, "The overflow"). The actions that read the order of Tab read it again.
    /// </summary>
    internal void PublishOverflow()
    {
        List<NodeHandle> laid = _overflowRows.Laid;
        if (laid.Count == 0)
        {
            return;
        }

        ReactiveRuntime.EnterBatch();
        try
        {
            bool orderChanged = false;
            for (int i = 0; i < laid.Count; i++)
            {
                NodeHandle node = laid[i];
                if (!Nodes.IsAlive(node) || OverflowRowOf(node) is not { } state)
                {
                    continue;
                }

                state.Queued = false;
                if (state.ChildrenChanged)
                {
                    state.ChildrenChanged = false;
                    orderChanged = true;
                    MoveFocusOutOfHidden(node);
                }

                state.Publish();
            }

            laid.Clear();
            if (orderChanged)
            {
                Actions.OrderChanged();
            }
        }
        finally
        {
            ReactiveRuntime.ExitBatch();
        }
    }

    // A focused node inside an item the box hid gives the focus to the box's button; a focused button the box hid gives it to the item
    // shown nearest it: the last in the children's order when the box hides from the end, the first when from the start (the owner's
    // answers to question 6 on PR #1278). Neither taking it, the child loses it.
    private void MoveFocusOutOfHidden(NodeHandle row)
    {
        NodeHandle focused = Focus.Focused;
        if (!Nodes.IsAlive(focused))
        {
            return;
        }

        NodeHandle child = focused;
        while (!child.IsNone && Nodes.GetRef(child).Parent != row)
        {
            child = Nodes.GetRef(child).Parent;
        }

        if (child.IsNone || !Nodes.GetRef(child).OverflowHidden)
        {
            return;
        }

        if (!Nodes.GetRef(child).IsOverflowButton)
        {
            for (NodeHandle c = Nodes.GetRef(row).FirstChild; !c.IsNone; c = Nodes.GetRef(c).NextSibling)
            {
                ref UiNode button = ref Nodes.GetRef(c);
                if (button.IsOverflowButton && !button.HidesSubtree && (Focus.Focus(c) || Focus.FocusFirstIn(c)))
                {
                    return;
                }
            }
        }
        else if (OverflowRowOf(row)?.From == OverflowFrom.Start)
        {
            for (NodeHandle c = Nodes.GetRef(row).FirstChild; !c.IsNone; c = Nodes.GetRef(c).NextSibling)
            {
                ref UiNode item = ref Nodes.GetRef(c);
                if (!item.IsOverflowButton && !item.HidesSubtree && (Focus.Focus(c) || Focus.FocusFirstIn(c)))
                {
                    return;
                }
            }
        }
        else
        {
            // The children link forward only: each round finds the last item shown before the one the round before tried.
            NodeHandle bound = default;
            while (true)
            {
                NodeHandle last = default;
                for (NodeHandle c = Nodes.GetRef(row).FirstChild; !c.IsNone && c != bound; c = Nodes.GetRef(c).NextSibling)
                {
                    ref UiNode item = ref Nodes.GetRef(c);
                    if (!item.IsOverflowButton && !item.HidesSubtree)
                    {
                        last = c;
                    }
                }

                if (last.IsNone)
                {
                    break;
                }

                if (Focus.Focus(last) || Focus.FocusFirstIn(last))
                {
                    return;
                }

                bound = last;
            }
        }

        Focus.Lose(child);
    }

    // Takes the box's state away when the state moves to another box.
    private void ClearOverflowRow(NodeHandle node)
    {
        if (_overflowRows.States.Remove(node, out OverflowState? state))
        {
            state.Detach();
        }

        // The children it hid are shown again by its next layout, as by the layout of any other box.
        ref UiNode n = ref Nodes.GetRef(node);
        n.IsOverflowRow = false;
        for (NodeHandle child = n.FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
        {
            Nodes.GetRef(child).OverflowHidden = false;
        }

        if (AccessibilityActive)
        {
            Accessibility.MarkChildren(node);
        }

        Invalidation.MarkStages(this, node, DirtyFlags.Layout);
    }

    // Frees what a freed node held here.
    private void FreeOverflow(NodeHandle node)
    {
        if (_overflowRows.States.Count > 0 && _overflowRows.States.Remove(node, out OverflowState? state))
        {
            state.Detach();
        }
    }

    private sealed class OverflowRows
    {
        public Dictionary<NodeHandle, OverflowState> States { get; } = [];

        public List<NodeHandle> Laid { get; } = [];
    }
}
