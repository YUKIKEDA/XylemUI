using System.Numerics;
using System.Text;
using static XylemUI.Elements;

namespace XylemUI.Primitives;

/// <content>
/// The shortcut input (design §13.1, "ショートカットの入力").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a shortcut input (design §13.1, "ショートカットの入力"): a field that records the keys of a shortcut. A press on it or Enter
    /// empties it and starts the recording: until it ends, each key comes to the field alone, those of the app's own shortcuts, Tab, and
    /// Alt+F4 among them (<see cref="ElementExtensions.CaptureKeys"/>). It ends when Esc goes down three times in a row, which are not
    /// kept, when its button is pressed, and when the focus or the window goes; the last two keep an Esc recorded before them. Delete
    /// empties the field while it does not record.
    /// </summary>
    /// <remarks>
    /// A step is a key that went down with the modifiers held; a modifier key alone is shown while it is held and is not recorded. A key
    /// after <see cref="ShortcutInputOptions.MaxKeystrokes"/> steps begins the recording again from that key, but for Esc, which
    /// changes nothing then. To record Esc last with the keyboard alone, press Esc, Shift, and Esc three times. While the field records,
    /// a surface right below it, which takes neither the focus nor the pointer, says how to end it. To assistive technology
    /// the field is an edit whose value is the keys and whose description, while it records, says how to end it. It has no look of its
    /// own.
    /// </remarks>
    /// <param name="value">The steps, written both ways, on each key.</param>
    /// <param name="options">The length and the look; the defaults when <see langword="null"/>.</param>
    /// <returns>The shortcut input: the row that holds the field and its buttons.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element ShortcutInput(Signal<IReadOnlyList<Keystroke>> value, ShortcutInputOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        RequireScope(nameof(ShortcutInput));
        return new ShortcutInputState(value, options ?? new ShortcutInputOptions()).Build();
    }

    /// <summary>
    /// Returns the text of the steps of a shortcut, as a menu shows them, with a space between the steps.
    /// </summary>
    /// <param name="steps">The steps.</param>
    /// <param name="strings">The strings whose names the keys take.</param>
    /// <returns>The text; empty for no steps.</returns>
    internal static string ShortcutText(IReadOnlyList<Keystroke> steps, PrimitiveStrings strings)
    {
        var text = new StringBuilder();
        for (int i = 0; i < steps.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(steps[i].ToDisplayString(strings));
        }

        return text.ToString();
    }

    // One shortcut input: what it records, and the presses of Esc in a row, which end the recording and are taken back out of it.
    private sealed class ShortcutInputState(Signal<IReadOnlyList<Keystroke>> value, ShortcutInputOptions options)
    {
        private const KeyModifiers NoModifiers = KeyModifiers.None;

        // Between the field and the surface that says how to end the recording.
        private const float HintDistance = 4;

        private readonly Signal<bool> _recording = Signal.Create(false);

        // The popup writes its own signal when it closes, which does not end the recording.
        private readonly Signal<bool> _hintOpen = Signal.Create(false);
        private readonly Signal<KeyModifiers> _held = Signal.Create(NoModifiers);
        private IReadOnlySignal<PrimitiveStrings> _strings = null!;
        private Element _field;

        // The steps before the first of the presses of Esc in a row; null while there is none.
        private IReadOnlyList<Keystroke>? _beforeEscapes;

        public Element Build()
        {
            _strings = PrimitiveStrings.Use();
            var view = new ShortcutInputView(value, _held, _recording);
            Element stop = FieldButton(
                options.StopContent?.Invoke() ?? Elements.Text("■"),
                Stop,
                () => Roles.Button with { Name = _strings.Get().ShortcutInputStopLabel },
                options.Button,
                _recording.Get
            );
            Element clear = FieldButton(
                options.ClearContent?.Invoke() ?? Elements.Text("✕"),
                () => value.Set([]),
                () => Roles.Button with { Name = _strings.Get().ShortcutInputClearLabel },
                options.Button,
                () => !_recording.Get() && value.Get().Count > 0
            );

            Element field = Row(options.Look?.Invoke(view) ?? Text(view))
                .Focusable()
                .FlexGrow(1)
                .MinWidth(0)
                .PartKeyContext(PrimitiveKeyBindings.ShortcutInputContext)
                .OnActionsOf<ShortcutInputAction>(Act);
            _field = field;
            _ = Effect.Create(() =>
                field.Tree!.SetPartAccessibility(
                    field.Node,
                    Roles.Edit with
                    {
                        Value = ShortcutText(value.Get(), _strings.Get()),
                        Description = _recording.Get() ? _strings.Get().ShortcutInputRecording : null,
                    }
                )
            );
            if (FieldContext.Current.Use() is { CanAttach: true } around)
            {
                around.Attach(field);
            }

            // The buttons are beside the edit, whose children assistive technology does not see. A press on one is the button's: it does
            // not start a recording too.
            Element buttons = Row(stop, clear).On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) => e.StopPropagation());
            Element frame = Row(field, buttons).KeepsFocusOnPress().OnClick(Pressed);
            options.Dress?.Invoke(frame, field, default);

            // How to end the recording, in view for as long as it runs, since Tab does not leave the field (WCAG 2.2, 2.1.2): a popup that
            // a press, a scroll, and other popups leave open.
            _ = PopupBlock.Create(
                frame.Tree!,
                frame.Node,
                _hintOpen,
                () => options.HintFrame?.Invoke(RecordingText()) ?? RecordingText(),
                new PopupOptions
                {
                    ShowMode = PopupShowMode.Transient,
                    PassesPointer = true,
                    Placement = PopupPlacement.Below with { Offset = new Vector2(0, HintDistance) },
                }
            );
            return frame;
        }

        private static bool IsModifierKey(Key key) =>
            key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin;

        // The step of a key that went down: the character the keymap compares a symbol's key with, since a symbol sits on different keys
        // in different layouts (design §7, "Shortcuts and actions"), and the key itself otherwise. False for a key the OS did not name
        // that types nothing: a step is recorded only when Keystroke.Parse reads its text back.
        private static bool TryStepOf(in KeyEvent e, out Keystroke step)
        {
            bool symbol = e.Key is Key.None or (>= Key.OemSemicolon and <= Key.OemBackslash);
            step = new Keystroke(e.BindingChar, e.Modifiers);
            if (symbol && ReadsBack(step))
            {
                return true;
            }

            step = new Keystroke(e.Key, e.Modifiers);
            return ReadsBack(step);
        }

        private static bool ReadsBack(Keystroke step) => Keystroke.TryParse(step.ToString(), out Keystroke read) && read == step;

        private Element RecordingText() => Elements.Text(() => _strings.Get().ShortcutInputRecording);

        // The keys as text, or what to do.
        private Element Text(ShortcutInputView view) =>
            Elements.Text(() =>
            {
                PrimitiveStrings strings = _strings.Get();
                IReadOnlyList<Keystroke> steps = view.Keystrokes.Get();
                return steps.Count > 0 ? ShortcutText(steps, strings) : strings.ShortcutInputHint;
            });

        private void Pressed()
        {
            _ = _field.Focus();
            _ = Start();
        }

        private void Act(in ActionEvent<ShortcutInputAction> e)
        {
            bool done = e.Action switch
            {
                ShortcutInputActions.StartRecording => Start(),
                ShortcutInputActions.StopRecording => Stopped(),
                _ => Cleared(),
            };
            if (!done)
            {
                e.Propagate();
            }
        }

        private bool Start()
        {
            if (_recording.Peek() || !_field.CaptureKeys(OnKey, OnEnded))
            {
                return false;
            }

            _beforeEscapes = null;
            value.Set([]);
            _recording.Set(true);
            _hintOpen.Set(true);
            return true;
        }

        private void Stop() => _field.ReleaseKeys();

        private bool Stopped()
        {
            bool recording = _recording.Peek();
            Stop();
            return recording;
        }

        private bool Cleared()
        {
            if (value.Peek().Count == 0)
            {
                return false;
            }

            value.Set([]);
            _beforeEscapes = _beforeEscapes is null ? null : [];
            return true;
        }

        private void OnKey(in KeyEvent e)
        {
            if (e.Kind == KeyEventKind.Up)
            {
                _held.Set(_held.Peek() & e.Modifiers);
                return;
            }

            if (e.IsRepeat)
            {
                return;
            }

            IReadOnlyList<Keystroke> steps = value.Peek();
            bool full = steps.Count >= options.MaxKeystrokes;
            if (IsModifierKey(e.Key))
            {
                _beforeEscapes = null;
                _held.Set(full ? NoModifiers : e.Modifiers);
                return;
            }

            _held.Set(NoModifiers);
            if (!TryStepOf(e, out Keystroke step))
            {
                _beforeEscapes = null;
                return;
            }

            if (e.Key == Key.Escape && e.Modifiers == NoModifiers)
            {
                // A full field keeps its steps: this Esc is likely the first of the three that end the recording.
                _beforeEscapes ??= steps;
                if (full)
                {
                    return;
                }
            }
            else
            {
                _beforeEscapes = null;
            }

            value.Set(full ? [step] : [.. steps, step]);
        }

        private void OnEnded(KeyCaptureEnd end)
        {
            _held.Set(NoModifiers);
            if (end == KeyCaptureEnd.Escaped && _beforeEscapes is { } before)
            {
                value.Set(before);
            }

            _beforeEscapes = null;
            _recording.Set(false);
            _hintOpen.Set(false);
            options.OnRecorded?.Invoke(value.Peek());
        }
    }
}
