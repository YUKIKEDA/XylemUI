using System.Runtime.CompilerServices;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <summary>
/// A window's one queue of toasts (design §13.1, "The status and notification group", "Toast"; decided in the 11th round): one toast
/// shows at a time, and the others wait in the order they were shown, as Flutter's <c>ScaffoldMessenger</c> queues its snack bars
/// (<c>material/scaffold.dart</c>, lines 198 to 199). The next one shows once the one before has left, after its motion.
/// </summary>
internal sealed class ToastQueue
{
    private static readonly ConditionalWeakTable<UiTree, ToastQueue> Queues = new();
    private static readonly SendOrPostCallback ShowNextPosted = static state => ((ToastQueue)state!).ShowNext();

    private readonly List<Toast> _waiting = [];
    private Toast? _shown;
    private bool _posted;

    /// <summary>
    /// Returns the queue of a window's tree, made the first time.
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    /// <returns>The queue.</returns>
    public static ToastQueue Of(UiTree tree) => Queues.GetValue(tree, static _ => new ToastQueue());

    /// <summary>
    /// Adds a toast at the end of the queue and shows it when no other shows; a toast with the same key that shows or waits is
    /// returned in its place (design §13.1, PR #1303's question 7).
    /// </summary>
    /// <param name="host">The host that shows it.</param>
    /// <param name="request">The toast.</param>
    /// <param name="ui">The UI thread's synchronization context.</param>
    /// <returns>The toast's handle.</returns>
    public ToastHandle Add(ToastHost host, ToastRequest request, SynchronizationContext ui)
    {
        if (request.Key is { } key)
        {
            if (_shown is { IsShowing: true } shown && shown.Key == key)
            {
                return shown.Handle;
            }

            foreach (Toast waiting in _waiting)
            {
                if (waiting.Key == key)
                {
                    return waiting.Handle;
                }
            }
        }

        var toast = new Toast(this, host, request, ui);
        _waiting.Add(toast);
        if (_shown is null)
        {
            ShowNext();
        }

        return toast.Handle;
    }

    /// <summary>
    /// Takes a toast that has not shown out of the queue.
    /// </summary>
    /// <param name="toast">The toast.</param>
    public void Remove(Toast toast) => _ = _waiting.Remove(toast);

    /// <summary>
    /// Closes the toast that shows and every one that waits.
    /// </summary>
    public void CloseAll()
    {
        Toast[] waiting = [.. _waiting];
        _waiting.Clear();
        foreach (Toast toast in waiting)
        {
            toast.Close();
        }

        _shown?.Close();
    }

    /// <summary>
    /// Closes the toasts of a host whose scope is disposed: the ones that wait leave the queue; the one that shows has gone with its
    /// scope, which is under the host's.
    /// </summary>
    /// <param name="host">The host.</param>
    public void CloseOf(ToastHost host)
    {
        for (int i = _waiting.Count - 1; i >= 0; i--)
        {
            if (_waiting[i].Host == host)
            {
                Toast toast = _waiting[i];
                _waiting.RemoveAt(i);
                toast.Close();
            }
        }

        if (_shown?.Host == host)
        {
            _shown.Close();
        }
    }

    /// <summary>
    /// Tells that the toast that showed has left, its scope disposed: the next one shows after the work that disposed it, through
    /// the UI thread's queue, so that a window or a scope being disposed does not open another toast in the middle of it.
    /// </summary>
    /// <param name="toast">The toast.</param>
    /// <param name="ui">The UI thread's synchronization context.</param>
    public void Left(Toast toast, SynchronizationContext ui)
    {
        if (_shown != toast)
        {
            return;
        }

        _shown = null;
        if (_waiting.Count > 0 && !_posted)
        {
            _posted = true;
            ui.Post(ShowNextPosted, this);
        }
    }

    // Shows the first toast that waits and whose host's scope is alive; the others are closed.
    private void ShowNext()
    {
        _posted = false;
        while (_shown is null && _waiting.Count > 0)
        {
            Toast next = _waiting[0];
            _waiting.RemoveAt(0);
            if (next.Start())
            {
                _shown = next;
            }
        }
    }
}

/// <summary>
/// One toast (design §13.1, "Toast"): it waits in its window's queue, then shows in a popup of the kind that takes no focus, against
/// the window's root, until it closes. Its time runs on the window's clock and posts to the UI thread, as a hover card's does: no
/// frame runs while it waits.
/// </summary>
internal sealed class Toast
{
    // zed's MINIMUM_RESUME_DURATION (crates/workspace/src/toast_layer.rs, line 16): the time left when a toast's time goes on again,
    // at least, so that a toast does not close as the pointer leaves it (design §13.1, PR #1303's question 2).
    private static readonly TimeSpan MinimumResume = TimeSpan.FromMilliseconds(800);
    private static readonly SendOrPostCallback ElapsedPosted = static state => ((Toast)state!).Elapsed();

    private readonly ToastQueue _queue;
    private readonly ToastRequest _request;
    private readonly SynchronizationContext _ui;
    private readonly Signal<bool> _open = Signal.Create(true);
    private ScopeHandle _scope;
    private ITimer? _timer;
    private State _state;

    // The time left, counted while the toast is not paused; null for a toast that does not close by itself.
    private TimeSpan? _left;
    private long _since;
    private bool _counting;
    private bool _paused;
    private bool _hovered;
    private bool _focused;
    private bool _inactive;
    private bool _behindModal;

    // The box that holds the panel, whose focus within tells whether the focus is in the toast.
    private NodeHandle _box;

    /// <summary>
    /// Initializes a new instance of the <see cref="Toast"/> class, waiting.
    /// </summary>
    /// <param name="queue">The window's queue.</param>
    /// <param name="host">The host that shows it.</param>
    /// <param name="request">The toast.</param>
    /// <param name="ui">The UI thread's synchronization context.</param>
    public Toast(ToastQueue queue, ToastHost host, ToastRequest request, SynchronizationContext ui)
    {
        _queue = queue;
        Host = host;
        _request = request;
        _ui = ui;
        Handle = new ToastHandle(this);
    }

    private enum State : byte
    {
        Waiting,
        Showing,
        Leaving,
        Gone,
    }

    /// <summary>
    /// Gets the host that showed the toast.
    /// </summary>
    public ToastHost Host { get; }

    /// <summary>
    /// Gets the toast's handle.
    /// </summary>
    public ToastHandle Handle { get; }

    /// <summary>
    /// Gets the toast's key.
    /// </summary>
    public string? Key => _request.Key;

    /// <summary>
    /// Gets a value indicating whether the toast shows and has not started to leave.
    /// </summary>
    public bool IsShowing => _state == State.Showing;

    /// <summary>
    /// Shows the toast, in a scope under its host's: its popup, and what pauses its time. A host whose scope is disposed shows
    /// nothing, and the toast closes.
    /// </summary>
    /// <returns>Whether the toast shows.</returns>
    public bool Start()
    {
        if (_state != State.Waiting)
        {
            return false;
        }

        if (!Scope.IsAlive(Host.Owner))
        {
            _state = State.Gone;
            Handle.End();
            return false;
        }

        _state = State.Showing;

        // The OS's time is read as the toast shows, so that a change of the setting holds from the next toast (design §13.1).
        UiTree tree = Host.Tree;
        _left = _request.Action is null ? _request.Duration ?? tree.MessageDuration : null;
        UiTree? previous = UiTree.Current;
        UiTree.Current = tree;
        try
        {
            _ = Scope.Run(Host.Owner, () => _scope = Scope.Create(Body, "Toast"));
        }
        finally
        {
            UiTree.Current = previous;
        }

        return true;
    }

    /// <summary>
    /// Closes the toast: one that waits leaves the queue, and its handle's task ends; one that shows starts to leave, with its
    /// motion, and its handle's task ends once it has left (design §13.1, "Toast": decided on PR #1418's question 2).
    /// </summary>
    public void Close()
    {
        switch (_state)
        {
            case State.Waiting:
                _state = State.Gone;
                _queue.Remove(this);
                Handle.End();
                break;
            case State.Showing:
                _state = State.Leaving;
                StopCounting();
                _open.Set(false);
                break;
        }
    }

    private void Body()
    {
        UiTree tree = Host.Tree;
        Scope.OnCleanup(Disposed);
        PopupBlock block = PopupBlock.Create(
            tree,
            tree.MainWindow.Root,
            _open,
            Render,
            new PopupOptions
            {
                Placement = PlacementOf(Host.Options.Placement),
                Motion = Host.Options.Motion,
                ShowMode = PopupShowMode.Transient,
            }
        );

        // The popup has left, after its motion: the toast's scope goes, and the next toast shows.
        block.Closed = () => Scope.Dispose(_scope);

        // The time stops while the window is not active (PR #1303's question 3) and while a modal popup is in front of the toast
        // (question 4), as Flutter counts a snack bar's time only while its route is on top (material/scaffold.dart, lines 616 to
        // 627).
        if (Host.Active is { } active)
        {
            _ = Effect.Create(() =>
            {
                _inactive = !active.Get();
                Update();
            });
        }

        _ = Effect.Create(() =>
        {
            tree.MainWindow.Actions.TrackPopups();
            _behindModal = block.Popup is { } popup && tree.MainWindow.Popups.IsBehindModal(popup);
            Update();
        });
        Update();
    }

    // The parts the panel lays out, in a box that follows the pointer and the focus over it, a status or an alert to assistive
    // technology (design §13.1, PR #1303's questions 8 and 9).
    private Element Render()
    {
        Element title = Elements.Text(_request.Title);
        Element? message = _request.Message is { } text ? Elements.Text(text) : null;
        Element? action = _request.Action is { } given ? Primitive.Button(given.Label, () => Run(given.OnInvoke)) : null;
        Element close = Primitive.CloseButton(Close, Host.Strings);
        var parts = new ToastParts(title, message, action, close, _request.Severity);
        Element box = Box(Host.Options.Panel is { } panel ? panel(parts) : DefaultPanel(parts))
            .On(PointerEventKind.Enter, EventPhase.Bubble, PointerEnter)
            .On(PointerEventKind.Leave, EventPhase.Bubble, PointerLeave)
            .On(FocusEventKind.FocusIn, EventPhase.Bubble, FocusMoved)
            .On(FocusEventKind.FocusOut, EventPhase.Bubble, FocusMoved);
        UiTree tree = box.Tree!;
        tree.SetPartAccessibility(box.Node, _request.Severity is InfoSeverity.Warning or InfoSeverity.Error ? Roles.Alert : Roles.Status);
        _box = box.Node;
        return box;
    }

    // The parts in a row, in the order of the info bar's (title, message, action, close button), with no paint.
    private static Element DefaultPanel(ToastParts parts)
    {
        Span<Element> row = [parts.Title, default, default, default];
        int count = 1;
        foreach (Element? part in (ReadOnlySpan<Element?>)[parts.Message, parts.Action])
        {
            if (part is { } given)
            {
                row[count++] = given;
            }
        }

        row[count++] = parts.CloseButton;
        return Row(row[..count]);
    }

    // The action's button: the action runs, then the toast starts to leave (design §13.1, "Toast": decided on PR #1418's question 3),
    // as with Flutter's SnackBarAction (material/snack_bar.dart, lines 153 to 154), Fluent v9's ToastTrigger, and Avalonia's cards.
    private void Run(Action onInvoke)
    {
        onInvoke();
        Close();
    }

    private void PointerEnter(in PointerEvent e)
    {
        _hovered = true;
        Update();
    }

    private void PointerLeave(in PointerEvent e)
    {
        _hovered = false;
        Update();
    }

    // The focus came into the box or left a node of it: the focus states are set before the events go (FocusManager), so the box's
    // focus within tells whether the focus is still in the toast, and a move between its nodes does not let the time go on.
    private void FocusMoved(in FocusEvent e)
    {
        UiTree tree = Host.Tree;
        _focused = tree.Nodes.IsAlive(_box) && (tree.Nodes.GetRef(_box).Pseudo & PseudoState.FocusWithin) != 0;
        Update();
    }

    // Stops or starts the time when what pauses it changed: stopped, the time counted is taken from what is left; going on again,
    // at least 800 ms is left.
    private void Update()
    {
        if (_state != State.Showing || _left is null)
        {
            return;
        }

        bool paused = _hovered || _focused || _inactive || _behindModal;
        if (paused)
        {
            if (_counting)
            {
                StopCounting();
            }

            _paused = true;
            return;
        }

        if (_counting)
        {
            return;
        }

        if (_paused && _left < MinimumResume)
        {
            _left = MinimumResume;
        }

        TimeProvider time = Host.Tree.MainWindow.Time;
        _since = time.GetTimestamp();
        _counting = true;
        if (_timer is null)
        {
            _timer = time.CreateTimer(static state => ((Toast)state!).Tick(), this, _left.Value, Timeout.InfiniteTimeSpan);
        }
        else
        {
            _ = _timer.Change(_left.Value, Timeout.InfiniteTimeSpan);
        }
    }

    private void StopCounting()
    {
        if (!_counting)
        {
            return;
        }

        _counting = false;
        _left -= Host.Tree.MainWindow.Time.GetElapsedTime(_since);
        _ = _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    // The timer may fire on another thread: its work runs on the UI thread.
    private void Tick()
    {
        if (SynchronizationContext.Current != _ui)
        {
            _ui.Post(ElapsedPosted, this);
            return;
        }

        Elapsed();
    }

    // A tick that finds time left is set again for it: the system's timer counts on a coarser clock than the timestamp and can fire
    // up to one of its ticks early (15.6 ms on Windows), and a toast whose timer was not set again stayed until it was closed (on
    // the CI runner, Status's error toast past 9 seconds, the toast after it waiting). A tick posted before the time stopped, or
    // before it started again, sets the timer to what Update set.
    private void Elapsed()
    {
        if (!_counting || _left is not { } left)
        {
            return;
        }

        if (TimerWait.Left(left, Host.Tree.MainWindow.Time.GetElapsedTime(_since)) is not { } rest)
        {
            Close();
            return;
        }

        _ = _timer?.Change(rest, Timeout.InfiniteTimeSpan);
    }

    // The toast's scope is disposed: its popup has left, or the host's scope went, or the window's.
    private void Disposed()
    {
        _state = State.Gone;
        _counting = false;
        _timer?.Dispose();
        _timer = null;
        Handle.End();
        _queue.Left(this, _ui);
    }

    /// <summary>
    /// Returns where a popup goes against the window's root: inside it, at the edge and the side the placement names. A teaching tip
    /// with no target takes <see cref="ToastPlacement.BottomEnd"/>'s (design §13.1, "TeachingTip").
    /// </summary>
    /// <param name="placement">The edge and the side.</param>
    /// <returns>The placement against the root.</returns>
    internal static PopupPlacement PlacementOf(ToastPlacement placement) =>
        placement switch
        {
            ToastPlacement.BottomCenter => new PopupPlacement(PopupAnchor.Bottom, PopupAnchor.Top),
            ToastPlacement.BottomStart => new PopupPlacement(PopupAnchor.BottomLeft, PopupAnchor.TopRight),
            ToastPlacement.TopEnd => new PopupPlacement(PopupAnchor.TopRight, PopupAnchor.BottomLeft),
            ToastPlacement.TopCenter => new PopupPlacement(PopupAnchor.Top, PopupAnchor.Bottom),
            ToastPlacement.TopStart => new PopupPlacement(PopupAnchor.TopLeft, PopupAnchor.BottomRight),
            _ => new PopupPlacement(PopupAnchor.BottomRight, PopupAnchor.TopLeft),
        };
}
