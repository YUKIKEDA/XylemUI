namespace XylemUI;

/// <content>
/// The looks a node takes from the states of its nearest ancestor marked with a key (design §2.13, "親の状態に従う子の見た目", row
/// P02d5). A marked node counts the descendants whose looks resolve to it, so that a change of its states asks for a frame only when
/// one does; the tree counts the nodes with such looks, so that a tree with none walks no subtree when nodes are put in or taken out.
/// None of it runs on the frame path.
/// </content>
internal sealed partial class UiTree
{
    /// <summary>
    /// Gets the number of live nodes with a group look (<see cref="PseudoStyles.Grouped"/>). While it is 0, putting a subtree in the
    /// tree or taking it out walks no subtree for the marks' counts (design §2.13, question 20).
    /// </summary>
    internal int GroupLookNodes { get; private set; }

    /// <summary>
    /// Gets or sets the number of nodes the marks' counts visited when a subtree was put in or taken out, or a mark set or taken away.
    /// Tests read it to show that a tree with no group look walks none.
    /// </summary>
    internal long GroupWalks { get; set; }

    /// <summary>
    /// Marks a node with a state group's key, or takes the mark away with <see langword="null"/>; equal to the key there, nothing
    /// changes. The descendants with a look of the key whose nearest marked ancestor is now this node are counted on it, and taken from
    /// the ancestor they resolved to before; the node is drawn again, as a marked node writes a hit region.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="group">The key, or <see langword="null"/>.</param>
    public void SetStateGroup(NodeHandle node, StateGroup? group)
    {
        NodeInput input = InputOf(node);
        StateGroup? old = input.Group;
        if (ReferenceEquals(old, group))
        {
            return;
        }

        bool showedOld = false;
        bool showsNew = false;
        if (GroupLookNodes > 0)
        {
            // The looks that resolved to the old mark resolve to the nearest ancestor with the old key now.
            if (old is not null && input.GroupDependents > 0)
            {
                NodeHandle above = MarkAbove(node, old);
                CountOn(above, input.GroupDependents);
                CountShowsOn(above, input.GroupShowDependents);
                showedOld = input.GroupShowDependents > 0;
            }

            input.GroupDependents = 0;
            input.GroupShowDependents = 0;
            if (group is not null)
            {
                (int count, int shows) = CountBelow(node, group);
                if (count > 0)
                {
                    NodeHandle above = MarkAbove(node, group);
                    CountOn(above, -count);
                    CountShowsOn(above, -shows);
                    input.GroupDependents = count;
                    input.GroupShowDependents = shows;
                    showsNew = shows > 0;
                }
            }
        }

        input.Group = group;
        Invalidation.Invalidate(this, node, ChangeKind.Color);

        // The looks that set a visibility resolve to another mark now, whose states may differ (design §2.13, "状態の間だけ見せる").
        if (showedOld)
        {
            ShowDependents(node, old!);
        }

        if (showsNew)
        {
            ShowDependents(node, group!);
        }
    }

    /// <summary>
    /// Sets the look a node takes while its nearest ancestor marked with <paramref name="group"/> is in one state, or clears it with
    /// <see langword="null"/>; equal to the one there, nothing changes. A look of another key than the node's clears the node's looks
    /// of that key first (question 15). Another marks the node to be drawn again, with no layout.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="group">The key of the ancestor's mark.</param>
    /// <param name="state">One of the nine states a group passes on: every state but <see cref="PseudoState.Disabled"/>.</param>
    /// <param name="style">The look, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style's opacity, transform, or visibility is out of its range.</exception>
    public void SetGroupStyle(NodeHandle node, StateGroup group, PseudoState state, PaintStyle? style)
    {
        ArgumentNullException.ThrowIfNull(group);
        CheckStyle(style, nameof(style));
        PseudoStyles states = StatesOf(node);
        GroupStyles? looks = states.Group;
        bool sameKey = ReferenceEquals(looks?.Key, group);
        if (sameKey && looks!.Of(state) == style)
        {
            return;
        }

        if (looks is null && style is null)
        {
            return;
        }

        bool had = states.Grouped;
        StateGroup? oldKey = looks?.Key;
        if (looks is null)
        {
            looks = states.Group = new GroupStyles(group);
        }
        else if (!sameKey)
        {
            // The looks of the old key that set a visibility leave its mark's count with them.
            if (states.GroupShows)
            {
                states.GroupShows = false;
                CountShowsOn(MarkAbove(node, oldKey!), -1);
            }

            looks.Clear();
            looks.Key = group;
        }

        looks.Set(state, style);
        bool has = looks.Any;
        states.Grouped = has;
        if (had != has || !sameKey)
        {
            if (had)
            {
                GroupLookNodes--;
                CountOn(MarkAbove(node, oldKey!), -1);
            }

            if (has)
            {
                GroupLookNodes++;
                CountOn(MarkAbove(node, group), 1);
            }
        }

        Invalidation.Invalidate(this, node, ChangeKind.Color);
        ShowLooksChanged(node);
    }

    /// <summary>
    /// Returns the states of the nearest ancestor of a node marked with a key, Disabled aside, or none when no ancestor up to the
    /// node's root has the mark. The node's own mark is not read, and the walk ends at a popup's root, which has no parent (design
    /// §2.13, questions 4 and 16).
    /// </summary>
    /// <param name="node">A live node.</param>
    /// <param name="group">The key.</param>
    /// <returns>The states the mark passes on.</returns>
    internal PseudoState GroupStateOf(NodeHandle node, StateGroup group)
    {
        NodeHandle mark = MarkAbove(node, group);
        return mark.IsNone ? PseudoState.None : Nodes.GetRef(mark).Pseudo & ~PseudoState.Disabled;
    }

    // The nearest ancestor of node marked with group, or none.
    private NodeHandle MarkAbove(NodeHandle node, StateGroup group)
    {
        for (NodeHandle at = Nodes.GetRef(node).Parent; !at.IsNone; at = Nodes.GetRef(at).Parent)
        {
            if (ReferenceEquals(Nodes.GetRef(at).Input?.Group, group))
            {
                return at;
            }
        }

        return default;
    }

    // Adds delta to a mark's count of dependents; nothing for none.
    private void CountOn(NodeHandle mark, int delta)
    {
        if (!mark.IsNone)
        {
            Nodes.GetRef(mark).Input!.GroupDependents += delta;
        }
    }

    // The descendants of node with a look of group whose nearest marked ancestor would be node, and those of them whose looks set a
    // visibility: a descendant marked with group holds the looks below it, and is counted for its own look alone.
    private (int Count, int Shows) CountBelow(NodeHandle node, StateGroup group)
    {
        int count = 0;
        int shows = 0;
        for (NodeHandle child = Nodes.GetRef(node).FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
        {
            GroupWalks++;
            ref UiNode c = ref Nodes.GetRef(child);
            if (c.Visual?.States is { Grouped: true } states && ReferenceEquals(states.Group!.Key, group))
            {
                count++;
                shows += states.GroupShows ? 1 : 0;
            }

            if (!ReferenceEquals(c.Input?.Group, group))
            {
                (int below, int showsBelow) = CountBelow(child, group);
                count += below;
                shows += showsBelow;
            }
        }

        return (count, shows);
    }

    /// <summary>
    /// Counts the looks of a subtree just put under a parent on the marks above it: each look whose nearest marked ancestor is outside
    /// the subtree. Nothing while the tree has no group look.
    /// </summary>
    /// <param name="root">The subtree's root, linked under its parent.</param>
    private void GroupSubtreeJoined(NodeHandle root)
    {
        if (GroupLookNodes > 0)
        {
            CountLooksOut(root, root, 1);
        }
    }

    /// <summary>
    /// Takes the looks of a subtree about to leave its parent off the marks above it, while its links are whole. Nothing while the
    /// tree has no group look.
    /// </summary>
    /// <param name="root">The subtree's root, still linked under its parent.</param>
    private void GroupSubtreeLeaving(NodeHandle root)
    {
        if (GroupLookNodes > 0)
        {
            CountLooksOut(root, root, -1);
        }
    }

    // Each look in node's subtree whose nearest marked ancestor is outside root's subtree adds delta to that ancestor's count.
    private void CountLooksOut(NodeHandle node, NodeHandle root, int delta)
    {
        GroupWalks++;
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.Visual?.States is { Grouped: true } states)
        {
            StateGroup group = states.Group!.Key;

            // The walk is inside root's subtree until it passes root.
            bool inside = node != root;
            for (NodeHandle at = n.Parent; !at.IsNone; at = Nodes.GetRef(at).Parent)
            {
                if (ReferenceEquals(Nodes.GetRef(at).Input?.Group, group))
                {
                    if (!inside)
                    {
                        NodeInput input = Nodes.GetRef(at).Input!;
                        input.GroupDependents += delta;
                        input.GroupShowDependents += states.GroupShows ? delta : 0;
                    }

                    break;
                }

                if (at == root)
                {
                    inside = false;
                }
            }

            // A look that sets a visibility follows the mark it resolves to now (design §2.13, "状態の間だけ見せる").
            if (delta > 0 && states.GroupShows)
            {
                ShowJoined(node);
            }
        }

        for (NodeHandle child = Nodes.GetRef(node).FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
        {
            CountLooksOut(child, root, delta);
        }
    }

    // A freed node with a group look leaves the tree's count; its mark, if any, was counted down when its subtree left its parent,
    // or is freed with it.
    private void ForgetGroupLook(NodeHandle node)
    {
        if (Nodes.GetRef(node).Visual?.States is { Grouped: true })
        {
            GroupLookNodes--;
        }
    }
}
