using System.Runtime.CompilerServices;
using XylemUI.Text.Bidi;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.LineBreak;

/// <summary>
/// A text shaped once, run by run of its fonts, with its line break opportunities (design §4.1, "Shaping and line breaking", and
/// "Line breaking and grapheme clusters"; cached while the text does not change, §3.2's <c>ShapedTextCache</c>). It breaks the text
/// into lines at a width (<see cref="Wrap"/>, Pass1), lays the lines out for drawing (<see cref="Lay"/>, Pass2), and gives the
/// text's content widths (<see cref="IntrinsicWidths"/>).
/// </summary>
/// <remarks>
/// The text is shaped once and broken again for each width, as skparagraph, Avalonia's <c>TextRunCache</c>, and GPUI do. The
/// position of every code unit is kept as a running sum of the advances, so the width of any part of the text is one
/// subtraction. Arrays are kept and grow only when a text needs more: a steady state allocates nothing. An instance serves one
/// thread, as the <see cref="TextShaper"/> and the <see cref="LineBreaker"/> it is used with do.
/// </remarks>
internal sealed partial class ShapingResult
{
    private const char SoftHyphen = '\u00AD';

    /// <summary>
    /// How much wider than a width a line may be and still fit it, in logical pixels: Pass1, Pass2, and the emergency cut take it,
    /// and so does a text leaf that compares a width with the text's most content width. Pass1 measures a line as a difference of
    /// running sums of the advances and Pass2 as a sum from the line's start, and a width can come back from a layout less its
    /// padding, which can each differ in the last bit at a fractional size: without it, a text broken at its own most content width
    /// had its widest line cut (PR #293's review), and a padded text leaf at its max-content width wrapped (PR #301's review). A
    /// kerning a break removes is 0.5 px or more at 13 px, so a real overflow is still found. Pass2 takes it twice, so that a line
    /// Pass1 took at the edge of the tolerance is not cut by the last bit Pass2 measures it at.
    /// </summary>
    internal const float Tolerance = 1f / 64;
    private const string Hyphen = "-";

    // Empty until the first text: each array is made at the size its first text needs (design §3.2, "Text leaves", the memory of
    // a leaf), and grows to the larger of the need and twice its size.
    private char[] _text = [];
    private FontRun[] _runs = [];
    private RunStyle[] _styles = [];
    private float[] _scales = [];
    private float[] _hyphens = [];
    private LaidGlyph[] _glyphs = [];
    private bool[] _unsafe = [];
    private int[] _glyphAt = [];
    private float[] _x = [];
    private LineBreakOpportunity[] _breaks = [];

    // The dictionaries' word breaks of the text (LineBreaker.WordBreaks), so that the next Shape, of an edit of the text,
    // cuts again only the runs of Thai, Lao, Khmer, and Burmese that the edit changed (design §4.15).
    private int[] _dictionaryBreaks = [];
    private int _dictionaryBreakCount;
    private int _runCount;

    // The tabs of the text, in order, and the distance between two tab stops (design §4.12, "Tab stops"): the table stays empty
    // for a text without a tab, which then takes none of the tab stops' work.
    private int[] _tabs = [];
    private int _tabCount;
    private float _tabInterval;

    // Whether the line LayLine lays has a tab, found once a line, and how far past the line's start its first glyph is: 0, or for a
    // part of a trimmed line after its ellipsis, the width before the part.
    private bool _lineTabs;
    private float _lineOrigin;

    // The tab whose stop the line took last: a mark that HarfBuzz merges into a tab's cluster is a second glyph of it, which takes
    // no advance (Hidden), and the tab goes to its stop once.
    private int _lineTab;

    // What Width took to the stops last: the line's start, the end of its last tab, the width to there, and the next tab.
    private int _widthStart = -1;
    private int _widthFrom;
    private float _widthX;
    private int _widthTab;

    // The runs of the ellipses after the text's runs (design §4.13, "The ellipsis"): a run of a font and a style the lines of a
    // trimmed text draw U+2026 in, which no character of the text has. Shaping the text again forgets them.
    private int _ellipsisRunCount;
    private int _glyphCount;
    private int _breakCount;

    /// <summary>
    /// Gets the number of code units of the text.
    /// </summary>
    public int Length { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a run or a paragraph of the text runs right to left, so that <see cref="Bidi.TextOrder"/> has
    /// lines to put in the order they are drawn (design §4.2, "組む流れ").
    /// </summary>
    public bool IsBidi { get; private set; }

    /// <summary>
    /// Returns the embedding level of the paragraph that holds a place of the text (design §4.2): 0 left to right, 1 right to left.
    /// The empty line after a last hard line break has that of the paragraph before it.
    /// </summary>
    /// <param name="position">The place, from 0 to the text's length.</param>
    /// <returns>The level.</returns>
    public byte ParagraphLevelAt(int position) => IsBidi ? Runs[RunAt(Math.Min(position, Length - 1))].ParagraphLevel : (byte)0;

    /// <summary>
    /// Gets the font runs the text was shaped with.
    /// </summary>
    public ReadOnlySpan<FontRun> Runs => _runs.AsSpan(0, _runCount);

    /// <summary>
    /// Gets the text shaped last.
    /// </summary>
    public ReadOnlySpan<char> Text => _text.AsSpan(0, Length);

    /// <summary>
    /// Gets the number of glyphs of the text shaped once.
    /// </summary>
    public int GlyphCount => _glyphCount;

    /// <summary>
    /// Gets the number of line break opportunities of the text.
    /// </summary>
    public int BreakCount => _breakCount;

    /// <summary>
    /// Gets what each font run was shaped with besides its font, by the index of <see cref="Runs"/>.
    /// </summary>
    public ReadOnlySpan<RunStyle> Styles => _styles.AsSpan(0, _runCount);

    /// <summary>
    /// Gets the font runs a laid glyph's <see cref="LaidGlyph.Run"/> indexes: those of <see cref="Runs"/>, then those of the
    /// ellipses the trimmed lines drew (design §4.13, "The ellipsis"). The draw stage reads these.
    /// </summary>
    public ReadOnlySpan<FontRun> GlyphRuns => _runs.AsSpan(0, _runCount + _ellipsisRunCount);

    /// <summary>
    /// Gets what each run of <see cref="GlyphRuns"/> is drawn with besides its font.
    /// </summary>
    public ReadOnlySpan<RunStyle> GlyphStyles => _styles.AsSpan(0, _runCount + _ellipsisRunCount);

    /// <summary>
    /// Returns whether a laid glyph is the ellipsis of a trimmed line (design §4.13): its run is one of the ellipses', after the
    /// text's.
    /// </summary>
    /// <param name="glyph">The glyph.</param>
    /// <returns><see langword="true"/> for the ellipsis.</returns>
    public bool IsEllipsis(in LaidGlyph glyph) => glyph.Run >= _runCount;

    /// <summary>
    /// Shapes a text, run by run of its fonts, and finds its line break opportunities.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="runs">Its font runs, from <see cref="FontFallback.Split"/>: in order, covering the text.</param>
    /// <param name="styles">What each run is shaped with besides its font: its size, language, letter spacing, and features.</param>
    /// <param name="shaper">The shaper, of this thread.</param>
    /// <param name="breaker">The line breaker, of this thread.</param>
    /// <param name="placeholders">The positions of the rooms of inline objects (design §4.8), in order: each is a font run of its own
    /// of one code unit, which is not shaped but takes one glyph of <see cref="LaidGlyph.Placeholder"/> as wide as its width.</param>
    /// <param name="widths">The width of each room, in logical pixels.</param>
    /// <param name="tabInterval">The distance between two tab stops, in logical pixels: four times the leaf's font size (design §4.12,
    /// "Tab stops"). 0 keeps each tab a space: as wide as one, and in the line at its end.</param>
    /// <exception cref="ArgumentException">The runs do not cover the text in order, there is not one style for each run, or a room is
    /// not a font run of its own or has no width.</exception>
    public void Shape(
        ReadOnlySpan<char> text,
        ReadOnlySpan<FontRun> runs,
        ReadOnlySpan<RunStyle> styles,
        TextShaper shaper,
        LineBreaker breaker,
        ReadOnlySpan<int> placeholders = default,
        ReadOnlySpan<float> widths = default,
        float tabInterval = 0
    )
    {
        ArgumentNullException.ThrowIfNull(shaper);
        ArgumentNullException.ThrowIfNull(breaker);
        if (styles.Length != runs.Length)
        {
            throw new ArgumentException("A font run has no style, or a style no run.", nameof(styles));
        }

        if (widths.Length != placeholders.Length)
        {
            throw new ArgumentException("A room of an inline object has no width, or a width no room.", nameof(widths));
        }

        // The opportunities are found first, against the text before it is replaced: their walk tells whether the text has a pair
        // of punctuation marks that may be trimmed, and the runs the edit left keep their dictionary breaks.
        ReadOnlySpan<LineBreakOpportunity> breaks = breaker.Find(text, _text.AsSpan(0, Length), _dictionaryBreaks.AsSpan(0, _dictionaryBreakCount));
        ReadOnlySpan<int> dictionaryBreaks = breaker.WordBreaks;
        Ensure(ref _dictionaryBreaks, dictionaryBreaks.Length);
        dictionaryBreaks.CopyTo(_dictionaryBreaks);
        _dictionaryBreakCount = dictionaryBreaks.Length;
        Length = text.Length;
        Ensure(ref _text, text.Length);
        text.CopyTo(_text);
        Ensure(ref _x, text.Length + 1);
        Ensure(ref _glyphAt, text.Length + 1);
        Array.Fill(_glyphAt, -1, 0, text.Length + 1);
        _runCount = 0;
        _ellipsisRunCount = 0;
        _glyphCount = 0;
        IsBidi = false;
        _tabCount = 0;
        _lineTabs = false;
        _tabInterval = tabInterval;

        Ensure(ref _breaks, breaks.Length);
        breaks.CopyTo(_breaks);
        _breakCount = breaks.Length;
        _hasPunctuationPair = breaker.HasPunctuationPair;
        _hasCloseMark = breaker.HasCloseMark;
        _trimUnsafeCount = 0;
        int covered = 0;
        int room = 0;

        // The text is searched once, and its runs only when it has such a character: a search of each run cost a text of 917 runs,
        // one emoji in each word, 2.6 % of its shaping (PR #2096, on an Intel N100).
        bool invisible = HasInvisible(text);
        for (int r = 0; r < runs.Length; r++)
        {
            FontRun run = runs[r];
            if (run.Start != covered || run.Length <= 0)
            {
                throw new ArgumentException("The font runs do not cover the text in order.", nameof(runs));
            }

            covered += run.Length;
            AddRun(run, styles[r]);
            if (room < placeholders.Length && placeholders[room] < covered)
            {
                if (placeholders[room] != run.Start || run.Length != 1)
                {
                    throw new ArgumentException("A room of an inline object is not a font run of its own.", nameof(placeholders));
                }

                // A line may break on either side of the room, and no line end shapes it again: the glyph after it starts a run of
                // its own, which HarfBuzz marks safe to break before (there is nothing before it to shape with), so Pass2 finds a
                // safe position at the room or after it.
                EnsureGlyphs(_glyphCount + 1);
                _unsafe[_glyphCount] = false;
                AddGlyph(new LaidGlyph(LaidGlyph.Placeholder, run.Start, widths[room], 0, 0, r));
                room++;
                continue;
            }

            float scale = _scales[r];
            float spacing = styles[r].LetterSpacing;

            // The shaper writes each glyph's unsafe-to-break flag straight to its place in `_unsafe`, after the glyphs before it.
            ReadOnlySpan<int> halt = TrimmedPunctuation(
                text,
                run.Start,
                run.Start + run.Length,
                0,
                text.Length,
                run.Font,
                styles[r],
                shaper,
                note: true
            );
            ReadOnlySpan<ShapedGlyph> shaped = shaper.ShapeRange(
                run.Font,
                text,
                run.Start,
                run.Length,
                styles[r].Language,
                styles[r].Features,
                run.Script,
                ref _unsafe,
                _glyphCount,
                halt,
                run.IsRightToLeft
            );
            EnsureGlyphs(_glyphCount + shaped.Length);
            int runGlyphs = _glyphCount;
            for (int g = 0; g < shaped.Length; g++)
            {
                ShapedGlyph glyph = shaped[g];
                float spaced = Spacing(text, shaped, g, spacing);
                AddGlyph(
                    new LaidGlyph(
                        glyph.GlyphId,
                        glyph.Cluster,
                        (glyph.XAdvance * scale) + spaced,
                        (glyph.XOffset * scale) + (run.IsRightToLeft ? spaced : 0),
                        glyph.YOffset * scale,
                        r
                    )
                );
            }

            if (invisible && HasInvisible(text.Slice(run.Start, run.Length)))
            {
                HideInvisible(runGlyphs, _glyphCount);
                if (tabInterval > 0)
                {
                    AddTabs(text, run.Start, run.Start + run.Length);
                }
            }
        }

        if (covered != text.Length)
        {
            throw new ArgumentException("The font runs do not cover the text in order.", nameof(runs));
        }

        MarkTrimmedPairs();
        SumAdvances();
    }

    /// <summary>
    /// Gives the rooms of inline objects new widths, without shaping the text again (design §4.8: a child's size changed, its text
    /// did not). Lines broken before are of the old widths.
    /// </summary>
    /// <param name="placeholders">The positions of the rooms, as <see cref="Shape"/> was given them.</param>
    /// <param name="widths">The new width of each room, in logical pixels.</param>
    public void SetPlaceholderWidths(ReadOnlySpan<int> placeholders, ReadOnlySpan<float> widths)
    {
        for (int i = 0; i < placeholders.Length; i++)
        {
            int g = _glyphAt[placeholders[i]];
            _glyphs[g] = _glyphs[g] with { Advance = widths[i] };
        }

        SumAdvances();
    }

    /// <summary>
    /// Breaks the text into lines no wider than a width (Pass1): at each line, the last break opportunity that fits. Spaces and hard
    /// line breaks at a line's end do not count; a soft hyphen counts its hyphen. With no opportunity that fits (a word wider than the
    /// line), the line is cut at the last grapheme cluster boundary that fits, and after one cluster at least. A hard line break
    /// always ends a line, and one at the text's end is followed by a line of no characters.
    /// </summary>
    /// <param name="width">The width, in logical pixels.</param>
    /// <param name="shaper">The shaper, of this thread, for the width of a hyphen.</param>
    /// <param name="result">The lines; reset first.</param>
    public void Wrap(float width, TextShaper shaper, LineBreakResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        result.Reset(width);
        if (_tabCount == 0)
        {
            Wrap<NoTabs>(width, shaper, result);
        }
        else
        {
            Wrap<WithTabs>(width, shaper, result);
        }
    }

    // Wrap, made once for a text without a tab and once for one with tabs, so that the first runs the loop it ran before the tab
    // stops (PR #2097: a test for the tabs in each width made wrapping 6 to 21 % slower for a text without one).
    private void Wrap<T>(float width, TextShaper shaper, LineBreakResult result)
        where T : struct, ITabStops
    {
        int lineStart = 0;
        int lastFit = -1;
        bool lastFitHyphen = false;
        int k = 0;
        while (k < _breakCount)
        {
            LineBreakOpportunity opportunity = _breaks[k];
            bool hyphen = !opportunity.Mandatory && EndsWithSoftHyphen(opportunity.Position);
            float lineWidth = TrimmedWidth<T>(lineStart, opportunity.Position) + (hyphen ? HyphenWidth(opportunity.Position - 1, shaper) : 0);
            if (lineWidth <= width + Tolerance)
            {
                if (opportunity.Mandatory)
                {
                    result.Add(new LineSpan(lineStart, opportunity.Position, false, true, false));
                    lineStart = opportunity.Position;
                    lastFit = -1;
                }
                else
                {
                    lastFit = opportunity.Position;
                    lastFitHyphen = hyphen;
                }

                k++;
                continue;
            }

            // A close mark that ends the line halved fits it, at this opportunity (design §4.14, "行の終わり").
            float saving = hyphen ? 0 : EndSaving(opportunity.Position, shaper);
            if (saving > 0 && lineWidth - saving <= width + Tolerance)
            {
                result.Add(new LineSpan(lineStart, opportunity.Position, false, opportunity.Mandatory, false));
                lineStart = opportunity.Position;
                lastFit = -1;
                k++;
                continue;
            }

            if (lastFit > lineStart)
            {
                result.Add(new LineSpan(lineStart, lastFit, lastFitHyphen, false, false));
                lineStart = lastFit;
                lastFit = -1;
                continue;
            }

            // No opportunity fits: cut at a grapheme cluster boundary. A cut at the opportunity itself (one cluster wider than the
            // line) ends the line there, as the opportunity would.
            int cut = EmergencyCut(lineStart, opportunity.Position, width);
            bool atOpportunity = cut == opportunity.Position;
            result.Add(new LineSpan(lineStart, cut, false, atOpportunity && opportunity.Mandatory, true));
            lineStart = cut;
            lastFit = -1;
            if (atOpportunity)
            {
                k++;
            }
        }

        // The text goes on after its last hard line break, on a line with nothing on it yet (SkParagraph's TextWrapper.cpp lines 476
        // to 500, Avalonia's TextLayout.cs lines 587 to 598).
        if (Length > 0 && IsHardBreak(_text[Length - 1]))
        {
            result.Add(new LineSpan(Length, Length, false, true, false));
        }
    }

    /// <summary>
    /// Lays the lines of a break out for drawing (Pass2): each line takes the glyphs of the text shaped once, except at its ends,
    /// which are shaped again where the break changes the shaping (a glyph the shaper marks unsafe to break before, or a break
    /// inside a cluster), and a soft hyphen it ends at, shaped as a hyphen. A line that this makes wider than the break's width is cut
    /// once at a grapheme cluster boundary, and the text is not broken again (design §4.1, the contract of monotonicity).
    /// </summary>
    /// <param name="lines">The lines, from <see cref="Wrap"/>.</param>
    /// <param name="shaper">The shaper, of this thread.</param>
    /// <param name="result">The laid out lines; reset first.</param>
    public void Lay(LineBreakResult lines, TextShaper shaper, LineLayoutResult result)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(result);

        // Each line takes the glyphs shaped once, and a hyphen at most: enough unless shaping a line's end again makes more glyphs.
        result.Reset(_glyphCount + lines.Lines.Length, lines.Lines.Length);
        foreach (LineSpan line in lines.Lines)
        {
            int start = result.NextGlyph;

            // A line that Pass1 fitted only by halving its last close mark is laid out with the mark halved at once (design §4.14,
            // "行の終わり"): its full width is over the bound of the check below.
            // A text without a close mark tests the one field: the width of each of its lines is not asked again.
            bool halve =
                _hasCloseMark
                && !line.Hyphenated
                && !line.Emergency
                && TrimmedWidth(line.Start, line.End) > lines.Width + (2 * Tolerance)
                && EndMarkAt(line.End, shaper).Saving > 0;
            (float width, float withSpaces) = LayLine(line, shaper, result, halve);

            // Twice the tolerance: Pass1 took the line up to one tolerance over the width, and Pass2's sum can differ from Pass1's
            // in the last bit, so the two bounds do not meet (PR #301's re-review).
            if (width <= lines.Width + (2 * Tolerance) || line.Emergency || line.End - line.Start <= 1)
            {
                result.EndLine(line, start, width, withSpaces);
                continue;
            }

            // A line that Pass2 makes wider than Pass1 at full width is laid out again with its last close mark halved (design
            // §4.14, "行の終わり").
            if (!halve && !line.Hyphenated && EndSaving(line.End, shaper) > 0)
            {
                result.Rewind(start);
                (width, withSpaces) = LayLine(line, shaper, result, halfEnd: true);
                if (width <= lines.Width + (2 * Tolerance))
                {
                    result.EndLine(line, start, width, withSpaces);
                    continue;
                }
            }

            // Wider after Pass2: one emergency cut, each part laid out once more and never cut again.
            int cut = EmergencyCut(line.Start, line.End, lines.Width);
            if (cut >= line.End)
            {
                result.EndLine(line, start, width, withSpaces);
                continue;
            }

            result.Rewind(start);
            var head = new LineSpan(line.Start, cut, false, false, true);
            (width, withSpaces) = LayLine(head, shaper, result);
            result.EndLine(head, start, width, withSpaces);
            var tail = line with { Start = cut };
            start = result.NextGlyph;
            (width, withSpaces) = LayLine(tail, shaper, result);
            result.EndLine(tail, start, width, withSpaces);
        }
    }

    /// <summary>
    /// Widens the wrapped lines just laid out until each fills a width (design §4.12, "Justified text"): the room past a line is
    /// shared equally by the gaps <see cref="LineBreaker.FindGaps"/> gives between two of its glyphs. A line a hard line break or the
    /// text's end ends, one with no gap, and one with no room keep their glyphs. Spaces at a line's start (an indent) and at its end
    /// do not widen, nor do the gaps before a line's last tab.
    /// </summary>
    /// <param name="lines">The lines, from <see cref="Lay"/> and not widened since.</param>
    /// <param name="count">The number of lines to widen, from the first one.</param>
    /// <param name="width">The width to fill, in logical pixels.</param>
    /// <param name="breaker">The line breaker, of this thread.</param>
    public void Justify(LineLayoutResult lines, int count, float width, LineBreaker breaker)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(breaker);
        ReadOnlySpan<bool> gaps = default;
        for (int i = 0; i < count; i++)
        {
            LaidLine line = lines.Lines[i];
            float room = width - line.Width;
            if (line.Span.Mandatory || !(room > 0))
            {
                continue;
            }

            // Found once for the text, and not at all for a text of one line.
            if (gaps.IsEmpty)
            {
                gaps = breaker.FindGaps(_text.AsSpan(0, Length));
            }

            int end = TrimEnd(line.Span.Start, line.Span.End);
            int start = line.Span.Start;
            while (start < end && _text[start] is ' ' or '\u00A0' or '\u3000')
            {
                start++;
            }

            // Only the gaps after the line's last tab widen, so that the columns the tabs line up stay (design §4.12, "Tab stops").
            if (HasTab(start, end))
            {
                int last = FirstTab(end) - 1;
                start = _tabs[last] + 1;
            }

            int widened = 0;
            for (int g = line.GlyphStart; IsGap(lines.Glyphs, gaps, line, g, start, end, out bool widens); g++)
            {
                widened += widens ? 1 : 0;
            }

            if (widened == 0)
            {
                continue;
            }

            float share = room / widened;
            int left = widened;
            for (int g = line.GlyphStart; left > 0; g++)
            {
                _ = IsGap(lines.Glyphs, gaps, line, g, start, end, out bool widens);
                if (widens)
                {
                    // The last gap takes what the rounding of the shares leaves.
                    left--;
                    lines.Widen(g, left == 0 ? room - (share * (widened - 1)) : share, _runs[lines.Glyphs[g].Run].IsRightToLeft);
                }
            }

            lines.FillLine(i, width);
        }
    }

    // Whether a glyph of a line has another after it, and whether the gap between the two widens: they are of two clusters, inside
    // the line's text less the spaces at its ends.
    private static bool IsGap(
        ReadOnlySpan<LaidGlyph> glyphs,
        ReadOnlySpan<bool> gaps,
        in LaidLine line,
        int glyph,
        int start,
        int end,
        out bool widens
    )
    {
        widens = false;
        if (glyph + 1 >= line.GlyphStart + line.GlyphCount)
        {
            return false;
        }

        int next = glyphs[glyph + 1].Cluster;
        widens = next != glyphs[glyph].Cluster && next > start && next < end && gaps[next];
        return true;
    }

    /// <summary>
    /// Returns the content widths of the text: the least, the widest piece between two break opportunities (a soft hyphen counting
    /// its hyphen); the most, the widest line between hard line breaks. Spaces at a piece's or a line's end do not count, as CSS does
    /// not count the spaces that wrap at a line's end. Each width is one that both Pass1 and Pass2 fit, so a text laid out at either
    /// keeps its pieces or its lines whole (Issue #2019).
    /// </summary>
    /// <param name="shaper">The shaper, of this thread, for the width of a hyphen and the ends shaped again.</param>
    /// <returns>The least and the most content width, in logical pixels.</returns>
    public (float Min, float Max) IntrinsicWidths(TextShaper shaper)
    {
        float min = 0;
        float max = 0;
        int piece = 0;
        int line = 0;
        for (int k = 0; k < _breakCount; k++)
        {
            LineBreakOpportunity opportunity = _breaks[k];
            bool hyphen = !opportunity.Mandatory && EndsWithSoftHyphen(opportunity.Position);

            // A close mark at the piece's end counts halved, as a line that does not fit otherwise lays it out (design §4.14,
            // "行の終わり"): less the saving FontPunctuation read for the mark alone. Asked only of a piece wider than the widest so
            // far, which alone can widen it.
            float width = LaidWidth(new LineSpan(piece, opportunity.Position, hyphen, opportunity.Mandatory, false), shaper);
            min = MathF.Max(min, width > min && !hyphen ? width - EndSaving(opportunity.Position, shaper) : width);
            piece = opportunity.Position;
            if (opportunity.Mandatory)
            {
                max = MathF.Max(max, LaidWidth(new LineSpan(line, opportunity.Position, false, true, false), shaper));
                line = opportunity.Position;
            }
        }

        return (min, max);
    }

    /// <summary>
    /// Returns the widest piece between two break opportunities as Pass2 lays it out alone, the lower end of the width a text laid
    /// out at its least content width can measure: where Pass2 lays a piece out narrower than Pass1 measures it, the least content
    /// width is Pass1's (<see cref="IntrinsicWidths"/>) and the laid line is narrower (Issue #2019). For the Debug check of a leaf's
    /// content widths against its measure.
    /// </summary>
    /// <param name="shaper">The shaper, of this thread, for the width of a hyphen and the ends shaped again.</param>
    /// <returns>The width, in logical pixels.</returns>
    internal float LaidPieceWidth(TextShaper shaper)
    {
        float widest = 0;
        int piece = 0;
        for (int k = 0; k < _breakCount; k++)
        {
            LineBreakOpportunity opportunity = _breaks[k];
            bool hyphen = !opportunity.Mandatory && EndsWithSoftHyphen(opportunity.Position);
            var line = new LineSpan(piece, opportunity.Position, hyphen, opportunity.Mandatory, false);
            bool again = line.Hyphenated || (line.Start > 0 && IsUnsafe(line.Start)) || (line.End < Length && IsUnsafe(line.End));
            float width = again ? LayLine(line, shaper, null).Width : TrimmedWidth(line.Start, line.End);
            widest = MathF.Max(widest, width);
            piece = opportunity.Position;
        }

        return widest;
    }

    // The width that both passes fit a line of the span in: Pass1's difference of the running sums (and its soft hyphen), and
    // Pass2's width where it shapes the line's ends again, which loses the kerning across them. A content width of Pass1's alone
    // can be narrower than the line laid out at it, which Lay then cuts inside the piece; one of Pass2's alone can be narrower
    // than Pass1's, which Wrap then cuts (Issue #2019).
    private float LaidWidth(in LineSpan line, TextShaper shaper)
    {
        float width = TrimmedWidth(line.Start, line.End) + (line.Hyphenated ? HyphenWidth(line.End - 1, shaper) : 0);
        bool again = line.Hyphenated || (line.Start > 0 && IsUnsafe(line.Start)) || (line.End < Length && IsUnsafe(line.End));
        return again ? MathF.Max(width, LayLine(line, shaper, null).Width) : width;
    }

    // One line's glyphs: the head and the tail shaped again where needed, the rest as shaped once. Returns its widths; with no
    // result, only measures them. With `halfEnd`, the line's last close mark, before the hard break that ends it if any, is halved:
    // as shaped once, less what halt does to the mark alone, when it is in the part shaped once (halt is a single adjustment of
    // the one glyph, and EndMarkAt takes only a mark of one glyph); shaped again with halt when the head or the tail takes it.
    // A mark unsafe to break before (after a trimmed pair, or kerned to the glyph before it) is halved in place all the same: the
    // line holds what comes before it, so its shaping once is the line's.
    private (float Width, float WithSpaces) LayLine(in LineSpan line, TextShaper shaper, LineLayoutResult? result, bool halfEnd = false) =>
        _tabCount == 0 ? LayLine<NoTabs>(line, shaper, result, halfEnd) : LayLine<WithTabs>(line, shaper, result, halfEnd);

    private (float Width, float WithSpaces) LayLine<T>(in LineSpan line, TextShaper shaper, LineLayoutResult? result, bool halfEnd)
        where T : struct, ITabStops
    {
        int headEnd = line.Start;
        if (line.Start > 0 && IsUnsafe(line.Start))
        {
            headEnd = NextSafe(line.Start, line.End);
        }

        int tailStart = line.End;
        if (line.Hyphenated)
        {
            tailStart = line.End - 1;
        }

        if (line.End < Length && IsUnsafe(line.End))
        {
            tailStart = Math.Min(tailStart, PreviousSafe(line.End, line.Start));
        }

        int haltAt = -1;
        int halvedGlyph = -1;
        EndMark halved = default;
        if (halfEnd)
        {
            halved = EndMarkAt(line.End, shaper);
            if (halved.Mark > line.Start && halved.Mark >= headEnd && halved.Mark < tailStart)
            {
                halvedGlyph = _glyphAt[halved.Mark];
            }
            else
            {
                haltAt = halved.Mark;
                tailStart = Math.Min(tailStart, haltAt > line.Start && IsUnsafe(haltAt) ? PreviousSafe(haltAt, line.Start) : haltAt);
            }
        }

        tailStart = Math.Max(tailStart, headEnd);
        int trimmed = TrimEnd<T>(line.Start, line.End);

        // A text without a tab writes neither: Shape cleared _lineTabs, and _lineTab is read only for a tab. The two writes of
        // each line took lay 1.8 % longer on text without a tab (PR #2234, on the Intel N100).
        if (T.Any)
        {
            _lineTabs = HasTab(line.Start, line.End);
            _lineTab = -1;
        }

        float width = 0;
        float withSpaces = 0;

        // The line's soft hyphen is shaped as a hyphen by the part that reaches the line's end: the tail, or the head when no place
        // in the line is safe to break at.
        int hyphenAt = line.Hyphenated ? line.End - 1 : -1;

        // The head: shaped from the line's start, with no text before it as context.
        if (headEnd > line.Start)
        {
            ShapeAgain(
                line.Start,
                Math.Min(headEnd, tailStart),
                contextStart: line.Start,
                contextEnd: line.End,
                hyphenAt,
                haltAt,
                shaper,
                result,
                trimmed,
                ref width,
                ref withSpaces
            );
        }

        // The middle, as shaped once. A line with a tab tests its glyphs up to its last tab, and lays the rest in the loop of a line
        // without one, which tests nothing more for each glyph.
        int from = Math.Max(headEnd, line.Start);
        int g = FirstGlyphAt(from);

        // The halved mark, when it is in this part, is laid out with the glyphs before it apart, so that a line without one runs the
        // loops below as they were before the mark (design §4.14, "行の終わり").
        if (halvedGlyph >= 0)
        {
            g = AppendHalved<T>(g, halvedGlyph, halved, line.End, result, trimmed, ref width, ref withSpaces);
        }

        if (T.Any && _lineTabs)
        {
            int lastTab = _tabs[FirstTab(line.End) - 1];
            for (; g < _glyphCount && _glyphs[g].Cluster < tailStart && _glyphs[g].Cluster <= lastTab; g++)
            {
                AppendTab(_glyphs[g], result, trimmed, ref width, ref withSpaces);
            }
        }

        for (; g < _glyphCount && _glyphs[g].Cluster < tailStart; g++)
        {
            Append(in _glyphs[g], result, trimmed, ref width, ref withSpaces);
        }

        // The tail: shaped up to the line's end, with no text after it as context.
        if (tailStart < line.End)
        {
            ShapeAgain(
                tailStart,
                line.End,
                contextStart: line.Start,
                contextEnd: line.End,
                hyphenAt,
                haltAt,
                shaper,
                result,
                trimmed,
                ref width,
                ref withSpaces
            );
        }

        return (width, withSpaces);
    }

    // The glyphs of a line's middle from `g` up to its halved close mark, and the mark less what halt takes off it. Returns the glyph
    // after the mark. Kept out of LayLine, which a line without a halved mark runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AppendHalved<T>(
        int g,
        int halvedGlyph,
        EndMark halved,
        int lineEnd,
        LineLayoutResult? result,
        int trimmed,
        ref float width,
        ref float withSpaces
    )
        where T : struct, ITabStops
    {
        if (T.Any && _lineTabs)
        {
            int lastTab = _tabs[FirstTab(lineEnd) - 1];
            for (; g < halvedGlyph && _glyphs[g].Cluster <= lastTab; g++)
            {
                AppendTab(_glyphs[g], result, trimmed, ref width, ref withSpaces);
            }
        }

        for (; g < halvedGlyph; g++)
        {
            Append(in _glyphs[g], result, trimmed, ref width, ref withSpaces);
        }

        LaidGlyph glyph = _glyphs[g] with { Advance = _glyphs[g].Advance - halved.Saving, OffsetX = _glyphs[g].OffsetX + halved.Shift };
        Append(in glyph, result, trimmed, ref width, ref withSpaces);
        return g + 1;
    }

    private void ShapeAgain(
        int start,
        int end,
        int contextStart,
        int contextEnd,
        int hyphenAt,
        int haltAt,
        TextShaper shaper,
        LineLayoutResult? result,
        int trimmed,
        ref float width,
        ref float withSpaces
    )
    {
        // A part of one font run at a time: a run's font shapes only its own text.
        for (int position = start; position < end; )
        {
            int run = RunAt(position);
            int runEnd = Math.Min(end, _runs[run].Start + _runs[run].Length);
            int length = contextEnd - contextStart;
            char[] scratch = shaper.Scratch(length);
            _text.AsSpan(contextStart, length).CopyTo(scratch);
            if (hyphenAt >= position && hyphenAt < runEnd)
            {
                scratch[hyphenAt - contextStart] = Hyphen[0];
            }

            float scale = _scales[run];
            RunStyle style = _styles[run];

            // The marks pair with the line's own characters only: a mark at the line's start or end is laid out at full width.
            ReadOnlySpan<int> halt = TrimmedPunctuation(
                scratch.AsSpan(0, length),
                position - contextStart,
                runEnd - contextStart,
                0,
                length,
                _runs[run].Font,
                style,
                shaper,
                note: false,
                haltAt < 0 ? -1 : haltAt - contextStart
            );
            ReadOnlySpan<ShapedGlyph> shaped = shaper.ShapeRange(
                _runs[run].Font,
                scratch.AsSpan(0, length),
                position - contextStart,
                runEnd - position,
                style.Language,
                style.Features,
                _runs[run].Script,
                halt,
                _runs[run].IsRightToLeft
            );
            for (int g = 0; g < shaped.Length; g++)
            {
                ShapedGlyph glyph = shaped[g];
                float spaced = Spacing(scratch, shaped, g, style.LetterSpacing);
                var laid = new LaidGlyph(
                    glyph.GlyphId,
                    glyph.Cluster + contextStart,
                    (glyph.XAdvance * scale) + spaced,
                    (glyph.XOffset * scale) + (_runs[run].IsRightToLeft ? spaced : 0),
                    glyph.YOffset * scale,
                    run
                );
                if (FontFallback.DrawsNothing(_text[laid.Cluster]))
                {
                    laid = Hidden(laid, g == 0 || shaped[g - 1].Cluster != glyph.Cluster);
                }

                if (_lineTabs)
                {
                    AppendTab(laid, result, trimmed, ref width, ref withSpaces);
                }
                else
                {
                    Append(in laid, result, trimmed, ref width, ref withSpaces);
                }
            }

            position = runEnd;
        }
    }

    // The letter spacing goes to the last glyph of each cluster, after its advance, as SkParagraph adds it to each cluster
    // (design §4.8). The glyphs are in the order of the text, so a cluster's glyphs are next to each other. In a run that is drawn
    // right to left the last one is the cluster's leftmost: its offset takes the room too, which leaves it on the cluster's left. A mark
    // of direction shows nothing and takes none.
    private static float Spacing(ReadOnlySpan<char> text, ReadOnlySpan<ShapedGlyph> shaped, int index, float spacing) =>
        spacing != 0
        && (index + 1 == shaped.Length || shaped[index + 1].Cluster != shaped[index].Cluster)
        && !BidiParagraph.IsMark(text[shaped[index].Cluster])
            ? spacing
            : 0;

    // A glyph of a line with a tab, `withSpaces` from the line's start; a tab is taken to its stop from there. A line without a tab
    // calls Append alone, so that it pays nothing for the stops (PR #2097: lay took 50 % longer when every line came here).
    private void AppendTab(LaidGlyph glyph, LineLayoutResult? result, int trimmed, ref float width, ref float withSpaces)
    {
        if (_text[glyph.Cluster] == '\t' && glyph.Cluster != _lineTab)
        {
            _lineTab = glyph.Cluster;
            glyph = glyph with { Advance = TabAdvance(_lineOrigin + withSpaces, glyph.Advance) };
        }

        Append(in glyph, result, trimmed, ref width, ref withSpaces);
    }

    private static void Append(in LaidGlyph glyph, LineLayoutResult? result, int trimmed, ref float width, ref float withSpaces)
    {
        result?.AddGlyph(glyph);
        withSpaces += glyph.Advance;
        if (glyph.Cluster < trimmed)
        {
            width += glyph.Advance;
        }
    }

    // Whether breaking at a position changes the shaping: no glyph starts a cluster there, or the one that does is marked.
    private bool IsUnsafe(int position) => _glyphAt[position] < 0 || _unsafe[_glyphAt[position]];

    // The first position after `position`, before `limit`, where a break would not change the shaping; `limit` when none.
    private int NextSafe(int position, int limit)
    {
        for (int p = position + 1; p < limit; p++)
        {
            if (_glyphAt[p] >= 0 && !_unsafe[_glyphAt[p]])
            {
                return p;
            }
        }

        return limit;
    }

    // The last position before `position`, after `limit`, where a break would not change the shaping; `limit` when none.
    private int PreviousSafe(int position, int limit)
    {
        for (int p = position - 1; p > limit; p--)
        {
            if (_glyphAt[p] >= 0 && !_unsafe[_glyphAt[p]])
            {
                return p;
            }
        }

        return limit;
    }

    private int FirstGlyphAt(int position)
    {
        for (int p = position; p < Length; p++)
        {
            if (_glyphAt[p] >= 0)
            {
                return _glyphAt[p];
            }
        }

        return _glyphCount;
    }

    private float TrimmedWidth(int start, int end) => _tabCount == 0 ? TrimmedWidth<NoTabs>(start, end) : TrimmedWidth<WithTabs>(start, end);

    // A text without a tab takes the difference of the running sums alone, and the trim of before the tab stops. Inlined, as the
    // method it replaces was: NativeAOT called it from Wrap<NoTabs> without the hint, and wrapping took 8 to 13 % longer (PR #2097).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float TrimmedWidth<T>(int start, int end)
        where T : struct, ITabStops => T.Any ? Width(start, TrimSpacesAndTabs(start, end)) : _x[TrimSpaces(start, end)] - _x[start];

    // The width of a line's text from its start: the difference of the running sums, and with tabs, each tab taken to its stop.
    // Wrap asks it for each break opportunity of a line, from the same start and with a later end: the tabs it has taken to their
    // stops are kept (_widthStart to _widthFrom, _widthX wide, the next tab _widthTab), and a call takes only the tabs after them.
    private float Width(int start, int end)
    {
        if (start != _widthStart || end < _widthFrom)
        {
            _widthStart = start;
            _widthFrom = start;
            _widthX = 0;
            _widthTab = FirstTab(start);
        }

        int t = _widthTab;
        float x = _widthX;
        int from = _widthFrom;
        for (; t < _tabCount && _tabs[t] < end; t++)
        {
            int tab = _tabs[t];
            x += _x[tab] - _x[from];
            x += TabAdvance(x, _x[tab + 1] - _x[tab]);
            from = tab + 1;
        }

        (_widthTab, _widthX, _widthFrom) = (t, x, from);
        return x + (_x[end] - _x[from]);
    }

    // The first tab at a position or after it; the count of tabs when none.
    private int FirstTab(int position)
    {
        int found = Array.BinarySearch(_tabs, 0, _tabCount, position);
        return found >= 0 ? found : ~found;
    }

    // Whether a line has a tab: one search of the table, none for a text without a tab.
    private bool HasTab(int start, int end)
    {
        if (_tabCount == 0)
        {
            return false;
        }

        int t = FirstTab(start);
        return t < _tabCount && _tabs[t] < end;
    }

    // The positions of the tabs of a run, which has a character that draws nothing.
    private void AddTabs(ReadOnlySpan<char> text, int start, int end)
    {
        for (int i = text.Slice(start, end - start).IndexOf('\t'); i >= 0; )
        {
            int at = start + i;
            if (_tabCount == _tabs.Length)
            {
                // Grown with the tabs found so far kept: Ensure gives a new array, empty.
                Array.Resize(ref _tabs, Math.Max(4, 2 * _tabCount));
            }

            _tabs[_tabCount++] = at;
            int next = text.Slice(at + 1, end - at - 1).IndexOf('\t');
            i = next < 0 ? -1 : at + 1 + next - start;
        }
    }

    // The advance of a tab whose line's text before it is `x` wide (design §4.12, "Tab stops"): to the first stop past x, or to the
    // one after it when that is less than half a space away. The space is the tab's own glyph before it reaches a stop, the space
    // of its run's font with the letter spacing.
    private float TabAdvance(float x, float space)
    {
        float stop = (MathF.Floor(x / _tabInterval) + 1) * _tabInterval;
        if (stop - x < space / 2)
        {
            stop += _tabInterval;
        }

        return stop - x;
    }

    // The end of a line without the spaces, tabs, and hard line breaks at it, which hang past the line (UAX #14's SP, BK, CR, LF,
    // NL, and the tab; design §4.12, "Tab stops"). A tab hangs when the text has tab stops: shaped with no interval, it is a space's
    // width that stays in the line, as before the stops.
    private int TrimEnd(int start, int end) => _tabCount == 0 ? TrimSpaces(start, end) : TrimSpacesAndTabs(start, end);

    // Inlined for the same reason as TrimmedWidth<T>: LayLine<NoTabs> called it without the hint.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int TrimEnd<T>(int start, int end)
        where T : struct, ITabStops => T.Any ? TrimSpacesAndTabs(start, end) : TrimSpaces(start, end);

    private int TrimSpaces(int start, int end)
    {
        while (
            end > start
            && UnicodeData.LineBreak(UnicodeData.Properties(_text[end - 1]))
                is LineBreakClass.SP
                    or LineBreakClass.BK
                    or LineBreakClass.CR
                    or LineBreakClass.LF
                    or LineBreakClass.NL
        )
        {
            end--;
        }

        return end;
    }

    private int TrimSpacesAndTabs(int start, int end)
    {
        while (
            end > start
            && (
                _text[end - 1] == '\t'
                || UnicodeData.LineBreak(UnicodeData.Properties(_text[end - 1]))
                    is LineBreakClass.SP
                        or LineBreakClass.BK
                        or LineBreakClass.CR
                        or LineBreakClass.LF
                        or LineBreakClass.NL
            )
        )
        {
            end--;
        }

        return end;
    }

    /// <summary>
    /// Whether a text has tab stops, as a type: a method made for each of <see cref="NoTabs"/> and <see cref="WithTabs"/> is compiled
    /// with the branch taken, so that the code of a text without a tab is the code of before the stops.
    /// </summary>
    private interface ITabStops
    {
        /// <summary>
        /// Gets a value indicating whether the text has a tab, whose stops its lines take.
        /// </summary>
        static abstract bool Any { get; }
    }

    /// <summary>
    /// A text without a tab.
    /// </summary>
    private readonly struct NoTabs : ITabStops
    {
        /// <inheritdoc/>
        public static bool Any => false;
    }

    /// <summary>
    /// A text with a tab.
    /// </summary>
    private readonly struct WithTabs : ITabStops
    {
        /// <inheritdoc/>
        public static bool Any => true;
    }

    /// <summary>
    /// Returns whether a character is a hard line break (UAX #14, LB4 and LB5): a text that ends with one has an empty line after it.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <returns><see langword="true"/> for LF, VT, FF, CR, NEL, U+2028, and U+2029.</returns>
    internal static bool IsHardBreak(char character) =>
        UnicodeData.LineBreak(UnicodeData.Properties(character)) is LineBreakClass.BK or LineBreakClass.CR or LineBreakClass.LF or LineBreakClass.NL;

    // Whether a text or a run has a character that draws nothing (FontFallback.DrawsNothing): a control character, U+2028, or U+2029. The three
    // ranges are searched one by one, so that each search is a vectorized compare of a range: a SearchValues of all of them, which
    // mixes ASCII and other characters, read each character of a Japanese text one at a time and made the shaping of the segment
    // scene's Japanese 7 % slower (PR #2096, on an Intel N100).
    private static bool HasInvisible(ReadOnlySpan<char> run) =>
        run.ContainsAnyInRange('\u0000', '\u001F') || run.ContainsAnyInRange('\u007F', '\u009F') || run.ContainsAnyInRange('\u2028', '\u2029');

    // The glyphs of the characters that draw nothing among glyphs just shaped (Issue #2079): HarfBuzz gives such a character the
    // glyph its font maps it to, and the cmap tables of Consolas, Segoe UI, Arial, Yu Gothic, and the bundled font map none of LF,
    // VT, FF, NEL, and the tab, so it was the font's .notdef, a box in most fonts; CR, U+2028, and U+2029 are mapped in some of them
    // only. SkParagraph draws a line without the hard break at its end (TextLine::paint takes trimmedText, src/TextLine.cpp lines
    // 227 to 262 and 1194 to 1200), and WinUI makes the break an end-of-line run with no glyph (ParagraphTextSource.cpp lines 409
    // to 434).
    private void HideInvisible(int from, int to)
    {
        for (int g = from; g < to; g++)
        {
            if (FontFallback.DrawsNothing(_text[_glyphs[g].Cluster]))
            {
                _glyphs[g] = Hidden(_glyphs[g], g == from || _glyphs[g - 1].Cluster != _glyphs[g].Cluster);
            }
        }
    }

    // The glyph of a character that draws nothing: the space of the run's font, which has no outline, as wide as the space with the
    // run's letter spacing, as the joined line of a trimmed text draws a break (LayJoinedPart). The selection of a hard line break
    // shows that width past the line, which does not take it (TrimEnd): the owner chose one space (PR #2096's comment 8094479391).
    // The line feed of a CR LF takes no width, as the pair is one break, and so do the glyphs after the first of a cluster, such as
    // a combining mark HarfBuzz merges into a tab's cluster. A tab is as wide as a space until it goes to tab stops (Issue #2097). A
    // font with no space keeps the shaped glyph; none of the fonts of the OS or the bundled one lacks it.
    private LaidGlyph Hidden(in LaidGlyph glyph, bool first)
    {
        Font font = _runs[glyph.Run].Font;
        if (!font.TryGetGlyph(' ', out uint space))
        {
            return glyph;
        }

        int c = glyph.Cluster;
        bool pair = _text[c] == '\n' && c > 0 && _text[c - 1] == '\r';
        float advance =
            pair || !first ? 0 : (font.NominalAdvance(' ')!.Value * font.UnitsPerEm * _scales[glyph.Run]) + _styles[glyph.Run].LetterSpacing;
        return new LaidGlyph(space, c, advance, 0, 0, glyph.Run);
    }

    private bool EndsWithSoftHyphen(int position) => position > 0 && position < Length && _text[position - 1] == SoftHyphen;

    // The width of a hyphen in the font of the run at `position`, shaped once per run.
    private float HyphenWidth(int position, TextShaper shaper)
    {
        int run = RunAt(position);
        if (float.IsNaN(_hyphens[run]))
        {
            float advance = 0;
            foreach (ShapedGlyph glyph in shaper.ShapeRange(_runs[run].Font, Hyphen, 0, Hyphen.Length, _styles[run].Language, _styles[run].Features))
            {
                advance += glyph.XAdvance;
            }

            _hyphens[run] = advance * _scales[run];
        }

        return _hyphens[run];
    }

    // The last grapheme cluster boundary after `start` and before `limit` whose part fits the width; the first boundary after
    // `start` when none fits, so a line always takes one cluster.
    private int EmergencyCut(int start, int limit, float width)
    {
        ReadOnlySpan<char> text = _text.AsSpan(0, Length);
        int first = Graphemes.NextBoundary(text, start);
        int last = first;
        for (int boundary = first; boundary < limit; )
        {
            if (_x[boundary] - _x[start] > width + Tolerance)
            {
                break;
            }

            last = boundary;
            boundary = Graphemes.NextBoundary(text, boundary);
        }

        return Math.Min(last, limit);
    }

    /// <summary>
    /// Returns the font run that holds a character: a binary search, since a long text has a run or two for each of its lines.
    /// </summary>
    /// <param name="position">The character's index in the text; the text's length gives the last run.</param>
    /// <returns>The run's index in <see cref="Runs"/>; 0 for a text with none.</returns>
    internal int RunAt(int position)
    {
        int low = 0;
        int high = _runCount - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_runs[middle].Start <= position)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    // The advance of each cluster goes to its first code unit; the running sum puts every code unit at the left of the next cluster
    // after it, so the width of a range between clusters is one subtraction.
    private void SumAdvances()
    {
        _widthStart = -1;
        Array.Fill(_x, 0, 0, Length + 1);
        for (int g = 0; g < _glyphCount; g++)
        {
            _x[_glyphs[g].Cluster + 1] += _glyphs[g].Advance;
        }

        for (int i = 1; i <= Length; i++)
        {
            _x[i] += _x[i - 1];
        }
    }

    private void AddRun(in FontRun run, in RunStyle style)
    {
        PutRun(_runCount, run, style);
        _runCount++;
        IsBidi |= run.Bidi != 0;
    }

    // A run at an index of the arrays, which grow to hold it.
    private void PutRun(int index, in FontRun run, in RunStyle style)
    {
        if (index == _runs.Length)
        {
            int size = Math.Max(index + 1, index * 2);
            Array.Resize(ref _runs, size);
            Array.Resize(ref _styles, size);
            Array.Resize(ref _scales, size);
            Array.Resize(ref _hyphens, size);
        }

        _runs[index] = run;
        _styles[index] = style;
        _scales[index] = style.Size * run.Scale / run.Font.UnitsPerEm;
        _hyphens[index] = float.NaN;
    }

    // The glyph's flag in `_unsafe` is written before: by the shaper, or false for the room of an inline object.
    private void AddGlyph(in LaidGlyph glyph)
    {
        if (_glyphAt[glyph.Cluster] < 0)
        {
            _glyphAt[glyph.Cluster] = _glyphCount;
        }

        _glyphs[_glyphCount] = glyph;
        _glyphCount++;
    }

    // Makes room for `count` glyphs before a run's glyphs are added, so a text of one run gets arrays of its size. The shaper grows
    // `_unsafe` itself for the glyphs it writes the flags of, so each array grows on its own.
    private void EnsureGlyphs(int count)
    {
        if (_glyphs.Length < count)
        {
            Array.Resize(ref _glyphs, Math.Max(count, _glyphs.Length * 2));
        }

        if (_unsafe.Length < count)
        {
            Array.Resize(ref _unsafe, Math.Max(count, _unsafe.Length * 2));
        }
    }

    private static void Ensure<T>(ref T[] array, int length)
    {
        if (array.Length < length)
        {
            array = new T[Math.Max(length, array.Length * 2)];
        }
    }
}
