using System.Numerics;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The repeat button (design §13.1, "RepeatButton").
/// </content>
public static partial class Primitive
{
    /// <summary>
    /// Makes a repeat button (design §13.1, "RepeatButton"): a button that runs <paramref name="onRepeat"/> again and again while the
    /// left button, a touch, a pen, or Space holds it, first after the delay and then at each interval, on the window's frames, and
    /// once when it is released before the first repeat over it. While the pointer that holds it is outside it, it does not repeat;
    /// when the pointer comes back with the button still down, it repeats again after the delay (WinUI's form). The delay and the
    /// interval are the OS's key repeat, read at each press, unless <paramref name="options"/> gives them. Enter runs it once on each
    /// down, the OS's repeats included; its access text's key and assistive technology run it once. It has the pressed pseudo-state
    /// while it is held, and no look.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onRepeat">What each repeat runs, in the scope current now.</param>
    /// <param name="options">The delay and the interval; the OS's key repeat when <see langword="null"/>.</param>
    /// <returns>The repeat button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element RepeatButton(Element content, Action onRepeat, RepeatButtonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(onRepeat);
        RequireScope(nameof(RepeatButton));
        return new RepeatButtonState(content, onRepeat, options).Element;
    }

    /// <summary>
    /// Makes a repeat button whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="onRepeat">What each repeat runs, in the scope current now.</param>
    /// <param name="options">The delay and the interval; the OS's key repeat when <see langword="null"/>.</param>
    /// <returns>The repeat button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element RepeatButton(string label, Action onRepeat, RepeatButtonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onRepeat);
        return RepeatButton(Elements.Text(label), onRepeat, options);
    }

    // One repeat button. While it is held, it runs on the window's frames (design §13.1, "RepeatButton", the frame clock): each
    // frame's time decides whether a repeat is due, so the repeats keep the refresh's cadence. A timer of the thread pool rounds an
    // interval to the OS's timer tick (15.6 ms by default), and the 33 ms of the fastest key repeat came 31 and 47 ms apart. A repeat
    // runs at the first frame whose time is at most half a frame (and a quarter of the interval) before it is due, and the next is
    // due an interval after that frame. A pointer that holds it and leaves its box stops the frames; one that comes back starts them
    // again from the delay (WinUI's RepeatButton_Partial.cpp).
    private sealed class RepeatButtonState : Ticking
    {
        private readonly Action _onRepeat;
        private readonly RepeatButtonOptions? _options;
        private readonly UiTree _tree;
        private readonly NodeHandle _node;
        private bool _held;
        private bool _repeated;
        private bool _spaceDown;
        private bool _byPointer;
        private bool _ignored;
        private bool _outside;
        private TimeSpan _interval;
        private TimeSpan _due;
        private TimeSpan _last;

        public RepeatButtonState(Element content, Action onRepeat, RepeatButtonOptions? options)
        {
            (_onRepeat, _options) = (onRepeat, options);
            Element box = Box(content).Focusable();
            (_tree, _node) = (box.Tree!, box.Node);
            _tree.SetPartAccessibility(_node, Roles.Button);

            // An access text in the content clicks the button, which runs it once (design §13.1, "Access keys").
            RegisterHost(_tree, _node, ButtonHost.Instance);

            // Enter runs it, not a dialog's default button (design §13.1, "The dialog and flyout group", "Keys", A1).
            RegisterEnterButton(_tree, _node);

            Scope.OnCleanup(() =>
            {
                _held = false;
                _tree.Animations.Remove(this);
            });
            Element = box.On(PointerEventKind.Down, EventPhase.Bubble, PointerDown)
                .On(PointerEventKind.Move, EventPhase.Bubble, PointerMove)
                .On(PointerEventKind.Up, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Click, EventPhase.Bubble, Click)
                .On(KeyEventKind.Down, EventPhase.Bubble, KeyDown)
                .On(KeyEventKind.Up, EventPhase.Bubble, KeyUp)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        }

        public Element Element { get; }

        private void PointerDown(in PointerEvent e)
        {
            if (e.Button != PointerButton.Left)
            {
                return;
            }

            // While Space holds it, the pointer's press does nothing, its release and its click included: the first hold counts.
            _ignored = _held && _spaceDown;
            if (!_ignored)
            {
                Hold();
                _byPointer = true;
            }
        }

        // The pointer that holds the button leaves its border box: no repeat while it is outside. It comes back: the repeats start
        // again after the delay, as at a press.
        private void PointerMove(in PointerEvent e)
        {
            if (!_held || !_byPointer)
            {
                return;
            }

            Rect box = _tree.Nodes.GetRef(_node).Layout.Rect;
            Vector2 at = e.LocalPosition;
            bool outside = at.X < 0 || at.Y < 0 || at.X > box.Width || at.Y > box.Height;
            if (outside == _outside)
            {
                return;
            }

            _outside = outside;
            if (outside)
            {
                _tree.Animations.Remove(this);
            }
            else
            {
                Start(_options?.Delay ?? _tree.KeyboardRepeat.Delay);
            }
        }

        private void PointerUp(in PointerEvent e)
        {
            if (_byPointer && (e.Kind == PointerEventKind.Cancel || e.Button == PointerButton.Left))
            {
                Release();
            }
        }

        // A click of the pointer runs it once when the press made no repeat and Space did not hold the button at it; a click with no count (a key's, the access key's,
        // assistive technology's) always runs it once.
        private void Click(in PointerEvent e)
        {
            if (e.ClickCount == 0 || !(_ignored || _repeated))
            {
                _onRepeat();
            }
        }

        // Enter runs it on each down, repeats included; Space holds it, as the pointer does, and a down of the OS's repeat does
        // nothing more (design §13.1, "Keys").
        private void KeyDown(in KeyEvent e)
        {
            if (e.TargetNode != _node || e.Modifiers != KeyModifiers.None)
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                e.StopPropagation();
                e.Input.ClickFromKey(_node, e.Timestamp);
            }
            else if (e.Key == Key.Space)
            {
                e.StopPropagation();

                // While the pointer holds it, Space does nothing: its up would end the pointer's hold. The pressed state tells a
                // hold that a disabled button lost with the pointer outside, which no frame ended.
                bool heldByPointer = _held && _byPointer && (_tree.Nodes.GetRef(_node).Pseudo & PseudoState.Pressed) != 0;
                if (!e.IsRepeat && !heldByPointer)
                {
                    _spaceDown = true;
                    _tree.PressByKey(_node, on: true);
                    Hold();
                }
            }
        }

        // The up of Space releases it, and runs it once when it made no repeat. Pressed is gone when the button was disabled
        // meanwhile, whose handlers missed the focus-out.
        private void KeyUp(in KeyEvent e)
        {
            if (e.TargetNode != _node || e.Key != Key.Space || !_spaceDown || (_tree.Nodes.GetRef(_node).Pseudo & PseudoState.Pressed) == 0)
            {
                _spaceDown &= e.Key != Key.Space;
                return;
            }

            e.StopPropagation();
            bool repeated = _repeated;
            ReleaseSpace();
            if (!repeated)
            {
                e.Input.ClickFromKey(_node, e.Timestamp);
            }
        }

        // The focus lost while Space is down releases it with no run.
        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == _node && _spaceDown)
            {
                ReleaseSpace();
            }
        }

        private void ReleaseSpace()
        {
            _spaceDown = false;
            Release();
            if (_tree.Nodes.IsAlive(_node))
            {
                _tree.PressByKey(_node, on: false);
            }
        }

        // Starts the repeats: the delay and the interval of the options, else the OS's key repeat as the window reads it now.
        private void Hold()
        {
            _repeated = false;
            _held = true;
            _byPointer = false;
            _outside = false;
            KeyboardRepeat os = _tree.KeyboardRepeat;
            _interval = _options?.Interval ?? os.Interval;
            Start(_options?.Delay ?? os.Delay);
        }

        // The frames from now: the first repeat is due after the delay.
        private void Start(TimeSpan delay)
        {
            _last = _tree.Time.GetElapsedTime(0);
            _due = _last + delay;
            _tree.Animations.Add(this);
        }

        private void Release()
        {
            _held = false;
            _tree.Animations.Remove(this);
        }

        // A frame while the button is held (a release and a pointer outside take it out of the animations): a repeat when one is
        // due. A button no longer pressed (disabled, or removed meanwhile) stops.
        internal override bool Tick(TimeSpan now)
        {
            if (!_tree.Nodes.IsAlive(_node) || (_tree.Nodes.GetRef(_node).Pseudo & PseudoState.Pressed) == 0)
            {
                _held = false;
                return false;
            }

            TimeSpan early = TimeSpan.FromTicks(Math.Min((now - _last).Ticks / 2, _interval.Ticks / 4));
            _last = now;
            if (now < _due - early)
            {
                return true;
            }

            _due = now + _interval;
            _repeated = true;
            _onRepeat();
            return true;
        }
    }
}
