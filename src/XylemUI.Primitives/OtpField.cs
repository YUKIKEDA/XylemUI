using System.Text;
using XylemUI.Text.Unicode;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

public static partial class Primitive
{
    /// <summary>
    /// Makes a one-time code field (design §13.1, "文字の入力の組", "OTP の欄"): one text field of one line, which is the only node
    /// assistive technology reads (an edit whose value is the text), that takes <paramref name="length"/> grapheme clusters of the ASCII
    /// digits (or of <see cref="OtpFieldOptions.Allow"/>) and draws no text of its own: each slot is drawn by
    /// <see cref="OtpFieldOptions.Slot"/> from its <see cref="OtpSlot"/>, called again only for a slot whose state changed. A paste
    /// drops the characters it does not take, then is cut to the length (design §13.1, question 53). A caret that is not at the end
    /// of the text selects the character after it, which typing replaces; at the end of a full field, the last character. The focus
    /// coming selects from the last slot's place, or the end when the field is not full (question 52; input-otp's input.tsx lines 117
    /// to 154 and 313 to 322). A press on a slot selects its character, or puts the caret at the end past the text. The user's edit
    /// that fills the last slot calls <see cref="OtpFieldOptions.OnComplete"/> (question 54). The field's description is the number of
    /// characters remaining (question 76), and the elements between groups are left out of the accessibility tree (question 75).
    /// </summary>
    /// <param name="text">The text; an app's write is not cut or filtered.</param>
    /// <param name="length">The number of slots, from 1.</param>
    /// <param name="options">The slots, the groups, the characters taken, and the completion.</param>
    /// <returns>The field's element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/>, <paramref name="options"/>, or its <see cref="OtpFieldOptions.Slot"/>
    /// is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is below 1.</exception>
    /// <exception cref="ArgumentException">A group of <see cref="OtpFieldOptions.Groups"/> is below 1, or their sum is not
    /// <paramref name="length"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element OtpField(Signal<string> text, int length, OtpFieldOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Slot, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        if (options.Groups is { } groups)
        {
            int sum = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i] < 1)
                {
                    throw new ArgumentException("Each group of a one-time code field has a slot.", nameof(options));
                }

                sum += groups[i];
            }

            if (sum != length)
            {
                throw new ArgumentException("The groups of a one-time code field hold its length of slots.", nameof(options));
            }
        }

        RequireScope(nameof(OtpField));
        return new OtpFieldState(text, length, options).Build();
    }

    // One one-time code field: its text field under its slots, the selection it keeps on a slot, and the slots' states.
    private sealed class OtpFieldState(Signal<string> text, int length, OtpFieldOptions options)
    {
        private readonly Signal<TextSelection> _selection = Signal.Create(default(TextSelection));
        private readonly TextEditing _editing = new();
        private readonly Signal<bool> _focused = Signal.Create(false);
        private string[]? _placeholders;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private FieldContext? _field;
        private UiTree _tree = null!;
        private NodeHandle _node;

        // The field's information with the count of the characters remaining, from 0 to the length, for the strings they were made with.
        private AccessibilityInfo[] _descriptions = [];
        private PrimitiveStrings? _describedWith;

        // The selection the field kept last, which tells a move back from one forward.
        private TextSelection _kept;

        // The clusters of the text the field saw last, and whether the user's edit wrote the text since.
        private int _previous;
        private bool _userEdit;

        // The slot a press fell on, until the field's press reads it.
        private int _pressed = -1;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            _field = FieldContext.Current.Use();
            if (options.Placeholder is { Length: > 0 } placeholder)
            {
                _placeholders = new string[length];
                int at = 0;
                for (int i = 0; i < length && at < placeholder.Length; i++)
                {
                    int end = Graphemes.NextBoundary(placeholder, at);
                    _placeholders[i] = placeholder[at..end];
                    at = end;
                }
            }

            var settings = new TextFieldOptions
            {
                Formatters = [options.Allow is { } allow ? TextFormatters.Allow(allow) : TextFormatters.DigitsOnly, TextFormatters.MaxLength(length)],
                Selection = _selection,
                Editing = _editing,
                InputKind = options.Allow is null ? TextInputKind.Number : TextInputKind.Text,
                Placeholder = options.Placeholder,
                OnSubmit = options.OnSubmit,
                FieldMade = Made,
                UserEdited = () => _userEdit = true,
            };

            // The field lies under the slots, as large as they are, and is not drawn: the presses reach the slots, and the input
            // method and assistive technology find the field where the slots are (input-otp lays its input over its slots).
            Element field = TextField(text, settings).Absolute(0, 0, 0, 0).Opacity(0).HitTestVisible(false);
            Element slots = Slots();
            _tree.SetPartAccessibility(slots.Node, Roles.Excluded);
            _previous = TextFormatters.Clusters(text.Peek());
            _ = Effect.Create(Keep);
            _ = Effect.Create(Completed);
            _ = Effect.Create(Describe);

            // The app holds the row: its Focus() gives the field the focus (design §7.1, "`Element.Focus()` と `IsFocused()`").
            Element row = Row(field, slots);
            _tree.SetFocusTarget(row.Node, _node);
            return row.KeepsFocusOnPress().On(PointerEventKind.Down, EventPhase.Bubble, Pressed);
        }

        private void Made(Element field)
        {
            _tree = field.Tree!;
            _node = field.Node;
            _ = field.On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn).On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
            if (_field is { CanAttach: true } wrapping)
            {
                wrapping.Attach(field);
            }
        }

        // The slots in their groups, the separators between them.
        private Element Slots()
        {
            IReadOnlyList<int> groups = options.Groups ?? [length];
            var row = new List<Element>((2 * groups.Count) - 1);
            int index = 0;
            for (int g = 0; g < groups.Count; g++)
            {
                if (g > 0 && options.GroupSeparator?.Invoke() is { } separator)
                {
                    row.Add(separator);
                }

                var group = new Element[groups[g]];
                for (int i = 0; i < group.Length; i++)
                {
                    group[i] = SlotOf(index++);
                }

                row.Add(Row(group));
            }

            return Row(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(row));
        }

        // A slot: a box that holds the element of its state, made again when the state changes. The state is the row's key, so that
        // the box's row is made again for a new state and kept for the same one.
        private Element SlotOf(int index)
        {
            Computed<OtpSlot> state = Computed.Create(() => StateOf(index));
            Computed<IReadOnlyList<OtpSlot>> rows = Computed.Create<IReadOnlyList<OtpSlot>>(() => [state.Get()]);
            Func<OtpSlot, Element> slot = options.Slot;
            return Box()
                .For(rows, static value => value, row => slot(row.Get()))
                .On(PointerEventKind.Down, EventPhase.Bubble, (in PointerEvent e) => _pressed = index);
        }

        // A slot's state from the field's text (the text being composed included), its selection, and its focus (input-otp's input.tsx
        // lines 480 to 499).
        private OtpSlot StateOf(int index)
        {
            string value = _editing.Value.Get().Text;
            TextSelection selection = _selection.Get();
            bool focused = _focused.Get();
            int start = ClusterStart(value, index);
            Rune? character =
                start < value.Length && Rune.DecodeFromUtf16(value.AsSpan(start), out Rune rune, out _) == System.Buffers.OperationStatus.Done
                    ? rune
                    : null;
            int from = ClusterIndex(value, selection.Start);
            int to = ClusterIndex(value, selection.End);
            bool active = focused && (from == to ? index == from : index >= from && index < to);
            string? placeholder = value.Length == 0 ? _placeholders?[index] : null;
            return new OtpSlot(index, character, active, active && character is null, placeholder);
        }

        // Keeps a caret of the focused field on a slot (design §13.1, question 52; input-otp's input.tsx lines 117 to 154): a caret
        // before a character selects it; one at the end of a full field selects the last character; a move back from a selected
        // character (Left, Backspace) selects the character before it. A caret at the end of a field not full stays, where typing adds.
        private void Keep()
        {
            TextSelection selection = _selection.Get();
            if (!_focused.Get() || !selection.IsCollapsed)
            {
                _kept = selection;
                return;
            }

            string value = text.Peek();
            int caret = Math.Clamp(selection.Caret, 0, value.Length);
            int count = TextFormatters.Clusters(value);
            TextSelection next = selection;
            if (value.Length > 0 && !(caret == value.Length && count < length))
            {
                bool back = !_kept.IsCollapsed && caret == _kept.Start;
                next =
                    back && caret > 0 ? new TextSelection(Graphemes.PreviousBoundary(value, caret), caret)
                    : caret == value.Length ? new TextSelection(Graphemes.PreviousBoundary(value, caret), caret)
                    : new TextSelection(caret, Graphemes.NextBoundary(value, caret));
            }

            _kept = next;
            if (next != selection)
            {
                _selection.Set(next);
            }
        }

        // The user's edit that fills the last slot calls OnComplete (design §13.1, question 54; input-otp's input.tsx lines 270 to 282).
        private void Completed()
        {
            string now = text.Get();
            bool user = _userEdit;
            _userEdit = false;
            int count = TextFormatters.Clusters(now);
            int previous = _previous;
            _previous = count;
            if (user && previous < length && count == length && options.OnComplete is { } complete)
            {
                Computation? running = ReactiveRuntime.Current;
                ReactiveRuntime.Current = null;
                try
                {
                    complete(now);
                }
                finally
                {
                    ReactiveRuntime.Current = running;
                }
            }
        }

        // The field's description: the characters remaining, in the window locale's strings (design §13.1, question 76). The
        // information of each count is made once for the strings, so that a keystroke makes none.
        private void Describe()
        {
            PrimitiveStrings strings = _strings.Get();
            int remaining = Math.Max(0, length - TextFormatters.Clusters(text.Get()));
            if (!ReferenceEquals(strings, _describedWith))
            {
                AccessibilityInfo edit = _descriptions.Length > 0 ? _descriptions[0] : _tree.PartAccessibilityOf(_node) ?? Roles.Edit;
                var descriptions = new AccessibilityInfo[length + 1];
                for (int i = 0; i <= length; i++)
                {
                    descriptions[i] = edit with { Description = strings.RemainingTextFieldCharacterCount(i) };
                }

                (_descriptions, _describedWith) = (descriptions, strings);
            }

            _tree.SetPartAccessibility(_node, _descriptions[remaining]);
        }

        // The focus coming selects from the last slot's place to the end (input-otp's input.tsx lines 313 to 322), over the selection
        // of all the field makes. The window becoming active again keeps the selection, as the field does.
        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode != _node || e.IsWindowReturn)
            {
                return;
            }

            string value = text.Peek();
            bool full = TextFormatters.Clusters(value) >= length;
            int start = full && value.Length > 0 ? Graphemes.PreviousBoundary(value, value.Length) : value.Length;
            _kept = default;
            _focused.Set(true);
            _selection.Set(new TextSelection(start, value.Length));
        }

        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == _node && _tree.WindowOfPart(_node).Focus.Focused != _node)
            {
                _focused.Set(false);
            }
        }

        // A left press on the field: the field takes the focus, and the slot pressed its character, or the end past the text.
        private void Pressed(in PointerEvent e)
        {
            int index = _pressed;
            _pressed = -1;
            if (e.Button != PointerButton.Left)
            {
                return;
            }

            e.StopPropagation();
            if (!_tree.WindowOfPart(_node).Focus.Focus(_node))
            {
                return;
            }

            string value = text.Peek();
            int count = TextFormatters.Clusters(value);
            TextSelection selection =
                index >= 0 && index < count ? new TextSelection(ClusterStart(value, index), ClusterStart(value, index + 1))
                : count >= length && value.Length > 0 ? new TextSelection(Graphemes.PreviousBoundary(value, value.Length), value.Length)
                : TextSelection.Collapsed(value.Length);
            _kept = selection;
            _selection.Set(selection);
        }

        // The start of a grapheme cluster of a text, or the text's length past its last.
        private static int ClusterStart(string value, int index)
        {
            int at = 0;
            for (int i = 0; i < index && at < value.Length; i++)
            {
                at = Graphemes.NextBoundary(value, at);
            }

            return at;
        }

        // The grapheme cluster of a text a position starts, or the count of clusters past the text.
        private static int ClusterIndex(string value, int position)
        {
            int index = 0;
            for (int at = 0; at < position && at < value.Length; index++)
            {
                at = Graphemes.NextBoundary(value, at);
            }

            return index;
        }
    }
}
