namespace XylemUI;

/// <summary>
/// XylemUI's own copy of a picture an app gave an <see cref="ExternalSurface"/>, which the renderers draw (design §5.0.5, "UI の
/// フレームを守る写し"). The host of the surfaces makes it and writes it on its thread; the UI thread takes it once the GPU copied it.
/// </summary>
/// <param name="width">The width in pixels.</param>
/// <param name="height">The height in pixels.</param>
internal abstract class SurfacePicture(int width, int height)
{
    /// <summary>
    /// Gets the width in pixels.
    /// </summary>
    public int Width { get; } = width;

    /// <summary>
    /// Gets the height in pixels.
    /// </summary>
    public int Height { get; } = height;
}
