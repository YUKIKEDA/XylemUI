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
    private readonly VerticalParts _parts = new();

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
    /// A sideways part is shaped as horizontal text, with the same glyphs and advances, for a font without vrtr. Its baseline is
    /// below the line's center by as much as puts the middle of the ascent and the descent on it (design §4.16, "整形").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font, which has no vrtr.
    ///
    /// Steps:
    /// - Shape "Ah1" sideways and from left to right.
    ///
    /// Expected:
    /// - The same glyphs, each lower by (1,160 - 288) / 2 = 436.
    /// </remarks>
    [Fact]
    public void Sideways_ShapesAsHorizontalText()
    {
        ShapedGlyph[] horizontal = _shaper.ShapeRange(_punct, "Ah1", 0, 3, TestFont.Japanese).ToArray();

        ShapedGlyph[] lowered = [.. horizontal.Select(glyph => glyph with { YOffset = glyph.YOffset - 436 })];
        Assert.Equal(lowered, Sideways("Ah1"));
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
    public void Split_SplitsByOrientation(string text, string orientation, string parts) =>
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
    public void Split_TrWithoutAVerticalForm_LiesOnItsSide()
    {
        var noVert = new FontFeatures(FontFeature.Create("vert", 0));

        Assert.Equal("0-1 up, 1-3 side, 3-4 up", Parts("日「」日", TextOrientation.Mixed, noVert));
        Assert.Equal("0-1 side, 1-2 up", Parts("「日", TextOrientation.Mixed, noVert));
    }

    /// <summary>
    /// An upright part is shaped top to bottom once for the test of its characters of Tr, however many lie on their side in it
    /// (design §4.16, "費用": one shaping more for each upright part with a character of Tr); a part without one is not shaped.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font with vert off, so that no character of Tr has a vertical form.
    ///
    /// Steps:
    /// - Split 1,000 times "日「" in Mixed, and 1,000 times "日本", counting the parts the shaper shapes top to bottom.
    ///
    /// Expected:
    /// - "日「" × 1,000: 2,000 parts, each 「 on its side, from 1 shaping.
    /// - "日本" × 1,000: 1 upright part, from no shaping.
    /// </remarks>
    [Fact]
    public void Split_ShapesEachUprightPartWithTrOnce()
    {
        var noVert = new FontFeatures(FontFeature.Create("vert", 0));
        string turned = string.Concat(Enumerable.Repeat("日「", 1000));
        string plain = string.Concat(Enumerable.Repeat("日本", 1000));

        int before = _shaper.VerticalShapes;
        VerticalRuns.Split(turned, 0, turned.Length, TextOrientation.Mixed, _punct, _shaper, TestFont.Japanese, noVert, _parts);
        (int Parts, bool LastSideways, int Shapes) split = (_parts.Count, _parts.Sideways(_parts.Count - 1), _shaper.VerticalShapes - before);
        before = _shaper.VerticalShapes;
        VerticalRuns.Split(plain, 0, plain.Length, TextOrientation.Mixed, _punct, _shaper, TestFont.Japanese, null, _parts);

        Assert.Equal((2000, true, 1), split);
        Assert.Equal((1, false, 0), (_parts.Count, _parts.Sideways(0), _shaper.VerticalShapes - before));
    }

    /// <summary>
    /// A sideways part asks HarfBuzz for vrtr over every cluster before the app's features, so that an app's vrtr overrides it;
    /// an upright part and horizontal text do not ask for it (design §4.16, "整形"; CSS Writing Modes 4 §5.1.1).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font. No test font has vrtr, so the test reads the features the shaper gave HarfBuzz.
    ///
    /// Steps:
    /// - Shape "Ah" sideways, sideways with vrtr off, top to bottom, and from left to right.
    ///
    /// Expected:
    /// - Sideways: vrtr = 1 from cluster 0 to the end, alone; with vrtr off, then vrtr = 0 after it.
    /// - Top to bottom and from left to right: no feature.
    /// </remarks>
    [Fact]
    public void Sideways_AsksForVrtrBeforeTheAppsFeatures()
    {
        var own = new FontFeatures(FontFeature.Create("vrtr", 0));

        _ = Sideways("Ah");
        string sideways = Read(_shaper.LastFeatures);
        _ = Sideways("Ah", own);
        string overridden = Read(_shaper.LastFeatures);
        _ = _shaper.ShapeVertical(_punct, "Ah", 0, 2, TestFont.Japanese);
        int upright = _shaper.LastFeatures.Length;
        _ = _shaper.ShapeRange(_punct, "Ah", 0, 2, TestFont.Japanese);
        int horizontal = _shaper.LastFeatures.Length;

        Assert.Equal(("vrtr 1 0 end", "vrtr 1 0 end, vrtr 0 0 end"), (sideways, overridden));
        Assert.Equal((0, 0), (upright, horizontal));
    }

    private ShapedGlyph[] Sideways(string text, FontFeatures? features = null) =>
        _shaper
            .ShapeInLine(
                _punct,
                RunOrientation.Sideways,
                text,
                0,
                text.Length,
                TestFont.Japanese,
                features,
                script: 0,
                halt: default,
                rightToLeft: false
            )
            .ToArray();

    // The features as "tag value start end", the tag as its four letters and the end of every cluster as "end".
    private static string Read(ReadOnlySpan<Interop.HarfBuzz.Feature> features)
    {
        var read = new List<string>();
        foreach (Interop.HarfBuzz.Feature feature in features)
        {
            string tag = new([
                (char)(feature.Tag >> 24),
                (char)((feature.Tag >> 16) & 0xFF),
                (char)((feature.Tag >> 8) & 0xFF),
                (char)(feature.Tag & 0xFF),
            ]);
            read.Add($"{tag} {feature.Value} {feature.Start} {(feature.End == uint.MaxValue ? "end" : feature.End)}");
        }

        return string.Join(", ", read);
    }

    private string Parts(string text, TextOrientation orientation, FontFeatures? features)
    {
        VerticalRuns.Split(text, 0, text.Length, orientation, _punct, _shaper, TestFont.Japanese, features, _parts);
        var parts = new List<string>();
        for (int i = 0, start = 0; i < _parts.Count; start = _parts.End(i++))
        {
            parts.Add($"{start}-{_parts.End(i)} {(_parts.Sideways(i) ? "side" : "up")}");
        }

        return string.Join(", ", parts);
    }
}
