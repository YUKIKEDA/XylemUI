using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The keys of a pips pager's row of pips and of a pager control's row of page buttons (design §13.1, "The navigation group", the
/// table of the keys, Q15 and Q16).
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// The focus of a row of a pager: its items in their order, the item Tab stops at, and the arrows. Tab stops once in the row:
    /// at the item the focus is on while it is in the row, and coming from outside it at the selected item (WinUI's
    /// OnPipsAreaGettingFocus, PipsPager.cpp lines 589 to 610), else at the first item. The arrows move the
    /// focus to the item before or after that can take it, and past an end the key goes on to the ancestors.
    /// </summary>
    /// <param name="tree">The tree of the row.</param>
    /// <param name="selected">The item of the selected page, or none when the row does not show it.</param>
    private sealed class PagerRow(UiTree tree, Func<NodeHandle> selected)
    {
        private readonly Signal<int> _focusedIndex = Signal.Create(-1);
        private readonly Signal<int> _version = Signal.Create(0);
        private NodeHandle _row;

        // The item the focus is on while it is in the row, Tab's stop then; none while the focus is outside.
        private NodeHandle _focused;

        /// <summary>
        /// Gets the items of the row in their order; a place may hold none.
        /// </summary>
        public List<NodeHandle> Items { get; } = [];

        /// <summary>
        /// Gets the place of the item the focus is on while it is in the row, or -1.
        /// </summary>
        public Signal<int> FocusedIndex => _focusedIndex;

        /// <summary>
        /// Records that an item was made or taken away, for <see cref="TrackItems"/>.
        /// </summary>
        public void ItemsChanged() => _version.Set(_version.Peek() + 1);

        /// <summary>
        /// Reads the count of the items made and taken away, so that the reading computation runs again after the next. The row
        /// tracks its own items, not the tree's order of the nodes that can take the focus (<c>ActionDispatch.TrackOrder</c>), which
        /// every link put in or taken out anywhere in the tree changes: with that, each pager's stops were set again for each node
        /// a later pager made, and 1,000 pagers took time that grows with the square of their number. No item of a pager row is
        /// hidden or disabled on its own, so only the items made and taken away change its stops.
        /// </summary>
        public void TrackItems() => _ = _version.Get();

        /// <summary>
        /// Takes the row's node, gives it the keys of a context, and listens to its focus and its actions.
        /// </summary>
        /// <param name="row">The row's node.</param>
        /// <param name="context">The context of its keys.</param>
        /// <returns>The same node, for the next call of the chain.</returns>
        public Element Attach(Element row, string context)
        {
            _row = row.Node;
            return row.PartKeyContext(context)
                .OnActionsOf<PagerAction>(Act)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        }

        /// <summary>
        /// Sets the item Tab stops at, and every other item of the row to take no Tab.
        /// </summary>
        public void SetStops()
        {
            NodeHandle stop = IsItem(_focused) ? _focused : default;
            if (stop.IsNone && selected() is var chosen && IsItem(chosen) && Items.Contains(chosen))
            {
                stop = chosen;
            }

            for (int k = 0; stop.IsNone && k < Items.Count; k++)
            {
                if (IsItem(Items[k]))
                {
                    stop = Items[k];
                }
            }

            for (int k = 0; k < Items.Count; k++)
            {
                NodeHandle node = Items[k];
                if (IsItem(node))
                {
                    tree.SetTabStop(node, node == stop);
                }
            }
        }

        // An item alive. Whether it can take the focus now is not asked: a row that is disabled or hidden is passed over by Tab with
        // all its items, and keeps its stop for when it comes back.
        private bool IsItem(NodeHandle node) => !node.IsNone && tree.Nodes.IsAlive(node);

        // The focus came to an item: Tab stops there while the focus stays, so that Shift+Tab leaves the row.
        private void FocusIn(in FocusEvent e)
        {
            int index = Items.IndexOf(e.TargetNode);
            if (index >= 0 && e.TargetNode != _focused)
            {
                _focused = e.TargetNode;
                _focusedIndex.Set(index);
                SetStops();
            }
        }

        // The focus left the row: Tab coming back stops at the selected item again.
        private void FocusOut(in FocusEvent e)
        {
            NodeHandle now = tree.WindowOfPart(_row).Focus.Focused;
            if (!_focused.IsNone && (!tree.Nodes.IsAlive(now) || !IsWithin(tree, now, _row)))
            {
                _focused = default;
                _focusedIndex.Set(-1);
                SetStops();
            }
        }

        // The arrows, from a focused item: to the item before or after that can take the focus; past an end, the key goes on to the
        // ancestors. The selection stays (WinUI's PipsPager::OnKeyDown, PipsPager.cpp lines 160 to 190).
        private void Act(in ActionEvent<PagerAction> e)
        {
            int at = Items.IndexOf(e.TargetNode);
            if (at >= 0)
            {
                int by = e.Action.Forward ? 1 : -1;
                for (int k = at + by; k >= 0 && k < Items.Count; k += by)
                {
                    NodeHandle next = Items[k];
                    if (!next.IsNone && tree.WindowOfPart(_row).Focus.CanFocus(next))
                    {
                        _ = tree.WindowOfPart(_row).Focus.Focus(next);
                        return;
                    }
                }
            }

            e.Propagate();
        }
    }
}
