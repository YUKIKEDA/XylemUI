namespace XylemUI;

/// <summary>
/// A tray icon as the host shows it (design §6.0.3, "トレイ"). The host reads the picture, the tooltip, and the callbacks from the
/// <see cref="TrayIcon"/> it was given, and asks it again when one changes.
/// </summary>
internal interface IPlatformTrayIcon
{
    /// <summary>Gets a value indicating whether the notification area shows the icon now.</summary>
    bool IsAdded { get; }

    /// <summary>Shows the icon's picture and tooltip as the <see cref="TrayIcon"/> holds them now.</summary>
    [UiThreadOnly]
    void Changed();

    /// <summary>Removes the icon from the notification area. A second call does nothing.</summary>
    [UiThreadOnly]
    void Remove();
}
