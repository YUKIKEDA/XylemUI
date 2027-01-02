using XylemUI.RecordTextSwitches.Text;
using XylemUI.Text.Unicode;

namespace XylemUI.Text.LineBreak;

/// <summary>
/// Where a trimmed text loses its graphemes for the ellipsis (design §4.13): at its logical end, its start, or its middle.
/// </summary>
internal enum TrimSide : byte
{
    /// <summary>
    /// The end of the last line shown, after its graphemes that fit.
    /// </summary>
    End,

    /// <summary>
    /// The start of the text, joined into one line.
    /// </summary>
    Start,

    /// <summary>
    /// The middle of the text, joined into one line: two thirds of the room before the ellipsis, the rest after it.
    /// </summary>
    Middle,
}

/// <summary>
/// One glyph a trimmed line draws in place of text (design §4.13): the ellipsis, or the space a hard line break of a joined line
/// takes. Its advance and offsets are in logical pixels.
/// </summary>
/// <param name="Font">The run of the font it is drawn in, at the scale of a fallback.</param>
/// <param name="Style">The size, the language, the spacing, and the features it is drawn with.</param>
/// <param name="GlyphId">The glyph.</param>
/// <param name="Advance">The advance.</param>
/// <param name="OffsetX">The offset to the right.</param>
/// <param name="OffsetY">The offset up.</param>
internal readonly record struct TrimGlyph(FontRun Font, RunStyle Style, uint GlyphId, float Advance, float OffsetX, float OffsetY)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TrimGlyph";
        }

        var text = RecordText.Begin("TrimGlyph");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The glyphs a trimmed line takes from the caller, which shapes each once per style and keeps it (design §4.13, "Cache and cost").
/// </summary>
internal abstract class TrimGlyphs
{
    /// <summary>
    /// Returns the ellipsis (U+2026) in the style of a run of the text: in its font, or in the font the fallback gives when that
    /// font has no glyph for it.
    /// </summary>
    /// <param name="result">The shaped text.</param>
    /// <param name="run">The index of the run, in <see cref="ShapingResult.Runs"/>.</param>
    /// <returns>The glyph.</returns>
    public abstract TrimGlyph Ellipsis(ShapingResult result, int run);

    /// <summary>
    /// Returns the space (U+0020) of a run's font, which a hard line break of a joined line takes the advance of.
    /// </summary>
    /// <param name="result">The shaped text.</param>
    /// <param name="run">The index of the run, in <see cref="ShapingResult.Runs"/>.</param>
    /// <returns>The glyph.</returns>
    public abstract TrimGlyph Space(ShapingResult result, int run);
}

/// <summary>
/// What trimming the lines of a text hid (design §4.13).
/// </summary>
/// <param name="HiddenStart">The first code unit hidden; the text's length when nothing was.</param>
/// <param name="HiddenEnd">The code unit after the last one hidden; the text's length when nothing was.</param>
internal readonly record struct TrimmedText(int HiddenStart, int HiddenEnd)
{
    /// <summary>
    /// Gets a value indicating whether a line was trimmed: an ellipsis was drawn, or nothing for a width narrower than it. A
    /// trimmed line always hides some text, so the range says it, and an entry keeps 8 bytes for the trimming (design §3.2,
    /// "Memory").
    /// </summary>
    public bool Trimmed => HiddenEnd > HiddenStart;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TrimmedText";
        }

        var text = RecordText.Begin("TrimmedText");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <content>
/// The lines of a text cut with an ellipsis (design §4.13, row T17).
/// </content>
internal sealed partial class ShapingResult
{
    /// <summary>
    /// Returns the width of the one line a trimmed text of one line shows when it has all the room it wants (design §4.13, "The
    /// content widths"): for <see cref="TrimSide.End"/>, its first line, with an ellipsis after it when hard line breaks hide more
    /// lines; for the other sides, the whole text joined into one line, each run of hard line breaks a space. It is the text's
    /// min-content and max-content width.
    /// </summary>
    /// <param name="side">Where the text is trimmed.</param>
    /// <param name="glyphs">The ellipsis and the spaces.</param>
    /// <returns>The width, in logical pixels.</returns>
    public float TrimmedLineWidth(TrimSide side, TrimGlyphs glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        if (side != TrimSide.End)
        {
            return Joined(0, TrimEnd(0, Length), glyphs);
        }

        int firstEnd = FirstLineEnd();
        if (firstEnd >= Length)
        {
            return TrimmedWidth(0, firstEnd);
        }

        int kept = BeforeBreaks(0, firstEnd);
        return Width(0, kept) + glyphs.Ellipsis(this, RunAt(kept > 0 ? kept - 1 : 0)).Advance;
    }

    /// <summary>
    /// Breaks the text into the lines a trimmed text shows at a width and lays them out (Pass1 and Pass2, design §4.13): up to
    /// <paramref name="maxLines"/> lines for <see cref="TrimSide.End"/>, the last cut before an ellipsis when it is too wide or
    /// lines are hidden after it; the whole text joined into one line otherwise, cut where <paramref name="side"/> says when it is
    /// too wide. The graphemes kept are whole (UAX #29), and the ellipsis takes the style of the grapheme kept next to it.
    /// </summary>
    /// <param name="side">Where the text is trimmed.</param>
    /// <param name="maxLines">The most lines shown, 1 or more; 1 for <see cref="TrimSide.Start"/> and <see cref="TrimSide.Middle"/>.</param>
    /// <param name="width">The width of the content box; <see cref="float.PositiveInfinity"/> for all the room the text wants.</param>
    /// <param name="shaper">The shaper for the ends of the parts kept.</param>
    /// <param name="glyphs">The ellipsis and the spaces.</param>
    /// <param name="lines">The breaks, the lines shown.</param>
    /// <param name="layout">The lines laid out.</param>
    /// <returns>What was hidden.</returns>
    public TrimmedText LayTrimmed(
        TrimSide side,
        int maxLines,
        float width,
        TextShaper shaper,
        TrimGlyphs glyphs,
        LineBreakResult lines,
        LineLayoutResult layout
    )
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLines, 1);
        return side == TrimSide.End
            ? LayTrimmedEnd(maxLines, width, shaper, glyphs, lines, layout)
            : LayJoined(side, width, shaper, glyphs, lines, layout);
    }

    private TrimmedText LayTrimmedEnd(int maxLines, float width, TextShaper shaper, TrimGlyphs glyphs, LineBreakResult lines, LineLayoutResult layout)
    {
        // One line does not wrap: its hard line breaks alone end lines (design §4.13, "One line").
        // The line of no characters after a final hard line break hides nothing: alone past the limit, it is dropped with no
        // ellipsis (design §4.1, "Wrapping").
        Wrap(maxLines == 1 ? float.PositiveInfinity : width, shaper, lines);
        int count = lines.Lines.Length;
        bool hidden = count > maxLines && !(count == maxLines + 1 && lines.Lines[^1].Start == Length);
        if (count > maxLines)
        {
            lines.Truncate(maxLines);
        }

        ReadOnlySpan<LineSpan> spans = lines.Lines;
        LineSpan last = spans[^1];
        if (!hidden && TrimmedWidth(last.Start, last.End) <= width + Tolerance)
        {
            Lay(lines, shaper, layout);
            return new TrimmedText(Length, Length);
        }

        // The lines before the last are laid out as they broke: Lay's second emergency cut of a line Pass2 made wider would add a
        // line past the limit, and the part over the width is under a glyph's width.
        layout.Reset(_glyphCount + spans.Length + 1, spans.Length);
        for (int i = 0; i < spans.Length - 1; i++)
        {
            int first = layout.NextGlyph;
            (float lineWidth, float withSpaces) = LayLine(spans[i], shaper, layout);
            layout.EndLine(spans[i], first, lineWidth, withSpaces);
        }

        // The line shown last keeps its spaces before the ellipsis, which is no line end (design §4.13, "Spaces"), and not its hard
        // line break.
        int start = last.Start;
        int keepEnd = hidden ? BeforeBreaks(start, last.End) : last.End;
        var shown = last with { Hyphenated = false };
        TrimGlyph ellipsis = default;
        int cut = start;
        int run = -1;
        for (int pass = 0; pass < 3; pass++)
        {
            int next = RunAt(cut > start ? cut - 1 : start);
            if (next == run)
            {
                break;
            }

            run = next;
            ellipsis = glyphs.Ellipsis(this, run);
            cut = LastFit(start, keepEnd, width - ellipsis.Advance, glyphs, joined: false);
        }

        int glyphStart = layout.NextGlyph;
        if (width + Tolerance < ellipsis.Advance)
        {
            layout.EndLine(shown, glyphStart, 0, 0);
            return new TrimmedText(start, Length);
        }

        while (true)
        {
            layout.Rewind(glyphStart);
            float kept = 0;
            if (cut > start)
            {
                (_, kept) = LayLine(new LineSpan(start, cut, false, false, false), shaper, layout);
            }

            if (kept + ellipsis.Advance <= width + (2 * Tolerance) || cut == start)
            {
                AddEllipsis(ellipsis, cut > start ? cut - 1 : start, layout);
                layout.EndLine(shown, glyphStart, kept + ellipsis.Advance, kept + ellipsis.Advance);
                return new TrimmedText(cut, Length);
            }

            cut = Graphemes.PreviousBoundary(_text.AsSpan(0, Length), cut);
        }
    }

    // The whole text as one line, each run of hard line breaks a space (design §4.13, "Start and middle, with hard line breaks"),
    // cut at its start or in its middle when it is wider than the width.
    private TrimmedText LayJoined(TrimSide side, float width, TextShaper shaper, TrimGlyphs glyphs, LineBreakResult lines, LineLayoutResult layout)
    {
        lines.Reset(width);
        var line = new LineSpan(0, Length, false, false, false);
        lines.Set(new ReadOnlySpan<LineSpan>(in line));
        layout.Reset(_glyphCount + 1, 1);
        int end = TrimEnd(0, Length);
        if (Joined(0, end, glyphs) <= width + Tolerance)
        {
            (float lineWidth, float withSpaces) = LayJoinedPart(0, Length, shaper, glyphs, layout);
            layout.EndLine(line, 0, lineWidth, withSpaces);
            return new TrimmedText(Length, Length);
        }

        return side == TrimSide.Start ? LayStart(width, end, shaper, glyphs, line, layout) : LayMiddle(width, end, shaper, glyphs, line, layout);
    }

    // The joined line cut at its start: the ellipsis, then the graphemes at its end that fit.
    private TrimmedText LayStart(float width, int end, TextShaper shaper, TrimGlyphs glyphs, LineSpan line, LineLayoutResult layout)
    {
        TrimGlyph ellipsis = default;
        int cut = end;
        int run = -1;
        for (int pass = 0; pass < 3; pass++)
        {
            int next = RunAt(cut < end ? cut : Math.Max(0, end - 1));
            if (next == run)
            {
                break;
            }

            run = next;
            ellipsis = glyphs.Ellipsis(this, run);
            cut = FirstFit(0, end, width - ellipsis.Advance, glyphs, ellipsis.Advance);
        }

        if (width + Tolerance < ellipsis.Advance)
        {
            layout.EndLine(line, 0, 0, 0);
            return new TrimmedText(0, Length);
        }

        ReadOnlySpan<char> text = _text.AsSpan(0, Length);
        while (true)
        {
            layout.Rewind(0);
            AddEllipsis(ellipsis, cut < end ? cut : Math.Max(0, end - 1), layout);
            float kept = 0;
            float withSpaces = 0;
            if (cut < Length)
            {
                (kept, withSpaces) = LayJoinedPart(cut, Length, shaper, glyphs, layout, ellipsis.Advance);
            }

            if (kept + ellipsis.Advance <= width + (2 * Tolerance) || cut >= end)
            {
                layout.EndLine(line, 0, kept + ellipsis.Advance, withSpaces + ellipsis.Advance);
                return new TrimmedText(0, cut);
            }

            cut = Graphemes.NextBoundary(text, cut);
        }
    }

    // The joined line cut in its middle (design §4.13, "Middle"): of the room B the ellipsis leaves, up to ⌊2B/3⌋ before it, and the
    // rest of B after it, which takes what the part before left.
    private TrimmedText LayMiddle(float width, int end, TextShaper shaper, TrimGlyphs glyphs, LineSpan line, LineLayoutResult layout)
    {
        TrimGlyph ellipsis = default;
        int front = 0;
        int back = end;
        int run = -1;
        for (int pass = 0; pass < 3; pass++)
        {
            int next = RunAt(front > 0 ? front - 1 : 0);
            if (next == run)
            {
                break;
            }

            run = next;
            ellipsis = glyphs.Ellipsis(this, run);
            float room = width - ellipsis.Advance;
            front = LastFit(0, end, MathF.Floor(2 * room / 3), glyphs, joined: true);
            float before = Joined(0, front, glyphs);
            back = FirstFit(front, end, room - before, glyphs, before + ellipsis.Advance);
        }

        if (width + Tolerance < ellipsis.Advance)
        {
            layout.EndLine(line, 0, 0, 0);
            return new TrimmedText(0, Length);
        }

        ReadOnlySpan<char> text = _text.AsSpan(0, Length);
        while (true)
        {
            layout.Rewind(0);
            float before = 0;
            if (front > 0)
            {
                (_, before) = LayJoinedPart(0, front, shaper, glyphs, layout);
            }

            AddEllipsis(ellipsis, front > 0 ? front - 1 : 0, layout);
            float after = 0;
            float withSpaces = 0;
            if (back < Length)
            {
                (after, withSpaces) = LayJoinedPart(back, Length, shaper, glyphs, layout, before + ellipsis.Advance);
            }

            float lineWidth = before + ellipsis.Advance + after;
            if (lineWidth <= width + (2 * Tolerance) || (front == 0 && back >= end))
            {
                layout.EndLine(line, 0, lineWidth, before + ellipsis.Advance + withSpaces);
                return new TrimmedText(front, back);
            }

            // Shaped again at its ends, the line came out wider: a grapheme more goes, from the part after first.
            if (back < end)
            {
                back = Graphemes.NextBoundary(text, back);
            }
            else
            {
                front = Graphemes.PreviousBoundary(text, front);
            }
        }
    }

    // A part of the joined line laid out, its hard line breaks given a space's advance for the first of each run of them and none
    // for the rest; their glyphs become the space, which draws nothing (design §4.13, "How it is drawn"). Its tabs go to the stops
    // of the line it is in, `origin` past the line's start (design §4.12, "Tab stops"). Returns its width without the spaces at its
    // end and with them.
    private (float Width, float WithSpaces) LayJoinedPart(
        int start,
        int end,
        TextShaper shaper,
        TrimGlyphs glyphs,
        LineLayoutResult layout,
        float origin = 0
    )
    {
        int first = layout.NextGlyph;
        _lineOrigin = origin;
        (float width, float withSpaces) = LayLine(new LineSpan(start, end, false, false, false), shaper, layout);
        _lineOrigin = 0;
        if (_breakCount == 0 || !HasHardBreak(start, end))
        {
            return (width, withSpaces);
        }

        int trimmed = TrimEnd(start, end);
        width = 0;
        withSpaces = 0;
        int previousCluster = -1;
        for (int g = first; g < layout.NextGlyph; g++)
        {
            LaidGlyph glyph = layout.GlyphAt(g);
            int cluster = glyph.Cluster;
            if (IsHardBreak(_text[cluster]))
            {
                TrimGlyph space = glyphs.Space(this, glyph.Run);
                bool takes = cluster != previousCluster && (cluster == 0 || !IsHardBreak(_text[cluster - 1]));
                glyph = new LaidGlyph(space.GlyphId, cluster, takes ? space.Advance : 0, 0, 0, glyph.Run);
                layout.SetGlyph(g, glyph);
            }
            else if (_tabCount > 0 && _text[cluster] == '\t' && cluster != previousCluster)
            {
                // A tab after a break whose advance changed goes to its stop again, from the joined line's start.
                glyph = glyph with { Advance = TabAdvance(origin + withSpaces, _x[cluster + 1] - _x[cluster]) };
                layout.SetGlyph(g, glyph);
            }

            previousCluster = cluster;
            withSpaces += glyph.Advance;
            if (cluster < trimmed)
            {
                width += glyph.Advance;
            }
        }

        return (width, withSpaces);
    }

    // The ellipsis after the glyphs laid out so far, in a run of its own after the text's. Its cluster is the grapheme kept next to
    // it, whose range of the look it takes (design §4.13, "The ellipsis").
    private void AddEllipsis(in TrimGlyph ellipsis, int cluster, LineLayoutResult layout)
    {
        int run = EllipsisRun(ellipsis.Font, ellipsis.Style);
        layout.AddGlyph(new LaidGlyph(ellipsis.GlyphId, cluster, ellipsis.Advance, ellipsis.OffsetX, ellipsis.OffsetY, run));
    }

    // The index of the run of an ellipsis's font and style, added after the text's runs the first time.
    private int EllipsisRun(in FontRun font, in RunStyle style)
    {
        for (int r = _runCount; r < _runCount + _ellipsisRunCount; r++)
        {
            if (_runs[r] == font && _styles[r] == style)
            {
                return r;
            }
        }

        int index = _runCount + _ellipsisRunCount;
        PutRun(index, font, style);
        _ellipsisRunCount++;
        return index;
    }

    // The last grapheme boundary from `start` to `limit` whose part from `start` fits the room, by a binary search of the advances
    // shaped once (Avalonia's ShapedBuffer, design §4.13, "How it is measured"); `start` when none does.
    private int LastFit(int start, int limit, float room, TrimGlyphs glyphs, bool joined)
    {
        if (room < 0)
        {
            return start;
        }

        int low = start;
        int high = limit;
        while (low < high)
        {
            int middle = low + ((high - low + 1) / 2);
            float advance = joined ? Joined(start, middle, glyphs) : Width(start, middle);
            if (advance <= room + Tolerance)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        ReadOnlySpan<char> text = _text.AsSpan(0, Length);
        while (low > start && !Graphemes.IsBoundary(text, low))
        {
            low--;
        }

        return low;
    }

    // The first grapheme boundary from `start` to `end` whose part to `end` of the joined line fits the room, the part's tabs taken
    // to the stops of the line it is in, `origin` past the line's start; `end` when none does.
    private int FirstFit(int start, int end, float room, TrimGlyphs glyphs, float origin)
    {
        if (room < 0)
        {
            return end;
        }

        int low = start;
        int high = end;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (Joined(middle, end, glyphs, origin) <= room + Tolerance)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        ReadOnlySpan<char> text = _text.AsSpan(0, Length);
        while (low < end && !Graphemes.IsBoundary(text, low))
        {
            low++;
        }

        return low;
    }

    // The advance of a part of the joined line, `origin` past the line's start: as shaped once, with the first hard line break of
    // each run a space and the rest none, and each tab taken to its stop (design §4.12, "Tab stops").
    private float Joined(int start, int end, TrimGlyphs glyphs, float origin = 0)
    {
        if (_tabCount == 0)
        {
            return JoinedSpaces(start, end, glyphs);
        }

        float x = origin;
        int from = start;
        for (int t = FirstTab(start); t < _tabCount && _tabs[t] < end; t++)
        {
            int tab = _tabs[t];
            x += JoinedSpaces(from, tab, glyphs);
            x += TabAdvance(x, _x[tab + 1] - _x[tab]);
            from = tab + 1;
        }

        return x + JoinedSpaces(from, end, glyphs) - origin;
    }

    // Joined with each tab a space, as shaped once.
    private float JoinedSpaces(int start, int end, TrimGlyphs glyphs)
    {
        float advance = _x[end] - _x[start];
        for (int c = start; c < end; c++)
        {
            if (!IsHardBreak(_text[c]))
            {
                continue;
            }

            advance -= _x[c + 1] - _x[c];
            if (c == 0 || !IsHardBreak(_text[c - 1]))
            {
                advance += glyphs.Space(this, RunAt(c)).Advance;
            }
        }

        return advance;
    }

    private bool HasHardBreak(int start, int end)
    {
        for (int c = start; c < end; c++)
        {
            if (IsHardBreak(_text[c]))
            {
                return true;
            }
        }

        return false;
    }

    // The end of the first line the hard line breaks make; the text's length when it has one line.
    private int FirstLineEnd()
    {
        for (int k = 0; k < _breakCount; k++)
        {
            if (_breaks[k].Mandatory)
            {
                return _breaks[k].Position;
            }
        }

        return Length;
    }

    // The end of a line before the hard line breaks at it, its spaces kept.
    private int BeforeBreaks(int start, int end)
    {
        while (end > start && IsHardBreak(_text[end - 1]))
        {
            end--;
        }

        return end;
    }
}
