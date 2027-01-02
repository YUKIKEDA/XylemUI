using XylemUI.Text.Unicode;

namespace XylemUI.Text.Tests;

// The shaping of vertical text (row P03c1, design §4.16, "字の向き" and "整形"). The expected values come from the fonts' tables,
// read with a reader of the OpenType tables, not from HarfBuzz: the punctuation test font (Fonts/README.md) has vhea and vmtx and
// no VORG; 日 is glyph 269, 1,000 wide, with a vmtx advance of 1,000, a top side bearing of 108, and a box to y 772; 「 is glyph
// 113; A is glyph 34, 608 wide. XylemUITestApp-Regular.ttf has no vhea and no vmtx, an ascender of 1,069 and a descender of −293
// (hhea and OS/2), and A 639 wide with a box to y 717. Every font has 1,000 units per em and is shaped in them.
public sealed class VerticalShapingTests : IDisposable
{
    private static readonly byte[] Punct = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestPunct.ttf"));
    private static readonly byte[] App = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestApp-Regular.ttf"));

    private readonly Font _punct = new(Punct);
    private readonly Font _app = new(App);
    private readonly TextShaper _shaper = new();

    public void Dispose()
    {
        _shaper.Dispose();
        _punct.Dispose();
        _app.Dispose();
    }

    /// <summary>
    /// The table generated from the UCD gives UAX #50's orientations, with the file's defaults for the code points it does not
    /// list: U for the blocks of CJK, R elsewhere.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The table of Unicode 18.0.0's VerticalOrientation.txt.
    ///
    /// Steps:
    /// - Read the orientation of each code point.
    ///
    /// Expected:
    /// - The value of VerticalOrientation.txt.
    /// </remarks>
    [Theory]
    [InlineData(0x0041, "R")] // A.
    [InlineData(0x0031, "R")] // 1.
    [InlineData(0x65E5, "U")] // 日.
    [InlineData(0x3042, "U")] // あ.
    [InlineData(0x3001, "Tu")] // 、.
    [InlineData(0x3002, "Tu")] // 。.
    [InlineData(0x300C, "Tr")] // 「.
    [InlineData(0x30FC, "Tr")] // ー.
    [InlineData(0x2026, "R")] // …, of the range of punctuation U+2022 to U+2027 that Unicode 18.0.0 gives R.
    [InlineData(0xFF08, "Tr")] // （.
    [InlineData(0x20000, "U")] // A Han character of the second plane.
    [InlineData(0x2FFFD, "U")] // Unassigned, in a plane whose default is U.
    [InlineData(0x0378, "R")] // Unassigned, in a block whose default is R.
    public void Table_GivesTheOrientationsOfUax50(int codePoint, string expected) =>
        Assert.Equal(expected, VerticalOrientations.Of(codePoint).ToString());

    /// <summary>
    /// An upright glyph moves the pen down by its vmtx advance, and its horizontal origin sits half its width to the left of the
    /// line's center and the top side bearing and the top of its box below the pen (design §4.16, "整形": HarfBuzz reads vmtx, and
    /// without VORG takes the origin from the glyph's box).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font.
    ///
    /// Steps:
    /// - Shape "日" top to bottom.
    ///
    /// Expected:
    /// - Glyph 269, advance 1,000, x offset −500, y offset −880 (108 + 772).
    /// </remarks>
    [Fact]
    public void Upright_TakesTheAdvanceAndOriginOfVmtx()
    {
        VerticalGlyph glyph = Assert.Single(_shaper.ShapeVertical(_punct, "日", 0, 1, TestFont.Japanese).ToArray());

        Assert.Equal(new VerticalGlyph(269, 0, 1000, -500, -880), glyph);
    }

    /// <summary>
    /// A font without vertical metrics moves the pen by its line's height, the ascender less the descender, and puts the glyph's
    /// box in the middle of that advance (HarfBuzz's values, hb-ot-font.cc of 14.5.1, lines 766 to 791; design §4.16, "整形").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - XylemUITestApp-Regular.ttf, without vhea and vmtx.
    ///
    /// Steps:
    /// - Shape "A" top to bottom.
    ///
    /// Expected:
    /// - Glyph 34, advance 1,362 (1,069 + 293), x offset −319 (half of 639), y offset −1,039: the top of its box, 717, and half of
    ///   the advance less the box's height, (1,362 − 717) / 2.
    /// </remarks>
    [Fact]
    public void Upright_WithoutVmtx_TakesTheLineHeightAndCentersTheGlyph()
    {
        VerticalGlyph glyph = Assert.Single(_shaper.ShapeVertical(_app, "A", 0, 1, TestFont.Japanese).ToArray());

        Assert.Equal(new VerticalGlyph(34, 0, 1362, -319, -1039), glyph);
    }

    /// <summary>
    /// Shaped top to bottom, a bracket takes the font's vertical form through vert, which horizontal text does not take.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font, which has vert.
    ///
    /// Steps:
    /// - Shape "「" top to bottom, with the font's features and with vert off, and from left to right.
    ///
    /// Expected:
    /// - Top to bottom it is a glyph other than 113 and 0; with vert off, and from left to right, it is 113.
    /// </remarks>
    [Fact]
    public void Upright_TakesVert()
    {
        uint vertical = _shaper.ShapeVertical(_punct, "「", 0, 1, TestFont.Japanese)[0].GlyphId;
        uint off = _shaper.ShapeVertical(_punct, "「", 0, 1, TestFont.Japanese, new FontFeatures(FontFeature.Create("vert", 0)))[0].GlyphId;
        uint horizontal = _shaper.ShapeRange(_punct, "「", 0, 1, TestFont.Japanese)[0].GlyphId;

        Assert.NotEqual(0u, vertical);
        Assert.NotEqual(113u, vertical);
        Assert.Equal((113u, 113u), (off, horizontal));
    }

    /// <summary>
    /// A sideways part is shaped as horizontal text, with the same glyphs and advances, for a font without vrtr.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font, which has no vrtr.
    ///
    /// Steps:
    /// - Shape "Ah1" sideways and from left to right.
    ///
    /// Expected:
    /// - The same glyphs.
    /// </remarks>
    [Fact]
    public void Sideways_ShapesAsHorizontalText()
    {
        ShapedGlyph[] horizontal = _shaper.ShapeRange(_punct, "Ah1", 0, 3, TestFont.Japanese).ToArray();

        Assert.Equal(horizontal, _shaper.ShapeSideways(_punct, "Ah1", 0, 3, TestFont.Japanese).ToArray());
    }

    /// <summary>
    /// Mixed splits a run where its characters turn from upright to sideways: Japanese stands and an English word lies; a mark
    /// stays with its base. Upright and Sideways keep the run whole.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font.
    ///
    /// Steps:
    /// - Split the text from its start to its end in each orientation.
    ///
    /// Expected:
    /// - The parts of the case, each with its side.
    /// </remarks>
    [Theory]
    [InlineData("日日AB日", "Mixed", "0-2 up, 2-4 side, 4-5 up")]
    [InlineData("A\u0301日", "Mixed", "0-2 side, 2-3 up")]
    [InlineData("「日」。", "Mixed", "0-4 up")] // Tr with a vertical form, and Tu.
    [InlineData("日日AB日", "Upright", "0-5 up")]
    [InlineData("日日AB日", "Sideways", "0-5 side")]
    public void Next_SplitsByOrientation(string text, string orientation, string parts) =>
        Assert.Equal(
            parts,
            Parts(
                text,
                orientation switch
                {
                    "Upright" => TextOrientation.Upright,
                    "Sideways" => TextOrientation.Sideways,
                    _ => TextOrientation.Mixed,
                },
                null
            )
        );

    /// <summary>
    /// A character of Tr whose font gives it no vertical form lies on its side (UAX #50 §3.1, design §4.16, "字の向き"): the glyph
    /// shaped top to bottom is the one of the character map. Several in a row are one part.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font with vert off, and no vertical presentation form of 「 or 」 in the font.
    ///
    /// Steps:
    /// - Split "日「」日" and "「日" in Mixed.
    ///
    /// Expected:
    /// - "0-1 up, 1-3 side, 3-4 up" and "0-1 side, 1-2 up".
    /// </remarks>
    [Fact]
    public void Next_TrWithoutAVerticalForm_LiesOnItsSide()
    {
        var noVert = new FontFeatures(FontFeature.Create("vert", 0));

        Assert.Equal("0-1 up, 1-3 side, 3-4 up", Parts("日「」日", TextOrientation.Mixed, noVert));
        Assert.Equal("0-1 side, 1-2 up", Parts("「日", TextOrientation.Mixed, noVert));
    }

    private string Parts(string text, TextOrientation orientation, FontFeatures? features)
    {
        var parts = new List<string>();
        for (int start = 0; start < text.Length; )
        {
            int end = VerticalRuns.Next(text, start, text.Length, orientation, _punct, _shaper, TestFont.Japanese, features, out bool sideways);
            parts.Add($"{start}-{end} {(sideways ? "side" : "up")}");
            start = end;
        }

        return string.Join(", ", parts);
    }
}
