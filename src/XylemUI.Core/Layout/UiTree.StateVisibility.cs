using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace XylemUI;

/// <content>
/// The visibility that the looks of a node's states set in place of its own (design §2.13, "状態の間だけ見せる", row G1). The draw
/// stage does not read it: a change of the states, of the looks, of the node's own visibility, or of the mark a group's look resolves
/// to sets the node's visibility again, through the path of <see cref="SetVisibility"/>. A mark counts the descendants whose group
/// looks set a visibility, so that a change of its states walks none while it has none.
/// </content>
internal sealed partial class UiTree
{
    /// <summary>
    /// Gets or sets the number of nodes a change of a mark's states visited to set the visibility of its dependents again. Tests read
    /// it to show that a mark whose count of such dependents is 0 walks none.
    /// </summary>
    internal long ShowWalks { get; set; }

    /// <summary>
    /// Returns whether a hidden node stays in the order of Tab and takes the focus all the same (design §2.13, "状態の間だけ見せる"):
    /// it is hidden by its own visibility, not by an ancestor's or by the layout, and its focused look, or its group's focus-within
    /// look with a mark above it, shows it. The focus that comes to it shows it in the same frame.
    /// </summary>
    /// <param name="node">A live node that hides its subtree.</param>
    /// <returns>Whether the focus shows it.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal bool TabsWhileHidden(NodeHandle node)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        if (n.Layout.Style.Hidden || n.OverflowHidden || n.Input is not { Invisible: true } || n.Visual?.States is not { } states)
        {
            return false;
        }

        if (states.OwnShows && states.Focus?.Focused?.Visibility == Visibility.Visible)
        {
            return true;
        }

        return states.GroupShows && states.Group!.Focus?.FocusWithin?.Visibility == Visibility.Visible && !MarkAbove(node, states.Group.Key).IsNone;
    }

    // The setters of a node's looks call it after a change: the marks of the looks that set a visibility, the count on the mark of
    // the node's group, and the node's visibility. A node whose looks set one gets its input part here, so that a change of the
    // states makes none.
    private void ShowLooksChanged(NodeHandle node)
    {
        PseudoStyles states = Nodes.GetRef(node).Visual!.States!;
        bool own = states.AnyOwnShows();
        bool group = states.Grouped && states.Group!.AnyShows();
        states.OwnShows = own;
        if (states.GroupShows != group)
        {
            states.GroupShows = group;
            CountShowsOn(MarkAbove(node, states.Group!.Key), group ? 1 : -1);
        }

        if (own || group)
        {
            _ = InputOf(node);
        }

        Show(node);
    }

    // A state of a node whose own looks or whose group's dependents' looks set a visibility changed: the node, and the dependents
    // when the state is one a group passes on, set their visibility again.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ShowOnStateChange(NodeHandle node, PseudoState state)
    {
        if (Nodes.GetRef(node).Visual?.States is { OwnShows: true })
        {
            Show(node);
        }

        if (Nodes.GetRef(node).Input is { GroupShowDependents: > 0, Group: { } group } && (state & ~PseudoState.Disabled) != 0)
        {
            ShowDependents(node, group);
        }
    }

    // ShowOnStateChange with the focus where it is, for the states SetDisabledStates writes (ShowJoined).
    private void ShowOnStateChangeKeepingFocus(NodeHandle node, PseudoState state)
    {
        if (Nodes.GetRef(node).Visual?.States is { OwnShows: true })
        {
            ShowJoined(node);
        }

        if (Nodes.GetRef(node).Input is { GroupShowDependents: > 0, Group: { } group } && (state & ~PseudoState.Disabled) != 0)
        {
            ShowDependentsKeepingFocus(node, group);
        }
    }

    // Adds delta to a mark's count of the dependents whose looks set a visibility; nothing for none.
    private void CountShowsOn(NodeHandle mark, int delta)
    {
        if (!mark.IsNone)
        {
            Nodes.GetRef(mark).Input!.GroupShowDependents += delta;
        }
    }

    // Sets the node's visibility to what its looks resolve to, over its own: the strongest look of a state it is in, or of a state
    // its mark is in, that sets one (design §2.13, "重ねる順"). Equal to the one there, nothing changes.
    private void Show(NodeHandle node)
    {
        if (VisibilityChanges(node, out NodeInput? input, out bool invisible))
        {
            SetInvisible(node, input, invisible);
        }
    }

    // Show for a node of a subtree just put under a parent, whose looks resolve to the marks above it now: as Show, but the focus
    // stays where it is. The focus is not in such a subtree, or nothing changes for it: a node with no parent holds no focus (a
    // node takes the focus only while attached, and a subtree taken out loses it), but a row For takes back to the parent it came
    // from, whose looks resolve to the marks they resolved to before. So putting a node under a parent never reaches the focus's
    // thread check.
    private void ShowJoined(NodeHandle node)
    {
        if (VisibilityChanges(node, out NodeInput? input, out bool invisible))
        {
            SetInvisibleKeepingFocus(node, input, invisible);
        }
    }

    // Whether the node's visibility differs from what its looks resolve to, over its own: the strongest look of a state it is in, or
    // of a state its mark is in, that sets one (design §2.13, "重ねる順").
    private bool VisibilityChanges(NodeHandle node, [NotNullWhen(true)] out NodeInput? input, out bool invisible)
    {
        ref UiNode n = ref Nodes.GetRef(node);
        input = n.Input;
        invisible = false;
        if (input is null)
        {
            return false;
        }

        invisible = input.OwnInvisible;
        if (n.Visual?.States is { } states && (states.OwnShows || states.GroupShows) && LookVisibility(node, states) is { } look)
        {
            invisible = look == Visibility.Hidden;
        }

        return input.Invisible != invisible;
    }

    // The visibility the looks of the node's states and of its mark's states set, the later in the order the stronger; or null.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Visibility? LookVisibility(NodeHandle node, PseudoStyles styles)
    {
        PseudoState state = Nodes.GetRef(node).Pseudo;
        GroupStyles? group = styles.GroupShows ? styles.Group : null;
        PseudoState marked = group is null ? PseudoState.None : GroupStateOf(node, group.Key);
        Visibility? result = null;
        PseudoState left = (styles.OwnShows ? state : PseudoState.None) | marked;
        foreach (PseudoState one in WindowFrames.LookOrder)
        {
            if (left == PseudoState.None)
            {
                break;
            }

            left &= ~one;
            if ((marked & one) != 0 && group!.Of(one)?.Visibility is { } fromGroup)
            {
                result = fromGroup;
            }

            if (styles.OwnShows && (state & one) != 0 && styles.Of(one)?.Visibility is { } own)
            {
                result = own;
            }
        }

        return result;
    }

    // The path of SetVisibility: the node is drawn again with no layout, the moves of the focus are told that the nodes they go to
    // changed, a focused node in the subtree that becomes hidden loses the focus, and the node is marked for the accessibility tree.
    private void SetInvisible(NodeHandle node, NodeInput input, bool invisible)
    {
        SetInvisibleKeepingFocus(node, input, invisible);

        // The focus goes where it goes from a removed node: nowhere, so the keys go to the root and the next Tab starts from the first
        // node (design §7, "Removed, hidden, or disabled"). A node the focus shows keeps it: it is hidden while it has the focus only
        // when the window stopped being active, which keeps the focused node (design §7, "The window's activation").
        if (invisible && !TabsWhileHidden(node))
        {
            WindowOf(node).Focus.Lose(node);
        }
    }

    // SetInvisible but for the focus.
    private void SetInvisibleKeepingFocus(NodeHandle node, NodeInput input, bool invisible)
    {
        input.Invisible = invisible;
        Invalidation.Invalidate(this, node, ChangeKind.Color);
        WindowOf(node).Actions.OrderChanged();
        ItemsChanged(Nodes.GetRef(node).Parent);
        MarkAccessibility(node);
    }

    // A mark's states changed: each descendant whose group looks of the mark's key set a visibility and resolve to the mark sets its
    // visibility again. A descendant marked with the same key holds the looks below it.
    private void ShowDependents(NodeHandle mark, StateGroup group)
    {
        for (NodeHandle child = Nodes.GetRef(mark).FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
        {
            ShowWalks++;
            ref UiNode c = ref Nodes.GetRef(child);
            if (c.Visual?.States is { GroupShows: true } states && ReferenceEquals(states.Group!.Key, group))
            {
                Show(child);
            }

            if (!ReferenceEquals(Nodes.GetRef(child).Input?.Group, group))
            {
                ShowDependents(child, group);
            }
        }
    }

    // ShowDependents with the focus where it is (ShowOnStateChangeKeepingFocus).
    private void ShowDependentsKeepingFocus(NodeHandle mark, StateGroup group)
    {
        for (NodeHandle child = Nodes.GetRef(mark).FirstChild; !child.IsNone; child = Nodes.GetRef(child).NextSibling)
        {
            ShowWalks++;
            ref UiNode c = ref Nodes.GetRef(child);
            if (c.Visual?.States is { GroupShows: true } states && ReferenceEquals(states.Group!.Key, group))
            {
                ShowJoined(child);
            }

            if (!ReferenceEquals(Nodes.GetRef(child).Input?.Group, group))
            {
                ShowDependentsKeepingFocus(child, group);
            }
        }
    }
}
