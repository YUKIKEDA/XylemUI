using System.Runtime.InteropServices;
using System.Text;
using XylemUI.Text;

namespace XylemUI;

/// <summary>
/// Starts an app (design §2.13, "The window"): opens a window, builds its tree from the root function, and runs the UI thread's
/// message loop until the last window closes.
/// </summary>
public static class XylemApp
{
    // The color behind the tree. The text that sets no color is black (WindowFrames), so the window is white, as Avalonia's light
    // theme draws a window.
    private static readonly Color Background = Color.FromRgb(0xFFFFFF);

    private static int _openWindows;
    private static bool _running;

    /// <summary>
    /// Opens a window whose content <paramref name="root"/> makes, and runs the message loop until the last window is closed. The
    /// calling thread becomes the UI thread. <paramref name="root"/> runs once, in the window's root scope; closing the window
    /// disposes that scope, which takes out every node, handler, and effect it made.
    /// </summary>
    /// <param name="root">The root function: makes the window's content with <see cref="Elements"/> and returns it.</param>
    /// <param name="options">The window; <see langword="null"/> for the defaults of <see cref="WindowOptions"/>.</param>
    /// <returns>The exit code of the message loop: 0 when the last window closed.</returns>
    /// <exception cref="InvalidOperationException">
    /// Another thread is the UI thread, a message loop already runs, no platform host is registered for the runtime identifier
    /// (the app references no host for it, or is built without the source generator of <c>XylemUI.Core</c>; design §6.0), the
    /// calling thread is in COM's multithreaded apartment (the Windows host; the app's <c>Main</c> lacks <c>[STAThread]</c>), the
    /// window, its renderer, or the root wrapper failed, or no default key bindings are registered (the app is built without the
    /// source generator of <c>XylemUI.Core</c> and did not call <see cref="Keymap.RegisterDefaults"/>). A root function that throws
    /// does not fail the run: it is reported, and the window shows the error node (design §2.2.2).
    /// </exception>
    /// <exception cref="ArgumentException">The options' size is not a positive number, their
    /// <see cref="WindowOptions.SupportedLocales"/> hold a <see langword="null"/>, or their <see cref="WindowOptions.TitleBar"/> is
    /// none of the values of <see cref="TitleBarKind"/>.</exception>
    public static int Run(Func<Element> root, WindowOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        Keymap.RequireDefaults();
        UiThread.Initialize();
        if (_running)
        {
            throw new InvalidOperationException("XylemApp.Run runs one message loop; it already runs.");
        }

        // The host the app was built with, which its module initializer registered (design §6.0, "ホストの選び方"). Read before the
        // loop counts as running, so that a run that throws for want of one leaves, as the throw above does, only the calling
        // thread recorded as the UI thread: no loop counts as running, and no dispatcher or window is made.
        Func<IPlatformApp> host = PlatformHostRegistry.Factory
            ?? throw new InvalidOperationException(
                "No platform host is registered for the runtime identifier '"
                    + RuntimeInformation.RuntimeIdentifier
                    + "': the app references no host for it, or is built without the source generator of XylemUI.Core."
            );

        // The loop can end with windows open (Win32MessageLoop.Quit from the app); the next run starts with none counted.
        _running = true;
        try
        {
            // The host sets its dispatcher and the loop's synchronization context before the window, whose root function makes
            // elements that use them, and the Windows host initializes OLE (design §6.0, "The order of creation"). Declared first,
            // it is disposed after the window core (which disposes the window) and the text tools, and puts back what it replaced
            // when anything from here on throws too, so that the app can run again. A host that throws while it is made has
            // changed nothing. The text tools are the UI thread's one set, made from the host's fonts, which the host disposes
            // after them.
            using IPlatformApp app = host();

            // The menus read the characters of the keys that have no name from the host while the loop runs (design §7, "名前の無い
            // キー"); the source before it comes back when the run ends.
            Func<Key, Rune>? keys = KeyCharacters.Use(app.KeyCharacter);
            try
            {
                // The developer tools the app enabled (design §12.6). A publish leaves these calls out (DevToolsSupport.IsSupported).
                if (DevToolsSupport.IsSupported)
                {
                    DevToolsSupport.RunStarted(app.Dispatcher);
                }

                using var text = new TextContext(app.Fonts);

                // The app's root scope comes before the first window, whose root belongs to it, and goes after the loop and before the
                // window core; when the window throws, after the core (design §6.0.1, "Scope の持ち主とアプリの根").
                using var appCore = new AppCore("XylemApp.Run");
                using WindowCore core = OpenWindow(app, text, root, options ?? new WindowOptions(), show: true);
                Open(core, app);
                int exitCode = app.Run();
                appCore.Dispose();
                return exitCode;
            }
            finally
            {
                if (DevToolsSupport.IsSupported)
                {
                    DevToolsSupport.Host?.RunEnded();
                }

                _ = KeyCharacters.Use(keys);
            }
        }
        finally
        {
            _running = false;
            _openWindows = 0;
        }
    }

    /// <summary>
    /// Makes a window core, has <paramref name="app"/> open its window hidden, connects them, runs the root function, draws the
    /// first frame at the window's size, gives the tree to assistive technology, and then shows the window: steps 4 to 7 of the
    /// order of creation (design §6.0). What was made is disposed when a step throws.
    /// </summary>
    /// <remarks>
    /// The first frame runs inside <see cref="WindowCore.Mount"/>, which presents it before it returns, and the root wrapper has
    /// told the window its title bar and the backdrop by then; the window then shows with them, as Flutter's Windows runner shows
    /// its window from the callback of its first frame (Issue #907). No loop turn comes between the frame and the show, so a root
    /// wrapper or a first frame that throws leaves no hidden window behind: the core is disposed, which destroys the window, and
    /// the exception goes to the caller, as it did when the window showed before the root function ran.
    /// </remarks>
    /// <param name="app">The host that opens the window.</param>
    /// <param name="text">The text tools of the UI thread; the caller disposes them after the core.</param>
    /// <param name="root">The root function.</param>
    /// <param name="options">The window.</param>
    /// <param name="show"><see langword="true"/> to show the window after its first frame; the tests keep it hidden.</param>
    /// <returns>The window core, which owns the window; the caller disposes it.</returns>
    /// <exception cref="ArgumentException">The options' size is not a positive number, their supported locales hold a
    /// <see langword="null"/>, their title bar is none of the values of <see cref="TitleBarKind"/>, or their backdrop is none of
    /// the values of <see cref="WindowBackdrop"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread, or the window, its renderer, or the root
    /// wrapper failed.</exception>
    internal static WindowCore OpenWindow(IPlatformApp app, TextContext text, Func<Element> root, WindowOptions options, bool show)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Title);
        if (!(options.Width > 0 && options.Height > 0 && float.IsFinite(options.Width) && float.IsFinite(options.Height)))
        {
            throw new ArgumentException("The window's width and height are finite numbers above 0.", nameof(options));
        }

        if (options.TitleBar is not (TitleBarKind.System or TitleBarKind.Custom))
        {
            throw new ArgumentException("The window's title bar is neither the OS's nor the tree's.", nameof(options));
        }

        if (options.Backdrop is not (WindowBackdrop.Solid or WindowBackdrop.Mica))
        {
            throw new ArgumentException("The window's backdrop is neither the theme's color nor Mica.", nameof(options));
        }

        WindowLocale.VerifySupported(options.SupportedLocales, nameof(options));

        UiThread.VerifyAccess();
        var core = new WindowCore(text, app.Settings, app.Clipboard, new PlatformLauncher(app), options.SupportedLocales, options.ResolveLocale);
        try
        {
            IPlatformWindow window = app.OpenWindow(
                core,
                new WindowSpec
                {
                    Title = options.Title,
                    Width = options.Width,
                    Height = options.Height,
                    TitleBar = options.TitleBar,
                    Backdrop = options.Backdrop,
                }
            );
            GlyphAtlas atlas;
            try
            {
                atlas = new GlyphAtlas(app.CreateRasterizer);
            }
            catch
            {
                // Not yet the core's: it owns the window from Connect on.
                window.Dispose();
                throw;
            }

            core.Connect(window, atlas, Background);
            window.Attach();

            // The root function in the theme's wrapper the app chose (design §13.2, "根で置くもの"), then the first frame at the
            // window's size in logical pixels: the host's physical size divided by its scale (design §6.0, "The order of creation",
            // step 7). The window is hidden, and a hidden window has its client size and the scale of its monitor. The OS's
            // appearance is the app tier's settings', which the host read again when it opened the window (design §13.2,
            // "OS の見た目").
            (int width, int height) = window.ClientSize;
            float scale = window.ScaleFactor;
            var size = new Size(width / scale, height / scale);
            core.Mount(root, WindowRoot.ReadWrapper(), app.Settings.Appearance, "XylemApp.Run", size, scale);

            // The tree has its root now: assistive technology that asked before then gets the tree.
            window.RootMounted();

            // The first frame was presented in Mount, with the title bar and the backdrop the wrapper told: the window shows with
            // them, not with a light title bar and an empty client area first (Issue #907).
            if (show)
            {
                window.Show();
            }

            return core;
        }
        catch
        {
            core.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Counts the window of <paramref name="core"/> as open until it closes, and tells the developer tools of both; the last window to
    /// close quits the loop of <paramref name="app"/> with 0.
    /// </summary>
    /// <param name="core">The window core of the window that was opened.</param>
    /// <param name="app">The host whose loop runs the window.</param>
    internal static void Open(WindowCore core, IPlatformApp app)
    {
        _openWindows++;
        if (DevToolsSupport.IsSupported)
        {
            DevToolsSupport.Host?.WindowOpened(core);
        }

        core.Closed += (_, _) =>
        {
            if (DevToolsSupport.IsSupported)
            {
                DevToolsSupport.Host?.WindowClosed(core);
            }

            if (--_openWindows == 0)
            {
                app.Quit(0);
            }
        };
    }
}
