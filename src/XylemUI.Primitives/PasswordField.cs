using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The password field (design §13.1, "文字の入力の組", "パスワードの欄").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a password field (design §13.1, "文字の入力の組", "パスワードの欄"): a text field of one line that hides its text, with a
    /// button after the text that shows it. The button shows only while the field has the focus and has text that the user started
    /// typing from empty during that focus, so that a password saved or written by the app cannot be shown; it takes no focus, and
    /// Alt+F8 presses it. The text hides again when the button hides, the focus leaving among those times. Shown, the text is still
    /// a password: it is not copied or cut, the input method stays off, and assistive technology reads no value. Windows' policy
    /// <c>CredUI\DisablePasswordReveal</c> hides the button. The field has no look of its own.
    /// </summary>
    /// <param name="text">The text, written both ways.</param>
    /// <param name="options">The placeholder, the submit, and the button's look; the defaults when <see langword="null"/>.</param>
    /// <returns>The password field.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element PasswordField(Signal<string> text, PasswordFieldOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        RequireScope(nameof(PasswordField));
        return new PasswordFieldState(text, options ?? new PasswordFieldOptions()).Build();
    }

    // One password field: its text field, its button, and whether the button may show.
    private sealed class PasswordFieldState(Signal<string> text, PasswordFieldOptions options)
    {
        private readonly Signal<bool> _revealed = Signal.Create(false);
        private readonly Signal<bool> _focused = Signal.Create(false);

        // Whether the user started typing from empty during this focus (WinUI's m_fCanShowRevealButton, PasswordBox.cpp lines 366 to
        // 378 and 574 to 579).
        private readonly Signal<bool> _canShow = Signal.Create(false);
        private Computed<bool> _shows = null!;
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private UiTree _tree = null!;
        private NodeHandle _field;
        private string _previous = string.Empty;
        private bool _userEdit;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            var settings = new TextFieldOptions
            {
                Password = true,
                Revealed = _revealed,
                Placeholder = options.Placeholder,
                OnSubmit = options.OnSubmit,
                MaxLength = options.MaxLength,
                KeyContext = PrimitiveKeyBindings.PasswordFieldContext,
                FieldMade = Made,
                UserEdited = () => _userEdit = true,
                Trailing = Button,
                Dress = options.Dress,
            };
            Element field = TextField(text, settings);

            // An edit from empty by the user lets the button show; an app's write takes that away (design §13.1, "見せるボタンを出す
            // 条件").
            _ = Effect.Create(() =>
            {
                string now = text.Get();
                bool user = _userEdit;
                _userEdit = false;
                if (!user)
                {
                    _canShow.Set(false);
                }
                else if (_previous.Length == 0 && now.Length > 0 && _focused.Peek())
                {
                    _canShow.Set(true);
                }

                _previous = now;
            });

            // The text hides whenever the button does: the focus leaving, the text emptied, or the policy set (design §13.1, "戻す時機").
            _ = Effect.Create(() =>
            {
                if (!_shows.Get())
                {
                    _revealed.Set(false);
                }
            });
            return field;
        }

        private void Made(Element field)
        {
            _tree = field.Tree!;
            _field = field.Node;
            UiTree tree = _tree;
            _shows = Computed.Create(() => _focused.Get() && _canShow.Get() && text.Get().Length > 0 && !tree.PasswordRevealDisabled.Get());
            _ = field
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut)
                .OnAction<PasswordFieldActions.ToggleReveal>(ToggleKey);
        }

        // The button that shows the text: no tab stop, the focus kept in the field, a toggle named for showing whatever its state
        // (design §13.1, "見せるボタンの名前"), hidden while it may not show.
        private Element Button()
        {
            Element button = Box(options.RevealContent?.Invoke(_revealed) ?? Elements.Text("◉")).KeepsFocusOnPress().OnClick(Toggle);
            NodeHandle node = button.Node;
            UiTree tree = button.Tree!;
            _ = Effect.Create(() =>
            {
                string name = _strings.Get().ShowPasswordLabel;
                tree.SetPartAccessibility(node, (_revealed.Get() ? Roles.CheckedToggleButton : Roles.ToggleButton) with { Name = name });
            });
            Element look = options.RevealButton?.Invoke(button) ?? button;
            NodeHandle shown = look.Node;
            _ = Effect.Create(() =>
            {
                bool shows = _shows.Get();
                tree.SetStyle(shown, tree.Nodes.GetRef(shown).Layout.Style with { Hidden = !shows });
            });
            return look;
        }

        private void Toggle()
        {
            if (_shows.Get())
            {
                _revealed.Set(!_revealed.Peek());
            }
        }

        // Alt+F8 presses the button while it shows; otherwise the key goes on (design §13.1, "見せるボタンのキーとポリシー").
        private void ToggleKey(in ActionEvent<PasswordFieldActions.ToggleReveal> e)
        {
            if (!_shows.Get())
            {
                e.Propagate();
                return;
            }

            _revealed.Set(!_revealed.Peek());
        }

        // The focus coming into the field from elsewhere: the button may not show until the user types from empty again.
        private void FocusIn(in FocusEvent e)
        {
            if (e.TargetNode == _field && !_focused.Peek())
            {
                _canShow.Set(false);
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
