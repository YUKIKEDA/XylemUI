namespace XylemUI;

/// <summary>
/// Opens a URI with the OS's default app for it (design §6.0, "URI を開く口"; row PL2): a <c>HyperlinkButton</c>, a link in a text,
/// and the app's own buttons and menus call it. A window provides one at its root under <see cref="UriLauncher.Current"/>.
/// </summary>
public interface IUriLauncher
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
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    Task<bool> LaunchUriAsync(Uri uri);
}

/// <summary>
/// The key under which a window provides its <see cref="IUriLauncher"/> (design §2.13, §6.0 "URI を開く口").
/// </summary>
public static class UriLauncher
{
    /// <summary>
    /// Gets the key of the window's URI launcher: a window provides its own at its root, and a test may provide a fake one for a
    /// part of the tree. The key has no default, so a lookup outside a window throws <see cref="InvalidOperationException"/>.
    /// </summary>
    /// <remarks>
    /// Read it before an <c>await</c>: a lookup needs the current scope, which a continuation does not have (design §2.13).
    /// </remarks>
    public static Context<IUriLauncher> Current { get; } = new();

    /// <summary>
    /// Returns whether a URI may be given to the OS (design §6.0, "URI を開く口", question 4): an absolute URI whose scheme is not
    /// <c>file</c>, compared without case. Every launcher, the host's and the headless one, asks it first.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>Whether the URI may be given to the OS.</returns>
    /// <remarks>
    /// ShellExecute opens a file's path and runs a program as well as a URI, so a <c>file</c> URI could run a program; WinUI's
    /// <c>NavigateUri</c> blocks the scheme for the same reason. Files and folders are opened through the launcher of row PL3.
    /// </remarks>
    internal static bool Accepts(Uri uri) => uri.IsAbsoluteUri && !string.Equals(uri.Scheme, Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Returns the text assistive technology reads as the URI a link opens: the absolute URI a launcher gives the OS, or, for a
    /// relative one, which no launcher opens, the text the app wrote.
    /// </summary>
    /// <param name="uri">The URI.</param>
    /// <returns>The text. <see cref="Uri"/> keeps it once read, so a frame that writes the link again makes no string.</returns>
    internal static string TextOf(Uri uri) => uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.OriginalString;
}
