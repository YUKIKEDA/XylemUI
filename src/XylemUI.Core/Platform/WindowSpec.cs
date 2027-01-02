namespace XylemUI;

/// <summary>
/// What a host needs to open a window (<see cref="IPlatformApp.OpenWindow"/>, design §6.0.1, "変わる契約"): the values of the app's
/// window options that reach the OS.
/// </summary>
internal sealed class WindowSpec
{
    /// <summary>Gets the title bar's text.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the width of the client area, in logical pixels.</summary>
    public required float Width { get; init; }

    /// <summary>Gets the height of the client area, in logical pixels.</summary>
    public required float Height { get; init; }

    /// <summary>
    /// Gets the smallest and the largest size of the client area, which <see cref="Width"/> and <see cref="Height"/> are inside.
    /// </summary>
    public WindowSizeLimits SizeLimits { get; init; }

    /// <summary>
    /// Gets the window's corner on the virtual screen, in physical pixels; <see langword="null"/> for where the OS puts it,
    /// or for the center of the window that owns it.
    /// </summary>
    public ScreenPoint? Position { get; init; }

    /// <summary>
    /// Gets how the window is shown when <see cref="IPlatformWindow.Show"/> shows it.
    /// </summary>
    public WindowState State { get; init; }

    /// <summary>Gets who draws the window's title bar, kept while the window is open (design §6.0.2).</summary>
    public TitleBarKind TitleBar { get; init; }

    /// <summary>
    /// Gets what the window shows behind its tree, kept while the window is open (design §6.0.2, "Mica の描き方"): a host that
    /// cannot draw Mica draws the theme's color and reports so in <see cref="IPlatformWindow.UsesMica"/>.
    /// </summary>
    public WindowBackdrop Backdrop { get; init; }
}
