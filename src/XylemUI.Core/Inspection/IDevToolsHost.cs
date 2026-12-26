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
    /// A key comes to a window, the app's or the tools', before anything in it: the tools take the key that opens their window
    /// (design §12.6, "画面").
    /// </summary>
    /// <param name="tree">The window's tree.</param>
    /// <param name="input">The key.</param>
    /// <returns>Whether the tools took it: the window does not get it.</returns>
    bool TakesKey(UiTree tree, in KeyInput input);

    /// <summary>
    /// The app's loop ended, or the app failed to start; no command runs any more.
    /// </summary>
    void RunEnded();
}
