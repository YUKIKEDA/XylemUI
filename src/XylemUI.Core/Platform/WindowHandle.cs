namespace XylemUI;

/// <summary>
/// A top-level window of the app (design §6.0.1, "API"): what <c>XylemApp.OpenWindow</c> returns, to close the window, bring it to
/// the front, and read and change how it is shown.
/// </summary>
/// <remarks>
/// The events are raised on the UI thread with no current scope, so <see cref="Context{T}.Use"/> throws in a handler: read the value
/// before the handler is added. A handler is not taken away when a scope is disposed.
/// </remarks>
public sealed class WindowHandle
{
    private bool _isOpen = true;

    // Never added to: Own makes the window's own list.
    private static readonly List<WindowHandle> NoWindows = [];
    private List<WindowHandle>? _owns;

    // The placement when the window closed: the OS's window is gone when an app reads it then.
    private WindowPlacement _last;

    // The state the last notice told, to tell the OS's changes of the state from its moves.
    private WindowState _state;

    // The state asked for inside the reactive flow, and whether the callback that applies it is posted.
    private WindowState? _wanted;
    private bool _posted;

    // The size limits asked for inside the reactive flow, whose callback is posted while there are any.
    private WindowSizeLimits? _wantedLimits;

    // Inside the calls to the OS that change the state (rule 7).
    private bool _applying;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowHandle"/> class.
    /// </summary>
    /// <param name="app">The app the window belongs to.</param>
    /// <param name="core">The window's core, whose window is open.</param>
    internal WindowHandle(AppCore app, WindowCore core)
    {
        App = app;
        Core = core;
        _state = core.Window.Placement.State;
    }

    /// <summary>
    /// Raised before the window closes, to ask whether it may: <see cref="WindowClosingEventArgs.Cancel"/> keeps it open. It is a
    /// question and not a notice: with <see cref="WindowCloseReason.AppQuit"/>, another window may still keep this one open.
    /// </summary>
    /// <remarks>
    /// A handler that throws keeps the window open: the exception goes to whoever closed the window, and to
    /// <see cref="ErrorReporting"/> when the user did.
    /// </remarks>
    public event EventHandler<WindowClosingEventArgs>? Closing;

    /// <summary>
    /// Raised once, after the window closed and its root scope is disposed.
    /// </summary>
    public event EventHandler? Closed;

    /// <summary>
    /// Raised once at the end of a move or a change of the size by the user, and once for each change of the window's state.
    /// </summary>
    public event EventHandler? PlacementChanged;

    /// <summary>
    /// Gets a value indicating whether the window is open.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public bool IsOpen
    {
        get
        {
            UiThread.VerifyAccess();
            return _isOpen;
        }
    }

    /// <summary>
    /// Gets where the window is and how it is shown. After the window closed, it is the placement it closed with, so that an app can
    /// keep it for the next start.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public WindowPlacement Placement => IsOpen ? Core.Window.Placement : _last;

    /// <summary>
    /// Gets the window's core.
    /// </summary>
    internal WindowCore Core { get; }

    /// <summary>
    /// Gets the app the window belongs to.
    /// </summary>
    internal AppCore App { get; }

    /// <summary>
    /// Gets the window that owns this one; <see langword="null"/> for a top-level window. The app holds no handle of an owned window:
    /// the calls that would come through one come from its <see cref="OwnedWindow"/>.
    /// </summary>
    internal WindowHandle? Owner => Core.Owned?.Owner.Handle;

    /// <summary>
    /// Gets the open windows this one owns, in the order they opened; empty for a window that never owned one.
    /// </summary>
    internal List<WindowHandle> Owns => _owns ?? NoWindows;

    /// <summary>
    /// Gets or sets a value indicating whether the window is being asked whether it may close: itself, or a window it owns.
    /// </summary>
    internal bool IsAsking { get; set; }

    /// <summary>
    /// Closes the window: raises <see cref="Closing"/> with <see cref="WindowCloseReason.Code"/>, and, when no handler cancels,
    /// disposes the window's root and raises <see cref="Closed"/>. Inside a batch, an effect, or an action's handler, the OS's window
    /// goes after that code. It does nothing after the window closed, and inside a handler of <see cref="Closing"/> of this window.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="AggregateException">One or more cleanups of the window's scopes threw; the window closed.</exception>
    [UiThreadOnly]
    public void Close()
    {
        UiThread.VerifyAccess();
        App.Close(this, WindowCloseReason.Code);
    }

    /// <summary>
    /// Brings the window to the front and gives it the keyboard; a minimized window is restored first. The OS may refuse it for an
    /// app that is not in front. It does nothing after the window closed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Activate()
    {
        UiThread.VerifyAccess();
        if (_isOpen)
        {
            Core.Window.Activate();
        }
    }

    /// <summary>
    /// Has assistive technology read a message for the window, as <see cref="IAnnouncer.Announce"/> does, from code outside the
    /// window's tree; a part of the window reads <see cref="Announcer.Current"/>. It does nothing after the window closed.
    /// </summary>
    /// <param name="message">The message, in the language of the window's locale; an empty one is not read.</param>
    /// <param name="priority">How much the message matters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="priority"/> is none of the values of
    /// <see cref="AnnouncePriority"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Announce(string message, AnnouncePriority priority = AnnouncePriority.Normal) => Core.Announcer.Announce(message, priority);

    /// <summary>
    /// Changes how the window is shown. A window made normal, maximized, or shown over the full screen comes to the front; one
    /// minimized does not. With the state the window has, it does nothing, and after the window closed neither.
    /// </summary>
    /// <remarks>
    /// Inside a batch, an effect, or an action's handler, the call returns at once and the window changes afterwards, since the OS
    /// tells the windows of the change while it makes it: the last state asked for, or the last change the user made, holds.
    /// <see cref="PlacementChanged"/> is raised after the change.
    /// </remarks>
    /// <param name="state">The state.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="state"/> is none of the values of
    /// <see cref="WindowState"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetState(WindowState state)
    {
        UiThread.VerifyAccess();
        if (state > WindowState.FullScreen)
        {
            throw new ArgumentOutOfRangeException(nameof(state), state, "The state is none of the values of WindowState.");
        }

        if (!IsOpen)
        {
            return;
        }

        // The numbers are the rules of design §6.0.1, "活性化". Rules 1 and 7: kept for the callback, which is posted once.
        if (_applying || AppCore.IsInFlow)
        {
            _wanted = state;
            if (!_posted)
            {
                _posted = true;
                App.Post(ApplyWanted);
            }

            return;
        }

        // Rule 2: a state asked for earlier is dropped first, so that it does not come after this one.
        _wanted = null;
        Apply(state);
    }

    /// <summary>
    /// Changes the smallest and the largest size of the window's client area (<see cref="WindowOptions.SizeLimits"/>). A window whose
    /// size is outside them takes the nearest size inside, and raises <see cref="PlacementChanged"/>; one that is maximized,
    /// minimized, or over the full screen returns to that size. After the window closed it does nothing.
    /// </summary>
    /// <remarks>
    /// Inside a batch, an effect, or an action's handler, the call returns at once and the window changes afterwards, as with
    /// <see cref="SetState"/>.
    /// </remarks>
    /// <param name="limits">The limits; the default value for none.</param>
    /// <exception cref="ArgumentException">A value is negative or not finite, or a smallest one is above its largest.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetSizeLimits(WindowSizeLimits limits)
    {
        UiThread.VerifyAccess();
        limits.Verify(nameof(limits));
        if (!IsOpen)
        {
            return;
        }

        if (_applying || AppCore.IsInFlow)
        {
            if (_wantedLimits is null)
            {
                App.Post(ApplyWantedLimits);
            }

            _wantedLimits = limits;
            return;
        }

        // Limits asked for earlier do not come after these: the callback finds none.
        _wantedLimits = null;
        Core.SetSizeLimits(limits);
    }

    /// <summary>
    /// Takes the user's request to close the window. What a handler throws has no caller to go to inside the OS's message: it is
    /// reported, and the window stays open.
    /// </summary>
    internal void CloseByUser()
    {
        try
        {
            App.Close(this, WindowCloseReason.User);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
        }
    }

    /// <summary>
    /// Adds a window that this one owns.
    /// </summary>
    /// <param name="window">The window.</param>
    internal void Own(WindowHandle window) => (_owns ??= []).Add(window);

    /// <summary>
    /// Asks <see cref="Closing"/> whether the window may close, and gives the text to block the session's end with that a handler
    /// wrote when it cancelled (<see cref="WindowClosingEventArgs.ShutdownBlockReason"/>).
    /// </summary>
    /// <param name="reason">Why the window is asked.</param>
    /// <param name="blockReason">The text a handler wrote when the window stays open; <see langword="null"/> otherwise.</param>
    /// <returns>Whether the window may close.</returns>
    internal bool Ask(WindowCloseReason reason, out string? blockReason)
    {
        blockReason = null;
        var question = new WindowClosingEventArgs(reason);
        if (Core.Owned is { } owned)
        {
            owned.Ask(question);
        }
        else if (Closing is { } closing)
        {
            Scope.RunOutside(() => closing(this, question));
        }

        if (question.Cancel)
        {
            blockReason = question.ShutdownBlockReason;
        }

        return !question.Cancel;
    }

    /// <summary>
    /// Records that the window closes now, before its root is disposed: keeps its placement, and drops a state asked for (rule 5).
    /// </summary>
    internal void SetClosed()
    {
        if (_isOpen)
        {
            _isOpen = false;
            _last = Core.Window.Placement;
            _wanted = null;
            _wantedLimits = null;
            Core.Owned?.Closed();
        }
    }

    /// <summary>
    /// Raises <see cref="Closed"/>.
    /// </summary>
    internal void RaiseClosed()
    {
        if (Closed is { } closed)
        {
            Scope.RunOutside(() => closed(this, EventArgs.Empty));
        }
    }

    /// <summary>
    /// Takes the host's notice that the user or the OS moved the window, changed its size, or changed its state. The notices of the
    /// window's own calls are left out: <see cref="SetState"/> raises the event itself, once.
    /// </summary>
    internal void OnPlacementChanged()
    {
        if (_applying || !IsOpen)
        {
            return;
        }

        WindowState state = Core.Window.Placement.State;
        if (state != _state)
        {
            // Rule 4: the change came after the state asked for.
            _wanted = null;
        }

        RaisePlacementChanged(state);
    }

    // Rule 3.
    private void ApplyWanted()
    {
        _posted = false;
        if (_wanted is { } state && IsOpen)
        {
            _wanted = null;
            Apply(state);
        }
    }

    private void ApplyWantedLimits()
    {
        if (_wantedLimits is { } limits && IsOpen)
        {
            _wantedLimits = null;
            Core.SetSizeLimits(limits);
        }
    }

    private void Apply(WindowState state)
    {
        if (Core.Window.Placement.State == state)
        {
            return;
        }

        _applying = true;
        try
        {
            Core.Window.SetState(state);
        }
        finally
        {
            _applying = false;
        }

        // A handler of the activation the OS told inside the call may have closed the window.
        if (IsOpen)
        {
            RaisePlacementChanged(Core.Window.Placement.State);
        }
    }

    private void RaisePlacementChanged(WindowState state)
    {
        bool stateChanged = _state != state;
        _state = state;
        if (Core.Owned is { } owned)
        {
            // While a handler of the OS's activation asked for another state, that one stays in the signal (rule 7).
            owned.PlacementChanged(this, stateChanged && _wanted is null);
        }
        else if (PlacementChanged is { } changed)
        {
            Scope.RunOutside(() => changed(this, EventArgs.Empty));
        }
    }
}
