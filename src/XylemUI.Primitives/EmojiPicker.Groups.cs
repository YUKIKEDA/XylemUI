using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The emoji picker's row of buttons that go to the groups (design §13.1, "絵文字の選択").
/// </content>
public static partial class Primitive
{
    private sealed partial class EmojiPickerState
    {
        // The emoji on the button of the ones picked before, which is no group of the table's: a clock.
        private const string RecentMark = "\U0001F552";

        // The bits of the table's groups in _present.
        private const int AllGroups = ((1 << (EmojiTable.GroupCount + 1)) - 1) & ~1;

        // The groups that have an item now, a bit for each: bit 0 for the ones picked before, then the table's groups.
        // While the list is not whole and nothing is typed, every group of the table counts.
        private readonly Signal<int> _present = Signal.Create(0);

        // The button that has the focus, by its place in the row; -1 for none.
        private readonly Signal<int> _focused = Signal.Create(-1);
        private readonly NodeHandle[] _buttons = new NodeHandle[EmojiTable.GroupCount + 1];

        // The group a button went to last, which is the current one where the grid ends before its heading reaches the top.
        private readonly Signal<int> _asked = Signal.Create(RecentGroup);
        private GroupedListBoxState<int, int, int> _grid = null!;

        // The group whose button was pressed while the list was not whole.
        private int? _waiting;

        // The toolbar under the grid: a button for each group, which the arrows, Home, and End walk, and Tab stops at once. A press,
        // Enter, or Space goes to the group and keeps the focus where it is; the next focus on the grid lands on the group's first
        // emoji. A group with no item now has a disabled button.
        private Element GroupRow()
        {
            Computed<int> current = Computed.Create(CurrentGroup);
            var buttons = new Element[_buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i] = GroupButton(i, current);
                _buttons[i] = buttons[i].Node;
            }

            Element row = Row(buttons).JustifyContent(JustifyContent.SpaceBetween);
            _tree.SetPartAccessibility(row.Node, Roles.HorizontalToolbar);
            _ = Effect.Create(() => ShowGroupStop(current.Get(), _focused.Get(), _present.Get()));
            return row.PartKeyContext(PrimitiveKeyBindings.CommandBarContext)
                .OnActionsOf<CommandBarAction>(Walk)
                .On(KeyEventKind.Down, EventPhase.Bubble, WalkToEnd);
        }

        private Element GroupButton(int place, Computed<int> current)
        {
            int group = place - 1;
            Computed<bool> isCurrent = Computed.Create(() => current.Get() == group);
            Element content = _dress?.GroupIcon?.Invoke(group, isCurrent)
                ?? Elements.Text(group == RecentGroup ? RecentMark : EmojiTable.FirstOf(group));
            _tree.SetPartAccessibility(content.Node, Roles.Excluded);
            Element button = Row(content).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
            NodeHandle node = button.Node;
            _ = button
                .Disabled(Computed.Create(() => (_present.Get() & (1 << place)) == 0))
                .OnClick(() => GoTo(group))
                .Focusable()
                .KeepsFocusOnPress()
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent _) => _focused.Set(place))
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) =>
                {
                    if (_focused.Peek() == place)
                    {
                        _focused.Set(-1);
                    }
                });
            _ = Effect.Create(() =>
            {
                bool on = isCurrent.Get();
                _tree.SetPseudoState(node, PseudoState.Checked, on);
                _tree.SetPartAccessibility(
                    node,
                    Roles.Button with
                    {
                        Name = GroupName(group),
                        Current = on ? SemanticsCurrent.True : SemanticsCurrent.None,
                    }
                );
            });
            _ = WithButtonKeys(button, acceptsEnter: true);
            return _dress?.GroupButton?.Invoke(button, () => GroupName(group)) ?? button;
        }

        private string GroupName(int group) =>
            group == RecentGroup ? _strings.Get().EmojiPickerRecentLabel : _strings.Get().EmojiNames.GroupNameOf(group);

        // The group at the top of the grid. At the grid's end the last groups cannot reach the top: there it is the one gone to last,
        // while its heading shows.
        private int CurrentGroup()
        {
            IReadOnlyList<int> shown = _shown.Get();
            IndexRange rows = _grid.List.VisibleRange.Get();
            if (shown.Count == 0 || rows.Count == 0)
            {
                return shown.Count == 0 ? RecentGroup : GroupOfItem(shown[0]);
            }

            ScrollState scroll = _grid.List.Scroll;
            int asked = _asked.Get();
            bool atEnd = scroll.Offset.Get().Y >= scroll.MaxOffset.Get().Y;
            return atEnd && _grid.HeaderRowOf(asked) >= rows.Start && _grid.HeaderRowOf(asked) < rows.End ? asked : _grid.GroupOfRow(rows.Start);
        }

        private void GoTo(int group)
        {
            _waiting = _listed.Peek() < EmojiTable.Count ? group : null;
            _asked.Set(group);
            _grid.GoTo(group);
        }

        // Tab stops at the button that has the focus, else at the current group's, else at the first that can take the focus.
        private void ShowGroupStop(int current, int focused, int present)
        {
            int stop = focused >= 0 ? focused : current + 1;
            if ((present & (1 << stop)) == 0)
            {
                stop = present == 0 ? -1 : System.Numerics.BitOperations.TrailingZeroCount(present);
            }

            for (int i = 0; i < _buttons.Length; i++)
            {
                _tree.SetTabStop(_buttons[i], i == stop);
            }
        }

        private void Walk(in ActionEvent<CommandBarAction> e) => FocusFrom(_focused.Peek(), e.Action.Forward ? 1 : -1);

        // Home and End, which a toolbar may take (APG's toolbar pattern).
        private void WalkToEnd(in KeyEvent e)
        {
            if (e.Modifiers == KeyModifiers.None && e.Key is Key.Home or Key.End)
            {
                e.StopPropagation();
                FocusFrom(e.Key == Key.Home ? -1 : _buttons.Length, e.Key == Key.Home ? 1 : -1);
            }
        }

        // Focuses the next button that can take the focus after a place, round the ends.
        private void FocusFrom(int place, int by)
        {
            int count = _buttons.Length;
            for (int step = 1; step <= count; step++)
            {
                NodeHandle next = _buttons[(((place + (by * step)) % count) + count) % count];
                if (_tree.WindowOfPart(next).Focus.CanFocus(next))
                {
                    _ = _tree.WindowOfPart(next).Focus.Focus(next);
                    return;
                }
            }
        }
    }
}
