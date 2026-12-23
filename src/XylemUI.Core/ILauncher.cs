namespace XylemUI;

/// <summary>
/// Opens a URI, a file, or a folder with the OS's default app for it, and shows a file selected in the OS's file manager (design
/// §6.0, "URI を開く口", row PL2, and "ファイルを開く口と選んで示す口", row PL3): a <c>HyperlinkButton</c>, a link in a text, and
/// the app's own buttons and menus call it. A window provides one at its root under <see cref="Launcher.Current"/>.
/// </summary>
/// <remarks>
/// Every method returns a task that completes on the UI thread. <see langword="true"/> says that the OS took the request, not that
/// an app could open what it was given. A request the launcher refuses, or one the OS refused, gives <see langword="false"/>; no
/// method throws for it.
/// </remarks>
public interface ILauncher
{
    /// <summary>
    /// Gives a URI to the OS's default app for it.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>
    /// A task that completes on the UI thread with whether the OS took the URI. A relative URI and a <c>file</c> URI are not given
    /// to the OS and give <see langword="false"/>, as does a URI the OS refused; neither throws. <see langword="true"/> says that the
    /// OS took the URI, not that an app could open it: for a scheme no app handles, Windows shows its window to choose an app and
    /// the result is <see langword="true"/>.
    /// </returns>
    /// <remarks>
    /// The launcher does not limit the other schemes: Windows opens Explorer, Settings, a diagnostic tool, or any installed app for
    /// its scheme (<c>shell:</c>, <c>search-ms:</c>, <c>ms-settings:</c>, <c>ms-msdt:</c>). An app that makes the URI from data it
    /// does not trust, such as a link in a document it received, checks the scheme before the call (design §6.0, "URI を開く口").
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<bool> LaunchUriAsync(Uri uri);

    /// <summary>
    /// Opens a file or a folder with the OS's default app for it: a folder opens in the OS's file manager.
    /// </summary>
    /// <param name="path">The file's or the folder's path, fully qualified.</param>
    /// <returns>
    /// A task that completes on the UI thread with whether the OS took the path. A path that is not fully qualified (a relative
    /// path, <c>C:foo</c>, the empty string, a URI's text) or that holds a NUL is not given to the OS and gives
    /// <see langword="false"/>, as does a path the OS refused, such as one that does not exist; neither throws. Whether the path
    /// exists is not checked first. For a type no app handles, Windows shows its window to choose an app and the task gives
    /// <see langword="true"/>, which does not say that an app was chosen (design §6.0, "関連付けの無いファイル").
    /// </returns>
    /// <remarks>
    /// The launcher does not refuse a program: the path of an <c>.exe</c> runs it, and the OS asks first only for a file from the
    /// internet or a remote place. An app that makes the path from data it does not trust checks it before the call.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<bool> LaunchFileAsync(string path);

    /// <summary>
    /// Opens the folder that holds a file or a folder in the OS's file manager (Explorer, Finder) and selects that item.
    /// </summary>
    /// <param name="path">The item's path, fully qualified.</param>
    /// <returns>
    /// A task that completes on the UI thread with whether the OS took the path, refused paths and paths the OS refused giving
    /// <see langword="false"/> as for <see cref="LaunchFileAsync"/>. When the OS finds the item but cannot select it, the folder
    /// that holds it is opened alone, and <see langword="true"/> then does not say that the item was selected; a path with no
    /// folder above it gives <see langword="false"/> then. A drive's root is selected like any item: on Windows, "This PC" opens
    /// with the drive selected (design §6.0, "ファイルを開く口と選んで示す口", question 21).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<bool> RevealPathAsync(string path);
}

/// <summary>
/// The key under which a window provides its <see cref="ILauncher"/> (design §2.13, §6.0 "URI を開く口").
/// </summary>
public static class Launcher
{
    /// <summary>
    /// Gets the key of the window's launcher: a window provides its own at its root, and a test may provide a fake one for a part of
    /// the tree. The key has no default, so a lookup outside a window throws <see cref="InvalidOperationException"/>.
    /// </summary>
    /// <remarks>
    /// Read it before an <c>await</c>: a lookup needs the current scope, which a continuation does not have (design §2.13).
    /// </remarks>
    public static Context<ILauncher> Current { get; } = new();

    /// <summary>
    /// Returns whether a URI may be given to the OS (design §6.0, "URI を開く口", question 4): an absolute URI whose scheme is not
    /// <c>file</c> in any case (<see cref="Uri"/> keeps a scheme in small letters). Every launcher, the host's and the headless one, asks it first.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>Whether the URI may be given to the OS.</returns>
    /// <remarks>
    /// ShellExecute opens a file's path and runs a program as well as a URI, so a <c>file</c> URI could run a program; WinUI's
    /// <c>NavigateUri</c> blocks the scheme for the same reason. Files and folders are opened by <see cref="ILauncher.LaunchFileAsync"/>.
    /// </remarks>
    internal static bool Accepts(Uri uri) => uri.IsAbsoluteUri && !uri.IsFile;

    /// <summary>
    /// Returns whether a path may be given to the OS to open or to select (design §6.0, "ファイルを開く口と選んで示す口", question
    /// 2): a path that is fully qualified on the OS the app runs on and holds no NUL. Every launcher, the host's and the headless one,
    /// asks it first.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>Whether the path may be given to the OS.</returns>
    /// <remarks>
    /// ShellExecute looks for a name with no path in the current folder and opens a URI's text too, so a path that is not fully
    /// qualified could open what the app did not name. On Windows a drive path from the root, a UNC path, and a path that starts
    /// with <c>\\?\</c> or <c>\\.\</c> pass, and <c>C:foo</c>, which is relative to the drive's current folder, does not; on macOS
    /// and Linux a path that starts with <c>/</c> passes. A path with a NUL does not: the OS reads a path up to its first NUL, so
    /// <c>C:\a</c>, a NUL, and <c>b</c> would open <c>C:\a</c>, which the app did not name (PR #1102's review).
    /// </remarks>
    internal static bool AcceptsPath(string path) => Path.IsPathFullyQualified(path) && !path.Contains('\0', StringComparison.Ordinal);

    /// <summary>
    /// Returns the text assistive technology reads as the URI a link opens: the absolute URI a launcher gives the OS, or, for a
    /// relative one, which no launcher opens, the text the app wrote.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>The text. <see cref="Uri"/> keeps it once read, so a frame that writes the link again makes no string.</returns>
    internal static string TextOf(Uri uri) => uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.OriginalString;
}
