using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The app (design §2.13, "The window"; §6.0.1): <see cref="Run(Func{Element}, WindowOptions?, AppOptions?)"/> opens a window, builds
/// its tree from the root function, and runs the UI thread's message loop until the app ends; the other members open more windows,
/// give values and actions to all of them, and end the app.
/// </summary>
/// <remarks>
/// The members other than <c>Run</c> work while an app runs: in the start function, and later until <c>Run</c> returns; also in an
/// app that a test runs headless. Before and after, they throw <see cref="InvalidOperationException"/>.
/// </remarks>
public static class XylemApp
{
    // The color behind the tree. The text that sets no color is black (WindowFrames), so the window is white, as Avalonia's light
    // theme draws a window.
    private static readonly Color Background = Color.FromRgb(0xFFFFFF);

    private static bool _running;

    /// <summary>
    /// Opens a window whose content <paramref name="root"/> makes, and runs the message loop until the app ends: with the default
    /// <see cref="QuitMode"/>, when the last window closed. The calling thread becomes the UI thread. <paramref name="root"/> runs
    /// once, in the window's root scope; closing the window
    /// disposes that scope, which takes out every node, handler, and effect it made.
    /// </summary>
    /// <param name="root">The root function: makes the window's content with <see cref="Elements"/> and returns it.</param>
    /// <param name="options">The window; <see langword="null"/> for the defaults of <see cref="WindowOptions"/>.</param>
    /// <param name="app">What holds for all the windows; <see langword="null"/> for the defaults of <see cref="AppOptions"/>.</param>
    /// <returns>The exit code: 0 when the last window closed, or the one <see cref="Quit"/> was given.</returns>
    /// <exception cref="InvalidOperationException">
    /// Another thread is the UI thread, a message loop already runs, no platform host is registered for the runtime identifier
    /// (the app references no host for it, or is built without the source generator of <c>XylemUI.Core</c>; design §6.0), the
    /// calling thread is in COM's multithreaded apartment (the Windows host; the app's <c>Main</c> lacks <c>[STAThread]</c>), the
    /// window, its renderer, or the root wrapper failed, or no default key bindings are registered (the app is built without the
    /// source generator of <c>XylemUI.Core</c> and did not call <see cref="Keymap.RegisterDefaults"/>). A root function that throws
    /// does not fail the run: it is reported, and the window shows the error node (design §2.2.2).
    /// </exception>
    /// <exception cref="ArgumentException">The options' size is not a positive number, their
    /// <see cref="WindowOptions.SupportedLocales"/> hold a <see langword="null"/>, or their <see cref="WindowOptions.TitleBar"/> is
    /// none of the values of <see cref="TitleBarKind"/>, or <paramref name="app"/>'s quit mode is none of the values of
    /// <see cref="QuitMode"/>.</exception>
    [UiThreadOnly]
    public static int Run(Func<Element> root, WindowOptions? options = null, AppOptions? app = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        return Run(() => _ = OpenWindow(root, options), app);
    }

    /// <summary>
    /// Runs an app that <paramref name="start"/> begins: it gives values to every window (<see cref="Provide"/>), adds the actions of
    /// the app (<see cref="OnAction"/>), and opens the first windows (<see cref="OpenWindow(Func{Element}, WindowOptions?)"/>). It runs
    /// once, in the app's root scope, before the message loop; the loop then runs until the app ends. The calling thread becomes the
    /// UI thread.
    /// </summary>
    /// <remarks>
    /// An app that opened no window in <paramref name="start"/> goes on until a window it opened later closed, or until
    /// <see cref="Quit"/>.
    /// </remarks>
    /// <param name="start">What begins the app.</param>
    /// <param name="app">What holds for all the windows; <see langword="null"/> for the defaults of <see cref="AppOptions"/>.</param>
    /// <returns>The exit code: 0 when the last window closed, or the one <see cref="Quit"/> was given.</returns>
    /// <exception cref="InvalidOperationException">
    /// The app cannot run, as <see cref="Run(Func{Element}, WindowOptions?, AppOptions?)"/> lists; what <paramref name="start"/> throws
    /// comes out too.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="app"/>'s quit mode is none of the values of
    /// <see cref="QuitMode"/>.</exception>
    [UiThreadOnly]
    public static int Run(Action start, AppOptions? app = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        QuitMode mode = app?.QuitMode ?? QuitMode.Default;
        AppCore.Verify(mode, nameof(app));
        Keymap.RequireDefaults();
        UiThread.Initialize();
        if (_running)
        {
            throw new InvalidOperationException("XylemApp.Run runs one message loop; it already runs.");
        }

        // The host the app was built with, which its module initializer registered (design §6.0, "ホストの選び方"). Read before the
        // loop counts as running, so that a run that throws for want of one leaves, as the throw above does, only the calling
        // thread recorded as the UI thread: no loop counts as running, and no dispatcher or window is made.
        Func<IPlatformApp> factory = PlatformHostRegistry.Factory
            ?? throw new InvalidOperationException(
                "No platform host is registered for the runtime identifier '"
                    + RuntimeInformation.RuntimeIdentifier
                    + "': the app references no host for it, or is built without the source generator of XylemUI.Core."
            );

        _running = true;
        try
        {
            // The host sets its dispatcher and the loop's synchronization context before the window, whose root function makes
            // elements that use them, and the Windows host initializes OLE (design §6.0, "The order of creation"). Declared first,
            // it is disposed after the app core (which disposes the windows) and the text tools, and puts back what it replaced
            // when anything from here on throws too, so that the app can run again. A host that throws while it is made has
            // changed nothing. The text tools are the UI thread's one set, made from the host's fonts, which the host disposes
            // after them.
            using IPlatformApp platform = factory();

            // The menus read the characters of the keys that have no name from the host while the loop runs (design §7, "名前の無い
            // キー"); the source before it comes back when the run ends.
            Func<Key, Rune>? keys = KeyCharacters.Use(platform.KeyCharacter);
            try
            {
                // The developer tools the app enabled (design §12.6). A publish leaves these calls out (DevToolsSupport.IsSupported).
                if (DevToolsSupport.IsSupported)
                {
                    DevToolsSupport.RunStarted(platform.Dispatcher);
                }

                using var text = new TextContext(platform.Fonts);
                using var host = new Host(platform, text, app);

                // The app's root scope comes before the first window, whose root belongs to it; it goes after the loop, with the
                // windows still open (design §6.0.1, "Scope の持ち主とアプリの根").
                using var core = new AppCore("XylemApp.Run", host, mode) { AppId = app?.AppId };

                // The OS asks the windows when the user's session ends, while the loop runs (design §6.0.3, "OS の終了").
                platform.SessionEnd = new SessionEnd(core);
                try
                {
                    core.Start(start);

                    // An app that ended in its start function runs no loop.
                    if (core.ExitCode is { } code)
                    {
                        return code;
                    }

                    // The presses of the app's notifications come from here on (design §6.0.3, "押された時"): a process that a
                    // press started has given COM its class within 60 seconds once the start function has returned.
                    host.StartNotifications();
                    return host.RunLoop();
                }
                finally
                {
                    host.StopNotifications();
                    platform.SessionEnd = null;
                }
            }
            finally
            {
                if (DevToolsSupport.IsSupported)
                {
                    DevToolsSupport.Host?.RunEnded();
                }

                _ = KeyCharacters.Use(keys);
            }
        }
        finally
        {
            _running = false;
        }
    }

    /// <summary>
    /// Opens a top-level window whose content <paramref name="root"/> makes, draws its first frame, and shows it. The window belongs to
    /// the app, wherever the call stands: a window opened in a button's handler stays when the button goes.
    /// </summary>
    /// <remarks>
    /// Inside another window's frame, as in an effect a layout value runs, the window is made at once and shows after the loop drew its
    /// first frame.
    /// </remarks>
    /// <param name="root">The root function: makes the window's content with <see cref="Elements"/> and returns it.</param>
    /// <param name="options">The window; <see langword="null"/> for the defaults of <see cref="WindowOptions"/>.</param>
    /// <returns>The window.</returns>
    /// <exception cref="InvalidOperationException">No app runs, or it has ended; the calling thread is not the UI thread; a computed
    /// value is computing; or the window, its renderer, or the root wrapper failed, which leaves the other windows as they
    /// were.</exception>
    /// <exception cref="ArgumentException">The options are none a window can have, as
    /// <see cref="Run(Func{Element}, WindowOptions?, AppOptions?)"/> lists.</exception>
    [UiThreadOnly]
    public static WindowHandle OpenWindow(Func<Element> root, WindowOptions? options = null) =>
        AppCore.Require(nameof(OpenWindow)).OpenWindow(root, options);

    /// <summary>
    /// Gets the top-level windows that are open, in the order they opened. The list follows the windows as they open and close.
    /// </summary>
    /// <exception cref="InvalidOperationException">No app runs, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static IReadOnlyList<WindowHandle> Windows => AppCore.Require(nameof(Windows)).Windows;

    /// <summary>
    /// Ends the app when every window agrees: raises <see cref="WindowHandle.Closing"/> of each with
    /// <see cref="WindowCloseReason.AppQuit"/>, in the order they opened, also after one cancelled. When none did, it closes the
    /// windows, the last opened first, disposes the app's root scope, and ends the loop.
    /// </summary>
    /// <param name="exitCode">What <c>Run</c> returns.</param>
    /// <returns><see langword="true"/> when the app ends, also when it had ended already. <see langword="false"/> when a window stays
    /// open, and every other one with it; also inside a handler of <see cref="WindowHandle.Closing"/>, where a window is being
    /// asked.</returns>
    /// <exception cref="InvalidOperationException">No app runs, or the calling thread is not the UI thread.</exception>
    /// <exception cref="AggregateException">One or more cleanups or handlers of <see cref="WindowHandle.Closed"/> threw; the app
    /// ends.</exception>
    [UiThreadOnly]
    public static bool Quit(int exitCode = 0) => AppCore.Require(nameof(Quit)).Quit(exitCode);

    /// <summary>
    /// Adds an icon of the app to the OS's notification area (design §6.0.3, "トレイ"). It belongs to the app, not to a window: it
    /// stays while no window is open, and goes with <see cref="TrayIcon.Remove"/> or when the app ends.
    /// </summary>
    /// <param name="options">The icon: its picture, its tooltip, its menu, and what choosing it does.</param>
    /// <returns>The icon, which changes it and removes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/>, its picture, or its tooltip is
    /// <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No app runs, or it has ended; or the calling thread is not the UI
    /// thread.</exception>
    [UiThreadOnly]
    public static TrayIcon AddTrayIcon(TrayIconOptions options) => AppCore.Require(nameof(AddTrayIcon)).AddTrayIcon(options);

    /// <summary>
    /// Shows a notification of the app (design §6.0.3, "通知"): on Windows, a toast in the corner of the screen that stays in the
    /// notification center under <see cref="AppOptions.AppDisplayName"/>. A press of it runs
    /// <see cref="AppOptions.NotificationActivated"/>, and starts the app when it has closed. The first call of a process registers
    /// the app under the current user (no administrator is needed); <see cref="RemoveNotificationRegistration"/> removes it.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="false"/> when the OS shows nothing: on Windows, when the app runs elevated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="notification"/>, its title, its body, or its arguments is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The title, the body, or the arguments hold a character that XML 1.0 cannot hold: a
    /// control character other than tab, line feed, and carriage return, or a surrogate without its pair.</exception>
    /// <exception cref="InvalidOperationException">No app runs, or it has ended; it has no <see cref="AppOptions.AppId"/>; or the
    /// calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static bool ShowNotification(AppNotification notification) => AppCore.Require(nameof(ShowNotification)).ShowNotification(notification);

    /// <summary>
    /// Removes what <see cref="ShowNotification"/> registered, and the app's notifications in the notification center (design §6.0.3,
    /// "消す口"): in place of an uninstaller, which a single executable does not have, or for a setting that stops the app's
    /// notifications. Nothing is registered again until the next <see cref="ShowNotification"/>, also across starts; an app that
    /// stops its notifications keeps them stopped by not calling it.
    /// </summary>
    /// <exception cref="InvalidOperationException">No app runs, or it has ended; it has no <see cref="AppOptions.AppId"/>; or the
    /// calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static void RemoveNotificationRegistration() => AppCore.Require(nameof(RemoveNotificationRegistration)).RemoveNotificationRegistration();

    /// <summary>
    /// Gives a value to every window of the app: <see cref="Context{T}.Use"/> finds it in each window's tree, behind a value the
    /// window provides itself.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="key">The context.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">It is not called in the start function of
    /// <see cref="Run(Action, AppOptions?)"/>, or a window opened already; no app runs; or the calling thread is not the UI
    /// thread.</exception>
    [UiThreadOnly]
    public static void Provide<T>(Context<T> key, T value) => AppCore.Require(nameof(Provide)).Provide(key, value);

    /// <summary>
    /// Handles an action in every window, such as Ctrl+N for a new one: the handler runs when no element between the focus and the
    /// root of the active window took the action. It belongs to the current scope and goes with it: added in the start function, it
    /// stays as long as the app.
    /// </summary>
    /// <typeparam name="TAction">The type of the action.</typeparam>
    /// <param name="handler">The handler.</param>
    /// <param name="can">What answers whether the handler can take an action now, for the menus and the command palette, which read it
    /// again when a signal it read changes; <see langword="null"/> when it always can.</param>
    /// <exception cref="InvalidOperationException">No app runs, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public static void OnAction<TAction>(ActionHandler<TAction> handler, Func<TAction, bool>? can = null)
        where TAction : class, IAction => AppCore.Require(nameof(OnAction)).AddActionHandler(handler, can);

    /// <summary>
    /// Makes a window core, has <paramref name="app"/> open its window hidden, connects them, runs the root function, draws the
    /// first frame at the window's size, gives the tree to assistive technology, and then shows the window: steps 4 to 7 of the
    /// order of creation (design §6.0). What was made is disposed when a step throws.
    /// </summary>
    /// <remarks>
    /// The first frame runs inside <see cref="WindowCore.Mount"/>, which presents it before it returns, and the root wrapper has
    /// told the window its title bar and the backdrop by then; the window then shows with them, as Flutter's Windows runner shows
    /// its window from the callback of its first frame (Issue #907). No loop turn comes between the frame and the show, so a root
    /// wrapper or a first frame that throws leaves no hidden window behind: the core is disposed, which destroys the window, and
    /// the exception goes to the caller, as it did when the window showed before the root function ran.
    /// </remarks>
    /// <param name="app">The host that opens the window.</param>
    /// <param name="text">The text tools of the UI thread; the caller disposes them after the core.</param>
    /// <param name="atlas">The glyph atlas of the UI thread's windows; the caller disposes it after the cores.</param>
    /// <param name="root">The root function.</param>
    /// <param name="options">The window.</param>
    /// <param name="show"><see langword="true"/> to show the window after its first frame; the tests keep it hidden.</param>
    /// <param name="tool">What a window of the developer tools is made from; <see langword="null"/> for a window of the app.</param>
    /// <param name="owned">What declared the window, for one that another window owns.</param>
    /// <returns>The window core, which owns the window; the caller disposes it.</returns>
    /// <exception cref="ArgumentException">The options' size is not a positive number, their supported locales hold a
    /// <see langword="null"/>, their title bar is none of the values of <see cref="TitleBarKind"/>, or their backdrop is none of
    /// the values of <see cref="WindowBackdrop"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the window, its renderer, or the root
    /// wrapper failed.</exception>
    internal static WindowCore OpenWindow(
        IPlatformApp app,
        TextContext text,
        GlyphAtlas atlas,
        Func<Element> root,
        WindowOptions options,
        bool show,
        ToolWindow? tool = null,
        OwnedWindow? owned = null
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(options);
        options.Verify(nameof(options));
        UiThread.VerifyAccess();
        var core = new WindowCore(
            text,
            app.Settings,
            app.Clipboard,
            new PlatformLauncher(app),
            options.SupportedLocales,
            options.ResolveLocale,
            AppCore.Current?.Images
        )
        {
            Tool = tool,
            Owned = owned,
        };
        Size opening = options.SizeLimits.Clamp(new Size(options.Width, options.Height));
        try
        {
            IPlatformWindow window = app.OpenWindow(
                core,
                new WindowSpec
                {
                    Title = options.Title,
                    Width = opening.Width,
                    Height = opening.Height,
                    SizeLimits = options.SizeLimits,
                    TitleBar = options.TitleBar,
                    Position = options.Position,
                    State = options.State,
                    Backdrop = options.Backdrop,
                },
                owned?.Owner.Window
            );
            core.Connect(window, atlas, Background);
            window.Attach();

            // The root function in the theme's wrapper the app chose (design §13.2, "根で置くもの"), then the first frame at the
            // window's size in logical pixels: the host's physical size divided by its scale (design §6.0, "The order of creation",
            // step 7). The window is hidden, and a hidden window has its client size and the scale of its monitor. The OS's
            // appearance is the app tier's settings', which the host read again when it opened the window (design §13.2,
            // "OS の見た目").
            (int width, int height) = window.ClientSize;
            float scale = window.ScaleFactor;
            var size = new Size(width / scale, height / scale);
            Func<Func<Element>, Element>? wrapper = tool is null ? WindowRoot.ReadWrapper() : tool.Wrapper;
            core.Mount(root, wrapper, app.Settings.Appearance, owned is null ? "XylemApp.Run" : "Elements.Window", size, scale);

            // The tree has its root now: assistive technology that asked before then gets the tree.
            // The first frame was presented in Mount, with the title bar and the backdrop the wrapper told: the window shows with
            // them, not with a light title bar and an empty client area first (Issue #907). A window opened inside another one's
            // frame gets both after its first frame, which the loop runs (design §6.0.1, "フレームの中の OpenWindow").
            core.AfterFirstFrame(() =>
            {
                window.RootMounted();
                if (show && !core.IsClosed)
                {
                    window.Show();
                }
            });

            return core;
        }
        catch
        {
            core.Dispose();
            throw;
        }
    }

    // What the host asks the app core when the user's session ends (design §6.0.3, "OS の終了").
    private sealed class SessionEnd(AppCore core) : ISessionEnd
    {
        public bool Query(out IPlatformWindow? blocker, out string? reason)
        {
            bool agreed = core.QueryEndSession(out WindowHandle? window, out reason);
            blocker = window?.Core.Window;
            return agreed;
        }

        public void End() => core.EndSession();
    }

    // The app core's way to the OS: the host, with the UI thread's one set of text tools and one glyph atlas, made with the first window
    // and disposed after the last (design §6.0.1, "グリフアトラス").
    private sealed class Host(IPlatformApp platform, TextContext text, AppOptions? app) : IAppHost, IDisposable
    {
        private GlyphAtlas? _atlas;
        private bool _loopRuns;
        private Action? _stopNotifications;

        private GlyphAtlas Atlas => _atlas ??= new GlyphAtlas(platform.CreateRasterizer);

        public WindowCore OpenWindow(Func<Element> root, WindowOptions? options, OwnedWindow? owned)
        {
            WindowCore core = XylemApp.OpenWindow(platform, text, Atlas, root, options ?? new WindowOptions(), show: true, owned: owned);

            // The developer tools list every window of the app; they are not told of one that closed while it opened.
            if (DevToolsSupport.IsSupported && !core.IsClosed)
            {
                DevToolsSupport.Host?.WindowOpened(core);
                core.Closed += (_, _) => DevToolsSupport.Host?.WindowClosed(core);
            }

            return core;
        }

        public WindowCore OpenToolWindow(ToolWindow tool) =>
            XylemApp.OpenWindow(platform, text, Atlas, tool.Root, tool.Options, show: true, tool: tool);

        public void Dispose() => _atlas?.Dispose();

        public void Quit(int exitCode)
        {
            // Before the loop there is nothing to end, and the message would wait for the next run.
            if (_loopRuns)
            {
                platform.Quit(exitCode);
            }
        }

        public WindowCore? WindowAt(Vector2 screenPoint) => platform.WindowAt(screenPoint);

        public IPlatformTrayIcon AddTrayIcon(TrayIcon icon) => platform.AddTrayIcon(icon);

        public bool ShowNotification(AppNotification notification) =>
            platform.Notifications.Show(AppId(nameof(ShowNotification)), app!.AppDisplayName, notification);

        public void RemoveNotificationRegistration() => platform.Notifications.RemoveRegistration(AppId(nameof(RemoveNotificationRegistration)));

        public void StartNotifications()
        {
            if (app?.NotificationStart is { } start)
            {
                Action<NotificationActivation>? activated = app.NotificationActivated;
                _stopNotifications = start(platform.Notifications, app.AppId!, press => activated?.Invoke(press));
            }
        }

        public void StopNotifications()
        {
            if (_stopNotifications is { } stop)
            {
                _stopNotifications = null;
                stop();
            }
        }

        public void Post(Action callback) => platform.Dispatcher.PostCallback(static state => ((Action)state!)(), callback, batched: false);

        public int RunLoop()
        {
            _loopRuns = true;
            return platform.Run();
        }

        private string AppId(string call) =>
            app?.AppId
            ?? throw new InvalidOperationException($"XylemApp.{call} needs AppOptions.AppId: the OS shows an app's notifications under its ID.");
    }
}
