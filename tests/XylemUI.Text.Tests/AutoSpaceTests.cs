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
    [InlineData("日ﾃｽﾄ", 0)] // Half-width katakana, on neither side.
    [InlineData("ﾃA", 0)]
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

    /// <summary>
    /// The space is 1/8 of the size of the character before the place, not of the one after it (design §4.14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日A" and "A日", each in two runs that ask for the space: the first character at 1,000 px, the second at 2,000 px; and the
    ///   same runs with the space off.
    ///
    /// Steps:
    /// - Shape each, lay each out on one line, and take the difference of the widths.
    ///
    /// Expected:
    /// - 125 px for both: the size before the place is 1,000 px in each.
    /// </remarks>
    [Theory]
    [InlineData("日A")]
    [InlineData("A日")]
    public void Space_IsAnEighthOfTheSizeBefore(string text)
    {
        float off = TwoSizes(text, space: false);

        Assert.Equal(off + Space, TwoSizes(text, space: true), 0.01f);
    }

    /// <summary>
    /// A place next to a run drawn right to left takes no space; nor does an inline object, which is not a character, on either
    /// side (design §4.14, "和文と欧文の間").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "日\u05D0" and "\u05D0日", Hebrew letters, which are Latin letters by their class, each character a font run of its own and
    ///   the Hebrew one at level 1 (from right to left); "日\uFFFCA" and "A\uFFFC日", each character a run of its own, with an
    ///   inline object 300 px wide at 1.
    ///
    /// Steps:
    /// - Shape each with the space on and off, lay each out on one line, and take the difference of the widths.
    ///
    /// Expected:
    /// - No difference.
    /// </remarks>
    [Theory]
    [InlineData("日\u05D0", -1)]
    [InlineData("\u05D0日", -1)]
    [InlineData("日\uFFFCA", 1)]
    [InlineData("A\uFFFC日", 1)]
    public void RightToLeftAndInlineObjects_TakeNoSpace(string text, int placeholder)
    {
        int[] placeholders = placeholder < 0 ? [] : [placeholder];
        float[] widths = placeholder < 0 ? [] : [300f];
        float off = ByCharacter(text, space: false, placeholders, widths);

        Assert.Equal(off, ByCharacter(text, space: true, placeholders, widths), 0.01f);
    }

    /// <summary>
    /// A word too wide for its line is cut at the last cluster that fits, with the width of a line that ends at a place left
    /// without the space, as a line that ends there is laid (design §4.14).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "ABー" at 1,000 px with the space on: a place between B and ー, where UAX #14 gives no break (ー is NS), so the text is
    ///   one word; wrapped as wide as "AB" with the space off.
    ///
    /// Steps:
    /// - Wrap and lay it out.
    ///
    /// Expected:
    /// - Two lines cut in an emergency, "AB" and "ー", the first as wide as "AB" with the space off. With the space counted, the
    ///   cut would come after A.
    /// </remarks>
    [Fact]
    public void EmergencyCut_LeavesTheSpaceOutOfTheWidth()
    {
        float head = Width("AB", space: false);

        Shape("ABー", space: true);
        _shaped.Wrap(head, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);

        Assert.Equal([(0, 2, true), (2, 3, false)], _lines.Lines.ToArray().Select(line => (line.Start, line.End, line.Emergency)));
        Assert.Equal(head, MathF.Round(_laid.Lines[0].Width, 2));
    }

    private float TwoSizes(string text, bool space)
    {
        FontRun[] runs = [new FontRun(_font, 0, 1, 1), new FontRun(_font, 1, 1, 1)];
        RunStyle[] styles =
        [
            new RunStyle(Size, TestFont.Japanese, 0, null, AutoSpace: space),
            new RunStyle(2 * Size, TestFont.Japanese, 0, null, AutoSpace: space),
        ];
        _shaped.Shape(text, runs, styles, _shaper, _breaker);
        return MathF.Round(OneLine(), 2);
    }

    // Each character a font run of its own, at level 1 for a Hebrew one.
    private float ByCharacter(string text, bool space, int[] placeholders, float[] widths)
    {
        var runs = new FontRun[text.Length];
        var styles = new RunStyle[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            runs[i] = new FontRun(_font, i, 1, 1) { Bidi = (byte)(text[i] is >= '\u0590' and <= '\u05FF' ? 1 : 0) };
            styles[i] = new RunStyle(Size, TestFont.Japanese, 0, null, AutoSpace: space);
        }

        _shaped.Shape(text, runs, styles, _shaper, _breaker, placeholders, widths);
        return MathF.Round(OneLine(), 2);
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
