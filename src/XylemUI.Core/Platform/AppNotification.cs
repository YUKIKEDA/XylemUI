using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// A notification of the app that the OS shows (design §6.0.3, "通知"): on Windows, a toast in the corner of the screen that stays
/// in the notification center. The app shows it with <c>XylemApp.ShowNotification</c>.
/// </summary>
/// <param name="Title">The first line, in bold.</param>
/// <param name="Body">The text under the title.</param>
public sealed record AppNotification(string Title, string Body)
{
    /// <summary>
    /// Gets the text given back to <see cref="AppOptions.NotificationActivated"/> when the user presses the notification, also when
    /// the press starts the app; empty by default.
    /// </summary>
    public string Arguments { get; init; } = string.Empty;

    /// <summary>
    /// Gets the mark of what the notification tells: a notification with the same tag replaces the one shown before it, as "4 new
    /// messages" replaces "3 new messages"; <see langword="null"/> replaces none.
    /// </summary>
    public string? Tag { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "AppNotification";
        }

        var text = RecordText.Begin("AppNotification");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// A press of one of the app's notifications (design §6.0.3, "通知", "受け取り").
/// </summary>
/// <param name="Arguments">The notification's <see cref="AppNotification.Arguments"/>.</param>
/// <param name="LaunchedByNotification">
/// Whether the press started the app: true for the first press of a process that the OS started for it, false for every other.
/// </param>
public readonly record struct NotificationActivation(string Arguments, bool LaunchedByNotification)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "NotificationActivation";
        }

        var text = RecordText.Begin("NotificationActivation");
        return RecordText.End(text, PrintMembers(text));
    }
}
