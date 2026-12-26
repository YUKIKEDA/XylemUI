namespace XylemUI.Platform.Windows;

/// <summary>
/// Makes the pixels of a tray icon (design §6.0.3, "トレイ", "DPI とハイコントラスト"): the image, read at the size of the small
/// icon for the DPI (<c>GetSystemMetricsForDpi(SM_CXSMICON, dpi)</c>), its ratio kept and centered in the square, with alpha that is
/// not premultiplied, as an icon's 32-bit color bitmap takes it for <c>CreateIconIndirect</c>.
/// </summary>
internal static class TrayIconPixels
{
    /// <summary>
    /// Returns the size an image of <paramref name="width"/> by <paramref name="height"/> pixels is read at to fit a square of
    /// <paramref name="side"/>: its longer side is the square's, and its shorter side keeps the ratio, rounded, at least 1.
    /// </summary>
    /// <param name="width">The image's width.</param>
    /// <param name="height">The image's height.</param>
    /// <param name="side">The square's side.</param>
    /// <returns>The size to read the image at.</returns>
    public static (int Width, int Height) Fit(int width, int height, int side)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(side);
        return width >= height
            ? (side, Math.Max(1, (int)Math.Round((double)height * side / width, MidpointRounding.AwayFromZero)))
            : (Math.Max(1, (int)Math.Round((double)width * side / height, MidpointRounding.AwayFromZero)), side);
    }

    /// <summary>
    /// Puts premultiplied BGRA pixels in the middle of a transparent square of <paramref name="side"/> and undoes the
    /// premultiplication. An odd space goes to the right and to the bottom.
    /// </summary>
    /// <param name="premultiplied">The image's pixels, premultiplied BGRA, rows from the top.</param>
    /// <param name="width">The image's width, at most <paramref name="side"/>.</param>
    /// <param name="height">The image's height, at most <paramref name="side"/>.</param>
    /// <param name="side">The square's side.</param>
    /// <returns>The square's pixels, BGRA with straight alpha, rows from the top.</returns>
    /// <exception cref="ArgumentException">The pixels are fewer than the size says, or the image is larger than the square.</exception>
    public static byte[] Square(ReadOnlySpan<byte> premultiplied, int width, int height, int side)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(side);
        if (width <= 0 || height <= 0 || width > side || height > side)
        {
            throw new ArgumentException($"The image of {width} by {height} does not fit a square of {side}.", nameof(width));
        }

        if (premultiplied.Length < width * height * 4)
        {
            throw new ArgumentException("The pixels are fewer than the size says.", nameof(premultiplied));
        }

        byte[] square = new byte[side * side * 4];
        int left = (side - width) / 2;
        int top = (side - height) / 2;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = premultiplied.Slice(y * width * 4, width * 4);
            Span<byte> target = square.AsSpan((((top + y) * side) + left) * 4, width * 4);
            for (int x = 0; x < width * 4; x += 4)
            {
                byte alpha = row[x + 3];
                target[x + 3] = alpha;
                if (alpha == 0)
                {
                    continue;
                }

                target[x] = Straight(row[x], alpha);
                target[x + 1] = Straight(row[x + 1], alpha);
                target[x + 2] = Straight(row[x + 2], alpha);
            }
        }

        return square;
    }

    // The color with the alpha taken out, rounded to the nearest; a premultiplied color is never above its alpha, but one that is
    // stays at 255.
    private static byte Straight(byte color, byte alpha) => (byte)Math.Min(255, ((color * 255) + (alpha / 2)) / alpha);
}
