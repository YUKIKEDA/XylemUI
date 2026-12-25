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
}
