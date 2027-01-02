using System.Runtime.ExceptionServices;

namespace XylemUI;

/// <summary>
/// The part of an app that its windows share and that does not depend on the OS (design §6.0.1, "置き場所"): the app's root scope,
/// which the root scope of every top-level window belongs to, wherever the window was opened from; the list of the windows; the rules
/// of closing them and of ending the app; and the handlers of actions that hold for every window.
/// </summary>
/// <remarks>
/// It belongs to the UI thread. <c>XylemApp.Run</c> and the headless app make it before the first window, and dispose it after the
/// loop and before the host.
/// </remarks>
internal sealed class AppCore : IDisposable
{
    private readonly AppCore? _previous;
    private readonly IAppHost? _host;
    private readonly bool _quitsWithLastWindow;
    private readonly List<WindowHandle> _windows = [];
    private readonly List<TrayIcon> _trayIcons = [];

    // The cores of the windows that closed inside a batch, an effect, or a frame: their OS windows go after it, or with the app.
    private readonly Queue<WindowCore> _toDestroy = new();

    // The open windows that have another owner, which the OS is not told yet.
    private readonly Queue<WindowHandle> _toReown = new();

    // The developer tools' windows, which no rule of the app counts (design §12.6, "画面").
    private readonly List<WindowCore> _tools = [];

    // What dispatches to the app's handlers alone, with no window open.
    private ActionDispatch? _appDispatch;
    private Signal<int>? _actionsEpoch;
    private int _actionsEpochValue;
    private int _asking;
    private int _opening;
    private int _closing;
    private bool _starting;
    private bool _opened;
    private bool _quitting;
    private bool _quitWaits;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppCore"/> class: makes the app's root scope, with no parent also when a scope is
    /// current, and sets the app as <see cref="Current"/>.
    /// </summary>
    /// <param name="scopeName">The owner the root scope is tracked under (<see cref="ScopeTracker"/>).</param>
    /// <param name="host">What opens the windows and ends the loop; <see langword="null"/> in a test or a benchmark that opens its
    /// windows itself.</param>
    /// <param name="mode">When the app ends by itself.</param>
    /// <param name="text">The text tools of the UI thread, which the app's tree shapes its text with; <see langword="null"/> for an
    /// app that shows no text.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or a computed value is
    /// computing.</exception>
    [UiThreadOnly]
    public AppCore(string scopeName, IAppHost? host = null, QuitMode mode = QuitMode.Default, TextContext? text = null)
    {
        ArgumentNullException.ThrowIfNull(scopeName);
        UiThread.VerifyAccess();
        _host = host;
        Tree = new UiTree(text);
        Drag = new AppDrag(this);
        _quitsWithLastWindow = mode == QuitMode.LastWindowClosed || (mode == QuitMode.Default && !OperatingSystem.IsMacOS());
        RootScope = Scope.CreateUnder(default, static () => { }, scopeName);
        _previous = Current;
        Current = this;
    }

    /// <summary>
    /// Gets the app that runs on the UI thread; <see langword="null"/> when none does, as in a test or a benchmark that makes a
    /// window core itself.
    /// </summary>
    public static AppCore? Current { get; private set; }

    /// <summary>
    /// Gets the app's root scope, the parent of the root scope of each top-level window.
    /// </summary>
    public ScopeHandle RootScope { get; }

    /// <summary>
    /// Gets the app's one tree, which the nodes of every window are in (design §2.7, "アプリで 1 つの木").
    /// </summary>
    public UiTree Tree { get; }

    /// <summary>
    /// Gets the top-level windows that are open, in the order they opened.
    /// </summary>
    public IReadOnlyList<WindowHandle> Windows => _windows;

    /// <summary>
    /// Gets the app's one drag (design §6.0.1, "窓をまたぐドラッグ").
    /// </summary>
    public AppDrag Drag { get; }

    /// <summary>
    /// Gets a value indicating whether more than one window is open, an owned one counted.
    /// </summary>
    public bool HasSeveralWindows => _windows.Count > 1 || (_windows.Count == 1 && _windows[0].Owns.Count > 0);

    /// <summary>
    /// Gets a value indicating whether one of the app's windows is active, an owned one counted.
    /// </summary>
    public bool IsActive => AnyActive(_windows);

    /// <summary>
    /// Gets a value indicating whether a window opens now: the app has no handle of it yet.
    /// </summary>
    public bool IsOpening => _opening > 0;

    /// <summary>
    /// Gets the app's exit code; <see langword="null"/> while the app has not ended.
    /// </summary>
    public int? ExitCode { get; private set; }

    /// <summary>
    /// Gets the app's ID (<see cref="AppOptions.AppId"/>), which the web view names the folder of its data after (design §5.0.6, 15
    /// and 29); <see langword="null"/> when the app has none.
    /// </summary>
    internal string? AppId { get; init; }

    /// <summary>
    /// Gets the handlers of actions that hold for every window, in the order they were added (design §6.0.1, "アプリの動作"). A change
    /// makes another array, so a dispatch goes on over the one it began with.
    /// </summary>
    public ActionHandlerEntry[] Actions { get; private set; } = [];

    /// <summary>
    /// Gets a value indicating whether the reactive flow, a frame, or the synchronous resize path runs: a call to the OS that tells
    /// the app's windows of a change inside itself waits for its end (<see cref="Post"/>).
    /// </summary>
    internal static bool IsInFlow => ReactiveRuntime.IsInFlow || WindowFrames.IsRunning || SynchronousRenderGuard.IsActive;

    /// <summary>
    /// Runs a callback on the UI thread after what runs on it now.
    /// </summary>
    /// <param name="callback">The callback.</param>
    [UiThreadOnly]
    internal void Post(Action callback) => _host!.Post(callback);

    /// <summary>
    /// Returns the app's window in front at a point of the screen (<see cref="IAppHost.WindowAt"/>).
    /// </summary>
    /// <param name="screenPoint">The point, in physical pixels of the screen.</param>
    /// <returns>The window, a disabled one too; <see langword="null"/> when none of the app's is in front there.</returns>
    [UiThreadOnly]
    internal WindowCore? WindowAt(System.Numerics.Vector2 screenPoint) => _host?.WindowAt(screenPoint);

    /// <summary>
    /// Returns the app that runs.
    /// </summary>
    /// <param name="member">The member of <c>XylemApp</c> that was called.</param>
    /// <returns>The app.</returns>
    /// <exception cref="InvalidOperationException">No app runs, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static AppCore Require(string member)
    {
        UiThread.VerifyAccess();
        return Current
            ?? throw new InvalidOperationException(
                "XylemApp." + member + " is called while the app runs: in the start function of XylemApp.Run, or later until Run returns."
            );
    }

    /// <summary>
    /// Checks a quit mode an app gave.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="parameter">The parameter of the caller that holds it.</param>
    /// <exception cref="ArgumentException"><paramref name="mode"/> is none of the values of <see cref="QuitMode"/>.</exception>
    public static void Verify(QuitMode mode, string parameter)
    {
        if (mode > QuitMode.Explicit)
        {
            throw new ArgumentException("The quit mode is none of the values of QuitMode.", parameter);
        }
    }

    /// <summary>
    /// Runs the app's start function in the root scope, before the loop: the only time <see cref="Provide"/> can be called. An app
    /// that opened windows in it and closed them all ends as it does later; one that opened none goes on until <see cref="Quit"/>.
    /// </summary>
    /// <param name="start">The function, which opens the first windows.</param>
    [UiThreadOnly]
    public void Start(Action start)
    {
        _starting = true;
        try
        {
            _ = Scope.Run(RootScope, start);
        }
        finally
        {
            _starting = false;
        }

        EndWithLastWindow();
    }

    /// <summary>
    /// Gives a value to every window of the app (design §6.0.1, "アプリの根に値を置く口").
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="key">The context.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, the start function does not run, or it opened
    /// a window already.</exception>
    [UiThreadOnly]
    public void Provide<T>(Context<T> key, T value)
    {
        UiThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(key);
        if (!_starting || _opened)
        {
            throw new InvalidOperationException(
                "XylemApp.Provide is called in the start function of XylemApp.Run, before the first window opens: a window reads the values the app had when it opened."
            );
        }

        key.ProvideIn(RootScope.Value, value);
    }

    /// <summary>
    /// Opens a top-level window. It runs outside the scope and the effect that call it: the window belongs to the app, and what its
    /// root function reads is not the effect's.
    /// </summary>
    /// <param name="root">The root function.</param>
    /// <param name="options">The window; <see langword="null"/> for the defaults.</param>
    /// <returns>The window; closed already when it closed, or the app ended, while it opened.</returns>
    /// <exception cref="InvalidOperationException">The app ended, a computed value is computing, or the window, its renderer, or the
    /// root wrapper failed.</exception>
    [UiThreadOnly]
    public WindowHandle OpenWindow(Func<Element> root, WindowOptions? options)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (_host is null || ExitCode is not null || _disposed)
        {
            throw new InvalidOperationException("The app has ended: it opens no window.");
        }

        _opened = true;
        _opening++;
        WindowHandle handle;
        try
        {
            WindowCore core = null!;
            Scope.RunOutside(() => core = _host.OpenWindow(root, options, null));
            handle = Add(core);
        }
        finally
        {
            _opening--;

            // The window failed to open after the last one closed.
            EndWithLastWindow();
        }

        if (ExitCode is not null && handle.IsOpen)
        {
            CloseNow(handle, IsInFlow);
        }

        return handle;
    }

    /// <summary>
    /// Opens a window of the developer tools (design §12.6, "画面"). It is not in <see cref="Windows"/>, is asked nothing when the app
    /// or the session ends, and closes when the last window of the app has closed.
    /// </summary>
    /// <param name="tool">The window.</param>
    /// <returns>The window's core.</returns>
    [UiThreadOnly]
    public WindowCore OpenToolWindow(ToolWindow tool)
    {
        WindowCore core = null!;
        Scope.RunOutside(() => core = _host!.OpenToolWindow(tool));
        if (core.IsClosed)
        {
            DestroyLater(core);
            return core;
        }

        _tools.Add(core);
        core.Closed += (_, _) =>
        {
            // The OS destroyed the window itself.
            if (_tools.Remove(core))
            {
                DestroyLater(core);
            }
        };
        return core;
    }

    /// <summary>
    /// Closes a window of the developer tools: tells it its last place, disposes its root, and destroys the OS's window, as
    /// <see cref="Close"/> does the app's. Does nothing with one that has closed.
    /// </summary>
    /// <param name="core">The window's core.</param>
    [UiThreadOnly]
    public void CloseToolWindow(WindowCore core)
    {
        if (!_tools.Remove(core))
        {
            return;
        }

        bool inFlow = IsInFlow;
        core.Tool!.Closing(core.Window.Placement);
        _toDestroy.Enqueue(core);
        try
        {
            core.WindowClosed();
        }
        finally
        {
            if (inFlow || _closing > 0)
            {
                _host!.Post(DestroyClosed);
            }
            else
            {
                DestroyClosed();
            }
        }
    }

    /// <summary>
    /// Opens a window that another one owns (<see cref="Elements.Window"/>): it is not among <see cref="Windows"/>.
    /// </summary>
    /// <param name="owned">What declared the window.</param>
    /// <returns>The window; <see langword="null"/> when its owner closed or the app ended.</returns>
    [UiThreadOnly]
    public WindowHandle? OpenOwnedWindow(OwnedWindow owned)
    {
        if (_host is null || ExitCode is not null || _disposed || owned.Owner.Handle is not { IsOpen: true } owner)
        {
            return null;
        }

        _opening++;
        WindowHandle handle;
        try
        {
            WindowCore core = null!;
            Scope.RunOutside(() => core = _host.OpenWindow(owned.Render, owned.Options.ToWindowOptions(), owned));
            handle = Add(core);
        }
        finally
        {
            _opening--;
            EndWithLastWindow();
        }

        // The root function may have closed the owner, or ended the app.
        if (handle.IsOpen && (ExitCode is not null || !owner.IsOpen))
        {
            CloseNow(handle, IsInFlow);
        }

        return handle;
    }

    /// <summary>
    /// Closes a window that another one owns, with the windows it owns, and asks none of them: the app's code closed it already with
    /// its signal, or the part that declared it is gone (design §6.0.1, "Signal で閉じる時"). The OS's window goes afterwards, as the call
    /// comes from an effect or a cleanup.
    /// </summary>
    /// <param name="handle">The window.</param>
    [UiThreadOnly]
    public void CloseOwnedWindow(WindowHandle handle)
    {
        UiThread.VerifyAccess();
        CloseNow(handle, inFlow: true);
    }

    /// <summary>
    /// Gives a window that another one owns another owner. The app's own lists change now; the OS's window does after the reactive flow
    /// and a frame, as the OS calls the app's windows back (design §2.7, "別の窓へ移す時").
    /// </summary>
    /// <param name="handle">The window, which is open.</param>
    /// <param name="change">What makes the new owner the window's (<see cref="OwnedWindow.Owner"/>), which has its handle.</param>
    [UiThreadOnly]
    public void MoveOwnedWindow(WindowHandle handle, Action change)
    {
        UiThread.VerifyAccess();
        _ = Remove(handle);
        change();
        handle.Owner!.Own(handle);
        _toReown.Enqueue(handle);
        if (IsInFlow)
        {
            _host!.Post(ReownMoved);
        }
        else
        {
            ReownMoved();
        }
    }

    /// <summary>
    /// Gets the app's tray icons, in the order they were added.
    /// </summary>
    public IReadOnlyList<TrayIcon> TrayIcons => _trayIcons;

    /// <summary>
    /// Adds an icon to the OS's notification area (design §6.0.3, "トレイ"). It stays until it is removed or the app ends.
    /// </summary>
    /// <param name="options">The icon's picture, tooltip, menu, and handler.</param>
    /// <returns>The handle that changes and removes the icon.</returns>
    /// <exception cref="InvalidOperationException">The app has ended.</exception>
    [UiThreadOnly]
    public TrayIcon AddTrayIcon(TrayIconOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Icon);
        ArgumentNullException.ThrowIfNull(options.ToolTip);
        UiThread.VerifyAccess();
        IAppHost host = Running("adds no tray icon");

        var icon = new TrayIcon(this, options);
        icon.Attach(host.AddTrayIcon(icon));
        _trayIcons.Add(icon);
        return icon;
    }

    /// <summary>
    /// Shows a notification of the app (design §6.0.3, "通知").
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="false"/> when the OS shows none: on Windows, when the app runs elevated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="notification"/>, its title, its body, or its arguments is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A text holds a character that XML 1.0 cannot hold.</exception>
    /// <exception cref="InvalidOperationException">The app has ended, or it has no <see cref="AppOptions.AppId"/>.</exception>
    [UiThreadOnly]
    public bool ShowNotification(AppNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(notification.Title);
        ArgumentNullException.ThrowIfNull(notification.Body);
        ArgumentNullException.ThrowIfNull(notification.Arguments);
        NotificationText.Verify(notification.Title, nameof(AppNotification.Title));
        NotificationText.Verify(notification.Body, nameof(AppNotification.Body));
        NotificationText.Verify(notification.Arguments, nameof(AppNotification.Arguments));
        UiThread.VerifyAccess();
        return Running("shows no notification").ShowNotification(notification);
    }

    /// <summary>
    /// Removes the app's registration for notifications, and its notifications in the notification center (design §6.0.3, "消す口").
    /// </summary>
    /// <exception cref="InvalidOperationException">The app has ended, or it has no <see cref="AppOptions.AppId"/>.</exception>
    [UiThreadOnly]
    public void RemoveNotificationRegistration()
    {
        UiThread.VerifyAccess();
        Running("removes no registration").RemoveNotificationRegistration();
    }

    /// <summary>
    /// Sends an action of a tray icon's menu through the window that was active last, from its focused node, or with no window
    /// open, to the app's handlers alone (design §6.0.3, "トレイ", "メニュー").
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>Whether a handler handled the action.</returns>
    [UiThreadOnly]
    public bool Dispatch(IAction action)
    {
        if (Front() is { } window)
        {
            return window.Core.UiWindow.Actions.Dispatch(Start(window), action);
        }

        return (_appDispatch ??= new ActionDispatch(Tree)).DispatchToApp(action);
    }

    /// <summary>
    /// Returns whether <see cref="Dispatch"/> would find a handler that can take the action now.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>Whether a handler would take it.</returns>
    [UiThreadOnly]
    public bool CanDispatch(IAction action)
    {
        UiThread.VerifyAccess();
        return Front() is { } window ? window.Core.UiWindow.Actions.IsAvailable(Start(window), action) : ActionDispatch.IsAvailableToApp(action);
    }

    /// <summary>
    /// Forgets a tray icon that was removed.
    /// </summary>
    /// <param name="icon">The icon.</param>
    internal void Forget(TrayIcon icon) => _trayIcons.Remove(icon);

    // The host of an app that runs; one that has ended does nothing more that the OS shows.
    private IAppHost Running(string what) =>
        _host is not null && ExitCode is null && !_disposed ? _host : throw new InvalidOperationException($"The app has ended: it {what}.");

    /// <summary>
    /// Asks the windows that a window owns, and then the window itself, whether they may close, and closes them when none keeps one
    /// open (design §6.0.1, "閉じる順と取り消し").
    /// </summary>
    /// <param name="handle">The window.</param>
    /// <param name="reason">Why it closes.</param>
    [UiThreadOnly]
    public void Close(WindowHandle handle, WindowCloseReason reason)
    {
        WindowHandle? blocker = null;
        string? blockReason = null;
        if (!handle.IsOpen || !AskWithOwned(handle, reason, ref blocker, ref blockReason))
        {
            return;
        }

        // A handler may have ended the app, which closed the window.
        if (handle.IsOpen)
        {
            try
            {
                CloseNow(handle, IsInFlow);
            }
            finally
            {
                handle.Core.Owned?.WriteClosed();
            }
        }
    }

    /// <summary>
    /// Asks every window, in the order they opened, whether the app may end; when none keeps it open, closes them in the reverse
    /// order, disposes the app's root, and ends the loop (design §6.0.1, "アプリが終わる時").
    /// </summary>
    /// <param name="exitCode">The app's exit code.</param>
    /// <returns><see langword="true"/> when the app ends; <see langword="false"/> when a window keeps it open, or when a window is
    /// being asked already.</returns>
    /// <exception cref="AggregateException">One or more cleanups or handlers of <see cref="WindowHandle.Closed"/> threw; the app
    /// ends.</exception>
    [UiThreadOnly]
    public bool Quit(int exitCode)
    {
        UiThread.VerifyAccess();
        if (ExitCode is not null)
        {
            return true;
        }

        if (_quitting || _asking > 0)
        {
            return false;
        }

        if (!AskAll(WindowCloseReason.AppQuit, out _, out _))
        {
            // The handlers may have closed the windows themselves.
            EndWithLastWindow();
            return ExitCode is not null;
        }

        End(exitCode);
        return true;
    }

    /// <summary>
    /// Asks every window, in the order they opened, whether the user's session may end (design §6.0.3, "OS の終了", "聞く順"), and
    /// closes none: the windows close when the session ends (<see cref="EndSession"/>).
    /// </summary>
    /// <param name="blocker">The first window that stayed open with a text for Windows to show; <see langword="null"/> for none.</param>
    /// <param name="reason">That window's text (<see cref="WindowClosingEventArgs.ShutdownBlockReason"/>).</param>
    /// <returns><see langword="true"/> when no window stays open, also when the app has ended or has no window;
    /// <see langword="false"/> when one stays open, or when a window is being asked already, whose answer is not known yet.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public bool QueryEndSession(out WindowHandle? blocker, out string? reason)
    {
        UiThread.VerifyAccess();
        blocker = null;
        reason = null;
        if (ExitCode is not null)
        {
            return true;
        }

        if (_quitting || _asking > 0)
        {
            return false;
        }

        bool agreed = AskAll(WindowCloseReason.OSShutdown, out blocker, out reason);

        // The handlers may have closed the windows themselves.
        EndWithLastWindow();
        return agreed || ExitCode is not null;
    }

    /// <summary>
    /// Ends the app as the user's session ends, without asking the windows again (design §6.0.3, "終わる時"): closes them in the
    /// reverse of the order they opened, disposes the app's root, and ends the loop with the exit code 0. Does nothing once the app
    /// has ended.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="AggregateException">One or more cleanups or handlers of <see cref="WindowHandle.Closed"/> threw; the app
    /// ends.</exception>
    [UiThreadOnly]
    public void EndSession()
    {
        UiThread.VerifyAccess();
        if (ExitCode is null)
        {
            End(0);
        }
    }

    // Closes every window in the reverse of the order they opened, removes the tray icons, disposes the app's root, and ends the loop.
    private void End(int exitCode)
    {
        // Set first: the last window that closes ends nothing, and a handler of Closed opens none.
        ExitCode = exitCode;
        List<Exception>? errors = null;
        RemoveTrayIcons(ref errors);
        while (_windows.Count > 0)
        {
            Try(() => CloseNow(_windows[^1], IsInFlow), ref errors);
        }

        // A window that is opening, and the start function, run under the root: it goes after them, with the app.
        if (!_starting && _opening == 0)
        {
            Try(() => Scope.Dispose(RootScope), ref errors);
        }

        EndLoop();
        if (errors is not null)
        {
            throw new AggregateException("Cleanups or handlers of Closed threw while the app ended.", errors);
        }
    }

    /// <summary>
    /// Adds a handler of an action for every window (design §6.0.1, "アプリの動作"): it runs when no node of the active window's route
    /// took the action. It belongs to the current scope.
    /// </summary>
    /// <typeparam name="TAction">The type of the action.</typeparam>
    /// <param name="handler">The handler.</param>
    /// <param name="can">What answers whether the handler can take an action now; <see langword="null"/> when it always can.</param>
    [UiThreadOnly]
    public void AddActionHandler<TAction>(ActionHandler<TAction> handler, Func<TAction, bool>? can)
        where TAction : class, IAction
    {
        ArgumentNullException.ThrowIfNull(handler);

        // As UiTree.AddActionHandler: a handler of a part's action brings the part's group, its actions and default rows (design §7,
        // "アプリが受ける部品の動作").
        TAction.RegisterGroup();
        var entry = new ActionHandlerEntry<TAction>(EventPhase.Bubble, handler, Scope.CurrentRef, derived: false, can);
        if (!entry.Scope.IsNone)
        {
            Scope.OnCleanup(() => RemoveActionHandler(entry));
        }

        Actions = [.. Actions, entry];
        ActionsChanged();
    }

    /// <summary>
    /// Reads the count of the changes of <see cref="Actions"/>, so that the reading computation runs again after the next one.
    /// </summary>
    public void TrackActions() => _ = (_actionsEpoch ??= Signal.Create(0)).Get();

    /// <summary>
    /// Disposes the app's root scope, with the root scopes of the windows still open, then the windows, and sets <see cref="Current"/>
    /// back to the app before it that still runs. A second call does nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="AggregateException">One or more cleanups threw; every cleanup still ran.</exception>
    [UiThreadOnly]
    public void Dispose()
    {
        UiThread.VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // Two headless apps of a test may end in the order they were made: the one that still runs stays, and one that ended does not
        // come back.
        AppCore? current = Current;
        while (current is { _disposed: true })
        {
            current = current._previous;
        }

        Current = current;

        // The loop has ended: a quit now would end the next one.
        _quitWaits = false;

        // What a cleanup closes is destroyed below, after the root it belongs to (CloseNow).
        _closing++;
        List<Exception>? errors = null;
        if (DevToolsSupport.IsSupported)
        {
            Try(CloseTools, ref errors);
        }

        Try(() => Scope.Dispose(RootScope), ref errors);

        RemoveTrayIcons(ref errors);

        // The owned windows, which the cleanups closed, go before their owners.
        Try(DestroyClosed, ref errors);

        // The loop can end with windows open (the host's own quit, or a start function that threw after it opened one).
        while (_windows.Count > 0)
        {
            WindowHandle window = _windows[^1];
            _windows.RemoveAt(_windows.Count - 1);
            window.SetClosed();
            Try(window.Core.Dispose, ref errors);
        }

        Try(DestroyClosed, ref errors);
        Try(Tree.CachedImages.ReleaseAll, ref errors);
        if (errors is [var only])
        {
            ExceptionDispatchInfo.Throw(only);
        }

        if (errors is not null)
        {
            throw new AggregateException("Cleanups threw while the app ended.", errors);
        }
    }

    private static void Try(Action action, ref List<Exception>? errors)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            (errors ??= []).Add(exception);
        }
    }

    private WindowHandle Add(WindowCore core)
    {
        var handle = new WindowHandle(this, core);
        core.Handle = handle;
        if (core.IsClosed)
        {
            // The OS's window went while the host opened it, before anything listened (Issue #1180).
            handle.SetClosed();
            DestroyLater(core);
            return handle;
        }

        core.Closed += (_, _) => OnClosed(handle);
        if (handle.Owner is { } owner)
        {
            owner.Own(handle);
        }
        else
        {
            _windows.Add(handle);
        }

        if (core.CloseWaits)
        {
            // From the queue, as a request that comes just after the window opened: the caller can listen to Closing first.
            Post(handle.CloseByUser);
        }

        core.Handled();
        core.OpenWaiting();
        return handle;
    }

    private bool Remove(WindowHandle handle) => (handle.Owner?.Owns ?? _windows).Remove(handle);

    // Disposes the window's root and tells Closed on the spot, then destroys the OS's window: at once outside the reactive flow and a
    // frame, else after it, since the OS activates another window while it destroys the active one, and that window's focus
    // handlers would run in the middle of the flow (design §6.0.1, "反応の流れの中で閉じる時"). The windows it owns close before it,
    // the deepest first, and so do their OS windows.
    private void CloseNow(WindowHandle handle, bool inFlow)
    {
        WindowCore core = handle.Core;
        _ = Remove(handle);
        handle.SetClosed();
        _closing++;
        List<Exception>? errors = null;
        try
        {
            while (handle.Owns.Count > 0)
            {
                Try(() => CloseNow(handle.Owns[0], inFlow), ref errors);
            }

            _toDestroy.Enqueue(core);
            Try(core.WindowClosed, ref errors);
            if (errors is [var only])
            {
                ExceptionDispatchInfo.Throw(only);
            }

            if (errors is not null)
            {
                throw new AggregateException("Cleanups threw while the window and the windows it owns closed.", errors);
            }
        }
        finally
        {
            _closing--;
            EndWithLastWindow();

            // Not for a window that a cleanup or a handler of Closed closes: the root of the one that is closing is not gone yet, and
            // the outermost close destroys both.
            if (_closing == 0)
            {
                if (inFlow)
                {
                    _host!.Post(DestroyClosed);
                }
                else
                {
                    DestroyClosed();
                }
            }
        }
    }

    // For a window the OS destroyed itself, inside whose message or call this runs: its renderer and atlas go after it.
    private void DestroyLater(WindowCore core)
    {
        _toDestroy.Enqueue(core);
        _host?.Post(DestroyClosed);
    }

    private void ReownMoved()
    {
        while (_toReown.TryDequeue(out WindowHandle? handle))
        {
            handle.Core.Window.SetOwner(handle.Owner!.Core.Window);
        }
    }

    private void DestroyClosed()
    {
        try
        {
            // First, as the OS destroys a window with the one it knows as its owner.
            ReownMoved();
            while (_toDestroy.TryDequeue(out WindowCore? core))
            {
                core.Dispose();
            }
        }
        finally
        {
            if (_quitWaits)
            {
                _quitWaits = false;
                _host!.Quit(ExitCode!.Value);
            }
        }
    }

    // Ends the host's loop, after the OS's windows of the closed ones went: what runs messages while Windows destroys a window could
    // take the loop's quit message, and the loop would wait for ever (design §6.0.1, "アプリが終わる時").
    private void EndLoop()
    {
        if (_toDestroy.Count == 0)
        {
            _host?.Quit(ExitCode!.Value);
        }
        else
        {
            _quitWaits = true;
        }
    }

    // The core disposed the root: for CloseNow, and for a window that something else destroyed, which is not asked.
    private void OnClosed(WindowHandle handle)
    {
        bool destroyed = Remove(handle);
        if (destroyed)
        {
            DestroyLater(handle.Core);
        }

        handle.SetClosed();
        try
        {
            handle.RaiseClosed();
        }
        finally
        {
            EndWithLastWindow();
        }

        if (destroyed)
        {
            handle.Core.Owned?.WriteClosed();
        }
    }

    // After the handlers of Closed, one of which may open the next window. Not while a window closes or opens or the start function
    // runs, any of which may open one, nor while Quit asks, which ends the app with its own code.
    private void EndWithLastWindow()
    {
        // Also in an app that goes on without a window.
        if (DevToolsSupport.IsSupported && _tools.Count > 0 && _windows.Count == 0 && _opening + _closing == 0)
        {
            CloseTools();
        }

        if (
            _quitsWithLastWindow
            && _opened
            && _windows.Count == 0
            && _opening + _closing == 0
            && !_starting
            && !_quitting
            && ExitCode is null
            && !_disposed
        )
        {
            ExitCode = 0;
            EndLoop();
        }
    }

    private void CloseTools()
    {
        while (_tools.Count > 0)
        {
            CloseToolWindow(_tools[^1]);
        }
    }

    // Asks every window with the windows it owns, also after one cancelled. Returns whether none cancelled, and the first window that
    // cancelled with a text to block the session's end with.
    private bool AskAll(WindowCloseReason reason, out WindowHandle? blocker, out string? blockReason)
    {
        blocker = null;
        blockReason = null;
        _quitting = true;
        try
        {
            return AskEach(_windows, reason, ref blocker, ref blockReason);
        }
        finally
        {
            _quitting = false;
        }
    }

    // Asks the windows of a list with the windows they own, in the order they opened, also after one cancelled. A handler may open and
    // close windows: each one open is asked once, also one that opened meanwhile. Returns whether none cancelled.
    private bool AskEach(List<WindowHandle> windows, WindowCloseReason reason, ref WindowHandle? blocker, ref string? blockReason)
    {
        if (windows.Count == 0)
        {
            return true;
        }

        var asked = new HashSet<WindowHandle>();
        bool agreed = true;
        while (windows.Find(window => !asked.Contains(window)) is { } next)
        {
            _ = asked.Add(next);
            agreed &= AskWithOwned(next, reason, ref blocker, ref blockReason);
        }

        return agreed;
    }

    // The windows a window owns first, and the window itself only when none of them cancelled. A window that is being asked keeps
    // itself open, and the windows above it: a handler of Closing closes neither its window nor its owner.
    private bool AskWithOwned(WindowHandle window, WindowCloseReason reason, ref WindowHandle? blocker, ref string? blockReason)
    {
        if (window.IsAsking)
        {
            return false;
        }

        window.IsAsking = true;
        _asking++;
        try
        {
            WindowCloseReason below = reason is WindowCloseReason.User or WindowCloseReason.Code ? WindowCloseReason.OwnerClosing : reason;
            if (!AskEach(window.Owns, below, ref blocker, ref blockReason))
            {
                return false;
            }

            if (!window.IsOpen || window.Ask(reason, out string? text))
            {
                return true;
            }

            if (text is not null && blocker is null)
            {
                (blocker, blockReason) = (window, text);
            }

            return false;
        }
        finally
        {
            _asking--;
            window.IsAsking = false;
        }
    }

    // The window that was active last, among the open ones and the windows they own; null when none is open.
    private WindowHandle? Front()
    {
        WindowHandle? front = null;
        FindFront(_windows, ref front);
        return front;
    }

    // An owned window is not in the app's list: it is found through its owner.
    private static void FindFront(List<WindowHandle> windows, ref WindowHandle? front)
    {
        foreach (WindowHandle window in windows)
        {
            if (front is null || window.Core.ActivatedAt > front.Core.ActivatedAt)
            {
                front = window;
            }

            FindFront(window.Owns, ref front);
        }
    }

    private static bool AnyActive(List<WindowHandle> windows)
    {
        foreach (WindowHandle window in windows)
        {
            if (window.Core.Window.IsActive || AnyActive(window.Owns))
            {
                return true;
            }
        }

        return false;
    }

    // Where a route of the window starts: its focused node, or its root.
    private static NodeHandle Start(WindowHandle window)
    {
        NodeHandle focus = window.Core.UiWindow.Focus.KeyTarget;
        return focus.IsNone ? window.Core.RootNode : focus;
    }

    private void RemoveTrayIcons(ref List<Exception>? errors)
    {
        while (_trayIcons.Count > 0)
        {
            Try(_trayIcons[^1].Remove, ref errors);
        }
    }

    private void RemoveActionHandler(ActionHandlerEntry entry)
    {
        Actions = Array.FindAll(Actions, other => other != entry);
        ActionsChanged();
    }

    private void ActionsChanged() => _actionsEpoch?.Set(unchecked(++_actionsEpochValue));
}
