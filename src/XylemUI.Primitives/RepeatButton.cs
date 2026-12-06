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
    /// left button, a touch, a pen, or Space holds it, first after the delay and then at each interval, and once when it is released
    /// before the first repeat over it. While the pointer that holds it is outside it, it does not repeat; when the pointer comes
    /// back with the button still down, it repeats again after the delay (WinUI's form). The delay and the interval are the OS's key
    /// repeat, read at each press, unless <paramref name="options"/> gives them. Enter runs it once on each down, the OS's repeats included; its
    /// access text's key and assistive technology run it once. It has the pressed pseudo-state while it is held, and no look.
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

    // One repeat button: the timer that waits for the delay and then repeats at the interval. The timer runs on the window's clock and
    // posts to the UI thread, as the tooltip's does; no frame runs while it waits. Each press makes its own timer, whose state carries
    // the press's number, so that a tick one press posted and the UI thread runs after the next press began is not a repeat of that
    // one. A pointer that holds it and leaves its box stops the timer; one that comes back starts it again from the delay (design
    // §13.1, "RepeatButton", WinUI's RepeatButton_Partial.cpp).
    private sealed class RepeatButtonState
    {
        private static readonly TimerCallback Tick = static state => ((Press)state!).Tick();
        private static readonly SendOrPostCallback Fire = static state => ((Press)state!).Repeat();

        private readonly Action _onRepeat;
        private readonly RepeatButtonOptions? _options;
        private readonly UiTree _tree;
        private readonly NodeHandle _node;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private ITimer? _timer;
        private int _press;
        private bool _held;
        private bool _repeated;
        private bool _spaceDown;
        private bool _byPointer;
        private bool _outside;
        private TimeSpan _delay;
        private TimeSpan _interval;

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

            // A tick the timer posted before it was disposed finds the button released.
            Scope.OnCleanup(() =>
            {
                _held = false;
                _timer?.Dispose();
                _timer = null;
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
            if (e.Button == PointerButton.Left)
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
                _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
            else
            {
                StartTimer();
            }
        }

        private void PointerUp(in PointerEvent e)
        {
            if (e.Kind == PointerEventKind.Cancel || e.Button == PointerButton.Left)
            {
                Release();
            }
        }

        // A click of the pointer runs it once when the press made no repeat; a click with no count (a key's, the access key's,
        // assistive technology's) always runs it once.
        private void Click(in PointerEvent e)
        {
            if (e.ClickCount == 0 || !_repeated)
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
                if (!e.IsRepeat)
                {
                    _spaceDown = true;
                    _tree.SetPseudoState(_node, PseudoState.Pressed, on: true);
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
                _tree.SetPseudoState(_node, PseudoState.Pressed, on: false);
            }
        }

        // Starts the timer: the delay and the interval of the options, else the OS's key repeat as the window reads it now.
        private void Hold()
        {
            _repeated = false;
            _held = true;
            _byPointer = false;
            _outside = false;
            KeyboardRepeat os = _tree.KeyboardRepeat;
            _delay = _options?.Delay ?? os.Delay;
            _interval = _options?.Interval ?? os.Interval;
            StartTimer();
        }

        // A new timer from the delay, under a new number, so that a tick the old one posted is no repeat.
        private void StartTimer()
        {
            if (_ui is null)
            {
                return;
            }

            _timer?.Dispose();
            _timer = _tree.Time.CreateTimer(Tick, new Press(this, ++_press), _delay, _interval);
        }

        private void Release()
        {
            _held = false;
            _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }

        // A repeat of a press while the button is held in it; a button no longer pressed (disabled, or removed meanwhile) stops.
        private void Repeat(int press)
        {
            if (!_held || _outside || press != _press)
            {
                return;
            }

            if (!_tree.Nodes.IsAlive(_node) || (_tree.Nodes.GetRef(_node).Pseudo & PseudoState.Pressed) == 0)
            {
                Release();
                return;
            }

            _repeated = true;
            _onRepeat();
        }

        // One press's timer state. The timer may fire on another thread: its work runs on the UI thread.
        private sealed class Press(RepeatButtonState button, int number)
        {
            public void Tick()
            {
                if (SynchronizationContext.Current != button._ui)
                {
                    button._ui!.Post(Fire, this);
                    return;
                }

                Repeat();
            }

            public void Repeat() => button.Repeat(number);
        }
    }
}
