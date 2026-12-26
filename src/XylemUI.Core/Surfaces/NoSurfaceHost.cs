namespace XylemUI;

/// <summary>
/// The host of a window that draws nothing, as in a headless test with no renderer (design §5.0.5, "ヘッドレス"): it opens no
/// texture, and is done with an update at once.
/// </summary>
internal sealed class NoSurfaceHost : SurfaceHost
{
    private NoSurfaceHost() { }

    /// <summary>
    /// Gets the one host.
    /// </summary>
    public static NoSurfaceHost Instance { get; } = new();

    /// <inheritdoc/>
    public override long AdapterLuid => 0;

    /// <inheritdoc/>
    public override bool Copies => false;

    /// <inheritdoc/>
    public override SurfaceTexture Open(ExternalImageHandle handle, int width, int height, ExternalImageFormat format) => NoTexture.Instance;

    /// <inheritdoc/>
    public override void Wake() { }

    /// <inheritdoc/>
    public override void Forget(ExternalSurface surface) { }

    /// <inheritdoc/>
    public override void Close() { }

    /// <inheritdoc/>
    public override void WaitForCopies() { }

    private sealed class NoTexture : SurfaceTexture
    {
        public static NoTexture Instance { get; } = new();

        public override void Release() { }
    }
}
