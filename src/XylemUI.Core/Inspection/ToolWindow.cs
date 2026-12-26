namespace XylemUI;

/// <summary>
/// A window of the developer tools, which <see cref="AppCore.OpenToolWindow"/> opens (design §12.6, "画面"): it is none of the app's
/// windows, so it neither keeps the app open nor takes the app's values, actions, theme, or hot reloads.
/// </summary>
/// <param name="root">The root function.</param>
/// <param name="wrapper">The wrapper of the root function, in place of the theme the app chose for its windows.</param>
/// <param name="options">The window.</param>
/// <param name="closing">Takes the window's last place when it closes.</param>
internal sealed class ToolWindow(
    Func<Element> root,
    Func<Func<Element>, Element> wrapper,
    WindowOptions options,
    Action<WindowPlacement> closing
)
{
    /// <summary>
    /// Gets the root function.
    /// </summary>
    public Func<Element> Root { get; } = root;

    /// <summary>
    /// Gets the wrapper of the root function.
    /// </summary>
    public Func<Func<Element>, Element> Wrapper { get; } = wrapper;

    /// <summary>
    /// Gets the window's options.
    /// </summary>
    public WindowOptions Options { get; } = options;

    /// <summary>
    /// Gets what takes the window's last place when it closes, before its root goes.
    /// </summary>
    public Action<WindowPlacement> Closing { get; } = closing;
}
