using System.Buffers.Binary;

namespace XylemUI.Text.Tests;

// The test font (Fonts/README.md): a Noto Sans JP subset with 1000 units per em.
internal static class TestFont
{
    private static readonly byte[] Bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestSans.ttf"));

    // The language the tests shape in, unless a test is about the language.
    public static TextLanguage Japanese { get; } = TextLanguage.FromTag("ja");

    public static Font Open() => new(Bytes);

    // The font with nothing in the box of all its glyphs (xMin, yMin, xMax, and yMax of the head table), as a font of images has it.
    public static Font OpenWithoutBox()
    {
        byte[] bytes = [.. Bytes];
        Table(bytes, "head"u8).Slice(36, 8).Clear();
        return new Font(bytes);
    }

    // The font with a false box, 1 unit wide and high, in an em of 200 units, and glyphs that advance by 50 units. Their ink reaches more than
    // 2 em to the right of their origins, or, moved by their left side bearings, more than 2 em to the left.
    public static Font OpenWithFalseBox(bool left)
    {
        byte[] bytes = [.. Bytes];
        Span<byte> head = Table(bytes, "head"u8);
        BinaryPrimitives.WriteUInt16BigEndian(head[18..], 200);
        head.Slice(36, 8).Clear();
        BinaryPrimitives.WriteInt16BigEndian(head[40..], 1);
        BinaryPrimitives.WriteInt16BigEndian(head[42..], 1);
        int metrics = BinaryPrimitives.ReadUInt16BigEndian(Table(bytes, "hhea"u8)[34..]);
        Span<byte> widths = Table(bytes, "hmtx"u8);
        for (int glyph = 0; glyph < metrics; glyph++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(widths[(glyph * 4)..], 50);
            if (left)
            {
                BinaryPrimitives.WriteInt16BigEndian(widths[((glyph * 4) + 2)..], -700);
            }
        }

        return new Font(bytes);
    }

    // The table of a font file that holds one font.
    private static Span<byte> Table(byte[] bytes, ReadOnlySpan<byte> tag)
    {
        for (int record = 12; ; record += 16)
        {
            if (bytes.AsSpan(record, 4).SequenceEqual(tag))
            {
                return bytes.AsSpan(
                    BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(record + 8)),
                    BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(record + 12))
                );
            }
        }
    }
}
