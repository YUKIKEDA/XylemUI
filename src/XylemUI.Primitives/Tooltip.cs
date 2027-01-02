using System.Numerics;
using System.Runtime.CompilerServices;
using XylemUI.RecordTextSwitches.Primitives;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// When a tooltip shows and hides, where it goes, and how it moves (design §13.1, "Tooltip").
/// </summary>
public sealed record TooltipOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TooltipOptions";
        }

        var text = RecordText.Begin("TooltipOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets how long the pointer stays over the anchor before the tooltip shows; 400 ms by default, Windows' hover time. 0 shows it at
    /// once, as Flutter's tooltip does.
    /// </summary>
    public TimeSpan ShowDelay { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Gets how soon after another tooltip closed this one shows at once; 100 ms by default.
    /// </summary>
    public TimeSpan BetweenShowDelay { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Gets how long the pointer is away from both the anchor and the tooltip before the tooltip hides; 100 ms by default.
    /// </summary>
    public TimeSpan HideDelay { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Gets where the tooltip goes against its anchor; <see langword="null"/>, the default, puts it 20 px below the pointer.
    /// </summary>
    public PopupPlacement? Placement { get; init; }

    /// <summary>
    /// Gets how the tooltip comes in and leaves; <see langword="null"/> for at once.
    /// </summary>
    public ShowMotion? Motion { get; init; }
}

/// <content>
/// The tooltip (design §13.1, "Tooltip").
/// </content>
public static partial class Primitive
{
    // The tooltip shown in each window, and when the last one closed.
    private static readonly ConditionalWeakTable<UiWindow, TooltipWindow> Tooltips = [];

    // The anchors of each tree's tooltips, found by their node alone.
    private static readonly ConditionalWeakTable<UiTree, TooltipAnchors> TooltipAnchorsOf = [];

    /// <summary>
    /// Gets the key of the frame a theme puts each tooltip's content in (design §13.1, "Tooltip", "テーマの見た目"): a function that
    /// takes the content made when the tooltip shows and returns the node shown, which holds it.
    /// <see cref="Tooltip(Element, Func{Element}, TooltipOptions?)"/> reads the one provided where it is called; the default,
    /// <see langword="null"/>, shows the content as it is. WinUI's ToolTipService
    /// does the same: content that is not a ToolTip goes into a ToolTip of the theme's style (ToolTipService_Partial.cpp,
    /// ConvertToToolTip). The parts that make their own tooltips (the back button, the command bar's "More" button, and the tab
    /// strip's close and scroll buttons) take it too.
    /// </summary>
    public static Context<Func<Element, Element>?> TooltipFrame { get; } = new(null);

    /// <summary>
    /// Shows a tooltip for the node (design §13.1, "Tooltip"): after the pointer stays over it for <see cref="TooltipOptions.ShowDelay"/>,
    /// or at once when another tooltip closed shortly before, and at once on a long press of a touch or a pen. One tooltip shows in a
    /// window at a time. The pointer can move into it; it hides <see cref="TooltipOptions.HideDelay"/> after the pointer left both the
    /// node and the tooltip, on any press, on a wheel over either, on Esc, and when another popup opens. The content is made each
    /// time it shows, in the frame provided under <see cref="TooltipFrame"/> where this is called, if one is. A disabled node shows
    /// none, and the focus shows none.
    /// </summary>
    /// <param name="anchor">The node the tooltip is for.</param>
    /// <param name="content">The tooltip's content: its look, made each time it shows.</param>
    /// <param name="options">When it shows and hides, where it goes, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    /// <exception cref="InvalidOperationException">There is no current scope.</exception>
    public static Element Tooltip(this Element anchor, Func<Element> content, TooltipOptions? options = null) =>
        Tooltip(anchor, content, options, null);

    /// <summary>
    /// Shows a tooltip for the node that shows only while a value is true (a document tab's whole name while it is trimmed, design
    /// §13.1, "文書のタブの名前を切ること"): it shows after the delay while the pointer stays over the anchor, as any does, only while
    /// the value is true; the value turning false hides it, and turning true while the pointer is over the anchor starts the wait to
    /// show it. The content is made only when it shows.
    /// </summary>
    /// <param name="anchor">The node the tooltip is for.</param>
    /// <param name="content">The tooltip's content, made each time it shows.</param>
    /// <param name="options">When it shows and hides, where it goes, and how it moves; the defaults when <see langword="null"/>.</param>
    /// <param name="when">The value it shows under; <see langword="null"/> for always.</param>
    /// <returns>The same node, for the next call of the chain.</returns>
    internal static Element Tooltip(Element anchor, Func<Element> content, TooltipOptions? options, IReadOnlySignal<bool>? when)
    {
        ArgumentNullException.ThrowIfNull(content);
        UiTree tree = anchor.TreeOrThrow();
        RequireScope(nameof(Tooltip));
        var tooltip = new TooltipState(tree, anchor.Node, content, TooltipFrame.Use(), options ?? new TooltipOptions(), when);

        // The handlers only watch the anchor: a title's text with a tooltip in a title bar the tree draws still moves the window
        // (design §6.0.2, "Tooltip", decided in PR #1012's question 4).
        return anchor
            .OnPassive(PointerEventKind.Enter, EventPhase.Bubble, tooltip.AnchorEnter)
            .OnPassive(PointerEventKind.Leave, EventPhase.Bubble, tooltip.AnchorLeave)
            .OnPassive(PointerEventKind.Move, EventPhase.Bubble, tooltip.AnchorMove)
            .OnPassive(PointerEventKind.Down, EventPhase.Bubble, tooltip.Down)
            .OnPassive(PointerEventKind.Up, EventPhase.Bubble, tooltip.Up)
            .OnPassive(PointerEventKind.Cancel, EventPhase.Bubble, tooltip.Up)
            .OnPassive(PointerEventKind.Wheel, EventPhase.Bubble, tooltip.Wheel);
    }

    /// <summary>
    /// Returns whether a node of the subtree is the anchor of a tooltip: a theme gives a part its own tooltip only where the app gave
    /// the part's content none (a document tab's whole name, design §13.1, "文書のタブの名前を切ること").
    /// </summary>
    /// <param name="root">The subtree's root.</param>
    /// <returns><see langword="true"/> when a node of it has a tooltip.</returns>
    internal static bool HasTooltipUnder(Element root) =>
        root.Tree is { } tree
        && tree.Nodes.IsAlive(root.Node)
        && TooltipAnchorsOf.TryGetValue(tree, out TooltipAnchors? anchors)
        && anchors.Counts.Count > 0
        && HasTooltipUnder(tree, anchors.Counts, root.Node);

    private static bool HasTooltipUnder(UiTree tree, Dictionary<NodeHandle, int> anchors, NodeHandle node)
    {
        if (anchors.ContainsKey(node))
        {
            return true;
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            if (HasTooltipUnder(tree, anchors, child))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the text of a subtree's text nodes, in the tree's order with a space between them, leaving out the hidden subtrees
    /// and the icons: a part's whole name, which a tooltip shows when the part trims it.
    /// </summary>
    /// <param name="root">The subtree's root.</param>
    /// <returns>The text; empty for a node of no tree.</returns>
    internal static string TextUnder(Element root)
    {
        if (root.Tree is not { } tree || !tree.Nodes.IsAlive(root.Node))
        {
            return string.Empty;
        }

        var text = new System.Text.StringBuilder();
        IconsOf.TryGetValue(tree, out IconMarks? icons);
        TextUnder(tree, icons, root.Node, text);
        return text.ToString();
    }

    private static void TextUnder(UiTree tree, IconMarks? icons, NodeHandle node, System.Text.StringBuilder text)
    {
        ref UiNode n = ref tree.Nodes.GetRef(node);
        if (n.Layout.Style.Hidden || (icons is not null && icons.Contains(node, out _)))
        {
            return;
        }

        if (n.Text is { } leaf && leaf.Text.Length > 0)
        {
            if (text.Length > 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(leaf.Text);
        }

        for (NodeHandle child = tree.Nodes.GetRef(node).FirstChild; !child.IsNone; child = tree.Nodes.GetRef(child).NextSibling)
        {
            TextUnder(tree, icons, child, text);
        }
    }

    // Hides the tooltip shown for a node, if one is (a hold button pressed by Space, design §13.1, "The tooltip's mechanism").
    private static void HideTooltipOf(UiTree tree, NodeHandle anchor)
    {
        if (Tooltips.TryGetValue(tree.WindowOfPart(anchor), out TooltipWindow? window) && window.Shown is { } shown && shown.Anchor == anchor)
        {
            shown.Hide();
        }
    }

    private sealed class TooltipWindow
    {
        public TooltipState? Shown { get; set; }

        public long? LastClose { get; set; }
    }

    private sealed class TooltipAnchors
    {
        // Each anchor with the number of tooltips it holds.
        public Dictionary<NodeHandle, int> Counts { get; } = [];
    }

    // One tooltip: its popup, transient (design §7.3, "Nesting"), and the one timer that waits to show it, to hide it, or for a long
    // press. The timer runs on the window's clock and posts to the UI thread, as the caret's blink does; no frame runs while it waits.
    private sealed class TooltipState
    {
        private const float LongPressSlop = 18;

        private static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);
        private static readonly SendOrPostCallback Fire = static state => ((TooltipState)state!).Elapsed();

        private readonly UiTree _tree;
        private readonly NodeHandle _anchor;
        private readonly Func<Element> _content;
        private readonly Func<Element, Element>? _frame;
        private readonly TooltipOptions _options;
        private readonly IReadOnlySignal<bool>? _when;
        private readonly Signal<bool> _open = Signal.Create(false);
        private readonly PopupBlock _block;
        private readonly TooltipWindow _window;
        private readonly Dictionary<NodeHandle, int> _anchors;
        private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
        private ITimer? _timer;
        private Waiting _waiting;
        private TimeSpan _dueAt;
        private bool _overAnchor;
        private bool _overTip;
        private bool _pressing;
        private bool _shownByPress;
        private Vector2 _pointer;
        private Vector2 _pressedAt;

        public TooltipState(
            UiTree tree,
            NodeHandle anchor,
            Func<Element> content,
            Func<Element, Element>? frame,
            TooltipOptions options,
            IReadOnlySignal<bool>? when
        )
        {
            _tree = tree;
            _anchor = anchor;
            _content = content;
            _frame = frame;
            _options = options;
            _when = when;
            _window = Tooltips.GetValue(tree.WindowOfPart(anchor), static _ => new TooltipWindow());
            _anchors = TooltipAnchorsOf.GetValue(tree, static _ => new TooltipAnchors()).Counts;
            _anchors[anchor] = _anchors.GetValueOrDefault(anchor) + 1;
            _block = PopupBlock.Create(tree, anchor, _open, Render, new PopupOptions { IsTooltip = true, Motion = options.Motion });

            // The popup closes itself too (a press outside, Esc, a scroll, another popup opening): it writes false to the signal.
            _ = Effect.Create(() =>
            {
                if (!_open.Get())
                {
                    Closed();
                }
            });

            if (when is not null)
            {
                _ = Effect.Create(() =>
                {
                    if (!when.Get())
                    {
                        Hide();
                    }
                    else if (_overAnchor && !_open.Peek() && _waiting != Waiting.Show)
                    {
                        Wait(Waiting.Show, _options.ShowDelay);
                    }
                });
            }

            // A tick the timer posted before it was disposed finds nothing to wait for.
            Scope.OnCleanup(() =>
            {
                if (_anchors.GetValueOrDefault(_anchor) <= 1)
                {
                    _ = _anchors.Remove(_anchor);
                }
                else
                {
                    _anchors[_anchor]--;
                }

                _waiting = Waiting.None;
                _timer?.Dispose();
                _timer = null;
                if (_window.Shown == this)
                {
                    _window.Shown = null;
                }
            });
        }

        public NodeHandle Anchor => _anchor;

        private enum Waiting : byte
        {
            None,
            Show,
            Hide,
            LongPress,
        }

        // The pointer came over the anchor without a button down (a mouse, or a pen that hovers): the tooltip shows after the delay,
        // or at once when another shows or closed shortly before; a hide that waited stops.
        public void AnchorEnter(in PointerEvent e)
        {
            if (e.PointerType == PointerType.Touch || e.Buttons != PointerButtons.None)
            {
                return;
            }

            _overAnchor = true;
            _pointer = e.Position;
            if (_open.Peek())
            {
                Stop(Waiting.Hide);
                return;
            }

            if (
                _window.Shown is not null
                || (_window.LastClose is { } closed && _tree.WindowOfPart(_anchor).Time.GetElapsedTime(closed) <= _options.BetweenShowDelay)
            )
            {
                _ = Show(_pointer);
                return;
            }

            Wait(Waiting.Show, _options.ShowDelay);
        }

        public void AnchorLeave(in PointerEvent e)
        {
            if (e.PointerType == PointerType.Touch)
            {
                return;
            }

            _overAnchor = false;
            Stop(Waiting.Show);
            LeftBoth();
        }

        // The pointer's place, where the tooltip shows; a touch or a pen that moves past the slop is no long press.
        public void AnchorMove(in PointerEvent e)
        {
            if (_pressing)
            {
                if (Vector2.Distance(e.Position, _pressedAt) > LongPressSlop)
                {
                    _pressing = false;
                    Stop(Waiting.LongPress);
                }

                return;
            }

            if (e.Buttons == PointerButtons.None)
            {
                _pointer = e.Position;
            }
        }

        // Any press hides the tooltip; a touch's or a pen's starts a long press, unless it holds a hold button, whose own press it is
        // (design §13.1, "The tooltip's mechanism"), or its long press opens a context menu, which shows alone (design §7, "Gestures",
        // decision 16).
        public void Down(in PointerEvent e)
        {
            HideAtPress();
            if (
                e.PointerType is PointerType.Touch or PointerType.Pen
                && !UnderHoldButton(_tree, e.TargetNode, _anchor)
                && !UnderContextMenu(_tree, e.TargetNode)
            )
            {
                _pressing = true;
                _pressedAt = e.Position;
                Wait(Waiting.LongPress, LongPress);
            }
        }

        // The release ends a long press, and hides the tooltip it showed; so does a cancel, after which no release comes (a scroll
        // took the touch, or the window lost its capture).
        public void Up(in PointerEvent e)
        {
            if (!_pressing && !_shownByPress)
            {
                return;
            }

            _pressing = false;
            Stop(Waiting.LongPress);
            if (_shownByPress)
            {
                Hide();
            }
        }

        public void Wheel(in PointerEvent e) => Hide();

        // The tooltip's content, in the theme's frame if one was provided, in a box that follows the pointer over it; the box is a
        // tooltip by default, under the app's information.
        private Element Render()
        {
            Element content = _content();
            Element box = Box(_frame is null ? content : _frame(content))
                .On(PointerEventKind.Enter, EventPhase.Bubble, TipEnter)
                .On(PointerEventKind.Leave, EventPhase.Bubble, TipLeave)
                .On(PointerEventKind.Down, EventPhase.Bubble, TipDown)
                .On(PointerEventKind.Wheel, EventPhase.Bubble, Wheel);
            box.Tree!.SetPartAccessibility(box.Node, Roles.ToolTip);
            return box;
        }

        // A press on the tooltip hides it, and starts no long press (that is the anchor's).
        private void TipDown(in PointerEvent e) => HideAtPress();

        // Not while the developer tools keep the popups open (design §12.6, "画面で選ぶ").
        private void HideAtPress()
        {
            if (!_tree.WindowOfPart(_anchor).Popups.KeepsOpen)
            {
                Hide();
            }
        }

        private void TipEnter(in PointerEvent e)
        {
            _overTip = true;
            Stop(Waiting.Hide);
        }

        private void TipLeave(in PointerEvent e)
        {
            _overTip = false;
            LeftBoth();
        }

        private void LeftBoth()
        {
            if (!_overAnchor && !_overTip && _open.Peek() && !_shownByPress && !_tree.WindowOfPart(_anchor).Popups.KeepsOpen)
            {
                Wait(Waiting.Hide, _options.HideDelay);
            }
        }

        // Shows the tooltip at a point of the window, or against the anchor with a placement given; the one shown elsewhere hides. A
        // hold button held now shows none (design §13.1, "The tooltip's mechanism"). Returns whether it showed.
        private bool Show(Vector2 at)
        {
            Stop(_waiting);
            if (IsHeldHoldButton(_tree, _anchor) || !Allowed())
            {
                return false;
            }

            if (_window.Shown is { } other && other != this)
            {
                other.Hide();
            }

            PopupPlacement placement = _options.Placement ?? PopupPlacement.AtPoint(at + new Vector2(0, 20));
            _block.Options = _block.Options with { Placement = placement };
            _window.Shown = this;
            _open.Set(true);
            return true;
        }

        // Whether the value the tooltip shows under allows it, read without tracking: a timer's tick or a handler may run inside
        // an effect that would take the read as its own.
        private bool Allowed()
        {
            if (_when is null)
            {
                return true;
            }

            Computation? running = ReactiveRuntime.Current;
            ReactiveRuntime.Current = null;
            try
            {
                return _when.Get();
            }
            finally
            {
                ReactiveRuntime.Current = running;
            }
        }

        public void Hide()
        {
            Stop(_waiting);
            _shownByPress = false;
            if (_open.Peek())
            {
                _open.Set(false);
            }
        }

        // The popup closed, by the tooltip or by itself: the window remembers when, for the next tooltip's delay.
        private void Closed()
        {
            _overTip = false;
            _shownByPress = false;
            if (_window.Shown == this)
            {
                _window.Shown = null;
                _window.LastClose = _tree.WindowOfPart(_anchor).Time.GetTimestamp();
            }
        }

        // Waits on the timer; a delay of 0 does not wait (Flutter's tooltip shows at once by default).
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
                    .Time.CreateTimer(static state => ((TooltipState)state!).Tick(), this, delay, Timeout.InfiniteTimeSpan);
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
                case Waiting.Show when _overAnchor:
                    _ = Show(_pointer);
                    break;
                case Waiting.Hide when !_overAnchor && !_overTip:
                    Hide();
                    break;
                case Waiting.LongPress when _pressing:
                    _shownByPress = Show(_pressedAt);
                    break;
            }
        }
    }
}
