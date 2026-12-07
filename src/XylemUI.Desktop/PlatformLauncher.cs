namespace XylemUI;

/// <summary>
/// The launcher a window of the app provides at its root (design §6.0, "URI を開く口", question 6, and "ファイルを開く口と選んで示す口"):
/// each method calls the host's method of the same name and nothing else. The windows get this in place of the host, so that an
/// app that reads <see cref="Launcher.Current"/> cannot reach the host and dispose it.
/// </summary>
/// <param name="app">The host.</param>
internal sealed class PlatformLauncher(IPlatformApp app) : ILauncher
{
    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<bool> LaunchUriAsync(Uri uri) => app.LaunchUriAsync(uri);

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<bool> LaunchFileAsync(string path) => app.LaunchFileAsync(path);

    /// <inheritdoc/>
    [UiThreadOnly]
    public Task<bool> RevealPathAsync(string path) => app.RevealPathAsync(path);
}
