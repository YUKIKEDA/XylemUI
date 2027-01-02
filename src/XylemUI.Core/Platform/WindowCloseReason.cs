namespace XylemUI;

/// <summary>
/// Why a window is asked whether it may close (<see cref="WindowHandle.Closing"/>, design §6.0.1).
/// </summary>
public enum WindowCloseReason : byte
{
    /// <summary>The user closed it: its close button, Alt+F4, or the taskbar.</summary>
    User,

    /// <summary>The app's code closed it (<see cref="WindowHandle.Close"/>).</summary>
    Code,

    /// <summary>The window that owns it closes, by the user or by the app's code.</summary>
    OwnerClosing,

    /// <summary>The app ends (<c>XylemApp.Quit</c>).</summary>
    AppQuit,

    /// <summary>
    /// The user's session ends: a sign-out, a shutdown, a restart, or an installer's Restart Manager (design §6.0.3, "OS の終了").
    /// Windows waits about 5 seconds for the answer and then lets the user choose to go on or cancel, so a handler does no heavy
    /// work. One window that stays open keeps the session and every window open, and
    /// <see cref="WindowClosingEventArgs.ShutdownBlockReason"/> is the text Windows shows for it. When none stays open, the windows
    /// close as the session ends, without being asked again. A forced end is not asked.
    /// </summary>
    OSShutdown,
}
