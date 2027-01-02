namespace XylemUI;

/// <summary>
/// The question of <see cref="WindowHandle.Closing"/>: whether the window may close (design §6.0.1, "閉じる順と取り消し").
/// </summary>
public sealed class WindowClosingEventArgs : EventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WindowClosingEventArgs"/> class.
    /// </summary>
    /// <param name="reason">Why the window is asked.</param>
    internal WindowClosingEventArgs(WindowCloseReason reason) => Reason = reason;

    /// <summary>
    /// Gets why the window is asked.
    /// </summary>
    public WindowCloseReason Reason { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the window stays open. With <see cref="WindowCloseReason.AppQuit"/>, one window that
    /// stays open keeps the app and every other window open too.
    /// </summary>
    public bool Cancel { get; set; }

    /// <summary>
    /// Gets or sets, with <see cref="WindowCloseReason.OSShutdown"/>, the text Windows shows in its list of the apps that keep the
    /// session from ending, when <see cref="Cancel"/> is <see langword="true"/>; <see langword="null"/> for none. The first window that
    /// cancels with a text gives it. It does nothing with another reason, or when the window does not cancel. Windows cuts a long
    /// text when it shows it (design §6.0.3, "止める理由").
    /// </summary>
    public string? ShutdownBlockReason { get; set; }
}
