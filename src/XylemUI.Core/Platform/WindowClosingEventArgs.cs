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
}
