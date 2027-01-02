using System.Numerics;

namespace XylemUI;

/// <summary>
/// What <see cref="AppCore"/> asks of the app it belongs to, a desktop one or a headless one, so that both open windows and end
/// under the same rules (design §6.0.1, "置き場所").
/// </summary>
internal interface IAppHost
{
    /// <summary>
    /// Opens a window: makes its core and its window, runs the root function under the app's root scope, or under the opener's for a
    /// window that another one owns, and shows the window after its first frame.
    /// </summary>
    /// <param name="root">The root function.</param>
    /// <param name="options">The window; <see langword="null"/> for the defaults.</param>
    /// <param name="owned">What declared the window, for one that another window owns; <see langword="null"/> for a top-level
    /// one.</param>
    /// <returns>The window's core. What was made is gone when the call throws.</returns>
    [UiThreadOnly]
    WindowCore OpenWindow(Func<Element> root, WindowOptions? options, OwnedWindow? owned);

    /// <summary>
    /// Opens a window of the developer tools, as <see cref="OpenWindow"/> does the app's (<see cref="AppCore.OpenToolWindow"/>).
    /// </summary>
    /// <param name="tool">The window.</param>
    /// <returns>The window's core. What was made is gone when the call throws.</returns>
    [UiThreadOnly]
    WindowCore OpenToolWindow(ToolWindow tool);

    /// <summary>
    /// Returns the app's window in front at a point of the screen, for a drag that goes over it (design §6.0.1, "窓をまたぐドラッグ").
    /// </summary>
    /// <param name="screenPoint">The point, in physical pixels of the screen.</param>
    /// <returns>The window's core, of a disabled window and of the developer tools' too, so that no drag goes through one;
    /// <see langword="null"/> when another app's window is in front there, or none.</returns>
    [UiThreadOnly]
    WindowCore? WindowAt(Vector2 screenPoint);

    /// <summary>
    /// Ends the app's loop, if it runs.
    /// </summary>
    /// <param name="exitCode">The app's exit code.</param>
    [UiThreadOnly]
    void Quit(int exitCode);

    /// <summary>
    /// Shows a tray icon in the notification area (design §6.0.3, "トレイ"), with what <paramref name="icon"/> holds.
    /// </summary>
    /// <param name="icon">The icon.</param>
    /// <returns>The host's icon; it shows the icon from the next time Explorer makes the taskbar when it could not now.</returns>
    [UiThreadOnly]
    IPlatformTrayIcon AddTrayIcon(TrayIcon icon);

    /// <summary>
    /// Shows a notification of the app (design §6.0.3, "通知").
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <returns><see langword="false"/> when the OS shows none.</returns>
    /// <exception cref="InvalidOperationException">The app has no <see cref="AppOptions.AppId"/>.</exception>
    /// <exception cref="ArgumentException">A text holds a character that a notification cannot hold.</exception>
    [UiThreadOnly]
    bool ShowNotification(AppNotification notification);

    /// <summary>
    /// Removes the app's registration for notifications and its notifications in the notification center (design §6.0.3, "消す口").
    /// </summary>
    /// <exception cref="InvalidOperationException">The app has no <see cref="AppOptions.AppId"/>.</exception>
    [UiThreadOnly]
    void RemoveNotificationRegistration();

    /// <summary>
    /// Runs a callback on the UI thread after what runs on it now, outside a batch: a call to the OS that sends messages back to the
    /// app's windows waits there for the end of the reactive flow.
    /// </summary>
    /// <param name="callback">The callback.</param>
    [UiThreadOnly]
    void Post(Action callback);
}
