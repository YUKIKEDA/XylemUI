namespace XylemUI;

/// <summary>
/// What a window's tree reads and does about the window itself (design §6.0.2, "窓の操作と状態"): its title, who draws its title
/// bar, whether it is active and maximized, and its minimize, maximize, and close. Each window has one, which it provides at its
/// root under <see cref="Current"/>, as it provides its <see cref="WindowSurface"/>.
/// </summary>
/// <remarks>
/// The three operations post a request to the window and return at once: the window changes after the handler that asked returns,
/// through the same path as the OS's system menu (design §6.0.2, decided in PR #1012's question 10). After the window closed they do
/// nothing.
/// </remarks>
public sealed class WindowControls
{
    private readonly Signal<bool> _isActive;
    private readonly Signal<bool> _isMaximized;
    private readonly Signal<bool> _canMaximize;
    private IPlatformWindow? _window;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowControls"/> class for a window, with the window's values now.
    /// </summary>
    /// <param name="window">The window tier the operations go to.</param>
    internal WindowControls(IPlatformWindow window)
    {
        _window = window;
        Title = window.Title;
        TitleBar = window.TitleBar;
        _isActive = new Signal<bool>(window.IsActive, null);
        _isMaximized = new Signal<bool>(window.IsMaximized, null);
        _canMaximize = new Signal<bool>(!window.SizeLimits.IsFixed, null);
    }

    /// <summary>
    /// Gets the key of the window's controls (design §2.13): a window provides its own at its root. The key has no default, so a
    /// lookup outside a window throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public static Context<WindowControls> Current { get; } = new();

    /// <summary>
    /// Gets the window's title: the name a title bar drawn by the tree gives assistive technology.
    /// </summary>
    public string Title { get; }

    /// <summary>
    /// Gets who draws the window's title bar, as the window was opened with.
    /// </summary>
    public TitleBarKind TitleBar { get; }

    /// <summary>
    /// Gets whether the window is the active window, which takes the keyboard.
    /// </summary>
    public IReadOnlySignal<bool> IsActive => _isActive;

    /// <summary>
    /// Gets whether the window is maximized. It keeps its value while the window is minimized, whose title bar does not show.
    /// </summary>
    public IReadOnlySignal<bool> IsMaximized => _isMaximized;

    /// <summary>
    /// Gets whether the user may maximize the window: <see langword="false"/> while its smallest size is its largest
    /// (<see cref="WindowSizeLimits"/>). A title bar's maximize button is disabled then, unless the window is maximized, which it
    /// restores.
    /// </summary>
    public IReadOnlySignal<bool> CanMaximize => _canMaximize;

    /// <summary>
    /// Asks the window to minimize, as its minimize button does.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Minimize()
    {
        UiThread.VerifyAccess();
        _window?.Minimize();
    }

    /// <summary>
    /// Asks the window to restore when it is maximized, and to maximize otherwise, as its maximize button does. It does not
    /// maximize while <see cref="CanMaximize"/> is <see langword="false"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void ToggleMaximize()
    {
        UiThread.VerifyAccess();
        if (_canMaximize.Peek() || _isMaximized.Peek())
        {
            _window?.ToggleMaximize();
        }
    }

    /// <summary>
    /// Asks the window to close, as its close button does: the request the OS's close button makes.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Close()
    {
        UiThread.VerifyAccess();
        _window?.RequestClose();
    }

    /// <summary>
    /// Writes whether the window is active; an equal value changes nothing.
    /// </summary>
    /// <param name="active">Whether the window is active.</param>
    internal void SetActive(bool active)
    {
        // A signal's Set does nothing for an equal value: its readers run only on a change.
        _isActive.Set(active);
    }

    /// <summary>
    /// Writes whether the window is maximized; an equal value changes nothing.
    /// </summary>
    /// <param name="maximized">Whether the window is maximized.</param>
    internal void SetMaximized(bool maximized)
    {
        // A signal's Set does nothing for an equal value: its readers run only on a change.
        _isMaximized.Set(maximized);
    }

    /// <summary>
    /// Writes whether the user may maximize the window; an equal value changes nothing.
    /// </summary>
    /// <param name="can">Whether the user may.</param>
    internal void SetCanMaximize(bool can)
    {
        // A signal's Set does nothing for an equal value: its readers run only on a change.
        _canMaximize.Set(can);
    }

    /// <summary>
    /// Stops the operations from reaching the window: the window core calls it when its root is disposed, after which the window
    /// is closed or closing.
    /// </summary>
    internal void Unbind() => _window = null;
}
