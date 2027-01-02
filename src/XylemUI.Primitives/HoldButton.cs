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
    /// <exception cref="ArgumentException">The content is no node, is of another window, or has a parent.</exception>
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

    // One hold button: while it is held, it is in the window's animations (design §2.14, "The frame clock"), and each frame writes the
    // progress at the frame's time and acts on the first frame at or past the delay. No timer waits for the delay: the OS rounds a
    // timer's tick to its timer resolution (15.6 ms by default on Windows), so a timer would act up to a tick after the frame that
    // showed the progress at 1, and its tick would have to be posted to the UI thread (design §13.1, "The frame clock").
    private sealed class HoldButtonState : Ticking
    {
        private readonly Action _onActivated;
        private readonly Signal<double>? _progress;
        private readonly TimeSpan _delay;
        private readonly UiTree _tree;
        private readonly NodeHandle _node;
        private TimeSpan _start;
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

            // The progress is not written while the scope goes.
            Scope.OnCleanup(() =>
            {
                _ = buttons.Remove(_node);
                Holding = false;
                LeaveClock();
            });
            Element = box.On(PointerEventKind.Down, EventPhase.Bubble, PointerDown)
                .On(PointerEventKind.Up, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Cancel, EventPhase.Bubble, PointerUp)
                .On(PointerEventKind.Leave, EventPhase.Bubble, PointerLeave)
                .On(PointerEventKind.Click, EventPhase.Bubble, Click)
                .On(PointerEventKind.LongPress, EventPhase.Bubble, KeepThePress)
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

            // The delay passed: the progress is 1, the frames stop, and it acts once.
            TimeSpan held = now - _start;
            if (held >= _delay)
            {
                _activated = true;
                _progress?.Set(1);
                _onActivated();
                return false;
            }

            _progress?.Set(Math.Max(held.Ticks, 0) / (double)_delay.Ticks);
            return true;
        }

        // A touch's or a pen's long press of the button is its hold: it goes no further, so that a context menu around the button
        // does not open and take the press (design §7, "Gestures", decision 17).
        private static void KeepThePress(in PointerEvent e) => e.StopPropagation();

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
                _tree.PressByKey(_node, on: true);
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

        // Starts the hold: the frames that write the progress and act at the delay. Its own tooltip, if one shows, hides, as on a
        // pointer's press: the button shows none while it is held (design §13.1, "Tooltip").
        private void Hold()
        {
            Holding = true;
            _activated = false;
            _start = _tree.WindowOfPart(_node).Time.GetElapsedTime(0);
            _progress?.Set(0);
            HideTooltipOf(_tree, _node);
            _tree.WindowOfPart(_node).Animations.Add(this);
        }

        private bool Pressed() => _tree.Nodes.IsAlive(_node) && (_tree.WrittenStatesOf(_node) & PseudoState.Pressed) != 0;

        // Ends the hold, by a release or anything that stands for one: the progress goes back to 0.
        private void Stop()
        {
            bool was = Holding;
            Holding = false;
            _activated = false;
            _byPointer = false;
            LeaveClock();
            if (_spaceDown)
            {
                _spaceDown = false;
                if (_tree.Nodes.IsAlive(_node))
                {
                    _tree.PressByKey(_node, on: false);
                }
            }

            if (was)
            {
                _progress?.Set(0);
            }
        }
    }
}
