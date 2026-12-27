namespace XylemUI;

/// <summary>
/// A picture of a window that the developer tools took (design §12.6, <c>screenshot</c>).
/// </summary>
/// <param name="window">The window's number.</param>
/// <param name="pixels">The colors from the top left, row by row, their alpha premultiplied.</param>
/// <param name="width">The width, in physical pixels.</param>
/// <param name="height">The height, in physical pixels.</param>
/// <param name="tried">How many values are tried in the window.</param>
internal sealed class Screenshot(int window, Color[] pixels, int width, int height, int tried)
{
    /// <summary>
    /// Gets the window's number.
    /// </summary>
    public int Window { get; } = window;

    /// <summary>
    /// Gets the width, in physical pixels.
    /// </summary>
    public int Width { get; } = width;

    /// <summary>
    /// Gets the height, in physical pixels.
    /// </summary>
    public int Height { get; } = height;

    /// <summary>
    /// Gets how many values are tried in the window, which the picture shows in place of the app's.
    /// </summary>
    public int Tried { get; } = tried;

    /// <summary>
    /// Returns the picture as a PNG file. Any thread may call it: a large window takes longer than a frame.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    public byte[] ToPng()
    {
        // A PNG's alpha is not premultiplied. Only a window whose OS material shows behind it, as Mica, has a pixel that is not opaque.
        Color[] straight = Array.ConvertAll(pixels, Straighten);
        return PngWriter.Encode(straight, Width, Height);
    }

    private static Color Straighten(Color color) =>
        color.A is 0 or 255
            ? color
            : new Color(
                PngWriter.Unpremultiply(color.R, color.A),
                PngWriter.Unpremultiply(color.G, color.A),
                PngWriter.Unpremultiply(color.B, color.A),
                color.A
            );
}
