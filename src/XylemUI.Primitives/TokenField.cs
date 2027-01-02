using System.Buffers;
using System.Text;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The token field (design §13.1, "文字の入力の組", "`@` の欄とトークンの欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a token field (design §13.1, "文字の入力の組", "`@` の欄とトークンの欄"): a row of chips, one for each value in the order
    /// they were added, before a text field of one line with a candidate list that opens as the user types and filters by
    /// <see cref="TokenFieldOptions{T}.Filter"/>. The chips wrap, and the text takes the room left on their last line, at least 24
    /// wide, or a line of its own below them. Enter while the list shows candidates makes a chip of the selected one, empties the
    /// text, and closes the list; Enter while it does not makes a chip with <see cref="TokenFieldOptions{T}.FromText"/>, and with no
    /// value made goes on to the field's submit. <see cref="TokenFieldOptions{T}.Separators"/> split the text typed or pasted into
    /// chips the same way. An edit that makes a chip, by Enter, a candidate, or a separator, forgets the undo. A value already in the
    /// list is not added again. Backspace or Left at the start of the text, with no selection, moves the focus to the last chip; on a
    /// chip, the arrows move among the chips, stopping at the first, Right from the last goes back to the text, and Backspace or
    /// Delete removes the chip, the focus going to the next chip, the previous chip, or the text, the first there is. The chips are
    /// one tab stop. A press on a chip's remove button removes it; the button takes no
    /// focus. To assistive technology the field is a combo box the user types in, and the chips a list box of selected items named
    /// by <see cref="TokenFieldOptions{T}.NameOf"/>; the remove buttons are left out. It has no look of its own.
    /// </summary>
    /// <typeparam name="T">The type of a value and a candidate.</typeparam>
    /// <param name="values">The values, written both ways: the field writes a new list when it adds or removes one.</param>
    /// <param name="items">The candidates.</param>
    /// <param name="item">Makes the look of a candidate's row, and of a chip's value by default, from its signal.</param>
    /// <param name="textOf">The text of a candidate, which the field's text does not take: a chosen candidate empties the text.</param>
    /// <param name="options">The chips' names, the separators, the values made from text, and the list's filter, place, and look.</param>
    /// <returns>The token field: the row of the chips and the text field.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element TokenField<T>(
        Signal<IReadOnlyList<T>> values,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        Func<T, string> textOf,
        TokenFieldOptions<T> options
    )
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(textOf);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.NameOf, nameof(options));
        RequireScope(nameof(TokenField));
        return new TokenFieldState<T>(values, items, item, options).Build();
    }

    // The key of a chip: its value, so that a chip keeps its node, and the focus, while the values around it change. A struct, so
    // that a value of any type, null included, is a key.
    private readonly struct ChipKey<T>(T value) : IEquatable<ChipKey<T>>
    {
        private readonly T _value = value;

        public bool Equals(ChipKey<T> other) => EqualityComparer<T>.Default.Equals(_value, other._value);

        public override bool Equals(object? obj) => obj is ChipKey<T> other && Equals(other);

        public override int GetHashCode() => _value is null ? 0 : EqualityComparer<T>.Default.GetHashCode(_value);
    }

    // One token field: its chips, its text field, and its candidate list.
    private sealed class TokenFieldState<T>(
        Signal<IReadOnlyList<T>> values,
        IReadOnlySignal<IReadOnlyList<T>> items,
        Func<IReadOnlySignal<T>, Element> item,
        TokenFieldOptions<T> options
    )
    {
        private static readonly TextActions.DeleteBackward DeleteBackward = new();
        private static readonly TextActions.MoveLeft MoveLeft = new();
        private static readonly TextActions.Submit Submit = new();

        // The chips lie in a row that wraps, and so does the row of the chips and the text, as in Fluent's tag picker
        // (useTagPickerGroupStyles.styles.ts, line 19; useTagPickerControlStyles.styles.ts, line 35).
        private static readonly LayoutAlgorithm.Flex WrappedRow = new(new FlexProps { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap });

        private readonly Signal<string> _text = Signal.Create(string.Empty);
        private readonly TextEditing _editing = new();

        // The chip focused last, where Tab stops in the row of chips (Fluent's memorizeCurrent, useTagPickerGroup.ts, line 37).
        private readonly Signal<NodeHandle> _lastFocused = Signal.Create(default(NodeHandle));
        private readonly FieldLabelText? _label = FieldContext.Current.Use() is { } field ? new FieldLabelText(field) : null;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private SearchValues<char>? _separators;
        private UiTree _tree = null!;
        private NodeHandle _chips;
        private string _listName = string.Empty;
        private NodeHandle _field;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            if (options.FromText is not null && options.Separators.Count > 0)
            {
                var chars = new char[options.Separators.Count];
                for (int i = 0; i < chars.Length; i++)
                {
                    chars[i] = options.Separators[i];
                }

                _separators = SearchValues.Create(chars);
            }

            var settings = new TextFieldOptions
            {
                Placeholder = options.Placeholder,
                Editing = _editing,
                KeyContext = PrimitiveKeyBindings.TokenFieldContext,
                FieldMade = Made,
                Leading = Chips,
                Formatters = _separators is null ? null : [new TextFormatter(Split)],
                Dress = Wrap,
            };
            Element frame = TextField(_text, settings);
            return frame.CandidateList(
                items,
                item,
                Choose,
                new CandidateListOptions<T>(_editing)
                {
                    Filter = options.Filter,
                    Placement = options.Placement,
                    MaxDropDownHeight = options.MaxDropDownHeight,
                    Panel = options.Panel,
                    ScrollBars = options.ScrollBars,
                }
            );
        }

        // The text takes the room the chips leave on their last line, at least 24 wide, and goes to a line of its own below them
        // when less is left; its width does not follow what it holds, so that a keystroke leaves the chips where they are (Fluent's
        // tag picker input: width 0, minWidth 24px, flexGrow 1, useTagPickerInputStyles.styles.ts, lines 31 to 37). It is laid
        // before a theme's look, which then sets the row's gap and alignment on the row that wraps.
        private void Wrap(Element frame, Element field, Element placeholder)
        {
            _tree.SetStyle(frame.Node, _tree.WrittenStyleOf(frame.Node) with { Algorithm = WrappedRow });
            _tree.SetStyle(_field, _tree.WrittenStyleOf(_field) with { FlexBasis = Length.Px(0), MinWidth = Length.Px(24) });
            options.Dress?.Invoke(frame, field, placeholder);
        }

        private void Made(Element field)
        {
            _field = field.Node;
            _ = field.OnAction<TokenFieldActions.FocusLastChip>(FocusLastChip).OnAction<TokenFieldActions.Commit>(Commit);
        }

        // The row of chips, before the text: a list box of selected items, one tab stop, named by the strings and the field's label.
        private Element Chips()
        {
            Element row = Row();
            _tree = row.Tree!;
            _chips = row.Node;
            _tree.SetStyle(_chips, _tree.WrittenStyleOf(_chips) with { Algorithm = WrappedRow, FlexShrink = 1, MinWidth = Length.Px(0) });
            _ = row.For(values, static v => new ChipKey<T>(v), Chip)
                .PartKeyContext(PrimitiveKeyBindings.TokenChipsContext)
                .OnAction<TokenFieldActions.FocusPrevious>(Previous)
                .OnAction<TokenFieldActions.FocusNext>(Next)
                .OnAction<TokenFieldActions.Remove>(RemoveKey);
            options.ChipsDress?.Invoke(row);

            // The list's name: "Selected items" and the label of the field around it (design §13.1, "チップのキーと a11y"). The name is
            // kept, so that a chip added or removed gives the list its new count without making the name again.
            _ = Effect.Create(() =>
            {
                string selected = _strings.Get().SelectedItemsLabel;
                string? label = _label?.Text(_tree);
                _listName = label is { Length: > 0 } ? selected + " " + label : selected;
                MarkList(values.Peek().Count);
            });

            // The list's count, which AccessKit reads on the container with each chip's place (Fluent v9's tag picker group is a
            // listbox of options, useTagPickerGroup.ts line 42, whose places a browser counts).
            _ = Effect.Create(() => MarkList(values.Get().Count));

            // The chip Tab stops at: the one focused last, else the first. It runs after the row's own effect has laid the chips.
            _ = Effect.Create(() =>
            {
                _ = values.Get();
                NodeHandle last = _lastFocused.Get();
                NodeHandle first = _tree.Nodes.GetRef(_chips).FirstChild;
                bool kept = !last.IsNone && _tree.Nodes.IsAlive(last) && _tree.Nodes.GetRef(last).Parent == _chips;
                NodeHandle stop = kept ? last : first;
                for (NodeHandle chip = first; !chip.IsNone; chip = _tree.Nodes.GetRef(chip).NextSibling)
                {
                    _tree.SetTabStop(chip, chip == stop);
                }
            });
            return row;
        }

        private void MarkList(int count) =>
            _tree.SetPartAccessibility(
                _chips,
                new AccessibilityInfo
                {
                    Role = SemanticsRole.ListBox,
                    States = SemanticsStates.Multiselectable,
                    Orientation = SemanticsOrientation.Horizontal,
                    Name = _listName,
                    SizeOfSet = count,
                }
            );

        // A chip: the app's look of its value with the remove button, else a row of the value's look and the button; the node that
        // takes the focus, a selected item named by NameOf, with its place among the chips, which follows the chips added and
        // removed before it.
        private Element Chip(IReadOnlySignal<T> value, IReadOnlySignal<int> place)
        {
            Element remove = Box(options.RemoveContent?.Invoke() ?? Elements.Text("✕")).KeepsFocusOnPress().OnClick(() => RemoveAt(place.Get()));
            UiTree tree = remove.Tree!;
            tree.SetPartAccessibility(remove.Node, Roles.Excluded);
            Element chip = (options.Chip?.Invoke(value, remove) ?? Row(item(value), remove)).Focusable();
            NodeHandle node = chip.Node;
            _ = Effect.Create(() =>
                tree.SetPartAccessibility(
                    node,
                    Roles.SelectedListBoxItem with
                    {
                        Name = options.NameOf(value.Get()),
                        PositionInSet = place.Get() + 1,
                    }
                )
            );
            return chip.On(FocusEventKind.FocusIn, EventPhase.Bubble, (in FocusEvent e) =>
            {
                if (e.TargetNode == node)
                {
                    _lastFocused.Set(node);
                }
            });
        }

        // Backspace or Left in the text: to the last chip with no selection, from the start of the text, or, for Left in a text read
        // right to left, from its end, which is the side the chips are on; else the key's own action.
        private void FocusLastChip(in ActionEvent<TokenFieldActions.FocusLastChip> e)
        {
            NodeHandle last = _tree.Nodes.GetRef(_chips).LastChild;
            int beside = !e.Action.Deletes && _editing.ReadsRightToLeft?.Invoke() == true ? _editing.Current.Text.Length : 0;
            if (
                !last.IsNone
                && _editing.Selection == new TextSelection(beside, beside)
                && _editing.Current.Composition is null
                && _tree.WindowOfPart(_field).Focus.CanFocus(last)
            )
            {
                _ = _tree.WindowOfPart(_field).Focus.Focus(last);
                return;
            }

            var field = new Element(_tree, _field);
            _ = e.Action.Deletes ? field.Dispatch(DeleteBackward) : field.Dispatch(MoveLeft);
        }

        // Enter with no candidate shown: a chip of the text when FromText makes a value, else the field's submit (design §13.1,
        // "一覧が開いている時の Enter").
        private void Commit(in ActionEvent<TokenFieldActions.Commit> e)
        {
            string typed = _text.Peek().Trim();
            if (typed.Length > 0 && options.FromText is { } make && make(typed, out T value))
            {
                Add(value);
                _text.Set(string.Empty);
                return;
            }

            _ = new Element(_tree, _field).Dispatch(Submit);
        }

        // A candidate chosen: its chip, and the text emptied.
        private void Choose(T chosen)
        {
            Add(chosen);
            _text.Set(string.Empty);
        }

        // Adds a value at the end, unless it is in the list already (design §13.1, "トークンの欄の値").
        private void Add(T value)
        {
            IReadOnlyList<T> now = values.Peek();
            EqualityComparer<T> comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < now.Count; i++)
            {
                if (comparer.Equals(now[i], value))
                {
                    return;
                }
            }

            var next = new List<T>(now.Count + 1);
            for (int i = 0; i < now.Count; i++)
            {
                next.Add(now[i]);
            }

            next.Add(value);
            values.Set(next);
        }

        // Removes the value of a chip; when the chip holds the focus, the focus goes to the next chip, the previous chip, or the text
        // (design §13.1, "チップの消し方"; Fluent's useTagGroup.ts, lines 106 to 129).
        private void RemoveAt(int index)
        {
            IReadOnlyList<T> now = values.Peek();
            NodeHandle chip = ChildAt(index);
            if (index < 0 || index >= now.Count || chip.IsNone)
            {
                return;
            }

            NodeHandle focused = _tree.WindowOfPart(_field).Focus.Focused;
            if (!focused.IsNone && _tree.IsInSubtree(focused, chip))
            {
                NodeHandle after = _tree.Nodes.GetRef(chip).NextSibling;
                NodeHandle before = Before(chip);
                NodeHandle to =
                    !after.IsNone ? after
                    : !before.IsNone ? before
                    : _field;
                _ = _tree.WindowOfPart(_field).Focus.Focus(to);
            }

            var next = new List<T>(now.Count - 1);
            for (int i = 0; i < now.Count; i++)
            {
                if (i != index)
                {
                    next.Add(now[i]);
                }
            }

            values.Set(next);
        }

        private void RemoveKey(in ActionEvent<TokenFieldActions.Remove> e)
        {
            int index = IndexOf(e.TargetNode);
            if (index < 0)
            {
                e.Propagate();
                return;
            }

            RemoveAt(index);
        }

        // Left and Up: the chip before, stopping at the first (Fluent's circular: false, useTagPickerGroup.ts, line 35).
        private void Previous(in ActionEvent<TokenFieldActions.FocusPrevious> e)
        {
            NodeHandle chip = ChipOf(e.TargetNode);
            if (chip.IsNone)
            {
                e.Propagate();
                return;
            }

            NodeHandle before = Before(chip);
            if (!before.IsNone)
            {
                _ = _tree.WindowOfPart(_field).Focus.Focus(before);
            }
        }

        // Right and Down: the chip after; from the last, the text.
        private void Next(in ActionEvent<TokenFieldActions.FocusNext> e)
        {
            NodeHandle chip = ChipOf(e.TargetNode);
            if (chip.IsNone)
            {
                e.Propagate();
                return;
            }

            NodeHandle after = _tree.Nodes.GetRef(chip).NextSibling;
            _ = _tree.WindowOfPart(_field).Focus.Focus(after.IsNone ? _field : after);
        }

        // The chip a node is in: the child of the row on its way up; none outside the row.
        private NodeHandle ChipOf(NodeHandle node)
        {
            for (NodeHandle at = node; !at.IsNone; at = _tree.Nodes.GetRef(at).Parent)
            {
                if (_tree.Nodes.GetRef(at).Parent == _chips)
                {
                    return at;
                }
            }

            return default;
        }

        private int IndexOf(NodeHandle node)
        {
            NodeHandle chip = ChipOf(node);
            int index = 0;
            for (NodeHandle at = _tree.Nodes.GetRef(_chips).FirstChild; !at.IsNone; at = _tree.Nodes.GetRef(at).NextSibling, index++)
            {
                if (at == chip)
                {
                    return index;
                }
            }

            return -1;
        }

        // The chip before a chip; none before the first.
        private NodeHandle Before(NodeHandle chip)
        {
            NodeHandle before = default;
            for (NodeHandle at = _tree.Nodes.GetRef(_chips).FirstChild; !at.IsNone && at != chip; at = _tree.Nodes.GetRef(at).NextSibling)
            {
                before = at;
            }

            return before;
        }

        private NodeHandle ChildAt(int index)
        {
            NodeHandle at = _tree.Nodes.GetRef(_chips).FirstChild;
            for (int i = 0; i < index && !at.IsNone; i++)
            {
                at = _tree.Nodes.GetRef(at).NextSibling;
            }

            return at;
        }

        // The separators split the text typed, pasted, or composed into parts: each part FromText makes a value of becomes a chip and
        // leaves the text with its separator; a part it does not stays, and so does the text after the last separator (design §13.1,
        // "区切りの字"). An edit with no separator is kept as it is; one that made a value forgets the undo.
        private TextEdit Split(in TextEdit before, in TextEdit after)
        {
            string text = after.Text;
            if (text.AsSpan().IndexOfAny(_separators!) < 0)
            {
                return after;
            }

            var kept = new StringBuilder(text.Length);
            int caret = after.Selection.Caret;
            int keptCaret = -1;
            int start = 0;
            bool made = false;
            while (true)
            {
                int at = text.AsSpan(start).IndexOfAny(_separators!);
                if (at < 0)
                {
                    break;
                }

                int end = start + at;
                string part = text[start..end].Trim();
                if (part.Length > 0 && options.FromText!(part, out T value))
                {
                    Add(value);
                    made = true;
                }
                else if (part.Length > 0)
                {
                    _ = kept.Append(text, start, end + 1 - start);
                }

                if (keptCaret < 0 && caret <= end)
                {
                    keptCaret = kept.Length;
                }

                start = end + 1;
            }

            // An edit that made a value forgets the undo, itself included, as Enter and a chosen candidate do: an undo would bring the
            // text of a chip back beside the chip (design §13.1, "区切りの字").
            if (made)
            {
                _editing.ForgetUndo?.Invoke();
            }

            int tail = kept.Length;
            _ = kept.Append(text, start, text.Length - start);
            int position = keptCaret >= 0 ? keptCaret : tail + (caret - start);
            return new TextEdit(kept.ToString(), TextSelection.Collapsed(position));
        }
    }

    // The label of the field around a token field, whose text names the row of chips with the strings.
    private sealed class FieldLabelText(FieldContext field)
    {
        private readonly StringBuilder _text = new();

        // The text of the label's leaves in order, joined by spaces; null for no label.
        public string? Text(UiTree tree)
        {
            Element label = field.Label;
            if (label.IsNone || !tree.Nodes.IsAlive(label.Node))
            {
                return null;
            }

            _ = _text.Clear();
            Append(tree, label.Node);
            return _text.ToString();
        }

        private void Append(UiTree tree, NodeHandle node)
        {
            ref UiNode n = ref tree.Nodes.GetRef(node);
            if (n.Text is { } leaf && leaf.Length > 0)
            {
                if (_text.Length > 0)
                {
                    _ = _text.Append(' ');
                }

                _ = _text.Append(leaf.Text);
            }

            for (NodeHandle child = n.FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
            {
                Append(tree, child);
            }
        }
    }
}
