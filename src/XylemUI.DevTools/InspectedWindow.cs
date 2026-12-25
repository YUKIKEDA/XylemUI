namespace XylemUI;

/// <summary>
/// A window of the app that the developer tools look into.
/// </summary>
/// <param name="id">The number that names it to the tools, from 1; no other window of the run gets it.</param>
/// <param name="title">Its title.</param>
/// <param name="core">Its core, which only the UI thread touches.</param>
internal sealed class InspectedWindow(int id, string title, WindowCore core)
{
    /// <summary>
    /// Gets the number that names the window to the tools.
    /// </summary>
    public int Id { get; } = id;

    /// <summary>
    /// Gets the window's title.
    /// </summary>
    public string Title { get; } = title;

    /// <summary>
    /// Gets the window's core.
    /// </summary>
    public WindowCore Core { get; } = core;
}
