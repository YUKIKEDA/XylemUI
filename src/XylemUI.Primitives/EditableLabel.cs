using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The editable label (design §13.1, "文字の入力の組", "その場で編集できるラベル").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a label the user edits in place (design §13.1, "文字の入力の組", "その場で編集できるラベル"; GTK's
    /// <c>GtkEditableLabel</c>): a button that shows the text, which Enter, Space, F2, and a press of the left button turn into a text
    /// field of one line holding the text, all of it selected, with the focus. Enter and the focus leaving the field write the
    /// field's text to <paramref name="text"/> and show the button again; Esc shows it again without writing, and while text is
    /// being composed it goes on to the input method. After Enter and Esc the button has the focus; after the focus left, the focus
    /// stays where it went. Assistive technology reads a button named by the text while the label is not being edited, and the
    /// field while it is. It has no look.
    /// </summary>
    /// <param name="text">The text, written both ways; the label writes it when an edit ends with Enter or the focus leaving.</param>
    /// <param name="options">The button's look, the field's settings, and whether the label is being edited; the defaults when
    /// <see langword="null"/>.</param>
    /// <returns>The column that holds the button and the field, one of them shown.</returns>
    /// <exception cref="ArgumentException">The options' field is a field of many lines.</exception>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element EditableLabel(Signal<string> text, EditableLabelOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        RequireScope(nameof(EditableLabel));
        options ??= new EditableLabelOptions();
        if (options.Field is { Multiline: true })
        {
            throw new ArgumentException("An editable label's field is a field of one line.", nameof(options));
        }

        return new EditableLabelState(text, options).Build();
    }

    // One editable label: the button that shows the text, the field that edits a copy of it, and which of the two shows.
    private sealed class EditableLabelState(Signal<string> text, EditableLabelOptions options)
    {
        private static readonly TextActions.SelectAll SelectAll = new();

        private readonly Signal<bool> _editing = options.IsEditing ?? Signal.Create(false);
        private readonly Signal<string> _draft = Signal.Create(text.Peek());

        // The app's, or the label's own: the text being composed lets Esc go on to the input method's window.
        private readonly TextEditing _composing = options.Field?.Editing ?? new TextEditing();
        private Element _view;
        private Element _editor;
        private UiTree _tree = null!;
        private NodeHandle _button;
        private NodeHandle _field;
        private NodeHandle _box;
        private bool _shown;

        public Element Build()
        {
            Element button = Button(Elements.Text(() => text.Get()), Edit)
                .PartKeyContext(PrimitiveKeyBindings.EditableLabelContext)
                .OnAction<EditableLabelActions.Edit>((in ActionEvent<EditableLabelActions.Edit> _) => Edit());
            _tree = button.Tree!;
            _button = button.Node;
            _view = options.Button?.Invoke(button) ?? button;
            TextFieldOptions field = options.Field ?? new TextFieldOptions();
            Action<string>? submitted = field.OnSubmit;
            _editor = TextField(
                _draft,
                field with
                {
                    Editing = _composing,
                    KeyContext = PrimitiveKeyBindings.EditableLabelFieldContext,
                    FieldMade = Made,
                    OnSubmit = _ =>
                    {
                        Commit();
                        submitted?.Invoke(text.Peek());
                    },
                }
            );
            _ = ThemeLayout.Show(_editor, false);
            Element box = Column(_view, _editor);
            _box = box.Node;
            _tree.SetFocusTarget(_box, _button);
            _ = Effect.Create(Sync);
            return box;
        }

        private void Made(Element field)
        {
            _field = field.Node;
            _ = field.On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut).OnAction<EditableLabelActions.Cancel>(Cancel);
        }

        private void Edit() => _editing.Set(true);

        // Writes the field's text and shows the button again (GTK's gtk_editable_label_stop_editing with commit, gtkeditablelabel.c
        // lines 656 to 661).
        private void Commit()
        {
            if (!_editing.Peek())
            {
                return;
            }

            text.Set(_draft.Peek());
            _editing.Set(false);
        }

        // Esc ends the editing without writing; while text is being composed, the key goes on.
        private void Cancel(in ActionEvent<EditableLabelActions.Cancel> e)
        {
            if (_composing.Current.Composition is not null)
            {
                e.Propagate();
                return;
            }

            _editing.Set(false);
        }

        // The focus leaving the field writes its text at once, where GTK waits 100 ms (gtkeditablelabel.c lines 295 to 316); a
        // window that stops being active keeps the focus, and the editing.
        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == _field && _tree.WindowOfPart(_button).Focus.Focused != _field)
            {
                Commit();
            }
        }

        // Shows the part of the state: the field, with a fresh copy of the text all selected and the focus, when the editing starts;
        // the button when it ends, with the focus when the field had it (Enter and Esc; the owner's decision,
        // https://github.com/YUKIKEDA/XylemUI/issues/1151#issuecomment-7909185994).
        private void Sync()
        {
            bool editing = _editing.Get();
            if (editing == _shown)
            {
                return;
            }

            _shown = editing;

            // The app holds the box: its Focus() gives the focus to what shows, the button or the field (design §7.1,
            // "`Element.Focus()` と `IsFocused()`").
            _tree.SetFocusTarget(_box, editing ? _field : _button);
            if (editing)
            {
                _draft.Set(text.Peek());
                _ = ThemeLayout.Show(_view, false);
                _ = ThemeLayout.Show(_editor, true);
                if (_tree.WindowOfPart(_button).Focus.Focus(_field))
                {
                    _ = new Element(_tree, _field).Dispatch(SelectAll);
                }

                return;
            }

            bool had = _tree.WindowOfPart(_button).Focus.Focused == _field;
            _ = ThemeLayout.Show(_editor, false);
            _ = ThemeLayout.Show(_view, true);
            if (had)
            {
                _ = _tree.WindowOfPart(_button).Focus.Focus(_button);
            }
        }
    }
}
