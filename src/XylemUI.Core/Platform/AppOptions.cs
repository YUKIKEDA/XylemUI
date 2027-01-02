using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// What an app sets for all its windows (design §6.0.1).
/// </summary>
public sealed record AppOptions
{
    private readonly string? _appId;
    private readonly Func<IPlatformNotifications, string, Action<NotificationActivation>, Action>? _notificationStart;

    /// <summary>
    /// Gets when the app ends by itself; <see cref="XylemUI.QuitMode.Default"/> by default.
    /// </summary>
    public QuitMode QuitMode { get; init; } = QuitMode.Default;

    /// <summary>
    /// Gets the app's ID for the OS's notifications (design §6.0.3, "通知", "ID"), in the form "Contoso.Notes"; on Windows, the
    /// app's AppUserModelID. <see langword="null"/>, the default, shows no notification: <c>XylemApp.ShowNotification</c> throws.
    /// The ID is used for the notifications and for the name of the folder of a web view's data (XylemUI.WebView), not for the grouping
    /// of the taskbar's buttons.
    /// </summary>
    public string? AppId
    {
        get => _appId;
        init => (_appId, _notificationStart) = (value, StartOf(value));
    }

    /// <summary>
    /// Gets the app's name in its notifications; <see langword="null"/>, the default, for the executable's name.
    /// </summary>
    public string? AppDisplayName { get; init; }

    /// <summary>
    /// Gets what a press of one of the app's notifications runs, on the UI thread, one call for each press (design §6.0.3,
    /// "受け取り"). A press of a notification of a closed app starts the app, and the call comes after the app's start function has
    /// returned; that function then has 60 seconds, after which Windows gives the press up. <see langword="null"/> drops the
    /// presses.
    /// </summary>
    public Action<NotificationActivation>? NotificationActivated { get; init; }

    /// <summary>
    /// Gets what starts the notifications of an app with an <see cref="AppId"/>: it registers the activator and returns what stops
    /// it; <see langword="null"/> without an ID.
    /// </summary>
    internal Func<IPlatformNotifications, string, Action<NotificationActivation>, Action>? NotificationStart => _notificationStart;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppOptions";
        }

        var text = RecordText.Begin("AppOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    // The start of the notifications is reached only from AppId's init accessor, so that NativeAOT drops it, with the
    // registration and the activator, from an app that writes no ID (design §6.0.3, "通知"; an app without notifications pays as
    // for the tray).
    private static Func<IPlatformNotifications, string, Action<NotificationActivation>, Action>? StartOf(string? appId) =>
        appId is null
            ? null
            : static (notifications, id, activated) =>
            {
                notifications.Start(id, activated);
                return notifications.Stop;
            };
}
