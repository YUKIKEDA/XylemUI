using System.Buffers.Binary;
using XylemUI.Imaging;

namespace XylemUI.Tests;

// The image an app copies (row PL4, design §6.0, "アプリから使うクリップボード").
public sealed class ClipboardImageTests
{
    // An opaque color, a half one, a clear one, and a nearly clear one, in two rows.
    private static readonly Color[] Four = [new(10, 20, 30), new(200, 100, 50, 128), new(0, 0, 0, 0), new(255, 0, 255, 1)];

    /// <summary>
    /// The PNG made from colors holds those colors, and the colors are kept beside it: a later change of the app's array changes
    /// neither.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows, where the image decoder is built.
    /// - Four colors, 2 × 2: opaque, half clear, clear, and nearly clear.
    ///
    /// Steps:
    /// - Make an image off the UI thread. Clear the array. Read the image's file with the decoder, and its colors.
    ///
    /// Expected:
    /// - The type is <c>image/png</c>. The file is 2 × 2 with the four colors premultiplied. The colors kept are the four.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [Fact]
    public async Task FromPixels_OnAnyThread_IsAPngOfTheColors()
    {
        SkipWithoutDecoder();
        Color[] pixels = [.. Four];

        ClipboardImage image = await Task.Run(() => ClipboardImage.FromPixels(pixels, 2, 2), TestContext.Current.CancellationToken);
        Array.Clear(pixels);

        Assert.Equal("image/png", image.MediaType);
        Assert.True(new ImageDecoder().TryDecodeWithin(image.Data.Span, 4, out byte[]? read, out int width, out int height));
        Assert.Equal((2, 2), (width, height));
        Assert.Equal([30, 20, 10, 255, 25, 50, 100, 128, 0, 0, 0, 0, 1, 0, 1, 1], read);
        Assert.Equal(Four, image.Pixels.ToArray());
        Assert.Same(image, image.ToWritable());
    }

    /// <summary>
    /// Sizes that no image has, more pixels than the limit, and a number of colors that is not width × height throw.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make images of 0 × 1, 1 × 0, 8,193 × 8,192, 65,536 × 65,536 (whose product is 0 in 32 bits), and of 2 × 2 with three colors.
    ///
    /// Expected:
    /// - The first four throw <see cref="ArgumentOutOfRangeException"/>, the last <see cref="ArgumentException"/>.
    /// </remarks>
    [Fact]
    public void FromPixels_BadSizes_Throw()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ClipboardImage.FromPixels([], 0, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ClipboardImage.FromPixels([], 1, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ClipboardImage.FromPixels([], 8193, 8192));
        _ = Assert.Throws<ArgumentOutOfRangeException>(static () => ClipboardImage.FromPixels([], 65536, 65536));
        _ = Assert.Throws<ArgumentException>(static () => ClipboardImage.FromPixels(Four.AsSpan(0, 3), 2, 2));
    }

    /// <summary>
    /// An image made from a file's bytes is read by what the bytes are: a PNG goes as it is, another format becomes a PNG.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows, where the image decoder is built.
    /// - A PNG named <c>image/jpeg</c>, and a 1 × 1 bitmap file of a red pixel named <c>image/bmp</c>.
    ///
    /// Steps:
    /// - Ask each for the image the clipboard writes.
    ///
    /// Expected:
    /// - The first has the same bytes, the type <c>image/png</c>, and the four colors, the clear one as no color. The second is a PNG
    ///   of the red pixel.
    /// </remarks>
    [Fact]
    public void ToWritable_OfAFile_IsAPngWithItsColors()
    {
        SkipWithoutDecoder();
        ReadOnlyMemory<byte> png = ClipboardImage.FromPixels(Four, 2, 2).Data;

        ClipboardImage? same = new ClipboardImage(png, "image/jpeg").ToWritable();
        ClipboardImage? made = new ClipboardImage(RedBitmap(1, 1), "image/bmp").ToWritable();

        Assert.Equal((png, "image/png"), (same!.Data, same.MediaType));
        Assert.Equal((2, 2), (same.Width, same.Height));
        Assert.Equal([Four[0], new Color(199, 100, 50, 128), default, new Color(255, 0, 255, 1)], same.Pixels.ToArray());
        Assert.Equal("image/png", made!.MediaType);
        Assert.Equal([new Color(255, 0, 0)], made.Pixels.ToArray());
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], made.Data[..4].ToArray());
    }

    /// <summary>
    /// A copy of an image with other bytes shows the colors of those bytes, not the ones known for the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An image made from four colors, and one made from one color.
    ///
    /// Steps:
    /// - Copy the first with the second's bytes. On Windows, where the image decoder is built, ask the copy for the image the
    ///   clipboard writes.
    ///
    /// Expected:
    /// - The copy knows no colors, and the first keeps its four. The image written has the one color.
    /// </remarks>
    [Fact]
    public void With_OtherData_DropsTheColorsKnown()
    {
        var four = ClipboardImage.FromPixels(Four, 2, 2);
        var one = ClipboardImage.FromPixels(Four.AsSpan(0, 1), 1, 1);

        ClipboardImage copy = four with { Data = one.Data };

        Assert.Equal((0, 0), (copy.Width, copy.Height));
        Assert.True(copy.Pixels.IsEmpty);
        Assert.Equal(Four, four.Pixels.ToArray());
        if (OperatingSystem.IsWindows())
        {
            ClipboardImage written = copy.ToWritable()!;
            Assert.Equal((1, 1), (written.Width, written.Height));
            Assert.Equal([Four[0]], written.Pixels.ToArray());
        }
    }

    /// <summary>
    /// Two images of the same bytes and type are equal whether their colors are known or not, and another type is written as a PNG.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An image made from four colors, and one made from its bytes, whose colors are not known.
    ///
    /// Steps:
    /// - Compare them and their hash codes. Copy the first with the type <c>image/jpeg</c>, and ask for the image the clipboard writes.
    ///
    /// Expected:
    /// - The two are equal. The copy is not equal to them; the image written is, with the four colors.
    /// </remarks>
    [Fact]
    public void Equals_LooksAtTheBytesAndTheType()
    {
        var made = ClipboardImage.FromPixels(Four, 2, 2);
        var read = new ClipboardImage(made.Data, "image/png");
        ClipboardImage named = made with { MediaType = "image/jpeg" };

        ClipboardImage written = named.ToWritable()!;

        Assert.Equal(made, read);
        Assert.Equal(made.GetHashCode(), read.GetHashCode());
        Assert.NotEqual(made, named);
        Assert.Equal(made, written);
        Assert.Equal(Four, written.Pixels.ToArray());
    }

    /// <summary>
    /// Bytes that are no image, and a file that claims more pixels than the limit, give none, without the memory being asked for.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Windows, where the image decoder is built.
    /// - No bytes; three bytes of no format; a bitmap file of one pixel whose header says 8,193 × 8,192.
    ///
    /// Steps:
    /// - Ask each for the image the clipboard writes.
    ///
    /// Expected:
    /// - Each gives <see langword="null"/>, and the calls allocate under 1 MB.
    /// </remarks>
    [Fact]
    public void ToWritable_UnreadableOrTooLarge_IsNone()
    {
        SkipWithoutDecoder();
        long before = GC.GetAllocatedBytesForCurrentThread();

        Assert.Null(new ClipboardImage(default, "image/png").ToWritable());
        Assert.Null(new ClipboardImage(new byte[] { 1, 2, 3 }, "image/png").ToWritable());
        Assert.Null(new ClipboardImage(RedBitmap(8193, 8192), "image/bmp").ToWritable());

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1024 * 1024);
    }

    // The decoder is a native library, built on Windows only so far.
    private static void SkipWithoutDecoder() =>
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The image decoder (xylemui_image) is built on Windows only.");

    // A bitmap file of one red pixel, 24 bits, whose header names the size given.
    private static byte[] RedBitmap(int width, int height)
    {
        byte[] file = new byte[58];
        "BM"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), height);
        file[26] = 1;
        file[28] = 24;
        file[56] = 255;
        return file;
    }
}
