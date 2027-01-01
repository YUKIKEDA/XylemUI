using XylemUI.Text.LineBreak;

namespace XylemUI.Text.Tests;

// The hard line breaks and the control characters draw nothing and take the font of the text around them (Issue #2079, design
// §4.1, "Line breaking", and §4.5). The bundled font draws its .notdef (glyph 0) as a rectangle 1 em wide and its space is glyph 1
// (fontTools, src/XylemUI.Text/Fonts/README.md), 260 units wide, so a break drawn with the .notdef shows. Its cmap maps none of the
// breaks and no control character.
public sealed class HardBreakTests : IDisposable
{
    private const float Size = 1000;
    private const uint Notdef = 0;
    private const uint BundledSpace = 1;
    private const float BundledSpaceAdvance = 260;

    // The hard line breaks of UAX #14 (LB4, LB5), CR LF as one.
    private static readonly string[] Breaks = ["\n", "\r\n", "\r", "\u000B", "\u000C", "\u0085", "\u2028", "\u2029"];

    // Control characters that are no line break.
    private static readonly string[] Controls = ["\t", "\u0001", "\u001F", "\u007F", "\u009F"];

    private readonly TextShaper _shaper = new();
    private readonly LineBreaker _breaker = new();
    private readonly ShapingResult _shaped = new();
    private readonly LineBreakResult _lines = new();
    private readonly LineLayoutResult _laid = new();

    public void Dispose() => _shaper.Dispose();

    /// <summary>
    /// The glyph of each hard line break is the font's space, which draws nothing, on every line, as wide as the space (the band of
    /// a selected break, PR #2096's comment 8094479391); the line feed of a CR LF takes no width. The other glyphs are as shaped, and
    /// the break's advance hangs past the line's width.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bundled font at 1,000 px, whose .notdef is a rectangle.
    ///
    /// Steps:
    /// - For each hard line break: shape "ab" + break + "cd" + break + "ef" in one run of the bundled font, wrap it at no width
    ///   limit, and lay the lines out.
    ///
    /// Expected:
    /// - Three lines; no laid glyph is the .notdef; each glyph of a break's code unit is glyph 1, the space, 260 wide, and 0 wide
    ///   for the line feed after a carriage return; each line's width is the advances of its two letters, without the break's.
    /// </remarks>
    [Fact]
    public void Lay_HardBreaks_DrawTheSpaceNotTheNotdef()
    {
        Font font = FontFallback.Bundled;
        foreach (string hard in Breaks)
        {
            string text = "ab" + hard + "cd" + hard + "ef";
            _shaped.Shape(text, [new FontRun(font, 0, text.Length, 1)], [new RunStyle(Size, TestFont.Japanese, 0, null)], _shaper, _breaker);
            _shaped.Wrap(float.PositiveInfinity, _shaper, _lines);
            _shaped.Lay(_lines, _shaper, _laid);

            Assert.Equal(3, _laid.Lines.Length);
            foreach (LaidGlyph glyph in _laid.Glyphs)
            {
                Assert.NotEqual(Notdef, glyph.GlyphId);
                Assert.Equal(ShapingResult.IsHardBreak(text[glyph.Cluster]), glyph.GlyphId == BundledSpace);
                if (glyph.GlyphId == BundledSpace)
                {
                    bool pair = text[glyph.Cluster] == '\n' && text[glyph.Cluster - 1] == '\r';
                    Assert.Equal(pair ? 0 : BundledSpaceAdvance, glyph.Advance, 3);
                }
            }

            foreach (LaidLine line in _laid.Lines)
            {
                float letters = 0;
                foreach (LaidGlyph glyph in _laid.Glyphs.Slice(line.GlyphStart, line.GlyphCount))
                {
                    letters += ShapingResult.IsHardBreak(text[glyph.Cluster]) ? 0 : glyph.Advance;
                }

                Assert.Equal(letters, line.Width, 3);
            }
        }
    }

    /// <summary>
    /// A control character in a line, a tab among them, draws the font's space and is as wide as it, until tabs go to tab stops
    /// (Issue #2097); the line's width takes it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The bundled font at 1,000 px.
    ///
    /// Steps:
    /// - For a tab, U+0001, U+001F, U+007F, and U+009F: shape "ab" + c + "cd" in one run of the bundled font, wrap it at no width
    ///   limit, and lay it out.
    ///
    /// Expected:
    /// - One line; no laid glyph is the .notdef; the glyph of c is glyph 1, the space, 260 wide; the line is as wide as its five
    ///   glyphs, c's included.
    /// </remarks>
    [Fact]
    public void Lay_ControlCharacters_DrawTheSpaceAndTakeItsWidth()
    {
        Font font = FontFallback.Bundled;
        foreach (string c in Controls)
        {
            string text = "ab" + c + "cd";
            _shaped.Shape(text, [new FontRun(font, 0, text.Length, 1)], [new RunStyle(Size, TestFont.Japanese, 0, null)], _shaper, _breaker);
            _shaped.Wrap(float.PositiveInfinity, _shaper, _lines);
            _shaped.Lay(_lines, _shaper, _laid);

            Assert.Single(_laid.Lines.ToArray());
            float all = 0;
            foreach (LaidGlyph glyph in _laid.Glyphs)
            {
                Assert.NotEqual(Notdef, glyph.GlyphId);
                if (glyph.Cluster == 2)
                {
                    Assert.Equal((BundledSpace, BundledSpaceAdvance), (glyph.GlyphId, glyph.Advance));
                }

                all += glyph.Advance;
            }

            Assert.Equal(all, _laid.Lines[0].Width, 3);
        }
    }

    /// <summary>
    /// A combining mark after a tab, which HarfBuzz merges into the tab's cluster, draws nothing either, and the cluster is one space
    /// wide: its first glyph takes the space's advance, the others none.
    /// </summary>
    /// <remarks>
    /// Steps:
    /// - Shape "a\t\u0301b" in one run of the bundled font at 1,000 px, wrap it at no width limit, and lay it out.
    ///
    /// Expected:
    /// - Two glyphs of cluster 1, both the space; the first 260 wide, the second 0.
    /// </remarks>
    [Fact]
    public void Lay_MarkMergedIntoATab_TakesNoSecondSpace()
    {
        const string text = "a\t\u0301b";
        _shaped.Shape(
            text,
            [new FontRun(FontFallback.Bundled, 0, text.Length, 1)],
            [new RunStyle(Size, TestFont.Japanese, 0, null)],
            _shaper,
            _breaker
        );
        _shaped.Wrap(float.PositiveInfinity, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);

        LaidGlyph[] tab = [.. _laid.Glyphs.ToArray().Where(static g => g.Cluster == 1)];
        Assert.Equal([(BundledSpace, BundledSpaceAdvance), (BundledSpace, 0f)], tab.Select(static g => (g.GlyphId, g.Advance)));
    }

    /// <summary>
    /// A hard line break that HarfBuzz merges with the combining mark after it ends its line inside the cluster, so the line's tail is
    /// shaped again: the break shaped again draws the space too, a space wide.
    /// </summary>
    /// <remarks>
    /// Steps:
    /// - For each hard line break of one character c, shape "ab" + c + "\u0301c" in one run of the bundled font at 1,000 px, wrap
    ///   it at no width limit, and lay it out.
    ///
    /// Expected:
    /// - The break and the mark are one cluster when shaped, and the first line ends between them, at 3.
    /// - The first line's glyph of cluster 2 is the space, 260 wide.
    /// </remarks>
    [Fact]
    public void Lay_BreakMergedWithAMark_ShapedAgain_DrawsTheSpace()
    {
        bool[] flags = [];
        foreach (string c in Breaks.Where(static b => b.Length == 1))
        {
            string text = "ab" + c + "\u0301c";
            ReadOnlySpan<ShapedGlyph> shaped = _shaper.ShapeRange(
                FontFallback.Bundled,
                text,
                0,
                text.Length,
                TestFont.Japanese,
                null,
                0,
                ref flags,
                0
            );
            Assert.Equal(2, shaped[3].Cluster);
            _shaped.Shape(
                text,
                [new FontRun(FontFallback.Bundled, 0, text.Length, 1)],
                [new RunStyle(Size, TestFont.Japanese, 0, null)],
                _shaper,
                _breaker
            );
            _shaped.Wrap(float.PositiveInfinity, _shaper, _lines);
            _shaped.Lay(_lines, _shaper, _laid);

            Assert.Equal(3, _laid.Lines[0].Span.End);
            LaidGlyph[] line = _laid.Glyphs.Slice(_laid.Lines[0].GlyphStart, _laid.Lines[0].GlyphCount).ToArray();
            Assert.Equal(
                (BundledSpace, BundledSpaceAdvance),
                line.Where(static g => g.Cluster == 2).Select(static g => (g.GlyphId, g.Advance)).Single()
            );
        }
    }

    /// <summary>
    /// A hard line break or a control character takes the font of the run before it in its paragraph, though the provider gives
    /// it no font; at a paragraph's start, the font of the character after it; and a paragraph of them alone takes the font of a
    /// space.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A provider that draws ASCII letters and spaces with one font and kana with another, and gives no font for the rest, so
    ///   that the bundled font would take a break.
    ///
    /// Steps:
    /// - Split "ab" + c + "cd", "あ" + c + "い", c + "ab", c alone, and "ab\n" + c + "\nあ", for each hard line break c, a tab,
    ///   and U+0001.
    ///
    /// Expected:
    /// - "ab" + c + "cd" is one run of the letters' font; "あ" + c + "い" one of the kana font; c + "ab" one of the letters'
    ///   font, or two of it for a c that ends a paragraph, whose paragraph has no script and "ab" Latin's (#2149); c alone one of
    ///   the letters' font, which draws the space; in "ab\n" + c + "\nあ", the empty paragraph c + "\n" takes the space's font,
    ///   not the kana after it: "ab\n" + c + "\n" in the letters' font, "あ" in the kana font. No run is the
    ///   bundled font's.
    /// </remarks>
    [Fact]
    public void Split_ControlCharacters_TakeTheFontAroundThem()
    {
        using Font letters = TestFont.Open();
        using Font kana = TestFont.Open();
        var provider = new KindProvider(letters, kana);
        var runs = new List<FontRun>();
        foreach (string c in Breaks.Append("\t").Append("\u0001"))
        {
            Assert.Equal([(letters, 0, c.Length + 4)], RunsOf(provider, "ab" + c + "cd", runs));
            Assert.Equal([(kana, 0, c.Length + 2)], RunsOf(provider, "あ" + c + "い", runs));
            Assert.Equal(
                c.Contains('\n') ? [(letters, 0, c.Length), (letters, c.Length, 2)] : [(letters, 0, c.Length + 2)],
                RunsOf(provider, c + "ab", runs)
            );
            Assert.Equal([(letters, 0, c.Length)], RunsOf(provider, c, runs));
            Assert.Equal([(letters, 0, c.Length + 4), (kana, c.Length + 4, 1)], RunsOf(provider, "ab\n" + c + "\nあ", runs));
        }
    }

    private static (Font Font, int Start, int Length)[] RunsOf(IFontProvider provider, string text, List<FontRun> runs)
    {
        FontFallback.Split(provider, text, TestFont.Japanese, FontRequest.Default, runs);
        return [.. runs.Select(static run => (run.Font, run.Start, run.Length))];
    }

    // Draws ASCII letters and spaces with one font and kana with another, and has no font for the rest.
    private sealed class KindProvider(Font letters, Font kana) : IFontProvider
    {
        // Its fonts never change.
        public event Action? FontsChanged
        {
            add { }
            remove { }
        }

        public FontMatch ResolveFont(ReadOnlySpan<char> text, int start, TextLanguage language, in FontRequest request)
        {
            int kind = Kind(text[start]);
            int end = start + 1;
            while (end < text.Length && Kind(text[end]) == kind)
            {
                end++;
            }

            return new FontMatch(
                kind switch
                {
                    0 => letters,
                    1 => kana,
                    _ => null,
                },
                end - start,
                1
            );
        }

        public IReadOnlyList<FontFamilyName> FontFamilies(TextLanguage language) => [];

        private static int Kind(char c) =>
            c is ' ' || char.IsAsciiLetter(c) ? 0
            : c is >= 'ぁ' and <= 'ん' ? 1
            : 2;
    }
}
