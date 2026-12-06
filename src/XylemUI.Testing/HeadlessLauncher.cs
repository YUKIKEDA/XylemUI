namespace XylemUI.Testing;

/// <summary>
/// The launcher of a <see cref="HeadlessApp"/> (design §6.0, "URI を開く口", question 7, and "ファイルを開く口と選んで示す口"): it
/// records the URIs and paths it is given, each method in a list of its own, opens nothing, and returns <see cref="Result"/>. It
/// refuses the URIs and paths the host refuses, with the same checks, and does not record them.
/// </summary>
public sealed class HeadlessLauncher : ILauncher
{
    private readonly List<Uri> _launched = [];
    private readonly List<string> _launchedFiles = [];
    private readonly List<string> _revealedPaths = [];

    /// <summary>
    /// Gets the URIs given to <see cref="LaunchUriAsync"/>, in order; the ones it refused are not in it.
    /// </summary>
    public IReadOnlyList<Uri> Launched => _launched;

    /// <summary>
    /// Gets the paths given to <see cref="LaunchFileAsync"/>, in order; the ones it refused are not in it.
    /// </summary>
    public IReadOnlyList<string> LaunchedFiles => _launchedFiles;

    /// <summary>
    /// Gets the paths given to <see cref="RevealPathAsync"/>, in order; the ones it refused are not in it.
    /// </summary>
    public IReadOnlyList<string> RevealedPaths => _revealedPaths;

    /// <summary>
    /// Gets or sets a value indicating whether the three methods report that the OS took what they do not refuse;
    /// <see langword="true"/> at the start.
    /// </summary>
    public bool Result { get; set; } = true;

    /// <inheritdoc/>
    /// <remarks>
    /// The task has completed when the call returns.
    /// </remarks>
    [UiThreadOnly]
    public Task<bool> LaunchUriAsync(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        UiThread.VerifyAccess();
        if (!Launcher.Accepts(uri))
        {
            return Task.FromResult(false);
        }

        _launched.Add(uri);
        return Task.FromResult(Result);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The task has completed when the call returns.
    /// </remarks>
    [UiThreadOnly]
    public Task<bool> LaunchFileAsync(string path) => Record(path, _launchedFiles);

    /// <inheritdoc/>
    /// <remarks>
    /// The task has completed when the call returns.
    /// </remarks>
    [UiThreadOnly]
    public Task<bool> RevealPathAsync(string path) => Record(path, _revealedPaths);

    private Task<bool> Record(string path, List<string> list)
    {
        ArgumentNullException.ThrowIfNull(path);
        UiThread.VerifyAccess();
        if (!Launcher.AcceptsPath(path))
        {
            return Task.FromResult(false);
        }

        list.Add(path);
        return Task.FromResult(Result);
    }
}
