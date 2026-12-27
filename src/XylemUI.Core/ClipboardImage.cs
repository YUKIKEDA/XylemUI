using System.IO.Compression;
using XylemUI.Imaging;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI;

/// <summary>
/// An image read from the clipboard or to put on it, as a file of the type named (design §6.0, "アプリから使うクリップボード"; §13.1,
/// "書式のある文字を編集する欄").
/// </summary>
/// <param name="Data">The file's bytes.</param>
/// <param name="MediaType">The type, as <c>image/png</c>. One read from the clipboard is that, or <c>image/bmp</c> when the clipboard
/// holds only a bitmap of the OS. <see cref="IClipboard.SetImage"/> tells the format by the bytes and does not look at it.</param>
public sealed record ClipboardImage(ReadOnlyMemory<byte> Data, string MediaType)
{
    /// <summary>
    /// The most pixels an image put on the clipboard has: as many as the largest texture, 8,192 × 8,192 (256 MiB of colors).
    /// </summary>
    internal const int MaxPixels = 8192 * 8192;

    private const string Png = "image/png";
    private static readonly byte[] PngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    // The colors, when they are known without reading the file: SetImage writes them as the OS's bitmap. They are those of Data, so
    // other data drops them.
    private Raster? _raster;

    /// <summary>
    /// Gets the file's bytes.
    /// </summary>
    public ReadOnlyMemory<byte> Data
    {
        get;
        init
        {
            field = value;
            _raster = null;
        }
    } = Data;

    /// <summary>
    /// Gets the image's colors, not premultiplied, from the top left, row by row; empty for one whose file was not read.
    /// </summary>
    internal ReadOnlySpan<Color> Pixels => _raster is { } raster ? raster.Pixels : default;

    /// <summary>
    /// Gets the width in pixels; 0 for an image whose file was not read.
    /// </summary>
    internal int Width => _raster?.Width ?? 0;

    /// <summary>
    /// Gets the height in pixels; 0 for an image whose file was not read.
    /// </summary>
    internal int Height => _raster?.Height ?? 0;

    /// <summary>
    /// Makes an image to copy from colors: a PNG file, encoded here. It may be called on any thread, so an app that copies a large
    /// picture makes it on a worker and calls <see cref="IClipboard.SetImage"/> on the UI thread.
    /// </summary>
    /// <param name="pixels">The colors from the top left, row by row; their alpha is not multiplied into them. They are copied.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width or the height is under 1, or the image has more than 67,108,864 pixels
    /// (8,192 × 8,192).</exception>
    /// <exception cref="ArgumentException">There are not width × height colors.</exception>
    public static ClipboardImage FromPixels(ReadOnlySpan<Color> pixels, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)width * height, MaxPixels, nameof(width));
        return FromRaster(new Raster(pixels.ToArray(), width, height));
    }

    /// <summary>
    /// Returns the image as every clipboard writes it: a PNG file whose colors are known. Reads the file when they are not.
    /// </summary>
    /// <returns>The image, this one when it is that already; <see langword="null"/> for a file that cannot be read or that has more
    /// than <see cref="MaxPixels"/> pixels.</returns>
    internal ClipboardImage? ToWritable()
    {
        if (_raster is not null)
        {
            return MediaType == Png ? this : this with { MediaType = Png };
        }

        if (!new ImageDecoder().TryDecodeWithin(Data.Span, MaxPixels, out byte[]? decoded, out int width, out int height) || decoded is null)
        {
            return null;
        }

        var pixels = new Color[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            ReadOnlySpan<byte> pixel = decoded.AsSpan(i * 4, 4);
            byte alpha = pixel[3];
            pixels[i] =
                alpha == 0
                    ? default
                    : new Color(
                        PngWriter.Unpremultiply(pixel[2], alpha),
                        PngWriter.Unpremultiply(pixel[1], alpha),
                        PngWriter.Unpremultiply(pixel[0], alpha),
                        alpha
                    );
        }

        // A PNG goes as it is, with what the colors do not have: its color profile, and 16 bits a channel.
        var raster = new Raster(pixels, width, height);
        return Data.Span.StartsWith(PngSignature) ? new ClipboardImage(Data, Png) { _raster = raster } : FromRaster(raster);
    }

    /// <summary>
    /// Compares the bytes' place in memory and the type, whether the colors are known or not.
    /// </summary>
    /// <param name="other">The other image.</param>
    /// <returns><see langword="true"/> when both are the same.</returns>
    public bool Equals(ClipboardImage? other) => other is not null && Data.Equals(other.Data) && MediaType == other.MediaType;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Data, MediaType);

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "ClipboardImage";
        }

        var text = RecordText.Begin("ClipboardImage");
        return RecordText.End(text, PrintMembers(text));
    }

    // Deflated at the fastest level: the file lives until the next copy, so its time matters more than its bytes.
    private static ClipboardImage FromRaster(Raster raster) =>
        new(PngWriter.Encode(raster.Pixels, raster.Width, raster.Height, CompressionLevel.Fastest), Png) { _raster = raster };

    private sealed class Raster(Color[] pixels, int width, int height)
    {
        public Color[] Pixels => pixels;

        public int Width => width;

        public int Height => height;
    }
}
