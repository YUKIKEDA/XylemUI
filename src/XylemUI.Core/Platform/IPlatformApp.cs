using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// The app tier of the platform contract (design §6.0): what an OS host has once per UI thread. It runs the UI thread's loop, owns
/// the dispatcher that the loop drains, the OS's fonts, settings, and clipboard, makes the glyph rasterizers, and opens the windows.
/// </summary>
/// <remarks>
/// A host sets <see cref="Dispatcher"/> as <see cref="UiDispatcher.Current"/> and as the UI thread's synchronization context when
/// it is made, and puts back the values it replaced when it is disposed (design §2.12). The app makes it on the UI thread and
/// disposes it there, after the windows it opened. <see cref="IDisposable.Dispose"/> called off the UI thread throws
/// <see cref="InvalidOperationException"/> and changes nothing; a second call on the UI thread does nothing (design §6.0).
/// </remarks>
internal interface IPlatformApp : IDisposable
{
    /// <summary>
    /// Gets the UI thread's queue, as the concrete type the loop drains.
    /// </summary>
    UiDispatcher Dispatcher { get; }

    /// <summary>
    /// Gets the OS's fonts, one provider for the UI thread (design §3.2, "One set of text tools per UI thread"), from which the app makes
    /// the UI thread's one <see cref="TextContext"/>. The host owns the provider and disposes it when it is disposed, after the text
    /// tools made from it.
    /// </summary>
    IFontProvider Fonts { get; }

    /// <summary>
    /// Makes a rasterizer of the OS's glyphs. A window's glyph atlas is given this method as the function that creates its
    /// rasterizers, and calls it on the UI thread for itself and for each of its worker threads (design §5.0.3, "Glyphs seen for
    /// the first time").
    /// </summary>
    /// <returns>A new rasterizer on each call; the caller owns it.</returns>
    /// <exception cref="InvalidOperationException">The OS's rasterizer could not be made.</exception>
    IGlyphRasterizer CreateRasterizer();

    /// <summary>
    /// Gets the OS's settings, one object for the UI thread, which every window core reads (design §6.0, "OS settings"). How text is
    /// drawn is read for each window instead (<see cref="IPlatformWindow.TextRendering"/>).
    /// </summary>
    IPlatformSettings Settings { get; }

    /// <summary>
    /// Gets the OS's clipboard as plain text (design §4.9, "The clipboard"). The OS has one, so the app tier has it, and a window that
    /// closes does not take it away: on Windows its owner is a message-only window of the host (design §6.0).
    /// </summary>
    IClipboardBackend Clipboard { get; }

    /// <summary>
    /// Returns the character a key types in the keyboard layout now, without Shift (design §7, "名前の無いキー"): what the menus show
    /// for a key that has no name, such as an OEM key. It is read when the text of the keys is composed, so a change of the layout
    /// shows when the text is composed again.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The character; the default rune when the key types none.</returns>
    System.Text.Rune KeyCharacter(Key key);

    /// <summary>
    /// Gives a URI to the OS's default app for it (design §6.0, "URI を開く口"; row PL2), without stopping the UI thread. The app
    /// gives the windows a wrapper that calls this, not the host itself (<see cref="ILauncher"/>).
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>
    /// A task that completes on the UI thread with whether the OS took the URI: <see langword="false"/>, with nothing given to the
    /// OS, for a URI <see cref="Launcher.Accepts"/> refuses, and <see langword="false"/> for one the OS refused.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<bool> LaunchUriAsync(Uri uri);

    /// <summary>
    /// Opens a file or a folder with the OS's default app for it (design §6.0, "ファイルを開く口と選んで示す口"; row PL3), without
    /// stopping the UI thread.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>
    /// A task that completes on the UI thread with whether the OS took the path: <see langword="false"/>, with nothing given to the
    /// OS, for a path <see cref="Launcher.AcceptsPath"/> refuses, and <see langword="false"/> for one the OS refused.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<bool> LaunchFileAsync(string path);

    /// <summary>
    /// Opens the folder that holds a file or a folder in the OS's file manager and selects that item (design §6.0,
    /// "ファイルを開く口と選んで示す口"; row PL3), without stopping the UI thread. When the OS finds the item but cannot select
    /// it, the folder that holds it is opened alone.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>
    /// A task that completes on the UI thread with whether the OS took the path, as for <see cref="LaunchFileAsync"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<bool> RevealPathAsync(string path);

    /// <summary>
    /// Makes a hidden window with the renderer, the frame clock, the input method, and the accessibility adapter paired with it, for
    /// <paramref name="core"/>, whose tree the adapter reads. The window shows when <see cref="IPlatformWindow.Show"/> is called.
    /// </summary>
    /// <param name="core">The window core the window serves.</param>
    /// <param name="title">The title bar's text.</param>
    /// <param name="width">The width of the client area, in logical pixels.</param>
    /// <param name="height">The height of the client area, in logical pixels.</param>
    /// <param name="titleBar">Who draws the window's title bar, kept while the window is open (design §6.0.2).</param>
    /// <param name="backdrop">What the window shows behind its tree, kept while the window is open (design §6.0.2, "Mica の描き
    /// 方"): a host that cannot draw Mica draws the theme's color and reports so in <see cref="IPlatformWindow.UsesMica"/>.</param>
    /// <returns>The window; the core disposes it.</returns>
    /// <remarks>
    /// A window counts as open until it is disposed, not until it closes: the loop's one frame clock comes back to the host when the
    /// window is disposed (design §6.0, "4a の形"; Issue #928).
    /// </remarks>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or a window of the host is open: a second
    /// window comes with row MW1.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="titleBar"/> or <paramref name="backdrop"/> is not one of the
    /// values of its type.</exception>
    [UiThreadOnly]
    IPlatformWindow OpenWindow(WindowCore core, string title, float width, float height, TitleBarKind titleBar, WindowBackdrop backdrop);

    /// <summary>
    /// Handles the OS's messages, drains <see cref="Dispatcher"/>, and runs the frames, until <see cref="Quit"/> is called.
    /// </summary>
    /// <returns>The exit code passed to <see cref="Quit"/>.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    int Run();

    /// <summary>
    /// Makes <see cref="Run"/> return once the messages already queued are handled.
    /// </summary>
    /// <param name="exitCode">The value <see cref="Run"/> returns.</param>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    void Quit(int exitCode);

    /// <summary>
    /// Wakes the UI thread if its loop waits. Safe to call from any thread; does nothing before the loop has started.
    /// </summary>
    void Wake();
}
