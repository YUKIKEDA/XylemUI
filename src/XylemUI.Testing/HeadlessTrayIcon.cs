namespace XylemUI.Testing;

/// <summary>
/// A tray icon of a headless app (design §6.0.3, "トレイ", "ヘッドレス"): what it shows, and the user's choices on it, as the
/// notification area would send them. <see cref="HeadlessApp.TrayIcons"/> holds the ones the app has.
/// </summary>
public sealed class HeadlessTrayIcon : IPlatformTrayIcon
{
    private readonly HeadlessApp _app;
    private readonly TrayIcon _owner;
    private bool _removed;

    /// <summary>
    /// Initializes a new instance of the <see cref="HeadlessTrayIcon"/> class for an icon the app added.
    /// </summary>
    /// <param name="app">The headless app.</param>
    /// <param name="owner">The app's icon.</param>
    internal HeadlessTrayIcon(HeadlessApp app, TrayIcon owner) => (_app, _owner) = (app, owner);

    /// <summary>
    /// Gets the picture the icon shows now: the one for high contrast while the app's appearance is in high contrast and the icon
    /// has one (<see cref="HeadlessApp.SetSystemAppearance"/>), else its picture.
    /// </summary>
    public ImageSource Icon => _app.Settings.Appearance.HighContrast && _owner.HighContrastIcon is { } contrast ? contrast : _owner.Icon;

    /// <summary>Gets the tooltip the icon has, before the notification area cuts it.</summary>
    public string ToolTip => _owner.ToolTip;

    /// <inheritdoc cref="IPlatformTrayIcon.IsAdded"/>
    bool IPlatformTrayIcon.IsAdded => !_removed;

    /// <summary>Chooses the icon, as a click of the left button or Enter on it does: calls <see cref="TrayIconOptions.Invoked"/>.</summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the icon was removed.</exception>
    [UiThreadOnly]
    public void Invoke()
    {
        VerifyShown();
        _owner.Invoke();
        _ = _app.PumpAndSettle();
    }

    /// <summary>Opens the icon's menu, as the right button does, and returns its entries.</summary>
    /// <returns>The entries <see cref="TrayIconOptions.Menu"/> made; null when the icon has no menu, or it made none.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the icon was removed.</exception>
    [UiThreadOnly]
    public IReadOnlyList<AppMenuItem>? OpenMenu()
    {
        VerifyShown();
        return _owner.MakeMenu();
    }

    /// <summary>
    /// Chooses an entry of the menu, as a click on it does: an entry of an action sends it through the window that was active last,
    /// or with no window open, to the app's handlers; a command calls its handler. An entry that cannot be chosen now, as the
    /// menu would show it grayed, does nothing.
    /// </summary>
    /// <param name="item">An entry that <see cref="OpenMenu"/> returned, or one of its submenus.</param>
    /// <returns>Whether the entry could be chosen.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the icon was removed.</exception>
    [UiThreadOnly]
    public bool Choose(AppMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        VerifyShown();
        bool chosen;
        switch (item)
        {
            case AppMenuAction entry when _owner.CanDispatch(entry.Action):
                _owner.Dispatch(entry.Action);
                chosen = true;
                break;
            case AppMenuCommand { CanChoose: true } entry:
                entry.OnSelect!();
                chosen = true;
                break;
            default:
                chosen = false;
                break;
        }

        _ = _app.PumpAndSettle();
        return chosen;
    }

    /// <inheritdoc/>
    void IPlatformTrayIcon.Changed() { }

    /// <inheritdoc/>
    void IPlatformTrayIcon.Remove()
    {
        _removed = true;
        _app.RemoveTrayIcon(this);
    }

    private void VerifyShown()
    {
        _app.VerifyRunning();
        if (_removed)
        {
            throw new InvalidOperationException("The tray icon was removed.");
        }
    }
}
