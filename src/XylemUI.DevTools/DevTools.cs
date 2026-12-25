namespace XylemUI;

/// <summary>
/// The developer tools of an app (design §12.6): with them, a terminal or an AI agent on the same machine can look into the running
/// app's tree.
/// </summary>
public static class DevTools
{
    /// <summary>
    /// Puts the developer tools in the app, for every window it opens. Called once, on the thread that becomes the UI thread, before
    /// <c>XylemApp.Run</c>. A publish turns the tools off, and this call then does nothing, so an app keeps the line in what it ships;
    /// a publish with the MSBuild property <c>XylemUIDevToolsSupport</c> set to <c>true</c> keeps them.
    /// </summary>
    /// <param name="options">What the tools do; <see langword="null"/> for the defaults of <see cref="DevToolsOptions"/>.</param>
    /// <exception cref="InvalidOperationException">The tools are enabled already, an app has started in this process, or another thread
    /// is the UI thread.</exception>
    public static void Enable(DevToolsOptions? options = null)
    {
        if (!DevToolsSupport.IsSupported)
        {
            return;
        }

        UiThread.Initialize();
        if (DevToolsSupport.Host is not null)
        {
            throw new InvalidOperationException("The developer tools are enabled already; DevTools.Enable is called once.");
        }

        if (DevToolsSupport.HasRun)
        {
            throw new InvalidOperationException("An app has already started; DevTools.Enable is called before XylemApp.Run.");
        }

        DevToolsSupport.Host = new DevToolsHost(options ?? new DevToolsOptions());
    }
}
