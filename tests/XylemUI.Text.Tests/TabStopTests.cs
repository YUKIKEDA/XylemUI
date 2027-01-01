using XylemUI.Text.LineBreak;

namespace XylemUI.Text.Tests;

// The tab stops of ordinary text (Issue #2097, design §4.12, "Tab stops"): a tab takes the text after it to the first stop past the
// line's width before it, or to the one after that when the first is less than half a space away. The bundled font at 100 px, whose
// space is 26 wide.
public sealed class TabStopTests : IDisposable
{
    private const float Size = 100;
    private const float Space = 26;

    private readonly TextShaper _shaper = new();
    private readonly LineBreaker _breaker = new();
    private readonly ShapingResult _shaped = new();
    private readonly LineBreakResult _lines = new();
    private readonly LineLayoutResult _laid = new();
    private readonly Font _font = FontFallback.Bundled;

    public void Dispose() => _shaper.Dispose();

    /// <summary>
    /// The text after a tab starts at the first stop past the width before it; a tab right on a stop goes to the next one, a whole
    /// interval.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The interval 400, and the interval the advance of "ab", on whose end the tab then sits.
    ///
    /// Steps:
    /// - Lay out "a\tb" at the interval 400, and "ab\tc" at the advance of "ab".
    ///
    /// Expected:
    /// - "b" starts at 400, so the tab is 400 less a's advance wide. "c" starts at twice the interval, the tab one interval wide.
    /// </remarks>
    [Fact]
    public void Lay_Tab_GoesToTheNextStop()
    {
        float a = Advance("a");
        Lay("a\tb", 400, float.PositiveInfinity);
        Assert.Equal(400 - a, TabGlyph().Advance, 3);
        Assert.Equal(400, StartOf(2), 3);

        float ab = Advance("ab");
        Lay("ab\tc", ab, float.PositiveInfinity);
        Assert.Equal(ab, TabGlyph().Advance, 3);
        Assert.Equal(2 * ab, StartOf(3), 3);
    }

    /// <summary>
    /// A stop less than half a space past the text before the tab is passed over: just under half a space away, the tab goes to the
    /// stop after it; just over, to the first.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The interval a's advance plus half a space (13), less 0.01 and plus 0.01.
    ///
    /// Steps:
    /// - Lay out "a\tb" at each interval.
    ///
    /// Expected:
    /// - Under: the tab is twice the interval less a's advance wide. Over: the interval less a's advance, 13.01.
    /// </remarks>
    [Fact]
    public void Lay_StopCloserThanHalfASpace_IsPassedOver()
    {
        float a = Advance("a");
        float under = a + (Space / 2) - 0.01f;
        Lay("a\tb", under, float.PositiveInfinity);
        Assert.Equal((2 * under) - a, TabGlyph().Advance, 3);

        float over = a + (Space / 2) + 0.01f;
        Lay("a\tb", over, float.PositiveInfinity);
        Assert.Equal(over - a, TabGlyph().Advance, 3);
    }

    /// <summary>
    /// Each of many tabs goes to its own stop: the table of tabs keeps them all as it grows.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Nine "a", a tab between each two, at the interval 400: more tabs than the table first holds, twice over.
    ///
    /// Steps:
    /// - Lay out on one line.
    ///
    /// Expected:
    /// - The k-th "a" after a tab starts at k times 400 (PR #2234: a table that grew lost each tab but the last it was grown for,
    ///   and a line took its lost tabs as spaces).
    /// </remarks>
    [Fact]
    public void Lay_ManyTabs_EachGoesToItsStop()
    {
        Lay(string.Join('\t', Enumerable.Repeat("a", 9)), 400, float.PositiveInfinity);
        for (int k = 1; k < 9; k++)
        {
            Assert.Equal(400 * k, StartOf(2 * k), 3);
        }
    }

    /// <summary>
    /// A wrapped line counts its stops from its own start, in the break and in the layout alike.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "aaa\tb aaa\tb" at the interval 400, wrapped at 600: each half is 400 plus b's advance wide from its line's start.
    ///
    /// Steps:
    /// - Wrap and lay out.
    ///
    /// Expected:
    /// - Two lines, [0, 6) and [6, 11); on each, the b after the tab starts at 400 from the line's start; the second line is 400
    ///   plus b's advance wide.
    /// </remarks>
    [Fact]
    public void Lay_WrappedLine_CountsFromItsStart()
    {
        float b = Advance("b");
        Lay("aaa\tb aaa\tb", 400, 600);

        Assert.Equal([(0, 6), (6, 11)], _laid.Lines.ToArray().Select(l => (l.Span.Start, l.Span.End)));
        Assert.Equal(400, StartOf(4), 3);
        Assert.Equal(400, StartOf(10), 3);
        Assert.Equal(400 + b, _laid.Lines[1].Width, 3);
    }

    /// <summary>
    /// A tab at a line's end hangs past the line, as a space there does: the line's width does not take it.
    /// </summary>
    /// <remarks>
    /// Steps:
    /// - Lay out "ab\t" and "ab\t " at the interval 400.
    ///
    /// Expected:
    /// - Each line is as wide as "ab".
    /// </remarks>
    [Fact]
    public void Lay_TabAtTheLineEnd_Hangs()
    {
        float ab = Advance("ab");
        foreach (string text in new[] { "ab\t", "ab\t " })
        {
            Lay(text, 400, float.PositiveInfinity);
            Assert.Equal(ab, _laid.Lines[0].Width, 3);
        }
    }

    /// <summary>
    /// With no interval, a tab stays a space wide.
    /// </summary>
    /// <remarks>
    /// Steps:
    /// - Lay out "a\tb" with the interval 0.
    ///
    /// Expected:
    /// - The tab is 26 wide, a space.
    /// </remarks>
    [Fact]
    public void Lay_NoInterval_KeepsTheTabASpace()
    {
        Lay("a\tb", 0, float.PositiveInfinity);
        Assert.Equal(Space, TabGlyph().Advance, 3);
    }

    /// <summary>
    /// The content widths take the tabs to their stops: the most is the line's width; the least, the widest piece, a tab at a
    /// piece's end hanging.
    /// </summary>
    /// <remarks>
    /// Steps:
    /// - Shape "a\tbb" at the interval 400.
    ///
    /// Expected:
    /// - The most is 400 plus the advance of "bb"; the least is the advance of "bb", the wider of "a\t" (a, its tab hanging) and
    ///   "bb".
    /// </remarks>
    [Fact]
    public void IntrinsicWidths_TakeTheTabsToTheirStops()
    {
        float bb = Advance("bb");
        Lay("a\tbb", 400, float.PositiveInfinity);

        (float min, float max) = _shaped.IntrinsicWidths(_shaper);

        Assert.Equal(bb, min, 3);
        Assert.Equal(400 + bb, max, 3);
    }

    /// <summary>
    /// A text with no interval keeps each tab a space wide also after a text with stops: nothing of a line of the earlier text is
    /// left for it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The same shaping result lays out "a\t\u0301b aaa\tb" wrapped at 300, first at the interval 400, then with no interval.
    ///
    /// Expected:
    /// - In the second layout, the first glyph of each tab is a space wide (PR #2234: a line of a text without a tab no longer
    ///   writes whether it has one).
    /// </remarks>
    [Fact]
    public void Lay_NoIntervalAfterStops_KeepsTabsASpaceWide()
    {
        const string text = "a\t\u0301b aaa\tb";
        Lay(text, 400, 300);
        Lay(text, 0, 300);

        LaidGlyph[] glyphs = _laid.Glyphs.ToArray();
        foreach (int tab in new[] { 1, 8 })
        {
            Assert.Equal(Space, glyphs.First(g => g.Cluster == tab).Advance, 3);
        }
    }

    /// <summary>
    /// A combining mark that HarfBuzz merges into a tab's cluster takes the tab to its stop once: the cluster's first glyph takes the
    /// stop, the mark's none, and the content width agrees with the laid line.
    /// </summary>
    /// <remarks>
    /// Steps:
    /// - Lay out "a\t\u0301b" at the interval 400; read the content widths.
    ///
    /// Expected:
    /// - The tab's cluster has two glyphs, 400 less a's advance and 0 wide; "b" starts at 400; the most content width is the line's
    ///   width, 400 plus b's advance.
    /// </remarks>
    [Fact]
    public void Lay_MarkMergedIntoATab_GoesToTheStopOnce()
    {
        float a = Advance("a");
        float b = Advance("b");
        Lay("a\t\u0301b", 400, float.PositiveInfinity);

        float[] tab = [.. _laid.Glyphs.ToArray().Where(static g => g.Cluster == 1).Select(static g => g.Advance)];
        Assert.Equal(2, tab.Length);
        Assert.Equal(400 - a, tab[0], 3);
        Assert.Equal(0, tab[1], 3);
        Assert.Equal(400, StartOf(3), 3);
        Assert.Equal(400 + b, _laid.Lines[0].Width, 3);
        Assert.Equal(400 + b, _shaped.IntrinsicWidths(_shaper).Max, 3);
    }

    /// <summary>
    /// A justified line widens only the gaps after its last tab, so that the column the tab lines up stays.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - "a b\tc d xxxxxxxx" at the interval 400, wrapped at 700: the first line is "a b\tc d ", which ends at a wrap.
    ///
    /// Steps:
    /// - Lay out and justify the first line at 700.
    ///
    /// Expected:
    /// - The space between a and b keeps its advance; c still starts at 400; the space between c and d is wider than a space; the
    ///   line is 700 wide.
    /// </remarks>
    [Fact]
    public void Justify_WidensOnlyAfterTheLastTab()
    {
        Lay("a b\tc d xxxxxxxx", 400, 700);
        Assert.Equal((0, 8), (_laid.Lines[0].Span.Start, _laid.Lines[0].Span.End));

        _shaped.Justify(_laid, 1, 700, _breaker);

        Assert.Equal(Space, GlyphOf(1).Advance, 3);
        Assert.Equal(400, StartOf(4), 3);
        Assert.True(GlyphOf(5).Advance > Space + 1);
        Assert.Equal(700, _laid.Lines[0].Width, 3);
    }

    private LaidGlyph GlyphOf(int cluster) => _laid.Glyphs.ToArray().First(g => g.Cluster == cluster);

    private void Lay(string text, float interval, float width)
    {
        _shaped.Shape(
            text,
            [new FontRun(_font, 0, text.Length, 1)],
            [new RunStyle(Size, TestFont.Japanese, 0, null)],
            _shaper,
            _breaker,
            tabInterval: interval
        );
        _shaped.Wrap(width, _shaper, _lines);
        _shaped.Lay(_lines, _shaper, _laid);
    }

    private float Advance(string text)
    {
        Lay(text, 0, float.PositiveInfinity);
        return _laid.Lines[0].Width;
    }

    private LaidGlyph TabGlyph()
    {
        string text = _shaped.Text.ToString();
        return _laid.Glyphs.ToArray().Single(g => text[g.Cluster] == '\t');
    }

    // Where the glyph of a cluster starts, from the start of its line.
    private float StartOf(int cluster)
    {
        foreach (LaidLine line in _laid.Lines)
        {
            float x = 0;
            for (int g = line.GlyphStart; g < line.GlyphStart + line.GlyphCount; g++)
            {
                if (_laid.Glyphs[g].Cluster == cluster)
                {
                    return x;
                }

                x += _laid.Glyphs[g].Advance;
            }
        }

        throw new InvalidOperationException("No glyph of the cluster.");
    }
}
