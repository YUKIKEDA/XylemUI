namespace XylemUI;

/// <summary>
/// The developer tools as an app sees them (design §12.6): it tells them when it starts and ends and which windows it has. The UI
/// thread makes every call.
/// </summary>
internal interface IDevToolsHost
{
    /// <summary>
    /// The app starts, and has no window yet.
    /// </summary>
    /// <param name="dispatcher">The queue of the app's UI thread, which the tools' commands run in.</param>
    void RunStarted(UiDispatcher dispatcher);

    /// <summary>
    /// A window was opened, and its first frame drawn.
    /// </summary>
    /// <param name="core">The window's core.</param>
    void WindowOpened(WindowCore core);

    /// <summary>
    /// A window was closed: its tree is gone.
    /// </summary>
    /// <param name="core">The window's core.</param>
    void WindowClosed(WindowCore core);

    /// <summary>
    /// The app's loop ended, or the app failed to start; no command runs any more.
    /// </summary>
    void RunEnded();
}
