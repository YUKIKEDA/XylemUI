using XylemUI.RecordTextSwitches.Core;
using XylemUI.Text.Bidi;
using XylemUI.Text.LineBreak;
using XylemUI.Text.Unicode;

namespace XylemUI;

/// <summary>
/// Which side of a position in the text a caret belongs to where two places on the screen show it (design §4.3): the end of one
/// line or the start of the next.
/// </summary>
internal enum Affinity : byte
{
    /// <summary>
    /// The character before the position: the end of the line it ends.
    /// </summary>
    Upstream,

    /// <summary>
    /// The character after the position: the start of the line it starts.
    /// </summary>
    Downstream,
}

/// <summary>
/// A position in a text and where its caret is drawn (design §4.3).
/// </summary>
/// <param name="TextOffset">The position, in UTF-16 code units.</param>
/// <param name="Affinity">Which side of it the caret belongs to.</param>
/// <param name="Rect">The caret: from the line's top to its bottom, of width 0, from the leaf's content box.</param>
internal readonly record struct CaretPosition(int TextOffset, Affinity Affinity, Rect Rect)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "CaretPosition";
        }

        var text = RecordText.Begin("CaretPosition");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// The text a text leaf laid out, by position (design §4.3, row T12): the line at a height, the caret at a point, the point of a
/// caret, and the cluster under a point, on the lines its last layout committed. A line with a part that runs right to left is walked
/// in the order it is drawn (design §4.2, "キャレット"), each line from its left edge, which the leaf's alignment places (design §4.12). Positions are from the leaf's content
/// box, its border box less its padding and border.
/// </summary>
internal static class TextCaret
{
    /// <summary>
    /// Returns the line at a height: the one whose top and bottom hold it, the first above them all, and the last below.
    /// </summary>
    /// <param name="leaf">The text leaf, laid out.</param>
    /// <param name="y">The height, from the content box's top.</param>
    /// <param name="top">The line's top.</param>
    /// <param name="height">The line's height.</param>
    /// <returns>The line's index; -1 when the leaf has no committed lines.</returns>
    public static int LineAt(TextLeaf leaf, float y, out float top, out float height)
    {
        top = 0;
        height = 0;
        if (Committed(leaf) is not { } layout)
        {
            return -1;
        }

        ReadOnlySpan<LaidLine> lines = layout.Lines;
        for (int i = 0; i < lines.Length; i++)
        {
            (height, _) = LayoutEngine.TextLine(leaf, leaf.Shaped!.Result!, lines[i].Span);
            if (y < top + height || i == lines.Length - 1)
            {
                return i;
            }

            top += height;
        }

        return -1;
    }

    /// <summary>
    /// Returns whether the first line of a text is read from right to left, so that the text starts at the right end of its box.
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <returns><see langword="true"/> when it is; <see langword="false"/> for a leaf with no committed lines.</returns>
    public static bool StartsAtRight(TextLeaf leaf) => Committed(leaf) is { Lines: [{ Span.RightToLeft: true }, ..] };

    /// <summary>
    /// Returns the caret nearest a point of a line: before a cluster when the point is in its left half, after it in its right
    /// half (design §4.3), the line starting at its left edge (design §4.12). Before the line, its start; after it, its end, before
    /// a hard line break that ends it.
    /// </summary>
    /// <param name="leaf">The text leaf, laid out.</param>
    /// <param name="lineIndex">The line, from <see cref="LineAt"/>.</param>
    /// <param name="x">The point, from the content box's left.</param>
    /// <returns>The caret.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The leaf has no such line.</exception>
    public static CaretPosition HitTestText(TextLeaf leaf, int lineIndex, float x)
    {
        LineLayoutResult layout = Committed(leaf) ?? throw new ArgumentOutOfRangeException(nameof(lineIndex), "The text leaf has no lines.");
        ReadOnlySpan<LaidLine> lines = layout.Lines;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)lineIndex, (uint)lines.Length, nameof(lineIndex));
        LaidLine line = lines[lineIndex];
        if (line.Span.Turned || line.Span.RightToLeft)
        {
            return HitTestTurned(leaf, layout, line, x);
        }

        float top = Top(leaf, lines, lineIndex, out float height);
        ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount);
        ShapingResult result = leaf.Shaped!.Result!;
        TrimmedText trim = CommittedTrim(leaf);
        int end = VisibleEnd(leaf, line.Span);
        float pen = leaf.LineLeft(line.Width);
        for (int g = 0; g < glyphs.Length; )
        {
            // The ellipsis of a trimmed line stands for the text it hid (design §4.13, "Selection and copy"): its first half is the
            // hidden text's start, its second half the hidden text's end, which past the last line shown is after the hidden lines.
            bool ellipsis = result.IsEllipsis(glyphs[g]);
            int cluster = ellipsis ? trim.HiddenStart : glyphs[g].Cluster;
            float width = 0;
            int next = g;
            while (next < glyphs.Length && (ellipsis ? next == g : glyphs[next].Cluster == cluster && !result.IsEllipsis(glyphs[next])))
            {
                width += glyphs[next].Advance;
                next++;
            }

            if (ellipsis)
            {
                end = Math.Max(end, trim.HiddenEnd);
            }

            int after =
                ellipsis ? trim.HiddenEnd
                : next >= glyphs.Length ? end
                : result.IsEllipsis(glyphs[next]) ? trim.HiddenStart
                : glyphs[next].Cluster;
            if (cluster >= end)
            {
                break;
            }

            if (x < pen + (width / 2))
            {
                return new CaretPosition(cluster, Affinity.Downstream, new Rect(Inside(leaf, line, pen), top, 0, height));
            }

            if (x < pen + width)
            {
                return new CaretPosition(
                    after,
                    after == end ? Affinity.Upstream : Affinity.Downstream,
                    new Rect(Inside(leaf, line, pen + width), top, 0, height)
                );
            }

            pen += width;
            g = next;
        }

        return new CaretPosition(end, Affinity.Upstream, new Rect(Inside(leaf, line, pen), top, 0, height));
    }

    /// <summary>
    /// Returns where the caret of a position is drawn (design §4.3): on the line that holds it, at the left of the cluster it
    /// starts, from the line's left edge (design §4.12). On a line placed off the content box's left edge, a caret past the box's
    /// right edge (after trailing spaces) is drawn at that edge. A position where one line ends and the next starts is on the first with <see cref="Affinity.Upstream"/>, on the
    /// second with <see cref="Affinity.Downstream"/>. Where the direction changes, it is next to the character before the position
    /// with <see cref="Affinity.Upstream"/> and next to the one after it with <see cref="Affinity.Downstream"/>, and at a line's end it
    /// is where the reading of the line ends (design §4.2, "キャレット").
    /// </summary>
    /// <param name="leaf">The text leaf, laid out.</param>
    /// <param name="textOffset">The position, from 0 to the text's length.</param>
    /// <param name="affinity">Which side of it the caret belongs to.</param>
    /// <returns>The caret.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the text, or the leaf has no lines.</exception>
    public static CaretPosition CaretGeometry(TextLeaf leaf, int textOffset, Affinity affinity)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)textOffset, (uint)leaf.Length, nameof(textOffset));
        LineLayoutResult layout = Committed(leaf) ?? throw new ArgumentOutOfRangeException(nameof(textOffset), "The text leaf has no lines.");
        ReadOnlySpan<LaidLine> lines = layout.Lines;
        int index = lines.Length - 1;
        for (int i = 0; i < lines.Length; i++)
        {
            LineSpan span = lines[i].Span;
            bool before = affinity == Affinity.Upstream ? textOffset <= VisibleEnd(leaf, span) : textOffset < span.End;
            if (before)
            {
                index = i;
                break;
            }
        }

        LaidLine line = lines[index];
        float top = Top(leaf, lines, index, out float height);
        if (line.Span.Turned || line.Span.RightToLeft)
        {
            return new CaretPosition(textOffset, affinity, new Rect(CaretXTurned(leaf, layout, line, textOffset, affinity), top, 0, height));
        }

        float pen = leaf.LineLeft(line.Width);
        ShapingResult result = leaf.Shaped!.Result!;
        TrimmedText trim = CommittedTrim(leaf);
        foreach (LaidGlyph glyph in layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount))
        {
            // A position inside the text an ellipsis hid is at the ellipsis's start downstream and at its end upstream, so that a
            // range of the hidden text, a link's, covers the ellipsis (design §4.13, "Reading aloud").
            if (result.IsEllipsis(glyph))
            {
                bool past = affinity == Affinity.Downstream ? textOffset >= trim.HiddenEnd : textOffset > trim.HiddenStart;
                if (!past)
                {
                    break;
                }
            }
            else if (glyph.Cluster >= textOffset)
            {
                break;
            }

            pen += glyph.Advance;
        }

        return new CaretPosition(textOffset, affinity, new Rect(Inside(leaf, line, pen), top, 0, height));
    }

    /// <summary>
    /// Returns the cluster whose box holds a point: from its line's top to its bottom, and from its left to its advance's end, as
    /// Flutter's paragraph hit-tests its spans (<c>rendering/paragraph.dart</c> lines 851 to 870). The line starts at its left edge
    /// (design §4.12): a point left of it, or right of its last glyph, trailing spaces included, holds none.
    /// </summary>
    /// <param name="leaf">The text leaf, laid out.</param>
    /// <param name="x">The point's x, from the content box's left.</param>
    /// <param name="y">The point's y, from the content box's top.</param>
    /// <returns>The cluster's first code unit; -1 when no cluster holds the point.</returns>
    public static int ClusterAt(TextLeaf leaf, float x, float y)
    {
        int index = LineAt(leaf, y, out float top, out float height);
        if (index < 0 || y < top || y >= top + height || x < 0)
        {
            return -1;
        }

        LineLayoutResult layout = Committed(leaf)!;
        LaidLine line = layout.Lines[index];
        float pen = leaf.FirstPen(line);
        if (x < pen)
        {
            return -1;
        }

        ShapingResult result = leaf.Shaped!.Result!;
        foreach (LaidGlyph glyph in layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount))
        {
            pen += glyph.Advance;
            if (x < pen)
            {
                // The ellipsis is the cluster of the text it hid, whose link it is (design §4.13, "Reading aloud").
                return result.IsEllipsis(glyph) ? CommittedTrim(leaf).HiddenStart : glyph.Cluster;
            }
        }

        return -1;
    }

    /// <summary>
    /// Returns the left and the right of a range of the text on the line that holds its start, over all the parts the line's order
    /// cuts it into (design §4.2, "選択と、ほかの層").
    /// </summary>
    /// <param name="leaf">The text leaf, laid out.</param>
    /// <param name="start">The range's start.</param>
    /// <param name="end">Its end.</param>
    /// <returns>The left and the right, from the content box's left; <see langword="null"/> when the line is in the text's order, where
    /// the carets of the range's ends are its sides, or shows nothing of the range.</returns>
    public static (float Left, float Right)? TurnedExtent(TextLeaf leaf, int start, int end)
    {
        if (Committed(leaf) is not { } layout)
        {
            return null;
        }

        foreach (LaidLine line in layout.Lines)
        {
            if (start >= line.Span.End)
            {
                continue;
            }

            if (!line.Span.Turned && !line.Span.RightToLeft)
            {
                return null;
            }

            ShapingResult result = leaf.Shaped!.Result!;
            TrimmedText trim = CommittedTrim(leaf);
            float left = float.PositiveInfinity;
            float right = float.NegativeInfinity;
            float pen = leaf.FirstPen(line);
            foreach (LaidGlyph glyph in layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount))
            {
                bool inside = result.IsEllipsis(glyph)
                    ? start < trim.HiddenEnd && end > trim.HiddenStart
                    : glyph.Cluster >= start && glyph.Cluster < end;
                if (inside)
                {
                    left = Math.Min(left, pen);
                    right = Math.Max(right, pen + glyph.Advance);
                }

                pen += glyph.Advance;
            }

            return left <= right ? (left, right) : null;
        }

        return null;
    }

    /// <summary>
    /// Finds the next part of a line, from left to right, that a range of the text covers (design §4.2, "選択と、ほかの層"): more than one
    /// where the direction changes.
    /// </summary>
    /// <param name="leaf">The text leaf, laid out.</param>
    /// <param name="line">The line of its committed layout.</param>
    /// <param name="start">The range's start.</param>
    /// <param name="end">Its end.</param>
    /// <param name="glyph">The first of the line's glyphs to look at, 0 at first; the one after the part found.</param>
    /// <param name="right">The left of that glyph, <see cref="TextLeaf.FirstPen"/> at first; the right of the part found.</param>
    /// <param name="left">The left of the part found.</param>
    /// <returns><see langword="false"/> when there is no more part.</returns>
    public static bool NextPart(TextLeaf leaf, in LaidLine line, int start, int end, ref int glyph, ref float right, out float left)
    {
        ReadOnlySpan<LaidGlyph> glyphs = Committed(leaf)!.Glyphs.Slice(line.GlyphStart, line.GlyphCount);
        for (; glyph < glyphs.Length && !Covers(glyphs[glyph]); glyph++)
        {
            right += glyphs[glyph].Advance;
        }

        left = right;
        int first = glyph;
        for (; glyph < glyphs.Length && Covers(glyphs[glyph]); glyph++)
        {
            right += glyphs[glyph].Advance;
        }

        return glyph > first;

        bool Covers(in LaidGlyph one) => one.Cluster >= start && one.Cluster < end;
    }

    /// <summary>
    /// Returns whether a leaf has lines its last layout committed, so that <see cref="CaretGeometry"/> can place a caret in it.
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <returns>Whether the leaf has lines.</returns>
    public static bool HasLines(TextLeaf leaf) => Committed(leaf) is { Lines.Length: > 0 };

    /// <summary>
    /// Returns the lines and glyphs a leaf's last layout committed, which the accessibility tree's text runs are placed by.
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <returns>The layout; <see langword="null"/> before the leaf is laid out.</returns>
    public static LineLayoutResult? CommittedLayout(TextLeaf leaf) => Committed(leaf);

    /// <summary>
    /// Returns a committed line's height, as the measurement stacks the lines.
    /// </summary>
    /// <param name="leaf">The text leaf, laid out.</param>
    /// <param name="line">The line.</param>
    /// <returns>The height.</returns>
    public static float LineHeight(TextLeaf leaf, in LaidLine line) => LayoutEngine.TextLine(leaf, leaf.Shaped!.Result!, line.Span).Height;

    /// <summary>
    /// Returns what trimming a leaf's committed lines hid (design §4.13).
    /// </summary>
    /// <param name="leaf">The text leaf.</param>
    /// <returns>The text hidden; nothing for a leaf that is not trimmed.</returns>
    public static TrimmedText CommittedTrim(TextLeaf leaf) => leaf.LineBreaks is { Committed: >= 0 } cache ? cache[cache.Committed].Trim : default;

    private static LineLayoutResult? Committed(TextLeaf leaf) =>
        leaf.Shaped?.Result is not null && leaf.LineBreaks is { Committed: >= 0 } cache ? cache[cache.Committed].Layout : null;

    // A caret's x: a line placed off the left edge keeps a caret after its trailing spaces inside the content box (design §4.12,
    // "Trailing spaces"), or at the line's end when the line is wider than the box, and so does a line widened to the box; another
    // line at the left edge does not, so that a field's caret moves with the spaces typed at its end.
    private static float Inside(TextLeaf leaf, in LaidLine line, float x) =>
        leaf.LeftAligned && (leaf.Alignment != TextAlignment.Justify || line.Span.Mandatory)
            ? x
            : Math.Min(x, Math.Max(leaf.ContentWidth, leaf.LineLeft(line.Width) + line.Width));

    // The caret nearest a point of a line that is not drawn in the text's order (design §4.2, "ドラッグの位置"): next to the character
    // under the point, on the side of the half the point is in. Left and right of the glyphs, the end of the line that reads there.
    private static CaretPosition HitTestTurned(TextLeaf leaf, LineLayoutResult layout, in LaidLine line, float x)
    {
        ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount);
        ShapingResult result = leaf.Shaped!.Result!;
        TrimmedText trim = CommittedTrim(leaf);
        var levels = new LineLevels(result, trim, line.Span, line.Span.RightToLeft ? (byte)1 : (byte)0);
        int end = TurnedEnd(leaf, line, trim);
        float pen = leaf.FirstPen(line);
        if (x >= pen)
        {
            for (int g = 0; g < glyphs.Length; )
            {
                int position = PositionOf(result, trim, glyphs[g]);
                bool rightToLeft = (levels.LevelOf(glyphs[g]) & 1) != 0;
                float width = 0;
                for (; g < glyphs.Length && PositionOf(result, trim, glyphs[g]) == position; g++)
                {
                    width += glyphs[g].Advance;
                }

                if (x < pen + width && position >= end)
                {
                    return CaretGeometry(leaf, end, Affinity.Upstream);
                }

                if (x < pen + width)
                {
                    return x < pen + (width / 2) != rightToLeft
                        ? CaretGeometry(leaf, position, Affinity.Downstream)
                        : CaretGeometry(leaf, After(glyphs, result, trim, position, end), Affinity.Upstream);
                }

                pen += width;
            }

            return line.Span.RightToLeft ? CaretGeometry(leaf, line.Span.Start, Affinity.Downstream) : CaretGeometry(leaf, end, Affinity.Upstream);
        }

        return line.Span.RightToLeft ? CaretGeometry(leaf, end, Affinity.Upstream) : CaretGeometry(leaf, line.Span.Start, Affinity.Downstream);
    }

    // A caret's x on a line that is not drawn in the text's order: at the near side of the character before the position or after it,
    // and where the reading of the line ends at its end.
    private static float CaretXTurned(TextLeaf leaf, LineLayoutResult layout, in LaidLine line, int offset, Affinity affinity)
    {
        ReadOnlySpan<LaidGlyph> glyphs = layout.Glyphs.Slice(line.GlyphStart, line.GlyphCount);
        ShapingResult result = leaf.Shaped!.Result!;
        TrimmedText trim = CommittedTrim(leaf);
        float pen = leaf.FirstPen(line);
        int end = TurnedEnd(leaf, line, trim);
        if (offset < end)
        {
            // A position inside the text an ellipsis hid is at the ellipsis's start downstream and at its end upstream.
            if (trim.Trimmed && offset > trim.HiddenStart && offset < trim.HiddenEnd)
            {
                offset = affinity == Affinity.Downstream ? trim.HiddenStart : trim.HiddenEnd;
            }

            var levels = new LineLevels(result, trim, line.Span, line.Span.RightToLeft ? (byte)1 : (byte)0);

            // Before the line's first character there is none to be next to.
            bool before = affinity == Affinity.Upstream && offset > line.Span.Start;
            int found = -1;
            float left = 0;
            float right = 0;
            bool rightToLeft = false;
            float at = pen;
            foreach (LaidGlyph glyph in glyphs)
            {
                int position = PositionOf(result, trim, glyph);
                if (position == found)
                {
                    right = at + glyph.Advance;
                }
                else if (before ? position < offset && position > found : position >= offset && (found < 0 || position < found))
                {
                    found = position;
                    left = at;
                    right = at + glyph.Advance;
                    rightToLeft = (levels.LevelOf(glyph) & 1) != 0;
                }

                at += glyph.Advance;
            }

            if (found >= 0 && (before || found < end))
            {
                return InsideTurned(leaf, line, before == rightToLeft ? left : right);
            }
        }

        // The hard line break's own glyph, on the side the reading ends, is past the end.
        foreach (LaidGlyph glyph in glyphs)
        {
            pen += PositionOf(result, trim, glyph) >= end == line.Span.RightToLeft ? glyph.Advance : 0;
        }

        return InsideTurned(leaf, line, pen);
    }

    // Where a glyph's cluster starts in the text; the ellipsis stands for the text it hid.
    private static int PositionOf(ShapingResult result, in TrimmedText trim, in LaidGlyph glyph) =>
        result.IsEllipsis(glyph) ? trim.HiddenStart : glyph.Cluster;

    // The first position after a cluster's that the line shows, in any order; the line's end after the last.
    private static int After(ReadOnlySpan<LaidGlyph> glyphs, ShapingResult result, in TrimmedText trim, int position, int end)
    {
        if (trim.Trimmed && position == trim.HiddenStart)
        {
            return trim.HiddenEnd;
        }

        int after = end;
        foreach (LaidGlyph glyph in glyphs)
        {
            int other = PositionOf(result, trim, glyph);
            after = other > position && other < after ? other : after;
        }

        return after;
    }

    // The end of a line before its hard line break; the ellipsis of the last line shown holds the lines after it too.
    private static int TurnedEnd(TextLeaf leaf, in LaidLine line, in TrimmedText trim)
    {
        int end = VisibleEnd(leaf, line.Span);
        return trim.Trimmed && trim.HiddenStart <= end && trim.HiddenEnd > end ? trim.HiddenEnd : end;
    }

    // A caret's x in a line that is not drawn in the text's order, as Inside: the spaces at the end of a paragraph that runs right to
    // left hang on the left.
    private static float InsideTurned(TextLeaf leaf, in LaidLine line, float x) =>
        !line.Span.RightToLeft ? Inside(leaf, line, x)
        : !leaf.LeftAligned && leaf.Alignment != TextAlignment.Center && (leaf.Alignment != TextAlignment.Justify || line.Span.Mandatory) ? x
        : Math.Max(x, Math.Min(0, leaf.LineLeft(line.Width)));

    // The top and the height of a line, the lines above it stacked as the measurement stacks them.
    private static float Top(TextLeaf leaf, ReadOnlySpan<LaidLine> lines, int index, out float height)
    {
        ShapingResult result = leaf.Shaped!.Result!;
        float top = 0;
        for (int i = 0; i < index; i++)
        {
            top += LayoutEngine.TextLine(leaf, result, lines[i].Span).Height;
        }

        height = LayoutEngine.TextLine(leaf, result, lines[index].Span).Height;
        return top;
    }

    // A line's end before the hard line break that ends it (UAX #14's BK, CR, LF, and NL, as ShapingResult trims them): a caret
    // goes before the break, not after it.
    private static int VisibleEnd(TextLeaf leaf, LineSpan span)
    {
        ReadOnlySpan<char> text = leaf.Text;
        int end = span.End;
        while (
            end > span.Start
            && UnicodeData.LineBreak(UnicodeData.Properties(text[end - 1]))
                is LineBreakClass.BK
                    or LineBreakClass.CR
                    or LineBreakClass.LF
                    or LineBreakClass.NL
        )
        {
            end--;
        }

        return end;
    }
}
