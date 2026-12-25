namespace XylemUI;

/// <summary>
/// What a window's root wrapper tells the host about the window itself (design §13.2, "根の箱" and "題名の棒"): the color the host
/// paints behind the tree, whether the title bar is dark, and the color the text of the popups starts from. Each window has one,
/// which it provides at its root under <see cref="Current"/>; a part of the tree that provides another theme does not reach it, so
/// the popups opened from such a part start from the window's color of text, not that part's.
/// </summary>
/// <remarks>
/// The window core paints a value that differs from the last one: the color behind the tree from the next frame on, and the title
/// bar through the window tier (<see cref="IPlatformWindow.SetDarkTitleBar"/>). A value is kept only after its paint returns, so a
/// paint that threw is tried again with the same value. The headless app also shows the values it was given
/// (<c>HeadlessApp.Backdrop</c> and <c>HeadlessApp.DarkTitleBar</c>).
/// </remarks>
public sealed class WindowSurface
{
    // A signal, so that the root box that reads it paints the theme's color when a Mica window falls back to an opaque one after a
    // loss of the GPU device (design §5.0.2, "作り直す形"). Made without Signal.Create's check of the thread: a surface may be made
    // on any thread, and only its members that change it check (SetBackdrop and the others).
    private readonly Signal<bool> _usesMica = new(false, null);

    private Action<Color>? _paintBackdrop;
    private Action<bool>? _paintTitleBar;
    private Action<Color>? _paintForeground;

    /// <summary>
    /// Initializes a new instance of the <see cref="WindowSurface"/> class, which has been given no value and paints nothing.
    /// </summary>
    internal WindowSurface() { }

    /// <summary>
    /// Gets the key of the window's surface (design §2.13): a window provides its own at its root. The key has no default, so a
    /// lookup outside a window throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public static Context<WindowSurface> Current { get; } = new();

    /// <summary>
    /// Gets the color set last with <see cref="SetBackdrop"/> whose call returned; <see langword="null"/> before the first.
    /// </summary>
    internal Color? Backdrop { get; private set; }

    /// <summary>
    /// Gets the value set last with <see cref="SetDarkTitleBar"/> whose call returned; <see langword="null"/> before the first.
    /// </summary>
    internal bool? DarkTitleBar { get; private set; }

    /// <summary>
    /// Gets the color set last with <see cref="SetForeground"/> whose call returned; <see langword="null"/> before the first.
    /// </summary>
    internal Color? Foreground { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the window shows the OS's Mica material behind its tree (design §6.0.2, "テーマに知らせる"): the window was
    /// opened with <see cref="WindowBackdrop.Mica"/> and the OS draws it. The host then clears behind the tree with transparency,
    /// and a theme's root box paints no background, so the material shows through; <see cref="SetBackdrop"/> is given a
    /// transparent color. Set when the window connects, before the root function runs; it becomes <see langword="false"/> when the
    /// window's renderer, made again after a loss of the GPU device, could not make the composition swap chain again (design §5.0.2,
    /// "作り直す形"). A computation that reads it runs again then.
    /// </summary>
    public bool UsesMica => _usesMica.Get();

    /// <summary>
    /// Tells the host the color to paint behind the tree: the background of the theme's root box.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetBackdrop(Color color)
    {
        UiThread.VerifyAccess();
        if (Backdrop != color)
        {
            _paintBackdrop?.Invoke(color);
            Backdrop = color;
        }
    }

    /// <summary>
    /// Tells the host whether the window's title bar is dark.
    /// </summary>
    /// <param name="dark"><see langword="true"/> for a dark title bar; <see langword="false"/> for a light one.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetDarkTitleBar(bool dark)
    {
        UiThread.VerifyAccess();
        if (DarkTitleBar != dark)
        {
            _paintTitleBar?.Invoke(dark);
            DarkTitleBar = dark;
        }
    }

    /// <summary>
    /// Tells the host the color the text of each popup starts from (design §7.3, "Display lists"; §13.2, "根の箱"): the theme's color
    /// of text, which the root box gives the window's tree, so that a popup's content that sets none is drawn in it, as Fluent v9's
    /// portal takes the provider's class (react-portal, usePortalMountNode.ts, line 255). Before the first call, a popup's text
    /// starts from black.
    /// </summary>
    /// <param name="color">The color.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void SetForeground(Color color)
    {
        UiThread.VerifyAccess();
        if (Foreground != color)
        {
            _paintForeground?.Invoke(color);
            Foreground = color;
        }
    }

    /// <summary>
    /// Sets what paints a value that differs from the last one: the window core binds its frames and its window when it connects,
    /// and takes them back when its root is disposed.
    /// </summary>
    /// <param name="paintBackdrop">What paints the color behind the tree; <see langword="null"/> for nothing.</param>
    /// <param name="paintTitleBar">What makes the title bar dark or light; <see langword="null"/> for nothing.</param>
    /// <param name="paintForeground">What gives the popups the color their text starts from; <see langword="null"/> for nothing.</param>
    /// <param name="usesMica">Whether the window shows the OS's Mica material behind its tree.</param>
    internal void Bind(Action<Color>? paintBackdrop, Action<bool>? paintTitleBar, Action<Color>? paintForeground, bool usesMica)
    {
        _paintBackdrop = paintBackdrop;
        _paintTitleBar = paintTitleBar;
        _paintForeground = paintForeground;
        _usesMica.Set(usesMica);
    }

    /// <summary>
    /// Tells that the window no longer shows Mica: its renderer was made again after a loss of the device with an opaque swap chain.
    /// </summary>
    internal void StopMica() => _usesMica.Set(false);
}
