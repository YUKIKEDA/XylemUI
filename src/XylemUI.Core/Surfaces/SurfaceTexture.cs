namespace XylemUI;

/// <summary>
/// An app's shared texture as a <see cref="SurfaceHost"/> opened it.
/// </summary>
internal abstract class SurfaceTexture
{
    /// <summary>
    /// Lets the texture go; the last use of it is over. It is called on any thread.
    /// </summary>
    public abstract void Release();
}
