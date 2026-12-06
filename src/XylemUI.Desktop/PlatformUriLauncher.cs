namespace XylemUI;

/// <summary>
/// The URI launcher a window of the app provides at its root (design §6.0, "URI を開く口", question 6): it calls the host's
/// <see cref="IPlatformApp.LaunchUriAsync"/> and nothing else. The windows get this in place of the host, so that an app that reads
/// <see cref="UriLauncher.Current"/> cannot reach the host and dispose it.
/// </summary>
/// <param name="app">The host.</param>
internal sealed class PlatformUriLauncher(IPlatformApp app) : IUriLauncher
{
    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<bool> LaunchUriAsync(Uri uri) => app.LaunchUriAsync(uri);
}
