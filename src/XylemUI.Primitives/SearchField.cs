using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The search field (design §13.1, "文字の入力の組", "検索の欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a search field (design §13.1, "文字の入力の組", "検索の欄"): a text field of one line that is a search box to assistive
    /// technology, with a button after the text that clears it. The button shows only while the field has the focus and holds text;
    /// it takes no focus, and a press on it empties the text as an edit of the user's and keeps the focus in the field. Esc empties the
    /// text too; with no text, it goes on to the field's ancestors (a dialog's cancel). Enter runs the submit with the text. A
    /// candidate list attached to the field with <c>CandidateList</c> and the <see cref="SearchFieldOptions.Editing"/> makes the field
    /// a combo box: while the list shows candidates, Esc closes it alone, and choosing a candidate runs the submit with the text the
    /// choice left, after the list's <c>onChoose</c>. The field has no look of its own.
    /// </summary>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="options">The placeholder, the submit, the text being composed, and the button's look; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The search field: the row that holds the field and its button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element SearchField(Signal<string> text, SearchFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        RequireScope(nameof(SearchField));
        return new SearchFieldState(text, options ?? new SearchFieldOptions()).Build();
    }

    // One search field: its text field, its button, and whether the field has the focus.
    private sealed class SearchFieldState(Signal<string> text, SearchFieldOptions options)
    {
        private static readonly TextActions.SelectAll SelectAll = new();
        private static readonly TextActions.DeleteBackward DeleteBackward = new();
        private static readonly TextActions.Submit Submit = new();

        private readonly Signal<bool> _focused = Signal.Create(false);

        // The app's, or the field's own: the text being composed hides the button and lets Esc go to the input method's window.
        private readonly TextEditing _editing = options.Editing ?? new TextEditing();
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private UiTree _tree = null!;
        private NodeHandle _field;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            var settings = new TextFieldOptions
            {
                Placeholder = options.Placeholder,
                OnSubmit = options.OnSubmit,
                ReadOnly = options.ReadOnly,
                Editing = _editing,
                KeyContext = PrimitiveKeyBindings.SearchFieldContext,
                FieldMade = Made,
                Trailing = Button,
            };
            return TextField(text, settings);
        }

        private void Made(Element field)
        {
            _tree = field.Tree!;
            _field = field.Node;

            // A search box to assistive technology, with the field's placeholder (design §13.1, "文字の入力の組", "a11y の役").
            AccessibilityInfo own = _tree.PartAccessibilityOf(_field) ?? Roles.Edit;
            _tree.SetPartAccessibility(_field, own with { Role = SemanticsRole.SearchBox });
            _ = field
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .OnAction<SearchFieldActions.Clear>(ClearKey);
            options.FieldMade?.Invoke(field);

            // A candidate chosen from a list attached to the field sends the text it left (design §13.1, "候補を選んだ時"). The hook is
            // set while the field is made, on the app's TextEditing only: a list can be attached with no other, and a field with no
            // submit has nothing to send.
            if (options.Editing is { } editing && options.OnSubmit is not null)
            {
                Action chosen = Send;
                editing.Chosen = chosen;
                Scope.OnCleanup(() =>
                {
                    if (editing.Chosen == chosen)
                    {
                        editing.Chosen = null;
                    }
                });
            }
        }

        // The button that clears the text: no tab stop, the focus kept in the field, named by the strings, hidden while the field has
        // no focus or no text (design §13.1, "検索の欄").
        private Element Button()
        {
            Element button = Box(Elements.Text("✕")).KeepsFocusOnPress().OnClick(Clear);
            NodeHandle node = button.Node;
            UiTree tree = button.Tree!;
            _ = Effect.Create(() => tree.SetPartAccessibility(node, Roles.Button with { Name = _strings.Get().ClearButtonTooltip }));
            Element look = options.ClearButton?.Invoke(button) ?? button;
            NodeHandle shown = look.Node;
            _ = Effect.Create(() =>
            {
                bool shows = _focused.Get() && text.Get().Length > 0 && !options.ReadOnly && _editing.Value.Get().Composition is null;
                LayoutStyle style = tree.Nodes.GetRef(shown).Layout.Style;
                if (style.Hidden == shows)
                {
                    tree.SetStyle(shown, style with { Hidden = !shows });
                }
            });
            return look;
        }

        // Empties the text as the user's edit: one undo takes it back, the formatters see it, and a candidate list opens on it.
        private void Clear()
        {
            var field = new Element(_tree, _field);
            _ = field.Dispatch(SelectAll);
            _ = field.Dispatch(DeleteBackward);
        }

        // Esc empties the text; with no text, in a read-only field, or while text is being composed, the key goes on (design §13.1,
        // "Esc").
        private void ClearKey(in ActionEvent<SearchFieldActions.Clear> e)
        {
            if (text.Peek().Length == 0 || options.ReadOnly || _editing.Current.Composition is not null)
            {
                e.Propagate();
                return;
            }

            Clear();
        }

        // Runs the field's submit, as Enter does: a form field around it validates first.
        private void Send() => _ = new Element(_tree, _field).Dispatch(Submit);

        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode == _field)
            {
                _focused.Set(true);
            }
        }

        // The focus leaving the field; a window that stops being active keeps it, as the field keeps its selection.
        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == _field && _tree.Focus.Focused != _field)
            {
                _focused.Set(false);
            }
        }
    }
}
