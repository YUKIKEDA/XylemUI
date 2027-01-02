using XylemUI.Text;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The app tier of the Windows host (design §6.0): the UI thread's message loop, its dispatcher, OLE, DirectWrite's fonts and glyph
/// rasterizers, the OS's settings, the clipboard, the URI launcher, the Direct3D device, and the windows it opens (<see cref="Win32PlatformWindow"/>). Making it initializes OLE on the UI thread, and sets the loop's dispatcher as <see cref="UiDispatcher.Current"/>
/// and as the thread's synchronization context, and its writer of the standard error as <see cref="ErrorReporting.StandardError"/>;
/// disposing it releases the device, puts back the dispatcher, the context, and the writer it replaced, disposes the settings, uninitializes OLE, and
/// disposes the fonts.
/// </summary>
/// <remarks>
/// The loop is <see cref="Win32MessageLoop"/>, which is static: the process has one UI thread. The exceptions that callbacks throw
/// go to Core's <see cref="ErrorReporting"/> (design §2.2.2, "未処理の例外の行き先").
/// </remarks>
internal sealed partial class Win32PlatformApp : IPlatformApp
{
    private readonly IUiDispatcher? _previousDispatcher;
    private readonly SynchronizationContext? _previousContext;
    private readonly Action<string>? _previousStandardError;
    private readonly Win32PlatformSettings _settings;
    private readonly DirectWriteFontProvider _fonts;
    private readonly Win32Clipboard _clipboard = new();
    private Win32Graphics? _graphics;
    private Win32SessionWindow? _session;
    private Win32Notifications? _notifications;
    private Win32TrayIcons? _trayIcons;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32PlatformApp"/> class on the UI thread. When it throws, it has changed
    /// nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The calling thread is not the UI thread, the thread is in COM's multithreaded apartment (the app's <c>Main</c> lacks
    /// <c>[STAThread]</c>), OLE failed to initialize, or DirectWrite could not create the fonts' factory, fallback, or collection.
    /// </exception>
    [UiThreadOnly]
    public Win32PlatformApp()
    {
        // Checks the thread first, so that a thread that is not the UI thread throws with OLE untouched and no fonts made.
        Dispatcher = Win32MessageLoop.Dispatcher;

        // The UI thread's one font provider (design §3.2), which follows the OS's fonts through the loop's queue (design §4.5, "OS
        // のフォントの変化"). DirectWrite's shared factory needs no COM apartment, and a provider that
        // throws has released what it made, so it comes before OLE: a failure here leaves nothing to put back.
        _fonts = new DirectWriteFontProvider(Dispatcher.SynchronizationContext);

        // Before the first window, which makes its DirectManipulation viewport with COM and registers its drop target with OLE
        // (design §7, "Touch and pen", I1c; "Drag and drop"). It throws before the dispatcher and the context change, so a
        // failure leaves only the fonts to dispose.
        try
        {
            Com.InitializeUiThread();
        }
        catch
        {
            _fonts.Dispose();
            throw;
        }

        // The OS's appearance activates WinRT's UISettings (design §13.2, "WinRT の呼び方"), so Windows' settings are read in the
        // apartment OLE's initialization entered. A failure puts back OLE and the fonts, in the reverse of the order they were made.
        try
        {
            _settings = new Win32PlatformSettings();
        }
        catch
        {
            Com.UninitializeUiThread();
            _fonts.Dispose();
            throw;
        }

        // The loop's queue is where workers post, from the root function on (design §2.12). The loop's context goes in before the
        // window too: the root function makes elements that keep it, as an image does, whose decode posts its result to it
        // (design §5.0.4, "Decoding threads"; Issue #785).
        _previousContext = SynchronizationContext.Current;
        _previousDispatcher = UiDispatcher.Exchange(Dispatcher);
        Dispatcher.Open();
        SynchronizationContext.SetSynchronizationContext(Dispatcher.SynchronizationContext);

        // The default handler writes the reports to the standard error through the host (design §2.2.2, question E13).
        _previousStandardError = ErrorReporting.StandardError;
        ErrorReporting.StandardError = Win32StandardError.Write;
    }

    /// <inheritdoc />
    public UiDispatcher Dispatcher { get; }

    /// <inheritdoc />
    /// <remarks>
    /// DirectWrite's system font fallback (<see cref="DirectWriteFontProvider"/>), made with the host and disposed with it.
    /// </remarks>
    public IFontProvider Fonts => _fonts;

    /// <inheritdoc />
    /// <remarks>
    /// Read when the host is made, and again on each <c>WM_SETTINGCHANGE</c>, <c>WM_SYSCOLORCHANGE</c>, and
    /// <c>WM_DWMCOLORIZATIONCOLORCHANGED</c> the host's window receives, and on each <c>AutoHideScrollBarsChanged</c> of
    /// <c>UISettings</c>.
    /// </remarks>
    public IPlatformSettings Settings => _settings;

    /// <inheritdoc />
    public IClipboard Clipboard => _clipboard;

    /// <inheritdoc />
    public System.Text.Rune KeyCharacter(Key key) => Win32Keys.Character(key);

    /// <inheritdoc />
    /// <remarks>
    /// The URI is given to <c>ShellExecuteExW</c> on a new thread (<see cref="Win32Launcher"/>). A scheme no app handles makes
    /// Windows show its window to choose an app, and gives <see langword="true"/> (design §6.0, "URI を開く口", question 12).
    /// </remarks>
    [UiThreadOnly]
    public Task<bool> LaunchUriAsync(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        UiThread.VerifyAccess();
        return Launcher.Accepts(uri) ? Win32Launcher.LaunchUri(uri, Dispatcher) : Task.FromResult(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The path is given to <c>ShellExecuteExW</c> with the type's default verb on a new thread (<see cref="Win32Launcher"/>). A
    /// type no app handles makes Windows show its window to choose an app (design §6.0, "ファイルを開く口と選んで示す口").
    /// </remarks>
    [UiThreadOnly]
    public Task<bool> LaunchFileAsync(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        UiThread.VerifyAccess();
        return Launcher.AcceptsPath(path) ? Win32Launcher.LaunchFile(path, Dispatcher) : Task.FromResult(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The path is parsed with <c>SHParseDisplayName</c> and given to <c>SHOpenFolderAndSelectItems</c> on a new thread
    /// (<see cref="Win32Launcher"/>); when the selection fails, the folder that holds the item is opened as
    /// <see cref="LaunchFileAsync"/> opens it.
    /// </remarks>
    [UiThreadOnly]
    public Task<bool> RevealPathAsync(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        UiThread.VerifyAccess();
        return Launcher.AcceptsPath(path) ? Win32Launcher.RevealPath(path, Dispatcher) : Task.FromResult(false);
    }

    /// <summary>
    /// Gets a value indicating whether the windows the host opens draw with the WARP software rasterizer, for the tests.
    /// </summary>
    internal bool UseWarp { get; init; }

    /// <summary>
    /// Gets a function that makes, from the renderer of each window the host opens, the target the window gives its core; for the
    /// end-to-end benchmark, which times the draw and the present through it, on the frames and on the synchronous resize path
    /// (Issue #933). <see langword="null"/> gives the core the renderer itself.
    /// </summary>
    internal Func<IRenderTarget, IRenderTarget>? WrapTarget { get; init; }

    /// <inheritdoc />
    /// <remarks>
    /// Each window has its frame clock and its swap chain, and all of them draw on one device, which the first window's renderer
    /// makes (<see cref="Win32Graphics"/>). A window whose tree draws its title bar (<see cref="TitleBarKind.Custom"/>) keeps its
    /// style, has no top edge, and answers the OS's hit test with the tree's window control areas (design §6.0.2). A window opened
    /// with <see cref="WindowBackdrop.Mica"/> shows the OS's material from build 22621 on (design §6.0.2, "Mica の描き方").
    /// </remarks>
    [UiThreadOnly]
    public IPlatformWindow OpenWindow(WindowCore core, WindowSpec spec, IPlatformWindow? owner = null)
    {
        UiThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(spec);
        _graphics ??= new Win32Graphics(UseWarp);
        var window = new Win32PlatformWindow(
            core,
            _settings,
            spec.Title,
            spec.Width,
            spec.Height,
            wrapTarget: WrapTarget,
            titleBar: spec.TitleBar,
            backdrop: spec.Backdrop,
            graphics: _graphics,
            position: spec.Position,
            state: spec.State,
            owner: (owner as Win32PlatformWindow)?.Window,
            sizeLimits: spec.SizeLimits
        );
        Keep(window.Window, core);
        return window;
    }

    /// <inheritdoc />
    public IGlyphRasterizer CreateRasterizer() => new DirectWriteGlyphRasterizer();

    /// <inheritdoc />
    public ISessionEnd? SessionEnd { get; set; }

    /// <inheritdoc />
    /// <remarks>
    /// Makes the hidden top-level window that receives the session's end (<see cref="Win32SessionWindow"/>, design §6.0.3, "受ける窓")
    /// when no tray icon made it before; <see cref="Dispose"/> destroys it.
    /// </remarks>
    [UiThreadOnly]
    public int Run()
    {
        _ = Session();
        return Win32MessageLoop.Run();
    }

    /// <inheritdoc />
    [UiThreadOnly]
    public IPlatformTrayIcon AddTrayIcon(TrayIcon icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        UiThread.VerifyAccess();
        return (_trayIcons ??= new Win32TrayIcons(Session(), _settings)).Add(icon);
    }

    /// <inheritdoc />
    public IPlatformNotifications Notifications => _notifications ??= new Win32Notifications(NotificationRegistration.User);

    // The hidden window, made when first needed: at the start of the loop, or for a tray icon that the app's start function adds
    // before it (作り手の選択: the start function runs before the loop).
    private Win32SessionWindow Session() => _session ??= new Win32SessionWindow(() => SessionEnd, _clipboard);

    /// <inheritdoc />
    [UiThreadOnly]
    public void Quit(int exitCode) => Win32MessageLoop.Quit(exitCode);

    /// <inheritdoc />
    public void Wake() => Win32MessageLoop.Wake();

    /// <summary>
    /// Releases the device, puts back the dispatcher and the synchronization context that the constructor replaced, disposes the settings, uninitializes
    /// OLE, and disposes the fonts. A second call on the UI thread does nothing. A call off the UI thread throws and changes nothing (design §6.0).
    /// </summary>
    /// <remarks>
    /// The app disposes the host after the window core and the text tools made from <see cref="Fonts"/> (design §6.0, "The order
    /// of creation", step 8), so nothing reads the fonts after this.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Dispose()
    {
        // Before the flag: another thread would put back its own context, uninitialize OLE where it was never initialized, and
        // leave the UI thread's OLE initialized, since the flag would already be set.
        UiThread.VerifyAccess();
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // The windows and their renderers are gone by now (design §6.0, "The order of creation", step 8). The app removed its tray
        // icons as it ended; what is left goes with the window that receives their messages.
        // What the app asked to clear goes as it ends (design §6.0, "アプリを終える時").
        _clipboard.End();
        _graphics?.Dispose();
        _trayIcons?.Dispose();
        _session?.Dispose();

        // The headless tests run a real window's loop inside work of their own UI thread, whose queue they post to afterwards.
        SynchronizationContext.SetSynchronizationContext(_previousContext);
        _ = UiDispatcher.Exchange(_previousDispatcher);

        // No loop drains the queue from here on: a worker that waits in Send is let go (design §2.12).
        Dispatcher.Close();
        ErrorReporting.StandardError = _previousStandardError;

        // Before OLE, in whose apartment the settings made their UISettings: the handler of its event is removed here.
        _settings.Dispose();
        Com.UninitializeUiThread();

        // In the reverse of the order the constructor made them: the fonts were made before OLE.
        _fonts.Dispose();
    }
}
