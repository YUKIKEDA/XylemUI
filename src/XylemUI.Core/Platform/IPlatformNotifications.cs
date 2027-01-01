namespace XylemUI;

/// <summary>
/// The OS's notifications as the host gives them (design §6.0.3, "通知"): showing one, the registration that lets a press start
/// the app, and the presses.
/// </summary>
internal interface IPlatformNotifications
{
    /// <summary>
    /// Shows a notification, registering the app first when this process has not (design §6.0.3, "HKCU に書く物").
    /// </summary>
    /// <param name="appId">The app's ID (<see cref="AppOptions.AppId"/>).</param>
    /// <param name="displayName">The name the notification shows; <see langword="null"/> for the executable's.</param>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="false"/> when the OS shows no notification of this process (it runs elevated).</returns>
    [UiThreadOnly]
    bool Show(string appId, string? displayName, AppNotification notification);

    /// <summary>
    /// Removes the app's registration and its notifications in the notification center (design §6.0.3, "消す口"). The next
    /// <see cref="Show"/> registers it again.
    /// </summary>
    /// <param name="appId">The app's ID.</param>
    [UiThreadOnly]
    void RemoveRegistration(string appId);

    /// <summary>
    /// Takes the presses of the app's notifications from now until <see cref="Stop"/> (design §6.0.3, "押された時"), and corrects
    /// the registration of an executable that was moved (design §6.0.3, "動かした実行ファイル").
    /// </summary>
    /// <param name="appId">The app's ID.</param>
    /// <param name="activated">What runs on the UI thread, from the queue, for each press.</param>
    [UiThreadOnly]
    void Start(string appId, Action<NotificationActivation> activated);

    /// <summary>Stops taking the presses. Not started, it does nothing.</summary>
    [UiThreadOnly]
    void Stop();
}
