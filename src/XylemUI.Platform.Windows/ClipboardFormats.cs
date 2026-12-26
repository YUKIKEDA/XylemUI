using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace XylemUI.Platform.Windows;

/// <summary>
/// The bytes of the clipboard's <c>HTML Format</c> and <c>CF_DIB</c> (design §13.1, "書式のある文字を編集する欄"). Another program wrote what is
/// read here: every place and size it names is checked against the block's bytes.
/// </summary>
internal static class ClipboardFormats
{
    private const string Opening = "<html><body>\r\n<!--StartFragment-->";
    private const string Closing = "<!--EndFragment-->\r\n</body></html>";

    private const int FileHeaderBytes = 14;
    private const int InfoHeaderBytes = 40;
    private const int BitFields = 3;
    private const int AlphaBitFields = 6;

    /// <summary>
    /// Returns the <c>HTML Format</c> bytes of a fragment, with the null that ends them: a header that names the places of the document and
    /// of the fragment in bytes, and a document around the fragment (Microsoft's "HTML Clipboard Format" page).
    /// </summary>
    /// <param name="html">The fragment.</param>
    /// <returns>The bytes. A NUL inside the fragment, which would end it for every reader, is a space.</returns>
    public static byte[] FromHtml(string html)
    {
        // Every number has ten digits, so the header's length does not depend on them.
        int header = Header(0, 0, 0, 0).Length;
        int start = header + Opening.Length;
        int end = start + Encoding.UTF8.GetByteCount(html);
        int length = end + Closing.Length;
        byte[] bytes = new byte[length + 1];
        _ = Encoding.UTF8.GetBytes(Header(header, length, start, end), bytes);
        _ = Encoding.UTF8.GetBytes(Opening, bytes.AsSpan(header));
        _ = Encoding.UTF8.GetBytes(html, bytes.AsSpan(start));
        _ = Encoding.UTF8.GetBytes(Closing, bytes.AsSpan(end));
        bytes.AsSpan(0, length).Replace((byte)0, (byte)' ');
        return bytes;
    }

    /// <summary>
    /// Returns the document in the bytes of an <c>HTML Format</c> block, or its fragment when the header names no document
    /// (<c>StartHTML:-1</c>).
    /// </summary>
    /// <param name="bytes">The block's bytes.</param>
    /// <returns>The HTML; <see langword="null"/> when the header names no place inside the bytes.</returns>
    public static string? ToHtml(ReadOnlySpan<byte> bytes)
    {
        int body = bytes.IndexOf((byte)'<');
        ReadOnlySpan<byte> header = body < 0 ? bytes : bytes[..body];
        if (Place(header, "StartHTML:"u8) is not { } start || Place(header, "EndHTML:"u8) is not { } end || start < 0)
        {
            if (Place(header, "StartFragment:"u8) is not { } first || Place(header, "EndFragment:"u8) is not { } last)
            {
                return null;
            }

            (start, end) = (first, last);
        }

        return start < header.Length || end < start || end > bytes.Length ? null : Encoding.UTF8.GetString(bytes[start..end]);
    }

    /// <summary>
    /// Returns the BMP file of a <c>CF_DIB</c> block: the block with the file header it lacks.
    /// </summary>
    /// <param name="dib">The block's bytes.</param>
    /// <returns>The file; <see langword="null"/> when the block is not a whole bitmap.</returns>
    public static byte[]? ToBitmapFile(ReadOnlySpan<byte> dib)
    {
        if (dib.Length < InfoHeaderBytes)
        {
            return null;
        }

        uint header = BinaryPrimitives.ReadUInt32LittleEndian(dib);
        long width = BinaryPrimitives.ReadInt32LittleEndian(dib[4..]);
        long height = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(dib[8..]));
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
        uint compression = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
        uint colors = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);
        if (header < InfoHeaderBytes || header > dib.Length || width <= 0 || height == 0 || bits is not (1 or 4 or 8 or 16 or 24 or 32))
        {
            return null;
        }

        // The masks follow the header of 40 bytes only; a longer one holds them. The palette follows them.
        long masks =
            header > InfoHeaderBytes ? 0
            : compression == BitFields ? 12
            : compression == AlphaBitFields ? 16
            : 0;
        long palette =
            (
                colors != 0 ? colors
                : bits <= 8 ? 1u << bits
                : 0
            ) * 4L;
        long pixels = header + masks + palette;

        // A run-length bitmap names its size; the others have rows of whole 32-bit words.
        Int128 size = compression is 0 or BitFields or AlphaBitFields
            ? (Int128)(((width * bits) + 31) / 32 * 4) * height
            : BinaryPrimitives.ReadUInt32LittleEndian(dib[20..]);
        if (size == 0 || pixels + size > dib.Length || pixels + size > Array.MaxLength - FileHeaderBytes)
        {
            return null;
        }

        int length = (int)(pixels + size);
        byte[] file = new byte[FileHeaderBytes + length];
        "BM"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), (int)(FileHeaderBytes + pixels));
        dib[..length].CopyTo(file.AsSpan(FileHeaderBytes));
        return file;
    }

    private static string Header(int startHtml, int endHtml, int startFragment, int endFragment) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Version:0.9\r\nStartHTML:{startHtml:D10}\r\nEndHTML:{endHtml:D10}\r\nStartFragment:{startFragment:D10}\r\nEndFragment:{endFragment:D10}\r\n"
        );

    // The number after a name of the header; null when the header does not have it.
    private static int? Place(ReadOnlySpan<byte> header, ReadOnlySpan<byte> name)
    {
        int at = header.IndexOf(name);
        return at >= 0 && Utf8Parser.TryParse(header[(at + name.Length)..], out int place, out _) ? place : null;
    }
}
