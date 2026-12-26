namespace XylemUI;

/// <summary>
/// How a window is shown (design §6.0.1, "窓の位置と状態").
/// </summary>
public enum WindowState : byte
{
    /// <summary>At its own place and size.</summary>
    Normal,

    /// <summary>Over the work area of its monitor, with its title bar.</summary>
    Maximized,

    /// <summary>Hidden to the taskbar.</summary>
    Minimized,

    /// <summary>Over the whole of its monitor, with no frame and no title bar of the OS.</summary>
    FullScreen,
}
