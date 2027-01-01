using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace XylemUI.Platform.Windows.Tests;

// The bytes of the clipboard's HTML Format and CF_DIB (row RT1, design §13.1, "書式のある文字を編集する欄"), with no clipboard of Windows.
public sealed class ClipboardFormatsTests
{
    private const string Fragment = "<b>太字</b> and 🎨";

    /// <summary>
    /// The HTML written comes back as a document around it, and the header's places name the fragment in UTF-8 bytes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A fragment with characters of one, three, and four bytes.
    ///
    /// Steps:
    /// - Write its bytes. Read the document from them. Cut the bytes at the header's StartFragment and EndFragment.
    ///
    /// Expected:
    /// - The document holds the fragment between its two comments; the bytes cut are the fragment's; the last byte is a null.
    /// </remarks>
    [Fact]
    public void Html_WrittenThenRead_IsTheDocumentAroundTheFragment()
    {
        byte[] bytes = ClipboardFormats.FromHtml(Fragment);

        string? html = ClipboardFormats.ToHtml(bytes);

        Assert.Equal("<html><body>\r\n<!--StartFragment-->" + Fragment + "<!--EndFragment-->\r\n</body></html>", html);
        string text = Encoding.Latin1.GetString(bytes);
        Assert.Equal(Fragment, Encoding.UTF8.GetString(bytes[Place(text, "StartFragment:")..Place(text, "EndFragment:")]));
        Assert.Equal(0, bytes[^1]);
    }

    /// <summary>
    /// A NUL inside the HTML is written as a space.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Write "a\0b" and read it.
    ///
    /// Expected:
    /// - The document holds "a b".
    /// </remarks>
    [Fact]
    public void Html_WithANul_HasASpace() =>
        Assert.Contains("-->a b<!--", ClipboardFormats.ToHtml(ClipboardFormats.FromHtml("a\0b")), StringComparison.Ordinal);

    /// <summary>
    /// Bytes whose header names no document give the fragment, and bytes whose header is broken or points outside them give none.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Blocks as another program may write them, whose fragment is "&lt;i&gt;".
    ///
    /// Steps:
    /// - Read each.
    ///
    /// Expected:
    /// - The fragment for StartHTML:-1 and for a header with no StartHTML; <see langword="null"/> for the others: no places, an end past
    ///   the bytes, an end before the start, a start inside the header, a number too large, a fragment before the bytes, and no bytes.
    /// </remarks>
    /// <param name="header">The header, with <c>@@</c> for the fragment's first byte and <c>$$</c> for the byte after its last.</param>
    /// <param name="expected">What the read gives.</param>
    [Theory]
    [InlineData("Version:0.9\nStartHTML:-1\nEndHTML:-1\nStartFragment:@@\nEndFragment:$$\n", "<i>")]
    [InlineData("StartFragment:@@\nEndFragment:$$\n", "<i>")]
    [InlineData("Version:0.9\n", null)]
    [InlineData("StartHTML:@@\nEndHTML:9999\n", null)]
    [InlineData("StartHTML:$$\nEndHTML:@@\n", null)]
    [InlineData("StartHTML:3\nEndHTML:$$\n", null)]
    [InlineData("StartHTML:99999999999\nEndHTML:$$\n", null)]
    [InlineData("StartFragment:-5\nEndFragment:$$\n", null)]
    [InlineData("", null)]
    public void Html_OfAnotherProgram_IsReadInsideItsBytesOnly(string header, string? expected)
    {
        // Every header here that names a place is 10 to 96 bytes long, so two digits stand for two characters.
        string first = header.Length.ToString("D2", CultureInfo.InvariantCulture);
        string after = (header.Length + 3).ToString("D2", CultureInfo.InvariantCulture);
        string text = header.Replace("@@", first, StringComparison.Ordinal).Replace("$$", after, StringComparison.Ordinal);

        Assert.Equal(expected, ClipboardFormats.ToHtml(Encoding.UTF8.GetBytes(header.Length == 0 ? string.Empty : text + "<i>")));
    }

    /// <summary>
    /// A bitmap of the clipboard gets the file header of a BMP file, whose place of the pixels counts the masks and the palette, and loses
    /// the bytes after its pixels.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A bitmap 3 wide with a header of the size given, and four bytes more than it needs, as a block of memory may have.
    ///
    /// Steps:
    /// - Make the file.
    ///
    /// Expected:
    /// - It begins with "BM", its own length, and the pixels' place; the bitmap's bytes follow.
    /// </remarks>
    /// <param name="header">The bitmap header's size.</param>
    /// <param name="bits">The bits of a pixel.</param>
    /// <param name="compression">The compression: 0 none, 3 masks.</param>
    /// <param name="height">The height; negative from the top down.</param>
    /// <param name="before">The bytes between the header and the pixels.</param>
    /// <param name="pixels">The bytes of the pixels.</param>
    [Theory]
    [InlineData(40, 32, 0, 2, 0, 24)]
    [InlineData(40, 32, 0, -2, 0, 24)]
    [InlineData(40, 24, 0, 2, 0, 24)]
    [InlineData(40, 32, 3, 2, 12, 24)]
    [InlineData(124, 32, 3, 2, 0, 24)]
    [InlineData(40, 8, 0, 2, 1024, 8)]
    [InlineData(40, 1, 0, 2, 8, 8)]
    public void Bitmap_IsAFile(int header, int bits, int compression, int height, int before, int pixels)
    {
        byte[] dib = Dib(header, 3, height, bits, compression, before + pixels + 4);
        int length = header + before + pixels;

        byte[]? file = ClipboardFormats.ToBitmapFile(dib);

        Assert.NotNull(file);
        Assert.Equal("BM"u8.ToArray(), file[..2]);
        Assert.Equal(14 + length, file.Length);
        Assert.Equal(file.Length, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(2)));
        Assert.Equal(14 + header + before, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(10)));
        Assert.Equal(dib[..length], file[14..]);
    }

    /// <summary>
    /// A block that is not a whole bitmap gives no file.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A block for each fault: one byte of the pixels missing, no width, no height, a width and height whose size overflows, a header
    ///   shorter than any and one longer than the block, bits no bitmap has, a run-length bitmap that names no size, and fewer bytes than
    ///   a header.
    ///
    /// Steps:
    /// - Make the file of each.
    ///
    /// Expected:
    /// - <see langword="null"/> for each.
    /// </remarks>
    [Fact]
    public void Bitmap_NotWhole_IsNoFile()
    {
        byte[] shorter = Dib(40, 3, 2, 32, 0, 24);
        BinaryPrimitives.WriteInt32LittleEndian(shorter, 12);
        byte[] longer = Dib(40, 3, 2, 32, 0, 24);
        BinaryPrimitives.WriteInt32LittleEndian(longer, 1000);
        byte[][] blocks =
        [
            Dib(40, 3, 2, 32, 0, 23),
            Dib(40, 0, 2, 32, 0, 24),
            Dib(40, 3, 0, 32, 0, 24),
            Dib(40, int.MaxValue, int.MinValue, 32, 0, 24),
            shorter,
            longer,
            Dib(40, 3, 2, 7, 0, 24),
            Dib(40, 3, 2, 8, 1, 1040),
            new byte[39],
        ];

        Assert.All(blocks, static dib => Assert.Null(ClipboardFormats.ToBitmapFile(dib)));
    }

    private static int Place(string header, string name)
    {
        int at = header.IndexOf(name, StringComparison.Ordinal) + name.Length;
        return int.Parse(header.AsSpan(at, 10), CultureInfo.InvariantCulture);
    }

    // A CF_DIB block: a header, then bytes that differ from their neighbors.
    private static byte[] Dib(int header, int width, int height, int bits, int compression, int rest)
    {
        byte[] dib = new byte[header + rest];
        BinaryPrimitives.WriteInt32LittleEndian(dib, header);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), height);
        BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(12), 1);
        BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), (short)bits);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(16), compression);
        for (int i = header; i < dib.Length; i++)
        {
            dib[i] = (byte)i;
        }

        return dib;
    }

    /// <summary>
    /// The <c>CF_DIBV5</c> of an image holds its colors with their alpha, the bottom row first (row PL4, design §6.0,
    /// "アプリから使うクリップボード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An image 1 wide and 2 high: an opaque color above a half clear one.
    ///
    /// Steps:
    /// - Write it into a block full of 0xCC. Read the block as another program's bitmap.
    ///
    /// Expected:
    /// - The header is 124 bytes: the size, 32 bits, the masks, sRGB, and zeros where nothing is named. The pixels are blue, green, red,
    ///   and alpha, not premultiplied, the lower first. The block is read as a bitmap file.
    /// </remarks>
    [Fact]
    public void WriteBitmap_HasTheColorsFromTheBottom()
    {
        var image = ClipboardImage.FromPixels([new Color(1, 2, 3), new Color(200, 100, 50, 128)], 1, 2);
        byte[] block = new byte[ClipboardFormats.BitmapBytes(image)];
        block.AsSpan().Fill(0xCC);

        ClipboardFormats.WriteBitmap(block, image);

        int[] words = new int[31];
        Buffer.BlockCopy(block, 0, words, 0, 124);
        int[] expected = new int[31];
        (expected[0], expected[1], expected[2], expected[3], expected[4], expected[5]) = (124, 1, 2, 1 | (32 << 16), 3, 8);
        (expected[10], expected[11], expected[12], expected[13]) = (0xFF0000, 0xFF00, 0xFF, unchecked((int)0xFF000000));
        (expected[14], expected[27]) = (0x73524742, 4);
        Assert.Equal(expected, words);
        Assert.Equal([50, 100, 200, 128, 3, 2, 1, 255], block[124..]);
        Assert.NotNull(ClipboardFormats.ToBitmapFile(block));
    }
}
