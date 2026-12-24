namespace XylemUI.Testing;

/// <summary>
/// Reads the PNG files of the goldens (design §12.3, "PNG") through <see cref="PngDecoder"/>, managed so that the goldens are read on
/// every OS, which reads every form of the format. <see cref="PngWriter"/> writes them.
/// </summary>
internal static class Png
{
    /// <summary>
    /// Reads a PNG file into colors, or returns <see langword="null"/> when it is broken.
    /// </summary>
    /// <param name="png">The file's bytes.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The colors from the top left, row by row, or <see langword="null"/>.</returns>
    public static Color[]? Decode(ReadOnlySpan<byte> png, out int width, out int height)
    {
        var decoder = new PngDecoder();
        if (!decoder.TryDecode(png, 16_384, out width, out height))
        {
            return null;
        }

        // The decoder gives premultiplied blue, green, red, and alpha; the colors of a frame are opaque, so for them it is the
        // color itself. A translucent pixel is divided back.
        ReadOnlySpan<byte> bgra = decoder.Pixels;
        var colors = new Color[width * height];
        for (int i = 0; i < colors.Length; i++)
        {
            byte b = bgra[i * 4];
            byte g = bgra[(i * 4) + 1];
            byte r = bgra[(i * 4) + 2];
            byte a = bgra[(i * 4) + 3];
            colors[i] = a is 0 or 255 ? new Color(r, g, b, a) : new Color(Unpremultiply(r, a), Unpremultiply(g, a), Unpremultiply(b, a), a);
        }

        return colors;
    }

    private static byte Unpremultiply(byte value, byte alpha) => (byte)Math.Min(255, ((value * 255) + (alpha / 2)) / alpha);
}
