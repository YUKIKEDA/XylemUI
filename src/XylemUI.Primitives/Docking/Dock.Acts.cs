using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The dock's keys and its focus (design §13.1, "ドッキング", "キー").
/// </content>
public static partial class Primitive
{
    private sealed partial class DockState
    {
        // The parts that had the focus, the last one first.
        private readonly List<DockNodeView> _recent = [];
        private Held? _held;

        private void Act(in ActionEvent<DockAction> e)
        {
            // F6 goes into and out of a popup that takes no focus first: the core's row for it is asked next.
            bool done = e.Action.Verb switch
            {
                DockVerb.NextPart => !Window.Focus.CanToggleTransientFocus() && StepPart(e.TargetNode, 1),
                DockVerb.PreviousPart => !Window.Focus.CanToggleTransientFocus() && StepPart(e.TargetNode, -1),
                _ => IsSlid(e.TargetNode) ? RunSlid(e.Action.Verb) : GroupAt(e.TargetNode) is { } group && Run(e.Action, group),
            };
            if (!done)
            {
                e.Propagate();
            }
        }

        // An act on the selected tab of a group; false when the panel, or the group, does not take it.
        private bool Run(DockAction action, GroupView group)
        {
            IReadOnlyList<string> panels = group.Model.Panels;
            string id = group.Model.Selected;
            switch (action.Verb)
            {
                case DockVerb.Close:
                    return TryClose(id);
                case DockVerb.Select:
                    int number = ((DockActions.SelectTab)action).Number;
                    if (number >= 1 && number <= panels.Count)
                    {
                        group.Select(panels[number - 1]);
                    }

                    return true;
                case DockVerb.SelectLast:
                    group.Select(panels[^1]);
                    return true;
                case DockVerb.ToggleAutoHide:
                    return Fold(id, group);
                case DockVerb.ToggleZoom:
                    _zoomed.Set(_zoomShown.Peek() == group ? null : id);
                    return true;
                default:
                    return Move(id, group, SideOf(action.Verb));
            }
        }

        // An act on the tool slid out: it can be closed and put back.
        private bool RunSlid(DockVerb verb)
        {
            string id = _slid.Peek()!;
            switch (verb)
            {
                case DockVerb.Close:
                    return TryClose(id);
                case DockVerb.ToggleAutoHide:
                    return Unfold(id);
                default:
                    return false;
            }
        }

        private static DockSide SideOf(DockVerb verb) =>
            verb switch
            {
                DockVerb.MoveLeft => DockSide.Left,
                DockVerb.MoveUp => DockSide.Top,
                DockVerb.MoveRight => DockSide.Right,
                _ => DockSide.Bottom,
            };

        // Whether a panel's definition has a right; the effect that asks runs again when the definition changes.
        private bool Allows(string id, Func<DockPanel, bool> right) => _panels.TryGetValue(id, out Panel? panel) && right(panel.Definition.Get());

        private bool TryClose(string id)
        {
            if (!Allows(id, static p => p.CanClose))
            {
                return false;
            }

            Close(id);
            return true;
        }

        // The user closes a panel: a tool is hidden, and the app is asked for a document.
        private void Close(string id)
        {
            _closing[id] = _panels[id];
            if (_options.CloseRequested is { } request && _panels[id].Definition.Peek().Kind == DockPanelKind.Document)
            {
                request(id);
                return;
            }

            _layout.Set(_layout.Peek().Close(id));
        }

        // Folds a tool to the edge it is at, or to its default one from the documents.
        private bool Fold(string id, GroupView group)
        {
            if (!CanFold(id, group))
            {
                return false;
            }

            _layout.Set(_layout.Peek().AutoHide(id, true));
            Panel panel = _panels[id];
            Say(strings => strings.DockAutoHidMessage(panel.Title.Get()));
            return true;
        }

        private bool CanFold(string id, GroupView group) => CanFold(_panels[id].Definition.Peek(), group.Area);

        private static bool CanFold(DockPanel panel, Area area)
        {
            DockPlaces place = (DockPlaces)(1 << (int)(area.Side ?? panel.DefaultPlace));
            return panel.Kind == DockPanelKind.Tool && panel.CanAutoHide && (panel.Places & place) != 0;
        }

        private bool Move(string id, GroupView group, DockSide side)
        {
            if (TargetBeside(id, group, side) is not { } target)
            {
                return false;
            }

            _layout.Set(_layout.Peek().Move(id, target));
            SayMoved(id, strings => GroupName(side, strings));
            return true;
        }

        // Where a panel goes to a side of its group: the nearest group there that may hold it, else a new group on that side of its own. A
        // group that may not hold it is no neighbour (the owner's answer, Issue #2181, question 7), and a panel alone in its group has no
        // new group to go to: null.
        private DockTarget? TargetBeside(string id, GroupView group, DockSide side)
        {
            DockPanel panel = _panels[id].Definition.Peek();
            if (!panel.CanMove)
            {
                return null;
            }

            if (Beside(group, side, panel.Places) is { } beside)
            {
                return beside is GroupView { Model.Selected: var at } ? DockTarget.Tabs(at) : DockTarget.Documents;
            }

            return OtherThan(group.Model, id) is { } other && (panel.Places & group.Area.Place) != 0 ? DockTarget.Split(other, side) : null;
        }

        // The nearest part on a side of a group among those a panel may be in; of two as near, the one that shares the longer line with
        // the group. The boxes come from the layout's own sizes, so that they are there while the zoom hides the parts.
        private DockNodeView? Beside(GroupView from, DockSide side, DockPlaces places)
        {
            const double Near = 0.5;
            Dictionary<DockNodeView, (double Left, double Top, double Right, double Bottom)> boxes = Boxes();
            (double Left, double Top, double Right, double Bottom) a = boxes[from];
            DockNodeView? best = null;
            (double Gap, double Shared) found = (double.PositiveInfinity, 0);
            foreach (DockNodeView view in _order)
            {
                DockPlaces place = view is GroupView { Area: var area } ? area.Place : DockPlaces.Documents;
                if (view == from || (places & place) == 0)
                {
                    continue;
                }

                (double Left, double Top, double Right, double Bottom) b = boxes[view];
                double gap = side switch
                {
                    DockSide.Left => a.Left - b.Right,
                    DockSide.Right => b.Left - a.Right,
                    DockSide.Top => a.Top - b.Bottom,
                    _ => b.Top - a.Bottom,
                };
                double shared = side is DockSide.Left or DockSide.Right
                    ? Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top)
                    : Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
                if (gap >= -Near && shared > Near && (gap < found.Gap - Near || (Math.Abs(gap - found.Gap) <= Near && shared > found.Shared + Near)))
                {
                    (best, found) = (view, (gap, shared));
                }
            }

            return best;
        }

        // The boxes of the parts as the layout's sizes give them in the dock's box: the left and the right edge take the corners.
        private Dictionary<DockNodeView, (double Left, double Top, double Right, double Bottom)> Boxes()
        {
            var boxes = new Dictionary<DockNodeView, (double Left, double Top, double Right, double Bottom)>();
            Rect whole = _tree.Nodes.GetRef(_root).Layout.Rect;
            (double width, double height) = (Math.Max(whole.Width, 1), Math.Max(whole.Height, 1));
            double SizeOf(Area edge, double room) => edge.Root.Peek() is null ? 0 : Math.Min(edge.Size.Peek(), room / 3);
            double left = SizeOf(_edges[0], width);
            double top = SizeOf(_edges[1], height);
            double right = width - SizeOf(_edges[2], width);
            double bottom = height - SizeOf(_edges[3], height);
            _edges[0].Root.Peek()?.Lay((0, 0, left, height), boxes);
            _edges[1].Root.Peek()?.Lay((left, 0, right, top), boxes);
            _edges[2].Root.Peek()?.Lay((right, 0, width, height), boxes);
            _edges[3].Root.Peek()?.Lay((left, bottom, right, height), boxes);
            _documents.Root.Peek()!.Lay((left, top, right, bottom), boxes);
            return boxes;
        }

        // The next part that takes the focus, round the ends. A zoom ends first, since the next part is behind it (the owner's answer,
        // Issue #2181, question 5).
        private bool StepPart(NodeHandle from, int by)
        {
            int count = _order.Count;
            int at = PartAt(from) is { } part ? _order.IndexOf(part) : -1;
            if (count == 0 || (count == 1 && at == 0))
            {
                return false;
            }

            _zoomed.Set(null);
            ReactiveRuntime.WhenSettled(() =>
            {
                int next = at < 0 && by < 0 ? 0 : at;
                for (int i = 0; i < count; i++)
                {
                    next = (next + by + count) % count;
                    if (TakeFocus(_order[next]))
                    {
                        return;
                    }
                }
            });
            return true;
        }

        // Gives a part the focus, where it was last; false when nothing of it takes the focus.
        private bool TakeFocus(DockNodeView view)
        {
            FocusManager focus = Window.Focus;
            if (view is not GroupView group)
            {
                return view == _empty && _tree.Nodes.IsAlive(_empty.Node) && focus.FocusFirstIn(_empty.Node);
            }

            NodeHandle last = group.LastFocused;
            if (!last.IsNone && _tree.Nodes.IsAlive(last) && _tree.IsInSubtree(last, group.Node) && focus.CanFocus(last))
            {
                return focus.Focus(last);
            }

            group.FocusContent();
            return _tree.Nodes.IsAlive(focus.Focused) && _tree.IsInSubtree(focus.Focused, group.Node);
        }

        private void FocusIn(in FocusEvent e)
        {
            NodeHandle node = e.TargetNode;
            if (IsSlid(node))
            {
                _active.Set(null);
                _panels[_slid.Peek()!].LastFocused = node;
                return;
            }

            if (PartAt(node) is not { } part)
            {
                return;
            }

            _ = _recent.Remove(part);
            _recent.Insert(0, part);
            _active.Set(part as GroupView);
            if (part is not GroupView group)
            {
                return;
            }

            group.LastFocused = node;

            // The group of the documents used last is where the next document opens.
            DockLayout layout = _layout.Peek();
            if (group.Area == _documents && (layout.Active is not { } active || _groupOf.GetValueOrDefault(active) != group))
            {
                _layout.Set(DockEdits.Use(layout, group.Model.Selected));
            }
        }

        // The focus left a node of the dock: unless it is in the dock again once the move is over, as it is from a tab to its content or
        // to a menu, no group has it.
        private void FocusOut(in FocusEvent e) =>
            ReactiveRuntime.WhenSettled(() =>
            {
                if (!IsWithin(Window.Focus.Focused, _root))
                {
                    _active.Set(null);
                }
            });

        // The part a node is in, a popup's nodes with its anchor's; none for the edges' buttons and the lines.
        private DockNodeView? PartAt(NodeHandle node) => GroupAt(node) ?? (IsWithin(node, _empty.Node) ? _empty : (DockNodeView?)null);

        private GroupView? GroupAt(NodeHandle node)
        {
            if (!_tree.Nodes.IsAlive(node))
            {
                return null;
            }

            for (NodeHandle at = node; !at.IsNone; at = _tree.KeyParent(at))
            {
                if (_groupAt.TryGetValue(at, out GroupView? group))
                {
                    return group;
                }
            }

            return null;
        }

        private bool IsWithin(NodeHandle node, NodeHandle ancestor)
        {
            if (ancestor.IsNone || !_tree.Nodes.IsAlive(node))
            {
                return false;
            }

            NodeHandle at = node;
            while (!at.IsNone && at != ancestor)
            {
                at = _tree.KeyParent(at);
            }

            return !at.IsNone;
        }

        // Keeps where the focus is before the first change of a flush, for RestoreFocus after the last one.
        private void KeepFocus()
        {
            NodeHandle node = Window.Focus.Focused;
            if (_held is null && IsWithin(node, _root))
            {
                GroupView? group = GroupAt(node);
                bool slid = IsSlid(node);
                _held = new Held(node, slid ? _slid.Peek() : group?.Model.Selected, group, slid, group?.IsOnTabs(node) == true);
            }
        }

        // The change took the focus from a node of the dock: it goes with its panel, else to the panel its group shows now, else to the
        // part that had it before (the owner's answer, Issue #2181, question 6).
        private void RestoreFocus()
        {
            if (_held is not { } held)
            {
                return;
            }

            _held = null;
            FocusManager focus = Window.Focus;
            NodeHandle now = focus.Focused;
            if (_tree.Nodes.IsAlive(now) && (now != held.Node || (focus.CanFocus(now) && IsWithin(now, _root))))
            {
                return;
            }

            if (held.Slid && _buttons.TryGetValue(held.Panel!, out NodeHandle button) && focus.Focus(button))
            {
                return;
            }

            GroupView? group = held.Panel is { } id && _groupOf.TryGetValue(id, out GroupView? holder) ? holder : held.Group;
            if (group is not null && group.Generation == _generation)
            {
                if (held.OnTabs)
                {
                    group.FocusTab();
                }
                else
                {
                    group.FocusContent();
                }

                now = focus.Focused;
                if (_tree.Nodes.IsAlive(now) && focus.CanFocus(now) && IsWithin(now, group.Node))
                {
                    return;
                }
            }

            foreach (DockNodeView part in (DockNodeView[])[.. _recent, .. _order])
            {
                if (TakeFocus(part))
                {
                    return;
                }
            }
        }

        // Where the focus was: its node, the panel whose tab or content that was, its group, and whether it was slid out or on the tabs.
        private sealed class Held(NodeHandle node, string? panel, GroupView? group, bool slid, bool onTabs)
        {
            public NodeHandle Node { get; } = node;

            public string? Panel { get; } = panel;

            public GroupView? Group { get; } = group;

            public bool Slid { get; } = slid;

            public bool OnTabs { get; } = onTabs;
        }
    }
}
