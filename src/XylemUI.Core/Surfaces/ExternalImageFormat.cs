namespace XylemUI;

/// <summary>
/// The pixels of a picture given to an <see cref="ExternalSurface"/>: 8 bits a channel, sRGB, with the colors premultiplied by the
/// alpha (design §5.0.5). A picture with no transparency has an alpha of 255 everywhere.
/// </summary>
public enum ExternalImageFormat
{
    /// <summary>
    /// Blue, green, red, alpha: <c>DXGI_FORMAT_B8G8R8A8_UNORM</c>.
    /// </summary>
    Bgra8,

    /// <summary>
    /// Red, green, blue, alpha: <c>DXGI_FORMAT_R8G8B8A8_UNORM</c>.
    /// </summary>
    Rgba8,
}
