namespace XylemUI;

/// <summary>
/// What copies the pictures of the <see cref="ExternalSurface"/>s for one GPU adapter (design §5.0.5, "UI のフレームを守る写し"). A
/// renderer gives it (<see cref="IRenderTarget.SurfaceHost"/>); the D3D11 renderer's has a thread and a device of its own. Its
/// members are called with <see cref="ExternalSurface.Gate"/> held unless they say otherwise.
/// </summary>
internal abstract class SurfaceHost
{
    /// <summary>
    /// Gets the identifier of the adapter; 0 for a host that draws nothing.
    /// </summary>
    public abstract long AdapterLuid { get; }

    /// <summary>
    /// Gets a value indicating whether it copies pictures; one that does not is done with an update at once.
    /// </summary>
    public abstract bool Copies { get; }

    /// <summary>
    /// Gets the surfaces that give it their pictures.
    /// </summary>
    public List<ExternalSurface> Surfaces { get; } = [];

    /// <summary>
    /// Gets or sets the number of textures being opened, which the host outlives.
    /// </summary>
    public int Opening { get; set; }

    /// <summary>
    /// Opens an app's texture, on the calling thread and without <see cref="ExternalSurface.Gate"/>.
    /// </summary>
    /// <param name="handle">The handle.</param>
    /// <param name="width">The width the app says it has.</param>
    /// <param name="height">The height the app says it has.</param>
    /// <param name="format">The format the app says it has.</param>
    /// <returns>The texture, or <see langword="null"/> when the host's device was lost.</returns>
    /// <exception cref="ArgumentException">The texture cannot be opened, or is not what the app says.</exception>
    public abstract SurfaceTexture? Open(ExternalImageHandle handle, int width, int height, ExternalImageFormat format);

    /// <summary>
    /// Tells the host that a surface has updates to copy.
    /// </summary>
    public abstract void Wake();

    /// <summary>
    /// Lets go of what the host keeps for a surface, which was closed or moved to another host.
    /// </summary>
    /// <param name="surface">The surface.</param>
    public abstract void Forget(ExternalSurface surface);

    /// <summary>
    /// Ends the host: no surface uses it and no texture is being opened.
    /// </summary>
    public abstract void Close();

    /// <summary>
    /// Waits until the copies of the updates given so far are done, without <see cref="ExternalSurface.Gate"/>; one whose key the
    /// app still holds is not waited for. Only a headless app calls it.
    /// </summary>
    public abstract void WaitForCopies();
}
