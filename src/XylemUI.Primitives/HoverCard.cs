using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// When a hover card opens and closes, where it goes, and how it moves (design §13.1, "The dialog and flyout group", "Hover card").
/// </summary>
public sealed record HoverCardOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "HoverCardOptions";
        }

        var text = RecordText.Begin("HoverCardOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets how long the pointer stays over the anchor, or the keyboard's focus on it, before the card opens; 400 ms by default, as
    /// a tooltip's.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public TimeSpan OpenDelay
    {
        get;
        init => field = CheckDelay(value, nameof(OpenDelay));
    } = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Gets how long after the pointer and the focus left both the anchor and the card the card closes; 500 ms by default, as
    /// Fluent v9's popover.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public TimeSpan CloseDelay
    {
        get;
        init => field = CheckDelay(value, nameof(CloseDelay));
    } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Gets where the card goes against its anchor; below it from the left edge by default.
    /// </summary>
    public PopupPlacement Placement { get; init; } = PopupPlacement.Below;

    /// <summary>
    /// Gets how the card comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }

    private static TimeSpan CheckDelay(TimeSpan value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, name);
        return value;
    }
}

/// <content>
/// The hover card (design §13.1, "The dialog and flyout group", "Hover card").
/// </content>
public static partial class Primitive
{
    // The open hover card of each window: one at a time (PR #1067's question 7).
    private static readonly ConditionalWeakTable<UiWindow, HoverCardWindow> HoverCards = [];

    /// <summary>
    /// Shows a card for the node (design §13.1, "The dialog and flyout group", "Hover card"): <see cref="HoverCardOptions.OpenDelay"/>
    /// after the pointer came over the node, or after the keyboard moved the focus to it; a press on the node stops that wait, and the
    /// focus a press moves to it does not start one. The card closes
    /// <see cref="HoverCardOptions.CloseDelay"/> after the pointer and the focus left both the node and the card; coming back to
    /// either before then keeps it. It takes no focus when it opens (a popup of <see cref="PopupShowMode.Transient"/>, design §7.3):
    /// Tab and F6 reach its content, and the focus that enters it comes back to where it was when it closes. Esc, a press outside it
    /// (which goes on to the node under it), the window's deactivation, and a scroll close it; the focus that comes back to the node
    /// then does not open it again until the focus leaves the node or the pointer comes onto it. One card shows in a window at a time:
    /// another node's card closes it. Assistive technology reads a group. The content is made each time it opens, and is its look.
    /// </summary>
    /// <param name="anchor">The node the card is for.</param>
    /// <param name="content">The card's content: a node of the same window with no parent.</param>
    /// <param name="options">When it opens and closes, where it goes, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element HoverCard(this Element anchor, Func<Element> content, HoverCardOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        UiTree tree = anchor.TreeOrThrow();
        RequireScope(nameof(HoverCard));
        var card = new HoverCardState(tree, anchor.Node, content, options ?? new HoverCardOptions());
        return anchor
            .OnPassive(PointerEventKind.Enter, EventPhase.Bubble, card.AnchorEnter)
            .OnPassive(PointerEventKind.Leave, EventPhase.Bubble, card.AnchorLeave)
            .OnPassive(PointerEventKind.Down, EventPhase.Bubble, card.AnchorDown)
            .On(FocusEventKind.FocusIn, EventPhase.Bubble, card.AnchorFocusIn)
            .On(FocusEventKind.FocusOut, EventPhase.Bubble, card.AnchorFocusOut);
    }

    private sealed class HoverCardWindow
    {
        public HoverCardState? Shown { get; set; }
    }

    // One hover card: its popup, which takes no focus, and the one timer that waits to open or to close it. The timer runs on the
    // window's clock and posts to the UI thread, as a tooltip's does; no frame runs while it waits.
    private sealed class HoverCardState
    {
        private static readonly SendOrPostCallback Fire = static state => ((HoverCardState)state!).Elapsed();

        private readonly UiTree _tree;
        private readonly NodeHandle _anchor;
        private readonly Func<Element> _content;
        private readonly HoverCardOptions _options;
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly HoverCardWindow _window;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private ITimer? _timer;
        private Waiting _waiting;
        private TimeSpan _dueAt;
        private bool _overAnchor;
        private bool _overCard;
        private bool _focusOnAnchor;
        private bool _focusInCard;

        // The keyboard's focus was on the anchor when the window stopped being active.
        private bool _focusLeftWithWindow;

        // The card closed while the focus was on the anchor or in it: the focus that comes back to the anchor when it closes does
        // not open it again. The focus leaving the anchor, or the pointer coming onto it, ends this.
        private bool _closedNearFocus;

        public HoverCardState(UiTree tree, NodeHandle anchor, Func<Element> content, HoverCardOptions options)
        {
            _tree = tree;
            _anchor = anchor;
            _content = content;
            _options = options;
            _window = HoverCards.GetValue(tree.WindowOfPart(anchor), static _ => new HoverCardWindow());
            _ = PopupBlock.Create(
                tree,
                anchor,
                _open,
                Render,
                new PopupOptions
                {
                    Placement = options.Placement,
                    Motion = options.Motion,
                    ShowMode = PopupShowMode.Transient,
                    IsLightDismissEnabled = true,
                }
            );

            // The popup closes itself too (Esc, a press outside, the window's deactivation, a scroll): it writes false to the signal.
            _ = Effect.Create(() =>
            {
                if (!_open.Get())
                {
                    Closed();
                }
            });

            // A tick the timer posted before it was disposed finds nothing to wait for.
            Scope.OnCleanup(() =>
            {
                _waiting = Waiting.None;
                _timer?.Dispose();
                _timer = null;
                if (_window.Shown == this)
                {
                    _window.Shown = null;
                }
            });
        }

        private enum Waiting : byte
        {
            None,
            Open,
            Close,
        }

        // The pointer came over the anchor, which ends the mark of a card closed near the focus; without a button down, the card
        // opens after the delay, and a close that waited stops.
        public void AnchorEnter(in PointerEvent e)
        {
            _closedNearFocus = false;
            if (e.PointerType == PointerType.Touch || e.Buttons != PointerButtons.None)
            {
                return;
            }

            _overAnchor = true;
            Approached();
        }

        // A press on the anchor stops a wait to open, as a tooltip's does; the pointer coming onto it again starts one.
        public void AnchorDown(in PointerEvent e) => Stop(Waiting.Open);

        public void AnchorLeave(in PointerEvent e)
        {
            if (e.PointerType == PointerType.Touch)
            {
                return;
            }

            _overAnchor = false;
            LeftBoth();
        }

        // The keyboard's focus came to the anchor (WCAG 2.2's 1.4.13): the card opens after the delay too. A press's focus does not,
        // nor does the focus that comes back when the window is active again: the user did not move it.
        public void AnchorFocusIn(in FocusEvent e)
        {
            if (e.IsWindowReturn)
            {
                _focusOnAnchor = _focusLeftWithWindow;
                return;
            }

            if (!_tree.WindowOfPart(_anchor).Focus.LastInputWasKeyboard)
            {
                return;
            }

            _focusOnAnchor = true;
            if (!_closedNearFocus)
            {
                Approached();
            }
        }

        public void AnchorFocusOut(in FocusEvent e)
        {
            _focusLeftWithWindow = _focusOnAnchor && !_tree.WindowOfPart(_anchor).Focus.IsWindowActive;
            _focusOnAnchor = false;
            _closedNearFocus = false;
            LeftBoth();
        }

        // The card's content, in a box that follows the pointer and the focus over it; a group to assistive technology.
        private Element Render()
        {
            Element box = Box(_content())
                .On(PointerEventKind.Enter, EventPhase.Bubble, CardEnter)
                .On(PointerEventKind.Leave, EventPhase.Bubble, CardLeave)
                .On(FocusEventKind.FocusIn, EventPhase.Bubble, CardFocusIn)
                .On(FocusEventKind.FocusOut, EventPhase.Bubble, CardFocusOut);
            box.Tree!.SetPartAccessibility(box.Node, new AccessibilityInfo { Role = SemanticsRole.Group });
            return box;
        }

        private void CardEnter(in PointerEvent e)
        {
            _overCard = true;
            Stop(Waiting.Close);
        }

        private void CardLeave(in PointerEvent e)
        {
            _overCard = false;
            LeftBoth();
        }

        private void CardFocusIn(in FocusEvent e)
        {
            _focusInCard = true;
            Stop(Waiting.Close);
        }

        // The focus left a node of the card; it may be moving to another of them, whose focus-in comes next and stops the close.
        private void CardFocusOut(in FocusEvent e)
        {
            _focusInCard = false;
            LeftBoth();
        }

        private bool Near => _overAnchor || _overCard || _focusOnAnchor || _focusInCard;

        private void Approached()
        {
            if (_open.Peek())
            {
                Stop(Waiting.Close);
                return;
            }

            Wait(Waiting.Open, _options.OpenDelay);
        }

        private void LeftBoth()
        {
            if (Near)
            {
                return;
            }

            if (_open.Peek())
            {
                Wait(Waiting.Close, _options.CloseDelay);
            }
            else
            {
                Stop(Waiting.Open);
            }
        }

        // Opens the card; the one of another node in the window closes.
        private void Open()
        {
            if (_window.Shown is { } other && other != this)
            {
                other.Close();
            }

            _window.Shown = this;
            _open.Set(true);
        }

        private void Close()
        {
            Stop(_waiting);
            if (_open.Peek())
            {
                _open.Set(false);
            }
        }

        // The popup closed, by the card or by itself.
        private void Closed()
        {
            Stop(_waiting);
            _closedNearFocus = _focusOnAnchor || _focusInCard;
            _overCard = false;
            _focusInCard = false;
            if (_window.Shown == this)
            {
                _window.Shown = null;
            }
        }

        // Waits on the timer; a delay of 0 does not wait.
        private void Wait(Waiting waiting, TimeSpan delay)
        {
            _waiting = waiting;
            _dueAt = Now + delay;
            if (delay <= TimeSpan.Zero)
            {
                Elapsed();
                return;
            }

            if (_ui is null)
            {
                _waiting = Waiting.None;
                return;
            }

            if (_timer is null)
            {
                _timer = _tree
                    .WindowOfPart(_anchor)
                    .Time.CreateTimer(static state => ((HoverCardState)state!).Tick(), this, delay, Timeout.InfiniteTimeSpan);
            }
            else
            {
                _ = _timer.Change(delay, Timeout.InfiniteTimeSpan);
            }
        }

        private void Stop(Waiting waiting)
        {
            if (waiting != Waiting.None && _waiting == waiting)
            {
                _waiting = Waiting.None;
                _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
        }

        private TimeSpan Now => _tree.WindowOfPart(_anchor).Time.GetElapsedTime(0);

        // The timer may fire on another thread: its work runs on the UI thread.
        private void Tick()
        {
            if (SynchronizationContext.Current != _ui)
            {
                _ui!.Post(Fire, this);
                return;
            }

            Elapsed();
        }

        // A callback posted before this wait started finds time left, and waits for it.
        private void Elapsed()
        {
            if (_waiting != Waiting.None && TimerWait.Left(_dueAt, Now) is { } left)
            {
                Wait(_waiting, left);
                return;
            }

            Waiting waiting = _waiting;
            _waiting = Waiting.None;
            switch (waiting)
            {
                case Waiting.Open when Near:
                    Open();
                    break;
                case Waiting.Close when !Near:
                    Close();
                    break;
            }
        }
    }
}
