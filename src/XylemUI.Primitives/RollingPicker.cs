using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The date picker and the time picker, whose popups hold rolling columns (design §13.1, "The date and time group", "DatePicker と
/// TimePicker").
/// </content>
public static partial class Primitive
{
    // The rows Up and Down, and PageUp and PageDown, move a column (Avalonia's DateTimePickerPanel.cs lines 365 to 387 at 12.1.4).
    private const int PickerPage = 4;

    // The least wheel delta that is a notch: one line of Windows' setting (design §3.4.1); a touchpad gives less, which adds up.
    private const float WheelNotch = 100f / 3;

    /// <summary>
    /// Makes a date picker (design §13.1, "The date and time group", "DatePicker と TimePicker"): a field that shows the day, the
    /// month, and the year in the locale's order, each in its own text, and opens a popup of rolling columns below it. The day and
    /// the month columns loop; the year column holds the years from <see cref="DatePickerOptions.Min"/> to
    /// <see cref="DatePickerOptions.Max"/> and stops at its ends. A press on the field, Enter, Space, Alt+Down, and F4 open the
    /// popup with the value's rows (today's without one) in the middle and the focus on the first column. In a column, Up and Down
    /// move one row and PageUp and PageDown four, the wheel one row a notch, a press on a row brings it to the middle, and a drag
    /// comes to rest on a row; Left and Right move between the columns. The row in the middle is the column's value. Enter and the
    /// confirm button write the date and close the popup; the button is disabled while the columns make no date in the range.
    /// The cancel button, Esc, a press outside, and the focus leaving close it with the value kept. The picker has no look of its
    /// own.
    /// </summary>
    /// <param name="value">The date chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The range, the columns, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The options' <see cref="DatePickerOptions.Min"/> is after their
    /// <see cref="DatePickerOptions.Max"/>, or they show no column.</exception>
    public static Element DatePicker(Signal<DateOnly?> value, DatePickerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(DatePicker));
        return new RollingDatePicker(value, options ?? new DatePickerOptions()).Build();
    }

    /// <summary>
    /// Makes a time picker (design §13.1, "The date and time group", "DatePicker と TimePicker", "TimePicker"): a segmented field of
    /// the time, typed as a <see cref="DateTimeField"/> is, that also opens a popup of rolling columns below it, in the order of the
    /// locale's <c>jm</c> or <c>jms</c>. The hour, the minute, and the second columns loop; the day period column does not. The
    /// minute column holds the multiples of <see cref="TimePickerOptions.MinuteIncrement"/>. Alt+Down, F4, and the button at the
    /// field's end, which takes no focus, read the field and open the popup with the value's rows (the window clock's time without one) in the middle. The columns' keys, the buttons, and
    /// the closing are a <see cref="DatePicker"/>'s; the confirm button is always enabled. The picker has no look of its own.
    /// </summary>
    /// <param name="value">The time chosen, <see langword="null"/> for none, written both ways.</param>
    /// <param name="options">The minutes, the seconds, the hours, and the looks; the defaults when <see langword="null"/>.</param>
    /// <returns>The picker.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element TimePicker(Signal<TimeOnly?> value, TimePickerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(TimePicker));
        return new RollingTimePicker(value, options ?? new TimePickerOptions()).Build();
    }

    // What a date picker and a time picker share: the popup of columns, its buttons, and its keys.
    private abstract class RollingPickerState
    {
        // The widest item of each column that takes its width from its rows, kept from one opening to the next.
        private readonly List<WidestItem> _widest = [];

        private readonly Signal<bool> _open = Signal.Create(false);
        private PopupBlock _block = null!;
        private PickerColumn[] _columns = [];
        private NodeHandle _popupRoot;
        private NodeHandle _confirm;
        private NodeHandle _cancel;
        private NodeHandle _field;

        protected UiTree Tree { get; private set; } = null!;

        protected IReadOnlySignal<LocaleData> Locale { get; private set; } = null!;

        protected IReadOnlySignal<PrimitiveStrings> Strings { get; private set; } = null!;

        protected Signal<bool> IsOpenSignal => _open;

        protected bool IsOpen => _block.Popup is { Closing: false };

        protected abstract Func<Element, bool, Element>? Item { get; }

        protected abstract Func<PickerButton, Element, Element>? ButtonLook { get; }

        protected abstract Func<Element, Element>? Panel { get; }

        protected abstract ShowMotion? Motion { get; }

        // A theme's look beyond the public ones (design §13.1, "テーマの PR で決めた細部（DatePicker と TimePicker）").
        protected abstract PickerLook? Look { get; }

        // The columns, in their order, from the value or the window clock's now.
        protected abstract PickerColumn[] MakeColumns(LocaleData locale, PrimitiveStrings strings);

        // The popup's name, which assistive technology reads when it opens.
        protected abstract string OpeningName(PrimitiveStrings strings);

        // Whether the columns make a value the picker takes.
        protected abstract bool CanConfirm(PickerColumn[] columns);

        // Writes the columns' value.
        protected abstract void Write(PickerColumn[] columns);

        protected void Start(UiTree tree)
        {
            Tree = tree;
            Locale = Localization.Data.Use();
            Strings = PrimitiveStrings.Use();
        }

        // The popup, placed below the field it opens from.
        protected void MakeBlock(NodeHandle anchor)
        {
            _field = anchor;
            _block = PopupBlock.Create(
                Tree,
                anchor,
                _open,
                Popup,
                new PopupOptions
                {
                    Placement = PopupPlacement.Below,
                    ConsumeOutsidePress = true,
                    Motion = Motion,
                },
                _ => FocusColumn(0)
            );
        }

        // The widest item found for a column at an opening before, or none when its texts or their font are not the same.
        internal int WidestOf(int column, string[] labels, in TextStyleKey style) =>
            column < _widest.Count
            && _widest[column] is { Labels: { } known } kept
            && kept.FontChanges == Tree.FontChanges
            && TextStyleKey.Same(kept.Style, style)
            && known.AsSpan().SequenceEqual(labels)
                ? kept.Item
                : -1;

        internal void KeepWidest(int column, string[] labels, in TextStyleKey style, int item)
        {
            while (_widest.Count <= column)
            {
                _widest.Add(default);
            }

            _widest[column] = new WidestItem(labels, style, Tree.FontChanges, item);
        }

        protected void OpenPopup() => _open.Set(true);

        protected void Close() => _block.Dismiss();

        protected void Toggle()
        {
            if (IsOpen)
            {
                Close();
            }
            else
            {
                Expand();
            }
        }

        // Opens the popup: what each picker does first, then the popup.
        protected abstract void Expand();

        protected static T Untracked<T>(IReadOnlySignal<T> signal)
        {
            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                return signal.Get();
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        // The confirm button, Enter in a column: the value is written, and the popup closes and gives the focus back to the field.
        internal void Confirm()
        {
            if (!CanConfirm(_columns))
            {
                return;
            }

            Close();
            Write(_columns);
        }

        // Left and Right: the column before or after, stopping at the ends.
        internal void MoveColumn(PickerColumn from, int step) => FocusColumn(Array.IndexOf(_columns, from) + step);

        // The popup: the columns over the buttons, in the app's panel, a group without a name. Narrator goes on
        // through a dialog's rows by itself and does not read a group's name, so the popup's name is the first column's (Issue #1934).
        private Element Popup()
        {
            LocaleData locale = Untracked(Locale);
            PrimitiveStrings strings = Untracked(Strings);
            _columns = MakeColumns(locale, strings);
            var columns = new Element[_columns.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                columns[i] = _columns[i].Build(this, i, Look, Item, i == 0 ? OpeningName(strings) : null);
            }

            Element confirm = PopupButton(PickerButton.Confirm, strings.OkButtonLabel, Confirm);
            _confirm = confirm.Node;
            Element cancel = PopupButton(PickerButton.Cancel, strings.CancelButtonLabel, Close);
            _cancel = cancel.Node;
            Element content = Column(Row(columns), Row(confirm, cancel));
            Element panel = Box(Panel?.Invoke(content) ?? content);
            _popupRoot = panel.Node;
            Tree.SetPartAccessibility(_popupRoot, new AccessibilityInfo { Role = SemanticsRole.Group });

            // The confirm button follows the columns' values (design §13.1, "使える範囲").
            PickerColumn[] made = _columns;
            _ = Effect.Create(() =>
            {
                foreach (PickerColumn column in made)
                {
                    _ = column.Selected.Get();
                }

                Tree.SetDisabled(_confirm, !CanConfirm(made));
            });
            return panel
                .PartKeyContext(PrimitiveKeyBindings.PickerPopupContext)
                .OnActionsOf<SelectAction>(PopupAction)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, PopupFocusOut);
        }

        // A button of the popup: its text, or a theme's content in its place, whose words then name the button.
        private Element PopupButton(PickerButton kind, string label, Action press)
        {
            Element text = Look?.ButtonContent is { } content ? content(kind) : Elements.Text(label);
            Element button = (ButtonLook?.Invoke(kind, text) ?? Box(text)).Focusable().OnClick(press);
            Tree.SetPartAccessibility(
                button.Node,
                Look?.ButtonContent is null ? Roles.Button : new AccessibilityInfo { Role = SemanticsRole.Button, Name = label }
            );
            return WithButtonKeys(button, acceptsEnter: true);
        }

        private void FocusColumn(int index)
        {
            if (index >= 0 && index < _columns.Length)
            {
                _ = Tree.WindowOfPart(_field).Focus.Focus(_columns[index].Node);
            }
        }

        // The keys of the popup, as a calendar date picker's: Alt+Up, Alt+Down, and F4 close it; Tab moves through it (the columns,
        // the confirm button, the cancel button), and past its last stop or before its first it closes, the focus going on from the
        // field (design §13.1, PR #1003's question 25).
        private void PopupAction(in ActionEvent<SelectAction> e)
        {
            switch (e.Action.Step)
            {
                case SelectStep.Toggle:
                    Close();
                    break;
                case SelectStep.CloseAndFocusNext:
                    if (Tree.WindowOfPart(_field).Focus.Focused == _cancel)
                    {
                        // The popup gives the focus back to the field, where it was, and Tab goes on from there.
                        Close();
                        _ = Tree.WindowOfPart(_field).Actions.Dispatch(Tree.WindowOfPart(_field).Focus.KeyTarget, new FocusActions.Next());
                    }
                    else
                    {
                        _ = Tree.WindowOfPart(_field).Focus.MoveInTabOrder(backward: false);
                    }

                    break;
                case SelectStep.CloseAndFocusPrevious:
                    if (_columns.Length > 0 && Tree.WindowOfPart(_field).Focus.Focused == _columns[0].Node)
                    {
                        Close();
                    }
                    else
                    {
                        _ = Tree.WindowOfPart(_field).Focus.MoveInTabOrder(backward: true);
                    }

                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // The focus moved out of the popup and the field closes the popup (design §13.1, "開閉").
        private void PopupFocusOut(in FocusEvent e)
        {
            NodeHandle focused = Tree.WindowOfPart(_field).Focus.Focused;
            if (IsOpen && !focused.IsNone && !Within(focused, _popupRoot) && !InField(focused))
            {
                Close();
            }
        }

        // Whether a node is the field or in it.
        protected bool InField(NodeHandle node) => Within(node, _field);

        protected bool Within(NodeHandle node, NodeHandle ancestor)
        {
            for (NodeHandle at = node; !at.IsNone && Tree.Nodes.IsAlive(at); at = Tree.Nodes.GetRef(at).Parent)
            {
                if (at == ancestor)
                {
                    return true;
                }
            }

            return false;
        }
    }

    // A rolling column (design §13.1, "列"): a list box of its items' rows in a virtualized list that loops or, with room at both
    // ends, does not, whose row in the middle is its value. The rows that show and one on either side are made, and take other items
    // as the column turns (design §3.4, "行を使い回す列"). Each row holds the item's two looks, the chosen one over the other, and
    // shows one; the two accessibility objects of each item are made once, so a scroll that changes the value allocates nothing.
    // The row at the middle position alone is selected and shows the chosen look, though a column of few items shows the same item
    // in more rows, as WinUI's looping selector marks the row at its midpoint (LoopingSelector_Partial.cpp lines 1995 to 2008 at
    // 3f2cbed9; the owner's answer to the review of PR #1296, point B1).
    private sealed class PickerColumn
    {
        private readonly PickerPart _part;
        private readonly string _name;
        private readonly string[] _labels;
        private readonly bool _loop;
        private readonly int _start;
        private readonly Signal<int> _selected;

        // The selected row, which assistive technology reads while the column has the focus: when it comes and when the column turns,
        // as WinUI's looping selector gives its selected item the automation focus (LoopingSelector_Partial.cpp lines 2359 to 2371 and
        // LoopingSelectorItemAutomationPeer_Partial.cpp lines 241 to 268 at 3f2cbed9).
        private readonly Signal<Element> _active = Signal.Create(default(Element));
        private readonly AccessibilityInfo[] _plain;
        private readonly AccessibilityInfo[] _chosen;
        private readonly List<PickerRow> _ring = [];
        private readonly VirtualListState _list = new();
        private RollingPickerState _owner = null!;
        private Func<Element, bool, Element>? _item;
        private Func<PickerPart, Element, bool, Element>? _partItem;
        private UiTree _tree = null!;

        // The column's place among the columns, and whether its width was set or is the theme's.
        private int _index;
        private bool _wide;

        // The position in the middle, the row that shows the chosen look, and the wheel's delta that has not made a row yet.
        private int _middle;
        private PickerRow? _shown;
        private float _wheel;

        public PickerColumn(PickerPart part, string name, string[] labels, bool loop, int start)
        {
            _part = part;
            _name = name;
            _labels = labels;
            _loop = loop;
            _start = Math.Clamp(start, 0, labels.Length - 1);
            _middle = loop ? (LoopBlock.Cycles / 2 * labels.Length) + _start : _start;
            _selected = Signal.Create(_start);
            _plain = new AccessibilityInfo[labels.Length];
            _chosen = new AccessibilityInfo[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                // The place is that of one cycle, not of the positions the loop repeats (PR #1003's question 26); the count is the
                // column's (Build).
                _plain[i] = new AccessibilityInfo
                {
                    Role = SemanticsRole.ListBoxItem,
                    Name = labels[i],
                    States = SemanticsStates.Selectable,
                    PositionInSet = i + 1,
                };
                _chosen[i] = _plain[i] with { States = SemanticsStates.Selectable | SemanticsStates.Selected };
            }
        }

        public NodeHandle Node { get; private set; }

        // The item in the middle.
        public Signal<int> Selected => _selected;

        public int Value => _selected.Peek();

        public Element Build(RollingPickerState owner, int index, PickerLook? look, Func<Element, bool, Element>? item, string? opening)
        {
            (_owner, _item, _partItem, _index, _wide) = (owner, item, look?.Item, index, look is not null);
            var items = new int[_labels.Length];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = i;
            }

            Element box = Box().Overflow(Overflow.Visible, Overflow.Scroll);
            _tree = box.Tree!;
            Node = box.Node;
            _ = box.VirtualFor<int, int>(
                Signal.Create<IReadOnlyList<int>>(items),
                static i => i,
                MakeRow,
                _list,
                new VirtualOptions
                {
                    Loop = _loop,
                    ViewportRows = look?.Rows ?? 7,
                    RowsReused = RowsPlaced,
                }
            );
            look?.Column?.Invoke(_part, index, box);
            _list.ScrollToIndex(_middle, ScrollAlign.Center);

            // The count of one cycle goes on the column, which assistive technology reads as each row's count (design §4.4.1,
            // "数は入れ物に"): with none, the column's node holds the list's count, every position the loop repeats.
            var info = new AccessibilityInfo
            {
                Role = SemanticsRole.ListBox,
                Name = _name,
                SizeOfSet = _labels.Length,
            };
            _tree.SetPartAccessibility(Node, opening is null ? info : info with { Name = $"{opening} {_name}" });
            if (opening is not null)
            {
                // The popup's name is read with the focus that opens it, and not again when the focus comes back to the column. An
                // announcement before the focus was lost when the press also brought the window to the front (Narrator, Issue #1934).
                _ = box.On(FocusEventKind.FocusOut, EventPhase.Bubble, (in FocusEvent _) => _tree.SetPartAccessibility(Node, info));
            }

            // The row in the middle is the value; the chosen look follows it.
            _ = Effect.Create(() =>
            {
                Vector2 offset = _list.Scroll.Offset.Get();
                Size viewport = _list.Scroll.Viewport.Get();
                if (viewport.Height > 0 && _list.Host is { FixedExtent: > 0 } && Middle(offset, viewport) is int middle and >= 0)
                {
                    _selected.Set(_loop ? middle % _labels.Length : middle);
                    _middle = middle;
                    Show();
                }
            });
            return box.Focusable()
                .ActiveDescendant(_active)
                .PartKeyContext(PrimitiveKeyBindings.PickerColumnContext)
                .OnActionsOf<MenuAction>(MenuAct)
                .OnActionsOf<SelectAction>(PageAct)
                .OnActionsOf<MenuBarAction>(ColumnAct)
                .On(PointerEventKind.Wheel, EventPhase.Bubble, Wheel);
        }

        private int Middle(Vector2 offset, Size viewport) => _list.IndexAt(offset.Y + (viewport.Height / 2));

        // A row: its item's two looks, of which one shows; a press on the row, its whole width, brings it to the middle. The row takes
        // other items: its texts and its accessibility follow the item's signal.
        private Element MakeRow(IReadOnlySignal<int> value)
        {
            int item = value.Get();
            Element plainText = Elements.Text(_labels[item]);
            Element chosenText = Elements.Text(_labels[item]);
            Element plain = Look(plainText, false);
            Element chosen = Look(chosenText, true);
            _tree.SetStyle(
                chosen.Node,
                _tree.WrittenStyleOf(chosen.Node) with
                {
                    Position = Position.Absolute,
                    Inset = new EdgeInsets<LengthPercentageAuto>(
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Px(0),
                        LengthPercentageAuto.Px(0)
                    ),
                }
            );
            Element row = Row(plain, chosen);
            NodeHandle node = row.Node;
            _ = row.OnClick(() => Press(node));
            var made = new PickerRow
            {
                Node = node,
                PlainText = plainText.Node,
                ChosenText = chosenText.Node,
                Plain = plain.Node,
                Chosen = chosen.Node,
                Item = item,
            };
            _ring.Add(made);
            Mark(made, false);
            _ = Effect.Create(() => Take(made, value.Get()));
            return row;
        }

        // A row takes another item; a press on it was on the item it showed, and makes no click. The row gets a new node of the
        // accessibility tree, as WinUI's peers stand for one item each (LoopingSelectorAutomationPeer_Partial.cpp lines 135 to 180 at
        // 3f2cbed9): Narrator read a row it knew, whose name had changed, before the chosen one (Issue #1934; design §3.4).
        private void Take(PickerRow row, int item)
        {
            if (item == row.Item || !_tree.Nodes.IsAlive(row.Node))
            {
                return;
            }

            row.Item = item;
            _tree.SetText(row.PlainText, _labels[item]);
            Mark(row, row == _shown);
            _tree.RenewAccessibility(row.Node);
            _tree.WindowOfPart(Node).ForgetPress?.Invoke(row.Node);
        }

        // The list placed its rows: a jump's row in the middle is made only then.
        private void RowsPlaced()
        {
            if (!_wide)
            {
                _wide = true;
                TakeWidth();
            }

            Show();
        }

        // A column whose width no theme gives is as wide as its widest item, also one that does not show: the rows that show would
        // change the width as the column turns. The items' texts are measured in a row made, in its plain look, which alone
        // gives a row its width (the chosen one lies over it), and the widest item is kept for the next opening, which measures that
        // one alone.
        private void TakeWidth()
        {
            if (_ring.Count == 0 || _tree.Nodes.GetRef(_ring[0].PlainText).Text is not { } text)
            {
                return;
            }

            PickerRow row = _ring[0];
            float width = 0;
            int widest = _owner.WidestOf(_index, _labels, text.Style);
            if (widest >= 0)
            {
                _tree.SetText(row.PlainText, _labels[widest]);
                width = LayoutEngine.MaxContentWidth(_tree, row.Node);
            }
            else
            {
                for (int i = 0; i < _labels.Length; i++)
                {
                    _tree.SetText(row.PlainText, _labels[i]);
                    float w = LayoutEngine.MaxContentWidth(_tree, row.Node);
                    if (w > width || i == 0)
                    {
                        (width, widest) = (w, i);
                    }
                }

                _owner.KeepWidest(_index, _labels, text.Style, widest);
            }

            _tree.SetText(row.PlainText, _labels[row.Item]);
            _tree.SetStyle(Node, _tree.WrittenStyleOf(Node) with { Width = Length.Px(width) });
        }

        // The chosen look moves to the row at the middle position. A position the column jumped to has no row until the list placed
        // its rows (RowsPlaced).
        private void Show()
        {
            NodeHandle node = _list.Host?.RowOf(_middle) ?? default;
            if (node.IsNone || node == _shown?.Node)
            {
                return;
            }

            foreach (PickerRow row in _ring)
            {
                if (row.Node == node)
                {
                    PickerRow? before = _shown;
                    _shown = row;
                    if (before is not null)
                    {
                        Mark(before, false);
                    }

                    Mark(row, true);
                    _active.Set(new Element(_tree, node));
                    return;
                }
            }
        }

        private void Mark(PickerRow row, bool chosen)
        {
            if (!_tree.Nodes.IsAlive(row.Node))
            {
                return;
            }

            // The chosen look takes its text only when it shows: a jump then shapes one text for each row, not two.
            if (chosen)
            {
                _tree.SetText(row.ChosenText, _labels[row.Item]);
            }

            _tree.SetVisibility(row.Plain, chosen ? Visibility.Hidden : Visibility.Visible);
            _tree.SetVisibility(row.Chosen, chosen ? Visibility.Visible : Visibility.Hidden);
            _tree.SetPartAccessibility(row.Node, chosen ? _chosen[row.Item] : _plain[row.Item]);
        }

        // A row's look: the app's around the theme's, or either alone.
        private Element Look(Element text, bool chosen)
        {
            Element themed = _partItem?.Invoke(_part, text, chosen) ?? text;
            return _item?.Invoke(themed, chosen) ?? (_partItem is null ? Box(themed) : themed);
        }

        private void Press(NodeHandle row)
        {
            if (_list.Host is { } host && host.IndexOf(row, out int index))
            {
                _list.ScrollToIndex(index, ScrollAlign.Center);
            }
        }

        // Moves the middle by rows; a column that does not loop stops at its ends.
        private void Step(int rows)
        {
            Size viewport = _list.Scroll.ViewportValue;
            if (viewport.Height <= 0 || _list.Host is not { FixedExtent: > 0 } host)
            {
                return;
            }

            int middle = Middle(_list.Scroll.OffsetValue, viewport);
            int target = Math.Clamp(middle + rows, 0, host.Count - 1);
            _list.ScrollToIndex(target, ScrollAlign.Center);
        }

        // Home and End: the first and the last item, in the copy of the items the middle is in for a column that loops (as WinUI's
        // looping selector, LoopingSelector_Partial.cpp lines 637 to 656 at 3f2cbed; Issue #1002, the answer to P7).
        private void ToEnd(bool last)
        {
            Size viewport = _list.Scroll.ViewportValue;
            if (viewport.Height <= 0 || _list.Host is not { FixedExtent: > 0 })
            {
                return;
            }

            int middle = Middle(_list.Scroll.OffsetValue, viewport);
            int first = middle - (middle % _labels.Length);
            _list.ScrollToIndex(last ? first + _labels.Length - 1 : first, ScrollAlign.Center);
        }

        private void MenuAct(in ActionEvent<MenuAction> e)
        {
            switch (e.Action.Step)
            {
                case MenuStep.SelectPrevious:
                    Step(-1);
                    break;
                case MenuStep.SelectNext:
                    Step(1);
                    break;
                case MenuStep.SelectFirst:
                    ToEnd(last: false);
                    break;
                case MenuStep.SelectLast:
                    ToEnd(last: true);
                    break;
                case MenuStep.Confirm:
                    _owner.Confirm();
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        private void PageAct(in ActionEvent<SelectAction> e)
        {
            switch (e.Action.Step)
            {
                case SelectStep.PageUp:
                    Step(-PickerPage);
                    break;
                case SelectStep.PageDown:
                    Step(PickerPage);
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        private void ColumnAct(in ActionEvent<MenuBarAction> e)
        {
            switch (e.Action.Step)
            {
                case MenuBarStep.Previous:
                    _owner.MoveColumn(this, -1);
                    break;
                case MenuBarStep.Next:
                    _owner.MoveColumn(this, 1);
                    break;
                default:
                    e.Propagate();
                    break;
            }
        }

        // The wheel moves one row a notch (Issue #1002, PR 4's question 5); a touchpad's smaller deltas add up to a row's length.
        private void Wheel(in PointerEvent e)
        {
            float delta = e.WheelDelta.Y;
            if (delta == 0)
            {
                return;
            }

            e.StopPropagation();
            if (MathF.Abs(delta) >= WheelNotch)
            {
                _wheel = 0;
                Step(Math.Sign(delta));
                return;
            }

            float extent = _list.Host?.FixedExtent ?? 0;
            if (extent <= 0)
            {
                return;
            }

            _wheel += delta;
            while (MathF.Abs(_wheel) >= extent)
            {
                int sign = Math.Sign(_wheel);
                Step(sign);
                _wheel -= sign * extent;
            }
        }
    }

    // The nodes of a row: the row, its two looks, and their texts; and the item it shows now.
    private sealed class PickerRow
    {
        public required NodeHandle Node { get; init; }

        public required NodeHandle PlainText { get; init; }

        public required NodeHandle ChosenText { get; init; }

        public required NodeHandle Plain { get; init; }

        public required NodeHandle Chosen { get; init; }

        public required int Item { get; set; }
    }

    // A column's widest item, with what it was measured from: the items' texts, their style, and the app's fonts.
    private readonly struct WidestItem(string[] labels, TextStyleKey style, int fontChanges, int item)
    {
        public string[]? Labels { get; } = labels;

        public TextStyleKey Style { get; } = style;

        public int FontChanges { get; } = fontChanges;

        public int Item { get; } = item;
    }
}
