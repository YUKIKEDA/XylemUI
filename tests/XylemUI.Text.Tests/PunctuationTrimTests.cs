using XylemUI.Text.LineBreak;

namespace XylemUI.Text.Tests;

// The trimming of the spaces of punctuation marks that follow each other and at a line's end (roadmap row T22, design §4.14, "詰める
// 組", "行の頭", and "行の終わり").
// The punctuation test font (Fonts/README.md, "Punctuation test font") is shaped at 1,000 px per em, so a font unit is a pixel. The
// expected widths come from its hmtx and its GPOS halt values read with fontTools, not from HarfBuzz: every full-width mark and 日 is
// 1,000 wide; halt takes 500 off an open bracket's left (x placement −500, advance −500), 500 off a close bracket's or a dot's right
// (advance −500), and 250 off each side of the middle dot and the colons; “ and ” are 474. From the glyphs' boxes, the font's dots
// are close marks, its colons middle marks, and its quotes narrow (design §4.14, "字の種類").
public sealed class PunctuationTrimTests : IDisposable
{
    private const float Size = 1000;
    private const int Full = 1000;
    private const int Half = 500;
    private const int Quote = 474;

    private static readonly byte[] Bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "XylemUITestPunct.ttf"));

    private readonly Font _font = new(Bytes);
    private readonly TextShaper _shaper = new();
    private readonly LineBreaker _breaker = new();
    private readonly ShapingResult _shaped = new();
    private readonly LineBreakResult _lines = new();
    private readonly LineLayoutResult _laid = new();

    public void Dispose()
    {
        _shaper.Dispose();
        _font.Dispose();
    }

    /// <summary>
    /// Each pair of design §4.14's list trims one half space, and the pairs outside it trim none: an open mark after an open, a
    /// middle, a close, or a narrow open loses its left half; a close mark before a close, a middle, or a narrow close loses its
    /// right half (Chromium's ShouldKern and ShouldKernLast, han_kerning.h lines 164 to 174).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font at 1,000 px, the spacing of punctuation on.
    ///
    /// Steps:
    /// - Shape the text, lay it out on one line, and read the line's width.
    ///
    /// Expected:
    /// - The width of the case.
    /// </remarks>
    [Theory]
    [InlineData("」「", Full + Half)] // An open after a close.
    [InlineData("「「", Full + Half)] // An open after an open.
    [InlineData("・「", Full + Half)] // An open after a middle mark.
    [InlineData("“「", Quote + Half)] // An open after a narrow open.
    [InlineData("。」", Half + Full)] // A close (a dot of this font) before a close.
    [InlineData("」・", Half + Full)] // A close before a middle mark.
    [InlineData("」：", Half + Full)] // A close before a colon, a middle mark of this font.
    [InlineData("」”", Half + Quote)] // A close before a narrow close.
    [InlineData("、、", Half + Full)] // A dot before a dot.
    [InlineData("」（」", Full + Half + Full)] // Design §4.14's example: （ after 」 loses its left half.
    [InlineData("「」", Full + Full)] // A close after an open: no pair.
    [InlineData("「日", Full + Full)]
    [InlineData("日「", Full + Full)]
    [InlineData("」日", Full + Full)]
    [InlineData("日」", Full + Full)]
    [InlineData("・・", Full + Full)] // Two middle marks: no pair.
    [InlineData("”「", Quote + Full)] // An open after a narrow close: no pair.
    public void Pair_TrimsTheHalfSpaceOfTheListedPairsOnly(string text, int width)
    {
        Shape(text, trim: true);

        Assert.Equal(width, OneLine(), 0.01f);
    }

    /// <summary>
    /// A text whose spacing of punctuation is off keeps every advance of the font.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font at 1,000 px, the spacing of punctuation off.
    ///
    /// Steps:
    /// - Shape "」（」" and "。」", and lay each out on one line.
    ///
    /// Expected:
    /// - 3,000 and 2,000 px: no mark is trimmed.
    /// </remarks>
    [Fact]
    public void SpacingOff_KeepsTheFontsAdvances()
    {
        Shape("」（」", trim: false);
        Assert.Equal(3 * Full, OneLine(), 0.01f);

        Shape("。」", trim: false);
        Assert.Equal(2 * Full, OneLine(), 0.01f);
    }

    /// <summary>
    /// A font without halt trims nothing (design §4.14, "halt を持たない書体"): the test font of the other tests has no halt.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - XylemUITestSans.ttf, which has no halt and no glyph of the marks, at 1,000 px; the spacing of punctuation on and off.
    ///
    /// Steps:
    /// - Shape "」（」" both ways and lay each out on one line.
    ///
    /// Expected:
    /// - The same width both ways.
    /// </remarks>
    [Fact]
    public void FontWithoutHalt_TrimsNothing()
    {
        using Font plain = TestFont.Open();
        Shape("」（」", trim: false, plain);
        float off = OneLine();

        Shape("」（」", trim: true, plain);

        Assert.Equal(off, OneLine());
    }

    /// <summary>
    /// A run where the app set a feature that changes the advances of the marks (palt) is not trimmed: the app's features win
    /// (design §4.14, han_kerning.cc lines 24 to 36).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font at 1,000 px with the feature palt on.
    ///
    /// Steps:
    /// - Shape "」（」" with the spacing of punctuation off, then on, and lay each out on one line.
    ///
    /// Expected:
    /// - The same width both ways, which is not the trimmed width without palt (2,500 px).
    /// </remarks>
    [Fact]
    public void AppSetsPalt_TheMarksAreNotTrimmed()
    {
        var palt = new FontFeatures(FontFeature.Create("palt"));
        Shape("」（」", trim: false, features: palt);
        float off = OneLine();

        Shape("」（」", trim: true, features: palt);

        Assert.Equal(off, OneLine());
        Assert.NotEqual(Full + Half + Full, off, 0.01f);
    }

    /// <summary>
    /// An open bracket at the start of a line keeps its full width (design §4.14, "行の頭"): a line that breaks between the pair
    /// shapes the bracket again without the mark before it, which stays trimmed only on one line.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日」「日" in the punctuation test font at 1,000 px, the spacing of punctuation on.
    ///
    /// Steps:
    /// - Lay it out at 10,000 px, then at 2,000 px.
    ///
    /// Expected:
    /// - One line of 3,500 px (「 trimmed after 」). Two lines, [0, 2) and [2, 4), both 2,000 px: 「 at the start of the second is
    ///   full width, and no line is cut in an emergency.
    /// </remarks>
    [Fact]
    public void OpenAtTheLineStart_KeepsItsFullWidth()
    {
        Shape("日」「日", trim: true);
        Assert.Equal((3 * Full) + Half, OneLine(), 0.01f);

        _shaped.Wrap(2 * Full, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);
        LaidLine[] lines = _laid.Lines.ToArray();

        Assert.Equal([(0, 2, false), (2, 4, false)], lines.Select(l => (l.Span.Start, l.Span.End, l.Span.Emergency)));
        Assert.Equal([2 * Full, 2 * Full], lines.Select(l => l.Width));
    }

    /// <summary>
    /// The content widths of a text with a trimmed pair are the widths its pieces and lines are laid out at (design §4.14, "行の端の
    /// 整形し直しとの関係"; Issue #2019): the piece that starts with the trimmed bracket counts it at full width, as a line that
    /// starts there lays it out; the whole line counts it trimmed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日」「日" in the punctuation test font at 1,000 px, the spacing of punctuation on.
    ///
    /// Steps:
    /// - Read the content widths, and lay the text out at the least.
    ///
    /// Expected:
    /// - The least 2,000 px ("「日" with 「 full width), the most 3,500 px. At the least, no line is wider than it, and none is cut in
    ///   an emergency.
    /// </remarks>
    [Fact]
    public void IntrinsicWidths_WithATrimmedPair_AreTheWidthsTheLinesAreLaidOutAt()
    {
        Shape("日」「日", trim: true);

        (float min, float max) = _shaped.IntrinsicWidths(_shaper);
        _shaped.Wrap(min, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);
        LaidLine[] lines = _laid.Lines.ToArray();

        Assert.Equal(2 * Full, min, 0.01f);
        Assert.Equal((3 * Full) + Half, max, 0.01f);
        Assert.All(lines, line => Assert.True(line.Width <= min + ShapingResult.Tolerance && !line.Span.Emergency));
    }

    /// <summary>
    /// A text whose marks never stand next to each other pays nothing for the trimming (design §4.14, "費用"): no run or line end
    /// walks the classes, so the shaper gets no halt range, and the widths are the font's. A text with a pair walks.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font at 1,000 px, the spacing of punctuation on.
    ///
    /// Steps:
    /// - Shape the text, lay it out on one line and at 2,000 px, and read the walks of the thread during it; lay it out with the spacing
    ///   off.
    ///
    /// Expected:
    /// - No walk, and the width of the line the same as with the spacing off.
    /// </remarks>
    [Theory]
    [InlineData("日本語、テキスト。")]
    [InlineData("「日本語」と東京。")]
    [InlineData("日・日：日")]
    [InlineData("・・")] // Two middle marks never pair.
    public void MarksNeverNextToEachOther_WalkNoClassAndPassNoHalt(string text)
    {
        Shape(text, trim: false);
        float full = OneLine();
        int walks = ShapingResult.PunctuationWalks;
        Shape(text, trim: true);
        float width = OneLine();
        _shaped.Wrap(2 * Full, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);

        Assert.Equal(walks, ShapingResult.PunctuationWalks);
        Assert.Equal(full, width, 0.01f);
    }

    /// <summary>
    /// The contrast of <see cref="MarksNeverNextToEachOther_WalkNoClassAndPassNoHalt"/>: a text with a pair walks its classes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日」「日" in the punctuation test font at 1,000 px, the spacing of punctuation on.
    ///
    /// Steps:
    /// - Shape the text and read the walks of the thread during it.
    ///
    /// Expected:
    /// - 1 walk, of the one run.
    /// </remarks>
    [Fact]
    public void MarksNextToEachOther_WalkTheClassesAndPassTheirRange()
    {
        int walks = ShapingResult.PunctuationWalks;
        Shape("日」「日", trim: true);

        Assert.Equal(walks + 1, ShapingResult.PunctuationWalks);
    }

    /// <summary>
    /// A pair whose marks are in two runs of one text trims as in one run (design §4.14, "詰める組"): the run of the first mark reads
    /// the second as its neighbor.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日」「日" in the punctuation test font at 1,000 px as two runs, "日」" and "「日", the spacing of punctuation on.
    ///
    /// Steps:
    /// - Shape the text and lay it out on one line.
    ///
    /// Expected:
    /// - 3,500 px: 「 trimmed after 」, as in one run.
    /// </remarks>
    [Fact]
    public void PairAcrossTwoRuns_TrimsAsInOneRun()
    {
        FontRun[] runs = [new FontRun(_font, 0, 2, 1), new FontRun(_font, 2, 2, 1)];
        var style = new RunStyle(Size, TestFont.Japanese, 0, null, true);
        _shaped.Shape("日」「日", runs, [style, style], _shaper, _breaker);

        Assert.Equal((3 * Full) + Half, OneLine(), 0.01f);
    }

    /// <summary>
    /// The full-width space (U+3000) is a middle mark (design §4.14, "字の種類"; Chromium's table): a close mark before it and an open
    /// mark after it trim a half, and two of it trim nothing. The test font has no glyph for it, so the widths are compared with the
    /// spacing off.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font at 1,000 px.
    ///
    /// Steps:
    /// - Lay the text out on one line with the spacing of punctuation on and off.
    ///
    /// Expected:
    /// - The width with the spacing on is the trimmed amount less than with it off.
    /// </remarks>
    [Theory]
    [InlineData("」\u3000", Half)] // A close before a middle mark.
    [InlineData("\u3000「", Half)] // An open after a middle mark.
    [InlineData("、\u3000", Half)] // A dot (a close of this font) before a middle mark.
    [InlineData("\u3000\u3000", 0)] // Two middle marks: no pair.
    [InlineData("日\u3000日", 0)]
    public void FullWidthSpace_IsAMiddleMark(string text, int trimmed)
    {
        Shape(text, trim: false);
        float full = OneLine();
        Shape(text, trim: true);

        Assert.Equal(full - trimmed, OneLine(), 0.01f);
    }

    /// <summary>
    /// A line that does not fit up to its next opportunity ends with its close mark halved when that fits it, and stays on its line
    /// (design §4.14, "行の終わり"; CSS Text 4's allow-end, Chromium's shaping_line_breaker.cc lines 346 to 356).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日日日。日日" in the punctuation test font at 1,000 px, the spacing of punctuation on. The opportunities are before each
    ///   日 after the first and at the end; none is before 。.
    ///
    /// Steps:
    /// - Wrap at 3,500 px and lay out.
    ///
    /// Expected:
    /// - The lines [0, 4), 3,500 px (。 halved), and [4, 6), 2,000 px; neither cut in an emergency.
    /// </remarks>
    [Fact]
    public void LineEnd_HalvesTheCloseMarkThatWouldNotFit()
    {
        Shape("日日日。日日", trim: true);

        LaidLine[] lines = Lines((3 * Full) + Half);

        Assert.Equal([(0, 4, false), (4, 6, false)], lines.Select(l => (l.Span.Start, l.Span.End, l.Span.Emergency)));
        Assert.Equal([(3 * Full) + Half, 2 * Full], lines.Select(l => l.Width));
    }

    /// <summary>
    /// A line that ends at a hard break with a close mark that does not fit is ended with the mark halved, as a wrapped line is:
    /// halving holds at the end of each line (design §4.14, "行の終わり"; CSS Text 4's allow-end).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日日日。\n日日" and "日日日。\r\n日日" in the punctuation test font at 1,000 px, the spacing of punctuation on. The opportunity
    ///   after 。 is after the hard break.
    ///
    /// Steps:
    /// - Wrap each at 3,500 px and lay out.
    ///
    /// Expected:
    /// - The first line ends after the hard break, 3,500 px (。 halved), not cut in an emergency; the second is "日日", 2,000 px.
    /// </remarks>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void LineEnd_BeforeAHardBreak_HalvesTheCloseMarkThatWouldNotFit(string hardBreak)
    {
        Shape("日日日。" + hardBreak + "日日", trim: true);
        int second = 4 + hardBreak.Length;

        LaidLine[] lines = Lines((3 * Full) + Half);

        Assert.Equal([(0, second, false), (second, second + 2, false)], lines.Select(l => (l.Span.Start, l.Span.End, l.Span.Emergency)));
        Assert.Equal([(3 * Full) + Half, 2 * Full], lines.Select(l => l.Width));
    }

    /// <summary>
    /// A line whose close mark fits at full width keeps it full: the line's end is not evened out (design §4.14, "行の終わり").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日日日。日日" in the punctuation test font at 1,000 px, the spacing of punctuation on.
    ///
    /// Steps:
    /// - Wrap at 4,000 px and lay out.
    ///
    /// Expected:
    /// - The lines [0, 4), 4,000 px, and [4, 6), 2,000 px.
    /// </remarks>
    [Fact]
    public void LineEnd_ThatFits_KeepsTheMarkFull()
    {
        Shape("日日日。日日", trim: true);

        LaidLine[] lines = Lines(4 * Full);

        Assert.Equal([(0, 4), (4, 6)], lines.Select(l => (l.Span.Start, l.Span.End)));
        Assert.Equal([4 * Full, 2 * Full], lines.Select(l => l.Width));
    }

    /// <summary>
    /// A close mark is halved at a line's end only before a break opportunity, and only with the spacing of punctuation on (design
    /// §4.14, "行の終わり").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font at 1,000 px. "日日日。ょ日", where the small ょ may not start a line, so no opportunity
    ///   follows 。; and "日日日。日日" with the spacing of punctuation off.
    ///
    /// Steps:
    /// - Wrap each at 3,500 px and lay out.
    ///
    /// Expected:
    /// - Both first lines are [0, 2), 2,000 px: the break before the last 日 that fits, with no mark halved.
    /// </remarks>
    [Fact]
    public void LineEnd_WithNoOpportunityAfterTheMark_OrTheSpacingOff_DoesNotHalve()
    {
        Shape("日日日。ょ日", trim: true);
        LaidLine before = Lines((3 * Full) + Half)[0];
        Shape("日日日。日日", trim: false);
        LaidLine off = Lines((3 * Full) + Half)[0];

        Assert.Equal([(0, 2, 2 * Full), (0, 2, 2 * Full)], new[] { before, off }.Select(l => (l.Span.Start, l.Span.End, l.Width)));
    }

    /// <summary>
    /// The least content width counts a close mark at a piece's end halved, and the text laid out at it keeps every piece whole
    /// with the mark halved; the most counts it full (design §4.14, "行の端の整形し直しとの関係").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日。日日" in the punctuation test font at 1,000 px, the spacing of punctuation on: the pieces "日。", "日", and "日".
    ///
    /// Steps:
    /// - Read the content widths; wrap at the least and lay out.
    ///
    /// Expected:
    /// - The least 1,500 px, the most 4,000 px. The lines [0, 2), 1,500 px, [2, 3), and [3, 4), none cut in an emergency.
    /// </remarks>
    [Fact]
    public void IntrinsicWidths_CountAPiecesLastCloseMarkHalved()
    {
        Shape("日。日日", trim: true);

        (float min, float max) = _shaped.IntrinsicWidths(_shaper);
        LaidLine[] lines = Lines(min);

        Assert.Equal((Full + Half, 4 * Full), (min, max));
        Assert.Equal([(0, 2, false), (2, 3, false), (3, 4, false)], lines.Select(l => (l.Span.Start, l.Span.End, l.Span.Emergency)));
        Assert.Equal(Full + Half, lines[0].Width);
    }

    /// <summary>
    /// The least content width of a piece that ends in a close mark subtracts the saving read for the mark alone, and that is the
    /// width Pass2 lays the piece out at when it shapes the mark again with halt in the line: kerning beside the mark, a trimmed pair
    /// before it, Latin words, and fractional sizes included (design §4.14, "費用").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 400 random texts of one piece in the punctuation test font, at 1,000 px or 13 px, the spacing of punctuation on: an
    ///   optional open bracket, a kana or kanji (some that the font kerns before 。 and 、, such as ト and す) or a Latin word, an
    ///   optional close bracket, and a close mark (。, 、, 」, or ）). Seeded, so a failure repeats.
    ///
    /// Steps:
    /// - Read the least content width; wrap at it and lay out.
    ///
    /// Expected:
    /// - One line, not cut in an emergency, whose laid width is the least content width (to 0.01 px) and less than the text's width
    ///   with the mark full.
    /// </remarks>
    [Fact]
    public void IntrinsicWidths_OfAPieceEndingInACloseMark_AreItsWidthShapedAgainWithHalt()
    {
        string[] opens = [string.Empty, "「", "（"];
        string[] bodies = ["ト", "テ", "キ", "す", "ま", "で", "と", "う", "き", "日", "あ"];
        string[] closes = [string.Empty, "」", "）"];
        string[] marks = ["。", "、", "」", "）"];
        const string Letters = "AVWTYfiklorvy";
        var random = new Random(2020);
        for (int i = 0; i < 400; i++)
        {
            string body =
                random.Next(3) == 0
                    ? new string([.. Enumerable.Range(0, random.Next(1, 9)).Select(_ => Letters[random.Next(Letters.Length)])])
                    : bodies[random.Next(bodies.Length)];
            string text = opens[random.Next(opens.Length)] + body + closes[random.Next(closes.Length)] + marks[random.Next(marks.Length)];
            float size = random.Next(2) == 0 ? Size : 13;
            FontRun[] runs = [new FontRun(_font, 0, text.Length, 1)];
            _shaped.Shape(text, runs, [new RunStyle(size, TestFont.Japanese, 0, null, true)], _shaper, _breaker);

            (float min, float max) = _shaped.IntrinsicWidths(_shaper);
            LaidLine[] lines = Lines(min);

            Assert.True(lines.Length == 1 && !lines[0].Span.Emergency, $"{text} at {size} px: {lines.Length} lines");
            Assert.True(MathF.Abs(lines[0].Width - min) <= 0.01f, $"{text} at {size} px: laid {lines[0].Width}, least {min}");
            Assert.True(min < max, $"{text} at {size} px: least {min}, most {max}");
        }
    }

    /// <summary>
    /// A line ended by a close mark it fits only halved takes the mark as shaped once, less what halt does to the mark alone, when
    /// no shaping again reaches the mark: the glyphs are those of the line shaped again with the mark's halt (design §4.14, "行の終わり",
    /// "費用").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - 400 random texts in the punctuation test font, at 1,000 px or 13 px, the spacing of punctuation on: a kana or kanji (some
    ///   that the font kerns before 。 and 、, such as ト and す) or a Latin word, an optional close bracket (」 or ）, which the mark
    ///   after it trims, so that the mark is unsafe to break before), a close mark (。, 、, 」, or ）), and 日日. Seeded, so a failure
    ///   repeats.
    ///
    /// Steps:
    /// - Shape the first line's text alone with halt on its mark, and on the bracket before it when there is one, and wrap at that
    ///   width; lay out.
    ///
    /// Expected:
    /// - The first line ends after the mark, is not cut in an emergency, and has the glyphs of the line shaped alone with halt: the
    ///   same glyphs, advances, and offsets (to 0.001 px).
    /// </remarks>
    [Fact]
    public void LineEnd_HalvedInPlace_HasTheGlyphsShapedAgainWithHalt()
    {
        string[] bodies = ["ト", "テ", "キ", "す", "ま", "で", "と", "う", "き", "日", "あ"];
        string[] closes = [string.Empty, "」", "）"];
        string[] marks = ["。", "、", "」", "）"];
        const string Letters = "AVWTYfiklorvy";
        var random = new Random(2021);
        for (int i = 0; i < 400; i++)
        {
            string body =
                random.Next(3) == 0
                    ? new string([.. Enumerable.Range(0, random.Next(1, 9)).Select(_ => Letters[random.Next(Letters.Length)])])
                    : bodies[random.Next(bodies.Length)];
            string close = closes[random.Next(closes.Length)];
            string line = body + close + marks[random.Next(marks.Length)];
            string text = line + "日日";
            float size = random.Next(2) == 0 ? Size : 13;
            float scale = size / _font.UnitsPerEm;
            int[] halt = close.Length > 0 ? [line.Length - 2, line.Length - 1] : [line.Length - 1];
            ShapedGlyph[] halted = [.. _shaper.ShapeRange(_font, line, 0, line.Length, TestFont.Japanese, halt: halt)];
            float width = halted.Sum(g => g.XAdvance) * scale;
            FontRun[] runs = [new FontRun(_font, 0, text.Length, 1)];
            _shaped.Shape(text, runs, [new RunStyle(size, TestFont.Japanese, 0, null, true)], _shaper, _breaker);

            LaidLine first = Lines(width)[0];
            LaidGlyph[] glyphs = [.. _laid.Glyphs.Slice(first.GlyphStart, first.GlyphCount)];

            Assert.True(first.Span.End == line.Length && !first.Span.Emergency, $"{text} at {size} px: ends at {first.Span.End}");
            Assert.Equal(halted.Select(g => g.GlyphId), glyphs.Select(g => g.GlyphId));
            for (int g = 0; g < glyphs.Length; g++)
            {
                Assert.True(MathF.Abs(glyphs[g].Advance - (halted[g].XAdvance * scale)) <= 0.001f, $"{text} at {size} px: glyph {g}");
                Assert.True(MathF.Abs(glyphs[g].OffsetX - (halted[g].XOffset * scale)) <= 0.001f, $"{text} at {size} px: glyph {g}");
            }
        }
    }

    private LaidLine[] Lines(float width)
    {
        _shaped.Wrap(width, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);
        return _laid.Lines.ToArray();
    }

    private void Shape(string text, bool trim, Font? font = null, FontFeatures? features = null)
    {
        FontRun[] runs = [new FontRun(font ?? _font, 0, text.Length, 1)];
        _shaped.Shape(text, runs, [new RunStyle(Size, TestFont.Japanese, 0, features, trim)], _shaper, _breaker);
    }

    private float OneLine()
    {
        _shaped.Wrap(float.PositiveInfinity, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);
        return Assert.Single(_laid.Lines.ToArray()).Width;
    }
}
