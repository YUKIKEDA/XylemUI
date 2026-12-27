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
        for (int record = 12; ; record += 16)
        {
            if (bytes.AsSpan(record, 4).SequenceEqual("head"u8))
            {
                bytes.AsSpan(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(record + 8)) + 36, 8).Clear();
                return new Font(bytes);
            }
        }
    }
}
