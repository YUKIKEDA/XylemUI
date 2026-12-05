namespace XylemUI.Testing;

/// <summary>
/// The URI launcher of a <see cref="HeadlessApp"/> (design §6.0, "URI を開く口", question 7): it records the URIs it is given, opens
/// nothing, and returns <see cref="Result"/>. It refuses the URIs the host refuses, with the same check, and does not record them.
/// </summary>
public sealed class HeadlessLauncher : IUriLauncher
{
    private readonly List<Uri> _launched = [];

    /// <summary>
    /// Gets the URIs given to <see cref="LaunchUriAsync"/>, in order; the ones it refused are not in it.
    /// </summary>
    public IReadOnlyList<Uri> Launched => _launched;

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="LaunchUriAsync"/> reports that the OS took a URI it does not refuse;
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
        if (!UriLauncher.Accepts(uri))
        {
            return Task.FromResult(false);
        }

        _launched.Add(uri);
        return Task.FromResult(Result);
    }
}
