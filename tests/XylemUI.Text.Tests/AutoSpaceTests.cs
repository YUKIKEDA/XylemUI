using XylemUI.Text.LineBreak;

namespace XylemUI.Text.Tests;

// The space between Japanese and Latin text (row T22, design §4.14, "和文と欧文の間"). The punctuation test font (Fonts/README.md)
// holds 日 and printable ASCII, and is shaped at 1,000 px per em, so the space is 125 px. Each width is compared with the same text
// shaped with the space off, so no advance of the font is assumed.
public sealed class AutoSpaceTests : IDisposable
{
    private const float Size = 1000;
    private const float Space = Size / 8;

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
    /// The space goes where a Han or kana character meets a Latin letter or a digit that is not full width, either way round, and
    /// nowhere else: not beside a space, punctuation, or a symbol, not between two of one side, and not beside full-width letters
    /// or Hangul, which are on neither side (CSS Text 4 §8.4.1). A combining mark takes the class of its base.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The punctuation test font at 1,000 px; the space on, and for the width to compare, off.
    ///
    /// Steps:
    /// - Shape the text both ways, lay each out on one line, and take the difference of the widths.
    ///
    /// Expected:
    /// - 125 px for each place of the case.
    /// </remarks>
    [Theory]
    [InlineData("日A", 1)]
    [InlineData("A日", 1)]
    [InlineData("日1", 1)]
    [InlineData("1日", 1)]
    [InlineData("かA", 1)] // Kana.
    [InlineData("A\u0301日", 1)] // A combining mark after the letter.
    [InlineData("日AB日", 2)]
    [InlineData("日 A", 0)] // A space.
    [InlineData("日.", 0)] // Punctuation.
    [InlineData("(日)", 0)]
    [InlineData("日+A", 0)] // A symbol.
    [InlineData("日日", 0)]
    [InlineData("AB", 0)]
    [InlineData("日Ａ", 0)] // A full-width letter.
    [InlineData("Ａ日", 0)]
    [InlineData("한A", 0)] // Hangul.
    [InlineData("ㄅA", 0)] // Bopomofo, which is not an ideograph.
    public void Pair_SpacesIdeographsAndLatinOnly(string text, int places)
    {
        float off = Width(text, space: false);

        Assert.Equal(off + (places * Space), Width(text, space: true), 0.01f);
    }

    /// <summary>
    /// The space is part of the advance of the last glyph before the place, as Chromium adds it: the glyph after it keeps its own
    /// advance, so the caret, which stops at the clusters' edges, crosses the space in one step. The text is not changed.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日A" at 1,000 px, the space on and off.
    ///
    /// Steps:
    /// - Shape it both ways, lay each out on one line, and read the glyphs' advances and the text.
    ///
    /// Expected:
    /// - 日's advance is 125 px wider, A's is the same, and the text is still "日A".
    /// </remarks>
    [Fact]
    public void Space_IsInTheAdvanceOfTheGlyphBefore()
    {
        _ = Width("日A", space: false);
        LaidGlyph[] off = _laid.Glyphs.ToArray();

        _ = Width("日A", space: true);
        LaidGlyph[] on = _laid.Glyphs.ToArray();

        Assert.Equal(off[0].Advance + Space, on[0].Advance, 0.01f);
        Assert.Equal(off[1].Advance, on[1].Advance, 0.01f);
        Assert.Equal("日A", _shaped.Text.ToString());
    }

    /// <summary>
    /// A line that ends where the space would be has none, and the line after it starts without one: the width that decides the
    /// break leaves it out, as it does the trailing spaces (design §4.14, Chromium's shaping_line_breaker.cc lines 337 to 344).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日日AB" at 1,000 px with the space on, wrapped as wide as "日日" with the space off.
    ///
    /// Steps:
    /// - Wrap and lay it out.
    ///
    /// Expected:
    /// - Two lines, "日日" and "AB", as wide as the two parts with the space off.
    /// </remarks>
    [Fact]
    public void LineEnd_TakesNoSpace()
    {
        float head = Width("日日", space: false);
        float tail = Width("AB", space: false);

        Shape("日日AB", space: true);
        _shaped.Wrap(head, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);

        Assert.Equal([(0, 2), (2, 4)], _lines.Lines.ToArray().Select(line => (line.Start, line.End)));
        Assert.Equal([head, tail], _laid.Lines.ToArray().Select(line => MathF.Round(line.Width, 2)));
    }

    /// <summary>
    /// A place inside a run takes the space when the run asks for it; a place between two runs when either asks, so that a run of
    /// code, which does not, has the space at its two edges and none inside (design §4.14, "コード").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日A日B日" at 1,000 px in three runs: "日" asking, "A日B" of code not asking, and "日" asking; and the same text in one run
    ///   that does not ask.
    ///
    /// Steps:
    /// - Shape each, lay each out on one line, and take the difference of the widths.
    ///
    /// Expected:
    /// - Two spaces, 250 px: at the code's two edges, none at its two places inside.
    /// </remarks>
    [Fact]
    public void CodeRun_TakesTheSpaceAtItsEdgesOnly()
    {
        const string Text = "日A日B日";
        float off = Width(Text, space: false);

        FontRun[] runs = [new FontRun(_font, 0, 1, 1), new FontRun(_font, 1, 3, 1), new FontRun(_font, 4, 1, 1)];
        RunStyle[] styles =
        [
            new RunStyle(Size, TestFont.Japanese, 0, null, AutoSpace: true),
            new RunStyle(Size, TestFont.Japanese, 0, null, AutoSpace: false),
            new RunStyle(Size, TestFont.Japanese, 0, null, AutoSpace: true),
        ];
        _shaped.Shape(Text, runs, styles, _shaper, _breaker);

        Assert.Equal(off + (2 * Space), OneLine(), 0.01f);
    }

    private void Shape(string text, bool space)
    {
        FontRun[] runs = [new FontRun(_font, 0, text.Length, 1)];
        _shaped.Shape(text, runs, [new RunStyle(Size, TestFont.Japanese, 0, null, AutoSpace: space)], _shaper, _breaker);
    }

    private float Width(string text, bool space)
    {
        Shape(text, space);
        return MathF.Round(OneLine(), 2);
    }

    private float OneLine()
    {
        _shaped.Wrap(float.PositiveInfinity, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);
        return Assert.Single(_laid.Lines.ToArray()).Width;
    }
}
