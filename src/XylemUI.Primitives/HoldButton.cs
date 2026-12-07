using System.Runtime.CompilerServices;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The hold button (design §13.1, "The hold button").
/// </content>
public static partial class Primitive
{
    // The hold buttons of each window, which its tooltips read (design §13.1, "The tooltip's mechanism").
    private static readonly ConditionalWeakTable<UiTree, HoldButtonTable> HoldButtons = [];

    /// <summary>
    /// Makes a hold button (design §13.1, "The hold button"): a button that acts once it was held for
    /// <see cref="HoldButtonOptions.Delay"/>, by the left button, a touch, a pen, or Space. While it is held, it writes how far it is,
    /// from 0 to 1, to <paramref name="progress"/> on each frame; at 1 it runs <paramref name="onActivated"/> once and stays at 1 until
    /// it is released. Released before, or left by the pointer, or taken by a scroll container, it goes back to 0. Its access text's
    /// key and assistive technology run it at once and write no progress. It takes no Enter, and shows no tooltip of its own while it
    /// is held. It has the pressed pseudo-state while it is held, and no look.
    /// </summary>
    /// <param name="content">The content: a node of the current tree with no parent.</param>
    /// <param name="onActivated">What it runs when it acts, in the scope current now.</param>
    /// <param name="progress">Where it writes how far it is; none when <see langword="null"/>.</param>
    /// <param name="options">How long it is held; 3000 ms when <see langword="null"/>.</param>
    /// <returns>The hold button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    /// <exception cref="ArgumentException">The content is no node, is of another tree, or has a parent.</exception>
    public static Element HoldButton(Element content, Action onActivated, Signal<double>? progress = null, HoldButtonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(onActivated);
        RequireScope(nameof(HoldButton));
        return new HoldButtonState(content, onActivated, progress, (options ?? new HoldButtonOptions()).Delay).Element;
    }

    /// <summary>
    /// Makes a hold button whose content is a text (<see cref="Elements.Text(string)"/>).
    /// </summary>
    /// <param name="label">The text.</param>
    /// <param name="onActivated">What it runs when it acts, in the scope current now.</param>
    /// <param name="progress">Where it writes how far it is; none when <see langword="null"/>.</param>
    /// <param name="options">How long it is held; 3000 ms when <see langword="null"/>.</param>
    /// <returns>The hold button.</returns>
    /// <exception cref="InvalidOperationException">No window's root function is running, or there is no current scope.</exception>
    public static Element HoldButton(string label, Action onActivated, Signal<double>? progress = null, HoldButtonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(onActivated);
        return HoldButton(Elements.Text(label), onActivated, progress, options);
    }

    // Whether a node or an ancestor of it, up to a top node, is a hold button: a tooltip starts no long press there.
    private static bool UnderHoldButton(UiTree tree, NodeHandle node, NodeHandle top)
    {
        if (!HoldButtons.TryGetValue(tree, out HoldButtonTable? table) || table.Buttons.Count == 0)
        {
            return false;
        }

        for (NodeHandle at = node; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
        {
            if (table.Buttons.ContainsKey(at))
            {
                return true;
            }

            if (at == top)
            {
                break;
            }
        }

        return false;
    }

    // Whether a node is a hold button held now: its tooltip does not show.
    private static bool IsHeldHoldButton(UiTree tree, NodeHandle node) =>
        HoldButtons.TryGetValue(tree, out HoldButtonTable? table) && table.Buttons.TryGetValue(node, out HoldButtonState? button) && button.Holding;

    // The hold buttons of one window. A value of a ConditionalWeakTable is a class of our own whose constructor is not public: the
    // table keeps the public parameterless constructor of its value's type for reflection, and a Dictionary's would keep what it
    // drags in, in every app that makes a hold button (.cursor/rules/aot.mdc).
    private sealed class HoldButtonTable
    {
        internal HoldButtonTable() { }

        internal Dictionary<NodeHandle, HoldButtonState> Buttons { get; } = [];
    }

    // One hold button: the timer that waits for the delay on the window's clock and posts to the UI thread, and the frames that write
    // the progress while it is held (design §2.14, as an animation runs them). Each press makes its own timer, whose state carries the
    // press's number, so that a tick one press posted and the UI thread runs after the next press began does not act for that one.
    private sealed class HoldButtonState : Ticking
    {
        private static readonly TimerCallback Due = static state => ((Press)state!).Due();
        private static readonly SendOrPostCallback Fire = static state => ((Press)state!).Activate();

        private readonly Action _onActivated;
        private readonly Signal<double>? _progress;
        private readonly TimeSpan _delay;
        private readonly UiTree _tree;
        private readonly NodeHandle _node;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private ITimer? _timer;
        private int _press;
        private long _start;
        private bool _byPointer;
        private bool _spaceDown;
        private bool _activated;

        public HoldButtonState(Element content, Action onActivated, Signal<double>? progress, TimeSpan delay)
        {
            (_onActivated, _progress, _delay) = (onActivated, progress, delay);
            Element box = Box(content).Focusable();
            (_tree, _node) = (box.Tree!, box.Node);
            _tree.SetPartAccessibility(_node, Roles.Button);

            // An access text in the content clicks the button, which acts at once (design §13.1, "Access keys").
            RegisterHost(_tree, _node, ButtonHost.Instance);
            Dictionary<NodeHandle, HoldButtonState> buttons = HoldButtons.GetValue(_tree, static _ => new HoldButtonTable()).Buttons;
            buttons[_node] = this;

            // A tick the timer posted before it was disposed finds the button released; the progress is not written while the scope
            // goes.
            Scope.OnCleanup(() =>
            {
                _ = buttons.Remove(_node);
                Holding = false;
                _tree.Animations.Remove(this);
                _timer?.Dispose();
                _timer = null;
            });
            Element = box.On(PointerEventKind.Down, EventPhase.Bubble, PointerDown)
                .On(PointerEventKind.Up, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Leave, EventPhase.Bubble, PointerLeave)
                .On(PointerEventKind.Click, EventPhase.Bubble, Click)
                .On(KeyEventKind.Down, EventPhase.Bubble, KeyDown)
                .On(KeyEventKind.Up, EventPhase.Bubble, KeyUp)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusOut);
        }

        public Element Element { get; }

        // Whether the button is held now.
        public bool Holding { get; private set; }

        internal override bool Tick(TimeSpan now)
        {
            if (!Holding || _activated)
            {
                return false;
            }

            // A button disabled while it is held loses its pressed state, and is released.
            if (!Pressed())
            {
                Stop();
                return false;
            }

            double done = _tree.Time.GetElapsedTime(_start).Ticks / (double)_delay.Ticks;
            _progress?.Set(Math.Min(done, 1));
            return true;
        }

        private void PointerDown(in PointerEvent e)
        {
            if (e.Button == PointerButton.Left && !Holding)
            {
                _byPointer = true;
                Hold();
            }
        }

        private void PointerUp(in PointerEvent e)
        {
            if (_byPointer && (e.Kind == PointerEventKind.Cancel || e.Button == PointerButton.Left))
            {
                Stop();
            }
        }

        // The pointer that left the button before it acted releases it, as Qt Quick's button does (design §13.1, question 22); after
        // it acted, the progress stays at 1 until the release.
        private void PointerLeave(in PointerEvent e)
        {
            if (_byPointer && !_activated && e.TargetNode == _node)
            {
                Stop();
            }
        }

        // A click with no count (the access key's, assistive technology's) acts at once and writes no progress; the pointer's click
        // does nothing, as the time decides.
        private void Click(in PointerEvent e)
        {
            if (e.ClickCount == 0)
            {
                _onActivated();
            }
        }

        // Space holds it; a down of the OS's repeat does nothing more. Enter is not the button's (design §13.1, question 14).
        private void KeyDown(in KeyEvent e)
        {
            if (e.TargetNode != _node || e.Modifiers != KeyModifiers.None || e.Key != Key.Space)
            {
                return;
            }

            e.StopPropagation();
            if (!e.IsRepeat && !Holding)
            {
                _spaceDown = true;
                _tree.SetPseudoState(_node, PseudoState.Pressed, on: true);
                Hold();
            }
        }

        private void KeyUp(in KeyEvent e)
        {
            if (e.TargetNode != _node || e.Key != Key.Space || !_spaceDown)
            {
                return;
            }

            e.StopPropagation();
            Stop();
        }

        private void FocusOut(in FocusEvent e)
        {
            if (e.TargetNode == _node && _spaceDown)
            {
                Stop();
            }
        }

        // Starts the hold: the timer for the delay, and the frames for the progress. Its own tooltip, if one shows, hides, as on a
        // pointer's press: the button shows none while it is held (design §13.1, "Tooltip").
        private void Hold()
        {
            Holding = true;
            _activated = false;
            _start = _tree.Time.GetTimestamp();
            _progress?.Set(0);
            HideTooltipOf(_tree, _node);
            if (_ui is null)
            {
                return;
            }

            _timer?.Dispose();
            _timer = _tree.Time.CreateTimer(Due, new Press(this, ++_press), _delay, Timeout.InfiniteTimeSpan);
            _tree.Animations.Add(this);
        }

        private bool Pressed() => _tree.Nodes.IsAlive(_node) && (_tree.Nodes.GetRef(_node).Pseudo & PseudoState.Pressed) != 0;

        // Ends the hold, by a release or anything that stands for one: the progress goes back to 0.
        private void Stop()
        {
            bool was = Holding;
            Holding = false;
            _activated = false;
            _byPointer = false;
            _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _tree.Animations.Remove(this);
            if (_spaceDown)
            {
                _spaceDown = false;
                if (_tree.Nodes.IsAlive(_node))
                {
                    _tree.SetPseudoState(_node, PseudoState.Pressed, on: false);
                }
            }

            if (was)
            {
                _progress?.Set(0);
            }
        }

        // The delay of a press passed while it is held in it: the progress is 1, the frames stop, and it acts once. A button no longer
        // pressed (disabled meanwhile) stops instead.
        private void Activate(int press)
        {
            if (!Holding || _activated || press != _press)
            {
                return;
            }

            if (!Pressed())
            {
                Stop();
                return;
            }

            _activated = true;
            _tree.Animations.Remove(this);
            _progress?.Set(1);
            _onActivated();
        }

        // One press's timer state. The timer may fire on another thread: its work runs on the UI thread.
        private sealed class Press(HoldButtonState button, int number)
        {
            public void Due()
            {
                if (SynchronizationContext.Current != button._ui)
                {
                    button._ui!.Post(Fire, this);
                    return;
                }

                Activate();
            }

            public void Activate() => button.Activate(number);
        }
    }
}
