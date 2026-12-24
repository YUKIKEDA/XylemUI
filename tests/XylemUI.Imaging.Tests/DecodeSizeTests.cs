using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace XylemUI.Imaging.Tests;

// Decoding to a size (design §5.0.4, "Decoding size", IM1's Grill, Q16 to Q19): the size taken from the one or two sides asked for,
// the JPEG's DCT scale, and the shrink by the mean over each pixel's area.
public sealed class DecodeSizeTests
{
    internal static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Images");

    /// <summary>
    /// The size is Flutter's: one side gives the other by the image's ratio (the height the floor, the width rounded), both are
    /// taken as they are, a side past the image's is the image's, and a size past the longest side keeps its ratio.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An image of 200 x 150 (and 9,000 x 100 for the longest side), with a longest side of 8,192 unless the case says.
    ///
    /// Steps:
    /// - Ask for the sizes of the cases.
    ///
    /// Expected:
    /// - Each gives the size of the case.
    /// </remarks>
    /// <param name="width">The image's width.</param>
    /// <param name="height">The image's height.</param>
    /// <param name="targetWidth">The width asked for; 0 for none.</param>
    /// <param name="targetHeight">The height asked for; 0 for none.</param>
    /// <param name="maxSide">The longest side.</param>
    /// <param name="expectedWidth">The width given.</param>
    /// <param name="expectedHeight">The height given.</param>
    [Theory]
    [InlineData(200, 150, 0, 0, 8192, 200, 150)]
    [InlineData(200, 150, 100, 0, 8192, 100, 75)]
    [InlineData(200, 150, 0, 100, 8192, 133, 100)]
    [InlineData(200, 150, 101, 0, 8192, 101, 75)]
    [InlineData(200, 150, 50, 50, 8192, 50, 50)]
    [InlineData(200, 150, 400, 0, 8192, 200, 150)]
    [InlineData(200, 150, 400, 100, 8192, 200, 100)]
    [InlineData(9000, 100, 0, 0, 8192, 8192, 91)]
    [InlineData(200, 150, 0, 0, 100, 100, 75)]
    public void TargetSize_Cases_AreFluttersWithTheLongestSide(
        int width,
        int height,
        int targetWidth,
        int targetHeight,
        int maxSide,
        int expectedWidth,
        int expectedHeight
    ) => Assert.Equal((expectedWidth, expectedHeight), ImageDecoder.TargetSize(width, height, targetWidth, targetHeight, maxSide));

    /// <summary>
    /// The shrink is the mean over each target pixel's area: whole squares when the ratio is whole, each source pixel weighted by the
    /// part covered when it is not, and a flat image stays flat.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A 4 x 2 image whose pixels' first channel is 0, 40, 80, 120 in the first row and 160, 200, 240, 255 in the second, the others
    ///   0; and a 3 x 3 image of one color (10, 20, 30, 255).
    ///
    /// Steps:
    /// - Shrink the first to 2 x 1, and to 3 x 1; shrink the second to 2 x 2.
    ///
    /// Expected:
    /// - 2 x 1: (0 + 40 + 160 + 200) / 4 = 100 and (80 + 120 + 240 + 255) / 4 = 173.75, rounded to 174.
    /// - 3 x 1: each third covers a source pixel and a third of the next: (0 + 40/3 + 160 + 200/3) / (8/3) = 90, (2/3·40 + 2/3·80 +
    ///   2/3·200 + 2/3·240) / (8/3) = 140, (80/3 + 120 + 240/3 + 255) / (8/3) = 180.6, rounded to 181.
    /// - The flat image is (10, 20, 30, 255) everywhere.
    /// </remarks>
    [Fact]
    public void Shrink_IsTheMeanOverEachPixelsArea()
    {
        byte[] source = new byte[4 * 2 * 4];
        byte[] firsts = [0, 40, 80, 120, 160, 200, 240, 255];
        for (int i = 0; i < 8; i++)
        {
            source[i * 4] = firsts[i];
        }

        byte[] half = new byte[2 * 4];
        BoxResize.Shrink(source, 4, 2, half, 2, 1);
        Assert.Equal((byte)100, half[0]);
        Assert.Equal((byte)174, half[4]);

        byte[] thirds = new byte[3 * 4];
        BoxResize.Shrink(source, 4, 2, thirds, 3, 1);
        Assert.Equal([90, 140, 181], new[] { thirds[0], thirds[4], thirds[8] });

        byte[] flat = new byte[3 * 3 * 4];
        for (int i = 0; i < flat.Length; i += 4)
        {
            (flat[i], flat[i + 1], flat[i + 2], flat[i + 3]) = ((byte)10, (byte)20, (byte)30, (byte)255);
        }

        byte[] shrunk = new byte[2 * 2 * 4];
        BoxResize.Shrink(flat, 3, 3, shrunk, 2, 2);
        for (int i = 0; i < shrunk.Length; i += 4)
        {
            Assert.Equal((10, 20, 30, 255), (shrunk[i], shrunk[i + 1], shrunk[i + 2], shrunk[i + 3]));
        }
    }

    /// <summary>
    /// A JPEG asked for a quarter of its width is decoded at libjpeg-turbo's 2/8 and is that size, its colors those of the whole
    /// image's mean; asked for a size its scales do not hit, it is decoded at the smallest scale not below it and shrunk.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - baseline.jpg, 64 x 48.
    ///
    /// Steps:
    /// - Decode it whole; to the width 16; to the width 20; to the width 1,000.
    ///
    /// Expected:
    /// - 16: 16 x 12 at 2 eighths; each channel's mean within 2 of the whole image's.
    /// - 20: 20 x 15 at 3 eighths (24 x 18, the smallest not below), shrunk.
    /// - 1,000: 64 x 48 at 8 eighths (no enlarging).
    /// </remarks>
    [Fact]
    public void TryDecodeTo_Jpeg_TakesTheSmallestScaleNotBelow()
    {
        byte[] data = File.ReadAllBytes(Path.Combine(Folder, "baseline.jpg"));
        var decoder = new ImageDecoder();
        Assert.True(decoder.TryDecodeTo(data, 0, 0, 8192, out byte[]? whole, out int width, out int height));
        Assert.Equal((64, 48), (width, height));

        Assert.True(decoder.TryDecodeTo(data, 16, 0, 8192, out byte[]? quarter, out width, out height));
        Assert.Equal((16, 12, 2), (width, height, decoder.LastEighths));
        for (int channel = 0; channel < 3; channel++)
        {
            Assert.InRange(Math.Abs(Mean(whole!, channel) - Mean(quarter!, channel)), 0, 2);
        }

        Assert.True(decoder.TryDecodeTo(data, 20, 0, 8192, out _, out width, out height));
        Assert.Equal((20, 15, 3), (width, height, decoder.LastEighths));

        Assert.True(decoder.TryDecodeTo(data, 1000, 0, 8192, out _, out width, out height));
        Assert.Equal((64, 48, 8), (width, height, decoder.LastEighths));
    }

    /// <summary>
    /// The size asked for is of the image as shown: a JPEG whose orientation swaps its sides is scaled by its stored sides.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - exif-6.jpg: stored 16 x 8, shown 8 x 16.
    ///
    /// Steps:
    /// - Decode it to the width 4.
    ///
    /// Expected:
    /// - 4 x 8, decoded at 4 eighths (stored 8 x 4).
    /// </remarks>
    [Fact]
    public void TryDecodeTo_TurnedJpeg_SizeIsOfTheShownImage()
    {
        var decoder = new ImageDecoder();

        Assert.True(decoder.TryDecodeTo(File.ReadAllBytes(Path.Combine(Folder, "exif-6.jpg")), 4, 0, 8192, out _, out int width, out int height));

        Assert.Equal((4, 8, 4), (width, height, decoder.LastEighths));
    }

    /// <summary>
    /// Formats with no scale of their own (PNG, ICO) are decoded whole and shrunk, and an image past the longest side is shrunk to
    /// it, its ratio kept.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - PngSuite's basn2c08.png (32 x 32) and png.ico (entries up to 48 x 48).
    ///
    /// Steps:
    /// - Decode the PNG to the height 8; with a longest side of 16; the ICO to the width 16.
    ///
    /// Expected:
    /// - 8 x 8, 16 x 16, and 16 x 16, each at 8 eighths.
    /// </remarks>
    [Fact]
    public void TryDecodeTo_OtherFormats_AreShrunk()
    {
        var decoder = new ImageDecoder();
        byte[] png = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Png", "PngSuite", "basn2c08.png"));

        Assert.True(decoder.TryDecodeTo(png, 0, 8, 8192, out _, out int width, out int height));
        Assert.Equal((8, 8, 8), (width, height, decoder.LastEighths));
        Assert.True(decoder.TryDecodeTo(png, 0, 0, 16, out _, out width, out height));
        Assert.Equal((16, 16), (width, height));
        Assert.True(decoder.TryDecodeTo(File.ReadAllBytes(Path.Combine(Folder, "png.ico")), 16, 0, 8192, out _, out width, out height));
        Assert.Equal((16, 16), (width, height));
    }

    /// <summary>
    /// Bytes that are no image, and the shim asked for a scale of a format that has none, are refused without throwing.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Four bytes that are no image.
    ///
    /// Steps:
    /// - Decode them to the width 4.
    ///
    /// Expected:
    /// - Not read; no pixels; size 0 x 0.
    /// </remarks>
    [Fact]
    public void TryDecodeTo_NoImage_IsRefused()
    {
        var decoder = new ImageDecoder();

        Assert.False(decoder.TryDecodeTo([1, 2, 3, 4], 4, 0, 8192, out byte[]? pixels, out int width, out int height));

        Assert.Null(pixels);
        Assert.Equal((0, 0), (width, height));
    }

    /// <summary>
    /// An ICO whose nearest entry is larger than the size asked for is shrunk to the size, as the other formats are (Issue #1179):
    /// an icon file often has entries up to 48 and one of 256, and an image of 64 takes the one of 256.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An ICO made here, of two 32-bit bitmap entries of one color: 16 × 16 red and 256 × 256 blue.
    ///
    /// Steps:
    /// - Read it at the size of the case with sides up to 1,024; then at 64 with sides up to 128.
    ///
    /// Expected:
    /// - The size of the case and the color of the entry picked. An entry over the limit is refused, with a size of 0 × 0.
    /// </remarks>
    /// <param name="target">The width and height asked for; 0 for none.</param>
    /// <param name="side">The side read.</param>
    /// <param name="blue">Whether it is the entry of 256.</param>
    [Theory]
    [InlineData(64, 64, true)]
    [InlineData(12, 12, false)]
    [InlineData(16, 16, false)]
    [InlineData(17, 17, true)]
    [InlineData(256, 256, true)]
    [InlineData(400, 256, true)]
    [InlineData(0, 256, true)]
    public void TryDecodeTo_Ico_ShrinksTheEntryPicked(int target, int side, bool blue)
    {
        byte[] ico = Icon((16, 0xFFFF0000), (256, 0xFF0000FF));
        var decoder = new ImageDecoder();

        Assert.True(decoder.TryDecodeTo(ico, target, target, 1024, out byte[]? pixels, out int width, out int height));
        bool overLimit = decoder.TryDecodeTo(ico, 64, 64, 128, out _, out int refusedWidth, out int refusedHeight);

        Assert.Equal((side, side), (width, height));
        Assert.Equal(side * side * 4, pixels!.Length);
        Assert.Equal(blue ? 0xFF0000FF : 0xFFFF0000, BitConverter.ToUInt32(pixels));
        Assert.Equal((false, 0, 0), (overLimit, refusedWidth, refusedHeight));
    }

    /// <summary>
    /// An ICO that holds only a PNG of 256 × 256, the entry icon files store as a PNG, is shrunk to the size asked for (Issue #1179).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An ICO made here of one entry, a 256 × 256 PNG of one opaque blue.
    ///
    /// Steps:
    /// - Read it at 64 × 64 with sides up to 1,024; then with sides up to 128.
    ///
    /// Expected:
    /// - 64 × 64 of that blue. The entry over the limit is refused.
    /// </remarks>
    [Fact]
    public void TryDecodeTo_IcoOfOnePng_ShrinksIt()
    {
        byte[] png = BluePng(256);
        byte[] ico = [0, 0, 1, 0, 1, 0, 0, 0, 0, 0, 1, 0, 32, 0, .. BitConverter.GetBytes(png.Length), .. BitConverter.GetBytes(22), .. png];
        var decoder = new ImageDecoder();

        Assert.True(decoder.TryDecodeTo(ico, 64, 64, 1024, out byte[]? pixels, out int width, out int height));

        Assert.Equal((64, 64, 64 * 64 * 4), (width, height, pixels!.Length));
        Assert.All(Enumerable.Range(0, 64 * 64), i => Assert.Equal(0xFF0000FF, BitConverter.ToUInt32(pixels, i * 4)));
        Assert.False(decoder.TryDecodeTo(ico, 64, 64, 128, out _, out _, out _));
    }

    /// <summary>
    /// A bitmap entry of an ICO whose header says a size past the entry's bytes is refused without throwing (Issue #1179): the size
    /// is any 32-bit number, read as an unsigned one.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An ICO made here of one 32-bit 16 × 16 bitmap entry, whose <c>biSize</c> is the value of the case.
    ///
    /// Steps:
    /// - Read it with both decodes.
    ///
    /// Expected:
    /// - Both return <see langword="false"/>.
    /// </remarks>
    /// <param name="headerSize">The header's size.</param>
    [Theory]
    [InlineData(0xFFFFFFF0u)]
    [InlineData(0x80000000u)]
    [InlineData(0x7FFFFFFFu)]
    [InlineData(1105u)]
    public void Ico_WithAHeaderPastTheEntry_IsRefused(uint headerSize)
    {
        byte[] ico = Icon((16, 0xFFFF0000));
        BitConverter.TryWriteBytes(ico.AsSpan(6 + 16), headerSize);
        var decoder = new ImageDecoder();

        Assert.False(decoder.TryDecodeTo(ico, 16, 16, 1024, out _, out _, out _));
        Assert.False(decoder.TryDecode(ico, 1024, out _, out _));
    }

    // A square PNG of 8-bit RGBA, all of one opaque blue.
    private static byte[] BluePng(int side)
    {
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, side);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), side);
        header[8] = 8;
        header[9] = 6;

        // Each row starts with its filter, 0 for none.
        byte[] row = [0, .. Enumerable.Repeat<byte[]>([0, 0, 255, 255], side).SelectMany(static pixel => pixel)];
        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (int y = 0; y < side; y++)
            {
                zlib.Write(row);
            }
        }

        return [.. PngSignature, .. Chunk("IHDR", header), .. Chunk("IDAT", data.ToArray()), .. Chunk("IEND", [])];
    }

    // A chunk of a PNG: its length, type, data, and the CRC-32 of the type and the data.
    internal static byte[] Chunk(string type, byte[] data)
    {
        byte[] checkedBytes = [.. Encoding.ASCII.GetBytes(type), .. data];
        uint crc = uint.MaxValue;
        foreach (byte value in checkedBytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        byte[] ends = new byte[8];
        BinaryPrimitives.WriteInt32BigEndian(ends, data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(ends.AsSpan(4), ~crc);
        return [.. ends[..4], .. checkedBytes, .. ends[4..]];
    }

    // An ICO of square 32-bit bitmap entries, each of one color (0xAARRGGBB), with an AND mask of zeros.
    private static byte[] Icon(params (int Side, uint Color)[] entries)
    {
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)entries.Length);
        int offset = 6 + (16 * entries.Length);
        foreach ((int side, _) in entries)
        {
            int length = 40 + (side * side * 4) + ((side + 31) / 32 * 4 * side);
            writer.Write((byte)side);
            writer.Write((byte)side);
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(length);
            writer.Write(offset);
            offset += length;
        }

        foreach ((int side, uint color) in entries)
        {
            writer.Write(40);
            writer.Write(side);
            writer.Write(side * 2);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(new byte[24]);
            for (int i = 0; i < side * side; i++)
            {
                writer.Write(color);
            }

            writer.Write(new byte[(side + 31) / 32 * 4 * side]);
        }

        return file.ToArray();
    }

    private static double Mean(byte[] pixels, int channel)
    {
        long sum = 0;
        for (int i = channel; i < pixels.Length; i += 4)
        {
            sum += pixels[i];
        }

        return (double)sum / (pixels.Length / 4);
    }
}
