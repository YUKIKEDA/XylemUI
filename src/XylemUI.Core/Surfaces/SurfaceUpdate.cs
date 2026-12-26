namespace XylemUI;

/// <summary>
/// One picture an app gave an <see cref="ExternalSurface"/>, waiting for its copy: a texture with its keys, or pixels, or neither for
/// one that is only counted (its texture was lost).
/// </summary>
internal struct SurfaceUpdate
{
    /// <summary>
    /// The number <see cref="ExternalSurface.Update"/> returned.
    /// </summary>
    public long Number;

    /// <summary>
    /// The texture, whose use this update counts; <see langword="null"/> for pixels.
    /// </summary>
    public ExternalImage? Image;

    /// <summary>
    /// The key the texture is taken with.
    /// </summary>
    public ulong AcquireKey;

    /// <summary>
    /// The key the texture is given back with.
    /// </summary>
    public ulong ReleaseKey;

    /// <summary>
    /// The pixels with no gap between the rows, of the shared array pool; <see langword="null"/> for a texture.
    /// </summary>
    public byte[]? Pixels;

    /// <summary>
    /// The width of the pixels.
    /// </summary>
    public int Width;

    /// <summary>
    /// The height of the pixels.
    /// </summary>
    public int Height;

    /// <summary>
    /// The format of the pixels.
    /// </summary>
    public ExternalImageFormat Format;
}
