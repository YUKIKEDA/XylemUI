using System.Globalization;
using System.Numerics;
using System.Text;
using XylemUI.Text;

namespace XylemUI.Testing;

/// <summary>
/// Runs an app's root function in a window that is not there (design §12): no OS window, no swap chain, and no GPU. The frames lay
/// the tree out and build its display list on a virtual clock, input goes into the same entry points the OS's input does, and the
/// tests find nodes by test ID or text.
/// </summary>
/// <remarks>
/// Every member runs on the UI thread of <see cref="HeadlessSession"/>: in a test's body that
/// <see cref="HeadlessSession.Run(Func{Task})"/> or <c>[UiFact]</c> runs. Text is measured with the test font
/// (<see cref="TestFontProvider"/>). The members that act on a window or read its tree are those of the window
/// <see cref="StartAsync"/> opened; other windows have the same members (<see cref="HeadlessWindow"/>). After that window closed,
/// they throw <see cref="InvalidOperationException"/>.
/// </remarks>
public sealed class HeadlessApp : IAppHost, IAsyncDisposable
{
    // What the apps give for the keys' characters, made once so that each app sets the same function.
    private static readonly Func<Key, Rune> UsKeys = static key => UsKeyboard.UnnamedCharOf(key);

    // How long a read back waits for the decodes of the pictures (WaitForPictures): the time the tests of the decodes wait.
    private static readonly TimeSpan PictureTimeout = TimeSpan.FromSeconds(30);

    private readonly IFontProvider _fonts;
    private readonly UiDispatcher _dispatcher;
    private readonly AppCore _app;
    private readonly List<HeadlessTrayIcon> _trayIcons = [];
    private readonly List<AppNotification> _notifications = [];
    private readonly bool _trackerWasEnabled;

    // Every window opened, whose renderers go with the app; those that are open, in the order they opened; and the open ones in the
    // order they were last active.
    private readonly List<HeadlessWindow> _made = [];
    private readonly List<HeadlessWindow> _windows = [];
    private readonly List<HeadlessWindow> _activated = [];

    // The developer tools' open windows, whose frames run with the app's.
    private readonly List<HeadlessWindow> _tools = [];

    // The windows that were shown, from the back to the front: as the OS does, one that is activated or pressed comes to the front.
    private readonly List<HeadlessWindow> _stacked = [];

    // The window StartAsync opened.
    private readonly HeadlessWindow _main = null!;

    // The source of the keys' characters the app replaced (design §7, "名前の無いキー"); Free puts it back.
    private readonly Func<Key, Rune>? _keysBefore;
    private readonly HashSet<int> _scopesBefore = [];

    private bool _disposed;

    private HeadlessApp(Func<Element> root, HeadlessOptions options)
    {
        Options = options;
        _dispatcher = HeadlessSession.Dispatcher;
        Clipboard = new HeadlessClipboard(Time, _dispatcher.SynchronizationContext);
        _fonts = options.Fonts?.Invoke() ?? new TestFontProvider();
        Text = new TextContext(_fonts);
        Settings = new HeadlessSettings(options);
        Keymap = options.Keymap ?? new Keymap();

        // The app's root scope, which the windows' belong to (design §6.0.1, "Scope の持ち主とアプリの根"); it goes with the app, so
        // it is no leak of a window either.
        _app = new AppCore("HeadlessApp", this, options.QuitMode);

        // Scopes made before the app are not its leaks (AssertNoLeakedScopes). The tracker keeps the scopes it recorded after it is
        // turned off, such as those of an app that was never disposed, so they are read with the tracker on or off (PR #1078).
        _trackerWasEnabled = ScopeTracker.IsEnabled;
        ScopeTracker.ForEachActiveScope(scope => _scopesBefore.Add(scope.Id));

        ScopeTracker.IsEnabled = true;

        // The menus read the characters of the keys that have no name from the US layout while the app lives, as a host gives them
        // from the OS's layout while its loop runs (XylemApp.Run).
        _keysBefore = KeyCharacters.Use(UsKeys);

        // A root wrapper or a first frame that throws leaves the process as it found it: the tracker as it was, and nothing of the
        // app held. A root function that throws, or returns a node it may not, is reported and shows the error node instead.
        try
        {
            var window = new WindowOptions(Width: options.Width, Height: options.Height)
            {
                SupportedLocales = options.SupportedLocales,
                ResolveLocale = options.ResolveLocale,
                TitleBar = options.TitleBar,
                Backdrop = options.Backdrop,
                SizeLimits = options.SizeLimits,
            };
            _app.Start(() => _ = _app.OpenWindow(root, window));
            _main = _made[0];

            // A press that started the app comes after its start, as XylemApp.Run's does once the start function has returned.
            if (options.LaunchedByNotification is { } arguments)
            {
                Activated(new NotificationActivation(arguments, LaunchedByNotification: true));
            }
        }
        catch
        {
            Free();
            throw;
        }
    }

    /// <summary>
    /// Gets the virtual clock the frames read (design §12.2).
    /// </summary>
    public TestTime Time { get; } = new();

    /// <inheritdoc cref="HeadlessWindow.Pointer"/>
    public HeadlessPointer Pointer => _main.Pointer;

    /// <inheritdoc cref="HeadlessWindow.Keyboard"/>
    public HeadlessKeyboard Keyboard => _main.Keyboard;

    /// <summary>
    /// Gets the keymap the app's keys are looked up in: <see cref="HeadlessOptions.Keymap"/>, or the app's own empty one.
    /// </summary>
    public Keymap Keymap { get; }

    /// <summary>
    /// Gets the clipboard the windows provide at their roots under <see cref="XylemUI.Clipboard.Current"/>, which the text fields use
    /// too: one in memory, empty at the start (design §4.9, "The clipboard"; §6.0, "アプリから使うクリップボード").
    /// </summary>
    public HeadlessClipboard Clipboard { get; }

    /// <summary>
    /// Gets the launcher the window provides at its root under <see cref="XylemUI.Launcher.Current"/>: it records the URIs and the
    /// paths it is given and opens nothing (design §6.0, "URI を開く口" and "ファイルを開く口と選んで示す口").
    /// </summary>
    public HeadlessLauncher Launcher { get; } = new();

    /// <summary>
    /// Gets the file dialogs the windows provide at their roots under <see cref="XylemUI.FileDialogs.Current"/>: they record the
    /// dialogs the app opens, which the test answers (design §6.0.3, "ヘッドレス").
    /// </summary>
    public HeadlessFileDialogs FileDialogs { get; } = new();

    /// <inheritdoc cref="HeadlessWindow.Ime"/>
    public HeadlessIme Ime => _main.Ime;

    /// <inheritdoc cref="HeadlessWindow.Announcements"/>
    public IReadOnlyList<HeadlessAnnouncement> Announcements => _main.Announcements;

    /// <inheritdoc cref="HeadlessWindow.Popups"/>
    [UiThreadOnly]
    public IReadOnlyList<Element> Popups => _main.Popups;

    /// <summary>
    /// Gets the number of frames that presented: a frame that changed nothing presents nothing (design §2.11).
    /// </summary>
    public int PresentCount => _main.PresentCount;

    /// <summary>
    /// Gets the cursor the input set last over the pointer.
    /// </summary>
    public CursorKind Cursor => _main.Cursor;

    /// <summary>
    /// Gets the color the root wrapper told the host to paint behind the tree last (<see cref="WindowSurface.SetBackdrop"/>, design
    /// §13.2, "根の箱"); <see langword="null"/> before it told any.
    /// </summary>
    public Color? Backdrop => _main.Backdrop;

    /// <summary>
    /// Gets whether the root wrapper told the host last that the title bar is dark (<see cref="WindowSurface.SetDarkTitleBar"/>,
    /// design §13.2, "題名の棒"); <see langword="null"/> before it told any. It is what the window core gave the headless window,
    /// as it gives a desktop window's title bar.
    /// </summary>
    public bool? DarkTitleBar => _main.DarkTitleBar;

    /// <summary>
    /// Gets a value indicating whether the window is maximized: <see cref="SetMaximized"/> and
    /// <see cref="WindowControls.ToggleMaximize"/> change it. It is not maximized at the start.
    /// </summary>
    public bool IsMaximized => _main.IsMaximized;

    /// <summary>
    /// Gets the number of times the window was asked to minimize (<see cref="WindowControls.Minimize"/>, design §6.0.2,
    /// "ヘッドレス"). A headless window does not minimize.
    /// </summary>
    public int MinimizeRequests => _main.MinimizeRequests;

    /// <summary>
    /// Gets the number of times the window was asked to maximize or restore (<see cref="WindowControls.ToggleMaximize"/>); each
    /// request changes <see cref="IsMaximized"/>.
    /// </summary>
    public int ToggleMaximizeRequests => _main.ToggleMaximizeRequests;

    /// <summary>
    /// Gets the number of times the window was asked to close (<see cref="WindowControls.Close"/>). A headless window closes when the
    /// app is disposed.
    /// </summary>
    public int CloseRequests => _main.CloseRequests;

    /// <summary>
    /// Gets the windows that are open, the owned ones among them, in the order they opened: the one of <see cref="StartAsync"/> first, until it closes.
    /// </summary>
    public IReadOnlyList<HeadlessWindow> Windows => _windows;

    /// <summary>
    /// Gets the app's tray icons, in the order it added them (<c>XylemApp.AddTrayIcon</c>), until each is removed or the app ends.
    /// </summary>
    public IReadOnlyList<HeadlessTrayIcon> TrayIcons => _trayIcons;

    /// <summary>
    /// Gets the notifications the app shows (<c>XylemApp.ShowNotification</c>), in the order it showed them, as the notification
    /// center would hold them (design §6.0.3, "ヘッドレス"): one with the <see cref="AppNotification.Tag"/> of a shown one takes its
    /// place, and <c>XylemApp.RemoveNotificationRegistration</c> clears them.
    /// </summary>
    public IReadOnlyList<AppNotification> Notifications => _notifications;

    /// <summary>
    /// Gets the code the app ended with, which <c>XylemApp.Run</c> would return; <see langword="null"/> while it runs. An app ends when
    /// its last window closed (<see cref="HeadlessOptions.QuitMode"/>), or with <c>XylemApp.Quit</c>.
    /// </summary>
    public int? ExitCode => _app.ExitCode;

    /// <summary>
    /// Gets the text the window that kept the session open gave at the last <see cref="EndSession"/>
    /// (<see cref="WindowClosingEventArgs.ShutdownBlockReason"/>), which Windows would show; <see langword="null"/> when none gave one,
    /// or when the session ended.
    /// </summary>
    public string? ShutdownBlockReason { get; private set; }

    /// <summary>
    /// Ends the user's session, as Windows does at a sign-out or a shutdown (design §6.0.3, "OS の終了"): asks every window, in the
    /// order they opened, with <see cref="WindowCloseReason.OSShutdown"/>. When none stays open, closes them in the reverse of that
    /// order without asking again, and the app ends with the exit code 0. When one stays open, closes none and keeps the text of
    /// the first window that gave one in <see cref="ShutdownBlockReason"/>.
    /// </summary>
    /// <returns><see langword="true"/> when the session ended, also when the app had ended or had no window; <see langword="false"/>
    /// when a window kept it open.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    /// <exception cref="AggregateException">One or more cleanups or handlers of <see cref="WindowHandle.Closed"/> threw; the app
    /// ends.</exception>
    [UiThreadOnly]
    public bool EndSession()
    {
        VerifyRunning();
        ShutdownBlockReason = null;
        if (!_app.QueryEndSession(out _, out string? reason))
        {
            ShutdownBlockReason = reason;
            return false;
        }

        _app.EndSession();
        _ = DrainQueue();
        return true;
    }

    /// <summary>
    /// Opens another top-level window, as the app's code does with <c>XylemApp.OpenWindow</c>, at the scale and with the root wrapper of the
    /// app's <see cref="HeadlessOptions"/>, and makes it the active one.
    /// </summary>
    /// <param name="root">The root function: makes the window's content with <see cref="Elements"/> and returns it.</param>
    /// <param name="options">The window; <see langword="null"/> for the defaults of <see cref="WindowOptions"/>.</param>
    /// <returns>The window.</returns>
    /// <exception cref="ArgumentException">The options are none a window can have.</exception>
    /// <exception cref="InvalidOperationException">The app has ended, or the calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    [UiThreadOnly]
    public HeadlessWindow OpenWindow(Func<Element> root, WindowOptions? options = null)
    {
        VerifyRunning();
        WindowHandle handle = _app.OpenWindow(root, options);
        _ = DrainQueue();
        return WindowOf(handle.Core);
    }

    /// <summary>
    /// Gets the app's options.
    /// </summary>
    internal HeadlessOptions Options { get; }

    /// <summary>
    /// Gets the text tools of the app's windows.
    /// </summary>
    internal TextContext Text { get; }

    /// <summary>
    /// Gets the OS's settings of the app.
    /// </summary>
    internal HeadlessSettings Settings { get; }

    /// <inheritdoc/>
    WindowCore IAppHost.OpenWindow(Func<Element> root, WindowOptions? options, OwnedWindow? owned)
    {
        options ??= new WindowOptions();
        options.Verify(nameof(options));
        bool first = _made.Count == 0;
        string scopeName =
            first ? "HeadlessApp.StartAsync"
            : owned is null ? "HeadlessApp.OpenWindow"
            : "Elements.Window";
        var window = new HeadlessWindow(this, options, active: first, owned: owned);
        _made.Add(window);
        if (first)
        {
            _stacked.Add(window);
            _activated.Add(window);
        }

        try
        {
            window.Mount(root, scopeName, options);
        }
        catch
        {
            _made.Remove(window);
            _stacked.Remove(window);
            _activated.Remove(window);
            window.Core.Dispose();
            window.FreeRenderer();
            throw;
        }

        if (!window.Core.IsClosed)
        {
            _windows.Add(window);
        }

        return window.Core;
    }

    /// <inheritdoc/>
    WindowCore IAppHost.OpenToolWindow(ToolWindow tool)
    {
        tool.Options.Verify(nameof(tool));
        var window = new HeadlessWindow(this, tool.Options, active: false, tool: tool);
        _made.Add(window);
        try
        {
            window.Mount(tool.Root, "HeadlessApp.OpenToolWindow", tool.Options);
        }
        catch
        {
            _made.Remove(window);
            _activated.Remove(window);
            window.Core.Dispose();
            window.FreeRenderer();
            throw;
        }

        if (!window.Core.IsClosed)
        {
            _tools.Add(window);
        }

        return window.Core;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Nothing: a headless app has no loop (<see cref="ExitCode"/>).
    /// </remarks>
    void IAppHost.Quit(int exitCode) { }

    /// <inheritdoc/>
    IPlatformTrayIcon IAppHost.AddTrayIcon(TrayIcon icon)
    {
        var shown = new HeadlessTrayIcon(this, icon);
        _trayIcons.Add(shown);
        return shown;
    }

    /// <inheritdoc/>
    bool IAppHost.ShowNotification(AppNotification notification)
    {
        _ = AppId(nameof(IAppHost.ShowNotification));
        int shown = notification.Tag is { } tag ? _notifications.FindIndex(n => n.Tag == tag) : -1;
        if (shown >= 0)
        {
            _notifications[shown] = notification;
        }
        else
        {
            _notifications.Add(notification);
        }

        return true;
    }

    /// <inheritdoc/>
    void IAppHost.RemoveNotificationRegistration()
    {
        _ = AppId(nameof(IAppHost.RemoveNotificationRegistration));
        _notifications.Clear();
    }

    /// <summary>
    /// Presses one of the app's notifications, as the user does in the notification center (design §6.0.3, "ヘッドレス"):
    /// <see cref="HeadlessOptions.NotificationActivated"/> runs once with its arguments, from the queue, as a desktop app's does.
    /// The notification stays in <see cref="Notifications"/>.
    /// </summary>
    /// <param name="notification">A notification of <see cref="Notifications"/>.</param>
    /// <returns><see langword="false"/> when <see cref="Notifications"/> does not hold it, and nothing runs.</returns>
    [UiThreadOnly]
    public bool Activate(AppNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        UiThread.VerifyAccess();
        if (!_notifications.Contains(notification))
        {
            return false;
        }

        Activated(new NotificationActivation(notification.Arguments, LaunchedByNotification: false));
        return true;
    }

    // A press, which runs the app's handler from the queue.
    private void Activated(NotificationActivation press)
    {
        if (Options.NotificationActivated is { } handler)
        {
            Post(() => handler(press));
        }
    }

    private string AppId(string call) =>
        Options.AppId
        ?? throw new InvalidOperationException(
            $"XylemApp.{call} needs AppOptions.AppId: the OS shows an app's notifications under its ID (HeadlessOptions.AppId)."
        );

    /// <summary>
    /// Forgets a tray icon that was removed.
    /// </summary>
    /// <param name="icon">The icon.</param>
    internal void RemoveTrayIcon(HeadlessTrayIcon icon) => _trayIcons.Remove(icon);

    /// <inheritdoc/>
    void IAppHost.Post(Action callback) => Post(callback);

    /// <summary>
    /// Queues work on the UI thread, outside a batch as a message of the OS's loop runs.
    /// </summary>
    /// <param name="action">The work.</param>
    internal void Post(Action action) => _dispatcher.PostCallback(static state => ((Action)state!)(), action, batched: false);

    /// <summary>
    /// Returns the window of a core.
    /// </summary>
    /// <param name="core">The core.</param>
    /// <returns>The window.</returns>
    internal HeadlessWindow WindowOf(WindowCore core) => _made.Find(window => window.Core == core)!;

    /// <summary>
    /// Takes a window that closes out of the open ones.
    /// </summary>
    /// <param name="window">The window.</param>
    internal void RemoveWindow(HeadlessWindow window)
    {
        _ = _windows.Remove(window);
        _ = _tools.Remove(window);
    }

    /// <summary>
    /// Gets the developer tools' windows that are open, which are none of the app's (design §12.6, "画面").
    /// </summary>
    internal IReadOnlyList<HeadlessWindow> ToolWindows => _tools;

    /// <summary>
    /// Puts a window in front of the others.
    /// </summary>
    /// <param name="window">The window.</param>
    internal void Raise(HeadlessWindow window)
    {
        _stacked.Remove(window);
        _stacked.Add(window);
    }

    /// <inheritdoc/>
    WindowCore? IAppHost.WindowAt(Vector2 screenPoint)
    {
        HeadlessWindow? front = FrontAt(screenPoint, owner: null);

        // A window that another one owns stays in front of it, however they were activated.
        while (front is not null && FrontAt(screenPoint, front) is { } owned)
        {
            front = owned;
        }

        return front?.Core;
    }

    // The window in front at a point, among all of them or those one window owns. With no delegate: a drag asks at each move.
    private HeadlessWindow? FrontAt(Vector2 screenPoint, HeadlessWindow? owner)
    {
        for (int i = _stacked.Count - 1; i >= 0; i--)
        {
            HeadlessWindow window = _stacked[i];
            if ((owner is null || window.Owner == owner) && window.Covers(screenPoint))
            {
                return window;
            }
        }

        return null;
    }

    /// <summary>
    /// Activates a window as the OS does: the one that was active becomes inactive first. A window that goes away while it is active
    /// leaves the activation to the open window that had it last.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="active">Whether the window is active; <see langword="false"/> leaves no window active.</param>
    internal void SetActiveWindow(HeadlessWindow window, bool active)
    {
        HeadlessWindow? before = _activated.Find(other => other.IsActive && other != window);
        if (active)
        {
            Raise(window);
            _activated.Remove(window);
            _activated.Add(window);
            before?.TellActive(false);
        }

        window.TellActive(active);
    }

    /// <summary>
    /// Gives the activation of a window that was minimized to the window that had it last, or to none.
    /// </summary>
    /// <param name="window">The window.</param>
    internal void ActivateNext(HeadlessWindow window)
    {
        if (!window.IsActive)
        {
            return;
        }

        HeadlessWindow? next = _activated.FindLast(other => other != window && !other.IsHidden);
        if (next is null)
        {
            window.TellActive(false);
        }
        else
        {
            SetActiveWindow(next, active: true);
        }
    }

    /// <summary>
    /// Takes the notice that the OS's window of a window is gone.
    /// </summary>
    /// <param name="window">The window.</param>
    internal void WindowGone(HeadlessWindow window)
    {
        _activated.Remove(window);
        _stacked.Remove(window);
        if (window.IsActive && !_disposed && _activated.Count > 0)
        {
            SetActiveWindow(_activated[^1], active: true);
        }
    }

    /// <summary>
    /// Gets the window's core, for the tests of the developer tools, which join a window by it (design §12.6).
    /// </summary>
    internal WindowCore Core => _main.Core;

    /// <inheritdoc cref="HeadlessWindow.Tree"/>
    internal UiTree Tree => _main.Tree;

    /// <summary>
    /// Gets the app's one cache of decoded images.
    /// </summary>
    internal AppImageCache Images => _app.Images;

    /// <summary>
    /// Gets the renderer of the first window, whose device the later ones draw on; <see langword="null"/> while the first one opens, and
    /// for an app that draws nothing.
    /// </summary>
    internal HeadlessRenderer? FirstRenderer => _made.Count > 0 ? _made[0].Renderer : null;

    /// <summary>
    /// Gets the main window's glyph atlas, whose counts the tests of text under a moving scale read (row R13).
    /// </summary>
    internal GlyphAtlas Atlas => _main.Atlas;

    /// <summary>
    /// Gets the app's font provider, which a test of a change of the OS's fonts raises the change on: the test provider, unless
    /// <see cref="HeadlessOptions.Fonts"/> gave another.
    /// </summary>
    /// <exception cref="InvalidOperationException">The options gave a provider of their own.</exception>
    internal TestFontProvider Fonts =>
        _fonts as TestFontProvider ?? throw new InvalidOperationException("The app's fonts are the ones HeadlessOptions.Fonts gave.");

    /// <inheritdoc cref="HeadlessWindow.Frames"/>
    internal WindowFrames Frames => _main.Frames;

    /// <inheritdoc cref="HeadlessWindow.FramePending"/>
    internal bool FramePending => _main.FramePending;

    /// <inheritdoc cref="HeadlessWindow.Input"/>
    internal WindowInput Input => _main.Input;

    /// <inheritdoc cref="HeadlessWindow.Platform"/>
    internal HeadlessPlatform Platform => _main.Platform;

    /// <inheritdoc cref="HeadlessWindow.RootNode"/>
    internal NodeHandle RootNode => _main.RootNode;

    /// <summary>
    /// Starts an app: runs its root function, lays the tree out, and runs the first frame.
    /// </summary>
    /// <param name="root">The app's root function, which returns a node with no parent.</param>
    /// <param name="options">The window and the clock; the defaults when <see langword="null"/>.</param>
    /// <returns>The app.</returns>
    /// <exception cref="InvalidOperationException">
    /// The caller is not on <see cref="HeadlessSession"/>'s UI thread, or no default key bindings are registered (the test project
    /// is built without the source generator of <c>XylemUI.Core</c> and did not call <see cref="Keymap.RegisterDefaults"/>).
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The options' size, scale, frame interval, iterations, title bar, or backdrop are out of range, or their
    /// <see cref="HeadlessOptions.SupportedLocales"/> hold a <see langword="null"/>.
    /// </exception>
    public static Task<HeadlessApp> StartAsync(Func<Element> root, HeadlessOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        Keymap.RequireDefaults();
        options ??= new HeadlessOptions();
        if (!(options.Width > 0 && options.Height > 0 && float.IsFinite(options.Width) && float.IsFinite(options.Height)))
        {
            throw new ArgumentException("The window's width and height are finite numbers above 0.", nameof(options));
        }

        if (!(options.Scale > 0 && float.IsFinite(options.Scale)) || options.FrameInterval <= TimeSpan.Zero || options.MaxIterations < 1)
        {
            throw new ArgumentException("The scale and the frame interval are above 0, and the iterations at least 1.", nameof(options));
        }

        if (options.TitleBar is not (TitleBarKind.System or TitleBarKind.Custom))
        {
            throw new ArgumentException("The window's title bar is neither the OS's nor the tree's.", nameof(options));
        }

        if (options.Backdrop is not (WindowBackdrop.Solid or WindowBackdrop.Mica))
        {
            throw new ArgumentException("The window's backdrop is neither the theme's color nor Mica.", nameof(options));
        }

        WindowLocale.VerifySupported(options.SupportedLocales, nameof(options));
        AppCore.Verify(options.QuitMode, nameof(options));
        _ = WindowAppearance.Check(options.SystemAppearance, nameof(options));

        _ = HeadlessSession.Dispatcher;
        if (!UiThread.CheckAccess())
        {
            throw new InvalidOperationException("A headless app runs on HeadlessSession's UI thread: in HeadlessSession.Run or a [UiFact] test.");
        }

        return Task.FromResult(new HeadlessApp(root, options));
    }

    /// <inheritdoc cref="HeadlessWindow.Find"/>
    [UiThreadOnly]
    public Element Find(string key) => _main.Find(key);

    /// <inheritdoc cref="HeadlessWindow.FindAll"/>
    [UiThreadOnly]
    public IReadOnlyList<Element> FindAll(string key) => _main.FindAll(key);

    /// <inheritdoc cref="HeadlessWindow.FindByRole"/>
    [UiThreadOnly]
    public IReadOnlyList<Element> FindByRole(SemanticsRole role, string? name = null) => _main.FindByRole(role, name);

    /// <inheritdoc cref="HeadlessWindow.AccessibilityOf"/>
    [UiThreadOnly]
    public AccessibilityNodeInfo AccessibilityOf(Element element) => _main.AccessibilityOf(element);

    /// <summary>
    /// Gets or sets what makes the bridge of a window's accessibility tree when <see cref="AccessibilityTree"/> starts it and it has none:
    /// the repository's tests check each update there. <see langword="null"/>, no bridge, in an app's tests.
    /// </summary>
    internal static Func<AccessibilityTree, IAccessibilityBridge>? MakeBridge { get; set; }

    /// <summary>
    /// Gets the accessibility tree, made and brought up to date with the frame drawn last.
    /// </summary>
    /// <returns>The tree.</returns>
    internal AccessibilityTree AccessibilityTree() => _main.AccessibilityTree();

    /// <summary>
    /// Writes the frame drawn last to a PNG file (design §12.3): what an agent looks at to judge the UI.
    /// </summary>
    /// <param name="path">The file; its folder is made when missing.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <exception cref="InvalidOperationException">The app has no renderer (<see cref="HeadlessOptions.Renderer"/>).</exception>
    [UiThreadOnly]
    public async Task SaveScreenshotAsync(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Color[] pixels = _main.Capture(out int width, out int height);
        string? folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (folder is not null)
        {
            _ = Directory.CreateDirectory(folder);
        }

        await File.WriteAllBytesAsync(path, PngWriter.Encode(pixels, width, height)).ConfigureAwait(true);
    }

    /// <summary>
    /// Compares the frame drawn last with a golden of the test project's <c>Goldens/</c> folder (design §12.3, "Comparison"). With
    /// the environment variable <c>XYLEMUI_UPDATE_GOLDENS=1</c>, it writes the golden instead.
    /// </summary>
    /// <param name="name">The golden's file name, with <c>.png</c>; it may name a subfolder.</param>
    /// <param name="tolerance">How far the frame may be; <see cref="GoldenTolerance.Default"/> when <see langword="null"/>.</param>
    /// <returns>A task that completes when the comparison or the update is done.</returns>
    /// <exception cref="InvalidOperationException">The app has no renderer (<see cref="HeadlessOptions.Renderer"/>).</exception>
    /// <exception cref="GoldenMismatchException">The golden is missing, or differs by more than the tolerance; the frame and the
    /// image of the difference are written to the test's output folder's <c>GoldenFailures</c>.</exception>
    [UiThreadOnly]
    public Task MatchesGoldenAsync(string name, GoldenTolerance? tolerance = null)
    {
        Color[] pixels = _main.Capture(out int width, out int height);
        return Goldens.MatchAsync(name, pixels, width, height, tolerance ?? GoldenTolerance.Default);
    }

    /// <inheritdoc cref="HeadlessWindow.Focus"/>
    [UiThreadOnly]
    public bool Focus(Element element) => _main.Focus(element);

    /// <summary>
    /// Changes the languages the app sees as the OS's, as a change of the OS's settings does while a desktop window is open
    /// (design §4.11, "A change of the OS"): when the list differs, the app's locale is resolved again; then the work that queued
    /// runs.
    /// </summary>
    /// <remarks>
    /// A list equal to the one before, in its tags and their order, is no change: the app's resolving function
    /// (<see cref="HeadlessOptions.ResolveLocale"/>) does not run for it. Before row PL1's step 5 it ran for every call.
    /// </remarks>
    /// <param name="tags">The tags of the languages, most preferred first.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    public void SetSystemLocales(IReadOnlyList<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        VerifyRunning();
        Settings.SetUiLanguages(tags);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes whether the app sees the OS asking for times in 24-hour form, as a change of Windows' time format does while a
    /// desktop window is open (design §4.11, "The key of the 24-hour form"): the value of
    /// <see cref="Localization.Use24HourFormat"/> changes, and its readers run again only when the value differs; then the work that
    /// queued runs.
    /// </summary>
    /// <param name="use24HourFormat">Whether times are in 24-hour form.</param>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetUse24HourFormat(bool use24HourFormat)
    {
        VerifyRunning();
        Settings.SetUse24HourFormat(use24HourFormat);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes the appearance the app sees as the OS's, as a change of the OS's settings does while a desktop window is open
    /// (design §13.2, "ヘッドレス"): the readers of <see cref="SystemAppearance.Current"/> run again when the value changed, and only
    /// then; then the work that queued runs.
    /// </summary>
    /// <param name="value">The OS's appearance.</param>
    /// <exception cref="ArgumentException">The value has high-contrast colors while its high contrast is off, or none while it is
    /// on.</exception>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    public void SetSystemAppearance(SystemAppearance value)
    {
        VerifyRunning();
        Settings.SetAppearance(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes the key repeat the app sees as the OS's, as a change of Windows' keyboard settings does while a desktop window is
    /// open (design §6.0, "OS settings"): the window's tree takes the value when it differs, and a repeat button pressed after it
    /// uses it (design §13.1, "RepeatButton"); then the work that queued runs.
    /// </summary>
    /// <param name="value">The delay before the first repeat and the interval between the repeats after it.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetKeyboardRepeat(KeyboardRepeat value)
    {
        VerifyRunning();
        Settings.SetKeyboardRepeat(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes how long the app sees the OS as showing a notification, as a change of Windows' "Dismiss notifications after this
    /// amount of time" does while a desktop window is open (design §6.0, "OS settings"): the window's tree takes the value when it
    /// differs, and a toast shown after it uses it (design §13.1, "Toast"); then the work that queued runs.
    /// </summary>
    /// <param name="value">The time.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetMessageDuration(TimeSpan value)
    {
        VerifyRunning();
        Settings.SetMessageDuration(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes whether the app sees the OS as hiding the scroll bars, as turning "Always show scrollbars" on or off in Windows'
    /// accessibility settings does while a desktop window is open (design §13.1, "The scroll group"): the window's tree takes the
    /// value when it differs; then the work that queued runs.
    /// </summary>
    /// <param name="value">Whether the scroll bars hide.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetAutoHideScrollBars(bool value)
    {
        VerifyRunning();
        Settings.SetAutoHideScrollBars(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Changes whether the app sees the OS as forbidding showing a password, as a change of Windows' group policy
    /// <c>DisablePasswordReveal</c> does while a desktop window is open (design §13.1, "文字の入力の組"): the window's tree takes the
    /// value when it differs; then the work that queued runs.
    /// </summary>
    /// <param name="value">Whether showing a password is forbidden.</param>
    /// <exception cref="ObjectDisposedException">The app is disposed.</exception>
    [UiThreadOnly]
    internal void SetPasswordRevealDisabled(bool value)
    {
        VerifyRunning();
        Settings.SetPasswordRevealDisabled(value);
        _ = DrainQueue();
    }

    /// <summary>
    /// Makes the window of <see cref="StartAsync"/> active or inactive (<see cref="HeadlessWindow.SetActive"/>).
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    /// <exception cref="InvalidOperationException">The window closed, or the calling thread is not the UI thread.</exception>
    /// <exception cref="ObjectDisposedException">The app was disposed.</exception>
    [UiThreadOnly]
    public void SetActive(bool active) => _main.SetActive(active);

    /// <summary>
    /// Returns what the OS's hit test of a desktop window whose tree draws its title bar answers at a point of the window (design
    /// §6.0.2, decided in PR #1012's question 16): the window control area of the tree's mark there, from the last display lists, as
    /// <c>WM_NCHITTEST</c> finds it in the client area. The point is in logical pixels and is tested in the physical pixel the
    /// window's scale puts it in (the scale times the point, rounded down).
    /// </summary>
    /// <param name="x">The point's column, in logical pixels of the window.</param>
    /// <param name="y">The point's row, in logical pixels of the window.</param>
    /// <returns>The area; <see langword="null"/> for the client area: no mark, a node that takes a press before one, a point in a
    /// popup with no mark, a point outside the window, and every point of a window with the OS's title bar
    /// (<see cref="HeadlessOptions.TitleBar"/>), whose host reads no mark (design §6.0.2, "OS のタイトルバーの窓").</returns>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    public WindowControlArea? WindowControlAt(float x, float y) => _main.WindowControlAt(x, y);

    /// <summary>
    /// Maximizes the window or restores it, as the OS does (design §6.0.2, "ヘッドレス"): <see cref="WindowControls.IsMaximized"/>
    /// changes when the value differs; then the work that queued runs. It is not maximized at the start.
    /// </summary>
    /// <param name="maximized">Whether the window is maximized.</param>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    public void SetMaximized(bool maximized) => _main.SetMaximized(maximized);

    /// <summary>
    /// Gives the window a new size, as the OS does when the user drags its edge: the window lays out again at the next frame, and
    /// the renderer, if there is one, draws at the new size. Then the work that queued runs.
    /// </summary>
    /// <param name="width">The width, in logical pixels.</param>
    /// <param name="height">The height, in logical pixels.</param>
    /// <exception cref="InvalidOperationException">The app is not running.</exception>
    [UiThreadOnly]
    internal void Resize(float width, float height) => _main.Resize(width, height);

    /// <inheritdoc cref="HeadlessWindow.SetVisible"/>
    [UiThreadOnly]
    public void SetVisible(bool visible) => _main.SetVisible(visible);

    /// <summary>
    /// Runs frames and timers on the virtual clock until nothing is left to run (design §12.2). Each iteration runs the UI queue;
    /// then, if a frame is asked for, advances the clock by <see cref="HeadlessOptions.FrameInterval"/> and runs it; otherwise, if
    /// a timer is due, advances the clock to it and fires it. It returns when the queue is empty and no frame or timer is left.
    /// </summary>
    /// <returns>The number of iterations that ran something.</returns>
    /// <exception cref="InvalidOperationException">Something was left after <see cref="HeadlessOptions.MaxIterations"/>
    /// iterations, as an animation that never ends leaves a frame; the message names what was left.</exception>
    [UiThreadOnly]
    public int PumpAndSettle()
    {
        VerifyRunning();
        int iterations = 0;
        while (true)
        {
            bool queued = DrainQueue();
            bool frame = AnyFramePending();
            TimeSpan? timer = Time.UntilNextTimer();
            if (!queued && !frame && timer is null)
            {
                return iterations;
            }

            if (iterations == Options.MaxIterations)
            {
                throw new InvalidOperationException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"PumpAndSettle ran {iterations} iterations and did not settle: {Left(frame, queued)} was still left."
                    )
                );
            }

            iterations++;
            if (frame)
            {
                Time.Advance(Options.FrameInterval);
                RunPendingFrames();
            }
            else if (timer is { } until)
            {
                Time.Advance(until);
            }
        }
    }

    /// <summary>
    /// Advances the clock by <paramref name="duration"/>, firing the timers that fall due on the way, then runs the UI queue and
    /// one frame if a frame is asked for (Flutter's <c>pump(duration)</c>).
    /// </summary>
    /// <param name="duration">How far; 0 or more.</param>
    [UiThreadOnly]
    public void Pump(TimeSpan duration)
    {
        VerifyRunning();
        Time.Advance(duration);
        _ = DrainQueue();
        if (AnyFramePending())
        {
            RunPendingFrames();
            _ = DrainQueue();
        }
    }

    /// <summary>
    /// Closes the window, as the OS's close button does, runs what is left, and throws when a scope that the app made is still
    /// alive (design §12.5): an effect or a component that nothing disposes.
    /// </summary>
    /// <exception cref="InvalidOperationException">Scopes are alive; the message lists each with its owner and, when
    /// <see cref="ScopeTracker.CaptureStackTrace"/> is on, the stack that made it.</exception>
    [UiThreadOnly]
    public void AssertNoLeakedScopes()
    {
        VerifyRunning();
        foreach (HeadlessWindow window in _made)
        {
            window.Core.DisposeRoot();
        }

        _ = PumpAndSettle();
        var leaked = new List<TrackedScope>();
        ScopeTracker.ForEachActiveScope(scope =>
        {
            if (!_scopesBefore.Contains(scope.Id))
            {
                leaked.Add(scope);
            }
        });
        if (leaked.Count == 0)
        {
            return;
        }

        var message = new StringBuilder();
        message.Append(CultureInfo.InvariantCulture, $"{leaked.Count} scopes are alive after the window closed:");
        foreach (TrackedScope scope in leaked)
        {
            message.Append(CultureInfo.InvariantCulture, $"\n  scope {scope.Id} of {scope.Owner}");
            if (scope.IsEffect)
            {
                message.Append(" (effect)");
            }

            if (scope.StackTrace is { } stack)
            {
                message.Append('\n').Append(stack);
            }
        }

        throw new InvalidOperationException(message.ToString());
    }

    /// <summary>
    /// Returns the reports that <see cref="ErrorReporting"/> received and the test did not take yet, and forgets them, as
    /// <see cref="HeadlessSession.TakeExceptions"/> does (design §12.5, "未処理の例外").
    /// </summary>
    /// <returns>The reports, oldest first.</returns>
    /// <exception cref="ObjectDisposedException">The app is disposed: take them from <see cref="HeadlessSession"/> then.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public IReadOnlyList<ErrorReport> TakeExceptions()
    {
        VerifyRunning();
        return HeadlessSession.TakeExceptions();
    }

    /// <summary>
    /// Closes the window and frees what the app holds. A report the test did not take (<see cref="TakeExceptions"/>), and a frame
    /// or a timer that is still due, and a file dialog the test did not answer, fail the test (design §12.2, "The check at the end";
    /// §6.0.3, "ヘッドレス"): a timer left running moves another test's clock. What the app asked the clipboard to clear
    /// (<see cref="IClipboard.ClearAfter"/>) is cleared first, as a desktop app's end clears it (§6.0, "アプリを終える時"), so its timer
    /// is not one that is due.
    /// </summary>
    /// <returns>A task that has completed.</returns>
    /// <exception cref="AggregateException">Reports were left; what the app held is freed first.</exception>
    /// <exception cref="InvalidOperationException">A frame, a timer, or a file dialog was left; what the app held is freed first.</exception>
    [UiThreadOnly]
    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        Clipboard.End();
        bool frame = AnyFramePending();
        int timers = Time.PendingTimers;
        int dialogs = FileDialogs.Requests.Count;
        Free();

        // What the framework reported in the test, work on the UI thread that no test awaited included: the test sees it here.
        HeadlessSession.ThrowUntaken();

        if (frame || timers > 0)
        {
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The app ended with {(frame ? "a frame" : "no frame")} and {timers} timers still due; call PumpAndSettle first."
                )
            );
        }

        if (dialogs > 0)
        {
            throw new InvalidOperationException(
                "The app ended with a file dialog open; answer it with HeadlessFileDialogRequest.Choose or Cancel first."
            );
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Runs the UI queue until it is empty. What its work throws goes to <see cref="ErrorReporting"/>, which keeps it for the test.
    /// </summary>
    /// <returns><see langword="true"/> when it ran something.</returns>
    internal bool DrainQueue()
    {
        // The pictures an app gave its external surfaces are copied on another thread, which then posts to the queue: a frame run after
        // this shows them, whatever that thread's speed (design §5.0.5, "テストの `Pump`").
        bool ran = false;
        ExternalSurface.WaitForCopies();
        while (_dispatcher.Drain() > 0)
        {
            ran = true;
            ExternalSurface.WaitForCopies();
        }

        return ran;
    }

    /// <summary>
    /// Returns the center of a node's box in the window's physical pixels (<see cref="TreeSearch.CenterOf"/>).
    /// </summary>
    /// <param name="element">The node.</param>
    /// <returns>The point.</returns>
    internal (int X, int Y) CenterOf(Element element) => _main.CenterOf(element);

    /// <summary>
    /// Reads back the frame the window of <see cref="StartAsync"/> drew last (<see cref="HeadlessWindow"/>).
    /// </summary>
    /// <param name="width">The width of the frame.</param>
    /// <param name="height">The height of the frame.</param>
    /// <returns>The colors, row by row.</returns>
    internal Color[] Capture(out int width, out int height) => _main.Capture(out width, out height);

    /// <summary>
    /// Waits, in real time, until no element of the app's windows waits for a picture's decode, running the UI queue that the decodes
    /// post their results to; then runs the frames the results asked for, without moving the clock (design §12.3, "Comparison"). A
    /// golden or a screenshot is read back after it, so that it does not depend on how fast the thread pool decodes.
    /// </summary>
    /// <remarks>
    /// <see cref="PumpAndSettle"/> does not wait for the decodes (§12.2): a test can look at a part while its picture is read.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A decode did not end in <see cref="PictureTimeout"/>.</exception>
    internal void WaitForPictures()
    {
        if (!AnyWaitsForPictures())
        {
            return;
        }

        bool decoded = SpinWait.SpinUntil(
            () =>
            {
                _ = DrainQueue();
                return !AnyWaitsForPictures();
            },
            PictureTimeout
        );
        if (!decoded)
        {
            throw new InvalidOperationException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"A picture's decode did not end in {PictureTimeout.TotalSeconds} seconds, and the frame was not read back."
                )
            );
        }

        if (AnyFramePending())
        {
            RunPendingFrames();
            _ = DrainQueue();
        }
    }

    /// <summary>
    /// Throws when the app is disposed, or when the caller is not on the UI thread.
    /// </summary>
    internal void VerifyRunning()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        UiThread.VerifyAccess();
    }

    private static string Left(bool frame, bool queued) =>
        (frame, queued) switch
        {
            (true, true) => "a frame and work on the UI queue",
            (true, false) => "a frame",
            (false, true) => "work on the UI queue",
            _ => "a timer",
        };

    private bool AnyWaitsForPictures() =>
        _windows.Exists(static window => window.WaitsForPictures) || _tools.Exists(static window => window.WaitsForPictures);

    private bool AnyFramePending()
    {
        foreach (HeadlessWindow window in _windows)
        {
            if (window.FramePending)
            {
                return true;
            }
        }

        return _tools.Exists(static window => window.FramePending);
    }

    // One frame of each window that asked for one, in the order the windows opened. A frame may open and close windows.
    private void RunPendingFrames()
    {
        for (int i = 0; i < _windows.Count; i++)
        {
            _windows[i].RunPendingFrame();
        }

        for (int i = 0; i < _tools.Count; i++)
        {
            _tools[i].RunPendingFrame();
        }
    }

    // Frees what the app holds and gives the tracker back the state it had; the app is disposed after it.
    private void Free()
    {
        _disposed = true;

        // The app disposes its root scope, then the windows still open, as after a desktop app's loop; each core cancels its frame and
        // disposes its root and the window. The atlases, their rasterizers, and the renderers behind the targets and that made the
        // rasterizers go after.
        // What the app set on the thread goes back, and what it made is disposed, even when a cleanup of a root throws, so that
        // the next app on the thread reads neither this one's source of the keys' characters nor its scope tracker.
        try
        {
            _app.Dispose();
        }
        finally
        {
            _ = KeyCharacters.Use(_keysBefore);
            ScopeTracker.IsEnabled = _trackerWasEnabled;
            foreach (HeadlessWindow window in _made)
            {
                window.FreeRenderer();
            }

            Text.Dispose();
            (_fonts as IDisposable)?.Dispose();
        }
    }
}
