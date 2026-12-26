namespace XylemUI;

/// <summary>
/// An icon of the app in the OS's notification area, which <c>XylemApp.AddTrayIcon</c> returns (design §6.0.3, "トレイ"). It belongs
/// to the app, not to a window: it stays while no window is open, and goes when the app ends or <see cref="Remove"/> is called.
/// </summary>
public sealed class TrayIcon
{
    private readonly AppCore _app;
    private readonly TrayIconOptions _options;
    private IPlatformTrayIcon? _platform;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrayIcon"/> class for <paramref name="app"/>.
    /// </summary>
    /// <param name="app">The app.</param>
    /// <param name="options">The icon.</param>
    internal TrayIcon(AppCore app, TrayIconOptions options)
    {
        _app = app;
        _options = options;
        Icon = options.Icon;
        HighContrastIcon = options.HighContrastIcon;
        ToolTip = options.ToolTip;
    }

    /// <summary>
    /// Gets a value indicating whether the notification area shows the icon now. It is <see langword="false"/> while Explorer does
    /// not run or did not take the icon, until the next time it makes the taskbar, and after <see cref="Remove"/> or the app's end.
    /// An app that hides its window to the tray keeps the window when the icon is not shown.
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public bool IsAdded
    {
        get
        {
            UiThread.VerifyAccess();
            return _platform?.IsAdded == true;
        }
    }

    /// <summary>Gets the picture shown now.</summary>
    internal ImageSource Icon { get; private set; }

    /// <summary>Gets the picture shown in high contrast; null for <see cref="Icon"/>.</summary>
    internal ImageSource? HighContrastIcon { get; private set; }

    /// <summary>Gets the tooltip shown now, before the notification area cuts it.</summary>
    internal string ToolTip { get; private set; }

    /// <summary>Gets a value indicating whether the icon was removed, by the app or as the app ended.</summary>
    internal bool IsRemoved { get; private set; }

    /// <summary>
    /// Changes the picture, and the one for high contrast. After <see cref="Remove"/> it does nothing.
    /// </summary>
    /// <param name="icon">The picture.</param>
    /// <param name="highContrastIcon">The picture while the OS is in high contrast; <see langword="null"/> for
    /// <paramref name="icon"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="icon"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetIcon(ImageSource icon, ImageSource? highContrastIcon = null)
    {
        ArgumentNullException.ThrowIfNull(icon);
        UiThread.VerifyAccess();
        if (IsRemoved)
        {
            return;
        }

        (Icon, HighContrastIcon) = (icon, highContrastIcon);
        _platform?.Changed();
    }

    /// <summary>
    /// Changes the tooltip; Windows shows at most 127 characters. After <see cref="Remove"/> it does nothing.
    /// </summary>
    /// <param name="toolTip">The tooltip.</param>
    /// <exception cref="ArgumentNullException"><paramref name="toolTip"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetToolTip(string toolTip)
    {
        ArgumentNullException.ThrowIfNull(toolTip);
        UiThread.VerifyAccess();
        if (IsRemoved)
        {
            return;
        }

        ToolTip = toolTip;
        _platform?.Changed();
    }

    /// <summary>Removes the icon from the notification area. A second call does nothing.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Remove()
    {
        UiThread.VerifyAccess();
        if (IsRemoved)
        {
            return;
        }

        IsRemoved = true;
        _app.Forget(this);
        IPlatformTrayIcon? platform = _platform;
        _platform = null;
        platform?.Remove();
    }

    /// <summary>Gives the icon the host's icon that shows it.</summary>
    /// <param name="platform">The host's icon.</param>
    internal void Attach(IPlatformTrayIcon platform) => _platform = platform;

    /// <summary>
    /// Calls <see cref="TrayIconOptions.Invoked"/> in the app's root scope; what it throws goes to <see cref="ErrorReporting"/>.
    /// </summary>
    [UiThreadOnly]
    internal void Invoke()
    {
        if (IsRemoved || _options.Invoked is not { } invoked)
        {
            return;
        }

        try
        {
            _ = Scope.Run(_app.RootScope, invoked);
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Input);
        }
    }

    /// <summary>
    /// Makes the menu's entries with <see cref="TrayIconOptions.Menu"/> in the app's root scope, where a title finds the app's
    /// dictionaries; what it throws goes to <see cref="ErrorReporting"/>, and no menu opens.
    /// </summary>
    /// <returns>The entries; null for no menu.</returns>
    [UiThreadOnly]
    internal IReadOnlyList<AppMenuItem>? MakeMenu()
    {
        if (IsRemoved || _options.Menu is not { } menu)
        {
            return null;
        }

        IReadOnlyList<AppMenuItem>? items = null;
        try
        {
            _ = Scope.Run(_app.RootScope, () => items = menu());
        }
        catch (Exception exception) when (exception is not InvariantViolationException)
        {
            ErrorReporting.Report(exception, ExceptionSource.Input);
            return null;
        }

        return items is { Count: > 0 } ? items : null;
    }

    /// <summary>Gets the scope a menu's titles are read in: the app's root scope.</summary>
    internal ScopeHandle MenuScope => _app.RootScope;

    /// <summary>Returns whether an action of the menu would be handled now (<see cref="AppCore.CanDispatch"/>).</summary>
    /// <param name="action">The action.</param>
    /// <returns>Whether a handler would take it.</returns>
    [UiThreadOnly]
    internal bool CanDispatch(IAction action) => _app.CanDispatch(action);

    /// <summary>Sends an action of the menu (<see cref="AppCore.Dispatch"/>).</summary>
    /// <param name="action">The action.</param>
    [UiThreadOnly]
    internal void Dispatch(IAction action) => _ = _app.Dispatch(action);
}
